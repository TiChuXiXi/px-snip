// 程序生命周期、托盘和工作台。默认按数据目录区分便携与安装实例。
static partial class Px
{
    static Application app;
    static F.NotifyIcon tray;
    static KeyWindow events;
    // 系统热键只需要消息接收端。保持在主线程，避免为零尺寸的消息窗口初始化一整套渲染资源。
    sealed class KeyWindow : F.NativeWindow, IDisposable
    {
        readonly Queue<int> pending = new();
        bool ready;
        // 创建消息专用句柄，不显示窗口或注册用户输入钩子。
        public KeyWindow()
        {
            CreateHandle(new F.CreateParams { Caption = "px-snip-events", Parent = new IntPtr(-3) });
        }
        // 从本程序注册的热键消息中取动作序号，初始化期间的首个操作保留至 UI 就绪。
        protected override void WndProc(ref F.Message msg)
        {
            if (msg.Msg != 0x312)
            {
                base.WndProc(ref msg);
                return;
            }
            int action = msg.WParam.ToInt32() - 300;
            if (action < 0 || action >= Actions.Length)
                return;
            if (!ready)
            {
                if (pending.Count < 8)
                    pending.Enqueue(action);
                return;
            }
            bool handled = false;
            Messages(Handle, msg.Msg, msg.WParam, msg.LParam, ref handled);
        }
        // 主循环启动前按顺序提交早到的热键，无需用户再次按键。
        public void Ready()
        {
            ready = true;
            foreach (int n in pending)
                app.Dispatcher.BeginInvoke(new Action(() => Command(n)));
            pending.Clear();
        }
        // 关闭时销毁消息接收端，应用退出逻辑会预先解除快捷键。
        public void Dispose()
        {
            if (Handle != IntPtr.Zero)
                DestroyHandle();
        }
    }
    static Shell home, library, settings, tools;
    static Window notice;
    static DispatcherTimer timer;
    static bool paused, exiting;
    static readonly string[] Actions = { "截图",       "无痕截图", "历史记录",       "剪贴板贴图", "区域取字",
                                         "剪贴板取字", "屏幕取色", "显示或隐藏贴图", "打开工作台" };
    static string conflicts = "", fallbacks = "";
    static string[] liveKeys = Array.Empty<string>();
    // 只在启动时初始化一个 UI 线程，第二次启动唤起同一目录的实例。
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            // 识别进程直接使用匿名管道，不创建托盘、图库或应用设置。
            if (args.Length == 1 && args[0] == "--ocr-worker")
                return ReaderMain();
            // 独立预览退出时连同动画一起销毁，不能唤醒或改变用户正在使用的托盘实例。
            if (args.Length == 1 && args[0] == "--preview-cat")
            {
                InitializeUi(args);
                app.ShutdownMode = ShutdownMode.OnLastWindowClose;
                PreviewCat();
                return app.Run();
            }
#if CHECKS
            if (args.Length == 2 && (args[0] == "--cold-probe" || args[0] == "--first-probe"))
                return ColdProbe(long.Parse(args[1]), args[0] == "--first-probe");
            InitializeUi(args);
#endif
#if CHECKS
            if (args.Length == 1 && args[0] == "--ocr-matrix")
                return OcrMatrix();
            if (args.Length == 1 && args[0] == "--profile")
                return Profile();
            if (args.Length == 3 && args[0] == "--fail-write")
                return CrashFixture(args[1], args[2]);
            if (args.Length == 2 && args[0] == "--soak")
                return Duration(int.Parse(args[1]));
            if (args.Contains("--icon"))
            {
                MakeIcon(args.Last());
                return 0;
            }
            if (args.Contains("--test"))
                return Verify();
            if (args.Contains("--smoke"))
            {
                Root = Path.Combine(Dir, "smoke-" + Guid.NewGuid().ToString("N"));
                // 已有实例占用按键时，可显式选择隔离组合。默认仍验证真实出厂键位。
                if (args.Contains("--alternate-keys"))
                {
                    cfg.Keys[0] = "Ctrl+Alt+Shift+F11";
                    cfg.Keys[1] = "Ctrl+Alt+Shift+F12";
                }
                app.Startup += Smoke;
            }
#endif
            string tag =
                "Local\\px-snip-" +
                BitConverter
                    .ToString(SHA256.Create().ComputeHash(Encoding.UTF8.GetBytes(Path.GetFullPath(Root).ToUpperInvariant())))
                    .Substring(0, 32);
            using var signal =
                new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, tag, out bool first);
            if (!first)
            {
                signal.Set();
                return 0;
            }
            // 若存储初始化在读取配置前就失败，确认内存模式后再以默认热键启动。
            if (!InitStorage(null, PrepareKeys))
                return 1;
            if (events == null)
                PrepareKeys();
#if !CHECKS
            InitializeUi(args);
#endif
            events.Ready();
            var wait = System.Threading.ThreadPool.RegisterWaitForSingleObject(
                signal, (s, timeout) => app.Dispatcher.BeginInvoke(new Action(Home)), null, -1, false);
            tray = new F.NotifyIcon { Text = T("px-snip  ·  双击打开工作台"),
                                      Icon = D.Icon.ExtractAssociatedIcon(F.Application.ExecutablePath), Visible = true };
            tray.DoubleClick += (o, e) => Home();
            TrayMenu();
            Prune();
            Restore();
            PetState();
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            int ticks = 0;
            timer.Tick += (o, e) =>
            {
                CheckAlarms();
                if (++ticks % 60 == 0)
                {
                    Prune();
                    IdlePack();
                }
            };
            timer.Start();
            if (!args.Contains("--tray"))
                Home();
            if (conflicts != "")
                tray.ShowBalloonTip(5000, T("快捷键已被占用"), conflicts + T(" · 可在设置中修改"), F.ToolTipIcon.Info);
            app.SessionEnding += (o, e) =>
            {
                if (!Quit())
                    e.Cancel = true;
            };
            app.Run();
            wait.Unregister(null);
            return 0;
        }
        catch (Exception e)
        {
#if CHECKS
            if (args.Contains("--smoke"))
            {
                Console.WriteLine(e);
                return 9;
            }
#endif
            MessageBox.Show(T("px-snip 启动失败\n") + T(e.Message));
            return 1;
        }
        finally
        {
            tray?.Dispose();
            events?.Dispose();
            db?.Dispose();
        }
    }
    // 按当前偏好注册启用项。构建消息接收端失败应由入口报告，不能误报为图库不可写。
    static void PrepareKeys()
    {
        events = new KeyWindow();
        Register();
    }
    // 在热键注册后才建立 WPF 应用和统一异常分派；测试入口按需提前初始化。
    static void InitializeUi(string[] args)
    {
        app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (o, e) =>
        {
            if (args.Contains("--test"))
                return;
#if CHECKS
            if (args.Contains("--smoke"))
            {
                Console.WriteLine(e.Exception);
                Environment.Exit(8);
            }
#endif
            e.Handled = true;
            Dialog(T("操作未完成\n") + T(e.Exception.Message));
        };
    }
    // 根据托盘命令生成项，暂停热键不影响手动命令。
    static void TrayMenu()
    {
        tray.Text = T("px-snip  ·  双击打开工作台");
        var menu = new F.ContextMenuStrip { ShowImageMargin = false };
        // 添加标题与操作到当前菜单，无返回值。
        void Add(string label, Action act) => menu.Items.Add(T(label), null, (o, e) => act());
        Add("px-snip    工作台", Home);
        menu.Items.Add("-");
        for (int i = 0; i < 7; i++)
        {
            int n = i;
            Add(T(Actions[i]) + "       " + liveKeys[i], () => Command(n));
        }
        Add("滚动长截图", () => Capture("长图"));
        Add(L("截图并贴图", "Capture and pin"), () => Capture("快速贴图"));
        Add("专业编辑器", OpenFile);
        Add("工具箱", Toolbox);
        menu.Items.Add("-");
        Add("贴图管理", PinDesk);
        Add("显示 / 隐藏全部贴图", TogglePins);
        Add("找回贴图 · 解除穿透", Rescue);
        Add("恢复刚关闭的贴图", Revive);
        if (cfg.Pet && cfg.Mode != "极简")
            Add(petHidden ? L("显示取景灵猫", "Show companion") : L("隐藏取景灵猫", "Hide companion"), TogglePet);
        Add("设置", () => Settings());
        Add(paused ? "恢复快捷键" : "暂停快捷键", () =>
                                                  {
                                                      paused = !paused;
                                                      Register();
                                                      TrayMenu();
                                                      home?.Refresh?.Invoke();
                                                  });
        menu.Items.Add("-");
        Add("退出 px-snip", () => Quit());
        var previous = tray.ContextMenuStrip;
        tray.ContextMenuStrip = menu;
        if (previous != null)
            app.Dispatcher.BeginInvoke(new Action(previous.Dispose));
    }
    // 在退出前处理所有未保存编辑器，关闭被取消时不终止程序。
    static bool Quit()
    {
        if (exiting)
            return true;
        foreach (var ed in app.Windows.OfType<Editor>().ToArray())
        {
            ed.Close();
            if (ed.IsVisible)
                return false;
        }
        exiting = true;
        EndReader();
        timer?.Stop();
        Halt();
        if (cfg.RestorePins)
            StorePins();
        if (cfg.ClearOnQuit)
            Prune(true);
        paused = true;
        Register();
        tray.Visible = false;
        app.Shutdown();
        return true;
    }
    // 将系统热键消息转交指定动作，返回零以继续派发其他消息。
    static IntPtr Messages(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == 0x312)
        {
            handled = true;
            int i = w.ToInt32() - 300;
            app.Dispatcher.BeginInvoke(new Action(() => Command(i)));
        }
        return IntPtr.Zero;
    }
    // 绑定和解除指定窗口热键，返回系统注册结果。
    [DllImport("user32")]
    static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32")]
    static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    // 仅注册有效且非空的按键；失败项保留菜单入口和冲突说明。
    static void Register()
    {
        liveKeys = (string[])cfg.Keys.Clone();
        fallbacks = "";
        conflicts = "";
        if (events == null)
            return;
        for (int i = 0; i < Actions.Length; i++)
            UnregisterHotKey(events.Handle, 300 + i);
        if (paused)
        {
            for (int j = 0; j < liveKeys.Length; j++)
                liveKeys[j] = "";
            return;
        }
        for (int i = 0; i < Actions.Length; i++)
        {
            string s = cfg.Keys[i];
            if (string.IsNullOrWhiteSpace(s))
                continue;
            try
            {
                var g = (KeyGesture) new KeyGestureConverter().ConvertFromInvariantString(s);
                uint code = (uint)KeyInterop.VirtualKeyFromKey(g.Key), flags = (uint)g.Modifiers | 0x4000;
                if (g.Key == Key.None)
                    throw new InvalidOperationException();
                if (RegisterHotKey(events.Handle, 300 + i, flags, code))
                    continue;
                // 只修改本次进程中的显示值，换到其它电脑会首先尝试原按键。
                if (i < 4 && s == new Config().Keys[i] && RegisterHotKey(events.Handle, 300 + i, flags | 1, code))
                {
                    liveKeys[i] = "Alt+" + s;
                    fallbacks += T(Actions[i]) + " " + liveKeys[i] + "   ";
                    continue;
                }
                throw new InvalidOperationException();
            }
            catch
            {
                liveKeys[i] = "";
                conflicts += T(Actions[i]) + " " + s + "　";
            }
        }
    }
    // 依据全局动作编号调用功能，不自动截取其他应用输入。
    static void Command(int index)
    {
        switch (index)
        {
        case 0:
            Capture();
            break;
        case 1:
            Capture("截图", true);
            break;
        case 2:
            Library();
            break;
        case 3:
            PastePin();
            break;
        case 4:
            Capture("识别");
            break;
        case 5:
            var b = FromClipboard();
            if (b != null)
                Recognize(b, false);
            break;
        case 6:
            Capture("取色");
            break;
        case 7:
            TogglePins();
            break;
        case 8:
            Home();
            break;
        }
    }
    // 关闭上一个短暂提示，不影响用户窗口。
    static void DismissNotice()
    {
        notice?.Close();
        notice = null;
    }
    // 显示无焦点轻提示，新截图可中止动效。
    static async void Notify(string message, bool sound = true)
    {
        DismissNotice();
        if (cfg.Sound && sound && cfg.Mode != "极简")
            System.Media.SystemSounds.Asterisk.Play();
        var msg = Txt(message, 14, "White", true);
        msg.TextWrapping = TextWrapping.Wrap;
        msg.MaxWidth = 455;
        var row = Stack(true, Pad(Ghost(28), 0, 0, 8), msg);
        var w = new Window { Content = Box(row, "#F429233F", 17, 11, "#667F71B9"),
                             WindowStyle = WindowStyle.None,
                             AllowsTransparency = true,
                             Background = Brushes.Transparent,
                             ShowActivated = false,
                             ShowInTaskbar = false,
                             SizeToContent = SizeToContent.WidthAndHeight,
                             MaxWidth = 560,
                             Topmost = true,
                             IsHitTestVisible = false };
        notice = w;
        w.Show();
        var area = SystemParameters.WorkArea;
        w.Left = area.Left + (area.Width - w.ActualWidth) / 2;
        w.Top = area.Bottom - w.ActualHeight - 45;
        if (Animated)
            w.BeginAnimation(Window.TopProperty,
                             new DoubleAnimation(w.Top + 24, w.Top, TimeSpan.FromMilliseconds(Milliseconds(230))) {
                                 EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                             });
        await Task.Delay(1850);
        if (notice == w)
            DismissNotice();
    }
    // 若已有活动窗口则唤起并刷新，返回是否复用。
    static bool Wake(Shell w)
    {
        if (w == null)
            return false;
        w.Show();
        if (w.WindowState == WindowState.Minimized)
            w.WindowState = WindowState.Normal;
        w.Refresh?.Invoke();
        w.Activate();
        return true;
    }
    // 构造带图标和辅助文字的快捷入口，返回可键盘访问按钮。
    static Button Tile(string title, string desc, string icon, string color, Action action, double w = 198)
    {
        var badge = Box(Icon(icon, 21, color), "#1F" + color.TrimStart('#'), 12, 0, "");
        badge.Width = badge.Height = 42;
        var row = Stack(true, badge, Pad(Stack(false, Txt(title, 15, Ink, true), Pad(Txt(desc, 12, Muted), 0, 5)), 12));
        return ButtonOf(row, action, title, w, 78, Paint(Paper), 16);
    }
    // 创建响应式工作台，截取参数仅在本次打开期间保持，不把无痕偏好记录到磁盘。
    static void Home()
    {
        if (Wake(home))
            return;
        var win = home = new Shell("工作台", 1000, 688);
        win.Closed += (o, e) => home = null;
        win.AllowDrop = true;
        win.Drop += (o, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
                foreach (var path in files.Take(12))
                    new Editor(LoadFile(path)).Show();
        };
        int index = 0, delay = 0;
        bool priv = false;
        var modes = new[] { "截图", "当前屏幕", "桌面", "长图" };
        var names = new[] { "区域 / 窗口", "当前屏幕", "全部屏幕", "滚动长图" };
        string[] icons = { "截图", "桌面", "多屏", "长图" };
        // 通过实际热键映射展示当前可用键位，回退和暂停后保持同步。
        string KeyOf(int id) => liveKeys.Length > id ? liveKeys[id] : cfg.Keys[id];
        // 根据界面状态启动一个捕获事务，选项不会改变全局快捷键。
        void Start() => Capture(modes[index], priv, delay, win);
        win.PreviewKeyDown += (o, e) =>
        {
            if (Keyboard.Modifiers != ModifierKeys.Control)
                return;
            if (e.Key == Key.V)
                PasteEdit();
            else if (e.Key == Key.O)
                OpenFile();
            else if (e.Key == Key.K)
                CommandList(win);
            else if (e.Key == Key.Enter)
                Start();
            else
                return;
            e.Handled = true;
        };
        win.Refresh = () =>
        {
            win.Background = Back;
            win.Host.Children.Clear();
            win.Header.Children.Clear();
            var find = Btn(L("查找操作    Ctrl K", "Find action    Ctrl K"), () => CommandList(win), "搜索");
            win.Header.Children.Add(Pad(find, 0, 0, 9));
            win.Header.Children.Add(Btn("贴图管理", PinDesk, "贴图"));
            win.Header.Children.Add(Pad(Tool("设置", "设置", () => Settings()), 5, 0, 16));
            var panel = Stack(false);
            var stage = Layer();
            var art = Landscape();
            art.HorizontalAlignment = HorizontalAlignment.Right;
            art.Width = 338;
            stage.Children.Add(art);
            var group = Stack(false);
            group.HorizontalAlignment = HorizontalAlignment.Left;
            stage.Children.Add(Pad(group, 26, 21, 0, 23));
            var hero = Box(stage, Paper, 18, 0);
            var heading = Txt(L("新建截图", "New capture"), 23, Ink, true);
            group.Children.Add(heading);
            var modesRow = Stack(true);
            for (int i = 0; i < modes.Length; i++)
            {
                int choice = i;
                var item = Btn(names[i],
                               () =>
                               {
                                   index = choice;
                                   win.Refresh();
                               },
                               icons[i], i == index, double.NaN, 39);
                if (i != index)
                    item.Background = Paint("Transparent");
                modesRow.Children.Add(Pad(item, 1, 0, 1));
            }
            var segments = Box(modesRow, Dark ? "#191B26" : Sky ? "#EFF5FF" : "#F2EFFB", 12, 4, "");
            segments.HorizontalAlignment = HorizontalAlignment.Left;
            group.Children.Add(Pad(segments, 0, 16, 0, 20));
            var key = index == 0 && delay == 0 ? KeyOf(priv ? 1 : 0) : "Ctrl+Enter";
            var start = ButtonOf(
                Stack(true, Icon(icons[index], 20, "White"), Pad(Txt("开始截图", 15, "White", true), 10),
                      string.IsNullOrEmpty(key) ? null : Pad(Box(Txt(key, 12, "White", true), "#28FFFFFF", 5, 4, ""), 14)),
                Start, L("开始截图 · Ctrl+Enter", "Capture · Ctrl+Enter"), double.NaN, 46, MainBrush, 11);
            start.Padding = new Thickness(18, 0, 18, 0);
            var clock = Btn(delay == 0 ? "无延时" : delay + " s",
                            () => Menu(new[] { 0, 3, 5, 10, cfg.Delay }
                                           .Distinct()
                                           .OrderBy(v => v)
                                           .Select(v => Item(v == 0 ? "无延时" : v + " s",
                                                             () =>
                                                             {
                                                                 delay = v;
                                                                 win.Refresh();
                                                             }))
                                           .ToArray()),
                            "计时");
            var safe = Btn(priv ? "无痕已开启" : "无痕模式",
                           () =>
                           {
                               priv = !priv;
                               win.Refresh();
                           },
                           priv ? "完成" : "无痕", priv);
            safe.ToolTip = L("不写历史、自动保存、统计或恢复记录", "Skip history, autosave, statistics and restore files");
            group.Children.Add(Stack(true, start, Pad(clock, 14), Pad(safe, 5)));
            panel.Children.Add(hero);
            var actions = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4 };
            foreach (var button in new[] {
                         Tile("打开图片", L("编辑图片或工程", "Image or project"), "打开", "#8661DB", OpenFile),
                         Tile("屏幕取字", L("离线识别", "Offline OCR"), "识别", "#3280D8",
                              () => Capture("识别", priv, delay, win)),
                         Tile("剪贴板贴图", L("图片或文字", "Image or text"), "贴图", "#159677", () => PastePin(priv)),
                         Tile("屏幕取色", L("颜色与对比度", "Color & contrast"), "取色", "#DE567F",
                              () => Capture("取色", priv, delay, win))
                     })
            {
                button.Width = double.NaN;
                actions.Children.Add(Pad(button, 6, 0, 6));
            }
            panel.Children.Add(Pad(actions, -6, 14, -6, 23));
            var bar = Stack(true, Btn("工具箱", Toolbox, "工具"), Pad(Btn("历史记录", Library, "历史"), 8));
            panel.Children.Add(Pair(Txt("最近截图", 18, Ink, true), bar));
            var recent = db.Q("SELECT id,thumb,title,t,w,h,fav FROM shot ORDER BY t DESC,id DESC LIMIT 8");
            if (recent.Count == 0)
            {
                var intro = Stack(true, Pad(Icon("导入", 33, Accent), 0, 0, 19),
                                  Stack(false,
                                        Txt(cfg.History ? L("拖入图片，开始编辑", "Drop an image here to edit")
                                                        : L("历史记录已关闭", "History is off"),
                                            16, Ink, true),
                                        Pad(Txt(L("支持图片与 .pxsnip 工程，也可按 Ctrl + V 粘贴图片。",
                                                  "Open an image or .pxsnip project, or paste with Ctrl + V."),
                                                13, Muted),
                                            0, 7)));
                var sample = Btn(L("打开示例工程", "Try an example"), () => new Editor(Example()).Show(), "魔法");
                sample.Background = Paint(Soft);
                panel.Children.Add(Pad(Box(Pair(intro, sample), Paper, 15, 32), 0, 12));
            }
            else
            {
                var list = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4 };
                foreach (var entry in recent)
                {
                    long id = (long)entry[0];
                    var pic = new Image { Source = Thumbnail(id, entry[1]), Stretch = Stretch.Uniform, Height = 98 };
                    var meta =
                        Pair(Txt(((long)entry[6] > 0 ? "★  " : "") +
                                     Local(entry[3]).ToString(Local(entry[3]).Date == DateTime.Today ? "HH:mm" : "MM/dd"),
                                 12, Muted),
                             Txt($"{entry[4]} × {entry[5]}", 11, Muted));
                    var card = ButtonOf(Stack(false, Box(pic, Pane, 9, 5, ""), Pad(meta, 2, 7, 2)), () => EditHistory(id),
                                        (string)entry[2], double.NaN, 155, Paint(Paper), 13);
                    card.MouseRightButtonUp += (o, e) => Menu(
                        Item("编辑", () => EditHistory(id)), Item("复制", () => Dispatch(ReadDoc(id), "复制", false, false)),
                        Item("贴图", () => Dispatch(ReadDoc(id), "贴图", false, false)),
                        Item("另存为", () => Dispatch(ReadDoc(id), "保存", false, false)));
                    list.Children.Add(Pad(card, 6, 0, 6, 10));
                }
                panel.Children.Add(Pad(list, -6, 12, -6));
            }
            var state = paused            ? T("快捷键已暂停")
                        : conflicts != "" ? L("快捷键冲突", "Shortcut conflict")
                        : fallbacks != "" ? L("快捷键已调整", "Shortcuts adjusted")
                                          : L("快捷键", "Shortcuts");
            var status = Btn(state + "   " + KeyOf(0) + "    ·    " + KeyOf(2) + "    ·    " + KeyOf(3),
                             () => Settings("快捷键"), "键盘");
            status.HorizontalAlignment = HorizontalAlignment.Left;
            status.ToolTip = L("截图 · 历史 · 贴图，点击配置", "Capture · History · Pin. Click to configure.");
            var privacy = Txt(memory        ? "内存模式"
                              : priv        ? L("无痕截图 · 不保存历史", "Private capture · No history")
                              : cfg.History ? L("历史仅保存在本机", "History stays on this device")
                                            : L("不保留历史", "History off"),
                              12, Muted);
            Docked(win.Host, Pad(Pair(status, privacy), 14, 3, 27, 7), Dock.Bottom);
            win.Host.Children.Add(Scroll(Pad(panel, 25, 7, 25, 2)));
            // 较窄窗口让右侧插画退让，保留左侧功能的可读宽度。
            stage.SizeChanged += (o, e) => art.Width = Clamp(stage.ActualWidth - group.ActualWidth - 47, 0, 365);
        };
        win.Refresh();
        win.Activated += (o, e) => win.Refresh();
        win.Show();
    }
    // 将剪贴板原图送入编辑器，不自动归档。
    static void PasteEdit()
    {
        var b = FromClipboard();
        if (b != null)
            new Editor(new Doc(b)).Show();
    }
    // 载入拥有可移动教程对象的品牌练习图，无伪造历史记录。
    static Doc Example()
    {
        var scene = Draw(1060, 610,
                         c =>
                         {
                             c.DrawRectangle(Gradient("#362673", "#7062DF", "#E2A4DC"), null, new Rect(0, 0, 1060, 610));
                             var rng = new Random(7);
                             for (int i = 0; i < 130; i++)
                             {
                                 var r = rng.NextDouble() * 2;
                                 c.DrawEllipse(Paint("#99FFFFFF"), null, new P(rng.Next(1060), rng.Next(610)), r, r);
                             }
                             c.DrawGeometry(Gradient("#8780EE", "#C7A2F3"), null,
                                            Geometry.Parse("M0,392 Q230,291 480,445 T1060,351 V610 H0Z"));
                             c.DrawGeometry(Gradient("#493AAB", "#9273E9"), null,
                                            Geometry.Parse("M0,502 Q300,600 560,459 T1060,463 V610 H0Z"));
                             // 示例带有独立对象，底图仅使用静态矢量插画。标记落在星星发饰与爪垫上。
                             c.DrawEllipse(Paint("#18FFFFFF"), null, new P(582, 251), 203, 203);
                             Familiar.Illustration(c, Pose.Wave, new Rect(300, 22, 509, 480));
                             var caption = TextRun(L("把这一刻留在画面里", "IN THE VIEWFINDER"), 24, Brushes.White);
                             c.DrawText(caption, new P(530 - caption.Width / 2, 523));
                         });
        var d = new Doc(scene);
        d.S.Darkness = 28;
        d.Items.Add(new Mark { Kind = "教程", Text = T("双击改文字"), X = 441, Y = 161, U = 745, V = 116, Color = "#FF841F",
                               Number = 1 });
        d.Items.Add(new Mark { Kind = "教程", Text = T("拖动气泡试试"), X = 398, Y = 290, U = 123, V = 342, Color = "#F5548E",
                               Number = 2 });
        return d;
    }
}
