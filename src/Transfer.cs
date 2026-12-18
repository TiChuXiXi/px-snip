// 数据迁移的两阶段提交。标记仅存 GUID，恢复逻辑不接受外部文件路径。
static partial class Px
{
    static string TransferMarker => Path.Combine(Root, "transfer.pending");
    static string CommitMarker => Path.Combine(Root, "transfer.committed");
    static bool migrating;
    // 由已验证的 GUID 产生同目录的上一版文件名，不接受用户选中的路径。
    static string Previous(Guid token, string ext) => Path.Combine(Root, "before-" + token.ToString("N") + ext);
    // 只处理本应用写入的固定标记，拒绝目录链接和格式异常，返回此次操作编号。
    static Guid TransferId(string marker)
    {
        var info = new FileInfo(marker);
        if (info.Length != 32 || (info.Attributes & FileAttributes.ReparsePoint) != 0 ||
            !Guid.TryParseExact(File.ReadAllText(marker), "N", out var id))
            throw new IOException(
                L("迁移标记损坏，请保留数据目录。", "Transfer marker is damaged. Preserve the data folder."));
        return id;
    }
    // 重启或正常提交后按标记恢复。未提交时先恢复数据库、再恢复配置，重复中断也能重入。
    static void RecoverTransfer()
    {
        string live = Path.Combine(Root, "library.db");
        if (File.Exists(TransferMarker))
        {
            var id = TransferId(TransferMarker);
            string data = Previous(id, ".db"), pref = Previous(id, ".json");
            if (!File.Exists(pref) || new FileInfo(pref).Length > 2000000 ||
                (File.GetAttributes(pref) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException(L("找不到有效的迁移前配置。", "Previous settings missing during recovery."));
            var saved = File.ReadAllBytes(pref);
            ParseConfig(Encoding.UTF8.GetString(saved));
            if (File.Exists(data))
            {
                if ((File.GetAttributes(data) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException(data);
                if (File.Exists(live))
                    File.Replace(data, live, null);
                else
                    File.Move(data, live);
            }
            Atomic(ConfigPath, saved, true);
            File.Delete(TransferMarker);
            File.Delete(pref);
        }
        // committed 是提交点，之后只做清理，不能回退已经生效的操作。
        if (File.Exists(CommitMarker))
        {
            var id = TransferId(CommitMarker);
            File.Delete(Previous(id, ".db"));
            File.Delete(Previous(id, ".json"));
            File.Delete(CommitMarker);
        }
    }
    // 调用前已验证数据库及用户同意，stage 属于程序根下。失败则将两个文件都恢复至提交前状态。
    static void InstallTransfer(string stage, Config replacement)
    {
        string live = Path.Combine(Root, "library.db");
        var before = cfg;
        var token = Guid.NewGuid();
        if (File.Exists(TransferMarker) || File.Exists(CommitMarker))
            throw new IOException(L("请先重新启动完成上次迁移。", "Restart to complete the previous transfer."));
        var snapshot = Encoding.UTF8.GetBytes(Json().Serialize(before));
        if (snapshot.Length > 2000000)
            throw new IOException(L("设置过大，无法安全迁移。", "Settings are too large to migrate."));
        Atomic(Previous(token, ".json"), snapshot);
        Atomic(TransferMarker, Encoding.ASCII.GetBytes(token.ToString("N")));
        db.Dispose();
        try
        {
#if CHECKS
            TransferCheckpoint?.Invoke("prepare");
#endif
            File.Replace(stage, live, Previous(token, ".db"));
#if CHECKS
            TransferCheckpoint?.Invoke("database");
#endif
            db = new Db(live);
            cfg = replacement;
            SaveCfg();
#if CHECKS
            TransferCheckpoint?.Invoke("settings");
#endif
            File.Move(TransferMarker, CommitMarker);
        }
        catch
        {
            db?.Dispose();
            cfg = before;
            RecoverTransfer();
            db = new Db(live);
            throw;
        }
#if CHECKS
        TransferCheckpoint?.Invoke("commit");
#endif
        // 导入前的缩略图和时间浏览缓存可能复用相同的记录号，必须一并释放。
        thumbnails.Clear();
        recall.Clear();
        leases.Clear();
        try
        {
            RecoverTransfer();
        }
        catch (IOException)
        {
            Notify(L("迁入成功，重启后再次清理临时文件。", "Import complete. Temporary files will be cleaned on restart."),
                   false);
        }
    }
#if CHECKS
    // 仅测试构建可在磁盘交换的各个边界强制结束隔离子进程。
    static Action<string> TransferCheckpoint;
#endif
}