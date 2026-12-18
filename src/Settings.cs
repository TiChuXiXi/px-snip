// 可持久化的偏好和独立清理入口。安装版才提供系统启动项。
static partial class Px
{
    // 输入已完成的普通截图、贴图标志和识别字数，只累加匿名数字，返回可选的成就提示。
    static string Record(Bmp b, bool pin, int words = 0)
    {
        if (!cfg.Stats || cfg.Mode == "极简")
            return "";
        var t = DateTime.Now;
        string date = t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string year = date.Substring(0, 4);
        var before = BeforeBadge(year);
        db.Tx(() =>
              {
                  db.Q("INSERT OR IGNORE INTO stats VALUES(?,?,0,0,0,0,0,0)", date, t.Hour);
                  db.Q("UPDATE stats SET n=n+?,px=px+?,words=words+?,pins=pins+?,squares=squares+?,tiny=tiny+? WHERE day=? " +
                           "AND hour=?",
                       b != null, b == null ? 0 : (long)b.PixelWidth * b.PixelHeight, words, pin,
                       b != null && b.PixelWidth == b.PixelHeight, b?.PixelWidth == 1 && b.PixelHeight == 1, date, t.Hour);
              });
        return Earned(year, before);
    }
    // 按本机日历年查询已授权的统计，切换年份只重新读取该年的汇总数字。
    static void Report()
    {
        var w = new Shell("我的像素年鉴", 910, 795);
        var p = Stack(false);
        var years = db.Q("SELECT DISTINCT substr(day,1,4) FROM stats UNION SELECT substr(day,1,4) FROM savings")
                        .Select(r => r[0].ToString())
                        .Append(DateTime.Today.Year.ToString())
                        .Distinct()
                        .OrderByDescending(s => s)
                        .ToArray();
        int year = DateTime.Today.Year;
        // 重建当前年份的计数器、日历热力格和达成记录，不写入或读取截图内容。
        void Render()
        {
            p.Children.Clear();
            var values = db.Q("SELECT day,sum(n),sum(px),sum(words),sum(pins),sum(squares),sum(tiny),sum(case when hour=3 " +
                                  "then n else 0 end) FROM stats WHERE substr(day,1,4)=? GROUP BY day",
                              year.ToString());
            var days = values.ToDictionary(r => r[0].ToString(), r => r.Skip(1).Cast<long>().ToArray());
            long amount = db.N("SELECT sum(bytes) FROM savings WHERE substr(day,1,4)=?",
                               year.ToString("D4", CultureInfo.InvariantCulture));
            var totals = Enumerable.Range(0, 7).Select(i => days.Values.Sum(v => v[i])).Append(amount).ToArray();
            var first = new DateTime(year, 1, 1);
            int offset = ((int)first.DayOfWeek + 6) % 7, streak = 0, best = 0;
            var heat = new Grid();
            int weeks = (offset + (DateTime.IsLeapYear(year) ? 366 : 365) + 6) / 7;
            for (int i = 0; i < weeks; i++)
                heat.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < 7; i++)
                heat.RowDefinitions.Add(new RowDefinition { Height = new GridLength(17) });
            for (int i = 0; i < (DateTime.IsLeapYear(year) ? 366 : 365); i++)
            {
                var date = first.AddDays(i);
                string stamp = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                days.TryGetValue(stamp, out var day);
                streak = day == null ? 0 : streak + 1;
                best = Math.Max(best, streak);
                var cell = Box(null, day == null ? Soft : Accent, 3, 0, "");
                cell.Opacity =
                    day == null ? (date > DateTime.Today ? .25 : .65) : Math.Min(1, .4 + Math.Log(1 + day[0]) * .17);
                cell.ToolTip =
                    stamp + "   ·   " + T("截图") + " " + (day?[0] ?? 0) + "   ·   " + T("贴图") + " " + (day?[3] ?? 0);
                Grid.SetColumn(cell, (i + offset) / 7);
                Grid.SetRow(cell, (i + offset) % 7);
                heat.Children.Add(Pad(cell, 1, 1, 1, 1));
            }
            p.Children.Add(Pair(
                Txt(L($"活跃 {days.Count} 天   ·   最长连续 {best} 天", $"{days.Count} active days   ·   Best streak {best}"),
                    21, Ink, true),
                Choices(years, year.ToString(),
                        s =>
                        {
                            year = int.Parse(s);
                            Render();
                        },
                        108)));
            var metrics = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4 };
            int index = 0;
            foreach (var label in new[] { "截图", L("像素", "Pixels"), L("识别字数", "Characters"), "贴图" })
            {
                metrics.Children.Add(Pad(
                    Box(Stack(false, Txt(label, 13, Muted), Pad(Txt(totals[index++].ToString("N0"), 19, Ink, true), 0, 8)),
                        Paper, 12, 16),
                    4));
            }
            p.Children.Add(Pad(metrics, -4, 23, -4, 20));
            p.Children.Add(
                Box(Stack(false,
                          Txt(L("每列为一周，颜色越深截图越多", "Weeks run left to right. Darker days have more captures."),
                              13, Muted),
                          Pad(heat, 0, 16)),
                    Paper, 13, 15));
            p.Children.Add(Pad(DayChart(year, amount), 0, 12));
            if (cfg.ShowBadges)
            {
                var badges = new WrapPanel();
                var progress = BadgeCounts(year.ToString("D4", CultureInfo.InvariantCulture), totals);
                index = 0;
                foreach (string name in BadgeNames())
                {
                    long n = progress[index];
                    bool hit = n >= BadgeTargets[index];
                    var badge = Box(Stack(true, Icon(hit ? "完成" : "收藏", 15, hit ? Accent : Muted),
                                          Pad(Txt(name, 13, hit ? Ink : Muted, true), 6)),
                                    hit ? Soft : Paper, 10, 10, "");
                    badge.ToolTip = n + " / " + BadgeTargets[index++];
                    System.Windows.Automation.AutomationProperties.SetName(badge, T(name) + " " + badge.ToolTip);
                    badges.Children.Add(Pad(badge, 0, 7, 8));
                }
                p.Children.Add(Pad(badges, 0, 12));
            }
            if (!cfg.Stats || cfg.Mode == "极简")
                p.Children.Add(Pad(Txt(L("本地统计已暂停", "Local statistics are paused"), 13, Muted), 0, 16));
        }
        w.Host.Children.Add(Scroll(Pad(p, 30, 8, 30, 24)));
        Render();
        w.Show();
    }
    // 设置页的开关控件按提交结果显示；不使用系统复选框的默认白底。
    static Button Switch(bool enabled, Action click)
    {
        var dot = Box(null, "White", 12, 0, "");
        dot.Width = dot.Height = 17;
        dot.HorizontalAlignment = enabled ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        var track = Box(dot, enabled ? Accent : "#A29EB6", 13, 3, "");
        track.Width = 44;
        track.Height = 23;
        return ButtonOf(track, click, enabled ? "开启" : "关闭", 50, 32);
    }
    static Action<string> openSection;
    // 配置窗口采用分类导航。变更策略在执行前计算实际受影响数量。
    static void Settings(string tab = "常规")
    {
        if (settings != null)
        {
            openSection?.Invoke(tab);
            Wake(settings);
            return;
        }
        var w = settings = new Shell("设置", 910, 670);
        w.Closed += (o, e) =>
        {
            settings = null;
            openSection = null;
        };
        var nav = Stack(false);
        var panel = Stack(false);
        var sc = Scroll(panel);
        var left = Box(Scroll(nav), Paper, 16, 13);
        left.Width = 179;
        Docked(w.Host, Pad(left, 18, 0, 10, 18), Dock.Left);
        w.Host.Children.Add(Pad(Box(sc, Paper, 16, 20), 0, 0, 18, 18));
        // 保存普通设置并刷新所有由工作台持有的窗口。
        void Apply()
        {
            if (!Simulate)
                Halt();
            if (!Animated)
            {
                flourish?.Close();
                flourish = null;
            }
            SaveCfg();
            Register();
            TrayMenu();
            foreach (var shell in app.Windows.OfType<Shell>().ToArray())
            {
                shell.Recolor();
                shell.Refresh?.Invoke();
            }
        }
        // 对新的保留设置统一预演，取消则不修改配置或数据库。
        void Policy(Action<Config> update)
        {
            var copy = ParseConfig(Json().Serialize(cfg));
            update(copy);
            var plan = Plan(copy);
            if (plan.ids.Any() &&
                !Ask(L($"将清理 {plan.ids.Count} 条普通历史，预计回收 {SizeOf(plan.bytes)} 图像与图层数据。是否继续？",
                       $"Remove {plan.ids.Count} captures and reclaim about {SizeOf(plan.bytes)} in images and layers?")))
            {
                Render();
                return;
            }
            cfg = copy;
            Apply();
            Remove(plan.ids);
        }
        // 生成标题、说明和右侧操作，说明在较窄窗口自动换行。
        void Row(string title, string desc, FrameworkElement control)
        {
            System.Windows.Automation.AutomationProperties.SetName(
                control, T(title) + " " + System.Windows.Automation.AutomationProperties.GetName(control));
            var sub = Txt(desc, 12, Muted);
            sub.TextWrapping = TextWrapping.Wrap;
            var line = Pair(Pad(Stack(false, Txt(title, 15, Ink, true), Pad(sub, 0, 5)), 0, 0, 12), control);
            panel.Children.Add(new Border { Child = line, Padding = new Thickness(4, 15 * Density, 4, 15 * Density),
                                            BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = Paint(Edge) });
        }
        // 构建受配置字段控制的切换操作。
        void Toggle(string title, string desc, bool current, Action<bool> change) => Row(title, desc,
                                                                                         Switch(current, () =>
                                                                                                         {
                                                                                                             change(!current);
                                                                                                             Apply();
                                                                                                         }));
        // 受限整数编辑，越界值不落盘。
        Button Number(int value, int min, int max, Action<int> change) =>
            Btn(value.ToString(), () =>
                                  {
                                      var s =
                                          Prompt(L($"输入 {min} 到 {max} 之间的整数", $"Enter a number from {min} to {max}"),
                                                 value.ToString());
                                      if (s == null)
                                          return;
                                      if (int.TryParse(s, out int n) && n >= min && n <= max)
                                          change(n);
                                      else
                                          Dialog("数值超出范围。");
                                  });
        // 更新一个导航分类，不变更其他分类的配置。
        void Render()
        {
            w.Background = Back;
            w.Foreground = Paint(Ink);
            left.Background = Paint(Paper);
            ((Border)sc.Parent).Background = Paint(Paper);
            nav.Children.Clear();
            panel.Children.Clear();
            nav.Children.Add(Pad(Ghost(67, true), 0, 10));
            var name = Txt("px-snip", 20, Ink, true);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            nav.Children.Add(Pad(name, 0, 5, 0, 24));
            var tabs = new[] { "常规", "截图", "快捷键", "存储", "实验室", "关于" };
            string[] icons = { "设置", "截图", "工具", "打开", "魔法", "教程" };
            for (int i = 0; i < tabs.Length; i++)
            {
                string section = tabs[i];
                var btn = Btn(section,
                              () =>
                              {
                                  tab = section;
                                  Render();
                                  sc.ScrollToTop();
                              },
                              icons[i], section == tab, 148, 43);
                nav.Children.Add(Pad(btn, 0, 3));
            }
            panel.Children.Add(Pad(Txt(tab, 21, Ink, true), 2, 2, 0, 9));
            if (tab == "常规")
            {
                Row("Language / 语言",
                    L("自动跟随系统，已打开的其他窗口重新打开后生效",
                      "Automatic uses Windows. Reopen other windows to refresh."),
                    Choices(new[] { "Auto", "简体中文", "English" },
                            cfg.Language == "en"   ? "English"
                            : cfg.Language == "zh" ? "简体中文"
                                                   : "Auto",
                            v =>
                            {
                                cfg.Language = v == "English" ? "en" : v == "简体中文" ? "zh" : "Auto";
                                Apply();
                            }));
                var themes = Stack(true);
                foreach (string s in new[] { "晴空", "幻雾", "幽夜", "跟随系统" })
                {
                    var btn = Btn(s,
                                  () =>
                                  {
                                      cfg.Theme = s;
                                      Apply();
                                  },
                                  null, s == cfg.Theme);
                    themes.Children.Add(btn);
                }
                Row("外观主题", "界面切换不影响导出颜色", themes);
                Row("强调色", "留空恢复主题默认值",
                    Btn(string.IsNullOrEmpty(cfg.Accent) ? "使用默认" : cfg.Accent,
                        () =>
                        {
                            var s = Prompt("输入 #RRGGBB", cfg.Accent);
                            if (s == null)
                                return;
                            if (s != "")
                                s = Hex(Col(s));
                            cfg.Accent = s;
                            Apply();
                        },
                        "取色"));
                // 四项自定义仅调整窗口绘制，不参与图片或工程的参数序列化。
                ComboBox ScaleChoice(int[] values, int current, Action<int> setter)
                {
                    return Choices(values.Append(current).Distinct().OrderBy(i => i).Select(i => i + "%"), current + "%",
                                   s =>
                                   {
                                       setter(int.Parse(s.TrimEnd('%')));
                                       Apply();
                                   },
                                   105);
                }
                Row(L("面板不透明度", "Panel opacity"),
                    L("调节面板和窗口背景之间的透光程度", "Blend panels with the window background"),
                    ScaleChoice(new[] { 72, 80, 88, 92, 96, 100 }, cfg.PanelOpacity, n => cfg.PanelOpacity = n));
                Row(L("控件圆角", "Corner radius"), L("保留画布、标注和选区的实际几何", "Applies only to controls and cards"),
                    ScaleChoice(new[] { 0, 50, 75, 100, 125, 150 }, cfg.Roundness, n => cfg.Roundness = n));
                Row(L("控件密度", "Control size"), L("改变按钮和设置项的间距", "Adjust button size and row spacing"),
                    ScaleChoice(new[] { 82, 92, 100, 108, 115 }, cfg.Density, n => cfg.Density = n));
                Row(L("动效速度", "Animation speed"),
                    L("调整过渡速度，惯性和重力保持一致", "Changes transitions without changing gravity or momentum"),
                    ScaleChoice(new[] { 50, 75, 100, 125, 150, 200 }, cfg.Speed, n => cfg.Speed = n));
                Toggle("关闭动画", L("减少窗口反馈和桌宠动效", "Reduce window and companion motion"), !cfg.Motion,
                       v =>
                       {
                           cfg.Motion = !v;
                           PetState();
                       });
                Toggle("重启恢复贴图", "仅保存普通贴图，关闭该选项会清空恢复副本", cfg.RestorePins,
                       v =>
                       {
                           cfg.RestorePins = v;
                           if (!v)
                               StorePins();
                       });
                if (Installed)
                {
                    const string key = @"Software\Microsoft\Windows\CurrentVersion\Run";
                    using var k = Registry.CurrentUser.OpenSubKey(key);
                    Toggle("登录时启动", "登录后静默驻留托盘", k?.GetValue("px-snip") != null,
                           v =>
                           {
                               using var writable = Registry.CurrentUser.CreateSubKey(key);
                               if (v)
                                   writable.SetValue("px-snip", "\"" + F.Application.ExecutablePath + "\" --tray");
                               else
                                   writable.DeleteValue("px-snip", false);
                           });
                }
                Row("配置文件", "可跨版本备份配置，不包含截图数据库",
                    Stack(
                        true,
                        Btn("导出",
                            () =>
                            {
                                string path = ChoosePath("设置", "json", "px-snip-settings");
                                if (path != null)
                                    Atomic(path, Encoding.UTF8.GetBytes(Json().Serialize(cfg)));
                            }),
                        Btn("导入",
                            () =>
                            {
                                var dialog = new OpenFileDialog { Filter = T("设置|*.json") };
                                if (dialog.ShowDialog() == true)
                                {
                                    var c = ParseConfig(File.ReadAllText(dialog.FileName));
                                    c.AutoSave = false;
                                    var plan = Plan(c);
                                    if (Ask(L(
                                            $"应用导入配置？将清理 {plan.ids.Count} 条记录，自动保存保持关闭。",
                                            $"Import these settings and delete {plan.ids.Count} captures? Autosave will stay off.")))
                                    {
                                        cfg = c;
                                        Apply();
                                        PetState();
                                        Prune();
                                    }
                                }
                            })));
            }
            else if (tab == "截图")
            {
                Row("截图工具栏",
                    L("调整常用工具顺序，其余项目保留在更多中", "Reorder pinned tools. Other tools stay in More."),
                    Btn("自定义", () => ConfigureTools(w), "设置"));
                Toggle("默认复制", "按 Enter 完成后复制到剪贴板", cfg.Copy, v => cfg.Copy = v);
                Toggle("自动保存", "仅普通截图生效，需指定有效文件夹", cfg.AutoSave,
                       v =>
                       {
                           if (v && !Directory.Exists(cfg.Folder))
                           {
                               using var dlg = new F.FolderBrowserDialog();
                               if (dlg.ShowDialog() != F.DialogResult.OK)
                                   return;
                               cfg.Folder = dlg.SelectedPath;
                           }
                           cfg.AutoSave = v;
                       });
                Row("导出位置", cfg.Folder == "" ? "每次询问" : cfg.Folder,
                    Btn("更改",
                        () =>
                        {
                            using var dlg = new F.FolderBrowserDialog();
                            if (dlg.ShowDialog() == F.DialogResult.OK)
                            {
                                cfg.Folder = dlg.SelectedPath;
                                Apply();
                            }
                        },
                        "打开"));
                Row("文件名模板", FileTitle(),
                    Btn("编辑", () =>
                                {
                                    var s = Prompt("文件名模板", cfg.Pattern);
                                    if (!string.IsNullOrEmpty(s))
                                    {
                                        cfg.Pattern = s;
                                        Apply();
                                    }
                                }));
                Row("默认格式", "PNG   JPEG   WebP   BMP   JXL",
                    Choices(Formats, cfg.Format,
                            s =>
                            {
                                cfg.Format = s;
                                Apply();
                            }));
                Row("PNG 压缩等级", "0 至 9，像素无损",
                    Number(cfg.Compression, 0, 9,
                           n =>
                           {
                               cfg.Compression = n;
                               Apply();
                           }));
                Row(L("JPEG 质量", "JPEG quality"), "只影响有损副本",
                    Number(cfg.Quality, 1, 100,
                           n =>
                           {
                               cfg.Quality = n;
                               Apply();
                           }));
                Toggle(L("WebP 无损", "Lossless WebP"), L("禁用后按 WebP 质量编码", "When off, use the WebP quality setting"),
                       cfg.Lossless, v => cfg.Lossless = v);
                if (!cfg.Lossless)
                    Row(L("WebP 质量", "WebP quality"), "只影响有损副本",
                        Number(cfg.WebQuality, 1, 100,
                               n =>
                               {
                                   cfg.WebQuality = n;
                                   Apply();
                               }));
                Toggle(L("JXL 无损", "Lossless JXL"),
                       L("禁用后按 JPEG XL 质量编码", "When off, use the JPEG XL quality setting"), cfg.JxlExact,
                       v => cfg.JxlExact = v);
                if (!cfg.JxlExact)
                    Row(L("JXL 质量", "JXL quality"), "只影响有损副本",
                        Number(cfg.JxlQuality, 1, 100,
                               n =>
                               {
                                   cfg.JxlQuality = n;
                                   Apply();
                               }));
                Row("缩放比例", "百分比，100 为原尺寸",
                    Number(cfg.Scale, 5, 400,
                           n =>
                           {
                               cfg.Scale = n;
                               Apply();
                           }));
                Row("定时截图", "延迟秒数",
                    Number(cfg.Delay, 1, 90,
                           n =>
                           {
                               cfg.Delay = n;
                               Apply();
                           }));
                Row("选区颜色", "留空恢复强调色",
                    Btn(string.IsNullOrEmpty(cfg.Outline) ? "默认" : cfg.Outline, () =>
                                                                                  {
                                                                                      var s =
                                                                                          Prompt("输入 #RRGGBB", cfg.Outline);
                                                                                      if (s == null)
                                                                                          return;
                                                                                      cfg.Outline =
                                                                                          s == "" ? "" : Hex(Col(s));
                                                                                      Apply();
                                                                                  }));
            }
            else if (tab == "快捷键")
            {
                Row("全局快捷键",
                    conflicts == "" ? (paused ? "已暂停" : "点击按键修改，清空可禁用") : T("冲突或无效   ") + conflicts,
                    Btn("恢复默认", () =>
                                    {
                                        cfg.Keys = new Config().Keys;
                                        Apply();
                                    }));
                for (int i = 0; i < Actions.Length; i++)
                {
                    int k = i;
                    Row(Actions[i],
                        liveKeys.Length > k && liveKeys[k] != cfg.Keys[k]
                            ? T("当前生效   ") + (liveKeys[k] == "" ? T("未启用") : liveKeys[k])
                            : "支持 Ctrl、Alt、Shift 和功能键",
                        Btn(cfg.Keys[i] == "" ? "已禁用" : cfg.Keys[i], () =>
                                                                        {
                                                                            var s = RecordShortcut(w, k);
                                                                            if (s != null)
                                                                            {
                                                                                cfg.Keys[k] = s.Trim();
                                                                                Apply();
                                                                            }
                                                                        }));
                }
            }
            else if (tab == "存储")
            {
                long src = db.N("SELECT sum(length(png)) FROM src"),
                     star = db.N("SELECT sum(length(png)) FROM src WHERE hash IN (SELECT hash FROM shot WHERE fav=1)"),
                     cache = db.N("SELECT sum(length(thumb)) FROM shot"), pinsize = db.N("SELECT sum(length(png)) FROM pins");
                Row("数据目录", Root, Btn("打开目录", () => Process.Start("explorer.exe", "\"" + Root + "\""), "打开"));
                if (!memory)
                    Row("数据迁移", "含原图与设置，迁入前自动要求备份",
                        Stack(true, Btn("备份", Backup, "导出"), Btn("迁入", Migrate, "打开")));
                Toggle("保留截图历史", "无痕、单独取色和取字不入库", cfg.History, v => cfg.History = v);
                var days = new Dictionary<string, int> { { "1 小时", 1 },   { "1 天", 24 },   { "3 天", 72 },
                                                         { "7 天", 168 },   { "15 天", 360 }, { "30 天", 720 },
                                                         { "90 天", 2160 }, { "永久", 0 },    { "自定义", -1 } };
                Row("保留时长",
                    L($"当前 {(cfg.Hours==0?"永久":cfg.Hours+" 小时")}，收藏不参与自动清理",
                      "Favorites are excluded. " + (cfg.Hours == 0 ? "Forever" : cfg.Hours + " hours")),
                    Choices(days.Keys, days.FirstOrDefault(p => p.Value == cfg.Hours).Key ?? "自定义",
                            s =>
                            {
                                int n = days[s];
                                if (n < 0 && (!int.TryParse(Prompt("保留小时数", "48"), out n) || n < 1 || n > 876000))
                                {
                                    Render();
                                    return;
                                }
                                Policy(c => c.Hours = n);
                            }));
                Row("普通历史上限", "条数，0 表示不限制", Number(cfg.Limit, 0, 1000000, n => Policy(c => c.Limit = n)));
                Row("容量上限", "单位 MiB，0 表示不限制",
                    Number(cfg.Megabytes, 0, 999999, n => Policy(c => c.Megabytes = n)));
                var plan = Plan(cfg, true);
                var temporary = TemporaryFiles().ToArray();
                long oldTemp = temporary.Sum(f => f.Length);
                long countStar = db.N("SELECT count(*) FROM shot WHERE fav=1");
                long normal = db.N("SELECT count(*) FROM shot WHERE fav=0");
                if (storagePause.Length > 0)
                    panel.Children.Add(Pad(Txt(storagePause, 13, Accent), 0, 9));
                Row(L("可独立清理", "Reclaimable data") + "   " + SizeOf(plan.bytes),
                    L("普通历史、独占底图与预览，不含收藏和编辑中的项目。",
                      "Unprotected captures and previews. Excludes favorites and open projects."),
                    Btn(L("恢复默认规则", "Reset limits"), () => Policy(c =>
                                                                        {
                                                                            c.Hours = 2160;
                                                                            c.Megabytes = 1024;
                                                                            c.Limit = 0;
                                                                            c.Optimize = "均衡";
                                                                            c.ClearOnQuit = false;
                                                                        })));
                Row(T("普通历史  ") + normal.ToString("N0"),
                    L($"底图 {SizeOf(src-star)}  ·  不重复计算共享文件",
                      $"Sources {SizeOf(src-star)} · Shared files counted once"),
                    Btn("清空普通历史",
                        () =>
                        {
                            if (Ask(L($"清空 {plan.ids.Count} 条普通历史？预计回收 {SizeOf(plan.bytes)}。",
                                      $"Clear {plan.ids.Count} regular captures? Estimated savings {SizeOf(plan.bytes)}.")))
                            {
                                Remove(plan.ids);
                                Render();
                            }
                        }));
                Row(T("收藏") + "  " + countStar.ToString("N0"), L("受保护底图 ", "Protected sources ") + SizeOf(star),
                    Btn(L("管理收藏", "Favorites"), BrowseStars, "收藏"));
                Row(L("贴图恢复", "Pin recovery") + "  " + SizeOf(pinsize),
                    L("清除重启副本，保留当前贴图", "Clear restart copies. Current pins stay open."),
                    Btn("清理", () =>
                                {
                                    if (pinsize == 0 || !Ask(L("移除重启副本并关闭贴图恢复？",
                                                               "Remove restart copies and disable recovery?")))
                                        return;
                                    db.Q("DELETE FROM pins");
                                    cfg.RestorePins = false;
                                    Apply();
                                }));
                Row(L("识别模型", "Recognition models") + "  " + SizeOf(ModelSize()),
                    L("离线语言资源单独管理", "Manage offline languages"), Btn("打开", () => ManageModels(Render)));
                Row(L("临时文件", "Temporary files") + "  " + SizeOf(oldTemp),
                    L("仅列出 5 分钟前中断的应用暂存", "Only interrupted staging files older than five minutes"),
                    Btn("清理", () =>
                                {
                                    if (oldTemp == 0 || !Ask(L("删除旧暂存文件？", "Remove interrupted staging files?")))
                                        return;
                                    var safe = new HashSet<string>(TemporaryFiles().Select(f => f.FullName));
                                    foreach (var f in temporary)
                                        if (safe.Contains(f.FullName))
                                            f.Delete();
                                    Render();
                                }));
                Row(L("日志", "Logs"), L("此版本不保留本地操作日志", "This version keeps no local activity logs"),
                    Txt("0 B", 13, Muted));
                Row(T("缩略图  ") + SizeOf(cache), "再次查看时会自动重建",
                    Btn("清理", () =>
                                {
                                    db.Q("UPDATE shot SET thumb=NULL");
                                    thumbnails.Clear();
                                    Render();
                                }));
                Row("压缩策略", "极速仅整图去重，均衡在容量过半时整理旧图，极致更早处理",
                    Choices(new[] { "极速", "均衡", "极致" }, cfg.Optimize,
                            s =>
                            {
                                cfg.Optimize = s;
                                Apply();
                            }));
                Row("无损整理", T("相比首次 PNG 编码，现存底图已节省 ") + SizeOf(db.N("SELECT sum(saved) FROM pack")),
                    Btn("开始整理", async () =>
                                    {
                                        long n = await Compact();
                                        Notify(T("底图节省 ") + SizeOf(n));
                                        Render();
                                    }));
                Toggle("保存识别索引", "仅记录从历史记录中主动重新识别的文字", cfg.IndexText,
                       v =>
                       {
                           cfg.IndexText = v;
                           if (!v && Ask("同时清除已保存的识别文字？"))
                               db.Q("UPDATE shot SET ocr=''");
                       });
                Toggle("退出时清空普通历史", "保留收藏", cfg.ClearOnQuit,
                       v =>
                       {
                           if (!v || Ask("确认每次退出都清空普通历史？"))
                               cfg.ClearOnQuit = v;
                       });
            }
            else if (tab == "实验室")
            {
                Row("体验模式", "极简模式暂停动画、统计和宠物",
                    Choices(new[] { "极简", "标准", "趣味", "自定义" }, cfg.Mode,
                            v =>
                            {
                                cfg.Mode = v;
                                if (v != "自定义")
                                {
                                    cfg.Physics = v == "趣味";
                                    cfg.Motion = v != "极简";
                                    cfg.FinishEffect = v == "趣味";
                                }
                                suspended = false;
                                if (v == "标准" || v == "极简")
                                    flourish?.Close();
                                PetState();
                                Apply();
                            }));
                Toggle(L("完成反馈", "Completion effects"),
                       L("趣味或自定义模式下播放。再次截图立即停止。",
                         "Play in Fun or Custom mode. Capturing again stops playback."),
                       cfg.Mode != "标准" && cfg.FinishEffect,
                       v =>
                       {
                           cfg.FinishEffect = v;
                           if (!v)
                               flourish?.Close();
                           else if (cfg.Mode == "标准")
                               cfg.Mode = "自定义";
                       });
                Row("完成动画", L("使用示意图片，隐藏真实截图", "Uses sample artwork and keeps captures hidden"),
                    Choices(Motions, cfg.Animation,
                            v =>
                            {
                                cfg.Animation = v;
                                Apply();
                                Celebrate();
                            }));
                Toggle(L("取景灵猫", "Viewfinder cat"),
                       L("双击截图，轻点互动，右键更改大小和动作",
                         "Click to play. Double-click to capture. Right-click for size and actions."),
                       cfg.Pet,
                       v =>
                       {
                           cfg.Pet = v;
                           PetState();
                       });
                Row(L("桌宠外观", "Companion"), L("预览动作不会开启桌宠", "Preview without enabling the desktop pet"),
                    Stack(true,
                          Choices(new[] { "70%", "85%", "100%", "125%", "150%", "200%" }, cfg.PetScale + "%",
                                  v =>
                                  {
                                      cfg.PetScale = int.Parse(v.TrimEnd('%'));
                                      PetState();
                                      Apply();
                                  },
                                  90),
                          Btn(L("预览动作", "Preview"), PreviewCat)));
                Toggle("惯性贴图",
                       L("根据松手速度抛掷，减少动态效果时暂停", "Throw by flicking. Paused with reduced motion."),
                       cfg.Physics,
                       v =>
                       {
                           cfg.Physics = v;
                           suspended = false;
                           RunPins(true);
                       });
                Row("默认材质", L("控制新贴图的重量、阻力、摩擦和回弹", "Mass, drag, friction and bounce for new pins"),
                    Choices(Materials, Materials[cfg.Material],
                            v =>
                            {
                                cfg.Material = Array.IndexOf(Materials, v);
                                Apply();
                            }));
                Toggle("贴图碰撞", L("贴图相互推动，锁定的贴图保持原位", "Exchange momentum. Locked pins stay in place."),
                       cfg.Collisions, v => cfg.Collisions = v);
                Toggle("重力堆叠",
                       L("让同一屏幕上的贴图下落。平铺后自动暂停", "Drop pins on each display. Tiling pauses motion."),
                       cfg.Gravity,
                       v =>
                       {
                           cfg.Gravity = v;
                           suspended = false;
                           Halt();
                           RunPins(true);
                       });
                Toggle("边缘磁吸",
                       L("靠近屏幕或相邻贴图自动对齐，按 Alt 略过", "Snap to screens or nearby pins. Hold Alt to skip."),
                       cfg.Magnet, v => cfg.Magnet = v);
                Toggle("摇晃折叠",
                       L("快速左右摇晃，收小贴图；双击展开", "Shake horizontally to fold. Double-click to expand."),
                       cfg.ShakeFold, v => cfg.ShakeFold = v);
                Toggle("扔出关闭",
                       L("快速扔出屏幕关闭普通贴图。可在贴图管理中撤销", "Fling a regular pin past the edge. Undo in Pins."),
                       cfg.ThrowClose, v => cfg.ThrowClose = v);
                Row("贴图管理", L("平铺、暂停、找回或恢复最近关闭的贴图", "Tile, pause, locate or reopen recent pins"),
                    Btn("打开", PinDesk, "贴图"));
                Toggle("提示音", "完成操作时播放系统提示音", cfg.Sound, v => cfg.Sound = v);
                Toggle("本地统计", "仅在本机记录汇总数字，无痕不计入", cfg.Stats, v => cfg.Stats = v);
                Toggle("展示成就", "随年鉴一起显示", cfg.ShowBadges, v => cfg.ShowBadges = v);
                Toggle(L("成就提醒", "Achievement alerts"),
                       L("仅开启统计并展示成就时提醒，默认静音", "Silent. Requires statistics and visible achievements."),
                       cfg.BadgeAlerts, v => cfg.BadgeAlerts = v);
                Row(L("重新收集成就", "Restart achievements"),
                    L("把徽章进度归零，保留统计和历史", "Keep annual reports and history."),
                    Btn(L("重置进度", "Reset progress"),
                        () =>
                        {
                            if (Ask(L("将历年成就进度归零？年鉴和截图会保留。",
                                      "Reset achievements for every year? Reports and captures will stay.")))
                            {
                                ResetBadges();
                                Notify(L("成就进度已重置", "Achievement progress reset"), false);
                            }
                        }));
                Row("像素年鉴", "统计和历史可分开清空",
                    Stack(true, Btn("打开", Report),
                          Btn("清空", () =>
                                      {
                                          if (Ask("清空全部统计和成就？"))
                                              ClearStats();
                                      })));
            }
            else
            {
                Row("px-snip  1.2  ·  x64", Installed ? "当前用户安装版" : "便携版 · 自管数据保存在程序旁的 data 目录",
                    Ghost(50, true));
                var missing = MissingComponents(File.Exists);
                Row(L("图像与识别组件", "Image and OCR components"),
                    missing.Length == 0 ? L("已找到应用组件与 x64 运行库文件", "App files and x64 runtime files found")
                                        : L("缺少文件 · ", "Missing files · ") + string.Join(" · ", missing),
                    Btn(L("修复说明", "Repair help"), RuntimeHelp));
                Row("离线取字",
                    L("本机语言与可选模型", "Windows languages and optional models") + "  ·  " +
                        string.Join(" / ", AvailableLanguages()),
                    Btn(L("模型管理", "Models"), () => ManageModels(Render), "设置"));
                Row("无痕与隐私", "无痕不写历史、索引或恢复文件。系统剪贴板和主动另存的副本可能保留。",
                    Icon("无痕", 24, Accent));
                Row("退出应用", "关闭普通窗口后，程序继续驻留系统托盘", Btn("退出 px-snip", () => Quit()));
            }
        }
        openSection = section =>
        {
            tab = section;
            sc.ScrollToTop();
        };
        w.Refresh = Render;
        Render();
        w.Show();
    }
}
