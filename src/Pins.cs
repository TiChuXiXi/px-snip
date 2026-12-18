// 用户主动生成的浮动贴图和桌面宠物。无痕内容不投递恢复缓存。
static partial class Px
{
    static List<Pin> pins = new();
    static Window pet;
    static bool petHidden;
    static Action<string> petReact;
    // 对宠物的临时隐藏状态只保存在本次进程，重新显示不重置位置。
    static void TogglePet()
    {
        petHidden = !petHidden;
        if (petHidden)
            pet?.Hide();
        else if (capture == null && !preparing)
            pet?.Show();
        TrayMenu();
    }
    // 访问窗口扩展样式以启用或禁用鼠标穿透，返回当前或旧样式。
    [DllImport("user32", EntryPoint = "GetWindowLongPtrW")]
    static extern IntPtr GetStyle(IntPtr hwnd, int index);
    [DllImport("user32", EntryPoint = "SetWindowLongPtrW")]
    static extern IntPtr SetStyle(IntPtr hwnd, int index, IntPtr value);
    // 将剪贴板内容作为独立置顶窗口显示，不写截图历史。
    static void PastePin() => PastePin(false);
    // 无痕工作台的剪贴板贴图沿用无痕规则，不进入统计或恢复。
    static void PastePin(bool priv)
    {
        var b = FromClipboard(true);
        if (b != null)
        {
            new Pin(b, priv).Show();
            if (!priv)
                ShowBadge(Record(null, true));
        }
    }
    // 统一切换全部贴图的可见性，隐藏时停止物理模拟。
    static void TogglePins()
    {
        Halt();
        bool hide = pins.Any(p => p.IsVisible);
        foreach (var p in pins)
            if (hide)
                p.Hide();
            else
                p.Show();
        RefreshPins();
    }
    // 解除穿透并将窗口依次排回主屏幕。
    static void Rescue()
    {
        Halt();
        suspended = cfg.Gravity;
        int i = 0;
        foreach (var p in pins)
        {
            p.Show();
            p.Pass(false);
            p.Left = 60 + (i % 12) * 32;
            p.Top = 60 + (i % 12) * 30;
            p.Opacity = 1;
            if (p.body.Fixed)
                p.ToggleLock();
            i++;
        }
        RefreshPins();
    }
    // 在退出时原子替换贴图恢复清单，禁用后立即删除清单。
    static void StorePins()
    {
        db.Tx(() =>
              {
                  db.Q("DELETE FROM pins");
                  if (cfg.RestorePins)
                      foreach (var p in pins.Where(p => !p.Private))
                          db.Q(
                              "INSERT INTO pins(x,y,w,opacity,png,material,locked,openwidth,ontop) VALUES(?,?,?,?,?,?,?,?,?)",
                              (int)p.Left, (int)p.Top, (int)p.Width, (int)(p.Opacity * 100), Png(p.Source), p.body.Material,
                              p.body.Fixed ? 1 : 0, p.Folded ? (int)p.OpenWidth : 0, p.Topmost ? 1 : 0);
              });
    }
    // 恢复上次退出时的贴图，单张损坏不妨碍启动。
    static void Restore()
    {
        if (!cfg.RestorePins)
            return;
        foreach (var r in db.Q("SELECT x,y,w,opacity,png,material,locked,openwidth,ontop FROM pins"))
            try
            {
                var p =
                    new Pin(Decode((byte[])r[4])) { WindowStartupLocation = WindowStartupLocation.Manual, Left = (long)r[0],
                                                    Top = (long)r[1], Opacity = Clamp((long)r[3] * .01, .12, 1) };
                p.Scale((long)r[2]);
                p.body.Material = (int)Clamp((long)r[5], 0, 4);
                p.Topmost = (long)r[8] != 0;
                p.RestoreFold((long)r[7]);
                if ((long)r[6] != 0)
                    p.ToggleLock();
                p.Show();
                p.Snap();
            }
            catch
            {
                Notify("一张贴图未能恢复");
            }
    }
    partial class Pin : Window
    {
        public Bmp Source;
        public bool Private;
        public bool Passing;
        public readonly Body body = new();
        public readonly Depth depth;
        readonly Image img = new() { Stretch = Stretch.Fill };

        readonly Border surface;
        readonly StackPanel strip = Stack(true);
        readonly Stopwatch watch = Stopwatch.StartNew();

        D.Point initial;
        double originX, originY, expanded;
        IntPtr Handle => new WindowInteropHelper(this).Handle;
        // 根据图像及隐私来源构建窗口，注册输入和生命周期事件，不写历史。
        public Pin(Bmp source, bool priv = false)
        {
            Source = source;
            Private = priv;
            body.Material = cfg.Material;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            Title = "px-snip · " + T(priv ? "无痕贴图" : "贴图");
            Topmost = true;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            img.Source = source;
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            strip.Children.Add(Tool("复制", "复制  Ctrl+C", () => Send("复制"), false, 31));
            strip.Children.Add(Tool("画笔", "编辑  E", () => Edit(), false, 31));
            strip.Children.Add(Tool("更多", "更多操作", Options, false, 31));
            strip.Children.Add(Tool("关闭", "关闭贴图", Close, false, 31));
            var controls = Box(strip, Pane, 9, 2);
            controls.HorizontalAlignment = HorizontalAlignment.Right;
            controls.VerticalAlignment = VerticalAlignment.Top;
            controls.Visibility = Visibility.Collapsed;
            layers = Layer(img, Pad(controls, 5, 5, 5, 5));
            surface = Box(layers, Pane, 4, 1, priv ? "#FF8669" : Accent);
            surface.ClipToBounds = true;
            surface.RenderTransformOrigin = new P(.5, .5);

            Content = surface;
            depth = new Depth(this, true);
            Scale(Math.Min(820, source.PixelWidth + 4));
            // 鼠标离开、抛掷或小尺寸下自动收起浮条，避免挡住主要内容。
            void Reveal() => controls.Visibility =
                IsMouseOver && !IsMouseCaptured && !body.Active && ActualWidth >= 170 && ActualHeight >= 86
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            MouseEnter += (o, e) => Reveal();
            MouseLeave += (o, e) => Reveal();
            SizeChanged += (o, e) => Reveal();
            LostMouseCapture += (o, e) =>
            {
                sheet?.Drop();
                Reveal();
            };
            Deactivated += (o, e) =>
            {
                if (IsMouseCaptured)
                {
                    ReleaseMouseCapture();
                    Snap();
                }
            };
            Loaded += (o, e) =>
            {
                if (!pins.Contains(this))
                    pins.Add(this);
                ReadBounds();
                // 连续贴图时错开初始位置，避免刚创建的窗口把上一张完全挡住。
                if (WindowStartupLocation == WindowStartupLocation.CenterScreen && pins.Count > 1)
                {
                    int offset = ((pins.Count - 1) % 9) * 27;
                    body.Bounds.Offset(offset * body.Scale, offset * body.Scale);
                    body.Contain();
                    Present();
                }
                if (cfg.Gravity)
                    RunPins(true);
                RefreshPins();
            };
            Closed += (o, e) =>
            {
                Stop();
                pins.Remove(this);
                Remember(this);
                if (cfg.Gravity && Simulate && !exiting)
                    RunPins(true);
                RefreshPins();
            };
            IsVisibleChanged += (o, e) =>
            {
                if (!IsVisible)
                    Stop();
            };
            MouseWheel += (o, e) =>
            {
                Stop();
                if (Keyboard.Modifiers == ModifierKeys.Control)
                    Opacity = Clamp(Opacity + Math.Sign(e.Delta) * .05, .12, 1);
                else if (!body.Fixed)
                {
                    Flatten();
                    ZoomAt(e.GetPosition(this), Math.Pow(1.12, e.Delta / 120.0));
                }
                depth.Refresh();
                RefreshPins();
                e.Handled = true;
            };
            MouseLeftButtonDown += (o, e) =>
            {
                if (e.ClickCount == 2)
                {
                    if (expanded > 0)
                        Fold();
                    else
                        Edit();
                    return;
                }
                if (body.Fixed)
                    return;
                Stop();
                ReadBounds();
                originX = body.Bounds.X;
                originY = body.Bounds.Y;
                initial = F.Cursor.Position;
                gesture.Begin(initial, watch.Elapsed.TotalSeconds);
                pivot = e.GetPosition(this);
                pressWidth = Width;
                scaling = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
                if (scaling)
                    Flatten();
                else
                    BeginFlex(pivot);
                CaptureMouse();
                if (cfg.Gravity && Simulate)
                    RunPins(true);
                Reveal();
            };
            MouseMove += (o, e) =>
            {
                if (!IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed)
                    return;
                var at = F.Cursor.Position;
                if (scaling)
                {
                    double sign = pivot.X > pressWidth / 2 ? 1 : -1;
                    Scale(pressWidth + sign * (at.X - initial.X) / body.Scale);
                    Position(sign > 0 ? originX : originX + (pressWidth - Width) * body.Scale, originY);
                    return;
                }
                var prior = body.Bounds;
                Position(originX + at.X - initial.X, originY + at.Y - initial.Y);
                var velocity = gesture.Add(at, watch.Elapsed.TotalSeconds, body.Scale);
                Pull(velocity);
                // 按住 Alt 允许精确重叠对比。拖动过程中只推动同一工作区内开放碰撞的普通窗口。
                if (Simulate && cfg.Collisions && pins.Count > 1 && !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
                {
                    ReadBounds();
                    PushOthers(prior, velocity);
                }
            };
            MouseLeftButtonUp += (o, e) =>
            {
                if (!IsMouseCaptured)
                    return;
                ReleaseMouseCapture();
                body.Rest();
                sheet?.Drop();
                ReadBounds();
                if (scaling)
                {
                    scaling = false;
                    Snap();
                    RefreshPins();
                    return;
                }
                var now = watch.Elapsed.TotalSeconds;
                var v = gesture.Release(F.Cursor.Position, now, body.Scale);
                if (Simulate && cfg.ShakeFold && gesture.Shaken(now))
                {
                    Fold();
                    return;
                }
                // 只在主动开启、快速向外抛且半张图已越界时关闭；无痕内容禁止手势关闭。
                if (Simulate && cfg.ThrowClose && !Private && (long)Source.PixelWidth * Source.PixelHeight <= 33554432 &&
                    v.Length > 1450 * body.Scale && !body.Room.Contains(Center(body.Bounds)) &&
                    Vector.Multiply(v, Center(body.Bounds) - Center(body.Room)) > 0)
                {
                    Close();
                    Notify(L("已关闭贴图 · 在贴图管理中撤销", "Pin closed · Undo in Pins"));
                    return;
                }
                if (Simulate && (cfg.Gravity || v.Length > 230 * body.Scale))
                {
                    body.Launch(v);
                    RunPins();
                }
                else
                    Snap(true);
            };
            MouseRightButtonUp += (o, e) => Options();
            KeyDown += (o, e) =>
            {
                if (e.Key == Key.Escape)
                    Close();
                else if (e.Key == Key.O)
                    Recognize(Source, Private);
                else if (e.Key == Key.E)
                    Edit();
                else if (e.Key == Key.C)
                    Send("复制");
                else if (e.Key == Key.S)
                    Send("保存");
                else if (e.Key == Key.L)
                    ToggleLock();
                else if (e.Key == Key.Space)
                    Stop();
                else if (e.Key == Key.D0 && !body.Fixed)
                {
                    Stop();
                    Flatten();
                    ResizeAtCenter(Source.PixelWidth + 4);
                }
                else if (!body.Fixed && e.Key >= Key.Left && e.Key <= Key.Down)
                {
                    Stop();
                    ReadBounds();
                    int d = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
                    body.Bounds.Offset(e.Key == Key.Left    ? -d
                                       : e.Key == Key.Right ? d
                                                            : 0,
                                       e.Key == Key.Up     ? -d
                                       : e.Key == Key.Down ? d
                                                           : 0);
                    body.Contain();
                    Present();
                }
            };
        }
        // 将指定的上个位置与鼠标速度传给刚体求解器。静止邻居只读一次原生位置，触碰后开始运动。
        public void PushOthers(Rect prior, Vector velocity)
        {
            if (!Simulate || !cfg.Collisions || body.Fixed || Passing)
                return;
            var targets =
                pins.Where(p => p != this && p.IsVisible && !p.Passing && !p.IsMouseCaptured && !p.body.Fixed).ToArray();
            foreach (var other in targets)
                if (!other.body.Active)
                    other.ReadBounds();
            if (!body.Sweep(targets.Select(p => p.body).ToArray(), prior, velocity))
                return;
            foreach (var other in targets)
                if (other.body.Active)
                    other.Present();
            RunPins();
        }
        // 按目标逻辑宽度等比缩放，横纵尺寸都限于所在工作区。仅改变窗口。
        public void Scale(double width)
        {
            var room = Handle == IntPtr.Zero ? SystemParameters.WorkArea : Room();
            double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            double ratio = (double)Source.PixelHeight / Source.PixelWidth;
            double available = Math.Min(room.Width / dpi - 16, (room.Height / dpi - 16) / ratio);
            double w = Clamp(width - 4, Math.Min(20, available), available);
            Width = w + 4;
            Height = Math.Max(5, w * ratio + 4);
        }
        // 给定指针局部位置及比例，缩放时保持指针下像素不动并约束到屏幕。
        void ZoomAt(P pos, double factor)
        {
            ReadBounds();
            double x = Width, y = Height;
            Scale((Width - 4) * factor + 4);
            Position(Clamp(body.Bounds.X + pos.X * (1 - Width / x) * body.Scale, body.Room.X,
                           body.Room.Right - Width * body.Scale),
                     Clamp(body.Bounds.Y + pos.Y * (1 - Height / y) * body.Scale, body.Room.Y,
                           body.Room.Bottom - Height * body.Scale));
        }
        // 返回当前显示器的物理工作区域，支持负坐标显示器。
        Rect Room()
        {
            var r = F.Screen.FromHandle(Handle).WorkingArea;
            return new Rect(r.X, r.Y, r.Width, r.Height);
        }
        // 从原生窗口同步坐标、DPI 和工作区给求解器，无返回值。
        public void ReadBounds()
        {
            if (!GetWindowRect(Handle, out var r))
                return;
            body.Bounds = new Rect(r.l, r.t, r.r - r.l, r.b - r.t);
            body.Room = Room();
            body.Scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        }
        // 将窗口移动到给定桌面像素位置，保持层级和当前输入焦点。
        public void Position(double x, double y) => SetWindowPos(Handle, IntPtr.Zero, (int)Math.Round(x), (int)Math.Round(y),
                                                                 0, 0, 0x15);
        // 提交物理帧。只收缩撞击轴，不裁切、栅格化或修改原图。
        public void Present()
        {
            if (!folding)
                Position(body.Bounds.X, body.Bounds.Y);
            if (body.Shock.Length > 60 && Simulate && !Folded && !body.Fixed && !folding)
            {
                Surface().Impact(body.Shock / body.Scale);
                WakeSurface();
            }
            body.Shock = new Vector();
        }
        // 停止当前贴图的运动并还原外框比例，原图保持不变。
        public void Stop()
        {
            body.Rest();
            ResetFlex();
        }
        // 切换位置锁定；锁定贴图作为碰撞静态障碍物。
        public void ToggleLock()
        {
            Stop();
            body.Fixed = !body.Fixed;
            if (cfg.Gravity && !body.Fixed)
                RunPins(true);
            surface.BorderBrush = Paint(body.Fixed ? Muted : Private ? "#FF8669" : Accent);
            RefreshPins();
        }
        // 拖近边界和相邻贴图时自动对齐，Alt 临时绕开磁吸，但始终可从屏内取回。
        public void Snap(bool keepFlex = false)
        {
            if (keepFlex)
                body.Rest();
            else
                Stop();
            ReadBounds();
            var r = body.Bounds;
            if (cfg.Magnet && !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
            {
                double bestX = 13 * body.Scale, bestY = bestX;
                // 逐个比较备选的边距，优先最近而非最后遇到的贴图。
                void Accept(double x, double y)
                {
                    double dx = Math.Abs(x - body.Bounds.X), dy = Math.Abs(y - body.Bounds.Y);
                    if (dx < bestX)
                    {
                        bestX = dx;
                        r.X = x;
                    }
                    if (dy < bestY)
                    {
                        bestY = dy;
                        r.Y = y;
                    }
                }
                Accept(body.Room.Left, body.Room.Top);
                Accept(body.Room.Right - r.Width, body.Room.Bottom - r.Height);
                foreach (var other in pins.Where(p => p != this && p.IsVisible && !p.body.Active))
                {
                    other.ReadBounds();
                    var a = other.body.Bounds;
                    var near = a;
                    near.Inflate(14 * body.Scale, 14 * body.Scale);
                    if (!near.IntersectsWith(r))
                        continue;
                    Accept(a.Left, a.Top);
                    Accept(a.Right - r.Width, a.Bottom - r.Height);
                    Accept(a.Left - r.Width - 6, a.Top - r.Height - 6);
                    Accept(a.Right + 6, a.Bottom + 6);
                }
            }
            body.Bounds = r;
            body.Contain();
            Present();
        }
        // 设置穿透并停止运动。托盘管理器始终可解除。
        public void Pass(bool enabled)
        {
            Stop();
            long value = GetStyle(Handle, -20).ToInt64();
            SetStyle(Handle, -20, new IntPtr(enabled ? value | 32 : value & ~32));
            Passing = enabled;
        }
        // 调用同一对象编辑器，可选裁剪模式，显式提交时才替换此贴图。
        void Edit(bool crop = false)
        {
            Stop();
            var editor = new Editor(new Doc(Source), Private);
            if (crop)
                editor.board.Pick("裁剪");
            editor.Header.Children.Insert(0, Btn("更新贴图",
                                                 () =>
                                                 {
                                                     if (!pins.Contains(this))
                                                     {
                                                         Notify("贴图已关闭");
                                                         return;
                                                     }
                                                     Replace(editor.board.D.Render());
                                                     Notify("已更新贴图");
                                                 },
                                                 "贴图", true));
            editor.Show();
        }
        // 将指定动作交给独立输出通道，禁止重复写入历史。
        void Send(string action) => Dispatch(new Doc(Source), action, Private, false);
        // 用新图替换窗口显示，更新大小与管理界面，不改动图库原件。
        void Replace(Bmp image)
        {
            Stop();
            Source = image;
            img.Source = image;
            sheet?.SetImage(image);
            Flatten();
            Scale(Width);
            RefreshPins();
        }
        // 生成当前贴图操作菜单。材质只应用于此窗口，物理全局开关在设置管理。
        public void Options()
        {
            Stop();
            Menu(Item("复制    Ctrl+C", () => Send("复制")), Item("另存    Ctrl+S", () => Send("保存")),
                 Item("编辑    E", () => Edit()), Item("裁剪", () => Edit(true)),
                 Item("像素测量", () => Px.Measure(Source, Private)), Item("离线取字    O", () => Recognize(Source, Private)),
                 null, Item(Topmost ? "取消置顶" : "置顶", () => Topmost = !Topmost),
                 Item(body.Fixed ? "解锁" : "锁定", ToggleLock), Item(expanded > 0 ? "展开" : "折叠", Fold),
                 Item(Passing ? "解除穿透" : "鼠标穿透 · 托盘可找回",
                      () =>
                      {
                          Pass(!Passing);
                          RefreshPins();
                      }),
                 Item("透明度 · Ctrl + 滚轮",
                      () =>
                      {
                          Opacity = Opacity < 1 ? 1 : .55;
                          RefreshPins();
                      }),
                 Item("顺时针旋转", () => Replace(Turn(Source, 90))), Item("水平翻转", () => Replace(Turn(Source, 0, true))),
                 Item("恢复原始比例",
                      () =>
                      {
                          if (!body.Fixed)
                          {
                              Stop();
                              Flatten();
                              ResizeAtCenter(Source.PixelWidth + 4);
                          }
                      }),
                 Item(T("材质") + "  ·  " + T(Materials[body.Material]),
                      () => Menu(Materials
                                     .Select((s, i) => Item(s,
                                                            () =>
                                                            {
                                                                body.Material = i;
                                                                RefreshPins();
                                                            }))
                                     .ToArray())),
                 Item("贴图管理", PinDesk), null, Item("关闭贴图    Esc", Close));
        }
    }
    // 按设置创建桌宠并恢复可见位置。拖动时仅写位置，点击时才触发单独可静音的应答。
    static void PetState()
    {
        pet?.Close();
        petReact = null;
        pet = null;
        petHidden = false;
        if (!cfg.Pet || cfg.Mode == "极简")
            return;
        var actor = new Familiar();
        var area = SystemParameters.WorkArea;
        var w = pet =
            new Window { Width = actor.Width * cfg.PetScale / 100,
                         Height = actor.Height * cfg.PetScale / 100,
                         Left = area.Right - actor.Width * cfg.PetScale / 100 - 25,
                         Top = area.Bottom - actor.Height * cfg.PetScale / 100 - 25,
                         Background = Brushes.Transparent,
                         WindowStyle = WindowStyle.None,
                         AllowsTransparency = true,
                         Topmost = true,
                         ResizeMode = ResizeMode.NoResize,
                         ShowInTaskbar = false,
                         ShowActivated = false,
                         Content = new Viewbox { Child = actor },
                         Cursor = Cursors.Hand,
                         ToolTip = L("轻点互动 · 双击截图 · 拖动搬家 · 右键动作",
                                     "Click to play · Double-click to capture · Drag to move · Right-click for actions") };
        // 用物理坐标记忆跨屏位置。显示器被拔除后退回主屏工作区。
        w.Loaded += (o, e) =>
        {
            if (cfg.PetX >= int.MinValue && cfg.PetX < int.MaxValue && cfg.PetY >= int.MinValue && cfg.PetY < int.MaxValue &&
                F.Screen.AllScreens.Any(s => s.WorkingArea.Contains(new D.Point((int)cfg.PetX + 80, (int)cfg.PetY + 70))))
                SetWindowPos(new WindowInteropHelper(w).Handle, IntPtr.Zero, (int)cfg.PetX, (int)cfg.PetY, 0, 0, 0x15);
        };
        petReact = action =>
        {
            if (!w.IsVisible || !Animated || capture != null || preparing)
                return;
            actor.React(action switch { "放大镜" => Pose.Read, "压缩" => Pose.Press, "回收" => Pose.Recycle,
                                        "截图" => Pose.Peek,
                                        _ => Pose.Carry });
        };
        w.Closed += (o, e) => actor.Power(false);
        w.MouseEnter += (o, e) =>
        {
            if (actor.State == Pose.Sleep && Animated)
                actor.React(Pose.Peek);
        };
        int taps = 0;
        bool dragging = false;
        D.Point origin = new(), prior = new();
        Bounds start = new();
        var dragClock = Stopwatch.StartNew();
        // 越过桌面拖拽阈值后才开始移动。原生物理坐标保证跨屏没有逻辑像素跳变。
        w.MouseLeftButtonDown += (o, e) =>
        {
            if (e.ClickCount == 2)
            {
                Capture();
                return;
            }
            if (!GetWindowRect(new WindowInteropHelper(w).Handle, out start))
                return;
            origin = prior = F.Cursor.Position;
            dragging = false;
            dragClock.Restart();
            w.CaptureMouse();
            e.Handled = true;
        };
        w.MouseMove += (o, e) =>
        {
            if (!w.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed)
                return;
            var p = F.Cursor.Position;
            if (!dragging)
            {
                if (Math.Abs(p.X - origin.X) + Math.Abs(p.Y - origin.Y) < 5)
                    return;
                dragging = true;
                if (Animated)
                    actor.React(Pose.Drag);
            }
            actor.Swing((p.X - prior.X) / Math.Max(.008, dragClock.Elapsed.TotalSeconds));
            dragClock.Restart();
            prior = p;
            SetWindowPos(new WindowInteropHelper(w).Handle, IntPtr.Zero, start.l + p.X - origin.X, start.t + p.Y - origin.Y,
                         0, 0, 0x15);
        };
        w.MouseLeftButtonUp += (o, e) =>
        {
            if (!w.IsMouseCaptured)
                return;
            w.ReleaseMouseCapture();
            e.Handled = true;
            if (!dragging)
            {
                if (actor.Bat(e.GetPosition(actor)))
                    return;
                if (Animated)
                    actor.React((++taps % 4) switch {
                        0 => Pose.Spin,
                        2 => Pose.Pounce,
                        3 => Pose.Snap,
                        _ => Pose.Wave
                    });
                if (!cfg.PetMute)
                    System.Media.SystemSounds.Asterisk.Play();
            }
            else
            {
                var handle = new WindowInteropHelper(w).Handle;
                if (GetWindowRect(handle, out var r))
                {
                    var room = F.Screen.FromHandle(handle).WorkingArea;
                    cfg.PetX = Clamp(r.l, room.Left, room.Right - (r.r - r.l));
                    cfg.PetY = Clamp(r.t, room.Top, room.Bottom - (r.b - r.t));
                    SetWindowPos(handle, IntPtr.Zero, (int)cfg.PetX, (int)cfg.PetY, 0, 0, 0x15);
                    SaveCfg();
                }
                if (Animated)
                    actor.React(Pose.Peek);
            }
        };
        w.LostMouseCapture += (o, e) =>
        {
            if (actor.State == Pose.Drag)
                actor.React(Pose.Idle);
        };
        w.MouseRightButtonUp += (o, e) => Menu(
            Item("打开工作台", Home), Item("取色", () => Capture("取色")), Item("截图", () => Capture()), null,
            Item(L("动作演示", "Actions"), () => Menu(Item(L("探头", "Peek"), () => actor.Demonstrate(Pose.Peek)),
                                                      Item(L("挥手", "Wave"), () => actor.Demonstrate(Pose.Wave)),
                                                      Item(L("携图", "Carry"), () => actor.Demonstrate(Pose.Carry)),
                                                      Item(L("仔细观察", "Inspect"), () => actor.Demonstrate(Pose.Read)),
                                                      Item(L("回收", "Recycle"), () => actor.Demonstrate(Pose.Recycle)),
                                                      Item(L("压缩", "Compress"), () => actor.Demonstrate(Pose.Press)),
                                                      Item(L("蹭蹭", "Nuzzle"), () => actor.Demonstrate(Pose.Nuzzle)),
                                                      Item(L("洗脸", "Groom"), () => actor.Demonstrate(Pose.Groom)),
                                                      Item(L("伸展", "Stretch"), () => actor.Demonstrate(Pose.Stretch)),
                                                      Item(L("线球", "Yarn"), () => actor.Demonstrate(Pose.Pounce)),
                                                      Item(L("拍照动作", "Camera pose"), () => actor.Demonstrate(Pose.Snap)),
                                                      Item(L("庆祝", "Celebrate"), () => actor.Demonstrate(Pose.Spin)),
                                                      Item(L("打盹", "Nap"), () => actor.Demonstrate(Pose.Sleep)))),
            Item(L("显示大小", "Size"),
                 () => Menu(new[] { 70, 85, 100, 125, 150, 200 }
                                .Select(scale => Item((cfg.PetScale == scale ? "✓  " : "") + scale + "%",
                                                      () =>
                                                      {
                                                          cfg.PetScale = scale;
                                                          SaveCfg();
                                                          PetState();
                                                      }))
                                .ToArray())),
            Item(cfg.PetMute ? L("开启回应音效", "Enable voice cue") : L("静音", "Mute"),
                 () =>
                 {
                     cfg.PetMute = !cfg.PetMute;
                     SaveCfg();
                 }),
            Item(L("暂时隐藏", "Hide for now"), TogglePet),
            Item(L("停用取景灵猫", "Disable companion"), () =>
                                                         {
                                                             cfg.Pet = false;
                                                             SaveCfg();
                                                             PetState();
                                                             TrayMenu();
                                                         }));
        if (capture == null && !preparing)
            w.Show();
    }
}
