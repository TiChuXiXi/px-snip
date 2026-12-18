// 长图按帧保存，低置信重叠带交由用户选择，只有完成时才合成全图。
static partial class Px
{
    // 向鼠标所在窗口发送滚轮事件，仅在用户开启自动滚动后发送。
    [DllImport("user32")]
    static extern void mouse_event(uint flags, uint dx, uint dy, int data, UIntPtr extra);
    // 按物理屏幕坐标确定滚动目标，不读取目标内容或窗口文本。
    [DllImport("user32")]
    static extern IntPtr WindowFromPoint(D.Point position);
    class Stitch : Shell
    {
        readonly D.Rectangle region;
        readonly bool priv;
        readonly List<Bmp> frames = new();
        readonly List<int> added = new();
        Image preview = new() { Stretch = Stretch.Uniform };
        TextBlock hint = Txt("", 13, Muted);
        bool running, busy, closed;
        int top, bottom;
        const int StopId = 0x341;
        HwndSource stopSource;
        // 确认键只在自动滚动的短生命周期内拦截，隐藏采集窗时也能立即阻止下一次滚动。
        IntPtr StopMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x312 && w.ToInt32() == StopId)
            {
                handled = true;
                Pause();
            }
            return IntPtr.Zero;
        }
        // 尝试为本窗口申请 Esc，失败时由手动模式接手，绝不抢占其它应用的既有绑定。
        bool Listen()
        {
            var h = new WindowInteropHelper(this).Handle;
            if (!RegisterHotKey(h, StopId, 0x4000, 0x1B))
                return false;
            stopSource = HwndSource.FromHwnd(h);
            stopSource.AddHook(StopMessage);
            return true;
        }
        // 释放本次临时热键和消息钩子。多次调用或句柄已销毁均安全。
        void ReleaseStop()
        {
            var source = stopSource;
            stopSource = null;
            if (source == null || source.IsDisposed)
                return;
            UnregisterHotKey(source.Handle, StopId);
            source.RemoveHook(StopMessage);
        }
        // 保留已有帧并停止后续采集，恢复 Esc 在对话框中的惯常行为。
        void Pause()
        {
            running = false;
            ReleaseStop();
            hint.Text = T("自动滚动已暂停");
        }
        // 保存初始冻结区域，窗口置于选区旁，采集时暂时隐藏。
        public Stitch(D.Rectangle rect, Bmp first, bool priv) : base("滚动长截图", 465, 630)
        {
            HandleEscape = false;
            PreviewKeyDown += (o, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    if (running)
                        Pause();
                    else
                        Close();
                    e.Handled = true;
                }
            };
            region = rect;
            this.priv = priv;
            frames.Add(first);
            added.Add(first.PixelHeight);
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            // 副屏工作区使用原生坐标，包含负坐标。
            Loaded += (o, e) =>
            {
                var area = F.Screen.FromRectangle(rect).WorkingArea;
                double s = VisualTreeHelper.GetDpi(this).DpiScaleX;
                int x = (int)Clamp(rect.Right + Width * s + 20 < area.Right ? rect.Right + 10 : rect.Left - Width * s - 10,
                                   area.Left, area.Right - Width * s);
                SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1), x,
                             (int)(area.Top + Math.Max(0, (area.Height - Height * s) / 2)), 0, 0, 0x11);
            };
            var controls = Stack(true, Btn("自动滚动", () => Grab(true), "长图", true), Btn("手动加一屏", () => Grab(false)),
                                 Btn("撤回", () =>
                                             {
                                                 running = false;
                                                 if (frames.Count > 1)
                                                 {
                                                     frames.RemoveAt(frames.Count - 1);
                                                     added.RemoveAt(added.Count - 1);
                                                     RefreshPreview();
                                                 }
                                             }));
            Docked(Host, Pad(controls, 16, 4, 16, 6), Dock.Top);
            var info = Txt("仅框选滚动内容区。手动时先滚动页面，再点加一屏。", 12, Muted);
            info.TextWrapping = TextWrapping.Wrap;
            Docked(Host,
                   Pad(Stack(false, info, Pad(hint, 0, 8),
                             Pad(Stack(true, Btn("固定栏", Margins), Btn("调接缝", Seam),
                                       Btn("完成编辑",
                                           () =>
                                           {
                                               running = false;
                                               new Editor(new Doc(Combine()), priv).Show();
                                               Close();
                                           },
                                           "完成", true)),
                                 0, 12)),
                       18, 10, 18, 15),
                   Dock.Bottom);
            Host.Children.Add(Pad(Box(preview, Paper, 12, 8), 18, 0, 18));
            Closed += (o, e) =>
            {
                running = false;
                closed = true;
                ReleaseStop();
            };
            RefreshPreview();
        }
        // 输入上下固定栏的像素数，只允许在首次追加前调整。
        void Margins()
        {
            if (frames.Count > 1)
            {
                Dialog("请先撤回到第一屏，再调整固定栏。");
                return;
            }
            var parts = Prompt("顶部和底部固定栏高度（像素）", $"{top},{bottom}")?.Replace('，', ',').Split(',');
            if (parts?.Length == 2 && int.TryParse(parts[0], out int t) && int.TryParse(parts[1], out int b) && t >= 0 &&
                b >= 0 && (long)t + b < region.Height - 30)
            {
                top = t;
                bottom = b;
                added[0] = region.Height - t - b;
                RefreshPreview();
            }
        }
        // 根据给定新行数替换末帧接缝并刷新预览。
        void Seam()
        {
            if (added.Count < 2)
            {
                Notify(L("请先添加第二屏", "Add another screen first"));
                return;
            }
            running = false;
            var w = new Shell("调接缝", 755, 595) { Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            int old = added.Last(), at = added.Sum() - old, n = old;
            int max = (int)Math.Min(added[0], Math.Min(29999 - at, 35999999L / region.Width - at));
            var before = Combine();
            var after = frames.Last();
            int rows = Math.Min(170, at);
            var stage = Stack(false);
            var upper = new Image { Source = Crop(before, 0, at - rows, region.Width, rows), Stretch = Stretch.Fill,
                                    Width = region.Width, Height = rows };
            var lower = new Image { Stretch = Stretch.Fill, Width = region.Width, Height = rows };
            var line = Box(null, "#EF527C", 0, 0, "");
            line.Height = 2;
            stage.Children.Add(upper);
            stage.Children.Add(line);
            stage.Children.Add(lower);
            var label = Txt("", 14, Ink, true);
            // 仅裁取接缝下方的可见条带，不在拖动时反复拼接长图。
            void Update(int value)
            {
                n = value;
                int h = Math.Min(rows, n);
                lower.Source = Crop(after, 0, region.Height - bottom - n, region.Width, h);
                lower.Height = h;
                label.Text = L($"末屏保留 {n} 行   ·   总高 {at+n} px", $"Keep {n} rows   ·   Total height {at+n} px");
            }
            var slider = Range(1, max, n, Update);
            var controls = Pair(label, Stack(true, Tool("最小", "−1 px", () => slider.Value--),
                                             Tool("加", "+1 px", () => slider.Value++),
                                             Btn(L("还原", "Reset"), () => slider.Value = old)));
            Docked(w.Host, Pad(Stack(false, controls, Pad(slider, 0, 9)), 22, 0, 22, 12), Dock.Top);
            Docked(w.Host,
                   Pad(Pair(Txt(L("红线为接缝，使用方向键逐像素调整", "Use the arrow keys to adjust the seam by one pixel"),
                                12, Muted),
                            Stack(true, Btn("取消", w.Close), Btn("完成", () => w.DialogResult = true, "完成", true))),
                       22, 12, 22, 14),
                   Dock.Bottom);
            w.Host.Children.Add(Pad(Box(new Viewbox { Child = stage }, Paper, 12, 10), 20, 0, 20));
            Update(n);
            w.Loaded += (o, e) => slider.Focus();
            if (w.ShowDialog() == true)
            {
                added[added.Count - 1] = n;
                RefreshPreview();
            }
        }
        // 限制内存和长边，保证之前的帧始终可以合成。
        bool Safe(int h) => h < 30000 && h * (long)region.Width < 36000000 &&
                            (frames.Count + 1L) * region.Width * region.Height < 66000000;
        // 忽略固定栏，按帧累积底部新增区域，返回无损像素副本。
        Bmp Combine()
        {
            int stride = region.Width * 4;
            var data = new byte[stride * added.Sum()];
            int offset = 0;
            for (int i = 0; i < frames.Count; i++)
            {
                int h = added[i];
                frames[i].CopyPixels(new Int32Rect(0, region.Height - bottom - h, region.Width, h), data, stride, offset);
                offset += stride * h;
            }
            return Bitmap(region.Width, added.Sum(), data);
        }
        // 重新绘制长图及帧数，原始数据仍保留以便回退。
        void RefreshPreview()
        {
            preview.Source = Combine();
            hint.Text = L($"{frames.Count} 屏  ·  {region.Width} × {added.Sum()}  ·  末段 {added.Last()} px",
                          $"{frames.Count} screens  ·  {region.Width} × {added.Sum()}  ·  Last {added.Last()} px");
        }
        // 输入下一屏及低置信时的手动校正回调。只在重叠和尺寸都有效时修改帧列表，返回是否追加。
        bool AppendScreen(Bmp b, Func<int, int> resolve)
        {
            if (b.PixelWidth != region.Width || b.PixelHeight != region.Height)
                return false;
            var prev = Crop(frames.Last(), 0, top, region.Width, added[0]);
            var next = Crop(b, 0, top, region.Width, added[0]);
            int n = px_shift(Raw(prev), Raw(next), region.Width, added[0]);
            if (n == 0)
            {
                hint.Text = T("已到末尾或画面重复，保留全部已拼内容。");
                return false;
            }
            if (n < 0)
            {
                Pause();
                n = resolve(Math.Max(1, added[0] / 2));
                if (n < 1 || n > added[0])
                    return false;
            }
            if (!Safe(added.Sum() + n))
            {
                hint.Text = T("达到安全尺寸，可先完成当前部分。");
                return false;
            }
            frames.Add(b);
            added.Add(n);
            RefreshPreview();
            return true;
        }
#if CHECKS
        // 合成帧走真实匹配、去固定栏、边界校验和预览，返回最新拼接结果。绝不滚动外部程序。
        public Bmp Replay(Bmp next, int header, int footer, Func<int, int> resolve)
        {
            if (frames.Count == 1)
            {
                top = header;
                bottom = footer;
                added[0] = region.Height - header - footer;
            }
            AppendScreen(next, resolve);
            return Combine();
        }
#endif
        // 在选区内只定位一次，后续滚动前后均核对目标；移出选区、切换窗口或按 Esc 都保留当前进度。
        async void Grab(bool auto)
        {
            if (busy)
                return;
            if (auto && !Listen())
            {
                hint.Text = L("Esc 已被占用，请使用手动加一屏。", "Esc is in use. Add screens manually.");
                return;
            }
            busy = running = true;
            IntPtr target = IntPtr.Zero;
            // 读取当前指针下的句柄，不允许在自动采集期间把滚轮发送给途经的另一窗口。
            bool SameWindow()
            {
                var pos = F.Cursor.Position;
                return region.Contains(pos) && target != IntPtr.Zero && WindowFromPoint(pos) == target;
            }
            try
            {
                do
                {
                    Hide();
                    await Task.Delay(90);
                    if (closed || !running)
                        break;
                    if (auto)
                    {
                        if (target == IntPtr.Zero)
                        {
                            var point = new D.Point(region.X + region.Width / 2, region.Y + top + added[0] / 2);
                            target = WindowFromPoint(point);
                            if (!SetCursorPos(point.X, point.Y))
                            {
                                Pause();
                                break;
                            }
                        }
                        if (!SameWindow())
                        {
                            Pause();
                            break;
                        }
                        mouse_event(0x0800, 0, 0, added[0] < 350 ? -120 : -240, UIntPtr.Zero);
                        await Task.Delay(420);
                    }
                    if (closed || !running)
                        break;
                    if (auto && !SameWindow())
                    {
                        Pause();
                        break;
                    }
                    DwmFlush();
                    var next = Freeze(region);
                    Show();
                    if (!AppendScreen(
                            next,
                            suggested =>
                                int.TryParse(Prompt("接缝不确定，请输入新增高度", suggested.ToString()), out int n) ? n : 0))
                        break;
                    if (auto && running)
                    {
                        hint.Text += T("   ·   Esc 暂停");
                        await Task.Delay(420);
                        if (!region.Contains(F.Cursor.Position))
                        {
                            Pause();
                            break;
                        }
                    }
                } while (auto && running && !closed);
            }
            catch (Exception ex)
            {
                hint.Text = L("采集已暂停，已保留进度。", "Capture paused. Progress kept. ") + ex.Message;
            }
            finally
            {
                ReleaseStop();
                if (!closed)
                    Show();
                busy = running = false;
            }
        }
    }
    // 从像素边界移除全白或透明外圈，空白图保持原尺寸。
    static Rect TrimArea(Bmp b)
    {
        var a = Raw(b);
        int w = b.PixelWidth, h = b.PixelHeight, l = w, t = h, r = -1, d = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                if (a[i + 3] > 3 && (a[i] < 248 || a[i + 1] < 248 || a[i + 2] < 248))
                {
                    l = Math.Min(l, x);
                    r = Math.Max(r, x);
                    t = Math.Min(t, y);
                    d = Math.Max(d, y);
                }
            }
        return r < 0 ? new Rect(0, 0, w, h) : new Rect(l, t, r - l + 1, d - t + 1);
    }
    // 拼接选定图片，模式 0 纵向，1 横向，2 网格。不同大小按实际尺寸排版。
    static Bmp Join(List<Bmp> list, int kind, int gap)
    {
        int cols = kind == 0   ? 1
                   : kind == 1 ? list.Count
                               : (int)Math.Ceiling(Math.Sqrt(list.Count)),
            rows = (list.Count + cols - 1) / cols;
        var widths = new int[cols];
        var heights = new int[rows];
        for (int i = 0; i < list.Count; i++)
        {
            widths[i % cols] = Math.Max(widths[i % cols], list[i].PixelWidth);
            heights[i / cols] = Math.Max(heights[i / cols], list[i].PixelHeight);
        }
        int w = widths.Sum() + gap * (cols - 1), h = heights.Sum() + gap * (rows - 1);
        return Draw(w, h,
                    c =>
                    {
                        c.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, h));
                        for (int i = 0; i < list.Count; i++)
                        {
                            var b = list[i];
                            int x = widths.Take(i % cols).Sum() + gap * (i % cols),
                                y = heights.Take(i / cols).Sum() + gap * (i / cols);
                            c.DrawImage(b,
                                        new Rect(x + (widths[i % cols] - b.PixelWidth) / 2,
                                                 y + (heights[i / cols] - b.PixelHeight) / 2, b.PixelWidth, b.PixelHeight));
                        }
                    });
    }
    // 提供拼接方向、顺序和间距的实时试排，确认后进入编辑器。
    static void Collage(List<Bmp> list)
    {
        if (list.Count == 0)
            return;
        var w = new Shell("拼图", 825, 640);
        int mode = 0, gap = 0;
        var pic = new Image();
        // 只在调整参数后重新生成图片。
        void Update() => pic.Source = Join(list, mode, gap);
        var choices = new[] { "纵向", "横向", "网格" };
        var bar = Stack(true,
                        Choices(choices, choices[0],
                                v =>
                                {
                                    mode = Array.IndexOf(choices, v);
                                    Update();
                                }),
                        Btn("反转顺序",
                            () =>
                            {
                                list.Reverse();
                                Update();
                            }),
                        Txt("间距", 13, Muted),
                        Range(0, 60, 0,
                              n =>
                              {
                                  gap = n;
                                  Update();
                              }));
        Docked(w.Host,
               Pad(Pair(bar, Btn("进入编辑器",
                                 () =>
                                 {
                                     new Editor(new Doc((Bmp)pic.Source)).Show();
                                     w.Close();
                                 },
                                 "画笔", true)),
                   20, 0, 20, 14),
               Dock.Top);
        w.Host.Children.Add(Pad(Box(pic, Paper, 12, 12), 20, 0, 20, 20));
        Update();
        w.Show();
    }
}
