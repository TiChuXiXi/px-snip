// 三个主题的通用窗口、排版和控件。颜色不会参与工程渲染。
static partial class Px
{
    static FontFamily face;
    static FontFamily Face => face ??= new FontFamily("Segoe UI, Microsoft YaHei UI");
    static long nextSystemRead;
    static bool darkOnWindows;
    // 短时间内复用系统深浅色状态，避免一个视图的每次画刷查询都重复访问注册表。
    static bool WindowsDark()
    {
        var now = Stopwatch.GetTimestamp();
        if (now >= nextSystemRead)
        {
            nextSystemRead = now + Stopwatch.Frequency;
            darkOnWindows =
                (int)(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                                        "AppsUseLightTheme", 1) ??
                      1) == 0;
        }
        return darkOnWindows;
    }
    static bool Dark => cfg.Theme == "幽夜" || cfg.Theme == "跟随系统" && WindowsDark();
    static bool Sky => cfg.Theme == "晴空";
    static string Ink => SystemParameters.HighContrast ? SystemColors.WindowTextColor.ToString()
                         : Dark                        ? "#F5F3FF"
                                                       : "#211D39";
    static string Muted => SystemParameters.HighContrast ? Ink : Dark ? "#B0AEC6" : "#605D76";
    static string Accent => SystemParameters.HighContrast       ? Ink
                            : !string.IsNullOrEmpty(cfg.Accent) ? cfg.Accent
                            : Dark                              ? "#A588FF"
                            : Sky                               ? "#2167DC"
                                                                : "#7048DC";
    static string Soft => SystemParameters.HighContrast ? Paper : Dark ? "#443664" : Sky ? "#D9E9FF" : "#E8DEFF";
    static string Edge => SystemParameters.HighContrast ? Ink : Dark ? "#484758" : "#38A095C9";
    static string Paper => SystemParameters.HighContrast ? SystemColors.WindowColor.ToString()
                                                         : "#" + ((int)Math.Round(cfg.PanelOpacity * 2.55)).ToString("X2") +
                                                               (Dark ? "2A2936" : "FFFFFF");
    // 仅对界面容器的曲率和内距进行调节。圆形手柄、标尺、图像画布和导出几何保持原值。
    static double Corners(double radius) => radius < 7 ? radius : radius * cfg.Roundness * .01;
    static double Density => cfg.Density * .01;
    static string Pane => SystemParameters.HighContrast ? Paper : Dark ? "#FF21212E" : "#FFFCFAFF";
    // 将十六进制颜色或命名色解析为颜色值，无写入。
    static Color Col(string s)
    {
        if (string.IsNullOrWhiteSpace(s) || s.Length > 32 ||
            !System.Text.RegularExpressions.Regex.IsMatch(s, @"\A(?:#[0-9A-Fa-f]{3,8}|[A-Za-z]+)\z"))
            throw new FormatException("请输入有效的十六进制颜色。");
        return (Color)ColorConverter.ConvertFromString(s);
    }
    [ThreadStatic]
    static Dictionary<string, SolidColorBrush> paletteCache;
    // 返回不可变纯色画刷，按线程设置上限，避免拖动拾色超过预算。
    static SolidColorBrush Paint(string s)
    {
        var entries = paletteCache ??= new Dictionary<string, SolidColorBrush>(StringComparer.Ordinal);
        if (s != null && entries.TryGetValue(s, out var existing))
            return existing;
        var b = new SolidColorBrush(Col(s));
        b.Freeze();
        if (entries.Count >= 384)
            entries.Clear();
        entries[s] = b;
        return b;
    }
    // 用颜色序列生成对角渐变，无外部副作用。
    static LinearGradientBrush Gradient(params string[] colors)
    {
        var g = new LinearGradientBrush { StartPoint = new P(0, 0), EndPoint = new P(1, 0.85) };
        for (int i = 0; i < colors.Length; i++)
            g.GradientStops.Add(new GradientStop(Col(colors[i]), (double)i / (colors.Length - 1)));
        return g;
    }
    static Brush Back => SystemParameters.HighContrast ? SystemColors.WindowBrush
                         : Dark                        ? Gradient("#242332", "#1D1D29", "#292438")
                         : Sky                         ? Gradient("#DCEAFF", "#F1F8FF", "#D9ECFF")
                                                       : Gradient("#EEEDFB", "#F9F9FD", "#F2ECFB");
    // 根据自定义强调色生成可读的按钮底色，仅在界面局部压暗；工程中的颜色原样保留。
    static Brush MainBrush
    {
        get {
            if (SystemParameters.HighContrast)
                return SystemColors.HighlightBrush;
            if (string.IsNullOrEmpty(cfg.Accent))
                return Gradient(Sky ? "#2468DF" : "#7450DE", Sky ? "#174FBB" : "#5B36C9");
            var value = Col(cfg.Accent);
            for (int k = 0; k < 18 && Contrast(value, Colors.White) < 4.6; k++)
                value = Mix(value, Colors.Black, .09);
            return Gradient(Hex(value), Hex(Mix(value, Colors.Black, .13)));
        }
    }
    // 限制数值边界，反向区间时优先左端。
    static double Clamp(double v, double min, double max) => Math.Max(min, Math.Min(max, v));
    // 生成短文件大小，不更改数值。
    static string SizeOf(long n) => n >= 1048576 ? $"{n/1048576.0:0.##} MB" : n >= 1024 ? $"{n/1024.0:0.#} KB" : n + " B";
    // 设置外边距并返回原控件，便于组合布局。
    static T Pad<T>(T element, double l, double t = 0, double r = 0, double b = 0)
        where T : FrameworkElement
    {
        element.Margin = new Thickness(l, t, r, b);
        return element;
    }
    // 生成文字，字号、颜色和字重可选，不占用固定高度。
    static TextBlock Txt(string s, double n = 14, string color = null,
                         bool bold = false) => new() { Text = T(s),
                                                       FontSize = n,
                                                       FontFamily = Face,
                                                       Foreground = Paint(color ?? Ink),
                                                       FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                                                       VerticalAlignment = VerticalAlignment.Center,
                                                       TextTrimming = TextTrimming.CharacterEllipsis };
    // 水平或垂直组织输入的子控件，返回新容器。
    static StackPanel Stack(bool horizontal, params UIElement[] children)
    {
        var p = new StackPanel { Orientation = horizontal ? Orientation.Horizontal : Orientation.Vertical };
        foreach (var c in children)
            if (c != null)
                p.Children.Add(c);
        return p;
    }
    // 将多个元素叠放在同一网格内，返回容器。
    static Grid Layer(params UIElement[] items)
    {
        var g = new Grid();
        foreach (var c in items)
            if (c != null)
                g.Children.Add(c);
        return g;
    }
    // 创建圆角面板，可设置颜色、内距和描边。
    static Border Box(UIElement child = null, string color = null, double radius = 14, double pad = 0,
                      string border = null) => new() { Child = child,
                                                       CornerRadius = new CornerRadius(Corners(radius)),
                                                       Padding = new Thickness(pad),
                                                       Background = Paint(color ?? Paper),
                                                       BorderBrush = Paint(string.IsNullOrEmpty(border) ? Edge : border),
                                                       BorderThickness = new Thickness(border == "" ? 0 : 1) };
    // 将元素停靠到指定方向并加入布局，无返回值。
    static void Docked(DockPanel panel, UIElement element, Dock side)
    {
        DockPanel.SetDock(element, side);
        panel.Children.Add(element);
    }
    // 将控件排列在一行两侧，右侧按自身宽度排版。
    static DockPanel Pair(UIElement left, UIElement right)
    {
        var p = new DockPanel();
        Docked(p, right, Dock.Right);
        p.Children.Add(left);
        return p;
    }
    // 在垂直空间不足时提供滚动，无横向滚动。
    static ScrollViewer Scroll(UIElement content) => new() { Content = content,
                                                             VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                                                             HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                                                             PanningMode = PanningMode.VerticalOnly };
    // 返回指定范围的滑杆，用户调整时通知回调；初始化不触发回调。
    static Slider Range(double lo, double hi, double value, Action<int> change)
    {
        var s = new Slider { Minimum = lo,
                             Maximum = hi,
                             Value = value,
                             IsSnapToTickEnabled = true,
                             TickFrequency = 1,
                             Foreground = Paint(Accent),
                             VerticalAlignment = VerticalAlignment.Center,
                             MinWidth = 90 };
        s.Height = 23;
        s.Template = Skin("Slider");
        s.ValueChanged += (o, e) => change((int)e.NewValue);
        return s;
    }
    // 创建文字输入框，内容不会自动写回配置。
    static TextBox Input(string value = "",
                         double width = double.NaN) => new() { Text = value ?? "",
                                                               Template = Skin("TextBox"),
                                                               MinHeight = 32,
                                                               Width = width,
                                                               FontSize = 14,
                                                               FontFamily = Face,
                                                               Background = Paint(Pane),
                                                               Foreground = Paint(Ink),
                                                               CaretBrush = Paint(Accent),
                                                               Padding = new Thickness(8, 4, 8, 4),
                                                               BorderBrush = Paint(Edge),
                                                               VerticalContentAlignment = VerticalAlignment.Center };
    // 以原生下拉框选择条目，用户更改后回调选中文本。
    static ComboBox Choices(IEnumerable<string> values, string current, Action<string> change, double width = 140)
    {
        var options = values.ToList();
        var cb = new ComboBox { Width = width,
                                Height = 31,
                                FontSize = 13,
                                VerticalContentAlignment = VerticalAlignment.Center,
                                ItemsSource = options.Select(T).ToList(),
                                SelectedIndex = options.IndexOf(current),
                                Foreground = Paint(Ink),
                                Background = Paint(Pane),
                                BorderBrush = Paint(Edge),
                                Template = Skin("ComboBox") };
        var style = new Style(typeof(ComboBoxItem));
        style.Setters.Add(new Setter(Control.ForegroundProperty, Paint(Ink)));
        style.Setters.Add(new Setter(Control.BackgroundProperty, Paint(Pane)));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 6, 8, 6)));
        cb.ItemContainerStyle = style;
        cb.SelectionChanged += (o, e) =>
        {
            if (cb.SelectedIndex >= 0)
                change(options[cb.SelectedIndex]);
        };
        return cb;
    }
    // 以中英文语义映射到独立绘制的 24 像素线框图标。
    static readonly Dictionary<string, string> paths =
        new() { ["截图"] = "M3,8 V5 Q3,3 5,3 H8 M16,3 H19 Q21,3 21,5 V8 M21,16 V19 Q21,21 19,21 H16 M8,21 H5 Q3,21 3,19 " +
                           "V16 M7,8 H17 V16 H7Z",
                ["识别"] = "M3,8 V3 H8 M16,3 H21 V8 M21,16 V21 H16 M8,21 H3 V16 M7,7 H17 M12,7 V17 M10,17 H14",
                ["贴图"] = "M9,3 H20 L17,7 V12 L20,15 H5 L8,12 V7 Z M12,15 V22",
                ["画笔"] = "M4,16 L16,4 Q18,2 20,4 Q22,6 20,8 L8,20 L3,21 Z M14,6 L18,10 M4,16 L8,20",
                ["箭头"] = "M4,20 L20,4 M8,4 H20 V16",
                ["选择"] = "M5,3 L20,13 L13,14 L10,21 Z",
                ["矩形"] = "M3,5 H21 V19 H3Z",
                ["椭圆"] = "M21,12 A9,8 0 1 1 3,12 A9,8 0 1 1 21,12",
                ["序号"] = "M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 M10,9 L12,7 V17 M10,17 H14",
                ["文字"] = "M4,7 V4 H20 V7 M12,4 V20 M9,20 H15",
                ["气泡"] = "M6,4 H18 Q21,4 21,7 V14 Q21,17 18,17 H12 L6,21 V17 Q3,17 3,14 V7 Q3,4 6,4 Z M7,9 H17 M7,12 H13",
                ["遮挡"] = "M4,4 H20 V20 H4Z M4,4 L20,20 M4,20 L20,4",
                ["马赛克"] = "M3,3 H9 V9 H3Z M15,3 H21 V9 H15Z M9,9 H15 V15 H9Z M3,15 H9 V21 H3Z M15,15 H21 V21 H15Z",
                ["聚光"] = "M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 M16,12 A4,4 0 1 1 8,12 A4,4 0 1 1 16,12",
                ["裁剪"] = "M6,2 V18 H22 M2,6 H18 V22",
                ["取色"] = "M15,4 Q18,1 21,4 L20,7 L16,11 M11,7 L17,13 M12,9 L4,17 L3,21 L7,20 L15,12",
                ["完成"] = "M4,12 L10,18 L21,6",
                ["关闭"] = "M5,5 L19,19 M19,5 L5,19",
                ["最小"] = "M4,12 H20",
                ["放大"] = "M4,4 H20 V20 H4Z",
                ["保存"] = "M12,2 V15 M6,10 L12,16 L18,10 M3,16 V21 H21 V16",
                ["导出"] = "M12,16 V3 M6,9 L12,3 L18,9 M3,13 V21 H21 V13",
                ["复制"] = "M9,9 H21 V21 H9Z M5,15 H3 V3 H15 V5",
                ["撤销"] = "M9,5 L3,10 L9,15 M4,10 H15 Q21,10 21,15 Q21,20 14,20 H11",
                ["重做"] = "M15,5 L21,10 L15,15 M20,10 H9 Q3,10 3,15 Q3,20 10,20 H13",
                ["历史"] = "M3,4 V10 H9 M3,10 A9,9 0 1 1 4,17 M12,7 V12 L16,14",
                ["打开"] = "M3,18 V5 H10 L12,8 H20 V11 M3,19 L6,11 H22 L19,19Z",
                ["设置"] = "M3,6 H7 M12,6 H21 M3,18 H13 M18,18 H21 M12,6 A2.5,2.5 0 1 1 7,6 A2.5,2.5 0 1 1 12,6 M18,18 " +
                           "A2.5,2.5 0 1 1 13,18 A2.5,2.5 0 1 1 18,18",
                ["工具"] = "M3,3 H10 V10 H3Z M15,3 L22,6 L18,12 L12,8Z M3,14 H10 V21 H3Z M14,14 H21 V21 H14Z",
                ["魔法"] = "M3,18 L14,7 L17,10 L6,21Z M11,10 L14,13 M6,2 V8 M3,5 H9 M19,13 V19 M16,16 H22 M18,2 V6 M16,4 H20",
                ["无痕"] = "M2,12 Q12,-2 22,12 Q12,26 2,12Z M3,3 L21,21 M15,12 A3,3 0 1 1 9,12 A3,3 0 1 1 15,12",
                ["长图"] = "M6,2 H18 V22 H6Z M12,6 V17 M9,14 L12,17 L15,14",
                ["桌面"] = "M2,4 H22 V17 H2Z M12,17 V21 M8,21 H16",
                ["教程"] = "M4,4 H20 V20 H4Z M8,8 H16 M8,12 H14 M8,16 H12",
                ["更多"] = "M4,12 h1 M11.5,12 h1 M19,12 h1",
                ["收藏"] = "M12,2 L15,9 H22 L16.5,14 L18,21 L12,17 L6,21 L7.5,14 L2,9 H9Z",
                ["搜索"] = "M17,10 A7,7 0 1 1 3,10 A7,7 0 1 1 17,10 M15,15 L21,21",
                ["对比"] = "M12,2 V22 M8,5 H3 V19 H8 M16,5 H21 V19 H16",
                ["上移"] = "M5,12 L12,5 L19,12 M12,5 V21",
                ["下移"] = "M5,12 L12,19 L19,12 M12,19 V3",
                ["加"] = "M4,12 H20 M12,4 V20",
                ["右"] = "M9,5 L16,12 L9,19",
                ["左"] = "M15,5 L8,12 L15,19",
                ["删除"] = "M3,6 H21 M9,6 V3 H15 V6 M5,6 L7,21 H17 L19,6 M10,10 V17 M14,10 V17",
                ["直线"] = "M4 20 L20 4",
                ["编辑"] = "M3 9 V4 H9 M3 15 V20 H9 M21 15 V20 H15 M9 15 L10 11 L18 3 L21 6 L13 14 Z",
                ["多屏"] = "M3 4 H16 V15 H3 Z M8 15 V19 M5 19 H11 M18 8 H21 V20 H14 V17",
                ["键盘"] = "M2 5 H22 V19 H2Z M6 9 H6.5 M10 9 H10.5 M14 9 H14.5 M18 9 H18.5 M6 12 H6.5 M10 12 H10.5 M14 12 " +
                           "H14.5 M18 12 H18.5 M8 15 H16",
                ["计时"] = "M9 2 H15 M12 2 V5 M20 5 L18 7 M12 9 V14 L15 15 M20 13 A8 8 0 1 1 4 13 A8 8 0 1 1 20 13",
                ["导入"] = "M3 4 H21 V20 H3Z M4 17 L9 11 L12 14 L16 9 L21 15 M9 8 A1 1 0 1 1 7 8 A1 1 0 1 1 9 8",
                ["荧光笔"] = "M3 20 H14 M6 16 L16 3 L21 7 L11 19Z M9 12 L14 16",
                ["放大镜"] = "M17 10 A7 7 0 1 1 3 10 A7 7 0 1 1 17 10 M15 15 L21 21 M7 10 H13 M10 7 V13",
                ["模糊"] = "M12 2 Q4 12 5 15 A7 7 0 0 0 19 15 Q20 12 12 2 M9 16 Q10 18 12 18",
                ["标尺"] = "M2 16 L16 2 L22 8 L8 22Z M6 12 L9 15 M10 8 L12 10 M14 4 L17 7",
                ["圆角矩形"] = "M7 4 H17 Q21 4 21 8 V16 Q21 20 17 20 H7 Q3 20 3 16 V8 Q3 4 7 4Z",
                ["圆"] = "M21 12 A9 9 0 1 1 3 12 A9 9 0 1 1 21 12 M12 12 H12.1",
                ["三角形"] = "M12 3 L22 20 H2 Z",
                ["多边形"] = "M12 2 L22 9 L18 21 H6 L2 9 Z",
                ["星形"] = "M12 2 L15 9 L22 10 L17 15 L18 22 L12 18 L6 22 L7 15 L2 10 L9 9 Z",
                ["双向箭头"] = "M3 21 L21 3 M3 14 V21 H10 M14 3 H21 V10",
                ["曲线箭头"] = "M3 20 Q3 7 20 7 M15 2 L20 7 L15 12",
                ["手绘箭头"] = "M3 20 C16 21 6 6 3 13 S14 16 20 4 M12 5 L20 4 L21 12",
                ["虚线"] = "M3 21 L6 18 M10 14 L14 10 M18 6 L21 3",
                ["折线"] = "M3 19 L8 8 L15 15 L21 4 M2 18 H4 V20 H2 Z M20 3 H22 V5 H20 Z",
                ["贝塞尔"] = "M3 18 C3 -1 21 25 21 6 M3 18 V6 H6 M21 6 V18 H18 M2 17 H4 V19 H2 Z M20 5 H22 V7 H20 Z",
                ["波浪线"] = "M2 12 Q4 5 7 12 T12 12 T17 12 T22 12",
                ["手绘圈"] = "M18 5 C-2 2 -3 21 12 20 C26 19 24 4 11 8 C6 9 5 13 7 16",
                ["涂鸦擦除"] = "M3 13 L13 3 Q14 2 16 4 L21 9 L10 20 H7 L3 16 Z M8 9 L15 16 M9 20 H21",
                ["贴纸"] = "M21 13 L13 21 H7 Q3 21 3 17 V7 Q3 3 7 3 H17 Q21 3 21 7 Z M13 21 V16 Q13 13 16 13 H21 M8 9 H8.1 " +
                           "M14 9 H14.1 M8 13 Q10 15 11 14",
                ["水印"] = "M3 8 H21 M7 12 H17 M5 16 H19 M12 3 V5 M12 19 V21",
                ["图片"] = "M3 4 H21 V20 H3 Z M4 17 L9 11 L12 14 L16 9 L21 15 M9 8 A1 1 0 1 1 7 8 A1 1 0 1 1 9 8",
                ["图片水印"] = "M6 3 H21 V17 H6 Z M3 8 V21 H17 M7 14 L11 9 L14 12 L17 10 L21 15 M15 7 H15.1",
                ["下划线"] = "M6 3 V11 A6 6 0 0 0 18 11 V3 M4 21 H20",
                ["框选"] =
                    "M3 8 V3 H8 M16 3 H21 V8 M21 16 V21 H16 M8 21 H3 V16 M3 12 H3.1 M21 12 H21.1 M12 3 H12.1 M12 21 H12.1",
                ["喷枪"] = "M10 9 H20 L21 12 V21 H9 V12 Z M13 9 V5 H17 V9 M12 4 H18 M4 4 H4.1 M7 6 H7.1 M3 8 H3.1 M13 15 H17",
                ["钢笔"] = "M4 20 L7 8 L14 5 L19 10 L16 17 Z M4 20 L11 13 M13 11 A1.5 1.5 0 1 1 10 11 A1.5 1.5 0 1 1 13 11 " +
                           "M15 4 L17 2 L22 7 L20 9",
                ["铅笔"] = "M3 21 L5 14 L16 3 L21 8 L10 19 Z M5 14 L10 19 M13 6 L18 11",
                ["马克笔"] = "M3 20 L8 13 L14 17 L9 20 Z M7 13 L14 3 L22 9 L15 18 Z M11 8 L18 13",
                ["路径聚光"] = "M4 5 C11 -2 12 10 20 7 C26 15 13 24 7 19 Q0 15 4 5 Z M15 13 A3 3 0 1 1 9 13 A3 3 0 1 1 15 13",
                ["多边形聚光"] = "M12 2 L22 9 L18 21 H6 L2 9 Z M12 8 L16 11 L14 16 H10 L8 11 Z",
                ["适合窗口"] = "M3 8 V3 H8 M16 3 H21 V8 M21 16 V21 H16 M8 21 H3 V16 M7 9 H17 V15 H7Z",
                ["图层"] = "M2 8 L12 3 L22 8 L12 13 Z M2 12 L12 17 L22 12 M2 16 L12 21 L22 16",
                ["拼图"] = "M3,4 H21 V20 H3Z M10,4 V20 M10,12 H21" };
    // 构造指定名称、尺寸和颜色的缩放图标，未知名称回退为短文本。
    static FrameworkElement Icon(string name, double size = 18, string tint = null)
    {
        if (!paths.TryGetValue(name, out var data))
            return Txt(name, size * .78, tint, true);
        var drawing = new DrawingGroup();
        using (var c = drawing.Open())
        {
            c.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 24, 24));
            c.DrawGeometry(null,
                           new Pen(Paint(tint ?? Ink), name == "更多" ? 3 : 1.8) { StartLineCap = PenLineCap.Round,
                                                                                   EndLineCap = PenLineCap.Round,
                                                                                   LineJoin = PenLineJoin.Round },
                           Geometry.Parse(data));
        }
        return new Image { Source = new DrawingImage(drawing), Width = size, Height = size,
                           VerticalAlignment = VerticalAlignment.Center };
    }
    // 生成带焦点、悬停、按下状态的圆角按钮，触发时仅执行指定动作。
    static Button ButtonOf(object body, Action hit, string label, double width = double.NaN, double height = 36,
                           Brush bg = null, double radius = 9)
    {
        var b = new Button { Content = body,
                             Width = width,
                             Height = double.IsNaN(width) && height == 36 ? Math.Round(36 * Density) : height,
                             Padding = new Thickness(double.IsNaN(width) ? 12 * Density : 0, 0,
                                                     double.IsNaN(width) ? 12 * Density : 0, 0),
                             Cursor = Cursors.Hand,
                             Background = bg ?? Brushes.Transparent,
                             BorderBrush = Brushes.Transparent,
                             BorderThickness = new Thickness(1),
                             ToolTip = T(label) };
        System.Windows.Automation.AutomationProperties.SetName(b, T(label));
        var frame = new FrameworkElementFactory(typeof(Border));
        frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(Corners(radius)));
        frame.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        frame.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        frame.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        frame.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        frame.AppendChild(cp);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = frame };
        foreach (var key in new[] { Button.IsMouseOverProperty, Button.IsKeyboardFocusedProperty })
        {
            var tr = new Trigger { Property = key, Value = true };
            tr.Setters.Add(new Setter(Control.BorderBrushProperty, Paint(Accent)));
            if (bg == null)
                tr.Setters.Add(new Setter(Control.BackgroundProperty, Paint(Soft)));
            template.Triggers.Add(tr);
        }
        // 禁用和键盘按下同样给出反馈，模板触发器直接作用于边框以避开本地值优先级。
        frame.Name = "Chrome";
        foreach (Trigger tr in template.Triggers)
            foreach (Setter setter in tr.Setters)
                setter.TargetName = "Chrome";
        var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        off.Setters.Add(new Setter(UIElement.OpacityProperty, .38, "Chrome"));
        template.Triggers.Add(off);
        var pressed = new Trigger { Property = Button.IsPressedProperty, Value = true };
        pressed.Setters.Add(new Setter(UIElement.OpacityProperty, .76, "Chrome"));
        template.Triggers.Add(pressed);
        b.Template = template;
        b.Click += (o, e) => hit();
        return b;
    }
    // 创建文字操作，可附带图标或主要动作背景。
    static Button Btn(string title, Action click, string icon = null, bool primary = false, double w = double.NaN,
                      double height = 36)
    {
        string tint = primary ? (SystemParameters.HighContrast ? SystemColors.HighlightTextColor.ToString() : "White") : Ink;
        return ButtonOf(Stack(true, icon == null ? null : Pad(Icon(icon, 17, tint), 0, 0, 7), Txt(title, 13, tint, true)),
                        click, title, w, height, primary ? MainBrush : null);
    }
    // 创建有说明的紧凑图标操作。
    static Button Tool(string name, string tip, Action hit, bool active = false,
                       double size = 35) => ButtonOf(Icon(name, 19, active ? "White" : Ink), hit, tip, size, size,
                                                     active ? MainBrush : null);
    // 创建单项菜单，点击时调用动作。
    static MenuItem Item(string title, Action hit)
    {
        var m = new MenuItem { Header = T(title), Padding = new Thickness(8, 6, 14, 6) };
        m.Click += (o, e) => hit();
        return m;
    }
    // 在鼠标处显示菜单；空元素作为分隔栏。
    static void Menu(params MenuItem[] items)
    {
        var menu = new ContextMenu { FontFamily = Face, FontSize = 14,
                                     Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
        foreach (var m in items)
            menu.Items.Add(m == null ? (object) new Separator() : m);
        menu.IsOpen = true;
    }
    // 统一的窗口外壳，保留 Windows 尺寸调整和双击标题栏最大化能力。
    class Shell : Window
    {
        public readonly Depth depth;
        public DockPanel Host = new();
        public StackPanel Header = Stack(true);
        public Action Refresh;
        public bool HandleEscape = true;
        public Action Recolor;
        // 构造指定标题与大小的窗口，内容由调用者加入 Host。
        public Shell(string title, double w = 940, double h = 670, bool resize = true)
        {
            Title = "px-snip  ·  " + T(title);
            FontFamily = Face;
            FontSize = 14;
            Foreground = Paint(Ink);
            Background = Back;
            Width = Math.Min(w, SystemParameters.WorkArea.Width);
            Height = Math.Min(h, SystemParameters.WorkArea.Height);
            MinWidth = Math.Min(Width, resize ? Math.Min(760, w) : 320);
            MinHeight = Math.Min(Height, resize ? 480 : 180);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            ThemeScroll(this);
            UseLayoutRounding = true;
            ResizeMode = resize ? ResizeMode.CanResize : ResizeMode.NoResize;
            System.Windows.Shell.WindowChrome.SetWindowChrome(
                this, new System.Windows.Shell.WindowChrome { CaptionHeight = 0, GlassFrameThickness = new Thickness(0),
                                                              ResizeBorderThickness = new Thickness(resize ? 5 : 0),
                                                              CornerRadius = new CornerRadius(12) });
            var bar = Stack(true, Pad(Ghost(27, true), 16, 0, 9), Txt("px-snip", 17, Ink, true),
                            Pad(Txt(" / ", 15, Muted), 9, 0, 9), Txt(title, 14, Ink, true));
            // 标题栏空白区域负责拖动，按钮自行接收点击。
            var right = Stack(true, Header);
            right.Children.Add(ButtonOf(Icon("最小", 14), () => WindowState = WindowState.Minimized, "最小化", 42, 35));
            if (resize)
                right.Children.Add(ButtonOf(Icon("放大", 14), Toggle, "最大化或还原", 42, 35));
            right.Children.Add(ButtonOf(Icon("关闭", 15), Close, "关闭", 44, 35));
            var row = Pair(bar, Pad(right, 0, 0, 6));
            row.Height = 54;
            row.Background = Brushes.Transparent;
            row.MouseLeftButtonDown += (o, e) =>
            {
                if (e.ClickCount == 2 && resize)
                    Toggle();
                else if (e.LeftButton == MouseButtonState.Pressed)
                    DragMove();
            };
            Recolor = () =>
            {
                ThemeScroll(this);
                ((TextBlock)bar.Children[3]).Text = T(title);
                Title = "px-snip  ·  " + T(title);
                Background = Back;
                Foreground = Paint(Ink);
                ((Image)bar.Children[0]).Source = Ghost(27, true).Source;
                ((TextBlock)bar.Children[1]).Foreground = Paint(Ink);
                ((TextBlock)bar.Children[2]).Foreground = Paint(Muted);
                ((TextBlock)bar.Children[3]).Foreground = Paint(Ink);
                int i = 1;
                foreach (string glyph in resize ? new[] { "最小", "放大", "关闭" } : new[] { "最小", "关闭" })
                {
                    ((Button)right.Children[i++]).Content = Icon(glyph, glyph == "关闭" ? 15 : 14);
                }
            };
            var root = new DockPanel();
            Docked(root, row, Dock.Top);
            root.Children.Add(Host);
            // 精细轮廓在相同底色和系统禁用投影时仍保持边界可见，切换焦点不会改变布局。
            var rim = new Border { Child = root, SnapsToDevicePixels = true };
            depth = new Depth(this);
            // 更新当前主题、缩放及活动状态对应的物理像素轮廓，最大化时收起外框。
            void Frame()
            {
                bool normal = WindowState == WindowState.Normal;
                rim.BorderThickness = new Thickness(normal ? 1 / VisualTreeHelper.GetDpi(this).DpiScaleX : 0);
                rim.BorderBrush = Paint(SystemParameters.HighContrast ? Ink
                                        : Dark                        ? (IsActive ? "#FF827E96" : "#FF625F74")
                                                                      : (IsActive ? "#FFAEAABC" : "#FFC4C2CF"));
                depth.Refresh();
            }
            Content = rim;
            Recolor += Frame;
            Activated += (o, e) => Frame();
            Deactivated += (o, e) => Frame();
            StateChanged += (o, e) => Frame();
            DpiChanged += (o, e) => Frame();
            Frame();
            StateChanged += (o, e) => root.Margin = new Thickness(WindowState == WindowState.Maximized ? 7 : 0);
            PreviewKeyDown += (o, e) =>
            {
                if (HandleEscape && e.Key == Key.Escape && !(this is Editor))
                {
                    e.Handled = true;
                    Close();
                }
            };
        }
        // 切换最大化状态，无返回值。
        void Toggle() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }
    // 选择当前可见活动窗口，避免弹窗被截图层盖住。
    static Window Active() => Application.Current?.Windows.Cast<Window>().FirstOrDefault(w => w.IsActive && w.IsVisible);
    // 显示消息框，返回确认结果，不保存用户内容。
    static MessageBoxResult Dialog(string text, MessageBoxButton buttons = MessageBoxButton.OK)
    {
        text = T(text);
        var owner = Active();
        return owner == null ? MessageBox.Show(text, "px-snip", buttons) : MessageBox.Show(owner, text, "px-snip", buttons);
    }
    // 显式征求破坏性操作的确认，返回布尔值。
    static bool Ask(string msg) => Dialog(msg, MessageBoxButton.YesNo) == MessageBoxResult.Yes;
    // 在带主题的弹窗中输入字符串，取消时返回 null，支持多行内容。
    static string Prompt(string title, string value = "", bool multi = false)
    {
        var owner = Active();
        var w = new Shell(title, 435, multi ? 280 : 190,
                          false) { Owner = owner, Topmost = owner?.Topmost ?? false,
                                   WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen
                                                                         : WindowStartupLocation.CenterOwner };
        var input = Input(value);
        input.AcceptsReturn = multi;
        input.Height = multi ? 125 : 40;
        input.VerticalContentAlignment = VerticalAlignment.Top;
        input.TextWrapping = TextWrapping.Wrap;
        input.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        var ok = Btn("确定", () => w.DialogResult = true, null, true, 86);
        ok.IsDefault = !multi;
        var buttons = Stack(true, Btn("取消", w.Close), ok);
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        w.Host.Children.Add(Pad(Stack(false, input, Pad(buttons, 0, 16)), 20, 10, 20));
        w.Loaded += (o, e) =>
        {
            input.Focus();
            input.SelectAll();
        };
        return w.ShowDialog() == true ? input.Text : null;
    }
}
