// 分页图库及本地提醒。默认每页仅解码可见页的缩略图，不读取其它底图。
static partial class Px
{
    // 将数据库 UTC 时间戳转换为本地时间。
    static DateTime Local(object ticks) => new DateTime((long)ticks, DateTimeKind.Utc).ToLocalTime();
    // 返回数据库预览图，缺失或损坏时用已验证的工程重建缓存。
    static Bmp Thumbnail(long id, object bytes)
    {
        if (bytes is byte[] data)
            try
            {
                return Decode(data);
            }
            catch
            {
            }
        var fresh = Thumb(ReadDoc(id).Render());
        db.Q("UPDATE shot SET thumb=? WHERE id=?", fresh, id);
        return Decode(fresh);
    }
    // 用指定记录建立独立编辑器，修改时不会影响其他引用同一底图的工程。
    static void EditHistory(long id) => new Editor(ReadDoc(id), false, id).Show();
    // 仅在本机桌面可交互且未锁屏时展示到期通知，不自动打开图片。
    [DllImport("user32")]
    static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32")]
    static extern bool CloseDesktop(IntPtr desktop);
    // 重置到期标记，通知中仅包含数量，相关记录被删除后提醒自然失效。
    static void CheckAlarms()
    {
        long now = DateTime.UtcNow.Ticks;
        long count = db.N("SELECT COUNT(*) FROM shot WHERE alarm>0 AND alarm<=?", now);
        if (count == 0)
            return;
        var desktop = OpenInputDesktop(0, false, 0x0100);
        if (desktop == IntPtr.Zero)
            return;
        CloseDesktop(desktop);
        tray.ShowBalloonTip(
            6000, T("时光胶囊"),
            L($"{count} 张截图到了约定时间。可在历史记录中查看。", $"{count} capture reminders. Open History to view."),
            F.ToolTipIcon.Info);
        db.Q("UPDATE shot SET alarm=0 WHERE alarm>0 AND alarm<=?", now);
    }
    static Action showStars;
    // 从存储页进入全部收藏，不关闭或重建已经打开的历史窗口。
    static void BrowseStars()
    {
        Library();
        showStars?.Invoke();
    }
    // 构建带搜索、分页、批量选择和右键菜单的历史窗口。
    static void Library()
    {
        if (Wake(library))
            return;
        var w = library = new Shell("历史记录", 1040, 733);
        w.Closed += (o, e) => library = null;
        var search = Input("", 215);
        search.ToolTip = T("搜索名称、标签和已保存的识别文字");
        System.Windows.Automation.AutomationProperties.SetName(search, (string)search.ToolTip);
        var content = Stack(false);
        var scroll = Scroll(content);
        string filter = lastLibraryRange;
        bool list = libraryList, fav = false;
        int page = lastLibraryPage;
        var visibleIds = new List<long>();
        var lazy = new LazyCards(scroll);
        w.Closed += (o, e) =>
        {
            lazy.Clear();
            lastLibraryRange = filter;
            lastLibraryPage = search.Text == "" ? page : 0;
            libraryList = list;
            thumbnails.Clear();
        };
        w.Header.Children.Insert(0, Btn(L("时间浏览", "Timeline"), () => Timeline(visibleIds.FirstOrDefault()), "教程"));
        const int batch = 32;
        var chosen = new HashSet<long>();
        var folded = new HashSet<DateTime>();
        var tools = Stack(true);
        var summary = Txt("", 13, Muted);
        var pages = Stack(true);
        Docked(w.Host, Pad(Pair(tools, Stack(true, Pad(Icon("搜索", 18, Muted), 0, 0, 10), search)), 24, 3, 24, 15),
               Dock.Top);
        Docked(w.Host, Pad(Pair(summary, pages), 24, 10, 24, 14), Dock.Bottom);
        w.Host.Children.Add(Pad(scroll, 18, 0, 14));
        // 仅删除明确选定项目，编辑中的记录保留。
        void DeleteIds(long[] rows)
        {
            if (rows.Length > 0 &&
                Ask(L($"确认删除所选 {rows.Length} 条历史？包含的收藏也会删除，正在编辑的记录将跳过。",
                      $"Delete {rows.Length} selected captures, including favorites? Open projects will be skipped.")))
            {
                Remove(rows);
                petReact?.Invoke("回收");
                chosen.Clear();
                Render();
            }
        }
        // 双击或菜单复制已有图片，不新增时间记录。
        void Send(long id, string a) => Dispatch(ReadDoc(id), a, false, false);
        // 右键菜单处理重新识别、收藏、定时和标签编辑。
        void Options(long id, string name, bool star)
        {
            Menu(Item(L("时间浏览", "Timeline"), () => Timeline(id)), Item("复制", () => Send(id, "复制")),
                 Item("贴图", () => Send(id, "贴图")), Item("编辑工程", () => EditHistory(id)),
                 Item("重新识别", () => Recognize(ReadDoc(id).Render(), false, id)), Item("另存为", () => Send(id, "保存")),
                 Item("灵感卡片", () => Cards(ReadDoc(id).Render(), false)), null,
                 Item(star ? "取消收藏" : "收藏",
                      () =>
                      {
                          if (star && cfg.Hours > 0 &&
                              db.N("SELECT t FROM shot WHERE id=?", id) < DateTime.UtcNow.AddHours(-cfg.Hours).Ticks &&
                              !Ask("该记录已过期，取消收藏后会被清理。继续吗？"))
                              return;
                          db.Q("UPDATE shot SET fav=? WHERE id=?", !star, id);
                          Prune();
                          Render();
                      }),
                 Item("重命名 / 标签",
                      () =>
                      {
                          var v = Prompt("名称与标签，例如 主页 #工作", name);
                          if (!string.IsNullOrWhiteSpace(v))
                          {
                              db.Q("UPDATE shot SET title=? WHERE id=?", v, id);
                              Render();
                          }
                      }),
                 Item("时光胶囊 · 定时提醒",
                      () =>
                      {
                          if (int.TryParse(Prompt("多少分钟后提醒？输入 0 取消", "30"), out int n) && n >= 0 && n < 10000000)
                          {
                              db.Q("UPDATE shot SET alarm=? WHERE id=?", n == 0 ? 0 : DateTime.UtcNow.AddMinutes(n).Ticks,
                                   id);
                              Notify(n == 0 ? "已取消提醒" : "已放入时光胶囊");
                          }
                      }),
                 Item("删除", () => DeleteIds(new[] { id })));
        }
        string lastFilter = null;

        // 只查询当前页；日期使用本地边界转换为 UTC 进行比较。
        void Render()
        {
            // 同一筛选下允许跨页选择。切换条件时清空不可见选择，防止误删。
            var current = filter + "|" + fav + "|" + search.Text;
            if (current != lastFilter)
            {
                chosen.Clear();
                scroll.ScrollToTop();
                lastFilter = current;
            }
            visibleIds.Clear();
            lazy.Clear();
            w.Background = Back;
            content.Children.Clear();
            pages.Children.Clear();
            tools.Children.Clear();
            foreach (string key in new[] { "全部", "今天", "昨天", "本月" })
            {
                var t = Btn(key,
                            () =>
                            {
                                filter = key;
                                page = 0;
                                Render();
                            },
                            null, filter == key);
                tools.Children.Add(t);
            }
            tools.Children.Add(Tool("收藏", "只看收藏",
                                    () =>
                                    {
                                        fav = !fav;
                                        page = 0;
                                        Render();
                                    },
                                    fav));
            tools.Children.Add(Tool(list ? "工具" : "教程", list ? "网格视图" : "列表视图",
                                    () =>
                                    {
                                        list = !list;
                                        Render();
                                    }));
            tools.Children.Add(Btn(filter.Length >= 4 ? filter : L("按日期", "Dates"), () => DateBrowser(s =>
                                                                                                         {
                                                                                                             filter = s;
                                                                                                             page = 0;
                                                                                                             Render();
                                                                                                         })));
            DateTime today = DateTime.Today, begin = DateTime.MinValue, end = DateTime.MaxValue;
            if (filter == "今天" || filter == "昨天")
            {
                begin = today.AddDays(filter == "今天" ? 0 : -1);
                end = begin.AddDays(1);
            }
            else if (filter == "本月" || filter.Length >= 4)
            {
                string stamp = filter == "本月" ? today.ToString("yyyy-MM", CultureInfo.InvariantCulture) : filter;
                string full = stamp.Length == 4 ? stamp + "-01-01" : stamp.Length == 7 ? stamp + "-01" : stamp;
                begin = DateTime.ParseExact(full, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                end = stamp.Length == 4 ? begin.AddYears(1) : stamp.Length == 7 ? begin.AddMonths(1) : begin.AddDays(1);
            }
            string query = " FROM shot WHERE t>=? AND t<? AND (?=0 OR fav=1) AND (instr(lower(title),lower(?)) OR " +
                           "instr(lower(ocr),lower(?)))";
            object[] args = { begin.ToUniversalTime().Ticks, end.ToUniversalTime().Ticks, fav, search.Text, search.Text };
            long total = db.N("SELECT COUNT(*)" + query, args);
            int last = (int)Math.Max(0, (total - 1) / batch);
            page = Math.Min(last, page);
            var rows =
                db.Q("SELECT id,t,title,fav,NULL,w,h" + query + " ORDER BY t DESC,id DESC LIMIT 32 OFFSET " + (page * batch),
                     args);
            if (total == 0)
            {
                var msg = Stack(false, Ghost(100, false, true), Txt("这里还没有匹配的截图", 17, Muted, true));
                msg.HorizontalAlignment = HorizontalAlignment.Center;
                var reset = Btn(L("清除筛选", "Reset filters"),
                                () =>
                                {
                                    filter = "全部";
                                    fav = false;
                                    search.Clear();
                                    Render();
                                },
                                "撤销");
                msg.Children.Add(Pad(reset, 0, 16));
                content.Children.Add(Pad(msg, 0, 115));
            }
            foreach (var group in rows.GroupBy(r => Local(r[1]).Date))
            {
                var date = group.Key;
                bool fold = folded.Contains(date);
                var title = (date == today               ? T("今天")
                             : date == today.AddDays(-1) ? T("昨天")
                                                         : date.ToString(English ? "D" : "yyyy 年 M 月 d 日",
                                                                         English ? CultureInfo.GetCultureInfo("en-US")
                                                                                 : CultureInfo.CurrentCulture)) +
                            "   ·   " + group.Count() + L(" 张 · 当前页", " on page");
                var titleBtn = Btn(title,
                                   () =>
                                   {
                                       if (!folded.Remove(date))
                                           folded.Add(date);
                                       Render();
                                   },
                                   fold ? "右" : "最小");
                titleBtn.HorizontalAlignment = HorizontalAlignment.Left;
                content.Children.Add(titleBtn);
                if (fold)
                    continue;
                var cards = new System.Windows.Controls.Primitives.UniformGrid { Columns = list ? 1 : 4 };
                content.Children.Add(cards);
                foreach (var row in group)
                {
                    long id = (long)row[0];
                    visibleIds.Add(id);
                    bool star = (long)row[3] == 1;
                    string name = (string)row[2];
                    var stamp = Local(row[1]).ToString("HH:mm") + "    ·    " + row[5] + " × " + row[6];
                    var img = new Image { Stretch = Stretch.Uniform, Height = list ? 68 : 120 };
                    lazy.Add(img, id);
                    if (list)
                        img.Width = 122;
                    var meta = Pair(Txt((star ? "★  " : "") + stamp, 12, star ? Accent : Muted),
                                    Tool("更多", "图片菜单", () => Options(id, name, star), false, 29));
                    var titleText = Txt("", 13, Ink, true);
                    titleText.Text = name;
                    var card = Box(list ? Pair(Stack(false, titleText, meta), Pad(img, 12))
                                        : Stack(false, img, Pad(titleText, 4, 7, 4), meta),
                                   chosen.Contains(id) ? Soft : Paper, 12, 9, chosen.Contains(id) ? Accent : Edge);
                    card.ToolTip = name + T("  ·  双击复制，右键更多");
                    card.Cursor = Cursors.Hand;
                    card.Focusable = true;
                    System.Windows.Automation.AutomationProperties.SetName(card, name + " " + stamp);
                    // 在鼠标和键盘之间共享选择状态。只更新当前卡片和页脚。
                    void SelectCard()
                    {
                        if (!chosen.Remove(id))
                            chosen.Add(id);
                        card.Background = Paint(chosen.Contains(id) ? Soft : Paper);
                        card.BorderBrush = Paint(chosen.Contains(id) ? Accent : Edge);
                        Footer();
                    }
                    card.KeyDown += (o, e) =>
                    {
                        if (e.OriginalSource != card)
                            return;
                        if (e.Key == Key.Space)
                            SelectCard();
                        else if (e.Key == Key.Enter)
                            EditHistory(id);
                        else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)
                            Send(id, "复制");
                        else if (e.Key == Key.Apps)
                            Options(id, name, star);
                        else
                            return;
                        e.Handled = true;
                    };
                    card.MouseLeftButtonDown += (o, e) =>
                    {
                        card.Focus();
                        SelectCard();
                        if (e.ClickCount == 2)
                            Send(id, "复制");
                    };
                    card.MouseRightButtonUp += (o, e) => Options(id, name, star);
                    cards.Children.Add(Pad(card, 6, 5, 6, 7));
                }
            }
            // 更新已选数量及跨页批量操作，不重新查询缩略图。
            void Footer()
            {
                pages.Children.Clear();
                summary.Text = L($"{filter}  ·  共 {total} 张     已选 {chosen.Count} 张",
                                 $"{T(filter)}  ·  {total}     {chosen.Count} selected");
                if (chosen.Count == 0 && visibleIds.Count > 0)
                    pages.Children.Add(Btn(L("全选本页", "Select page"), () =>
                                                                         {
                                                                             chosen.UnionWith(visibleIds);
                                                                             Render();
                                                                         }));
                if (chosen.Count > 0)
                {
                    pages.Children.Add(Btn("取消选择", () =>
                                                       {
                                                           chosen.Clear();
                                                           Render();
                                                       }));
                    pages.Children.Add(Btn("删除", () => DeleteIds(chosen.ToArray()), "删除"));
                    if (chosen.Count == 2)
                        pages.Children.Add(
                            Btn("对比", () => Compare(chosen.Select(i => ReadDoc(i).Render()).ToArray()), "对比"));
                    if (chosen.Count >= 2)
                        pages.Children.Add(Btn(
                            "拼图", () => Collage(chosen.OrderBy(i => i).Select(i => ReadDoc(i).Render()).ToList()), "拼图"));
                }
                pages.Children.Add(Tool("左", "上一页",
                                        () =>
                                        {
                                            if (page > 0)
                                            {
                                                page--;
                                                scroll.ScrollToTop();
                                                Render();
                                            }
                                        }));
                pages.Children.Add(Txt($"{page+1} / {last+1}", 13, Muted));
                pages.Children.Add(Tool("右", "下一页",
                                        () =>
                                        {
                                            if (page < last)
                                            {
                                                page++;
                                                scroll.ScrollToTop();
                                                Render();
                                            }
                                        }));
            }
            Footer();
            lazy.Schedule();
        }
        w.PreviewKeyDown += (o, e) =>
        {
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F)
            {
                search.Focus();
                search.SelectAll();
            }
            else if (search.IsKeyboardFocusWithin)
                return;
            else if (e.Key == Key.Delete)
                DeleteIds(chosen.ToArray());
            else if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control)
            {
                chosen.UnionWith(visibleIds);
                Render();
            }
            else
                return;
            e.Handled = true;
        };
        int rev = 0;
        search.TextChanged += async (o, e) =>
        {
            int gen = ++rev;
            await Task.Delay(170);
            if (gen == rev && w.IsLoaded)
            {
                page = 0;
                Render();
            }
        };
        showStars = () =>
        {
            filter = "全部";
            fav = true;
            page = 0;
            search.Clear();
            Render();
        };
        w.Closed += (o, e) => showStars = null;
        w.Refresh = Render;
        w.Activated += (o, e) => Render();
        w.Show();
    }
}
