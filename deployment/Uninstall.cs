// 仅嵌入 NSIS 卸载器，按用户选择清理数据库内的四个分类，不接收 SQL 或普通文件路径。
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

static class Uninstall
{
    // 系统 SQLite 按 UTF-16 路径打开文件，写出连接，调用者负责关闭。
    [DllImport("winsqlite3.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int sqlite3_open16(string file, out IntPtr connection);
    // 输入连接和固定 ASCII SQL，不接收回调和外部参数，返回数据库状态。
    [DllImport("winsqlite3.dll", CharSet = CharSet.Ansi, ExactSpelling = true)]
    static extern int sqlite3_exec(IntPtr connection, string sql, IntPtr callback, IntPtr context, IntPtr error);
    // 关闭已有连接并释放未提交的事务，返回状态。
    [DllImport("winsqlite3.dll")]
    static extern int sqlite3_close_v2(IntPtr connection);
    // 只操作普通文件，拒绝目录和重解析点，任何意外情况中止而非遍历。
    static void Regular(string path)
    {
        if (Directory.Exists(path) || (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0))
            throw new IOException(path);
    }
    // 清除由应用生成的随机暂存文件。无通配删除、不递归、不碰备份包或旁置文件。
    static void ClearCache(string root)
    {
        foreach (string name in Directory.EnumerateFiles(root))
        {
            if (!Regex.IsMatch(Path.GetFileName(name), @"\A(?:(?:export|import|before)-[0-9a-f]{32}\.(?:db|json)|(?:" +
                                                       @"settings\.json|transfer\.pending)\.[0-9a-f]{32}\.part)\z"))
                continue;
            Regular(name);
            File.Delete(name);
        }
    }
    // 接收按顺序排列的四个开关，分别对应历史、恢复、统计、缓存。事务失败返回非零并保留待重试程序。
    static int Main(string[] args)
    {
        try
        {
#if TESTROOT
            if (args.Length != 2)
                return 1;
            string root = Path.GetFullPath(args[1]);
            if (!Regex.IsMatch(root, @"\\\.build\\test-[a-f0-9]{32}\\data$") ||
                !File.Exists(Path.Combine(root, "isolated.flag")))
                return 2;
#else
            if (args.Length != 1)
                return 1;
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "px-snip");
#endif
            if (!Regex.IsMatch(args[0], @"\A[01]{4}\z"))
                return 3;
            if (!Directory.Exists(root))
                return 0;
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
                return 4;
            // 迁移中断后必须先由应用恢复，不能将待恢复数据库作为缓存处理。
            if (File.Exists(Path.Combine(root, "transfer.pending")) || File.Exists(Path.Combine(root, "transfer.committed")))
                return 5;
            var mask = args[0];
            if (mask[3] == '1')
                ClearCache(root);
            string file = Path.Combine(root, "library.db");
            foreach (string suffix in new[] { "", "-wal", "-shm", "-journal" })
                Regular(file + suffix);
            if (mask == "1111")
            {
                foreach (string suffix in new[] { "-wal", "-shm", "-journal", "" })
                    File.Delete(file + suffix);
                return 0;
            }
            if (mask == "0000" || !File.Exists(file))
                return 0;
            var sql = new List<string> { "PRAGMA temp_store=MEMORY", "PRAGMA secure_delete=ON", "PRAGMA foreign_keys=ON",
                                         "BEGIN IMMEDIATE" };
            if (mask[0] == '1')
            {
                sql.Add("DELETE FROM shot");
                sql.Add("DELETE FROM pack");
                sql.Add("DELETE FROM src");
            }
            else if (mask[3] == '1')
                sql.Add("UPDATE shot SET thumb=NULL");
            if (mask[1] == '1')
                sql.Add("DELETE FROM pins");
            if (mask[2] == '1')
            {
                sql.Add("CREATE TABLE IF NOT EXISTS savings(day TEXT PRIMARY KEY,bytes INTEGER NOT NULL)");
                sql.Add("DELETE FROM stats");
                sql.Add("DELETE FROM savings");
                sql.Add("DROP TABLE IF EXISTS badge_start");
            }
            IntPtr db = IntPtr.Zero;
            try
            {
                if (sqlite3_open16(file, out db) != 0)
                    return 6;
                // 不执行非产品定义的触发器，异常结构交由应用修复。
                sql.Insert(4, "CREATE TEMP TABLE schema_check(valid INTEGER CHECK(valid=0))");
                sql.Insert(5, "INSERT INTO schema_check SELECT count(*) FROM sqlite_master WHERE type IN ('trigger','view')");
                sql.Add("COMMIT");
                return sqlite3_exec(db, string.Join(";", sql) + ";", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) == 0 ? 0 : 7;
            }
            finally
            {
                if (db != IntPtr.Zero)
                    sqlite3_close_v2(db);
            }
        }
        catch
        {
            return 8;
        }
    }
}