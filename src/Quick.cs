// 允许自定义到截图选区的绘制工具，不包括会改变底图大小的工具。
static partial class Px
{
    // 属性延迟求值，避免不同分部类的静态初始化顺序影响启动。
    static string[] QuickPool => new[] { "矩形", "椭圆", "箭头", "画笔",   "文字",   "马赛克", "序号", "聚光",
                                         "气泡", "遮挡", "模糊", "荧光笔", "放大镜", "标尺",   "教程" };
    // 捕获有效组合键并返回标准名称。取消返回 null，清空返回空串，不直接修改系统热键。
    static string RecordShortcut(Window owner, int index)
    {
        var w = new Shell(T(Actions[index]), 495, 245, false) { Owner = owner,
                                                                WindowStartupLocation = WindowStartupLocation.CenterOwner };
        string candidate = cfg.Keys[index];
        var key = Txt(candidate, 21, Accent, true);
        var hint =
            Txt(L("按下组合键。Esc 取消，退格键清空。", "Press a shortcut. Esc cancels, Backspace clears."), 13, Muted);
        var ok = Btn("保存", () => w.DialogResult = true, "完成", true);
        // 检验其他动作占用的组合，更新提示和确认状态。
        void CheckKey(string value)
        {
            candidate = value;
            key.Text = value == "" ? T("已禁用") : value;
            int other = Array.FindIndex(cfg.Keys, s => string.Equals(s, value, StringComparison.OrdinalIgnoreCase));
            ok.IsEnabled = value == "" || other < 0 || other == index;
            hint.Text = ok.IsEnabled ? L("确认后将尝试注册系统快捷键", "Save to register this shortcut with Windows")
                                     : L("此组合已用于 ", "Already assigned to ") + T(Actions[other]);
        }
        w.PreviewKeyDown += (o, e) =>
        {
            var k = e.Key == Key.System ? e.SystemKey : e.Key;
            if (k == Key.Escape || k == Key.Tab || k == Key.Enter)
                return;
            e.Handled = true;
            if (k == Key.Back || k == Key.Delete)
            {
                CheckKey("");
                return;
            }
            if (k == Key.LeftCtrl || k == Key.RightCtrl || k == Key.LeftAlt || k == Key.RightAlt || k == Key.LeftShift ||
                k == Key.RightShift || k == Key.LWin || k == Key.RWin)
                return;
            try
            {
                CheckKey(new KeyGestureConverter().ConvertToInvariantString(new KeyGesture(k, Keyboard.Modifiers)));
            }
            catch (NotSupportedException)
            {
                ok.IsEnabled = false;
                hint.Text = L("请加上 Ctrl、Alt 或使用功能键", "Use Ctrl, Alt or a function key");
            }
        };
        ok.IsDefault = true;
        w.Host.Children.Add(Pad(Stack(false, Box(key, Paper, 10, 14), Pad(hint, 1, 10, 1, 17),
                                      Pair(Btn("清空", () => CheckKey("")), Stack(true, Btn("取消", w.Close), ok))),
                                22, 4, 22));
        // 暂时注销当前实例的热键，防止录制过程本身启动截图。
        bool old = paused;
        try
        {
            paused = true;
            Register();
            return w.ShowDialog() == true ? candidate : null;
        }
        finally
        {
            paused = old;
            Register();
        }
    }
    // 按搜索词过滤现有操作，键盘上下移动，回车执行。对话框关闭后才触发截图。
    static void CommandList(Window owner)
    {
        var w = new Shell(L("查找操作", "Find action"), 555, 510,
                          false) { Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var search = Input();
        var rows = Stack(false);
        int index = 0;
        Action execute = null;
        var data = new List<(string title, string icon, Action run, string key)>();
        for (int i = 0; i < Actions.Length; i++)
        {
            int n = i;
            data.Add((Actions[i], new[] { "截图", "无痕", "历史", "贴图", "识别", "识别", "取色", "贴图", "桌面" }[i],
                      () => Command(n), liveKeys.Length > i ? liveKeys[i] : cfg.Keys[i]));
        }
        data.AddRange(new(string, string, Action,
                          string)[] { ("当前屏幕", "桌面", () => Capture("当前屏幕", false, 0, owner), ""),
                                      ("整个桌面", "多屏", () => Capture("桌面", false, 0, owner), ""),
                                      ("滚动长截图", "长图", () => Capture("长图", false, 0, owner), ""),
                                      ("打开图片", "打开", OpenFile, "Ctrl+O"), ("剪贴板编辑", "画笔", PasteEdit, "Ctrl+V"),
                                      ("贴图管理", "贴图", PinDesk, ""), ("恢复刚关闭的贴图", "撤销", Revive, ""),
                                      ("平铺", "工具", ArrangePins, ""), ("找回贴图", "贴图", Rescue, ""),
                                      ("批量转换", "导出", Batch, ""), ("工具箱", "工具", Toolbox, ""),
                                      ("快捷键", "键盘", () => Settings("快捷键"), ""),
                                      ("设置", "设置", () => Settings(), ""), ("像素年鉴", "收藏", Report, "") });
        var scroll = Scroll(rows);
        // 重建过滤后的命令及高亮项，保留输入焦点；不读取或索引用户文件。
        void Update()
        {
            // 始终索引两种名称，简体中文界面也能输入英语操作词。
            var found = data.Where(d => (d.title + " " + (labels.TryGetValue(d.title, out var en) ? en : "") + " " + d.key)
                                            .IndexOf(search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0)
                            .ToArray();
            rows.Children.Clear();
            index = (int)Clamp(index, 0, found.Length - 1);
            execute = null;
            if (found.Length == 0)
                rows.Children.Add(Pad(Txt(L("没有匹配的操作", "No matching actions"), 14, Muted), 12, 16));
            for (int i = 0; i < found.Length; i++)
            {
                var d = found[i];
                var go = new Action(() =>
                                    {
                                        execute = d.run;
                                        w.DialogResult = true;
                                    });
                if (i == index)
                    execute = d.run;
                var line =
                    Pair(Stack(true, Icon(d.icon, 18, Accent), Pad(Txt(d.title, 14, Ink, true), 12)), Txt(d.key, 12, Muted));
                line.Width = 430;
                var b = ButtonOf(line, go, d.title, double.NaN, 43, i == index ? Paint(Soft) : null);
                rows.Children.Add(b);
            }
            if (index * 43 < scroll.VerticalOffset)
                scroll.ScrollToVerticalOffset(index * 43);
            if ((index + 1) * 43 > scroll.VerticalOffset + scroll.ViewportHeight)
                scroll.ScrollToVerticalOffset((index + 1) * 43 - scroll.ViewportHeight);
        }
        Docked(w.Host, Pad(search, 21, 3, 21, 12), Dock.Top);
        w.Host.Children.Add(Pad(scroll, 18, 0, 18, 18));
        search.TextChanged += (o, e) =>
        {
            index = 0;
            Update();
        };
        search.PreviewKeyDown += (o, e) =>
        {
            if (e.Key == Key.Down || e.Key == Key.Up)
            {
                index += e.Key == Key.Down ? 1 : -1;
                Update();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && execute != null)
            {
                e.Handled = true;
                w.DialogResult = true;
            }
        };
        w.Loaded += (o, e) =>
        {
            search.Focus();
            Update();
        };
        if (w.ShowDialog() == true)
            execute?.Invoke();
    }
    // 在副本上增删和移动常用工具，点击保存才写入设置。选择和输出按钮固定保留。
    static void ConfigureTools(Window owner)
    {
        var w =
            new Shell("截图工具栏", 580, 630) { Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var list = Stack(false);
        var draft = cfg.QuickTools.ToList();
        // 重新显示顺序和上限，点击操作只修改当前草稿。
        void Render()
        {
            list.Children.Clear();
            list.Children.Add(Pad(Txt(L($"常用工具  {draft.Count} / 10", $"Pinned tools  {draft.Count} / 10"), 17, Ink, true),
                                  0, 2, 0, 10));
            foreach (var tool in draft.ToArray())
            {
                int at = draft.IndexOf(tool);
                var prev = Tool("左", "前移",
                                () =>
                                {
                                    draft.Remove(tool);
                                    draft.Insert(at - 1, tool);
                                    Render();
                                });
                prev.IsEnabled = at > 0;
                var next = Tool("右", "后移",
                                () =>
                                {
                                    draft.Remove(tool);
                                    draft.Insert(at + 1, tool);
                                    Render();
                                });
                next.IsEnabled = at < draft.Count - 1;
                list.Children.Add(
                    Pad(Box(Pair(Stack(true, Icon(tool, 18, Accent), Pad(Txt(tool), 10)), Stack(true, prev, next,
                                                                                                Tool("关闭", "移除",
                                                                                                     () =>
                                                                                                     {
                                                                                                         draft.Remove(tool);
                                                                                                         Render();
                                                                                                     }))),
                            Paper, 9, 5),
                        0, 0, 0, 5));
            }
            var more = new WrapPanel();
            foreach (var tool in QuickPool.Except(draft))
            {
                var b = Btn(tool,
                            () =>
                            {
                                draft.Add(tool);
                                Render();
                            },
                            "加");
                b.IsEnabled = draft.Count < 10;
                more.Children.Add(b);
            }
            list.Children.Add(Pad(Txt("更多工具", 15, Muted, true), 0, 12, 0, 6));
            list.Children.Add(more);
        }
        Docked(w.Host,
               Pad(Pair(Btn("恢复默认",
                            () =>
                            {
                                draft = new Config().QuickTools.ToList();
                                Render();
                            }),
                        Stack(true, Btn("取消", w.Close), Btn("保存", () => w.DialogResult = true, "完成", true))),
                   18, 10, 18, 15),
               Dock.Bottom);
        w.Host.Children.Add(Scroll(Pad(list, 22, 2, 22)));
        Render();
        if (w.ShowDialog() == true)
        {
            cfg.QuickTools = draft.ToArray();
            SaveCfg();
        }
    }
}
