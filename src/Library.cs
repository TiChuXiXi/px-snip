// 配置、工程归档和清理策略。所有内容均在所属发行模式的数据根内。
static partial class Px
{
    class Config
    {
        // 仅保存全局偏好。私人贴图和正在进行的手势永不写入配置。
        public string Language = "Auto";
        public bool Gravity, Collisions = true, ThrowClose, ShakeFold, Magnet = true;
        public int Material;
        public bool FinishEffect = true, BadgeAlerts;
        public int WebQuality = 90, JxlQuality = 95;
        public bool JxlExact = true;
        public int Speed = 100, PanelOpacity = 96, Roundness = 100, Density = 100;
        public bool PetMute = true;
        public int PetScale = 100;
        public double PetX = double.MinValue, PetY = double.MinValue;
        public string[] QuickTools = { "矩形", "箭头", "画笔", "文字", "遮挡", "序号", "聚光" };
        public string Optimize = "均衡", Animation = "照片投递", Theme = "幻雾", Format = "PNG", Folder = "",
                      Pattern = "Screenshot_{yyyyMMdd_HHmmss}", Mode = "标准", Accent = "", Outline = "",
                      NumberFormat = "数字", Prefix = "";
        public bool History = true, AutoSave, Copy = true, Lossless = true, Stats, Pet, Sound, RestorePins, ClearOnQuit,
                    IndexText, Physics, Motion = true, AutoSteps = true, ShowBadges = true;
        public int Hours = 2160, Limit = 0, Megabytes = 1024, Quality = 95, Compression = 6, Scale = 100, Delay = 3,
                   Start = 1, Shade = 50;
        public string[] Keys = { "F1", "Shift+F1", "Ctrl+F1", "F3", "F4", "Ctrl+F4", "Ctrl+Shift+P", "", "" };
        public string ColorTemplate = "--accent: {hex}";
        public List<string> Colors = new(), Stars = new();
    }
    static Config cfg = new();
    static readonly string Dir = AppDomain.CurrentDomain.BaseDirectory;
    static readonly bool Installed =
        File.Exists(Path.Combine(Dir, "installed.flag")) && !File.Exists(Path.Combine(Dir, "portable.flag"));
    static string Root =
        Installed ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "px-snip")
                  : Path.Combine(Dir, "data");
    static string ConfigPath => Path.Combine(Root, "settings.json");
    static bool memory;
    static Db db;
    static HashSet<long> leases = new();
    // 以有限嵌套深度读写工程，避免使用类型反序列化。
    static JS Json() => new JS { MaxJsonLength = 96 * 1024 * 1024, RecursionLimit = 40 };
    // 验证设置并返回规范化副本；拒绝未知热键结构和异常容量。
    static Config ParseConfig(string text)
    {
        Config c = Json().Deserialize<Config>(text);
        if (c == null || c.Keys?.Length != 9 || c.Keys.Any(k => k == null) || c.Hours < 0 || c.Hours > 876000 ||
            c.Limit < 0 || c.Megabytes < 0 || c.Scale < 5 || c.Scale > 400 || c.Compression < 0 || c.Compression > 9 ||
            c.Quality < 1 || c.Quality > 100 || !Formats.Contains(c.Format) || c.Pattern == null || c.Folder == null ||
            c.Colors == null || c.Stars == null)
            throw new InvalidDataException("配置内容不完整或版本不兼容。");
        // 旧版 WebP 与 JPEG 共用 Quality，JXL 和 WebP 共用 Lossless。
        if (!text.Contains("\"WebQuality\"") && text.Contains("\"Quality\""))
            c.WebQuality = c.Quality;
        if (!text.Contains("\"JxlQuality\""))
            c.JxlQuality = c.Quality;
        if (!text.Contains("\"JxlExact\""))
            c.JxlExact = c.Lossless;
        c.WebQuality = (int)Clamp(c.WebQuality, 1, 100);
        c.JxlQuality = (int)Clamp(c.JxlQuality, 1, 100);
        c.Speed = (int)Clamp(c.Speed, 50, 200);
        c.PanelOpacity = (int)Clamp(c.PanelOpacity, 72, 100);
        c.Roundness = (int)Clamp(c.Roundness, 0, 150);
        c.Density = (int)Clamp(c.Density, 82, 115);
        if (!Motions.Contains(c.Animation))
            c.Animation = Motions[0];
        c.PetScale = (int)Clamp(c.PetScale, 60, 200);
        c.Material = (int)Clamp(c.Material, 0, Materials.Length - 1);
        c.Delay = (int)Clamp(c.Delay, 1, 90);
        c.QuickTools = (c.QuickTools ?? new Config().QuickTools).Where(QuickPool.Contains).Distinct().Take(10).ToArray();
        if (!string.IsNullOrEmpty(c.Accent))
            Col(c.Accent);
        if (!string.IsNullOrEmpty(c.Outline))
            Col(c.Outline);
        return c;
    }
    // 在允许写入时保存当前设置，无返回值。
    static void SaveCfg()
    {
        if (!memory)
            Atomic(ConfigPath, Encoding.UTF8.GetBytes(Json().Serialize(cfg)), true);
    }
    // 尝试打开存储；失败可明确选择内存模式，绝不改写或删除损坏的数据库。
    static bool InitStorage(Func<string, bool> confirmMemory = null, Action onConfigured = null)
    {
        bool configuring = false;
        try
        {
            Directory.CreateDirectory(Root);
            RecoverTransfer();
            if (File.Exists(ConfigPath))
                cfg = ParseConfig(File.ReadAllText(ConfigPath));
            // 读取快捷键设置后即建立消息队列。首次建库或同步磁盘时到达的快捷键等 UI 就绪后处理。
            configuring = true;
            onConfigured?.Invoke();
            configuring = false;
            db = new Db(Path.Combine(Root, "library.db"));
            return true;
        }
        catch (Exception ex) when (!configuring)
        {
            // 默认显示确认，测试可传入选择回调以验证拒绝和同意两种路径。
            if (!(confirmMemory ??
                  Ask)(T("当前目录不可写或数据无法读取。仅在内存中继续使用？\n本次设置和历史不会保留。\n\n") + T(ex.Message)))
                return false;
            memory = true;
            cfg.History = false;
            cfg.RestorePins = false;
            cfg.AutoSave = false;
            db = new Db(":memory:");
            // 目录不可用时尚未创建消息窗口，调用方可在确认后补注册。
            return true;
        }
    }
    class Db : IDisposable
    {
        IntPtr handle;
        bool unicode;
        // 按当前 SQLite 文件的真实文本编码返回写入的正文字节数，与 length(cast(scene as blob)) 一致。
        public long TextBytes(string text) => unicode ? text.Length * 2L : Encoding.UTF8.GetByteCount(text);
        const string lib = "winsqlite3.dll";
        // 路径与连接地址传给系统 SQLite，打开返回状态，关闭释放相应句柄。
        [DllImport(lib, CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int sqlite3_open16(string path, out IntPtr db);
        [DllImport(lib)]
        static extern int sqlite3_close_v2(IntPtr db);
        // 获取连接错误文本地址，字符串归 SQLite 所有。
        [DllImport(lib)]
        static extern IntPtr sqlite3_errmsg16(IntPtr db);
        // 编译参数化 SQL，写出语句对象。step 推进结果，finalize 释放资源。
        [DllImport(lib, CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int sqlite3_prepare16_v2(IntPtr db, string sql, int bytes, out IntPtr stmt, IntPtr tail);
        [DllImport(lib)]
        static extern int sqlite3_step(IntPtr stmt);
        [DllImport(lib)]
        static extern int sqlite3_finalize(IntPtr stmt);
        // 向语句指定参数位绑定数字、字符串或二进制副本，返回错误码。
        [DllImport(lib)]
        static extern int sqlite3_bind_int64(IntPtr stmt, int index, long value);
        [DllImport(lib, CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int sqlite3_bind_text16(IntPtr stmt, int index, string value, int length, IntPtr destructor);
        [DllImport(lib)]
        static extern int sqlite3_bind_blob(IntPtr stmt, int index, byte[] data, int length, IntPtr destructor);
        // 只读取当前行。地址仅在下一次 step 前有效，二进制数据必须立即深拷贝。
        [DllImport(lib)]
        static extern int sqlite3_column_count(IntPtr stmt);
        [DllImport(lib)]
        static extern int sqlite3_column_type(IntPtr stmt, int index);
        [DllImport(lib)]
        static extern long sqlite3_column_int64(IntPtr stmt, int index);
        [DllImport(lib)]
        static extern IntPtr sqlite3_column_text16(IntPtr stmt, int index);
        [DllImport(lib)]
        static extern IntPtr sqlite3_column_blob(IntPtr stmt, int index);
        [DllImport(lib)]
        static extern int sqlite3_column_bytes(IntPtr stmt, int index);
        // 打开给定路径的数据库，按需创建索引和表，临时查询放内存。
        public Db(string path)
        {
            try
            {
                Check(sqlite3_open16(path, out handle));
                Q("PRAGMA temp_store=MEMORY");
                Q("PRAGMA foreign_keys=ON");
                Q("PRAGMA secure_delete=ON");
                Q("PRAGMA synchronous=FULL");
                unicode =
                    Q("PRAGMA encoding").Single() [0].ToString().StartsWith("UTF-16", StringComparison.OrdinalIgnoreCase);
                // 将初次建库和增量迁移放到同一持久化事务，避免每张表都要求磁盘同步。
                Tx(() =>
                   {
                       Q("CREATE TABLE IF NOT EXISTS src(hash TEXT PRIMARY KEY,png BLOB NOT NULL)");
                       Q("CREATE TABLE IF NOT EXISTS shot(id INTEGER PRIMARY KEY AUTOINCREMENT,t INTEGER,hash TEXT " +
                         "REFERENCES " +
                         "src(hash),w INTEGER,h INTEGER,title TEXT,fav INTEGER DEFAULT 0,scene TEXT,thumb BLOB,ocr TEXT " +
                         "DEFAULT " +
                         "'',alarm INTEGER DEFAULT 0)");
                       Q("CREATE INDEX IF NOT EXISTS stamp ON shot(t DESC,id DESC)");
                       Q("CREATE INDEX IF NOT EXISTS source ON shot(hash)");
                       Q("CREATE TABLE IF NOT EXISTS stats(day TEXT,hour INTEGER,n INTEGER,px INTEGER,words INTEGER,pins " +
                         "INTEGER,squares INTEGER,tiny INTEGER,PRIMARY KEY(day,hour))");
                       Q("CREATE TABLE IF NOT EXISTS savings(day TEXT PRIMARY KEY,bytes INTEGER NOT NULL)");
                       Q("CREATE TABLE IF NOT EXISTS badge_start(year TEXT PRIMARY KEY,totals TEXT NOT NULL)");
                       Q("CREATE TABLE IF NOT EXISTS pack(hash TEXT PRIMARY KEY REFERENCES src(hash) ON DELETE " +
                         "CASCADE,saved " +
                         "INTEGER NOT NULL)");
                       Q("CREATE TABLE IF NOT EXISTS pins(id INTEGER PRIMARY KEY,x INTEGER,y INTEGER,w INTEGER,opacity " +
                         "INTEGER,png BLOB)");
                       // 增量升级已有贴图表。保留旧行、旧列名与源图；迁移失败由事务统一回滚。
                       var fields = Q("PRAGMA table_info(pins)").Select(r => r[1].ToString()).ToList();
                       foreach (var key in new[] { "material", "locked", "openwidth", "ontop" })
                           if (!fields.Contains(key))
                               Q("ALTER TABLE pins ADD COLUMN " + key + " INTEGER NOT NULL DEFAULT " +
                                 (key == "ontop" ? 1 : 0));
                   });
            }
            catch
            {
                Dispose();
                throw;
            }
        }
        // 检查 SQLite 状态，失败抛出连接错误，不记录内容。
        void Check(int rc)
        {
            if (rc != 0)
                throw new IOException(handle == IntPtr.Zero ? "无法打开图库"
                                                            : Marshal.PtrToStringUni(sqlite3_errmsg16(handle)));
        }
        // 执行参数化查询或写入，返回已复制的行。仅由界面线程调用。
        public List<object[]> Q(string sql, params object[] args)
        {
            Check(sqlite3_prepare16_v2(handle, sql, -1, out var s, IntPtr.Zero));
            var rows = new List<object[]>();
            try
            {
                for (int i = 0; i < args.Length; i++)
                {
                    object v = args[i];
                    if (v == null)
                        continue;
                    if (v is string str)
                        Check(sqlite3_bind_text16(s, i + 1, str, -1, new IntPtr(-1)));
                    else if (v is byte[] bytes)
                        Check(sqlite3_bind_blob(s, i + 1, bytes, bytes.Length, new IntPtr(-1)));
                    else
                        Check(sqlite3_bind_int64(s, i + 1, Convert.ToInt64(v)));
                }
                int rc;
                while ((rc = sqlite3_step(s)) == 100)
                {
                    var row = new object[sqlite3_column_count(s)];
                    for (int i = 0; i < row.Length; i++)
                    {
                        switch (sqlite3_column_type(s, i))
                        {
                        case 1:
                            row[i] = sqlite3_column_int64(s, i);
                            break;
                        case 3:
                            row[i] = Marshal.PtrToStringUni(sqlite3_column_text16(s, i));
                            break;
                        case 4:
                            var a = new byte[sqlite3_column_bytes(s, i)];
                            Marshal.Copy(sqlite3_column_blob(s, i), a, 0, a.Length);
                            row[i] = a;
                            break;
                        }
                    }
                    rows.Add(row);
                }
                if (rc != 101)
                    Check(rc);
                return rows;
            }
            finally
            {
                sqlite3_finalize(s);
            }
        }
        // 返回单个整型查询值，空结果按零处理。
        public long N(string sql, params object[] args) => Convert.ToInt64(Q(sql, args).FirstOrDefault()?[0]);
        // 将多个写操作作为一次事务提交，异常时回滚全部变更。
        public void Tx(Action action)
        {
            Q("BEGIN IMMEDIATE");
            try
            {
                action();
                Q("COMMIT");
            }
            catch
            {
                Q("ROLLBACK");
                throw;
            }
        }
        // 释放连接，无输入或返回，允许重复关闭。
        public void Dispose()
        {
            if (handle != IntPtr.Zero)
                sqlite3_close_v2(handle);
            handle = IntPtr.Zero;
        }
    }
    // 计算尺寸和原始 BGRA 的联合摘要，作为查找键，不作为相等性的唯一判断。
    static string Digest(Bmp b)
    {
        using var alg = SHA256.Create();
        var size = BitConverter.GetBytes(b.PixelWidth).Concat(BitConverter.GetBytes(b.PixelHeight)).ToArray();
        alg.TransformBlock(size, 0, size.Length, size, 0);
        var bytes = Raw(b);
        alg.TransformFinalBlock(bytes, 0, bytes.Length);
        return BitConverter.ToString(alg.Hash).Replace("-", "");
    }
    // 从合成结果生成受限尺寸缩略图，不改原工程。
    static byte[] Thumb(Bmp image) => Encode(Resize(image,
                                                    Math.Min(1, 360.0 / Math.Max(image.PixelWidth, image.PixelHeight))),
                                             "jpg", 83);
    // 仅在确认输出后保存截图，返回新记录编号。无痕及禁用历史时立即跳过。
    static long Archive(Doc doc, Bmp result, bool priv)
    {
        if (priv || !cfg.History)
            return 0;
        var src = doc.Base;
        var hash = Digest(src);
        var old = db.Q("SELECT png FROM src WHERE hash=?", hash);
        if (old.Count > 0 && !Raw(Decode((byte[])old[0][0])).SequenceEqual(Raw(src)))
            hash += Guid.NewGuid().ToString("N");
        byte[] png = null;
        if (old.Count == 0 || hash.Length > 64)
        {
            png = Png(src, 3);
            if (!Raw(Decode(png)).SequenceEqual(Raw(src)))
                throw new InvalidDataException("原图校验不一致，已停止写入。");
        }
        var preview = Thumb(result);
        string scene = doc.State();
        long bytes = EnsureArchiveRoom(hash, png, preview.Length, scene);
        long id = 0, now = DateTime.UtcNow.Ticks;
        bool fits = false;
        db.Tx(() =>
              {
                  fits = usage?.Fits(bytes, now) == true;
                  if (png != null)
                      db.Q("INSERT INTO src VALUES(?,?)", hash, png);
                  db.Q("INSERT INTO shot(t,hash,w,h,title,scene,thumb) VALUES(?,?,?,?,?,?,?)", now, hash, result.PixelWidth,
                       result.PixelHeight, FileTitle(), scene, preview);
                  id = db.N("SELECT last_insert_rowid()");
              });
        if (fits)
            usage.Added(bytes, now);
        else
            Prune();
        if (db.N("SELECT COUNT(*) FROM shot WHERE id=?", id) == 0)
            Dialog("已完成输出。所选历史容量上限不足以保留此图，可在设置中提高容量。");
        return id;
    }
    // 用编号取回完整工程，校验源像素，避免恢复不完整的图。
    static Doc ReadDoc(long id)
    {
        var row = db.Q("SELECT scene,png,src.hash FROM shot JOIN src ON src.hash=shot.hash WHERE id=?", id).Single();
        Bmp b = Decode((byte[])row[1]);
        if (!((string)row[2]).StartsWith(Digest(b)))
            throw new InvalidDataException("历史图片校验失败。");
        return Doc.Open(b, (string)row[0]);
    }
    // 预演自动清理，返回最旧优先序列和可释放的独占字节；收藏和编辑中记录始终保留。
    static (List<long> ids, long bytes) Plan(Config c, bool all = false)
    {
        var rows = db.Q("SELECT id,t,shot.hash,fav,length(png),coalesce(length(thumb),0)+length(cast(scene as blob)) FROM " +
                        "shot JOIN src ON src.hash=shot.hash ORDER BY t,id");
        var excluded =
            new HashSet<string>(rows.Where(r => (long)r[3] != 0 || leases.Contains((long)r[0])).Select(r => (string)r[2]));
        var normal = rows.Where(r => (long)r[3] == 0 && !leases.Contains((long)r[0])).ToList();
        var refs = normal.GroupBy(r => (string)r[2]).ToDictionary(g => g.Key, g => g.Count());
        long total = normal.Sum(r => (long)r[5]) +
                     normal.Where(r => !excluded.Contains((string)r[2])).GroupBy(r => r[2]).Sum(g => (long)g.First()[4]);
        long freed = 0, cut = c.Hours == 0 ? 0 : DateTime.UtcNow.AddHours(-c.Hours).Ticks;
        var ids = new List<long>();
        foreach (var r in normal)
        {
            if (!all && (long)r[1] >= cut && (c.Limit == 0 || normal.Count - ids.Count <= c.Limit) &&
                (c.Megabytes == 0 || total - freed <= c.Megabytes * 1048576L))
                break;
            ids.Add((long)r[0]);
            freed += (long)r[5];
            var key = (string)r[2];
            if (--refs[key] == 0 && !excluded.Contains(key))
                freed += (long)r[4];
        }
        if (!all && ids.Count == 0 && leases.Count == 0)
            usage = new ArchiveUsage(normal.Count, total, normal.Count == 0 ? long.MaxValue : (long)normal[0][1]);
        return (ids, freed);
    }
    // 删除指定记录并只回收已无任何引用的底图，编辑中的记录暂缓。
    static void Remove(IEnumerable<long> ids)
    {
        var list = ids.Where(i => !leases.Contains(i)).ToArray();
        if (list.Length == 0)
            return;
        db.Tx(() =>
              {
                  foreach (long id in list)
                  {
                      db.Q("DELETE FROM shot WHERE id=?", id);
                      thumbnails.Forget(id);
                      recall.Forget(id);
                  }
                  db.Q("DELETE FROM src WHERE NOT EXISTS(SELECT 1 FROM shot WHERE shot.hash=src.hash)");
              });
    }
    // 按当前保留策略执行检查。all 仅在用户明确要求清空普通记录时启用。
    static void Prune(bool all = false)
    {
        if (db != null)
            Remove(Plan(cfg, all).ids);
    }
    static bool packing;
    static bool warned;
    // 独立源占用计入一次。电池模式和前台截图期间暂停后台整理。
    static async void IdlePack()
    {
        if (packing || migrating || capture != null || preparing || memory || !cfg.History || cfg.Optimize == "极速" ||
            F.SystemInformation.PowerStatus.PowerLineStatus == F.PowerLineStatus.Offline)
            return;
        long size =
            db.N("SELECT sum(length(png)) FROM src WHERE NOT EXISTS(SELECT 1 FROM shot WHERE shot.hash=src.hash AND fav=1)");
        size += db.N("SELECT sum(coalesce(length(thumb),0)+length(cast(scene as blob))) FROM shot WHERE fav=0");
        double fraction = cfg.Megabytes > 0 ? size / (cfg.Megabytes * 1048576.0) : 0;
        if (fraction < .9)
            warned = false;
        if (fraction >= .95 && !warned)
        {
            warned = true;
            Notify("普通历史即将达到容量上限，可在设置中调整。", false);
        }
        var batch = IdleBatch(fraction, cfg.Optimize);
        if (batch > 0)
            await Compact(true, batch);
    }
    // 重新编码各独立源，只有更小且原始字节完全一致的结果可以替换。
    static async Task<long> Compact(bool idle = false, int batch = 8)
    {
        if (packing || migrating)
            return 0;
        packing = true;
        try
        {
            string year = DateTime.Now.ToString("yyyy", CultureInfo.InvariantCulture);
            long saved = 0;
            var candidates =
                idle ? db.Q("SELECT src.hash FROM src JOIN shot ON shot.hash=src.hash LEFT JOIN pack ON pack.hash=src.hash " +
                                "WHERE pack.hash IS NULL GROUP BY src.hash HAVING MAX(shot.t)<? ORDER BY MAX(shot.t) LIMIT ?",
                            DateTime.UtcNow.AddDays(cfg.Optimize == "极致" ? -1 : -7).Ticks, batch)
                     : db.Q("SELECT hash FROM src");
            foreach (var r in candidates)
            {
                if (exiting || idle && (capture != null || preparing ||
                                        F.SystemInformation.PowerStatus.PowerLineStatus == F.PowerLineStatus.Offline))
                    break;
                var old = db.Q("SELECT png FROM src WHERE hash=?", r[0]);
                if (old.Count == 0)
                    continue;
                var data = (byte[])old[0][0];
                var smaller = await Task.Run(() =>
                                             {
                                                 var b = Decode(data);
                                                 var png = Png(b, 9);
                                                 var web = Encode(b, "webp");
                                                 var best = png.Length < web.Length ? png : web;
                                                 return best.Length < data.Length && Raw(Decode(best)).SequenceEqual(Raw(b))
                                                            ? best
                                                            : null;
                                             });
                if (exiting)
                    break;
                var before = smaller != null ? BeforeBadge(year) : null;
                db.Tx(() =>
                      {
                          if (db.N("SELECT length(png) FROM src WHERE hash=?", r[0]) != data.Length)
                              return;
                          long delta = smaller == null ? 0 : data.Length - smaller.Length;
                          if (smaller != null)
                              db.Q("UPDATE src SET png=? WHERE hash=?", smaller, r[0]);
                          db.Q("INSERT OR IGNORE INTO pack VALUES(?,0)", r[0]);
                          db.Q("UPDATE pack SET saved=saved+? WHERE hash=?", delta, r[0]);
                          RecordSavings(delta);
                          saved += delta;
                      });
                if (!idle)
                    ShowBadge(Earned(year, before));
            }
            if (!idle && !exiting)
                db.Q("VACUUM");
            if (!idle && !exiting && candidates.Count > 0)
                petReact?.Invoke("压缩");
            return saved;
        }
        finally
        {
            packing = false;
        }
    }
}
