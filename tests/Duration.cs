// 独立长测不注册热键、不读取真实桌面、不碰剪贴板。进程内所有内容由测试程序合成。
static partial class Px
{
    // 在父测试专属库里写入故障，仅允许直接子目录的随机测试前缀，未提交事务内退出本测试子进程。
    static int CrashFixture(string folder, string phase)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(folder, @"^soak-[a-f0-9]{32}$"))
            return 9;
        var dir = Path.Combine(Dir, folder);
        if (!File.Exists(Path.Combine(dir, "fixture.flag")) || (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
            return 8;
        if (phase.StartsWith("transfer-"))
            return TransferCrash(dir, phase);
        using var storage = new Db(Path.Combine(dir, "recover.db"));
        storage.Q("BEGIN IMMEDIATE");
        if (phase == "insert")
            storage.Q("INSERT INTO src(hash,png) VALUES('partial',zeroblob(4000000))");
        if (phase == "migrate")
            storage.Q("UPDATE shot SET scene='broken',thumb=zeroblob(4000000)");
        if (phase == "collect")
        {
            storage.Q("DELETE FROM shot");
            storage.Q("DELETE FROM src");
        }
        // 刻意不执行 finally 和 SQLite 提交，模拟进程被关闭时产生的未完成日志。
        Environment.Exit(73);
        return 0;
    }
    // 对数据写入、元数据迁移和回收中断逐次重开，确保原有提交及像素完整；仅执行当前测试构建。
    static void RecoverTest(Doc sample)
    {
        File.WriteAllText(Path.Combine(Root, "fixture.flag"), "isolated");
        string file = Path.Combine(Root, "recover.db");
        db = new Db(file);
        long id = Archive(sample, sample.Render(), false);
        db.Dispose();
        db = null;
        foreach (var phase in new[] { "insert", "migrate", "collect" })
        {
            using var child = Process.Start(new ProcessStartInfo(
                F.Application.ExecutablePath,
                "--fail-write " + Path.GetFileName(Root) + " " + phase) { UseShellExecute = false, CreateNoWindow = true });
            if (!child.WaitForExit(12000) || child.ExitCode != 73)
                throw new Exception("Fault fixture " + phase);
            db = new Db(file);
            if (db.N("SELECT COUNT(*) FROM src") != 1 || Digest(ReadDoc(id).Base) != Digest(sample.Base) ||
                (string)db.Q("PRAGMA integrity_check") [0][0] != "ok")
                throw new Exception("Recovery " + phase);
            db.Dispose();
            db = null;
            Console.WriteLine("PASS uncommitted " + phase + " recovery");
        }
    }
    // 根据给定秒数执行长时间压力验证，返回零表示完整结束。以真实时间量度工作进程空闲释放。
    static int Duration(int seconds)
    {
        Root = Path.Combine(Dir, "soak-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        int rc = 0;
        Console.OutputEncoding = new UTF8Encoding(false);
        app.Startup += async (o, e) =>
        {
            var elapsed = Stopwatch.StartNew();
            try
            {
                var start = DateTime.Now;
                Console.WriteLine("START " + start.ToString("O") + " duration " + seconds);
                var mark = Draw(800, 300,
                                c =>
                                {
                                    c.DrawRectangle(Brushes.White, null, new Rect(0, 0, 800, 300));
                                    for (int i = 0; i < 5; i++)
                                        c.DrawText(TextRun("截图功能  Hello Windows  12345  " + (i + 1), 29, Brushes.Black),
                                                   new P(18, 7 + i * 55));
                                });
                var d = new Doc(mark);
                RecoverTest(d);
                db = new Db(Path.Combine(Root, "duration.db"));
                cfg.Limit = 35;
                cfg.Hours = 0;
                var times = new List<double>();
                for (int i = 0; i < 31; i++)
                {
                    var tick = Stopwatch.StartNew();
                    var rows = await ReadLines(mark);
                    if (!rows.Any(r => r.text.Contains("12345")))
                        throw new Exception("OCR mismatch");
                    if (i == 0)
                        Console.WriteLine($"OCR cold {tick.Elapsed.TotalMilliseconds:0.0}ms  rows={rows.Count}");
                    else
                        times.Add(tick.Elapsed.TotalMilliseconds);
                }
                times.Sort();
                Console.WriteLine($"OCR warm n=30 median={(times[14]+times[15])/2:0.0}ms p95={times[28]:0.0}ms");
                var idle = Stopwatch.StartNew();
                bool released = false;
                var paint = new Board(new Doc(mark));
                var expected = Digest(mark);
                var durations = new List<double>();
                using var process = Process.GetCurrentProcess();
                int iRun = 0;
                long highest = 0;
                int peakHandles = 0;
                while (elapsed.Elapsed.TotalSeconds < seconds)
                {
                    if (reader != null && reader.HasExited)
                    {
                        Console.WriteLine($"OCR idle release {idle.Elapsed.TotalSeconds:0.0}s");
                        if (idle.Elapsed.TotalSeconds < 59)
                            throw new Exception("worker ended too early");
                        EndReader();
                        released = true;
                    }
                    if (!released && idle.Elapsed.TotalSeconds > 73)
                        throw new Exception("worker remained alive past deadline");
                    var tick = Stopwatch.StartNew();
                    paint.Pick(iRun % 2 == 0 ? "箭头" : "圆角矩形");
                    paint.Press(new P(15, 10));
                    paint.Travel(new P(330 + iRun % 320, 60));
                    paint.Release();
                    var result = paint.D.Render();
                    var packed = Doc.Unpack(paint.D.Pack());
                    if (Digest(packed.Base) != expected || Digest(packed.Render()) != Digest(result))
                        throw new Exception("reopen");
                    long id = Archive(packed, result, false);
                    if (Digest(ReadDoc(id).Base) != expected)
                        throw new Exception("history");
                    var png = Png(result, 3);
                    if (Digest(Decode(png)) != Digest(result))
                        throw new Exception("PNG");
                    if (!paint.Undo() || paint.D.Items.Count != 0 || Digest(paint.D.Base) != expected)
                        throw new Exception("undo");
                    if (Archive(d, result, true) != 0 || db.N("SELECT COUNT(*) FROM src") != 1 ||
                        db.N("SELECT COUNT(*) FROM shot") > 35)
                        throw new Exception("retention");
                    var b = new Body { Bounds = new Rect(-1150, 120, 180, 120), Room = new Rect(-1600, 0, 1600, 900),
                                       Material = iRun % 5 };
                    b.Launch(new Vector(1150, -525));
                    for (int k = 0; k < 2400; k++)
                        Body.Step(new[] { b }, 1.0 / 240, true, false);
                    if (!b.Room.Contains(b.Bounds) || b.Active)
                        throw new Exception("motion");
                    // 新版持续回归还包含弹性网格、贴图材质与 OCR 以外的辅助工具，均在内存处理。
                    var sheet = new PaperMesh(mark);
                    sheet.Configure(320, 120, iRun % 5);
                    sheet.Grab(new P(.12, .28));
                    sheet.Pull(new Vector(1280, 280));
                    sheet.Step(.02);
                    sheet.Render();
                    if (!sheet.Moving || sheet.Deflection <= 0)
                        throw new Exception("paper response");
                    sheet.Drop();
                    sheet.Clear();
                    var masked = new Doc(mark);
                    masked.Items.Add(new Mark { Kind = "遮挡", X = 100, Y = 15, U = 380, V = 195, Angle = iRun % 25 });
                    if (Sample(FlatRedaction(masked, out _), 201, 59) != Colors.Black)
                        throw new Exception("mask alpha");
                    if (iRun % 6 == 0)
                    {
                        var codec = iRun % 12 == 0 ? "PNG" : "JXL";
                        if (Digest(Decode(Encode(result, codec))) != Digest(result))
                            throw new Exception(codec);
                        if (iRun % 24 == 0)
                        {
                            var actor = new Familiar();
                            actor.React((Pose)(iRun / 24 % 15));
                            for (int n = 0; n < 12; n++)
                                actor.Advance(.067, new P(120, 100));
                            if (actor.Running || Familiar.Playing != 0)
                                throw new Exception("unexpected pet timer");
                        }
                    }
                    durations.Add(tick.Elapsed.TotalMilliseconds);
                    process.Refresh();
                    highest = Math.Max(highest, process.WorkingSet64);
                    peakHandles = Math.Max(peakHandles, process.HandleCount);
                    if (iRun++ % 12 == 0)
                    {
                        Console.WriteLine(
                            $"{DateTime.Now:HH:mm:ss} loops={iRun} memory={process.WorkingSet64/1048576}MiB handles={process.HandleCount} cycle={tick.Elapsed.TotalMilliseconds:0.0}ms");
                        Console.Out.Flush();
                    }
                    await Task.Delay(!released && idle.Elapsed.TotalSeconds > 55 ? 500 : 5000);
                }
                durations.Sort();
                Console.WriteLine(
                    $"PASS duration {elapsed.Elapsed.TotalSeconds:0}s total={iRun} peak={highest/1048576}MiB peakHandles={peakHandles} median={durations[iRun/2]:0.0}ms p95={durations[(int)(iRun*.95)]:0.0}ms");
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL " + ex);
                rc = 2;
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

    // 在测试专属目录内构造新旧两套图库和配置，执行真实替换，并在指定提交阶段中断。
    static int TransferCrash(string folder, string phase)
    {
        Root = folder;
        var live = Path.Combine(Root, "library.db");
        var staged = Path.Combine(Root, "import-" + Guid.NewGuid().ToString("N") + ".db");
        if (File.Exists(live))
            return 11;
        db = new Db(live);
        cfg = new Config { Hours = 3 };
        SaveCfg();
        var sample = Bitmap(1, 1, new byte[] { 1, 2, 3, 255 });
        Archive(new Doc(sample), sample, false);
        using (var next = new Db(staged))
        {
            next.Q("INSERT INTO savings VALUES('2020-01-01',12345)");
        }
        TransferCheckpoint = s =>
        {
            if (phase == "transfer-" + s)
                Environment.Exit(73);
        };
        InstallTransfer(staged, new Config { Hours = 24 });
        return 12;
    }
    // 启动只访问专属测试库的子进程，校验数据库、配置、像素和中断恢复，退出后恢复父进程状态。
    static void TransferChecks(Action<bool, string> check)
    {
        string root = Root;
        try
        {
            foreach (var point in new[] { "prepare", "database", "settings", "commit" })
            {
                var name = "soak-" + Guid.NewGuid().ToString("N");
                Root = Path.Combine(Dir, name);
                Directory.CreateDirectory(Root);
                File.WriteAllText(Path.Combine(Root, "fixture.flag"), "isolated");
                using var child = Process.Start(new ProcessStartInfo(
                    F.Application.ExecutablePath, "--fail-write " + name + " transfer-" + point) { UseShellExecute = false,
                                                                                                   CreateNoWindow = true });
                check(child.WaitForExit(20000) && child.ExitCode == 73, "interrupt migration " + point);
                RecoverTransfer();
                RecoverTransfer();
                using var verify = new Db(Path.Combine(Root, "library.db"));
                bool done = point == "commit";
                var previous = ParseConfig(File.ReadAllText(ConfigPath));
                check(previous.Hours == (done ? 24 : 3) && verify.N("SELECT count(*) FROM shot") == (done ? 0 : 1) &&
                          verify.N("SELECT sum(bytes) FROM savings") == (done ? 12345 : 0) && !File.Exists(TransferMarker) &&
                          !File.Exists(CommitMarker) && verify.Q("PRAGMA integrity_check").Single() [0].ToString() == "ok",
                      "atomic migration " + point);
                if (!done)
                    check(Raw(Decode((byte[])verify.Q("SELECT png FROM src") [0][0]))
                              .SequenceEqual(new byte[] { 1, 2, 3, 255 }),
                          "recovered migration pixel " + point);
            }
        }
        finally
        {
            Root = root;
        }
    }
}
