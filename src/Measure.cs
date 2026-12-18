// 取色和测量工作台。所有推断仅基于当前合成像素，不读取其他应用的控件属性。
static partial class Px
{
    // 将用户选择的模板扩展为颜色值，不执行表达式、不解释文件路径。
    static string ColorText(Color c, string template) => (template ?? "{hex}")
                                                             .Replace("{hex}", Hex(c))
                                                             .Replace("{HEX}", Hex(c).TrimStart('#'))
                                                             .Replace("{r}", c.R.ToString())
                                                             .Replace("{g}", c.G.ToString())
                                                             .Replace("{b}", c.B.ToString())
                                                             .Replace("{a}", c.A.ToString());
    sealed class Probe
    {
        readonly byte[] pixels;
        readonly int w, h;
        // 固化一份独立的 BGRA 缓冲，交互时不反复复制整幅底图。
        public Probe(Bmp src)
        {
            pixels = Raw(src);
            w = src.PixelWidth;
            h = src.PixelHeight;
        }
        // 返回指定像素、通道的强度。边缘超界取最近有效像素。
        int Read(int x, int y, int c) => pixels[((int)Clamp(x, 0, w - 1) + (int)Clamp(y, 0, h - 1) * w) * 4 + c];
        // 以 RGB 最大差估计两点是否位于不同色块，用于间距与边界估算。
        int Gap(int x, int y, int u, int v)
        {
            int d = 0;
            for (int c = 0; c < 3; c++)
                d = Math.Max(d, Math.Abs(Read(x, y, c) - Read(u, v, c)));
            return d;
        }
        // 在指针两侧寻找最近高对比边界，返回像素位置；没有明显边缘时保留原点。
        public P Snap(P at, int radius = 7)
        {
            int x = (int)Clamp(Math.Round(at.X), 0, w - 1), y = (int)Clamp(Math.Round(at.Y), 0, h - 1);
            int bx = x, by = y;
            double peakX = 22, peakY = 22;
            for (int i = -radius; i <= radius; i++)
            {
                double dx = Gap(x + i, y, x + i - 1, y) / (1 + Math.Abs(i) * .4);
                double dy = Gap(x, y + i, x, y + i - 1) / (1 + Math.Abs(i) * .4);
                if (dx > peakX)
                {
                    peakX = dx;
                    bx = x + i;
                }
                if (dy > peakY)
                {
                    peakY = dy;
                    by = y + i;
                }
            }
            return new P(bx, by);
        }
        // 从选中点沿四轴寻找颜色突变，返回其所在连贯色带的宽度和高度。
        public Rect Band(P at)
        {
            int x = (int)Clamp(at.X, 0, w - 1), y = (int)Clamp(at.Y, 0, h - 1);
            int left = x, right = x, top = y, bottom = y;
            while (left > 0 && Gap(x, y, left - 1, y) < 24)
                left--;
            while (right < w - 1 && Gap(x, y, right + 1, y) < 24)
                right++;
            while (top > 0 && Gap(x, y, x, top - 1) < 24)
                top--;
            while (bottom < h - 1 && Gap(x, y, x, bottom + 1) < 24)
                bottom++;
            return new Rect(left, top, right - left + 1, bottom - top + 1);
        }
        // 对 RGB 各通道拟合一阶平面，返回斜率最大的通道方向；纯色不伪造渐变角度。
        public double? GradientAngle(Rect area)
        {
            double largest = 0, angle = 0;
            if (area.Width < 2 || area.Height < 2)
                return null;
            for (int channel = 0; channel < 3; channel++)
            {
                double x = 0, y = 0;
                for (int i = -12; i <= 12; i++)
                    for (int j = -12; j <= 12; j++)
                    {
                        int value = Read((int)(Center(area).X + i * area.Width / 25),
                                         (int)(Center(area).Y + j * area.Height / 25), channel);
                        x += value * i;
                        y += value * j;
                    }
                if (Math.Abs(x) + Math.Abs(y) < 1500)
                    continue;
                x /= area.Width;
                y /= area.Height;
                double slope = x * x + y * y;
                if (slope <= largest)
                    continue;
                largest = slope;
                angle = Math.Atan2(y, x) * 180 / Math.PI;
            }
            return largest < .0001 ? (double?)null : (angle + 360) % 360;
        }
        // 对矩形左上角逐行寻找实色起点，根据圆弧半径的最小残差给出估值。
        public int Radius(Rect box)
        {
            int x = (int)box.X, y = (int)box.Y;
            int n = (int)Math.Min(256, Math.Min(box.Width, box.Height) * .5);
            if (n < 3)
                return 0;
            int best = 0;
            double score = double.MaxValue;
            int[] width = new int[n];
            for (int j = 0; j < n; j++)
                while (width[j] < n && Gap(x + width[j], y + j, x + n, y + n) > 38)
                    width[j]++;
            for (int r = 0; r <= n; r++)
            {
                double sum = 0;
                for (int j = 0; j < n; j++)
                {
                    double expected = j >= r ? 0 : r - Math.Sqrt(Math.Max(0, r * r - (r - j - .5) * (r - j - .5)));
                    sum += Math.Abs(expected - width[j]);
                }
                if (sum < score)
                {
                    best = r;
                    score = sum;
                }
            }
            return best;
        }
    }

    // 画布始终以原始图像边界坐标保存两个点，缩放和平移只改变显示映射。
    sealed class RulerPlane : FrameworkElement
    {
        public readonly Bmp Source;
        public readonly Probe Data;
        public P A, B;
        public bool GridOn, SnapOn = true;
        public Action Refresh;
        double zoom = 1;
        Vector pan;
        P prior;
        int moving;
        public bool FocusB = true;
        // 根据源图初始化量尺和吸附缓存，不更改输入像素。
        public RulerPlane(Bmp b)
        {
            Source = b;
            Data = new Probe(b);
            ClipToBounds = true;
            Focusable = true;
            Cursor = Cursors.Cross;
            A = new P(Math.Floor(b.PixelWidth * .2), Math.Floor(b.PixelHeight * .25));
            B = new P(Math.Floor(b.PixelWidth * .8), Math.Floor(b.PixelHeight * .75));
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        }
        double W => Source.PixelWidth;
        double H => Source.PixelHeight;
        public double Scale => Math.Max(.001, Math.Min((ActualWidth - 56) / W, (ActualHeight - 56) / H)) * zoom;
        P Corner => new P(14 + (ActualWidth - W * Scale) * .5, 14 + (ActualHeight - H * Scale) * .5) + pan;
        // 在显示和原图之间转换坐标，变换只在绘制时进行。
        public P Screen(P pt) => Corner + new Vector(pt.X * Scale, pt.Y *Scale);
        // 将指针位置转换成最近的像素边界；允许量到最右和最下边缘。
        P Inverse(P pt)
        {
            var v = (pt - Corner) / Scale;
            return new P(Clamp(Math.Round(v.X), 0, W), Clamp(Math.Round(v.Y), 0, H));
        }
        // 根据活动端点、轴向锁和边缘开关，更新测量并通知详情面板。
        public void Place(P pt, bool axis = false, bool allowSnap = false)
        {
            var anchor = FocusB ? A : B;
            if (allowSnap && SnapOn && pt.X > 0 && pt.X < W && pt.Y > 0 && pt.Y < H)
                pt = Data.Snap(pt, (int)Clamp(7 / Scale, 1, 16));
            if (axis)
            {
                var d = pt - anchor;
                if (Math.Abs(d.X) > Math.Abs(d.Y))
                    pt.Y = anchor.Y;
                else
                    pt.X = anchor.X;
            }
            pt = new P(Clamp(Math.Round(pt.X), 0, W), Clamp(Math.Round(pt.Y), 0, H));
            if (FocusB)
                B = pt;
            else
                A = pt;
            Refresh?.Invoke();
            InvalidateVisual();
        }
        // 复位显示框，不重置测量值。
        public void Fit()
        {
            zoom = 1;
            pan = new Vector();
            InvalidateVisual();
        }
        // 按下左键调整就近端点或重建测距，按中键拖动视口。
        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left && e.ChangedButton != MouseButton.Middle)
                return;
            prior = e.GetPosition(this);
            Focus();
            CaptureMouse();
            e.Handled = true;
            if (e.ChangedButton == MouseButton.Middle)
            {
                moving = 2;
                Cursor = Cursors.Hand;
                return;
            }
            moving = 1;
            double da = (Screen(A) - prior).Length, db = (Screen(B) - prior).Length;
            FocusB = db <= da;
            if (Math.Min(da, db) > 12)
            {
                FocusB = false;
                Place(Inverse(prior), false, true);
                FocusB = true;
            }
            Place(Inverse(prior), Keyboard.Modifiers.HasFlag(ModifierKeys.Shift), true);
        }
        // 拖拽过程中根据输入更新测量或偏移，避免释放鼠标后继续跟随。
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!IsMouseCaptured)
                return;
            P p = e.GetPosition(this);
            if (moving == 2)
            {
                pan += p - prior;
                prior = p;
                LimitPan();
                InvalidateVisual();
            }
            else if (moving == 1)
                Place(Inverse(p), Keyboard.Modifiers.HasFlag(ModifierKeys.Shift), true);
        }
        // 保留至少 24 个显示单元的图像在工作区，避免迷失视口。
        void LimitPan()
        {
            double x = Math.Max(0, (ActualWidth + W * Scale) * .5 - 42),
                   y = Math.Max(0, (ActualHeight + H * Scale) * .5 - 42);
            pan.X = Clamp(pan.X, -x, x);
            pan.Y = Clamp(pan.Y, -y, y);
        }
        // 结束手势，释放工作区的捕获状态。
        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            moving = 0;
            Cursor = Cursors.Cross;
            ReleaseMouseCapture();
        }
        // 以鼠标为锚点连续缩放，放大后依旧指向同一个源像素。
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            var p = e.GetPosition(this);
            var v = (p - Corner) / Scale;
            zoom = Clamp(zoom * Math.Pow(1.22, e.Delta / 120d), 1, Math.Max(48, 48 * zoom / Scale));
            pan += p - (Corner + v * Scale);
            LimitPan();
            InvalidateVisual();
            e.Handled = true;
        }
        // 方向键按像素微调当前端点，Shift 加速，空格切换端点。
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Space)
            {
                FocusB = !FocusB;
                InvalidateVisual();
                e.Handled = true;
                return;
            }
            if (e.Key < Key.Left || e.Key > Key.Down)
                return;
            int n = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
            Place((FocusB ? B : A) + new Vector(e.Key == Key.Left    ? -n
                                                : e.Key == Key.Right ? n
                                                                     : 0,
                                                e.Key == Key.Up     ? -n
                                                : e.Key == Key.Down ? n
                                                                    : 0));
            e.Handled = true;
        }
        // 在原图上绘制自适应刻度、网格、参考线和读数。测量标记不会混入截图。
        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 36 || h < 36)
                return;
            dc.DrawRectangle(Paint(Pane), null, new Rect(0, 0, w, h));
            dc.PushClip(new RectangleGeometry(new Rect(28, 28, w - 28, h - 28)));
            dc.DrawImage(Source, new Rect(Corner, new Size(W * Scale, H * Scale)));
            var grid = new Pen(Paint("#609A9AAA"), 1);
            int pitch = 1;
            while (pitch * Scale < 50)
                pitch *= pitch.ToString().StartsWith("2") ? 5 : 2;
            // 只枚举当前可见范围的刻度，限制大图高倍率时每帧的工作量。
            void Ticks(bool horizontal, bool labels, int step)
            {
                double first = horizontal ? Corner.X : Corner.Y, end = horizontal ? w : h, limit = horizontal ? W : H;
                for (int i = (int)Math.Max(0, Math.Ceiling((28 - first) / Scale / step) * step);
                     i <= limit && first + i * Scale < end; i += step)
                {
                    double x = first + i * Scale;
                    if (labels)
                    {
                        dc.DrawLine(grid, horizontal ? new P(x, 21) : new P(21, x), horizontal ? new P(x, 28) : new P(28, x));
                        if (!horizontal)
                            dc.PushTransform(new RotateTransform(-90, 4, x));
                        dc.DrawText(TextRun(i.ToString(), 11, Paint(Muted), "Segoe UI"),
                                    horizontal ? new P(x + 2, 4) : new P(4, x + 2));
                        if (!horizontal)
                            dc.Pop();
                    }
                    else
                        dc.DrawLine(grid, horizontal ? new P(x, 28) : new P(28, x), horizontal ? new P(x, h) : new P(w, x));
                }
            }
            if (GridOn)
            {
                int stride = Scale >= 10 ? 1 : Math.Max(1, pitch / 5);
                Ticks(true, false, stride);
                Ticks(false, false, stride);
            }
            var a = Screen(A);
            var b = Screen(B);
            var accent = Paint("#7454F3");
            var line = new Pen(Brushes.White, 1.4);
            var dashed = new Pen(Paint("#138DAD"), 1) { DashStyle = DashStyles.Dash };
            foreach (var p in new[] { a, b })
            {
                dc.DrawLine(dashed, new P(28, p.Y), new P(w, p.Y));
                dc.DrawLine(dashed, new P(p.X, 28), new P(p.X, h));
            }
            dc.DrawRectangle(Paint("#227454F3"), null, new Rect(a, b));
            dc.DrawLine(new Pen(Brushes.White, 4), a, b);
            dc.DrawLine(new Pen(accent, 2), a, b);
            foreach (var p in new[] { a, b })
            {
                double r = (FocusB ? p == b : p == a) ? 7 : 5;
                dc.DrawEllipse(accent, line, p, r, r);
            }
            var mid = Center(new Rect(a, b));
            var label = TextRun($"{(A-B).Length:0.##} px", 12, Brushes.White, "Segoe UI");
            var xy = new P(mid.X - label.Width * .5, mid.Y - 26);
            dc.DrawRoundedRectangle(Paint("#EA30274A"), null, new Rect(xy.X - 7, xy.Y - 4, label.Width + 14, 24), 6, 6);
            dc.DrawText(label, xy);
            dc.Pop();
            Ticks(true, true, pitch);
            Ticks(false, true, pitch);
        }
    }

    // 创建并显示像素测量工作区。仅从捕获入口传入屏幕原点，其他图像不推测屏幕位置。
    static Shell Measure(Bmp b, bool priv = false, P? origin = null)
    {
        var win = new Shell("像素测量", 1060, 720);
        var plane = new RulerPlane(b);
        var direction = Txt("", 14, Accent, true);
        var length = Txt("", 24, Ink, true);
        var gap = Txt("", 13);
        var logical = Txt("", 13, Muted);
        var absolute = Txt("", 12, Muted);
        var radius = Input("", 68);
        var angle = Input("", 68);
        var coords = Enumerable.Range(0, 4)
                         .Select(
                             _ => Input("", 86))
                         .ToArray();
        var dpi = Input("96", 68);
        var colorButtons = Stack(true);
        var grid = new CheckBox { Content = L("网格", "Grid"), Foreground = Paint(Ink),
                                  VerticalAlignment = VerticalAlignment.Center };
        var edge = new CheckBox { Content = L("边缘吸附", "Snap to edges"), Foreground = Paint(Ink),
                                  VerticalAlignment = VerticalAlignment.Center, IsChecked = true };
        grid.Click += (o, e) =>
        {
            plane.GridOn = grid.IsChecked == true;
            plane.InvalidateVisual();
        };
        edge.Click += (o, e) => plane.SnapOn = edge.IsChecked == true;
        // 在原图像素和逻辑尺寸之间换算，未完成的数值保持为空，避免错误显示。
        void Units()
        {
            var d = plane.B - plane.A;
            logical.Text = double.TryParse(dpi.Text, out double v) && v >= 1 && v <= 10000
                               ? $"{Math.Abs(d.X)*96/v:0.##} × {Math.Abs(d.Y)*96/v:0.##} DIP   ·   {d.Length*25.4/v:0.##} mm"
                               : L("请输入有效 DPI", "Enter a valid DPI");
        }
        dpi.TextChanged += (o, e) => Units();
        // 根据所选矩形更新读数、拟合值及两个端点色。手动修订会一直保留到下次移动。
        plane.Refresh = () =>
        {
            P a = plane.A, c = plane.B;
            var d = c - a;
            var r = new Rect(a, c);
            var band = plane.Data.Band(c);
            length.Text = $"{d.Length:0.##} px";
            direction.Text = $"{r.Width} × {r.Height} px    ·    {(Math.Atan2(d.Y,d.X)*180/Math.PI+360)%360:0.#}°";
            gap.Text = L("B 点色带", "Band at B") + $"   {band.Width} × {band.Height} px";
            if (origin.HasValue)
            {
                var abs = origin.Value + (Vector)c;
                absolute.Text = L("屏幕 B", "Screen B") + $"   {abs.X}, {abs.Y}";
            }
            int index = 0;
            foreach (double v in new[] { a.X, a.Y, c.X, c.Y })
                coords[index++].Text = v.ToString();
            radius.Text = plane.Data.Radius(r).ToString();
            angle.Text = plane.Data.GradientAngle(r)?.ToString("0.#") ?? "—";
            Units();
        };
        // 键入任一坐标后按回车或失焦提交，失效的坐标会回退到上一数值。
        void Commit(int i)
        {
            if (!int.TryParse(coords[i].Text, out int n))
            {
                plane.Refresh();
                return;
            }
            plane.FocusB = i >= 2;
            P old = plane.FocusB ? plane.B : plane.A;
            if ((i % 2 == 0 ? old.X : old.Y) == n)
                return;
            plane.Place(i % 2 == 0 ? new P(n, old.Y) : new P(old.X, n));
        }
        for (int i = 0; i < 4; i++)
        {
            int slot = i;
            var field = coords[i];
            field.ToolTip = (i < 2 ? "A" : "B") + (i % 2 == 0 ? " · X" : " · Y");
            field.LostKeyboardFocus += (o, e) => Commit(slot);
            field.KeyDown += (o, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    Commit(slot);
                    plane.Focus();
                    e.Handled = true;
                }
            };
        }
        // 点击端点标志按真实像素打开取色，不将来源误标为桌面合成色。
        void PickAt(P p) => ShowColor(Sample(b, (int)p.X, (int)p.Y), priv, false);
        foreach (var color in Palette(b).Take(6))
        {
            var dot = Box(null, Hex(color), 7, 0, "");
            dot.Width = dot.Height = 28;
            colorButtons.Children.Add(ButtonOf(dot, () => ShowColor(color, priv, false), Hex(color), 37));
        }
        var right = Stack(
            false, Txt(L("两点距离", "Distance"), 13, Muted), length, Pad(direction, 0, 2, 0, 15),
            Pair(Btn("A", () => PickAt(plane.A), "取色"), Stack(true, coords[0], Pad(coords[1], 5))),
            Pair(Btn("B", () => PickAt(plane.B), "取色"), Stack(true, coords[2], Pad(coords[3], 5))), absolute,
            Pad(gap, 0, 12, 0, 11), Pair(Txt(L("像素密度", "Resolution") + " · DPI"), dpi), Pad(logical, 0, 5, 0, 12),
            Pair(Txt(L("渐变方向估计  °", "Gradient estimate  °")), angle),
            Pad(Pair(Txt(L("左上圆角估计  px", "Corner estimate  px")), radius), 0, 6, 0, 10),
            Pad(Txt(L("图片配色", "Image palette"), 13, Muted), 0, 3), colorButtons,
            Pad(Btn(L("复制测量数据", "Copy measurements"),
                    () =>
                    {
                        string s =
                            $"A {plane.A.X},{plane.A.Y} → B {plane.B.X},{plane.B.Y}\n{length.Text}   {direction.Text}\n{gap.Text}\n{logical.Text}\nDPI {dpi.Text}   ∠ {angle.Text}°   R {radius.Text} px";
                        if (origin.HasValue)
                            s += "\n" + absolute.Text;
                        CopyText(s, priv);
                    },
                    "复制", true),
                0, 14));
        var side = Box(Scroll(right), Paper, 16, 17);
        side.Width = 295;
        var root = new DockPanel();
        Docked(root, Pad(side, 14), Dock.Right);
        var head = Pair(Stack(true, Pad(edge, 0, 0, 16), grid), Btn(L("适合窗口", "Fit"), plane.Fit, "适合窗口"));
        Docked(root, Pad(head, 0, 0, 0, 8), Dock.Top);
        var help = Txt(L("拖动两点测量 · Shift 锁轴 · 滚轮缩放 · 中键平移 · 空格切换端点 · 方向键微调",
                         "Drag to measure · Shift locks axis · Scroll to zoom · Middle drag to pan · Space switches point " +
                         "· Arrows nudge"),
                       12, Muted);
        help.TextWrapping = TextWrapping.Wrap;
        Docked(root, Pad(help, 0, 10), Dock.Bottom);
        root.Children.Add(Box(plane, Pane, 12, 4));
        win.Host.Children.Add(Pad(root, 18, 0, 18, 18));
        plane.Refresh();
        win.Show();
        plane.Focus();
        return win;
    }
}
