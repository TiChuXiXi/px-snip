// 创意工具箱。所有效果都在用户选择的静态图片上运算。
static partial class Px
{
    // 创建常用工具入口，所有本地文件选择器都允许取消。
    static void Toolbox()
    {
        if (Wake(tools))
            return;
        var win = tools = new Shell("工具箱", 793, 510);
        win.Closed += (o, e) => tools = null;
        var cells = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Rows = 4 };
        // 向工具箱加入指定操作卡片。
        void Add(string title, string desc, string icon, string color, Action action) =>
            cells.Children.Add(Pad(Tile(title, desc, icon, color, action, 221), 5, 6, 5, 6));
        // 选择单张用户图片并调用指定操作。
        void One(Action<Bmp> act)
        {
            var path = PickImage();
            if (path != null)
                act(LoadPic(path));
        }
        // 选择多张图片并验证最少张数。
        void Many(Action<List<Bmp>> act)
        {
            var dlg = new OpenFileDialog { Filter = ImageTypes, Multiselect = true };
            if (dlg.ShowDialog() == true)
            {
                if (dlg.FileNames.Length < 2)
                {
                    Dialog("请同时选择至少两张图片。");
                    return;
                }
                act(dlg.FileNames.Select(LoadPic).ToList());
            }
        }
        Add("灵感卡片", "从图片生长出配色", "魔法", "#8856E6", () => One(b => Cards(b, false)));
        Add("冻结画面玩具", "黑洞、万花筒与涟漪", "聚光", "#EC6387",
            () => One(b =>
                      {
                          var ed = new Editor(new Doc(b));
                          ed.Show();
                          Play(ed.board);
                      }));
        Add("时光对照", "滑动查看与像素差异", "对比", "#3986E8", () => Many(a => Compare(a.Take(2).ToArray())));
        Add("拼图", "横向、纵向与网格", "拼图", "#0DA28A", () => Many(Collage));
        Add("批量转换", "缩放、改名与水印", "导出", "#DD7E39", Batch);
        Add("图文教程", "多页工程编排与导出", "教程", "#5F64E7",
            () =>
            {
                var dlg = new OpenFileDialog { Filter = T("图片与工程|*.png;*.webp;*.jpg;*.jpeg;*.bmp;*.jxl;*.pxsnip") };
                if (dlg.ShowDialog() == true)
                    Tutorial(LoadFile(dlg.FileName), false);
            });
        Add("屏幕取色", "HEX、HSL 与对比度", "取色", "#E26994", () => Capture("取色", false, 0, win));
        Add("离线取字", "从本地图片读取", "识别", "#3782DA", () => One(b => Recognize(b, false)));
        Add("像素测量", L("距离、角度与圆角", "Distances, angles and radii"), "箭头", "#0FA385", () => One(b => Measure(b)));
        Add("整个桌面", "包含所有显示器", "桌面", "#646BE6", () => Capture("桌面", false, 0, win));
        Add("剪贴板编辑", "打开已复制的图片", "画笔", "#BF65D4", PasteEdit);
        Add("像素年鉴", "本地统计与成就", "收藏", "#E7903E", Report);
        win.Host.Children.Add(Scroll(Pad(cells, 13, 6, 13, 20)));
        win.Show();
    }
    // 以色板和混色比例生成卡片主题色，避免白底截图缺乏层次。
    static Color Mix(Color a, Color b, double k) => Color.FromRgb((byte)(a.R * (1 - k) + b.R * k),
                                                                  (byte)(a.G * (1 - k) + b.G * k),
                                                                  (byte)(a.B * (1 - k) + b.B * k));
    // 渲染独立分享副本。可选配色纸、胶片、浏览器、设备、拍立得或纯净背景。
    static Bmp Compose(Bmp b, int style, int gap, string caption, Color[] palette, int offset)
    {
        int iw = b.PixelWidth, ih = b.PixelHeight;
        double unit = Clamp(Math.Max(iw, ih) / 920.0, .48, 4);
        int margin = (int)(unit * gap), head = style == 2 ? (int)(unit * 40) : style == 3 ? (int)(unit * 18) : 0;
        int foot = style == 0 || style == 4 ? (int)(unit * 82) : style == 3 ? (int)(unit * 30) : 0;
        int w = iw + 2 * margin, h = ih + 2 * margin + head + foot;
        Color one = palette[offset % palette.Length], two = palette[(offset + 2) % palette.Length];
        string start = Hex(Mix(one, Col("#E7E1FF"), .6)), end = Hex(Mix(two, Col("#B8DEFD"), .52));
        if (style >= 6)
            return ComposeFrame(b, style, gap, caption, start, end);
        return Draw(
            w, h,
            c =>
            {
                var bg = style == 1   ? Gradient("#201C38", "#393258")
                         : style == 4 ? Gradient("#FFFCF5", "#FFF6EC")
                                      : Gradient(start, end);
                c.DrawRectangle(bg, null, new Rect(0, 0, w, h));
                double r = style == 4 ? 0 : style == 3 ? 32 * unit : 13 * unit;
                var frame = new Rect(margin, margin, iw, ih + head);
                if (style != 4)
                {
                    for (int i = 16; i > 0; i--)
                    {
                        var shadow = frame;
                        shadow.Inflate(i * unit, i * unit);
                        shadow.Y += 9 * unit;
                        c.DrawRoundedRectangle(Paint("#04241643"), null, shadow, r + i * unit, r + i * unit);
                    }
                    c.DrawRoundedRectangle(
                        style == 3 ? Paint("#252338") : Brushes.White,
                        new Pen(style == 3 ? Paint("#232135") : Paint("#AAFFFFFF"), style == 3 ? 14 * unit : unit * 2), frame,
                        r, r);
                }
                if (style == 2)
                {
                    for (int i = 0; i < 3; i++)
                        c.DrawEllipse(Paint(new[] { "#FF6A67", "#FFBE49", "#40CE89" }[i]), null,
                                      new P(margin + (18 + i * 18) * unit, margin + 20 * unit), 5.3 * unit, 5.3 * unit);
                    c.DrawText(TextRun(caption, 13 * unit, Paint("#635D7A")), new P(margin + 90 * unit, margin + 11 * unit));
                }
                var pic = new Rect(margin, margin + head, iw, ih);
                c.PushClip(new RectangleGeometry(pic, r, r));
                c.DrawImage(b, pic);
                c.Pop();
                if (style == 0 || style == 4)
                {
                    var color = Contrast(Col(start), Col("#231F38")) > 3 || style == 4 ? Paint("#231F38") : Brushes.White;
                    var t = TextRun(caption, 22 * unit, color);
                    t.MaxTextWidth = Math.Max(8, iw - (style == 0 ? palette.Length * 36 * unit : 0));
                    t.MaxLineCount = 1;
                    t.Trimming = TextTrimming.CharacterEllipsis;
                    c.DrawText(t, new P(margin, margin + ih + 31 * unit));
                    if (style == 0)
                        for (int i = 0; i < palette.Length; i++)
                        {
                            var center = new P(w - margin - (i * 34 + 14) * unit, margin + ih + 46 * unit);
                            c.DrawEllipse(new SolidColorBrush(palette[(i + offset) % palette.Length]),
                                          new Pen(Brushes.White, 2 * unit), center, 13 * unit, 13 * unit);
                        }
                }
                if (style == 1)
                    for (int x = 12; x < w - 8; x += (int)(32 * unit))
                        foreach (double y in new[] { margin * .36, h - margin * .6 })
                            c.DrawRoundedRectangle(Paint("#F4EFDD"), null, new Rect(x, y, 16 * unit, 9 * unit), 2, 2);
                if (style == 3)
                    c.DrawRoundedRectangle(Brushes.White, null,
                                           new Rect(w * .4, margin + head + ih + 10 * unit, w * .2, 4 * unit), 2, 2);
            });
    }
    // 允许用户滚动色板、更改外框、补充标题，预览与输出共用合成结果。
    static void Cards(Bmp b, bool priv)
    {
        var win = new Shell("灵感卡片", 975, 700);
        var palette = Palette(b);
        var pic = new Image { Stretch = Stretch.Uniform };
        int index = 0, gap = 58, offset = 0;
        var caption = Input(DateTime.Now.ToString("yyyy.MM.dd") + T("   /   片刻"));
        var side = Stack(false);
        side.Width = 206;
        var styles = CardStyles;
        var small = Resize(b, Math.Min(1, 1200.0 / Math.Max(b.PixelWidth, b.PixelHeight)));
        // 预览只使用有限尺寸，避免拖动留白时对大图反复编码。
        void Render() => pic.Source = Compose(small, index, gap, caption.Text, palette, offset);
        // 用户确认时始终重新使用原图，预览的降采样不污染输出。
        void Send(string action) => Dispatch(new Doc(Compose(b, index, gap, caption.Text, palette, offset)), action, priv);
        side.Children.Add(Txt("画面配色", 17, Ink, true));
        var row = Stack(true);
        foreach (var c in palette)
        {
            var sw = Box(null, Hex(c), 9, 0, "White");
            sw.Width = sw.Height = 27;
            row.Children.Add(ButtonOf(sw, () => ShowColor(c, priv, false), Hex(c), 33));
        }
        side.Children.Add(Pad(row, 0, 10));
        side.Children.Add(Pad(Btn("换一组渐变",
                                  () =>
                                  {
                                      offset++;
                                      Render();
                                  },
                                  "魔法"),
                              0, 7));
        side.Children.Add(Pad(Txt("画框", 14, Muted, true), 0, 22, 0, 9));
        var selection = Choices(styles, styles[0],
                                s =>
                                {
                                    index = Array.IndexOf(styles, s);
                                    Render();
                                },
                                202);
        side.Children.Add(selection);
        var examples = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        var mini = Resize(b, Math.Min(1, 138.0 / Math.Max(b.PixelWidth, b.PixelHeight)));
        for (int i = 0; i < styles.Length; i++)
        {
            int key = i;
            var picture = new Image { Source = Compose(mini, key, 68, "", palette, 0), Stretch = Stretch.Uniform, Width = 58,
                                      Height = 42 };
            examples.Children.Add(ButtonOf(picture, () => selection.SelectedIndex = key, styles[key], 66, 49));
        }
        var browser = new Expander { Header = Txt(L("浏览样式", "View all styles"), 13, Muted, true), Content = examples,
                                     IsExpanded = false };
        side.Children.Add(Pad(browser, 0, 10));
        side.Children.Add(Pad(Txt("留白", 14, Muted, true), 0, 20, 0, 9));
        side.Children.Add(Range(18, 140, gap,
                                n =>
                                {
                                    gap = n;
                                    Render();
                                }));
        side.Children.Add(Pad(Txt("题签", 14, Muted, true), 0, 20, 0, 9));
        side.Children.Add(caption);
        // 连续编辑题签时合并渲染请求，输出前失焦会立即提交最后一个值。
        int revision = 0;
        caption.TextChanged += async (o, e) =>
        {
            int n = ++revision;
            await Task.Delay(180);
            if (n == revision && win.IsVisible)
                Render();
        };
        caption.LostFocus += (o, e) =>
        {
            revision++;
            Render();
        };
        caption.KeyDown += (o, e) =>
        {
            if (e.Key == Key.Enter)
                Render();
        };
        side.Children.Add(Pad(
            Stack(true, Btn("复制", () => Send("复制"), "复制"), Btn("导出卡片", () => Send("保存"), "导出", true)), 0, 32));
        Docked(win.Host, Pad(Box(Scroll(side), Paper, 15, 15), 0, 4, 18, 18), Dock.Right);
        win.Host.Children.Add(Pad(Box(pic, Paper, 15, 18), 18, 4, 14, 18));
        Render();
        win.Show();
    }
    // 打开冻结画面效果面板。点击设焦点；取消即丢弃副本，应用后保留独立滤镜参数。
    static void Play(Board board)
    {
        var w = new Shell("冻结画面 · 像素实验室", 945, 640);
        var d = board.D;
        var b = d.Base;
        var pic = new Image { Stretch = Stretch.Fill, Width = b.PixelWidth, Height = b.PixelHeight, Cursor = Cursors.Cross };
        string[] names = { "原图",   "像素世界",     "黑洞",   "液化漩涡", "万花筒", "四向镜像", "多重分身", "碎裂",
                           "水波纹", "保留点击颜色", "探照灯", "灰度",     "反色",   "亮度",     "对比度",   "饱和度",
                           "锐化",   "降噪",         "渐隐",   "橡皮擦",   "液化笔", "无限镜像", "透视",     "撕纸边缘" };
        int kind = d.S.Filter, x = d.S.Cx, y = d.S.Cy, strength = d.S.Strength;
        var small = Resize(b, Math.Min(1, 950.0 / Math.Max(b.PixelWidth, b.PixelHeight)));
        int tool = kind;
        var strokes = Json().Deserialize<List<Dab>>(Json().Serialize(d.S.Strokes));
        var redo = new Stack<Dab>();
        Dab pending = null;
        var cursor = new System.Windows.Shapes.Ellipse { Stroke = Brushes.White, StrokeThickness = 2,
                                                         IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        var stage = new Canvas { Width = b.PixelWidth, Height = b.PixelHeight, ClipToBounds = true };
        stage.Children.Add(pic);
        stage.Children.Add(cursor);
        var scale = small.PixelWidth / (double)b.PixelWidth;
        byte[] pixels = null;
        var writable = new WriteableBitmap(small.PixelWidth, small.PixelHeight, 96, 96, PixelFormats.Bgra32, null);
        // 只处理临时小图；重选效果、撤销与空格预览共用同一重算路径。
        void Update()
        {
            var frame = Warp(small, kind, (int)(x * scale), (int)(y * scale), strength);
            pic.Source = strokes.Count == 0 ? frame : Replay(frame, strokes, scale);
            pixels = null;
        }
        // 只在冻结副本按住时采样；离开边缘后夹紧坐标，不向底层应用传递输入。
        void DrawAt(P point)
        {
            var p = new P(Clamp(point.X, 0, b.PixelWidth - 1), Clamp(point.Y, 0, b.PixelHeight - 1));
            if (pending == null)
            {
                x = (int)p.X;
                y = (int)p.Y;
                Update();
                return;
            }
            var last = pending.Points.Count == 0 ? p : pending.Points.Last();
            if (pending.Points.Count > 0 && (last - p).Length < 1)
                return;
            pending.Points.Add(p);
            if (pixels == null)
                pixels = Raw((Bmp)pic.Source);
            StrokePixels(pixels, small.PixelWidth, small.PixelHeight, new P(last.X * scale, last.Y * scale),
                         new P(p.X * scale, p.Y * scale), pending.Radius * scale, pending.Erase);
            writable.WritePixels(new Int32Rect(0, 0, small.PixelWidth, small.PixelHeight), pixels, small.PixelWidth * 4, 0);
            pic.Source = writable;
        }
        pic.MouseLeftButtonDown += (o, e) =>
        {
            if (tool is 19 or 20)
            {
                if (strokes.Count >= 5000)
                    return;
                pending = new Dab { Radius = 4 + strength * 1.65, Erase = tool == 19 };
                strokes.Add(pending);
                redo.Clear();
            }
            pic.CaptureMouse();
            DrawAt(e.GetPosition(pic));
            e.Handled = true;
        };
        pic.MouseMove += (o, e) =>
        {
            var p = e.GetPosition(pic);
            if (tool is 19 or 20)
            {
                double r = 4 + strength * 1.65;
                cursor.Width = cursor.Height = r * 2;
                Canvas.SetLeft(cursor, p.X - r);
                Canvas.SetTop(cursor, p.Y - r);
                cursor.Visibility = Visibility.Visible;
            }
            if (pic.IsMouseCaptured)
                DrawAt(p);
        };
        pic.MouseLeave += (o, e) => cursor.Visibility = Visibility.Collapsed;
        pic.LostMouseCapture += (o, e) => pending = null;
        pic.MouseLeftButtonUp += (o, e) =>
        {
            if (pic.IsMouseCaptured)
            {
                DrawAt(e.GetPosition(pic));
                pic.ReleaseMouseCapture();
            }
        };
        // 只回退冻结画面内的笔画，确认前不影响主编辑器撤销历史。
        void UndoStroke(bool forward)
        {
            if (pending != null)
                return;
            if (forward && redo.Count > 0)
                strokes.Add(redo.Pop());
            if (!forward && strokes.Count > 0)
            {
                redo.Push(strokes.Last());
                strokes.RemoveAt(strokes.Count - 1);
            }
            Update();
        }
        w.Header.Children.Add(Tool("撤销", "撤销  Ctrl+Z", () => UndoStroke(false)));
        w.Header.Children.Add(Tool("重做", "重做  Ctrl+Y", () => UndoStroke(true)));
        w.Header.Children.Add(Btn(L("还原原图", "Reset"), () =>
                                                          {
                                                              kind = 0;
                                                              strokes.Clear();
                                                              redo.Clear();
                                                              Update();
                                                          }));
        w.PreviewKeyDown += (o, e) =>
        {
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is Key.Z or Key.Y)
            {
                UndoStroke(e.Key == Key.Y);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Space)
            {
                pic.Source = small;
                e.Handled = true;
            }
        };
        w.PreviewKeyUp += (o, e) =>
        {
            if (e.Key == Key.Space)
            {
                Update();
                e.Handled = true;
            }
        };
        var bar = Stack(true,
                        Choices(names, names[kind],
                                s =>
                                {
                                    tool = Array.IndexOf(names, s);
                                    if (tool is not(19 or 20))
                                        kind = tool;
                                    if (tool == 22)
                                    {
                                        x = (int)(b.PixelWidth * .84);
                                        y = (int)(b.PixelHeight * .29);
                                    }
                                    cursor.Visibility = Visibility.Collapsed;
                                    Update();
                                },
                                155),
                        Pad(Txt("强度", 13, Muted), 20, 0, 8),
                        Range(1, 100, strength,
                              n =>
                              {
                                  strength = n;
                                  Update();
                              }),
                        Pad(Txt(L("拖动焦点 · 空格看原图", "Drag focus · Hold Space for original"), 13, Muted), 20));
        Docked(w.Host,
               Pad(Pair(bar, Btn("应用到原图",
                                 () =>
                                 {
                                     board.Before();
                                     d.S.Cx = x;
                                     d.S.Cy = y;
                                     d.S.Filter = kind;
                                     d.S.Strokes = strokes;
                                     d.InvalidateEffect();
                                     d.S.Strength = strength;
                                     board.Sync(true);
                                     w.Close();
                                 },
                                 "完成", true)),
                   20, 2, 20, 16),
               Dock.Top);
        w.Host.Children.Add(Pad(Box(new Viewbox { Child = stage }, Paper, 16, 15), 20, 0, 20, 20));
        w.Owner = Window.GetWindow(board);
        Update();
        w.ShowDialog();
    }
    // 将第二幅图左上对齐，逐像素计算差异，尺寸不一致时明确标出边界。
    static Bmp Difference(Bmp a, Bmp b, int threshold) => Difference(a, b, threshold, out _);
    // 比较真实像素，返回标记图及变化像素数。尺寸不同时仅计算至少存在于一张图的像素。
    static Bmp Difference(Bmp a, Bmp b, int threshold, out long changed)
    {
        changed = 0;
        int w = Math.Max(a.PixelWidth, b.PixelWidth), h = Math.Max(a.PixelHeight, b.PixelHeight);
        var buf = new byte[Capacity(w, h)];
        var aa = Raw(a);
        var bb = Raw(b);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4, j = (y * a.PixelWidth + x) * 4, k = (y * b.PixelWidth + x) * 4;
                bool outside = x >= a.PixelWidth || x >= b.PixelWidth || y >= a.PixelHeight || y >= b.PixelHeight;
                if ((x >= a.PixelWidth || y >= a.PixelHeight) && (x >= b.PixelWidth || y >= b.PixelHeight))
                    continue;
                bool diff = outside;
                for (int n = 0; !diff && n < 4; n++)
                    diff = Math.Abs(aa[j + n] - bb[k + n]) > threshold;
                if (diff)
                    changed++;
                buf[i] = diff ? (byte)124 : (byte)(aa[j] / 3);
                buf[i + 1] = diff ? (byte)42 : (byte)(aa[j + 1] / 3);
                buf[i + 2] = diff ? (byte)255 : (byte)(aa[j + 2] / 3);
                buf[i + 3] = 255;
            }
        return Bitmap(w, h, buf);
    }
    // 前后滑块、透明叠层及差异图共用像素对齐的视口。
    static void Compare(Bmp[] pair)
    {
        var w = new Shell("时光对照", 950, 655);
        var a = pair[0];
        var b = pair[1];
        int width = Math.Max(a.PixelWidth, b.PixelWidth), height = Math.Max(a.PixelHeight, b.PixelHeight);
        var bottom = new Image { Source = a, Width = a.PixelWidth, Height = a.PixelHeight };
        var top = new Image { Source = b, Width = b.PixelWidth, Height = b.PixelHeight };
        var stage = new Canvas { Width = width, Height = height };
        stage.Children.Add(bottom);
        stage.Children.Add(top);
        var line = Box(null, "White", 0, 0, "");
        line.Height = height;
        line.Width = Math.Max(2, width / 350);
        stage.Children.Add(line);
        int[] values = { 50, 50, 16 };
        int mode = 0, revision = 0;
        string[] modes = { "滑动对比", "幽灵叠层", "像素差异" };
        var hint = Txt("", 13, Muted);
        var detail = Txt("", 13, Muted);
        var slider = Stack(true);
        Slider range = null;
        var status = Txt($"A  {a.PixelWidth} × {a.PixelHeight}     B  {b.PixelWidth} × {b.PixelHeight}", 12, Muted);
        var save = Btn("导出差异", () => Export(Difference(a, b, values[2])), "保存");
        // 仅在停止拖动后执行全分辨率比较。过期计算结果不能覆盖新模式。
        async void Update()
        {
            int gen = ++revision;
            int value = values[mode];
            line.Visibility = mode == 0 ? Visibility.Visible : Visibility.Collapsed;
            stage.Cursor = mode == 0 ? Cursors.SizeWE : Cursors.Arrow;
            Canvas.SetLeft(line, width * value / 100.0);
            top.Clip = mode == 0 ? new RectangleGeometry(new Rect(0, 0, width * value / 100.0, height)) : null;
            top.Opacity = mode == 1 ? value * .01 : 1;
            bottom.Visibility = mode == 2 ? Visibility.Hidden : Visibility.Visible;
            hint.Text = new[] { L("分界", "Split"), L("不透明度", "Opacity"), L("阈值", "Threshold") }[mode] + "   " + value +
                        (mode == 2 ? " / 255" : "%");
            detail.Text = mode == 0   ? L("在画面上拖动分界线", "Drag across the image to compare")
                          : mode == 1 ? L("调整图 B 的透明度", "Adjust the opacity of B")
                                      : T("正在生成预览…");
            save.IsEnabled = mode != 2;
            Bmp frame = b;
            if (mode == 2)
            {
                top.Source = null;
                await Task.Delay(95);
                if (gen != revision)
                    return;
                long delta = 0;
                frame = await Task.Run(() => Difference(a, b, value, out delta));
                if (gen != revision)
                    return;
                long count = (long)a.PixelWidth * a.PixelHeight + (long)b.PixelWidth * b.PixelHeight -
                             (long)Math.Min(a.PixelWidth, b.PixelWidth) * Math.Min(a.PixelHeight, b.PixelHeight);
                detail.Text = L($"变化像素  {delta:N0}  ·  {(double)delta/count:P2}",
                                $"Changed  {delta:N0} px  ·  {(double)delta/count:P2}");
                save.IsEnabled = true;
            }
            top.Source = frame;
            top.Width = frame.PixelWidth;
            top.Height = frame.PixelHeight;
        }
        // 每种模式保留自己的滑杆值和范围，差异阈值覆盖完整 8 位通道。
        void Mode(int n)
        {
            mode = n;
            slider.Children.Clear();
            range = Range(0, n == 2 ? 255 : 100, values[n],
                          v =>
                          {
                              values[mode] = v;
                              Update();
                          });
            range.Width = 205;
            System.Windows.Automation.AutomationProperties.SetName(range, T(modes[n]));
            slider.Children.Add(range);
            Update();
        }
        stage.Background = Brushes.Transparent;
        stage.MouseLeftButtonDown += (o, e) =>
        {
            if (mode == 0)
            {
                stage.CaptureMouse();
                range.Value = Math.Round(100 * e.GetPosition(stage).X / width);
            }
        };
        stage.MouseMove += (o, e) =>
        {
            if (stage.IsMouseCaptured)
                range.Value = Math.Round(100 * e.GetPosition(stage).X / width);
        };
        stage.MouseLeftButtonUp += (o, e) => stage.ReleaseMouseCapture();
        w.Closed += (o, e) => revision++;
        Docked(w.Host,
               Pad(Pair(Stack(true, Choices(modes, modes[0], s => Mode(Array.IndexOf(modes, s))), Pad(slider, 18),
                              Pad(hint, 16)),
                        save),
                   20, 0, 20, 12),
               Dock.Top);
        Docked(w.Host, Pad(Pair(detail, status), 25, 0, 25, 15), Dock.Bottom);
        Mode(0);
        w.Host.Children.Add(Pad(Box(new Viewbox { Child = stage }, Paper, 14, 12), 20, 0, 20, 20));
        w.Show();
    }
    // 先列出批量处理参数与冲突数，始终生成新文件，用户可中途停止。
    static void Batch()
    {
        var dlg = new OpenFileDialog { Filter = ImageTypes, Multiselect = true };
        if (dlg.ShowDialog() != true)
            return;
        using var folder = new F.FolderBrowserDialog();
        if (folder.ShowDialog() != F.DialogResult.OK)
            return;
        BatchWindow(dlg.FileNames, folder.SelectedPath);
    }
}
