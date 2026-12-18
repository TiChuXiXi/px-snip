// 屏幕捕获、全局像素坐标及交互覆盖层。只有确认后的选区副本会离开本模块。
static partial class Px
{
    // 设置覆盖窗口物理边界，传入句柄、层级、坐标、尺寸和标志，返回成功状态。
    [DllImport("user32")]
    static extern bool SetWindowPos(IntPtr hwnd, IntPtr order, int x, int y, int w, int h, uint flags);
    // 读取窗口候选的桌面物理范围，失败返回 false。
    [DllImport("user32")]
    static extern bool GetWindowRect(IntPtr hwnd, out Bounds rect);
    [DllImport("user32")]
    static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32")]
    static extern bool IsIconic(IntPtr hwnd);
    // 枚举顶层或指定窗口的子控件，回调非零表示继续。
    delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr arg);
    [DllImport("user32")]
    static extern bool EnumWindows(EnumWindowsProc cb, IntPtr arg);
    [DllImport("user32")]
    static extern bool EnumChildWindows(IntPtr hwnd, EnumWindowsProc cb, IntPtr arg);
    // 结束已提交的合成帧，避免将刚隐藏的工具捕获进来。
    [DllImport("dwmapi")]
    static extern int DwmFlush();
    // 将物理像素指针移到桌面坐标并返回成功标志，供方向键微调用。
    [DllImport("user32")]
    static extern bool SetCursorPos(int x, int y);
    [StructLayout(LayoutKind.Sequential)]
    struct Bounds
    {
        public int l, t, r, b;
    }
    static CaptureLayer capture;
    static bool preparing;
    static int delayToken;
    // 隐藏发起操作的控制窗口，延迟后捕获，取消时恢复原可见状态。
    static async void Capture(string mode = "截图", bool priv = false, int delay = 0, Window origin = null)
    {
        if (preparing)
        {
            delayToken++;
            return;
        }
        if (capture != null)
        {
            capture.Close();
            return;
        }
        int token = ++delayToken;
        preparing = true;
        Halt();
        DismissNotice();
        flourish?.Close();
        flourish = null;
        if (origin == null && home?.IsActive == true)
            origin = home;
        else if (origin == null && tools?.IsActive == true)
            origin = tools;
        if (origin?.IsVisible == true)
            origin.Hide();
        else
            origin = null;
        if (pet != null)
            pet.Hide();
        try
        {
            if (delay > 0)
            {
                Notify(L($"{delay} 秒后截图 · 再按截图键取消", $"Capturing in {delay}s · Press capture again to cancel"),
                       false);
                for (int i = 0; i < delay * 10 && token == delayToken; i++)
                    await Task.Delay(100);
                DismissNotice();
            }
            await Task.Delay(75);
            if (token != delayToken)
            {
                origin?.Show();
                return;
            }
            DwmFlush();
            var screen = F.SystemInformation.VirtualScreen;
            var b = Freeze(screen);
            var overlay = new CaptureLayer(screen, b, mode, priv);
            capture = overlay;
            overlay.Closed += (o, e) =>
            {
                capture = null;
                if (!overlay.Sent)
                    origin?.Show();
                if (cfg.Pet && !petHidden)
                    pet?.Show();
            };
            overlay.Show();
            overlay.Activate();
            overlay.Focus();
        }
        catch (Exception ex)
        {
            capture = null;
            origin?.Show();
            Dialog(T("未能截图\n") + T(ex.Message));
        }
        finally
        {
            preparing = false;
            if (capture == null && cfg.Pet && !petHidden)
                pet?.Show();
        }
    }
    class CaptureLayer : Window
    {
        readonly D.Rectangle desktop;
        readonly Bmp image;
        readonly string mode;
        readonly bool priv;
        Canvas grid = new(), handles = new() { IsHitTestVisible = false };
        System.Windows.Shapes.Path veil = new() { Fill = Paint("#7D0A0B1A"), IsHitTestVisible = false };
        Border bar = Box(null, Pane, 20, 5), lens = Box(null, "#F51F2035", 12, 6), hint = Box(null, "#F51F2035", 10, 6);
        TextBlock dims = Txt("", 13, "White", true);
        Image glass = new() { Width = 140, Height = 100, Stretch = Stretch.Fill };
        TextBlock sample = Txt("", 13, "White");
        readonly System.Windows.Shapes.Rectangle target =
            new() { Stroke = Brushes.White, StrokeThickness = 1, HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top };
        List<(D.Rectangle rect, IntPtr hwnd)> windows = new();
        List<D.Rectangle> children = new();
        IntPtr parent;
        Rect sel = Rect.Empty, old;
        P start;
        Board board;
        int drag = -1;
        double ui = 1;
        int magnify = 7, average = 1;
        bool ready;
        public bool Sent;
#if CHECKS
        // 在测试覆盖层设置已知物理选区，验证输出不包含边缘手柄或浮动控件。
        public Bmp SelectTestArea(Rect region)
        {
            sel = region;
            CommitSelection();
            return board.D.Render();
        }
        // 以指定屏幕范围及倍率重排，返回工具栏真实边界和选区全局坐标，供测试核对。
        public (Rect tools, Rect selection) TrialLayout(Rect screen, double scale)
        {
            AdjustScale(scale);
            LayoutTools(screen);
            var r = sel;
            r.Offset(desktop.X, desktop.Y);
            return (new Rect(Canvas.GetLeft(bar), Canvas.GetTop(bar), bar.DesiredSize.Width, bar.DesiredSize.Height), r);
        }
#endif
        // 注册候选、显示区域和键盘交互，输入始终是已冻结的虚拟桌面图。
        public CaptureLayer(D.Rectangle desktop, Bmp image, string mode, bool priv)
        {
            this.desktop = desktop;
            this.image = image;
            this.mode = mode;
            this.priv = priv;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = true;
            Left = 0;
            Top = 0;
            Width = desktop.Width;
            Height = desktop.Height;
            Background = Brushes.Black;
            Cursor = Cursors.Cross;
            Title = T("px-snip · 框选");
            grid.Width = desktop.Width;
            grid.Height = desktop.Height;
            grid.ClipToBounds = true;
            var frozen = new Image { Source = image, Width = desktop.Width, Height = desktop.Height, Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(frozen, BitmapScalingMode.NearestNeighbor);
            grid.Children.Add(frozen);
            grid.Children.Add(veil);
            grid.Children.Add(handles);
            grid.Children.Add(hint);
            grid.Children.Add(lens);
            grid.Children.Add(bar);
            Panel.SetZIndex(bar, 9);
            Panel.SetZIndex(hint, 8);
            Panel.SetZIndex(handles, 7);
            Panel.SetZIndex(lens, 8);
            lens.Child = Stack(false, Layer(glass, target), Pad(sample, 2, 5, 0, 2));
            RenderOptions.SetBitmapScalingMode(glass, BitmapScalingMode.NearestNeighbor);
            hint.Child = dims;
            bar.Visibility = lens.Visibility = hint.Visibility = Visibility.Collapsed;
            Content = new Viewbox { Child = grid, Stretch = Stretch.Fill };
            EnumWindows(
                (hwnd, p) =>
                {
                    var b = Candidate(hwnd);
                    if (!b.IsEmpty)
                        windows.Add((b, hwnd));
                    return true;
                },
                IntPtr.Zero);
            SourceInitialized += (o, e) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                SetWindowPos(hwnd, new IntPtr(-1), desktop.X, desktop.Y, desktop.Width, desktop.Height, 0x10);
                HwndSource.FromHwnd(hwnd).AddHook(DisplayHook);
            };
            Loaded += (o, e) =>
            {
                SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1), desktop.X, desktop.Y, desktop.Width,
                             desktop.Height, 0x10);
                UpdateLayout();
                ui = VisualTreeHelper.GetDpi(this).DpiScaleX;
                lens.LayoutTransform = hint.LayoutTransform = new ScaleTransform(ui, ui);
                var p = Pointer();
                if (mode == "桌面" || mode == "当前屏幕")
                {
                    sel = mode == "桌面" ? new Rect(0, 0, desktop.Width, desktop.Height) : Monitor(p);
                    CommitSelection();
                }
                else
                    Hover(p);
            };
            grid.MouseLeftButtonDown += Down;
            grid.MouseMove += Move;
            grid.MouseLeftButtonUp += Up;
            PreviewMouseRightButtonUp += (o, e) =>
            {
                e.Handled = true;
                Escape();
            };
            PreviewKeyDown += Keys;
            MouseWheel += (o, e) =>
            {
                magnify = (int)Clamp(magnify + Math.Sign(e.Delta), 3, 18);
                if (!ready)
                    Hover(Pointer());
            };
        }
        // 监视显示器变动，失效时取消本次采集，返回零交由系统继续处理。
        IntPtr DisplayHook(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled)
        {
            if (msg == 0x7e)
                Dispatcher.BeginInvoke(new Action(Close));
            return IntPtr.Zero;
        }
        // 把可见窗口切到桌面局部坐标，过滤最小化与空窗口。
        D.Rectangle Candidate(IntPtr hwnd)
        {
            if (!IsWindowVisible(hwnd) || IsIconic(hwnd) || !GetWindowRect(hwnd, out var b))
                return D.Rectangle.Empty;
            var r = D.Rectangle.Intersect(desktop, D.Rectangle.FromLTRB(b.l, b.t, b.r, b.b));
            if (r.Width < 4 || r.Height < 4)
                return D.Rectangle.Empty;
            r.Offset(-desktop.X, -desktop.Y);
            return r;
        }
        // 返回当前实际鼠标在快照内的像素位置。
        P Pointer()
        {
            var p = F.Cursor.Position;
            return new P(Clamp(p.X - desktop.X, 0, desktop.Width - 1), Clamp(p.Y - desktop.Y, 0, desktop.Height - 1));
        }
        // 根据物理坐标获取监视器句柄；选区跨屏时以当前鼠标所在屏确定浮层尺寸。
        [DllImport("user32")]
        static extern IntPtr MonitorFromPoint(D.Point point, uint flags);
        // 获取该监视器生效的 DPI 值（96 对应 100%），失败时退回当前窗口比例。
        [DllImport("shcore")]
        static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
        IntPtr activeScreen;
        // 浮层仅在跨屏时重新测量，画布和取色坐标始终保持物理像素单位。
        void AdjustScale(double factor)
        {
            ui = Clamp(factor, .75, 5);
            lens.LayoutTransform = hint.LayoutTransform = new ScaleTransform(ui, ui);
        }
        // 查找给定点对应的显示器边界，返回快照内坐标。
        Rect Monitor(P p)
        {
            var point = new D.Point(desktop.X + (int)p.X, desktop.Y + (int)p.Y);
            var monitor = MonitorFromPoint(point, 2);
            if (monitor != activeScreen)
            {
                activeScreen = monitor;
                AdjustScale(GetDpiForMonitor(monitor, 0, out uint x, out _) == 0 && x > 0
                                ? x / 96d
                                : VisualTreeHelper.GetDpi(this).DpiScaleX);
            }
            var m = F.Screen.FromPoint(point).Bounds;
            return new Rect(m.X - desktop.X, m.Y - desktop.Y, m.Width, m.Height);
        }
        // 将浮动控件限制在光标所在屏，优先使用选区外部。
        void Place(FrameworkElement el, double x, double y, Rect m)
        {
            el.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var size = el.DesiredSize;
            Canvas.SetLeft(el, Clamp(x, m.Left + 5, m.Right - size.Width - 5));
            Canvas.SetTop(el, Clamp(y, m.Top + 5, m.Bottom - size.Height - 5));
        }
        // 悬停时自动命中窗口，按 Ctrl 深入子控件。取色与放大镜仅读取原图。
        void Hover(P p)
        {
            int x = (int)p.X, y = (int)p.Y;
            var monitor = Monitor(p);
            if (drag < 0)
            {
                var match = windows.FirstOrDefault(k => k.rect.Contains(x, y));
                var r = match.rect;
                if (mode == "取色")
                    sel = Rect.Empty;
                else
                {
                    if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && match.hwnd != IntPtr.Zero)
                    {
                        if (parent != match.hwnd)
                        {
                            parent = match.hwnd;
                            children.Clear();
                            EnumChildWindows(parent,
                                             (h, a) =>
                                             {
                                                 var b = Candidate(h);
                                                 if (!b.IsEmpty)
                                                     children.Add(b);
                                                 return true;
                                             },
                                             IntPtr.Zero);
                        }
                        var part = children.Where(k => k.Contains(x, y)).OrderBy(k => k.Width * k.Height).FirstOrDefault();
                        if (!part.IsEmpty)
                            r = part;
                    }
                    sel = r.IsEmpty ? monitor : new Rect(r.X, r.Y, r.Width, r.Height);
                }
            }
            int a = 140 / magnify | 1, b = 100 / magnify | 1;
            int left = (int)Clamp(x - a / 2, 0, image.PixelWidth - a), top = (int)Clamp(y - b / 2, 0, image.PixelHeight - b);
            glass.Source = new CroppedBitmap(image, new Int32Rect(left, top, a, b));
            // 靠近屏幕边界时采样点不在放大镜中心，按实际裁片原点定位十字框。
            target.Width = 140.0 / a;
            target.Height = 100.0 / b;
            target.Margin = new Thickness((x - left) * target.Width, (y - top) * target.Height, 0, 0);
            var color = Sample(image, x, y, average);
            target.Stroke = Contrast(color, Colors.White) > 4 ? Brushes.White : Brushes.Black;
            sample.Text = $"{Hex(color)}    {average}×{average}\n{x+desktop.X}, {y+desktop.Y}  ·  {magnify}×\n" +
                          T(mode == "取色" ? "单击取色 · A 均值"
                            : priv         ? "无痕  ·  Esc 取消"
                                           : "拖动框选 · C 取色");
            lens.Visibility = Visibility.Visible;
            Place(lens, p.X + (p.X + 195 * ui > monitor.Right ? -185 * ui : 22),
                  p.Y + (p.Y + 230 * ui > monitor.Bottom ? -215 * ui : 22), monitor);
            Outline(monitor);
        }
        // 返回八个调整点，顺序为左上至右中再至左下。
        static P[] Points(Rect r) => new[] { r.TopLeft,     new P(Center(r).X, r.Top),
                                             r.TopRight,    new P(r.Right, Center(r).Y),
                                             r.BottomRight, new P(Center(r).X, r.Bottom),
                                             r.BottomLeft,  new P(r.Left, Center(r).Y) };
        // 更新镂空遮罩、像素标尺和拖动手柄，不接触最终图。
        void Outline(Rect monitor)
        {
            handles.Children.Clear();
            var shade = new GeometryGroup { FillRule = FillRule.EvenOdd };
            shade.Children.Add(new RectangleGeometry(new Rect(0, 0, desktop.Width, desktop.Height)));
            if (mode == "取色")
            {
                veil.Data = null;
                return;
            }
            if (!sel.IsEmpty)
            {
                shade.Children.Add(new RectangleGeometry(sel));
                var tint = Paint(string.IsNullOrEmpty(cfg.Outline) ? Accent : cfg.Outline);
                var frame = new System.Windows.Shapes.Rectangle { Width = sel.Width, Height = sel.Height, Stroke = tint,
                                                                  StrokeThickness = 2 * ui };
                Canvas.SetLeft(frame, sel.X);
                Canvas.SetTop(frame, sel.Y);
                handles.Children.Add(frame);
                if (ready)
                    foreach (var p in Points(sel))
                    {
                        var dot = new System.Windows.Shapes.Ellipse { Width = 10 * ui, Height = 10 * ui, Stroke = tint,
                                                                      Fill = Brushes.White, StrokeThickness = 1.5 * ui };
                        Canvas.SetLeft(dot, p.X - 5 * ui);
                        Canvas.SetTop(dot, p.Y - 5 * ui);
                        handles.Children.Add(dot);
                    }
                dims.Text = (priv ? T("  无痕   ") : "  ") + $"{sel.Width:0} × {sel.Height:0}  " +
                            (!ready && drag < 0 ? T("  单击选窗口   ·   拖动框选  ") : "");
                hint.Visibility = Visibility.Visible;
                Place(hint, Center(sel).X - (ready ? 56 : 130) * ui, sel.Top - 43 * ui, monitor);
            }
            veil.Data = shade;
            veil.Opacity = cfg.Shade / 50.0 > 1 ? 1 : cfg.Shade / 50.0;
            if (ready && bar.Visibility == Visibility.Visible)
            {
                bar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Place(bar, Center(sel).X - bar.DesiredSize.Width / 2,
                      sel.Bottom + bar.DesiredSize.Height + 18 < monitor.Bottom ? sel.Bottom + 12
                      : sel.Top > monitor.Top + bar.DesiredSize.Height + 20     ? sel.Top - bar.DesiredSize.Height - 12
                                                                                : sel.Bottom - bar.DesiredSize.Height - 14,
                      monitor);
            }
        }
        // 对手柄、内部平移和新建选区进行分流。
        void Down(object o, MouseButtonEventArgs e)
        {
            if (bar.IsMouseOver || e.Handled)
                return;
            start = Pointer();
            if (mode == "取色")
            {
                var c = Sample(image, (int)start.X, (int)start.Y, average);
                Sent = true;
                Close();
                ShowColor(c, priv);
                return;
            }
            if (ready && board.ToolName == "选择" && e.ClickCount == 2 && sel.Contains(start))
            {
                Finish("完成");
                return;
            }
            old = sel;
            drag = 8;
            if (ready)
            {
                int handle = Array.FindIndex(Points(sel), p => (p - start).Length <= 9 * ui);
                if (handle >= 0)
                    drag = handle;
                else if (sel.Contains(start))
                    drag = 9;
                else
                    old = sel;
                if (board.D.Items.Count > 0 && drag != 9)
                {
                    drag = -1;
                    Notify("请先撤销标注，再改变选区大小", false);
                    return;
                }
            }
            bar.Visibility = Visibility.Collapsed;
            grid.CaptureMouse();
            e.Handled = true;
        }
        // 更新实际选区，按边缘调整端点，平移时保留选区内的标注。
        void Move(object o, MouseEventArgs e)
        {
            if (bar.IsMouseOver && drag < 0)
                return;
            var p = Pointer();
            if (drag < 0)
            {
                if (!ready)
                    Hover(p);
                return;
            }
            if (drag == 9)
                sel = new Rect(Clamp(old.X + p.X - start.X, 0, desktop.Width - old.Width),
                               Clamp(old.Y + p.Y - start.Y, 0, desktop.Height - old.Height), old.Width, old.Height);
            else if (drag == 8)
            {
                if ((p - start).Length < 1)
                    return;
                sel = new Rect(start, p);
            }
            else
            {
                int i = drag;
                sel = new Rect(new P(i == 0 || i == 6 || i == 7 ? p.X : old.Left, i <= 2 ? p.Y : old.Top),
                               new P(i == 2 || i == 3 || i == 4 ? p.X : old.Right, i >= 4 && i <= 6 ? p.Y : old.Bottom));
            }
            if (board != null)
                board.Visibility = Visibility.Hidden;
            Hover(p);
        }
        // 鼠标抬起后完成物理裁剪，原图只保留在覆盖层。
        void Up(object o, MouseButtonEventArgs e)
        {
            if (drag < 0)
                return;
            grid.ReleaseMouseCapture();
            drag = -1;
            if (sel.Width < 1 || sel.Height < 1)
            {
                sel = old;
                if (sel.IsEmpty)
                {
                    Hover(Pointer());
                    return;
                }
            }
            CommitSelection();
        }
        // 固定选区并替换交互表面，取字和滚动模式直接进入相关功能。
        void CommitSelection()
        {
            var b = Crop(image, (int)sel.X, (int)sel.Y, (int)sel.Width, (int)sel.Height);
            var doc = new Doc(b);
            if (board != null && board.D.W == doc.W && board.D.H == doc.H)
            {
                // 平移只更新采样底图。复用画板和历史，撤销标注时保持新选区。
                doc.S = board.D.S;
                board.D = doc;
                board.Visibility = Visibility.Visible;
                board.InvalidateVisual();
            }
            else
            {
                if (board != null)
                    grid.Children.Remove(board);
                board = new Board(doc, priv, true);
                board.Changed = Toolbar;
                grid.Children.Add(board);
            }
            Canvas.SetLeft(board, sel.X);
            Canvas.SetTop(board, sel.Y);
            ready = true;
            lens.Visibility = Visibility.Collapsed;
            if (mode == "快速贴图")
            {
                Finish("贴图");
                return;
            }
            if (mode == "识别")
            {
                Finish("识别");
                return;
            }
            if (mode == "长图")
            {
                Long();
                return;
            }
            Toolbar();
        }
        // 截图工具栏按所在屏幕实际宽度缩放，次要操作通过更多菜单访问。
        void Toolbar()
        {
            if (board == null)
                return;
            LayoutTools(Monitor(Pointer()));
        }
        // 按屏幕可用宽度布置工具栏。以实际按钮的期望尺寸兜底，防止窄屏漏掉完成按钮。
        void LayoutTools(Rect monitor)
        {
            monitor.Intersect(new Rect(0, 0, desktop.Width, desktop.Height));
            if (monitor.IsEmpty || monitor.Width < 20)
                monitor = new Rect(0, 0, desktop.Width, desktop.Height);
            var row = Stack(true);
            int slots = (int)Clamp(Math.Floor((monitor.Width - 28) / ui / 35) - 9, 0, cfg.QuickTools.Length);
            var shown = cfg.QuickTools.Take(slots).ToArray();
            foreach (string tool in new[] { "选择" }.Concat(shown))
                row.Children.Add(Tool(tool, ToolHint(tool), () => board.Pick(tool), board.ToolName == tool));
            var dot = Box(null, board.Tint, 10, 0, "White");
            dot.Width = dot.Height = 18;
            row.Children.Add(ButtonOf(dot,
                                      () => Menu(Swatches
                                                     .Select(s => Item(s,
                                                                       () =>
                                                                       {
                                                                           board.Tint = s;
                                                                           board.Change(m => m.Color = s);
                                                                       }))
                                                     .ToArray()),
                                      "标注颜色", 31, 35));
            row.Children.Add(
                Tool("更多", "更多工具",
                     () => Menu(QuickPool.Except(shown)
                                    .Select(s => Item(ToolHint(s), () => board.Pick(s)))
                                    .Concat(new[] { Item("滚动长截图", Long), Item(T("像素测量") + "    I", InspectPixels),
                                                    Item("撤销", () => board.Undo()), Item("重做", () => board.Undo(true)),
                                                    Item("截图工具栏",
                                                         () =>
                                                         {
                                                             ConfigureTools(this);
                                                             Toolbar();
                                                         }) })
                                    .ToArray())));
            foreach (string a in new[] { "贴图", "识别", "编辑", "保存", "关闭", "完成" })
                row.Children.Add(Tool(a, a == "完成" ? "完成 · Enter" : a, () => Finish(a), a == "完成"));
            bar.Child = row;
            bar.Visibility = Visibility.Visible;
            bar.LayoutTransform = Transform.Identity;
            bar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double scale = Math.Max(.05, Math.Min(ui, (monitor.Width - 18) / Math.Max(1, bar.DesiredSize.Width)));
            bar.LayoutTransform = new ScaleTransform(scale, scale);
            Outline(monitor);
        }
        // 传递物理矩形启动可回退的滚动拼接。
        void Long()
        {
            // 首屏也遵守拼接的总尺寸上限。无足够重叠行时保留选区让用户调整。
            if (sel.Height < 20 || sel.Height >= 30000 || sel.Width * sel.Height >= 36000000)
            {
                Toolbar();
                Notify(L("请调整选区，高度至少 20 像素，总面积小于 3600 万像素。",
                         "Adjust the selection. Use at least 20 rows and under 36 megapixels."));
                return;
            }
            var r = new D.Rectangle(desktop.X + (int)sel.X, desktop.Y + (int)sel.Y, (int)sel.Width, (int)sel.Height);
            Sent = true;
            Close();
            new Stitch(r, board.D.Base, priv).Show();
        }
        // 关闭或分发结果，失败时保持选区；切换窗口前撤销置顶以免遮挡。
        void Finish(string action)
        {
            if (action == "关闭")
            {
                Close();
                return;
            }
            Topmost = false;
            // 复制、另存或贴图成功后立即交还桌面输入，归档仍同步提交，防止快速退出丢失数据。
            if (Dispatch(board.D, action, priv, true,
                         () =>
                         {
                             if (IsVisible)
                                 Hide();
                         }))
            {
                Sent = true;
                Close();
            }
            else
            {
                Topmost = true;
                Activate();
            }
        }
        // 先取消未完成对象，再退出当前工具或截图。
        void Escape()
        {
            if (board != null && board.Cancel())
                return;
            Close();
        }
        // 结束覆盖层并交给测量窗口，向测量工具传递虚拟桌面物理坐标，不生成历史记录。
        void InspectPixels()
        {
            var b = board.D.Render();
            Sent = true;
            Close();
            Px.Measure(b, priv, new P(desktop.Left + sel.X, desktop.Top + sel.Y));
        }
        // 处理捕获层独立快捷键，包括键盘按像素移动和多屏范围选择。
        void Keys(object sender, KeyEventArgs e)
        {
            var k = e.Key;
            bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            e.Handled = true;
            if (k == Key.Escape)
            {
                Escape();
                return;
            }
            if (ready && ctrl && k == Key.A)
            {
                if (board.D.Items.Count == 0)
                {
                    sel = new Rect(0, 0, desktop.Width, desktop.Height);
                    CommitSelection();
                }
                return;
            }
            if (k >= Key.Left && k <= Key.Down)
            {
                int dx = k == Key.Left ? -1 : k == Key.Right ? 1 : 0, dy = k == Key.Up ? -1 : k == Key.Down ? 1 : 0;
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                {
                    dx *= 10;
                    dy *= 10;
                }
                if (ready)
                {
                    if (board.Selected.Count > 0)
                    {
                        board.Change(m => m.Move(dx, dy));
                        return;
                    }
                    if (ctrl && board.D.Items.Count == 0)
                    {
                        sel = new Rect(sel.X, sel.Y, Clamp(sel.Width + dx, 1, desktop.Width - sel.X),
                                       Clamp(sel.Height + dy, 1, desktop.Height - sel.Y));
                        CommitSelection();
                        return;
                    }
                    sel = new Rect(Clamp(sel.X + dx, 0, desktop.Width - sel.Width),
                                   Clamp(sel.Y + dy, 0, desktop.Height - sel.Height), sel.Width, sel.Height);
                    CommitSelection();
                }
                else
                {
                    var p = F.Cursor.Position;
                    SetCursorPos(p.X + dx, p.Y + dy);
                }
                return;
            }
            if (!ready)
            {
                if (k == Key.A && !ctrl)
                {
                    average = average == 1 ? 3 : average == 3 ? 5 : average == 5 ? 9 : 1;
                    Hover(Pointer());
                }
                if (k == Key.C || k == Key.Enter && mode == "取色")
                {
                    var p = Pointer();
                    var v = Sample(image, (int)p.X, (int)p.Y, average);
                    Sent = true;
                    Close();
                    ShowColor(v, priv);
                    return;
                }
                if (mode != "取色" && (k == Key.Enter || ctrl && k == Key.A))
                {
                    if (ctrl)
                        sel = new Rect(0, 0, desktop.Width, desktop.Height);
                    CommitSelection();
                }
                return;
            }
            if (k == Key.I && !ctrl)
            {
                InspectPixels();
                return;
            }
            if (k == Key.Enter && board.FinishVertices())
                return;
            if (DrawingKey(board, k))
                return;
            if (k == Key.Enter)
                Finish("完成");
            else if (ctrl && k == Key.C)
                Finish("复制");
            else if (ctrl && k == Key.S)
                Finish("保存");
            else if (ctrl && (k == Key.Z || k == Key.Y))
                board.Undo(k == Key.Y);
            else if (k == Key.Delete)
                board.Delete();
            else if (k == Key.E)
                Finish("编辑");
            else if (k == Key.O)
                Finish("识别");
            else if (k == Key.P)
                Finish("贴图");
        }
    }
}
