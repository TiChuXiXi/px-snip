// 仅测试版含此入口，全部样本和写操作放在独立的新目录，不持久化桌面内容。
static partial class Px
{
    // 仅向本进程自行创建的消息窗口发送热键，返回窗口处理结果，避免模拟键盘或触发其他实例。
    [DllImport("user32", EntryPoint = "SendMessageW")]
    static extern IntPtr SendLocalKey(IntPtr hwnd, int message, IntPtr w, IntPtr l);
    // 在测试连接上投递热键，等待真实覆盖层启动后取消，不将画面内容写入文件。
    static async void Smoke(object sender, StartupEventArgs args)
    {
        await Task.Delay(200);
        Console.WriteLine("Startup " + Root + " | hotkeys: " + string.Join(", ", liveKeys) + " | conflicts: " + conflicts);
        if (events == null || tray == null || !tray.Visible || home == null || liveKeys[0] == "")
            throw new Exception("启动状态不完整");
        var preview = new RenderTargetBitmap((int)home.ActualWidth, (int)home.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        preview.Render(home);
        File.WriteAllBytes(Path.Combine(Root, "workbench.png"), Png(preview));
        SendLocalKey(events.Handle, 0x312, new IntPtr(301), IntPtr.Zero);
        await Task.Delay(850);
        if (capture == null || !capture.IsVisible)
            throw new Exception("覆盖层未出现");
        var h = new WindowInteropHelper(capture).Handle;
        GetWindowRect(h, out var box);
        var desktop = F.SystemInformation.VirtualScreen;
        if (box.l != desktop.X || box.t != desktop.Y || box.r != desktop.Right || box.b != desktop.Bottom)
            throw new Exception("桌面物理坐标范围不正确");
        capture.Close();
        await Task.Delay(60);
        if (db.N("SELECT COUNT(*) FROM shot") != 0 || capture != null)
            throw new Exception("取消后仍有残留");
        Console.WriteLine("PASS 启动、托盘、热键派发、跨屏覆盖和取消");
        Quit();
    }
    // 在 STA 线程运行像素、数据和窗口检查，以返回值向外层脚本报告成功或失败。
    static int Verify()
    {
        Root = Path.Combine(Dir, "test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        int rc = 0;
        // 立即记录每个通过项；断言失败时报告原始异常栈。
        void Check(bool ok, string name)
        {
            if (!ok)
                throw new Exception(name);
            Console.WriteLine("PASS " + name);
        }
        // 截取程序自己的 WPF 视觉树，绝不将真实屏幕图写到目录。
        void Preview(Window w, string name)
        {
            w.UpdateLayout();
            var target = new RenderTargetBitmap((int)w.ActualWidth, (int)w.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            target.Render(w);
            File.WriteAllBytes(Path.Combine(Root, name + ".png"), Png(target, 2));
            Check(w.ActualWidth > 0, name);
        }
        Console.WriteLine(Root);
        app.DispatcherUnhandledException += (o, e) =>
        {
            Console.WriteLine(e.Exception);
            Environment.Exit(2);
        };
        app.Startup += async (o, e) =>
        {
            try
            {
                if (Environment.GetEnvironmentVariable("PX_ART_ONLY") == "1")
                {
                    await PetChecks(Check);
                    Console.WriteLine("OK artwork");
                    return;
                }
                PreviewJourney(Check, Preview);
                MemoryModeCheck(Check);
                db = new Db(Path.Combine(Root, "test.db"));
                TransferChecks(Check);
                await Edges(Check);
                await PetChecks(Check);
                EditorFlows(Check, Preview);
                LayoutChecks(Check);
                await PinFlows(Check, Preview);
                // 独立刚体样本在负坐标副屏运行，不写入真实桌面内容。
                Body SampleBody(double x, int material = 2) =>
                    new Body { Room = new Rect(-1000, -200, 1000, 800), Bounds = new Rect(x, 100, 100, 100),
                               Material = material };
                var first = SampleBody(-800);
                var second = SampleBody(-699);
                first.Launch(new Vector(800, 0));
                Body.Step(new[] { first, second }, 1.0 / 240, false, true);
                Check(second.Speed.X > first.Speed.X && first.Bounds.Right <= second.Bounds.Left + .001,
                      "pin momentum and separation");
                var barrier = SampleBody(-540);
                barrier.Fixed = true;
                for (int i = 0; i < 40; i++)
                    Body.Step(new[] { second, barrier }, 1.0 / 240, false, true);
                Check(barrier.Bounds.X == -540 && second.Speed.X < 0, "pin locked collision");
                var bottom = SampleBody(-400);
                bottom.Bounds.Y = 500;
                var top = SampleBody(-400);
                top.Bounds.Y = -60;
                bottom.Launch(new Vector());
                top.Launch(new Vector());
                for (int i = 0; i < 3200; i++)
                    Body.Step(new[] { bottom, top }, 1.0 / 240, true, true);
                Check(!top.Active && !bottom.Active && Math.Abs(top.Bounds.Bottom - bottom.Bounds.Top) < 1,
                      "pin gravity stacking and sleep");
                var hard = SampleBody(-100, 2);
                var paper = SampleBody(-100, 0);
                foreach (var body in new[] { hard, paper })
                {
                    body.Launch(new Vector(700, 0));
                    Body.Step(new[] { body }, 1.0 / 240, false, false);
                }
                Check(hard.Speed.X < paper.Speed.X && hard.Speed.X < 0 && hard.Rate != paper.Rate, "material response");
                var originalLanguage = cfg.Language;
                cfg.Language = "en";
                Check(T("截图") == "Capture" && T("气泡") == "Callout" && T("取消") == "Cancel" && T("贴图管理") == "Pins",
                      "translated controls");
                cfg.Language = "zh";
                var legacy = ParseConfig(
                    Json().Serialize(new Config { Material = 45, QuickTools = new[] { "矩形", "矩形", "invalid" } }));
                Check(legacy.Material == 4 && legacy.QuickTools.SequenceEqual(new[] { "矩形" }),
                      "toolbar settings validation");
                var desk = F.SystemInformation.VirtualScreen;
                var frozen = Freeze(desk);
                Check(frozen.PixelWidth == desk.Width && frozen.PixelHeight == desk.Height, "virtual desktop " + desk.Size);
                var pixels = Raw(frozen);
                Check(pixels[3] == 255 && pixels.Any(v => v != 0 && v != 255), "GDI BGRA");
                pixels = null;
                frozen = null;
                var random = new byte[53 * 39 * 4];
                new Random(612).NextBytes(random);
                random[3] = 0;
                var b = Bitmap(53, 39, random);
                foreach (int level in new[] { 0, 6, 9 })
                    Check(Raw(Decode(Png(b, level))).SequenceEqual(random), "transparent PNG " + level);
                var jxl = Encode(b, "JXL");
                File.WriteAllBytes(Path.Combine(Root, "rgba.jxl"), jxl);
                Check(Raw(Decode(jxl)).SequenceEqual(random), "JXL RGBA lossless roundtrip");
                var low = Encode(b, "JXL", 35, false);
                var high = Encode(b, "JXL", 97, false);
                Check(Decode(low).PixelWidth == 53 && !low.SequenceEqual(high) && !Raw(Decode(high)).SequenceEqual(random),
                      "JXL quality changes encoded pixels");
                File.WriteAllBytes(Path.Combine(Root, "rgba.png"), Png(b));
                foreach (string fmt in Formats.Where(s => s != "JXL"))
                    Check(Decode(Encode(b, fmt)).PixelWidth == 53, fmt);
                var d = Example();
                d.Items.Add(new Mark { Kind = "画笔", Trail = new List<P> { new P(15, 12), new P(55, 80) } });
                d.Items.Add(new Mark { Kind = "序号", Number = 3, X = 810, Y = 405 });
                File.WriteAllBytes(Path.Combine(Root, "rgb.jxl"), Encode(d.Base, "JXL"));
                File.WriteAllBytes(Path.Combine(Root, "rgb.png"), Png(d.Base));
                var before = Digest(d.Base);
                var loaded = Doc.Unpack(d.Pack());
                Check(loaded.Items.Count == 4 && loaded.Items[2].Trail[1].Y == 80, "project objects");
                var pathMark =
                    new Mark { Kind = "画笔", X = 10, Y = 20,
                               U = 70,        V = 40, Trail = new List<P> { new P(10, 20), new P(40, 30), new P(70, 40) } };
                PlaceObject(pathMark, 0, 0, 120, 80);
                Check(pathMark.Trail[1] == new P(60, 40), "numeric path scale");
                var cropper = new Board(Example());
                var originalHash = Digest(cropper.D.Base);
                // 使用裁剪前真实锚点，验证原点平移不依赖示例底图的美术构图。
                var sampleAnchor = cropper.D.Items[0].A;
                var sampleBubble = new P(cropper.D.Items[0].U, cropper.D.Items[0].V);
                var cutOffset = new Vector(10, 15);
                cropper.Cut(new Rect(10, 15, 1000, 580));
                Check(cropper.D.W == 1000 && cropper.D.Items.Count == 2 && cropper.D.Items[0].A == sampleAnchor - cutOffset &&
                          new P(cropper.D.Items[0].U, cropper.D.Items[0].V) == sampleBubble - cutOffset,
                      "crop keeps editable callouts");
                cropper.Undo();
                Check(Digest(cropper.D.Base) == originalHash && cropper.CanRedo, "undo crop restores exact source");
                var canvas = new Board(loaded);
                var bubble = loaded.Items[1];
                var anchor = bubble.A;
                bubble.Move(35, 5);
                Check(bubble.A == anchor, "callout stable anchor");
                canvas.Select(bubble);
                canvas.Delete();
                Check(loaded.Items.Count(m => m.Step) == 2, "remove step");
                canvas.Undo();
                Check(canvas.D.Items.Count(m => m.Step) == 3, "undo");
                foreach (string tool in Tools.Concat(Extras).Except(new[] { "选择", "裁剪", "取色", "涂鸦擦除", "框选" }))
                {
                    var fixture = new Doc(d.Base);
                    var mark = new Mark { Kind = tool,
                                          X = 40,
                                          Y = 45,
                                          U = 161,
                                          V = 114,
                                          Text = "测试",
                                          Trail = new List<P> { new P(40, 45), new P(125, 102), new P(161, 114) } };
                    if (tool == "图片" || tool == "图片水印")
                        mark.Asset = Convert.ToBase64String(Png(b));
                    fixture.Items.Add(mark);
                    var rendered = fixture.Render();
                    Check(rendered.PixelHeight == 610 && Digest(rendered) != Digest(fixture.Base), "pixels changed " + tool);
                }
                int commits = 0, writes = 0, retries = 0;
                var delivery = new Delivery { FirstCommit = () => commits++ };
                delivery.Submit("cancel", () => null, (_, ex) => false);
                Check(commits == 0, "cancelled output keeps selection");
                delivery.Submit("file",
                                () =>
                                {
                                    writes++;
                                    return "saved";
                                },
                                (_, ex) => false);
                Check(commits == 1, "release capture before starting archive");
                delivery.Submit("history",
                                () =>
                                {
                                    if (retries++ == 0)
                                        throw new IOException("busy");
                                    return "archived";
                                },
                                (_, ex) => true);
                delivery.Submit("file",
                                () =>
                                {
                                    writes++;
                                    return "saved";
                                },
                                (_, ex) => false);
                Check(commits == 1 && writes == 1 && retries == 2 && delivery.Completed == 2,
                      "independent retry no duplicate file");
                var payload = ClipboardPayload(b);
                Check(payload.GetImage().PixelWidth == b.PixelWidth &&
                          Raw(Decode(((MemoryStream)payload.GetData("PNG")).ToArray())).SequenceEqual(random),
                      "clipboard bitmap and PNG");
                var lights = new Doc(Draw(260, 150, c => c.DrawRectangle(Brushes.White, null, new Rect(0, 0, 260, 150))));
                lights.Items.Add(new Mark { Kind = "聚光", X = 20, Y = 20, U = 145, V = 130 });
                lights.Items.Add(new Mark { Kind = "聚光", X = 80, Y = 20, U = 200, V = 130 });
                var lit = lights.Render();
                Check(Hex(Sample(lit, 112, 75)) == "#FFFFFF" && Sample(lit, 250, 75).R < 180, "spotlight union");
                var composed = d.Render();
                Encode(composed, "jpg", 60);
                Check(before == Digest(d.Base), "JPEG does not mutate base");
                UsageChecks(Check);
                Archive(d, composed, true);
                Check(db.N("SELECT count(*) FROM shot") == 0, "private history skipped");
                var ids = Enumerable.Range(0, 3).Select(i => Archive(d, composed, false)).ToArray();
                Check(db.N("SELECT count(*) FROM src") == 1, "content dedup");
                db.Q("UPDATE shot SET fav=1 WHERE id=?", ids[1]);
                var policy = new Config { Limit = 1 };
                Check(Plan(policy).ids.SequenceEqual(new[] { ids[0] }), "retention forecast");
                leases.Add(ids[2]);
                Prune(true);
                Check(db.N("SELECT COUNT(*) FROM shot") == 2, "edit lease");
                leases.Clear();
                Prune(true);
                Check(db.N("SELECT COUNT(*) FROM shot") == 1 && Digest(ReadDoc(ids[1]).Base) == before, "protected favorite");
                try
                {
                    db.Tx(() =>
                          {
                              db.Q("DELETE FROM shot");
                              throw new Exception();
                          });
                }
                catch
                {
                }
                Check(db.N("SELECT COUNT(*) FROM shot") == 1, "transaction rollback");
                await Compact();
                db.Dispose();
                db = new Db(Path.Combine(Root, "test.db"));
                Check(Digest(ReadDoc(ids[1]).Base) == before, "lossless compact + reopen");
                StorageCheck(Check);
                using (var backup = new ZipArchive(new MemoryStream(BackupData()), ZipArchiveMode.Read))
                {
                    Check(backup.GetEntry("library.db").Length > 0 && backup.GetEntry("settings.json").Length > 0,
                          "migration backup");
                }
                var test = Draw(540, 125,
                                c =>
                                {
                                    c.DrawRectangle(Brushes.White, null, new Rect(0, 0, 540, 125));
                                    c.DrawText(TextRun("截图工具  Hello  12345", 36, Brushes.Black), new P(12, 25));
                                });
                var lines = await ReadLines(test);
                string text = string.Join(" ", lines.Select(x => x.text));
                Check(text.Contains("12345") && text.Contains("截图"), "OCR " + text);
                Check(reader != null && reader.Id != Process.GetCurrentProcess().Id, "OCR isolated process");
                var secret = await ReadLines(test, null, true);
                Check(secret.Count > 0 && reader == null, "private OCR worker released");
                var sampleDir = Environment.GetEnvironmentVariable("PX_MODEL_SAMPLES");
                if (!string.IsNullOrEmpty(sampleDir))
                {
                    foreach (var code in Models.Keys)
                        ImportModel(code, File.ReadAllBytes(Path.Combine(sampleDir, code + ".traineddata")));
                    Check(AvailableLanguages().Contains("Local/chi_sim+eng") && !ModelValid("eng", new byte[1024]),
                          "model import and checksum");
                    var mix = await ReadLines(test, "Local/chi_sim+eng");
                    var content = string.Join(" ", mix.Select(row => row.text));
                    Check(content.Contains("12345") &&
                              mix.All(row => !row.box.IsEmpty && row.confidence >= 0 && row.confidence <= 100),
                          "model OCR " + content);
                    var traditional = await ReadLines(test, "Local/chi_tra+eng");
                    Check(traditional.Any(row => row.text.Contains("12345")), "traditional OCR model");
                    EndReader();
                }
                await OcrChecks(Check, Preview);
                Check(Hex(Sample(test, 0, 0, 9)) == "#FFFFFF", "edge color sample");
                EffectsCheck(Check, Preview);
                MeasureCheck(Check, Preview);
                GuideCheck(Check, Preview);
                ShelfCheck(Check, Preview);
                await BatchCheck(Check, Preview);
                RedactionCheck(Check);
                Check(Join(new List<Bmp> { test, test }, 0, 0).PixelHeight == 250, "stitch");
                var story = Example();
                story.Items[0].Text = "先选中目标";
                story.Items[1].Text = "再写下说明";
                File.WriteAllBytes(Path.Combine(Root, "demo.gif"), StoryGif(new List<Doc> { story }, 180));
                File.WriteAllBytes(Path.Combine(Root, "guide.gif"), StoryGif(new List<Doc> { Example(), Example() }, 180));
                var pages = Pages(new List<Doc> { Example(), Example(), Example() }, "标准");
                Check(pages.Last().Steps.Last().StartsWith("6."), "cross page labels");
                File.WriteAllBytes(Path.Combine(Root, "guide.docx"), Word(pages));
                File.WriteAllBytes(Path.Combine(Root, "guide.pdf"), Pdf(pages));
                File.WriteAllBytes(Path.Combine(Root, "guide.md"), Markup(pages, false));
                var markup = Markup(pages, true);
                File.WriteAllBytes(Path.Combine(Root, "guide.html"), markup);
                var html = Encoding.UTF8.GetString(markup);
                Check(html.Contains("href='#s2-1'") && html.Contains("id='s2-1'"), "linked guide index");
                var a = Bitmap(2, 1, new byte[8]);
                var diff = Difference(a, Bitmap(1, 2, new byte[8]), 0, out long changed);
                Check(changed == 2 && Raw(diff)[15] == 0, "diff excludes empty corners");
                Difference(a, a, 0, out changed);
                Check(changed == 0, "identical images");
                Compare(new[] { d.Base, d.Render() });
                var comparison = app.Windows.OfType<Shell>().Last();
                Preview(comparison, "compare");
                comparison.Close();
                // 遍历测试窗口内可见控件，不读取屏幕、剪贴板或其他程序。
                IEnumerable<T> Find<T>(DependencyObject element)
                    where T : DependencyObject
                {
                    if (element is T found)
                        yield return found;
                    for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
                        foreach (var child in Find<T>(VisualTreeHelper.GetChild(element, i)))
                            yield return child;
                }
                bool complete = false;
                int phase = 0;
                var checkView = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
                var deadline = Stopwatch.StartNew();
                checkView.Tick += (s, e) =>
                {
                    var w = app.Windows.OfType<Shell>().LastOrDefault();
                    if (w == null)
                        return;
                    if (deadline.Elapsed.TotalSeconds > 12)
                    {
                        checkView.Stop();
                        w.Close();
                        return;
                    }
                    if (phase == 0)
                    {
                        var chooser = Find<ComboBox>(w).FirstOrDefault();
                        if (chooser == null)
                            return;
                        chooser.SelectedIndex = 2;
                        chooser.SelectedIndex = 1;
                        var scale = Find<ComboBox>(w).Skip(1).First();
                        scale.SelectedIndex = 1;
                        phase = 1;
                        return;
                    }
                    if (!Find<Button>(w).Any(b => b.IsEnabled &&
                                                  System.Windows.Automation.AutomationProperties.GetName(b) == T("另存为")))
                        return;
                    complete = Find<TextBlock>(w).Any(t => t.Text.Contains("JPEG") && t.Text.Contains("530 × 305"));
                    Preview(w, "export");
                    checkView.Stop();
                    w.Close();
                };
                checkView.Start();
                var cancelled = Export(d.Base);
                checkView.Stop();
                Check(complete && cancelled == null, "latest preview wins and cancel writes nothing");
                Home();
                home.Refresh();
                await Task.Delay(120);
                Preview(home, "home");
                home.Close();
                var ed = new Editor(Example());
                ed.Show();
                await Task.Delay(90);
                Preview(ed, "editor");
                ed.board.Select(ed.board.D.Items[0]);
                Preview(ed, "inspector");
                ed.Close();
                foreach (string theme in new[] { "幻雾", "晴空", "幽夜" })
                {
                    cfg.Theme = theme;
                    Settings();
                    await Task.Delay(80);
                    Preview(settings, "settings-" + theme);
                    settings.Close();
                }
                foreach (string tab in new[] { "截图", "快捷键", "存储", "实验室", "关于" })
                {
                    Settings(tab);
                    settings.UpdateLayout();
                    settings.Close();
                    Check(true, "settings " + tab);
                }
                Library();
                library.Refresh();
                await Task.Delay(235);
                Preview(library, "history");
                library.Close();
                cfg.Theme = "幻雾";
                Toolbox();
                Preview(tools, "tools");
                tools.Close();
                Cards(composed, false);
                var card = app.Windows.OfType<Shell>().Last();
                Preview(card, "card");
                card.Close();
                var pin = new Pin(test, true);
                pin.Show();
                cfg.RestorePins = true;
                StorePins();
                Check(db.N("SELECT count(*) FROM pins") == 0, "private pin skipped");
                var regular = new Pin(test);
                regular.Show();
                regular.Pass(true);
                Check(regular.Passing, "pin click-through");
                Rescue();
                Check(!regular.Passing && regular.Opacity == 1, "recover through tray");
                cfg.Physics = true;
                regular.ReadBounds();
                var leftEdge = regular.body.Bounds.X;
                regular.body.Launch(new Vector(500, 0));
                RunPins();
                await Task.Delay(165);
                regular.ReadBounds();
                Check(!Animated || regular.body.Bounds.X > leftEdge, "native pin throw advances window");
                suspended = true;
                RunPins();
                Check(!ticker.IsEnabled && !regular.body.Active, "shared timer released on pause");
                suspended = false;
                PinDesk();
                Preview(pinDesk, "pins");
                pinDesk.Close();
                regular.Close();
                pin.Close();
                Check(closedPins.Count == 1, "private pin excluded from undo");
                Revive();
                Check(pins.Count == 1 && !pins[0].Private && closedPins.Count == 0, "reopen regular pin");
                pins[0].Close();
                closedPins.Clear();
                cfg.Language = "en";
                cfg.Theme = "幽夜";
                Home();
                Preview(home, "english");
                home.Width = 760;
                Preview(home, "compact");
                home.Close();
                var englishEditor = new Editor(Example());
                englishEditor.Show();
                Preview(englishEditor, "editor-en");
                englishEditor.Close();
                Settings("实验室");
                Preview(settings, "lab-en");
                settings.Close();
                Library();
                await Task.Delay(225);
                Preview(library, "history-en");
                library.Close();
                Toolbox();
                Preview(tools, "tools-en");
                tools.Close();
                cfg.Language = "zh";
                cfg.Theme = "幻雾";
                var layer = new CaptureLayer(new D.Rectangle(0, 0, 1060, 610), d.Base, "桌面", false);
                layer.Show();
                await Task.Delay(100);
                var isolated = layer.SelectTestArea(new Rect(108, 65, 805, 408));
                Check(Digest(isolated) == Digest(Crop(d.Base, 108, 65, 805, 408)), "selection excludes toolbar");
                Preview(layer, "capture");
                var tiny = layer.SelectTestArea(new Rect(1059, 609, 1, 1));
                Check(Digest(tiny) == Digest(Crop(d.Base, 1059, 609, 1, 1)), "one pixel at last corner");
                layer.Close();
                CaptureFlows(d.Base, Check, Preview);
                db.Q("WITH RECURSIVE series(n) AS (VALUES(1) UNION ALL SELECT n+1 FROM series WHERE n<10000) INSERT INTO " +
                         "shot(t,hash,w,h,title,scene,thumb) SELECT ?-n*600000000,?,53,39,'benchmark',?,? FROM series",
                     DateTime.UtcNow.Ticks, before, d.State(), Thumb(b));
                var clock = Stopwatch.StartNew();
                var results = db.Q("SELECT id,t,title,fav,thumb,w,h FROM shot ORDER BY t DESC,id DESC LIMIT 32");
                foreach (var row in results)
                    Thumbnail((long)row[0], row[4]);
                Check(results.Count == 32, "10000 rows first page " + clock.ElapsedMilliseconds + " ms");
                await GalleryFlows(Check, Preview);
                var retention = Plan(new Config { Hours = 1 });
                Check(retention.ids.Count > 9900 && db.N("SELECT COUNT(*) FROM shot") == 10001,
                      "cancel plan without deletion");
                db.Q("DELETE FROM shot WHERE title='benchmark'");
                Remove(ids);
                Home();
                home.Refresh();
                await Task.Delay(90);
                Preview(home, "first");
                home.Close();
                cfg.Stats = true;
                cfg.Pet = true;
                cfg.Mode = "趣味";
                string y = DateTime.Now.ToString("yyyy", CultureInfo.InvariantCulture);
                Check(!cfg.BadgeAlerts && BeforeBadge(y) == null, "achievement alerts off by default");
                cfg.BadgeAlerts = true;
                string title = Record(test, false, 5);
                Check(title.Contains(T("初次相遇")) && Record(null, false, 0).Length == 0,
                      "achievement announced exactly once");
                RecordSavings(1073741824L);
                Check(HoursOf(DateTime.Now.Year).Sum() == 1 && db.N("SELECT sum(bytes) FROM savings") == 1073741824,
                      "hourly captures and savings");
                PetState();
                Report();
                var report = app.Windows.OfType<Shell>().Last();
                Preview(report, "report");
                ResetBadges();
                Check(BadgeCounts(y).All(value => value == 0) && AnnualTotals(y)[0] == 1 && AnnualTotals(y)[7] == 1073741824,
                      "reset badges keeps annual totals");
                cfg.ShowBadges = false;
                Check(BeforeBadge(y) == null, "hidden achievements never prompt");
                MotionCheck(Check);
                foreach (string motion in Motions)
                {
                    cfg.Animation = motion;
                    Celebrate();
                }
                Check(db.N("SELECT SUM(words) FROM stats") == 5, "local stats");
                cfg.Stats = false;
                Record(test, false, 60);
                RecordSavings(700);
                Check(db.N("SELECT SUM(words) FROM stats") == 5 && db.N("SELECT sum(bytes) FROM savings") == 1073741824,
                      "opt out");
                long existing = db.N("SELECT count(*) FROM shot");
                ClearStats();
                Check(db.N("SELECT count(*) FROM stats") == 0 && db.N("SELECT count(*) FROM savings") == 0 &&
                          db.N("SELECT count(*) FROM badge_start") == 0 && existing == db.N("SELECT count(*) FROM shot"),
                      "clear totals only");
                cfg.Pet = false;
                PetState();
                foreach (var s in app.Windows.OfType<Shell>().ToArray())
                    s.Close();
                Console.WriteLine("OK");
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL " + ex);
                rc = 1;
            }
            finally
            {
                app.Shutdown();
            }
        };
        app.Run();
        return rc;
    }
}
