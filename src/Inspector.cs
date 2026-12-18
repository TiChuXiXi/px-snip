// 标注对象的几何编辑与快捷工具。单位采用原图物理像素，不受画布缩放影响。
static partial class Px
{
    static readonly Dictionary<Key, string> drawingKeys =
        new() { [Key.V] = "选择",   [Key.R] = "矩形", [Key.L] = "直线", [Key.A] = "箭头",
                [Key.B] = "画笔",   [Key.T] = "文字", [Key.N] = "序号", [Key.H] = "荧光笔",
                [Key.M] = "马赛克", [Key.X] = "遮挡", [Key.S] = "聚光", [Key.G] = "教程" };
    // 按工具名称生成带快捷键的悬停提示，返回本地化文本。
    static string ToolHint(string kind)
    {
        var key = drawingKeys.FirstOrDefault(p => p.Value == kind).Key;
        return T(kind) + (key == Key.None ? "" : "    " + key);
    }
    // 仅处理无修饰键的绘图操作。输入框和按键组合由窗口先行处理。
    static bool DrawingKey(Board board, Key key)
    {
        if (Keyboard.Modifiers != ModifierKeys.None || board.Working || !drawingKeys.TryGetValue(key, out var name))
            return false;
        board.Pick(name);
        return true;
    }
    // 修改指定图形的未旋转边界，线段保留方向，自由笔迹按两轴同步缩放。
    static void PlaceObject(Mark m, double x, double y, double width, double height)
    {
        var before = m.Bounds();
        if (m.Bubble || m.Kind == "文字" || m.Kind == "贴纸" || m.Kind == "序号")
        {
            m.Move(x - before.X, y - before.Y);
            return;
        }
        double kx = before.Width > 0 ? width / before.Width : 1, ky = before.Height > 0 ? height / before.Height : 1;
        // 将原始路径点投影到目标边界，不累积多次移动产生的差值。
        P Map(P p) => new P(x + (p.X - before.X) * kx, y + (p.Y - before.Y) * ky);
        var a = Map(m.A);
        var z = Map(m.Z);
        m.X = a.X;
        m.Y = a.Y;
        m.U = z.X;
        m.V = z.Y;
        for (int i = 0; i < m.Trail.Count; i++)
            m.Trail[i] = Map(m.Trail[i]);
    }
    partial class Editor
    {
        // 输入单选对象，返回几何属性控件。回车或确认后一次性创建撤销点，错误输入不动原件。
        FrameworkElement GeometryPanel(Mark m)
        {
            var area = m.Bounds();
            bool size = !m.Bubble && m.Kind != "文字" && m.Kind != "序号" && m.Kind != "贴纸";
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
            // 返回具有可访问名称的局部数值框，并加入面板。
            TextBox Field(string name, double value, bool enabled = true)
            {
                var input = Input(value.ToString("0.##"), 69);
                input.IsEnabled = enabled;
                input.FontSize = 12;
                input.Padding = new Thickness(5, 3, 5, 3);
                System.Windows.Automation.AutomationProperties.SetName(input, name);
                grid.Children.Add(Pad(Pair(Txt(name, 12, Muted), input), 1, 2, 7, 2));
                return input;
            }
            var fields =
                new[] { Field("X", area.X), Field("Y", area.Y),
                        Field(m.Bubble ? "↗ X" : "W", m.Bubble ? m.X : area.Width, m.Bubble || size && area.Width > 0),
                        Field(m.Bubble ? "↗ Y" : "H", m.Bubble ? m.Y : area.Height, m.Bubble || size && area.Height > 0) };
            var error = Txt("", 12, Dark ? "#FF9CAD" : "#AF2345");
            error.Visibility = Visibility.Collapsed;
            // 同步四个输入框并校验边界，避免无效坐标写入工程。
            void Apply()
            {
                double[] v = new double[4];
                for (int i = 0; i < 4; i++)
                {
                    if (!double.TryParse(fields[i].Text, NumberStyles.Float, CultureInfo.CurrentCulture, out v[i]) ||
                        double.IsNaN(v[i]) || Math.Abs(v[i]) > 65535 ||
                        (i >= 2 && fields[i].IsEnabled && !m.Bubble && v[i] <= 0))
                    {
                        error.Text = L("请检查位置或尺寸", "Check position or size");
                        error.Visibility = Visibility.Visible;
                        fields[i].Focus();
                        fields[i].SelectAll();
                        return;
                    }
                }
                board.Before();
                PlaceObject(m, v[0], v[1], v[2], v[3]);
                if (m.Bubble)
                {
                    m.X = v[2];
                    m.Y = v[3];
                }
                board.Sync(true);
            }
            foreach (var field in fields)
                field.KeyDown += (o, e) =>
                {
                    if (e.Key == Key.Enter)
                    {
                        Apply();
                        e.Handled = true;
                    }
                };
            var note = Txt(m.Bubble ? L("位置与锚点", "Position & anchor") : L("位置与尺寸", "Position & size"), 13, Muted);
            return Stack(false, Pair(note, Btn(L("应用", "Apply"), Apply, "完成", false, double.NaN, 31)), grid, error);
        }
        // 接收十六进制颜色，修改所选图形及新图形的默认色。无痕编辑器不写全局色板。
        void CustomColor()
        {
            var s = Prompt("输入 #RRGGBB", board.Current?.Color ?? board.Tint);
            if (string.IsNullOrWhiteSpace(s))
                return;
            try
            {
                var color = Hex(Col(s.Trim()));
                board.Tint = color;
                board.Change(m => m.Color = color);
            }
            catch (FormatException)
            {
                Dialog("请输入有效的十六进制颜色。");
            }
        }
    }
}
