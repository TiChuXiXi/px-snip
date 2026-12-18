// 所有业务窗口共用的阴影与轮廓。阴影位于独立的穿透层，实际窗口、选区和贴图尺寸都不含投影。
static partial class Px
{
    // 传入窗口、属性、整型值和长度，返回系统状态。旧系统不支持圆角时保留直角轮廓。
    [DllImport("dwmapi")]
    static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int value, int bytes);

    sealed class Depth
    {
        readonly Window target;
        readonly bool pin;
        readonly DrawingVisual halo = new();
        HwndSource shadow, front;
        bool placing, visible, focused;
        int width, height;
        double scale;
        public IntPtr Handle => shadow?.Handle ?? IntPtr.Zero;
        public bool Visible => visible;
        public static int Live { get; private set; }
        // 订阅指定窗口的可见性、激活与关闭事件，无后台线程。贴图使用较短投影。
        public Depth(Window owner, bool pinned = false)
        {
            target = owner;
            pin = pinned;
            owner.SourceInitialized += (o, e) =>
            {
                front = HwndSource.FromHwnd(new WindowInteropHelper(owner).Handle);
                front.AddHook(Track);
                if (!pin)
                {
                    int corner = 2;
                    DwmSetWindowAttribute(front.Handle, 33, ref corner, 4);
                }
                Refresh();
            };
            owner.IsVisibleChanged += (o, e) => Refresh();
            owner.StateChanged += (o, e) => Refresh();
            owner.Activated += (o, e) => Refresh();
            owner.Deactivated += (o, e) => Refresh();
            owner.Closed += (o, e) =>
            {
                if (front != null && !front.IsDisposed)
                    front.RemoveHook(Track);
                front = null;
                Release();
            };
        }
        // 监听尺寸、层叠顺序和 DPI 的改变。所有消息继续交还 WPF，阴影永远不抢焦点。
        IntPtr Track(IntPtr hwnd, int message, IntPtr w, IntPtr l, ref bool handled)
        {
            if (message == 0x47 || message == 0x2E0 || message == 0x31A)
                Refresh();
            return IntPtr.Zero;
        }
        // 释放本窗口专用合成源，无返回值；重复清理安全。
        void Release()
        {
            if (shadow == null)
                return;
            visible = false;
            var old = shadow;
            shadow = null;
            old.Dispose();
            Live--;
        }
        // 用逻辑坐标绘制环境阴影及短程接触阴影。以四边和四角渐变环绕，中心保持透明。
        public static void Render(DrawingContext c, Rect frame, bool active, bool small, bool dark, double opacity = 1)
        {
            double strength = (active ? 1 : .68) * (dark ? 1.35 : 1) * opacity;
            // 输入边缘、扩散半径、垂直偏移、峰值。仅绘制环带，避免给透明贴图本身染色。
            void LayerShadow(double spread, double drop, double peak)
            {
                double corner = small ? 4 : 8;
                var inner = frame;
                inner.Inflate(-corner, -corner);
                if (inner.IsEmpty || inner.Width < 1 || inner.Height < 1)
                    return;
                double len = spread + corner;
                var stops = new GradientStopCollection();
                for (int i = 0; i <= 20; i++)
                {
                    double p = i / 20.0;
                    double t = Math.Max(0, (p * len - corner) / spread);
                    double a = peak * strength * Math.Exp(-4.8 * t * t) * (1 - t);
                    stops.Add(new GradientStop(Color.FromArgb((byte)Clamp(Math.Round(a * 255), 0, 255), 16, 13, 35), p));
                }
                stops.Freeze();
                // 指定渐变方向及覆盖矩形，绘制一条边，四条直边仅各需一个绘制指令。
                void EdgeStrip(Rect r, P from, P to) => c.DrawRectangle(new LinearGradientBrush(stops, from, to), null, r);
                double x = inner.Left, y = inner.Top + drop, r = inner.Right, b = inner.Bottom + drop;
                EdgeStrip(new Rect(x - len, y, len, inner.Height), new P(1, 0), new P());
                EdgeStrip(new Rect(r, y, len, inner.Height), new P(), new P(1, 0));
                EdgeStrip(new Rect(x, y - len, inner.Width, len), new P(0, 1), new P());
                EdgeStrip(new Rect(x, b, inner.Width, len), new P(), new P(0, 1));
                foreach (int i in new[] { 0, 1 })
                    foreach (int j in new[] { 0, 1 })
                    {
                        var center = new P(i, j);
                        var brush = new RadialGradientBrush(stops) { Center = center, GradientOrigin = center, RadiusX = 1,
                                                                     RadiusY = 1 };
                        c.DrawRectangle(brush, null, new Rect(i == 1 ? x - len : r, j == 1 ? y - len : b, len, len));
                    }
            }
            var limit = frame;
            limit.Inflate(45, 45);
            var clip = new GeometryGroup { FillRule = FillRule.EvenOdd };
            clip.Children.Add(new RectangleGeometry(limit));
            clip.Children.Add(new RectangleGeometry(frame, small ? 3 : 7, small ? 3 : 7));
            c.PushClip(clip);
            LayerShadow(small ? 16 : 30, small ? 3 : 7, small ? .17 : .19);
            LayerShadow(small ? 5 : 8, 1, .145);
            c.Pop();
        }
        double alpha;
        bool night;
        // 将柔影置于宿主正后方，使用物理坐标避免双屏偏移。纯平移只移动窗口，不重建几何。
        public void Refresh()
        {
            if (placing || front == null || front.IsDisposed)
                return;
            placing = true;
            try
            {
                IntPtr h = front.Handle;
                if (!target.IsVisible || target.WindowState != WindowState.Normal || IsIconic(h) ||
                    SystemParameters.HighContrast || !GetWindowRect(h, out var b) || b.r <= b.l || b.b <= b.t)
                {
                    if (visible)
                        SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x97);
                    visible = false;
                    return;
                }
                double dpi = VisualTreeHelper.GetDpi(target).DpiScaleX;
                int gap = (int)Math.Ceiling((pin ? 21 : 40) * dpi);
                int w = b.r - b.l + 2 * gap, ht = b.b - b.t + 2 * gap;
                if ((long)w * ht > 26000000)
                {
                    Release();
                    return;
                }
                if (shadow == null)
                {
                    var p = new HwndSourceParameters("px-snip-depth") {
                        // Popup、ToolWindow、NoActivate 和 Transparent，既不截获鼠标也不出现在任务切换中。
                        WindowStyle = unchecked((int)0x80000000),
                        ExtendedWindowStyle = 0x080000A0,
                        UsesPerPixelOpacity = true,
                        PositionX = b.l - gap,
                        PositionY = b.t - gap,
                        Width = w,
                        Height = ht
                    };
                    shadow = new HwndSource(p);
                    shadow.CompositionTarget.BackgroundColor = Colors.Transparent;
                    shadow.RootVisual = halo;
                    Live++;
                }
                bool dark = Dark;
                if (!visible || width != w || height != ht || focused != target.IsActive || scale != dpi || night != dark ||
                    alpha != target.Opacity)
                {
                    width = w;
                    height = ht;
                    focused = target.IsActive;
                    scale = dpi;
                    night = dark;
                    alpha = target.Opacity;
                    using var c = halo.RenderOpen();
                    Render(c, new Rect(gap / dpi, gap / dpi, (w - 2 * gap) / dpi, (ht - 2 * gap) / dpi), focused, pin, night,
                           alpha);
                }
                visible = SetWindowPos(Handle, h, b.l - gap, b.t - gap, w, ht, 0x250);
            }
            catch (System.ComponentModel.Win32Exception)
            {
                Release();
            }
            finally
            {
                placing = false;
            }
        }
    }
}