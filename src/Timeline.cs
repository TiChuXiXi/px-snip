// 图库的层级时间索引、受限位图缓存和滚轮回看。所有内容仅来自用户确认保存的历史记录。
static partial class Px
{
    sealed class PictureCache
    {
        readonly long limit;
        long used;
        readonly Dictionary<long, (Bmp bitmap, LinkedListNode<long> node)> entries = new();
        readonly LinkedList<long> order = new();
        public long Used => used;
        // 设定按解码后像素字节数计算的预算，单幅超过预算时不进入缓存。
        public PictureCache(long bytes) => limit = bytes;
        // 按编号查询并将命中项提升为最近使用，未命中返回空值。
        public Bmp Get(long id)
        {
            if (!entries.TryGetValue(id, out var hit))
                return null;
            order.Remove(hit.node);
            order.AddFirst(hit.node);
            return hit.bitmap;
        }
        // 移除指定图像并归还其预算。重复移除无副作用。
        public void Forget(long id)
        {
            if (!entries.TryGetValue(id, out var old))
                return;
            used -= (long)old.bitmap.PixelWidth * old.bitmap.PixelHeight * 4;
            order.Remove(old.node);
            entries.Remove(id);
        }
        // 放入一张已验证的图，超预算时先回收最久未访问的引用。
        public void Put(long id, Bmp b)
        {
            Forget(id);
            long cost = (long)b.PixelWidth * b.PixelHeight * 4;
            if (cost > limit)
                return;
            while (used + cost > limit && order.Count > 0)
                Forget(order.Last.Value);
            entries[id] = (b, order.AddFirst(id));
            used += cost;
        }
        // 切换图库或关闭窗口时清空全部引用。
        public void Clear()
        {
            used = 0;
            entries.Clear();
            order.Clear();
        }
    }
    static readonly PictureCache thumbnails = new(50L * 1024 * 1024), recall = new(64L * 1024 * 1024);
    static int thumbReads;
    static string lastLibraryRange = "全部";
    static int lastLibraryPage;
    static bool libraryList;
    // 只为当前滚动方向的可见卡片读取缩略图。后台解码时切页或滚动，旧任务不再提交。
    sealed class LazyCards
    {
        readonly ScrollViewer viewport;
        readonly Dictionary<Image, long> items = new();
        int revision;
        bool busy, again;
        // 监听视口，滚动发生时只安排一次检查，无额外常驻计时。
        public LazyCards(ScrollViewer owner)
        {
            viewport = owner;
            owner.ScrollChanged += (o, e) => Schedule();
            owner.Loaded += (o, e) => Schedule();
        }
        // 在构建新页前抛弃旧视图和等候中的任务。
        public void Clear()
        {
            revision++;
            items.Clear();
        }
        // 把编号和空图像控件绑定；已有缓存可同步显示，不触发新的解码。
        public void Add(Image target, long id)
        {
            target.Source = thumbnails.Get(id);
            if (target.Source == null)
                items[target] = id;
        }
        // 用真实视口的交集剔除不可见预览，排序优先靠近视口中心的新任务。
        public async void Schedule()
        {
            int gen = ++revision;
            if (busy)
            {
                again = true;
                return;
            }
            busy = true;
            try
            {
                await Task.Delay(35);
                if (gen != revision || !viewport.IsLoaded)
                    return;
                var list = items.Where(pair => pair.Key.IsLoaded && pair.Key.IsVisible)
                               .Select(pair => (pair.Key, pair.Value, y: pair.Key.TranslatePoint(new P(), viewport).Y))
                               .Where(pair => pair.y + pair.Key.ActualHeight >= -24 && pair.y <= viewport.ViewportHeight + 24)
                               .OrderBy(pair => Math.Abs(pair.y - viewport.ViewportHeight / 2))
                               .ToArray();
                foreach (var (image, id, y) in list)
                {
                    if (gen != revision || !viewport.IsLoaded || exiting)
                        return;
                    try
                    {
                        Bmp frame = thumbnails.Get(id);
                        if (frame == null)
                        {
                            var row = db.Q("SELECT thumb FROM shot WHERE id=?", id).FirstOrDefault();
                            if (row == null)
                                continue;
                            thumbReads++;
                            if (row[0] is byte[] bytes)
                            {
                                try
                                {
                                    frame = await Task.Run(() => Decode(bytes));
                                }
                                catch (Exception)
                                {
                                    frame = null;
                                }
                            }
                            if (gen != revision || !viewport.IsLoaded || exiting)
                                return;
                            if (frame == null)
                                frame = Thumbnail(id, null);
                            thumbnails.Put(id, frame);
                        }
                        image.Source = frame;
                        items.Remove(image);
                    }
                    catch (Exception ex)
                    {
                        image.ToolTip = T(ex.Message);
                        items.Remove(image);
                    }
                }
            }
            finally
            {
                busy = false;
                if (again)
                {
                    again = false;
                    Schedule();
                }
            }
        }
    }
    // 根据本地日期聚合每个实际存在的日子。点击年份、月份或日期通知图库，不读取图像字段。
    static Shell DateBrowser(Action<string> choose)
    {
        var dates = db.Q("SELECT t FROM shot ORDER BY t DESC")
                        .GroupBy(r => Local(r[0]).Date)
                        .Select(group => (date: group.Key.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                                          count: group.LongCount()))
                        .ToList();
        var w = new Shell(L("按日期浏览", "Browse by date"), 480, 605);
        var content = Stack(false);
        // 创建可折叠的日期组，首次展开时才生成内部控件。计数按钮可直接进入对应范围。
        Expander Node(string label, long n, Action<StackPanel> fill)
        {
            var stack = Stack(false);
            var panel = new Expander { Foreground = Paint(Ink), Content = Pad(stack, 19, 3, 0, 3),
                                       Header = Stack(true, Txt(label, 15, Ink, true),
                                                      Pad(Btn(L($"查看 {n} 张", $"View {n}"),
                                                              () =>
                                                              {
                                                                  w.Close();
                                                                  choose(label);
                                                              }),
                                                          15)) };
            panel.Expanded += (o, e) =>
            {
                if (stack.Children.Count == 0)
                    fill(stack);
            };
            return panel;
        }
        foreach (var year in dates.GroupBy(d => d.date.Substring(0, 4)))
        {
            var group = Node(year.Key, year.Sum(d => d.count),
                             months =>
                             {
                                 foreach (var month in year.GroupBy(d => d.date.Substring(0, 7)))
                                 {
                                     var row = Node(month.Key, month.Sum(d => d.count),
                                                    days =>
                                                    {
                                                        var wrap = new WrapPanel();
                                                        foreach (var cell in month)
                                                        {
                                                            string day = cell.date;
                                                            var button = Btn(day.Substring(8) + "  ·  " + cell.count,
                                                                             () =>
                                                                             {
                                                                                 w.Close();
                                                                                 choose(day);
                                                                             },
                                                                             null, false, 89);
                                                            button.ToolTip = day;
                                                            wrap.Children.Add(Pad(button, 1, 1, 1, 1));
                                                        }
                                                        days.Children.Add(wrap);
                                                    });
                                     months.Children.Add(row);
                                     if (months.Children.Count == 1)
                                         row.IsExpanded = true;
                                 }
                             });
            content.Children.Add(Pad(Box(group, Paper, 11, 8), 0, 0, 0, 8));
            if (content.Children.Count == 1)
                group.IsExpanded = true;
        }
        if (dates.Count == 0)
            content.Children.Add(Txt("这里还没有匹配的截图", 14, Muted));
        w.Host.Children.Add(Scroll(Pad(content, 20, 4, 20, 17)));
        w.Show();
        return w;
    }
    // 在历史照片之间滚动，选中的参考图固定在背景，可调透明度并打开逐像素比较。
    static Shell Timeline(long id)
    {
        var entries = db.Q("SELECT id,t,title FROM shot ORDER BY t DESC,id DESC");
        if (entries.Count == 0)
        {
            Notify("这里还没有匹配的截图");
            return null;
        }
        var w = new Shell(L("时间浏览", "Timeline"), 910, 640);
        int at = Math.Max(0, entries.FindIndex(r => (long)r[0] == id));
        var front = new Image { Stretch = Stretch.Uniform };
        var back = new Image { Stretch = Stretch.Uniform };
        var status = Txt("", 14, Ink, true);
        var index = Txt("", 13, Muted);
        var layer = Layer(back, front);
        var opacity = Range(0, 100, 50,
                            n =>
                            {
                                if (back.Source != null)
                                    front.Opacity = n * .01;
                            });
        opacity.Width = 110;
        opacity.IsEnabled = false;
        // 给定相对索引切换已保存的照片；删除的条目不会从缓存复活。
        void Go(int shift)
        {
            at = (int)Clamp(at + shift, 0, entries.Count - 1);
            var row = entries[at];
            long key = (long)row[0];
            index.Text = $"{at+1} / {entries.Count}";
            if (db.N("SELECT count(*) FROM shot WHERE id=?", key) == 0)
            {
                front.Source = null;
                status.Text = L("该记录已移除", "Removed");
                return;
            }
            var image = recall.Get(key);
            if (image == null)
            {
                image = ReadDoc(key).Render();
                recall.Put(key, image);
            }
            front.Source = image;
            status.Text = Local(row[1]).ToString("g") + "   ·   " + row[2];
        }
        // 锁定或移除参考图，锁定后滚轮只更新前景。
        void Reference()
        {
            back.Source = back.Source == null ? front.Source : null;
            opacity.IsEnabled = back.Source != null;
            front.Opacity = back.Source == null ? 1 : opacity.Value * .01;
        }
        var actions = Stack(true, Btn(L("固定参考", "Reference"), Reference), opacity,
                            Btn("对比",
                                () =>
                                {
                                    if (back.Source is Bmp a && front.Source is Bmp b)
                                        Compare(new[] { a, b });
                                }),
                            Btn("贴图",
                                () =>
                                {
                                    if (front.Source is Bmp b)
                                        new Pin(b).Show();
                                },
                                "贴图"));
        var controls = Stack(true, Tool("左", "上一页", () => Go(-1)), index, Tool("右", "下一页", () => Go(1)));
        Docked(w.Host, Pad(Pair(status, actions), 20, 4, 20, 10), Dock.Top);
        Docked(w.Host,
               Pad(Pair(Txt(L("滚轮或方向键切换 · 只显示已保存的图片", "Wheel or arrows · Saved captures only"), 12, Muted),
                        controls),
                   22, 8, 22, 10),
               Dock.Bottom);
        var area = Box(layer, Pane, 14, 10);
        area.MouseWheel += (o, e) =>
        {
            Go(-Math.Sign(e.Delta));
            e.Handled = true;
        };
        w.PreviewKeyDown += (o, e) =>
        {
            if (e.Key == Key.Left || e.Key == Key.Right)
            {
                Go(e.Key == Key.Right ? 1 : -1);
                e.Handled = true;
            }
        };
        w.Host.Children.Add(Pad(area, 18, 0, 18));
        w.Closed += (o, e) => recall.Clear();
        Go(0);
        w.Show();
        return w;
    }
}