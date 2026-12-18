// 这份年鉴只汇总得到同意之后的操作，不保存输入、文本、图片或路径。
static partial class Px
{
    // 在原压缩事务内记录已经验证的字节差，后台整理不会额外增加活跃日。
    static void RecordSavings(long bytes)
    {
        if (bytes <= 0 || !cfg.Stats || cfg.Mode == "极简")
            return;
        string day = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        db.Q("INSERT OR IGNORE INTO savings(day,bytes) VALUES(?,0)", day);
        db.Q("UPDATE savings SET bytes=bytes+? WHERE day=?", bytes, day);
    }
    // 只清空本机统计相关表，不更改实际压缩率、历史和收藏。
    static void ClearStats()
    {
        db.Tx(() =>
              {
                  db.Q("DELETE FROM stats");
                  db.Q("DELETE FROM savings");
                  db.Q("DELETE FROM badge_start");
              });
    }
    // 按本机小时合并一整年截图数，返回完整的 24 个时段，空时段补 0。
    static long[] HoursOf(int year)
    {
        var hours = new long[24];
        foreach (var row in db.Q("SELECT hour,sum(n) FROM stats WHERE substr(day,1,4)=? GROUP BY hour",
                                 year.ToString("D4", CultureInfo.InvariantCulture)))
        {
            long h = (long)row[0];
            if (h >= 0 && h < 24)
                hours[h] = (long)row[1];
        }
        return hours;
    }
    // 用可键盘访问的 24 根柱展示时段分布，每格拥有可读的时刻和原始次数。
    static Border DayChart(int year, long amount)
    {
        var hours = HoursOf(year);
        long max = hours.Max();
        int peak = Array.IndexOf(hours, max);
        var columns = new System.Windows.Controls.Primitives.UniformGrid { Columns = 24 };
        for (int h = 0; h < 24; h++)
        {
            var bar = Box(null, hours[h] == 0 ? Soft : hours[h] == max ? Accent : Dark ? "#A695E5" : "#A498E0", 4, 0, "");
            bar.Height = max == 0 ? 3 : Math.Max(3, 60d * hours[h] / max);
            bar.VerticalAlignment = VerticalAlignment.Bottom;
            var label = Txt(h % 3 == 0 ? h.ToString("D2") : "", 11, Muted);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            var tip = $"{h:D2}:00 – {h:D2}:59   ·   " + T("截图") + " " + hours[h];
            var segment = Layer(bar);
            segment.Height = 60;
            segment.Focusable = true;
            segment.ToolTip = tip;
            System.Windows.Automation.AutomationProperties.SetName(segment, tip);
            columns.Children.Add(Pad(Stack(false, segment, Pad(label, 0, 4)), 2, 0, 2));
        }
        var subtitle = Txt(
            max > 0 ? L($"最常截图的时段是 {peak:D2} 时，共 {max:N0} 张", $"Busiest hour {peak:D2}:00 · {max:N0} captures")
                    : L("按小时统计截图", "Captures by hour"),
            13, Muted);
        var saved = Txt(L("无损整理节省 ", "Lossless savings ") + SizeOf(amount), 13, Accent, true);
        saved.ToolTip = L("仅累计开启统计期间实际替换的底图字节差。与当前可回收空间分开计算。",
                          "Total bytes saved during enabled periods. Current reclaimable space is measured separately.");
        return Box(Stack(false, Pair(subtitle, saved), Pad(columns, 0, 10)), Paper, 13, 15);
    }

    static readonly long[] BadgeTargets = { 1, 100, 10000, 1, 1, 20, 100000, 1, 1073741824L };
    static readonly int[] BadgeSource = { 0, 0, 0, 4, 5, 3, 2, 6, 7 };
    // 每次构造当前语言下的称号；成员次序对应 BadgeTargets。
    static string[] BadgeNames() => new[] { "初次相遇", "百次定格", "万张收藏家",
                                            "方方正正", "一个像素", "贴图墙",
                                            "读字达人", "凌晨三点", L("节省 1 GiB", "Saved 1 GiB") };
    // 按指定年份汇总达到徽章条件的原始数字。没有当年记录时 SQLite 的空值按零处理。
    static long[] AnnualTotals(string year)
    {
        var data = db.Q("SELECT sum(n),sum(px),sum(words),sum(pins),sum(squares),sum(tiny),sum(case when hour=3 then n " +
                        "else 0 end)," +
                            "(SELECT sum(bytes) FROM savings WHERE substr(day,1,4)=?) FROM stats WHERE substr(day,1,4)=?",
                        year, year)
                       .Single();
        return data.Select(value => Convert.ToInt64(value)).ToArray();
    }
    // 记录各年份当前汇总作为新的成就起点。保留统计、截图、用户开关，所有更改一同提交。
    static void ResetBadges()
    {
        db.Tx(() =>
              {
                  db.Q("DELETE FROM badge_start");
                  foreach (var row in db.Q("SELECT substr(day,1,4) FROM stats UNION SELECT substr(day,1,4) FROM savings"))
                  {
                      string y = (string)row[0];
                      string saved = string.Join(",", AnnualTotals(y).Select(v => v.ToString(CultureInfo.InvariantCulture)));
                      db.Q("INSERT INTO badge_start(year,totals) VALUES(?,?)", y, saved);
                  }
              });
    }
    // 以指定年份的累计值和重置起点生成九枚勋章的当前进度。无效的旧版起点不影响应用启动。
    static long[] BadgeCounts(string year, long[] totals = null)
    {
        totals ??= AnnualTotals(year);
        var raw = (db.Q("SELECT totals FROM badge_start WHERE year=?", year).FirstOrDefault()?[0] as string ?? "").Split(',');
        var baseline = new long[8];
        if (raw.Length == 8)
            for (int i = 0; i < 8; i++)
                if (long.TryParse(raw[i], NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= 0)
                    baseline[i] = n;
        return BadgeSource.Select(i => Math.Max(0, totals[i] - baseline[i])).ToArray();
    }
    // 只为开启提醒的普通操作采集起始进度；用户关闭统计、隐藏成就或启用极简时均不查询。
    static long[] BeforeBadge(string year) => cfg.Stats && cfg.ShowBadges && cfg.BadgeAlerts && cfg.Mode != "极简"
                                                  ? BadgeCounts(year)
                                                  : null;
    // 对照本次前后进度，只返回首次达到条件的项目。不得跨日期异步重放提醒。
    static string Earned(string year, long[] before)
    {
        if (before == null)
            return "";
        var after = BeforeBadge(year);
        if (after == null)
            return "";
        var found = BadgeNames()
                        .Where((s, i) => before[i] < BadgeTargets[i] && after[i] >= BadgeTargets[i])
                        .Select(s => T(s))
                        .ToList();
        return found.Count == 0 ? "" : L("新成就 · ", "Achievement · ") + string.Join(" · ", found);
    }
    // 普通贴图与取字单独显示无声提示。未开启提醒时不创建新窗口。
    static void ShowBadge(string title)
    {
        if (title.Length > 0 && !exiting && !preparing && capture == null)
            Notify(title, false);
    }
}
