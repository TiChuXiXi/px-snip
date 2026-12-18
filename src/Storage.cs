// 本机存储的预检与分类统计。容量按真实编码字节统计，查看时不会解码底图。
static partial class Px
{
    static string storagePause = "";
    // 读取受管目录所在卷的可用字节，失败时后续 SQLite 操作仍会返回真实错误。
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool GetDiskFreeSpaceEx(string path, out ulong available, IntPtr total, IntPtr free);
    // 一张图超限时在修改数据库前停止，避免自动清理同时删除旧内容和新图。
    static string NoSpace(long exclusive, long writes, long limit, ulong? available)
    {
        if (limit > 0 && exclusive > limit)
            return L("单张截图超过历史容量上限，请调整存储设置。", "This capture exceeds the history limit. Adjust Storage.");
        if (available.HasValue && available.Value < (ulong)(Math.Max(0, writes) * 2 + 4 * 1048576L))
            return L("数据盘空间不足，已暂停新增历史。释放空间后会自动重试。", "History paused. Free disk space to resume.");
        return "";
    }
    // 重复图只预留新记录写入开销。收藏引用的底图不计普通配额，物理写入仍须留出日志空间。返回真实新增的归档字节数。
    static long EnsureArchiveRoom(string hash, byte[] png, int thumbs, string scene)
    {
        long meta = thumbs + db.TextBytes(scene);
        long owned =
            png?.Length ??
            db.N("SELECT length(png) FROM src WHERE hash=? AND NOT EXISTS(SELECT 1 FROM shot WHERE hash=? AND fav<>0)", hash,
                 hash);
        ulong? available = null;
        if (!memory && GetDiskFreeSpaceEx(Root, out ulong bytes, IntPtr.Zero, IntPtr.Zero))
            available = bytes;
        storagePause = NoSpace(owned + meta, (png?.Length ?? 0) + meta, cfg.Megabytes * 1048576L, available);
        if (storagePause.Length > 0)
            throw new IOException(storagePause);
        return meta + (png?.Length ?? 0);
    }
    // 只列出应用目录内已中断的暂存文件。进行中或等待恢复的迁移保留所有现场。
    static IEnumerable<FileInfo> TemporaryFiles()
    {
        if (memory || migrating || !Directory.Exists(Root) || File.Exists(TransferMarker) || File.Exists(CommitMarker))
            yield break;
        var dir = new DirectoryInfo(Root);
        if ((dir.Attributes & FileAttributes.ReparsePoint) != 0)
            yield break;
        foreach (var file in dir.EnumerateFiles())
        {
            if ((file.Attributes & FileAttributes.ReparsePoint) != 0)
                continue;
            if (!System.Text.RegularExpressions.Regex.IsMatch(
                    file.Name, @"\A(?:(?:import|export)-[0-9a-f]{32}\.db|before-[0-9a-f]{32}\.json|(?:settings\.json|" +
                               @"transfer\.pending)\.[0-9a-f]{32}\.part)\z"))
                continue;
            if (file.LastWriteTimeUtc < DateTime.UtcNow.AddMinutes(-5))
                yield return file;
        }
    }
    // 只统计已安装的产品语言包，不管理用户自行放入的其他模型。
    static long ModelSize()
    {
        if (memory || !Directory.Exists(ModelRoot) || (File.GetAttributes(ModelRoot) & FileAttributes.ReparsePoint) != 0)
            return 0;
        return Models.Keys.Select(k => new FileInfo(Path.Combine(ModelRoot, k + ".traineddata")))
            .Where(f => f.Exists && (f.Attributes & FileAttributes.ReparsePoint) == 0)
            .Sum(f => f.Length);
    }

    // 上一次完整清理得到的精确用量，仅在数据库连接、提交计数、外部写入版本都不变时复用。
    sealed class ArchiveUsage
    {
        readonly Db owner;
        long changes, version, oldest, total;
        int count;
        // 输入普通记录的数量、独占字节与最早完成时刻，只记数字，不持有用户像素或正文。
        public ArchiveUsage(int count, long total, long oldest)
        {
            owner = db;
            this.count = count;
            this.total = total;
            this.oldest = oldest;
            Stamp();
        }
        // 每次完成确认后保存版本。其他连接写入或本进程改变收藏、缓存、清理等均使快照失效。
        void Stamp()
        {
            changes = owner.N("SELECT total_changes()");
            version = owner.N("PRAGMA data_version");
        }
        // 新记录在立即事务内检查。超限、需要按期删除或存在编辑保护时回到完整清理算法。
        public bool Fits(long bytes, long now)
        {
            if (leases.Count > 0 || owner != db || changes != owner.N("SELECT total_changes()") ||
                version != owner.N("PRAGMA data_version"))
                return false;
            return (cfg.Limit == 0 || count < cfg.Limit) &&
                   (cfg.Megabytes == 0 || total + bytes <= cfg.Megabytes * 1048576L) &&
                   (cfg.Hours == 0 || oldest >= now - TimeSpan.FromHours(cfg.Hours).Ticks);
        }
        // 仅在事务成功后使用。立即事务持有写锁，因此外部提交的版本不会被当前追加覆盖。
        public void Added(long bytes, long now)
        {
            oldest = Math.Min(oldest, now);
            total += bytes;
            count++;
            changes = owner.N("SELECT total_changes()");
        }
    }
    static ArchiveUsage usage;
    // 按配额压力选择空闲整理批量。低压力下仅极致模式会常规整理，高压力先处理冷数据。
    static int IdleBatch(double ratio, string level) => level == "极速"                  ? 0
                                                        : ratio >= .95                   ? 32
                                                        : ratio >= .85                   ? 16
                                                        : ratio >= .5 || level == "极致" ? 8
                                                                                         : 0;
}
