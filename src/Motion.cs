// 截图后的短时动画。窗口不接收鼠标，下一次截图会立即取消它。
static partial class Px
{
    static Window flourish;
    static readonly string[] Motions = { "照片投递", "像素消散", "水波纹",   "拍立得",   "撕纸",
                                         "挖洞",     "磁吸收纳", "星光快门", "魔法选区", "随机" };
    // 按当前设置在指针旁播放一次短动画，不接触用户截图或无痕数据。
    static void Celebrate()
    {
        if ((cfg.Mode != "趣味" && cfg.Mode != "自定义") || !Animated || !cfg.FinishEffect)
            return;
        flourish?.Close();
        var rng = new Random();
        var mode = cfg.Animation == "随机" ? Motions[rng.Next(Motions.Length - 1)] : cfg.Animation;
        var canvas = new FinishArt { StyleName = mode, Width = 240, Height = 210, ClipToBounds = true };
        var win = flourish = new Window { WindowStyle = WindowStyle.None,
                                          AllowsTransparency = true,
                                          ShowActivated = false,
                                          Focusable = false,
                                          Background = Brushes.Transparent,
                                          ShowInTaskbar = false,
                                          IsHitTestVisible = false,
                                          Topmost = true,
                                          ResizeMode = ResizeMode.NoResize,
                                          Width = 240,
                                          Height = 210,
                                          Content = canvas };
        win.SourceInitialized += (o, e) =>
        {
            var h = new WindowInteropHelper(win).Handle;
            SetStyle(h, -20, new IntPtr(GetStyle(h, -20).ToInt64() | 32 | 0x8000000));
        };
        var pt = F.Cursor.Position;
        var area = F.Screen.FromPoint(pt).WorkingArea;
        win.Show();
        double scale = VisualTreeHelper.GetDpi(win).DpiScaleX;
        SetWindowPos(new WindowInteropHelper(win).Handle, new IntPtr(-1),
                     (int)Clamp(pt.X - 120 * scale, area.Left, area.Right - 240 * scale),
                     (int)Clamp(pt.Y - 125 * scale, area.Top, area.Bottom - 210 * scale), 0, 0, 0x11);
        // 只保留一个时钟，关闭或再次截图时同步释放事件。禁用过渡时不创建窗口。
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        var clock = Stopwatch.StartNew();
        double duration = Milliseconds(760);
        timer.Tick += (o, e) =>
        {
            if (flourish != win || clock.Elapsed.TotalMilliseconds >= duration || !Animated)
            {
                timer.Stop();
                if (win.IsVisible)
                    win.Close();
                return;
            }
            canvas.Phase = clock.Elapsed.TotalMilliseconds / duration;
            canvas.InvalidateVisual();
        };
        win.Closed += (o, e) =>
        {
            timer.Stop();
            clock.Stop();
            if (flourish == win)
                flourish = null;
        };
        timer.Start();
    }
    // 使用可配置的速度换算动画时长，物理积分与任务超时仍使用墙钟时间。
    static double Milliseconds(double ms) => ms * 100 / Clamp(cfg.Speed, 50, 200);
}
