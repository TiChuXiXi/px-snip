// 批量输出预检和执行分离。文件创建坚持不覆盖，同一批的名字也必须互不冲突。
static partial class Px
{
    sealed class BatchEntry
    {
        public string Input, Planned, Actual, Failure;
        public bool Conflict;
    }
    // 根据输入文件、目标目录、格式和前缀生成可预览的计划，支持原名与序号模板，不写入磁盘。
    static List<BatchEntry> PlanBatch(string[] inputs, string folder, string format, string pattern)
    {
        if (!Formats.Contains(format) || pattern == null || pattern.Length > 140 ||
            pattern.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new IOException(T("请使用合法文件名前缀。"));
        string ext = format == "JPEG" ? ".jpg" : "." + format.ToLowerInvariant();
        var reserved = new HashSet<string>(inputs.Select(Path.GetFullPath), StringComparer.OrdinalIgnoreCase);
        var list = new List<BatchEntry>();
        bool template = pattern.Contains("{name}") || pattern.Contains("{n}");
        for (int i = 0; i < inputs.Length; i++)
        {
            string sequence = (i + 1).ToString("D3", CultureInfo.InvariantCulture);
            string name =
                template ? pattern.Replace("{n}", sequence).Replace("{name}", Path.GetFileNameWithoutExtension(inputs[i]))
                         : pattern + sequence;
            name = name.Trim().TrimEnd('.');
            if (name.Length == 0 || name.Length > 220 ||
                System.Text.RegularExpressions.Regex.IsMatch(name, @"(?i)^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)"))
                throw new IOException(T("请使用合法文件名前缀。"));
            int n = 1;
            string dest = Path.Combine(folder, name + ext);
            while (reserved.Contains(dest) || File.Exists(dest) || Directory.Exists(dest))
            {
                n++;
                dest = Path.Combine(folder, name + " (" + n + ")" + ext);
            }
            reserved.Add(dest);
            list.Add(new BatchEntry { Input = inputs[i], Planned = dest, Conflict = n > 1 });
        }
        return list;
    }
    // 原图由当前线程独立解码；返回加水印的冻结位图。不保留原图缓存或最近使用路径。
    static Bmp BatchImage(string input, int percent, string watermark)
    {
        var picture = LoadPic(input);
        var d = new Doc(Resize(picture, percent * .01));
        if (!string.IsNullOrWhiteSpace(watermark))
            d.Items.Add(new Mark { Kind = "水印", Text = watermark, Color = "#555066", Size = Clamp(d.W / 22d, 12, 60) });
        return d.Render();
    }
    // 按已确认的清单逐张读取、编码、原子发布。取消检查置于写入前，错误仅记录本项，返回已完成数量。
    static async Task<int> RunBatch(List<BatchEntry> jobs, string format, int percent, string mark, Func<bool> cancel,
                                    Action<int> update)
    {
        int complete = 0;
        int quality = FormatQuality(format), level = cfg.Compression;
        bool exact = FormatExact(format);
        foreach (var file in jobs)
        {
            if (cancel())
                break;
            try
            {
                var data = await Task.Run(() =>
                                          {
                                              var image = BatchImage(file.Input, percent, mark);
                                              return Encode(image, format, quality, exact, level);
                                          });
                if (cancel())
                    break;
                file.Actual = Atomic(file.Planned, data);
                complete++;
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                file.Failure = error.Message;
            }
            update(complete);
        }
        return complete;
    }
    // 使用已选目标打开批处理窗口，确认前展示目标和冲突，执行期间禁用参数修改，成功和失败分开列出。
    static Shell BatchWindow(string[] files, string dir)
    {
        var w = new Shell("批量转换", 925, 638);
        string fmt = cfg.Format;
        int scale = 100;
        var water = Input();
        water.MaxLength = 256;
        var pattern = Input("px_{n}");
        pattern.MaxLength = 140;
        var status = Txt("", 13, Muted);
        var title = Txt("", 14, Ink, true);
        var output = new ListBox { Background = Paint(Paper), BorderThickness = new Thickness(0), Foreground = Paint(Ink),
                                   FontSize = 13 };
        ScrollViewer.SetHorizontalScrollBarVisibility(output, ScrollBarVisibility.Disabled);
        var heading = Txt(dir, 12, Muted);
        heading.ToolTip = dir;
        var list = new List<BatchEntry>();
        bool busy = false, stop = false, finished = false;
        var gate = new System.Threading.SemaphoreSlim(1, 1);
        var cancel = Btn("停止", () => stop = true);
        cancel.IsEnabled = false;
        Button run = null;
        // 返回单条可读路径及状态，失败时提供完整报错工具提示。
        ListBoxItem Line(BatchEntry job)
        {
            var info = job.Failure != null  ? L("失败", "Failed")
                       : job.Actual != null ? L("完成", "Done")
                       : job.Conflict       ? L("重名", "Renamed")
                                            : L("就绪", "Ready");
            var dest = Txt(Path.GetFileName(job.Actual ?? job.Planned), 14, Ink, true);
            var label = Txt(info, 12, job.Failure != null ? (Dark ? "#FF9BAB" : "#B0193B") : job.Conflict ? Accent : Muted);
            var detail = Txt(Path.GetFileName(job.Input), 12, Muted);
            return new ListBoxItem { Padding = new Thickness(10, 7, 10, 7),
                                     HorizontalContentAlignment = HorizontalAlignment.Stretch,
                                     Content = Pair(Stack(false, dest, detail), label),
                                     ToolTip = job.Failure ?? job.Actual ?? job.Planned };
        }
        // 改名或切换格式后重新检查，不产生任何输出。
        void Plan()
        {
            if (busy)
                return;
            if (finished)
                run.Content = Txt(L("确认转换", "Convert"), 13, "White", true);
            int selected = output.SelectedIndex;
            output.Items.Clear();
            run.IsEnabled = false;
            finished = false;
            try
            {
                list = PlanBatch(files, dir, fmt, pattern.Text);
                int conflicts = list.Count(f => f.Conflict);
                title.Text =
                    L($"{files.Length} 项待转换   ·   {conflicts} 项重名", $"{files.Length} files   ·   {conflicts} renamed");
                status.Text = L("保留原件，重名自动追加序号", "Originals kept. Conflicts get a unique name.");
                foreach (var job in list)
                    output.Items.Add(Line(job));
                run.IsEnabled = list.Count > 0;
                if (list.Count > 0)
                    output.SelectedIndex = (int)Clamp(selected, 0, list.Count - 1);
            }
            catch (IOException ex)
            {
                title.Text = T(ex.Message);
                status.Text = "";
            }
        }
        var preview = new Image { Height = 152, Stretch = Stretch.Uniform };
        int pending = 0;
        var form =
            Stack(false, Txt(L("导出参数", "Output"), 18, Ink, true),
                  Pad(Pair(Txt("格式"), Choices(Formats, fmt,
                                                v =>
                                                {
                                                    fmt = v;
                                                    Plan();
                                                })),
                      0, 16),
                  Pad(Pair(Txt("缩放比例"), Choices(new[] { "25%", "50%", "75%", "100%", "125%", "150%", "200%" }, "100%",
                                                    s =>
                                                    {
                                                        scale = int.Parse(s.TrimEnd('%'));
                                                        ShowPreview();
                                                    })),
                      0, 12),
                  Pad(Txt(L("重命名规则", "Name pattern")), 0, 16, 0, 5), pattern,
                  Pad(Txt(L("{name} 原名   {n} 三位序号", "{name} original   {n} number"), 12, Muted), 0, 6),
                  Pad(Txt("平铺水印（选填）"), 0, 16, 0, 5), water);

        // 只显示最近选择的结果小样，不让旧任务覆盖用户正在看的项目。
        async void ShowPreview()
        {
            int index = output.SelectedIndex, version = ++pending;
            if (index < 0 || index >= list.Count)
            {
                preview.Source = null;
                return;
            }
            string src = list[index].Input, stamp = water.Text;
            int sampleScale = scale;
            await Task.Delay(200);
            if (version != pending || !w.IsVisible)
                return;
            try
            {
                await gate.WaitAsync();
                if (version != pending)
                {
                    gate.Release();
                    return;
                }
                try
                {
                    var thumbnail =
                        await Task.Run(() =>
                                       {
                                           var b = BatchImage(src, sampleScale, stamp);
                                           return Resize(b, Math.Min(1, 290d / Math.Max(b.PixelWidth, b.PixelHeight)));
                                       });
                    if (version == pending)
                        preview.Source = thumbnail;
                }
                finally
                {
                    gate.Release();
                }
            }
            catch (Exception err) when (err is not OutOfMemoryException)
            {
                if (version == pending)
                {
                    preview.Source = null;
                    status.Text = T(err.Message);
                }
            }
        }
        water.TextChanged += (o, e) => ShowPreview();
        output.SelectionChanged += (o, e) => ShowPreview();
        form.Children.Add(Pad(preview, 0, 16));
        // 开始前锁定当前计划；取消只停止后续输出，已完成列表仍可浏览。
        async void Execute()
        {
            if (busy || list.Count == 0)
                return;
            if (finished)
            {
                Plan();
                return;
            }
            int conflicts = list.Count(f => f.Conflict);
            if (!Ask(L($"按预览输出 {files.Length} 张，缩放 {scale}%，自动重命名 {conflicts} 项？",
                       $"Export {files.Length} images at {scale}% with {conflicts} conflicts renamed?")))
                return;
            cancel.IsEnabled = true;
            run.IsEnabled = form.IsEnabled = false;
            busy = true;
            stop = false;
            int visited = 0;
            try
            {
                int done = await RunBatch(list, fmt, scale, water.Text, () => stop,
                                          n =>
                                          {
                                              output.Items[visited] = Line(list[visited]);
                                              visited++;
                                              status.Text = L($"已处理 {visited} / {list.Count}",
                                                              "Processed " + visited + " / " + list.Count);
                                          });
                int failed = list.Count(f => f.Failure != null);
                title.Text = (stop ? L("已停止 · ", "Stopped · ") : "") +
                             L($"已完成 {done} 项，失败 {failed} 项", $"{done} complete, {failed} failed");
                status.Text = dir;
                status.ToolTip = dir;
            }
            finally
            {
                busy = false;
                cancel.IsEnabled = false;
                form.IsEnabled = true;
                finished = true;
                run.IsEnabled = true;
                run.Content = Txt(L("重新预览", "New preview"), 13, "White", true);
            }
        }
        run = Btn(L("确认转换", "Convert"), Execute, "完成", true);
        var layout = new DockPanel();
        var left = Box(Scroll(form), Paper, 14, 17);
        left.Width = 295;
        Docked(layout, Pad(Pair(status, Stack(true, cancel, run)), 0, 12), Dock.Bottom);
        Docked(layout, Pad(left, 0, 0, 15), Dock.Left);
        var right = new DockPanel();
        Docked(right, Pad(Stack(false, title, Pad(heading, 0, 5)), 0, 0, 0, 10), Dock.Top);
        right.Children.Add(output);
        layout.Children.Add(Box(right, Paper, 14, 16));
        w.Host.Children.Add(Pad(layout, 20, 0, 20, 18));
        pattern.TextChanged += (o, e) => Plan();
        w.Closing += (o, e) =>
        {
            if (busy)
            {
                stop = true;
                e.Cancel = true;
            }
        };
        w.Closed += (o, e) => pending++;
        w.Show();
        Plan();
        return w;
    }
}