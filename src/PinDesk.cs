// 贴图工作区。没有运动时卸载共享时钟，恢复栈只引用有限数量的普通贴图。
static partial class Px
{
    static readonly LinkedList<(Bmp image, double left, double top, double width, double opacity, int material, bool locked,
                                bool onTop, double unfolded)> closedPins = new();
    static Shell pinDesk;
    static readonly Stopwatch pinClock = new();
    static double remainder;
    static DispatcherTimer pinTimer;
    static DispatcherTimer ticker => pinTimer ??=
        new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(12) };
    // 清空当前速度和形变，不改变位置或图像。供用户暂停、捕获与退出调用。
    static void Halt()
    {
        ticker.Stop();
        ticker.Tick -= TickPins;
        foreach (var p in pins)
            p.Stop();
    }
    // 读取实际经过的时间，分割为最多 12 步以避免切换窗口或挂起后产生大跳跃。
    static void TickPins(object sender, EventArgs args)
    {
        if (!Simulate || capture != null || preparing)
        {
            Halt();
            return;
        }
        remainder += Math.Min(.05, pinClock.Elapsed.TotalSeconds);
        pinClock.Restart();
        var visible = pins.Where(p => p.IsVisible && !p.IsMouseCaptured && !p.Passing).ToArray();
        var bodies = visible.Select(p => p.body).ToArray();
        // 只有物理像素发生变化、刚从休眠唤醒或存在碰撞冲量时才提交窗口位置。
        var atStart = bodies.Select(b => b.Bounds.TopLeft).ToArray();
        const double dt = 1.0 / 240;
        while (remainder >= dt)
        {
            Body.Step(bodies, dt, cfg.Gravity, cfg.Collisions);
            remainder -= dt;
        }
        for (int i = 0; i < visible.Length; i++)
        {
            var b = bodies[i];
            var at = atStart[i];
            if (!b.Fixed && (Math.Round(at.X) != Math.Round(b.Bounds.X) || Math.Round(at.Y) != Math.Round(b.Bounds.Y) ||
                             b.Shock.Length > 0))
                visible[i].Present();
        }
        if (!bodies.Any(b => b.Active))
        {
            // 只停止刚体时钟，已交给纸面传播的波纹可以自然衰减。
            ticker.Stop();
            ticker.Tick -= TickPins;
        }
    }
    // 用户投掷或启用重力后唤醒物理时钟。保持已有贴图的瞬时速度。
    static void RunPins(bool all = false)
    {
        if (!Simulate || capture != null || preparing)
        {
            Halt();
            return;
        }
        foreach (var p in pins.Where(p => p.IsVisible && !p.IsMouseCaptured && !p.Passing))
        {
            if (!p.body.Active)
                p.ReadBounds();
            if (all && cfg.Gravity)
                p.body.Launch(p.body.Speed);
        }
        if (ticker.IsEnabled || !pins.Any(p => p.body.Active))
            return;
        pinClock.Restart();
        remainder = 0;
        ticker.Tick += TickPins;
        ticker.Start();
    }
    // 保存普通贴图的最近关闭状态。上限八张且总原始像素内存不超过 128 MiB。
    static void Remember(Pin p)
    {
        if (exiting || p.Private)
            return;
        closedPins.AddFirst((p.Source, p.Left, p.Top, p.Width, p.Opacity, p.body.Material, p.body.Fixed, p.Topmost,
                             p.Folded ? p.OpenWidth : 0));
        while (closedPins.Count > 8 || closedPins.Sum(a => (long)a.image.PixelWidth * a.image.PixelHeight * 4) > 134217728)
            closedPins.RemoveLast();
    }
    // 恢复最近关闭的普通贴图，屏幕布局改变后自动带回可用区域。
    static void Revive()
    {
        if (closedPins.Count == 0)
        {
            Notify("还没有可恢复的贴图");
            return;
        }
        var a = closedPins.First.Value;
        var p = new Pin(a.image) { WindowStartupLocation = WindowStartupLocation.Manual, Left = a.left, Top = a.top,
                                   Opacity = a.opacity };
        p.body.Material = a.material;
        p.Scale(a.width);
        p.Topmost = a.onTop;
        p.RestoreFold(a.unfolded);
        if (a.locked)
            p.ToggleLock();
        closedPins.RemoveFirst();
        p.Show();
        p.Snap();
        RefreshPins();
    }
    // 按当前显示器工作区分配不重叠的格位，等比缩放并暂停重力以保持排列。
    static void ArrangePins()
    {
        if (cfg.Gravity)
            suspended = true;
        Halt();
        var area = F.Screen.FromPoint(F.Cursor.Position).WorkingArea;
        int cols = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(pins.Count * area.Width / (double)area.Height)));
        int rows = Math.Max(1, (int)Math.Ceiling((double)pins.Count / cols));
        double w = (double)area.Width / cols, h = (double)area.Height / rows;
        int i = 0;
        foreach (var p in pins.ToArray())
        {
            p.Show();
            p.Pass(false);
            p.Flatten();
            p.Position(area.Left + (i % cols) * w, area.Top + (i / cols) * h);
            double dpi = VisualTreeHelper.GetDpi(p).DpiScaleX;
            p.Scale(Math.Min((w - 24) / dpi, 4 + ((h - 24) / dpi - 4) * p.Source.PixelWidth / p.Source.PixelHeight));
            p.Position(area.Left + ((i % cols) + .5) * w - p.Width * dpi / 2,
                       area.Top + ((i / cols) + .5) * h - p.Height * dpi / 2);
            p.ReadBounds();
            i++;
        }
        RefreshPins();
    }
    // 刷新打开的管理窗口。关闭过程中不再创建新控件。
    static void RefreshPins()
    {
        if (!exiting)
            pinDesk?.Refresh?.Invoke();
    }
    // 从托盘或工作台管理所有贴图。无痕条目只显示状态，不创建缩略图。
    static void PinDesk()
    {
        if (Wake(pinDesk))
            return;
        var w = pinDesk = new Shell("贴图管理", 915, 595) { Topmost = true };
        w.Deactivated += (o, e) => w.Topmost = false;
        w.Activated += (o, e) => w.Topmost = true;
        w.Closed += (o, e) => pinDesk = null;
        w.Refresh = () =>
        {
            w.Host.Children.Clear();
            var top = new WrapPanel();
            top.Children.Add(Btn(L("截图并贴图", "Capture & pin"), () => Capture("快速贴图", false, 0, w), "截图", true));
            top.Children.Add(Btn("剪贴板贴图", PastePin, "贴图"));
            top.Children.Add(Btn(pins.Any(p => p.IsVisible) ? "全部隐藏" : "全部显示", TogglePins, "无痕"));
            top.Children.Add(Btn("平铺", ArrangePins, "工具"));
            top.Children.Add(Btn("找回贴图", Rescue));
            var revive = Btn("撤销关闭", Revive, "撤销");
            revive.IsEnabled = closedPins.Any();
            top.Children.Add(revive);
            top.Children.Add(Btn("物理设置", () => Settings("实验室"), "设置"));
            Docked(w.Host, Pad(top, 20, 6, 20, 14), Dock.Top);
            // 在同一页控制运动，显式指出为何处于暂停状态。
            var state = Txt(!Animated      ? L("系统或应用已减少动态效果", "Motion disabled by system or app")
                            : !cfg.Physics ? L("拖动定位", "Manual positioning")
                            : suspended    ? L("已暂停", "Paused")
                            : cfg.Gravity  ? L("重力开启", "Gravity on")
                                           : L("惯性开启", "Inertia on"),
                            13, Muted);
            var motion = Btn(L("惯性", "Inertia"),
                             () =>
                             {
                                 cfg.Physics = !cfg.Physics;
                                 suspended = false;
                                 RunPins(true);
                                 SaveCfg();
                                 RefreshPins();
                             },
                             "箭头", cfg.Physics);
            var collide = Btn("贴图碰撞",
                              () =>
                              {
                                  cfg.Collisions = !cfg.Collisions;
                                  SaveCfg();
                                  RefreshPins();
                              },
                              "对比", cfg.Collisions && cfg.Physics);
            var gravity = Btn("重力堆叠",
                              () =>
                              {
                                  cfg.Gravity = !cfg.Gravity;
                                  suspended = false;
                                  Halt();
                                  RunPins(true);
                                  SaveCfg();
                                  RefreshPins();
                              },
                              "保存", cfg.Gravity && cfg.Physics);
            motion.IsEnabled = Animated;
            collide.IsEnabled = gravity.IsEnabled = Animated && cfg.Physics;
            var pause = Btn(suspended ? "继续运动" : "暂停运动", () =>
                                                                 {
                                                                     suspended = !suspended;
                                                                     RunPins(true);
                                                                     RefreshPins();
                                                                 });
            pause.IsEnabled = cfg.Physics && Animated;
            Docked(w.Host,
                   Pad(Box(Pair(Stack(true, Pad(motion, 0, 0, 5), Pad(collide, 0, 0, 5), Pad(gravity, 0, 0, 5), pause),
                                Pad(state, 8, 0, 8)),
                           Paper, 13, 9),
                       20, 0, 20, 13),
                   Dock.Top);
            Docked(w.Host,
                   Pad(Pair(Txt(L("滚轮缩放 · Ctrl + 滚轮调透明度 · 双击编辑",
                                  "Scroll to zoom   ·   Ctrl + scroll for opacity   ·   Double-click to edit"),
                                13, Muted),
                            Txt(L($"共 {pins.Count} 张", $"{pins.Count} pins"), 13, Muted)),
                       24, 8, 24, 12),
                   Dock.Bottom);
            var list = Stack(false);
            if (pins.Count == 0)
                list.Children.Add(Pad(Txt(L("还没有贴图。复制图片或文字后，点击「剪贴板贴图」。",
                                            "Copy an image or text, then choose Pin clipboard."),
                                          16, Muted),
                                      12, 32));
            foreach (var p in pins.ToArray())
            {
                var preview =
                    p.Private ? Icon("无痕", 30, Muted) : new Image { Source = p.Source, Stretch = Stretch.Uniform };
                var frame = Box(preview, Pane, 8, 3);
                frame.Width = 86;
                frame.Height = 58;
                var name = p.Private ? T("无痕贴图") : $"{p.Source.PixelWidth} × {p.Source.PixelHeight} px";
                var meta = p.Opacity.ToString("P0") + "   ·   " + T(p.IsVisible ? "显示" : "隐藏") +
                           (p.Passing ? "   ·   " + T("穿透") : "");
                var text = Stack(false, Txt(name, 15, Ink, true), Pad(Txt(meta, 12, Muted), 0, 5));
                text.VerticalAlignment = VerticalAlignment.Center;
                var material = Choices(Materials, Materials[p.body.Material],
                                       s =>
                                       {
                                           p.body.Material = Array.IndexOf(Materials, s);
                                           RefreshPins();
                                       },
                                       112);
                System.Windows.Automation.AutomationProperties.SetName(material, T("材质"));
                var buttons = Stack(true, Pad(material, 0, 0, 10),
                                    Btn(p.IsVisible ? "隐藏" : "显示",
                                        () =>
                                        {
                                            if (p.IsVisible)
                                                p.Hide();
                                            else
                                                p.Show();
                                            RefreshPins();
                                        }),
                                    Btn("定位",
                                        () =>
                                        {
                                            p.Show();
                                            p.Pass(false);
                                            p.Snap();
                                            p.Activate();
                                            RefreshPins();
                                        }),
                                    Btn(p.body.Fixed ? "解锁" : "锁定", p.ToggleLock), Tool("更多", "更多操作", p.Options),
                                    Tool("关闭", "关闭贴图", p.Close));
                list.Children.Add(Pad(Box(Pair(Stack(true, frame, Pad(text, 16)), buttons), Paper, 12, 12), 0, 0, 0, 9));
            }
            w.Host.Children.Add(Scroll(Pad(list, 20, 0, 20, 4)));
        };
        w.Refresh();
        w.Show();
    }
}
