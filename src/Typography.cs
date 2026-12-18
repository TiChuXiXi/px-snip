// 富文本编辑以纯文本和格式段保存，粘贴的外来富文本与脚本无法进入工程。
static partial class Px
{
    // 根据插入或替换的文字调整原区间；删除被完全覆盖的样式，保留未改动后缀的格式。
    static void Retext(Mark m, string next)
    {
        int prefix = 0, tail = 0;
        string prior = m.Text;
        while (prefix < prior.Length && prefix < next.Length && prior[prefix] == next[prefix])
            prefix++;
        while (tail < prior.Length - prefix && tail < next.Length - prefix &&
               prior[prior.Length - 1 - tail] == next[next.Length - 1 - tail])
            tail++;
        int end = prior.Length - tail, delta = next.Length - prior.Length;
        foreach (var run in m.Runs)
        {
            int a = run.Offset, b = a + run.Count;
            if (b <= prefix)
                continue;
            if (a >= end)
            {
                run.Offset += delta;
                continue;
            }
            if (a >= prefix && b <= end)
            {
                run.Count = 0;
                continue;
            }
            run.Offset = Math.Min(a, prefix);
            if (a >= prefix)
                run.Offset = next.Length - tail;
            run.Count = Math.Max(0, (b <= end ? prefix : b + delta) - run.Offset);
        }
        m.Runs.RemoveAll(s => s.Count <= 0);
        m.Text = next;
    }
    // 对传入的临时副本编辑样式，返回是否确认。只有窗口内预览发生变化，调用者决定何时替换原对象。
    static bool ComposeText(Mark m)
    {
        var owner = Active();
        var w = new Shell(L("文字与排版", "Typography"), 736,
                          581) { Owner = owner, Topmost = owner?.Topmost ?? false,
                                 WindowStartupLocation =
                                     owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner };
        var edit = Input(m.Text);
        edit.AcceptsReturn = true;
        edit.TextWrapping = TextWrapping.Wrap;
        edit.FontSize = 18;
        edit.Height = 108;
        edit.MaxLength = 100000;
        edit.VerticalContentAlignment = VerticalAlignment.Top;
        edit.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        edit.IsInactiveSelectionHighlightEnabled = true;
        System.Windows.Automation.AutomationProperties.SetName(edit, L("文字内容", "Text"));
        var preview = new Image { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, MaxHeight = 125 };
        var panel = Stack(false);
        var label = Txt("", 12, Muted);
        var apply = Btn(L("应用", "Apply"), () => w.DialogResult = true, "完成", true, 110);
        var hint = Txt(L("选择文字可单独设置样式，Ctrl + Enter 确认", "Select text to style a range. Ctrl + Enter to apply."),
                       12, Muted);
        var previewBox = Box(preview, Soft, 12, 12);
        previewBox.Height = 149;
        // 文本格式按缩放比例生成有限大小的预览。原始字号保留到实际导出。
        void Show()
        {
            apply.IsEnabled = !string.IsNullOrWhiteSpace(m.Text);
            if (!apply.IsEnabled)
            {
                preview.Source = null;
                return;
            }
            var run = m.Typeset(Paint(m.Color));
            double z = Math.Min(1, Math.Min(630 / (run.Width + 36), 126 / (run.Height + 36)));
            preview.Source = Draw(Math.Max(1, (int)Math.Ceiling((run.Width + 36) * z)),
                                  Math.Max(1, (int)Math.Ceiling((run.Height + 36) * z)),
                                  c =>
                                  {
                                      c.PushTransform(new ScaleTransform(z, z));
                                      var at = m.Bubble ? m.Z : m.A;
                                      c.PushTransform(new TranslateTransform(18 - at.X, 18 - at.Y));
                                      m.DrawText(c, at, Paint(m.Bubble ? "#22213A" : m.Color));
                                      c.Pop();
                                      c.Pop();
                                  });
        }
        // 按当前选区决定写入行内或整段，保留焦点与文字范围，防止误修改其他对象。
        void Format(Action<SpanStyle> range, Action all)
        {
            if (edit.SelectionLength == 0)
                all();
            else
            {
                if (m.Runs.Count >= 2048)
                {
                    Dialog(L("样式过多，请先清除格式。", "Clear formatting before adding more styles."));
                    return;
                }
                var s = new SpanStyle { Offset = edit.SelectionStart, Count = edit.SelectionLength };
                range(s);
                m.Runs.Add(s);
            }
            Show();
        }
        // 主题色板仅修改选定的属性，可清除背景或描边。文字颜色也可单独应用于选择范围。
        void ColorMenu(int mode)
        {
            var list = Swatches
                           .Select(color => Item(color,
                                                 () =>
                                                 {
                                                     if (mode == 0)
                                                         Format(r => r.Color = color, () => m.Color = color);
                                                     else if (mode == 1)
                                                     {
                                                         m.Background = color;
                                                         m.Fill = false;
                                                     }
                                                     else
                                                     {
                                                         m.EdgeColor = color;
                                                         m.BorderSize = Math.Max(1, m.BorderSize);
                                                     }
                                                     Show();
                                                 }))
                           .ToList();
            if (mode != 0)
                list.Insert(0, Item(L("清除", "Clear"), () =>
                                                        {
                                                            if (mode == 1)
                                                            {
                                                                m.Background = "";
                                                                m.Fill = false;
                                                            }
                                                            else
                                                                m.BorderSize = 0;
                                                            Show();
                                                        }));
            Menu(list.ToArray());
        }
        var fonts = Fonts.SystemFontFamilies.Select(f => f.Source)
                        .Where(s => s.IndexOfAny(new[] { '#', ':', '/', '\\' }) < 0)
                        .Concat(new[] { m.Font })
                        .Distinct()
                        .OrderBy(x => x);
        var font = Choices(fonts, m.Font, name => Format(s => s.Family = name, () => m.Font = name), 183);
        var sizes = new[] { "10", "12", "14", "16", "18", "20", "22",  "24",  "28",
                            "32", "36", "48", "64", "72", "96", "120", "180", "240" }
                        .Concat(new[] { m.Size.ToString("0.##") })
                        .Distinct();
        var size = Choices(sizes, m.Size.ToString("0.##"),
                           v => Format(s => s.Size = double.Parse(v), () => m.Size = double.Parse(v)), 79);
        edit.TextChanged += (o, e) =>
        {
            Retext(m, edit.Text);
            Show();
        };
        edit.SelectionChanged += (o, e) => label.Text =
            edit.SelectionLength > 0 ? L($"选中 {edit.SelectionLength} 个字符", $"{edit.SelectionLength} selected")
                                     : L("应用于整段", "Whole text");
        edit.PreviewKeyDown += (o, e) =>
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && apply.IsEnabled)
            {
                e.Handled = true;
                w.DialogResult = true;
            }
        };
        var tools = new WrapPanel();
        foreach (var child in new FrameworkElement[] {
                     font, size, Btn(L("加粗", "Bold"), () => Format(s => s.Bold = true, () => m.Bold = !m.Bold)),
                     Btn(L("斜体", "Italic"), () => Format(s => s.Italic = true, () => m.Italic = !m.Italic)),
                     Btn(L("下划线", "Underline"), () => Format(s => s.Underline = true, () => m.Underline = !m.Underline)),
                     Btn(L("字色", "Ink"), () => ColorMenu(0)),
                     Btn(L("清除格式", "Reset"),
                         () =>
                         {
                             m.Runs.Clear();
                             m.Underline = m.Italic = m.Bold = false;
                             Show();
                         })
                 })
            tools.Children.Add(Pad(child, 2, 2, 2, 2));
        var options = new WrapPanel();
        foreach (var button in new[] { Btn(L("背景", "Background"), () => ColorMenu(1)),
                                       Btn(L("描边", "Stroke"), () => ColorMenu(2)),
                                       Btn(L("阴影", "Shadow"),
                                           () =>
                                           {
                                               m.Shadow = !m.Shadow;
                                               Show();
                                           }),
                                       Btn(L("横排 / 竖排", "Vertical"),
                                           () =>
                                           {
                                               m.Vertical = !m.Vertical;
                                               Show();
                                           }),
                                       Btn("RTL", () =>
                                                  {
                                                      m.RTL = !m.RTL;
                                                      edit.FlowDirection =
                                                          m.RTL ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
                                                      Show();
                                                  }) })
            options.Children.Add(button);
        var outline = Range(0, 10, m.BorderSize,
                            v =>
                            {
                                m.BorderSize = v;
                                Show();
                            });
        outline.Width = 96;
        outline.ToolTip = L("描边宽度", "Stroke width");
        options.Children.Add(outline);
        panel.Children.Add(Pair(hint, label));
        panel.Children.Add(Pad(tools, 0, 12, 0, 8));
        panel.Children.Add(edit);
        panel.Children.Add(Pad(options, 0, 6, 0, 9));
        panel.Children.Add(previewBox);
        Docked(
            w.Host,
            Pad(Pair(Txt(L("实时预览", "Live preview"), 13, Muted), Stack(true, Btn("取消", w.Close), apply)), 22, 9, 22, 17),
            Dock.Bottom);
        w.Host.Children.Add(Scroll(Pad(panel, 22, 4, 22, 6)));
        w.Loaded += (o, e) =>
        {
            Show();
            edit.Focus();
            edit.SelectAll();
        };
        return w.ShowDialog() == true;
    }
}