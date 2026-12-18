// 在两种发行方式之间迁移图库和配置，始终先验证再替换，保留迁入前备份。
static partial class Px
{
    // 以 SQLite 一致性快照打包图库，返回备份字节。临时数据库仅在当前受管根创建。
    static byte[] BackupData()
    {
        string stage = Path.Combine(Root, "export-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            db.Q("VACUUM INTO ?", stage);
            using var stream = new MemoryStream();
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
            {
                zip.CreateEntryFromFile(stage, "library.db", CompressionLevel.Fastest);
                using var w = new StreamWriter(zip.CreateEntry("settings.json").Open());
                w.Write(Json().Serialize(cfg));
            }
            return stream.ToArray();
        }
        finally
        {
            if (File.Exists(stage))
                File.Delete(stage);
        }
    }
    // 用户显式选择存放位置。备份含未脱敏原图，只提示一次。
    static void Backup()
    {
        if (memory || !Ask("备份包括原图、编辑图层、收藏、索引、统计和已保存的贴图。请妥善保管。继续吗？"))
            return;
        var path = ChoosePath("本地迁移包", "pxbackup", "px-snip-" + DateTime.Now.ToString("yyyyMMdd"));
        if (path == null)
            return;
        Atomic(path, BackupData());
        Notify("迁移包已保存");
    }
    // 导入由本应用导出的档案，验证所有引用和像素后提交。强制关闭导入配置的自动保存与启动恢复。
    static void Migrate()
    {
        if (memory)
            return;
        if (migrating || packing || app.Windows.OfType<Editor>().Any() || pins.Any() || capture != null)
        {
            Dialog("请等待整理结束，并先关闭编辑器和贴图。");
            return;
        }
        var dlg = new OpenFileDialog { Filter = T("本地迁移包|*.pxbackup"), RestoreDirectory = true };
        if (dlg.ShowDialog() != true)
            return;
        string stage = Path.Combine(Root, "import-" + Guid.NewGuid().ToString("N") + ".db");
        migrating = true;
        try
        {
            using var zip = ZipFile.OpenRead(dlg.FileName);
            var item = zip.GetEntry("library.db");
            var json = zip.GetEntry("settings.json");
            if (item == null || json == null || json.Length > 2000000 || item.Length > 2147483647)
                throw new InvalidDataException("迁移包缺少必要文件或超过支持的大小。");
            using var reader = new StreamReader(json.Open());
            var c = ParseConfig(reader.ReadToEnd());
            c.AutoSave = false;
            c.RestorePins = false;
            c.ClearOnQuit = false;
            c.Pet = false;
            c.Stats = false;
            c.Folder = "";
            item.ExtractToFile(stage);
            long count;
            using (var incoming = new Db(stage))
            {
                if (incoming.Q("PRAGMA integrity_check").Single() [0].ToString() != "ok" ||
                    incoming.Q("PRAGMA foreign_key_check").Count > 0 ||
                    incoming.N("SELECT COUNT(*) FROM sqlite_master WHERE type IN ('trigger','view')") > 0)
                    throw new InvalidDataException("图库完整性检查失败。");
                foreach (var row in incoming.Q("SELECT hash FROM src"))
                {
                    string hash = (string)row[0];
                    var b = Decode((byte[])incoming.Q("SELECT png FROM src WHERE hash=?", hash).Single()[0]);
                    if (!hash.StartsWith(Digest(b)))
                        throw new InvalidDataException("原始像素未通过校验。");
                }
                count = incoming.N("SELECT COUNT(*) FROM shot");
            }
            if (!Ask(L(
                    $"已验证 {count} 条记录。迁入会整体替换当前图库及配置，原数据会先备份到你指定的位置。仅导入你信任的文件。",
                    $"Verified {count} captures. Replace all settings and history after backing up to your chosen location? Only import trusted files.")))
                return;
            string path = ChoosePath("迁入前备份", "pxbackup", "px-snip-before-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            if (path == null)
                return;
            Atomic(path, BackupData());
            // 文件对通过同目录提交标记发布，避免中断后一个文件新、另一个文件旧。
            InstallTransfer(stage, c);
            Register();
            TrayMenu();
            PetState();
            library?.Close();
            settings?.Close();
            home?.Refresh?.Invoke();
            closedPins.Clear();
            copiedMarks = null;
            Notify(T("已迁入 ") + count + T(" 张图片"));
        }
        finally
        {
            migrating = false;
            if (File.Exists(stage))
                File.Delete(stage);
        }
    }
}
