// 绘图工具选择器。只修改当前工具和视图，搜索串不保存到历史或配置。
static partial class Px
{
    static readonly(string title, string en, string[] tools)[] toolSections = {
        ("选择与组织", "Select & arrange", new[] { "选择", "框选", "裁剪", "取色", "标尺" }),
        ("基础形状", "Shapes", new[] { "矩形", "圆角矩形", "圆", "椭圆", "三角形", "星形", "多边形" }),
        ("线与箭头", "Lines & arrows",
         new[] { "直线", "虚线", "折线", "贝塞尔", "箭头", "双向箭头", "曲线箭头", "手绘箭头" }),
        ("画笔", "Brushes",
         new[] { "画笔", "铅笔", "钢笔", "马克笔", "荧光笔", "喷枪", "涂鸦擦除", "下划线", "波浪线", "手绘圈" }),
        ("文字与引导", "Text & guidance",
         new[] { "文字", "序号", "气泡", "教程", "聚光", "多边形聚光", "路径聚光", "放大镜" }),
        ("图片与保护", "Images & privacy", new[] { "图片", "贴纸", "水印", "图片水印", "马赛克", "模糊", "遮挡" })
    };
    partial class Editor
    {
        // 弹出可搜索的工具集合，Enter 选择第一项，Tab 在选项间移动，Esc 不影响当前状态。
        public void ToolShelf()
        {
            if (board.Working)
                return;
            var w = new Shell(L("绘图工具", "Drawing tools"), 812,
                              704) { Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            var keyword = Input();
            var items = Stack(false);
            var scroller = Scroll(items);
            string first = null;
            var count = Txt("", 13, Muted);
            var tip = Txt(L("输入工具名称或快捷键，回车选用", "Search by name or shortcut. Enter selects the first match."),
                          12, Muted);
            System.Windows.Automation.AutomationProperties.SetName(keyword, L("查找绘图工具", "Search drawing tools"));
            // 切换笔刷前先关闭模态工具窗，键盘焦点回到画板。
            void Choose(string name)
            {
                if (name == null)
                    return;
                w.Close();
                board.Pick(name);
                board.Focus();
            }
            // 匹配固定中文键、英语名称、分类和可见的快捷键，按稳定的类别次序绘制。
            void Populate()
            {
                items.Children.Clear();
                first = null;
                string key = keyword.Text.Trim();
                int matches = 0;
                foreach (var group in toolSections)
                {
                    string title = L(group.title, group.en);
                    var rows = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4 };
                    foreach (var name in group.tools)
                    {
                        var shortcut = drawingKeys.FirstOrDefault(kv => kv.Value == name).Key;
                        var hot = shortcut == Key.None ? "" : shortcut.ToString();
                        var en = labels.TryGetValue(name, out var word) ? word : "";
                        bool alpha = key.Length == 1 && key[0] < 128;
                        if (key.Length > 0 && (alpha ? !string.Equals(key, hot, StringComparison.OrdinalIgnoreCase)
                                                     : (name + " " + en + " " + group.title + " " + group.en)
                                                               .IndexOf(key, StringComparison.OrdinalIgnoreCase) < 0))
                            continue;
                        if (first == null)
                            first = name;
                        matches++;
                        bool active = name == board.ToolName;
                        var label = Txt(name, 13, active ? Accent : Ink, active);
                        label.ToolTip = ToolHint(name);
                        var row = new DockPanel();
                        Docked(row, Pad(Icon(name, 18, active ? Accent : Ink), 1, 0, 10), Dock.Left);
                        if (hot != "")
                            Docked(row, Pad(Txt(hot, 11, Muted, true), 4), Dock.Right);
                        row.Children.Add(label);
                        var button =
                            ButtonOf(row, () => Choose(name), ToolHint(name), double.NaN, 39, active ? Paint(Soft) : null);
                        row.Width = English ? 145 : 137;
                        System.Windows.Automation.AutomationProperties.SetHelpText(button, title);
                        rows.Children.Add(Pad(button, 2, 1, 2, 1));
                    }
                    if (rows.Children.Count == 0)
                        continue;
                    items.Children.Add(Pad(Txt(title, 13, Muted, true), 9, 9, 0, 5));
                    items.Children.Add(Box(rows, Paper, 12, 5));
                }
                count.Text = matches + " / " + (Tools.Length + Extras.Length);
                if (matches == 0)
                    items.Children.Add(Pad(
                        Txt(L("没有匹配工具，试试「箭头」或「聚光」。", "No results. Try Arrow or Spotlight."), 15, Muted),
                        12, 20));
                scroller.ScrollToTop();
            }
            keyword.TextChanged += (o, e) => Populate();
            keyword.KeyDown += (o, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    Choose(first);
                }
            };
            var head = new DockPanel();
            Docked(head, Pad(Icon("搜索", 18, Muted), 2, 0, 8), Dock.Left);
            Docked(head, Pad(count, 12, 0, 4), Dock.Right);
            head.Children.Add(keyword);
            Docked(w.Host, Pad(head, 20, 3, 20, 8), Dock.Top);
            Docked(w.Host, Pad(tip, 22, 8, 22, 13), Dock.Bottom);
            w.Host.Children.Add(Pad(scroller, 18, 0, 18));
            Populate();
            w.ContentRendered += (o, e) => keyword.Focus();
            w.ShowDialog();
        }
    }
}