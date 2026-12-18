// 隔离性能实验。输入全是本地生成的色块、文字和合成像素，不接管常用快捷键或用户应用。
static partial class Px
{
    // 测量单个全新测试进程初始化到注册非常用热键的时长，返回 0 时已经释放该热键。
    static int ColdProbe(long start, bool fresh = false)
    {
        // 在子进程内按阶段计时。进程建立、程序集加载和调度开销都纳入第一个分段。
        double Milliseconds() => (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;
        double first = Milliseconds();
        Root = Path.Combine(Dir, fresh ? "startup-" + Guid.NewGuid().ToString("N") : "startup-fixture");
        string tag =
            "Local\\px-snip-" +
            BitConverter
                .ToString(SHA256.Create().ComputeHash(Encoding.UTF8.GetBytes(Path.GetFullPath(Root).ToUpperInvariant())))
                .Substring(0, 32);
        using var signal =
            new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, tag, out bool isolated);
        double configured = 0, delta = 0;
        cfg.Keys = new[] { "Ctrl+Alt+Shift+F24", "", "", "", "", "", "", "", "" };
        if (!isolated || !InitStorage(
                             _ => false, () =>
                                         {
                                             configured = Milliseconds();
                                             PrepareKeys();
                                             delta = Milliseconds();
                                         }))
            return 2;
        double storage = Milliseconds();
        bool ok = conflicts.Length == 0;
        paused = true;
        Register();
        events.Dispose();
        events = null;
        Console.WriteLine(
            string.Join(" ", new[] { delta, first, configured - first, delta - configured, storage - delta, storage }.Select(
                                 t => t.ToString("0.000", CultureInfo.InvariantCulture))));
        return ok ? 0 : 1;
    }
    // 为每个指标保留单样本数值，以中位数和最近秩的 95 百分位汇报，首个样本不纳入热均值。
    static void Benchmarks(string label, List<double> values)
    {
        var sorted = values.Skip(1).OrderBy(v => v).ToArray();
        var median = (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) * .5;
        var p95 = sorted[(int)Math.Ceiling(sorted.Length * .95) - 1];
        Console.WriteLine($"{label} cold={values[0]:0.0}ms warm={sorted.Length} median={median:0.0}ms p95={p95:0.0}ms");
        Console.Out.Flush();
    }
    // 根据传入的分辨率创建色块和中英文行。底图可重复生成，用于检查变换、OCR 和归档字节。
    static Bmp Synthetic(int width, int height) => Draw(
        width, height,
        c =>
        {
            c.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
            for (int y = 0; y < height / 60; y++)
            {
                if (width > 800)
                    c.DrawRectangle(Paint(y % 2 == 0 ? "#F5F1FF" : "#DBEDFF"), null, new Rect(0, y * 60, width, 59));
                c.DrawText(TextRun("截图工具  Hello Windows  12345  " + (y % 10), 29, Brushes.Black), new P(18, 7 + y * 60));
            }
        });
    // 在独立的 WPF 调度器执行不显示窗口的性能样本，调用发布应用的识别子进程。失败写日志并返回非零状态。
    static int Profile()
    {
        Root = Path.Combine(Dir, "bench-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        int rc = 0;
        app.Startup += async (o, e) =>
        {
            try
            {
                var timer = Stopwatch.StartNew();
                Console.OutputEncoding = new UTF8Encoding(false);
                Console.WriteLine("START " + DateTime.Now.ToString("O"));
                using var self = Process.GetCurrentProcess();
                db = new Db(Path.Combine(Root, "sample.db"));
                cfg.Hours = 0;
                var b = Synthetic(800, 300);
                var sample = new Doc(b);
                long id = Archive(sample, b, false);
                db.Q("WITH RECURSIVE series(n) AS (VALUES(1) UNION ALL SELECT n+1 FROM series WHERE n<10000) " +
                         "INSERT INTO shot(t,hash,w,h,title,scene,thumb) SELECT ?-n*600000000,?,800,300,'sample',?,? FROM " +
                         "series",
                     DateTime.UtcNow.Ticks, Digest(b), sample.State(), Thumb(b));
                var timings = new Dictionary<string, List<double>>();
                var recompute = Stopwatch.StartNew();
                Prune();
                Console.WriteLine("10001 initial retention ms=" +
                                  recompute.Elapsed.TotalMilliseconds.ToString("0.0", CultureInfo.InvariantCulture));
                // 记录一个经过时间，按指标分组且回显原始值，便于发现偶发抖动。
                void Add(string key, double elapsed)
                {
                    if (!timings.TryGetValue(key, out var list))
                        timings[key] = list = new();
                    list.Add(elapsed);
                }
                var wide = Synthetic(1920, 1080);
                var retina = Synthetic(3840, 2160);
                var bytes = Raw(wide);
                var small = Raw(b);
                long peakReader = 0;
                for (int i = 0; i < 31; i++)
                {
                    // 第二个实验组每次创建独立的库和索引，避免将热盘重开误报为新用户首启。
                    foreach (bool fresh in new[] { false, true })
                    {
                        var start = Stopwatch.GetTimestamp();
                        using var child = Process.Start(new ProcessStartInfo(
                            F.Application.ExecutablePath, (fresh ? "--first-probe " : "--cold-probe ") + start) {
                            UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true
                        });
                        if (!child.WaitForExit(24000) || child.ExitCode != 0)
                            throw new Exception("startup child");
                        var parts = child.StandardOutput.ReadToEnd()
                                        .Trim()
                                        .Split(' ')
                                        .Select(s => double.Parse(s, CultureInfo.InvariantCulture))
                                        .ToArray();
                        string group = fresh ? "first install" : "startup";
                        Add(group, parts[0]);
                        Add(group + " launch", parts[1]);
                        Add(group + " config", parts[2]);
                        Add(group + " key", parts[3]);
                        Add(group + " storage", parts[4]);
                        Add(group + " DB ready", parts[5]);
                    }
                    var sw = Stopwatch.StartNew();
                    var rows = await ReadLines(b);
                    if (rows.Count != 5 || !rows.All(r => r.text.Contains("12345")))
                        throw new Exception("OCR mismatch");
                    Add("OCR fresh worker", sw.Elapsed.TotalMilliseconds);
                    reader.Refresh();
                    peakReader = Math.Max(peakReader, reader.WorkingSet64);
                    sw.Restart();
                    rows = await ReadLines(b);
                    Add("OCR second call", sw.Elapsed.TotalMilliseconds);
                    if (rows.Count != 5)
                        throw new Exception("OCR warm mismatch");
                    if (i == 0)
                        Console.WriteLine("OCR text " + string.Join(" / ", rows.Select(r => r.text)));
                    EndReader();
                    foreach (var image in new[] { wide, retina })
                    {
                        var size = new Size(image.PixelWidth, image.PixelHeight);
                        sw.Restart();
                        // 从已冻结像素到第一帧，不含系统取屏。离屏渲染避免在桌面上反复显示覆盖层。
                        var overlay = new CaptureLayer(new D.Rectangle(-1920, -240, image.PixelWidth, image.PixelHeight),
                                                       image, "截图", false);
                        var content = (FrameworkElement)overlay.Content;
                        content.Measure(size);
                        content.Arrange(new Rect(size));
                        content.UpdateLayout();
                        var target =
                            new RenderTargetBitmap(image.PixelWidth, image.PixelHeight, 96, 96, PixelFormats.Pbgra32);
                        target.Render(content);
                        Add("overlay " + image.PixelWidth, sw.Elapsed.TotalMilliseconds);
                        var sel = overlay.SelectTestArea(new Rect(1440, 80, 470, 300));
                        if (Digest(sel) != Digest(Crop(image, 1440, 80, 470, 300)))
                            throw new Exception("selection mismatch");
                        overlay.Close();
                    }
                    sw.Restart();
                    var page = db.Q("SELECT id,t,w,h,fav,title FROM shot ORDER BY t DESC,id DESC LIMIT 32 OFFSET ?", i * 32);
                    Add("10001 rows index page", sw.Elapsed.TotalMilliseconds);
                    sw.Restart();
                    foreach (var row in page.Take(13))
                    {
                        long key = (long)row[0];
                        var thumb = Thumbnail(key, db.Q("SELECT thumb FROM shot WHERE id=?", key) [0][0]);
                        if (thumb == null)
                            throw new Exception("thumbnail null");
                    }
                    Add("13 visible thumbnails", sw.Elapsed.TotalMilliseconds);
                    sw.Restart();
                    var data = Png(wide, 3);
                    Add("PNG 1080p", sw.Elapsed.TotalMilliseconds);
                    sw.Restart();
                    var output = Decode(data);
                    Add("decode 1080p", sw.Elapsed.TotalMilliseconds);
                    if (!bytes.SequenceEqual(Raw(output)))
                        throw new Exception("pixel mismatch");
                    sw.Restart();
                    var doc = ReadDoc(id);
                    Add("read project", sw.Elapsed.TotalMilliseconds);
                    if (!small.SequenceEqual(Raw(doc.Base)))
                        throw new Exception("history mismatch");
                    sw.Restart();
                    long archived = Archive(sample, b, false);
                    Add("append 800x300 with 10001 rows", sw.Elapsed.TotalMilliseconds);
                    if (archived <= id)
                        throw new Exception("archive missing");
                    self.Refresh();
                    Console.WriteLine(
                        $"{DateTime.Now:HH:mm:ss} sample={i+1} working={self.WorkingSet64/1048576}MiB handles={self.HandleCount} size={data.Length} startup={timings["startup"].Last():0.0}ms ocr={timings["OCR fresh worker"].Last():0.0}ms");
                    Console.Out.Flush();
                    await Task.Delay(1200);
                }
                foreach (var entry in timings)
                    Benchmarks(entry.Key, entry.Value);
                Console.WriteLine(
                    $"PASS performance n=31 time={timer.Elapsed.TotalSeconds:0}s reader-peak={peakReader/1048576}MiB app-peak={self.PeakWorkingSet64/1048576}MiB");
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL " + ex);
                rc = 3;
            }
            finally
            {
                EndReader();
                db?.Dispose();
                app.Shutdown();
            }
        };
        app.Run();
        return rc;
    }

    // 比较 Windows OCR 在不同像素倍率下的识别结果。数据是固定测试文案，不包含桌面截图。
    static int OcrMatrix()
    {
        int rc = 0;
        Console.OutputEncoding = new UTF8Encoding(false);
        app.Startup += async (o, e) =>
        {
            try
            {
                foreach (int px in new[] { 15, 20, 29, 36 })
                {
                    var sample = Draw(800, 300,
                                      c =>
                                      {
                                          c.DrawRectangle(Brushes.White, null, new Rect(0, 0, 800, 300));
                                          for (int i = 0; i < 5; i++)
                                              c.DrawText(TextRun("截图工具  Hello Windows  12345  " + i, px, Brushes.Black),
                                                         new P(18, 7 + i * 60));
                                      });
                    foreach (double k in new[] { 1, 1.25, 1.5, 1.75, 2 })
                    {
                        var times = new List<double>();
                        string result = "";
                        for (int i = 0; i < 6; i++)
                        {
                            var tick = Stopwatch.StartNew();
                            var lines = await SystemText(sample, null, k);
                            times.Add(tick.Elapsed.TotalMilliseconds);
                            result = lines.Count + " " + string.Join(" / ", lines.Take(2).Select(l => l.text));
                        }
                        Console.WriteLine(
                            $"font={px} factor={k} median={times.Skip(1).OrderBy(t=>t).ElementAt(2):0.0}ms   {result}");
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
                rc = 2;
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
