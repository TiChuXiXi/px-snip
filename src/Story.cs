// 聚光连播将静态截图上的步骤编排成可直接分享的无声动图。仅使用明确加入教程的图片。
static partial class Px
{
    // 为单个步骤构造独立聚光副本，已标注对象不被删除或改写。返回已渲染的图片。
    static Bmp FocusFrame(Doc page, int step, int number)
    {
        var d = Doc.Open(page.Base, page.State());
        var focus = OrderedSteps(d).ElementAtOrDefault(step);
        if (focus == null)
            return page.Render();
        d.Items.RemoveAll(m => m.Step && m != focus || m.Kind == "聚光");
        d.S.Darkness = 64;
        focus.Series = "";
        d.S.Start = number;
        d.S.Format = "数字";
        d.S.Auto = true;
        d.S.Prefix = "";
        double radius = Math.Max(focus.Size * 2.3, Math.Min(d.W, d.H) * .12);
        d.Items.Insert(0, new Mark { Kind = "聚光", X = focus.X - radius, Y = focus.Y - radius, U = focus.X + radius,
                                     V = focus.Y + radius, Color = focus.Color, Fill = true, Width = 3 });
        return d.Render();
    }
    // 按页和步骤顺序生成投影帧，统一尺寸，顶部保留主题和进度。最多 80 帧以限制内存。
    static IEnumerable<Bmp> StoryFrames(List<Doc> docs)
    {
        int total = docs.Sum(d => Math.Max(1, d.Items.Count(m => m.Step && !m.Hidden)));
        if (total > 80)
            throw new InvalidOperationException("单个动图最多支持 80 个步骤，请分段导出。");
        int current = 0, label = 1;
        foreach (var d in docs)
        {
            var steps = OrderedSteps(d).ToArray();
            for (int i = 0; i < Math.Max(1, steps.Length); i++)
            {
                var b = FocusFrame(d, i, label);
                string title = steps.Length == 0 ? T("第 ") + (docs.IndexOf(d) + 1) + T(" 页") : steps[i].Text;
                if (steps.Length > 0)
                    label++;
                if (string.IsNullOrWhiteSpace(title))
                    title = T("查看高亮标记");
                current++;
                yield return Draw(
                    960, 640,
                    c =>
                    {
                        c.DrawRectangle(Gradient("#19182C", "#34274F"), null, new Rect(0, 0, 960, 640));
                        c.DrawRoundedRectangle(Gradient("#9E66FA", "#6744DB"), null, new Rect(23, 16, 95, 38), 13, 13);
                        var count = TextRun($"{current:00}  /  {total:00}", 17, Brushes.White);
                        c.DrawText(count, new P(70 - count.Width / 2, 35 - count.Height / 2));
                        var line = TextRun(title.Replace("\r", " ").Replace("\n", " "), 20, Brushes.White);
                        line.MaxTextWidth = 780;
                        line.MaxLineCount = 1;
                        line.Trimming = TextTrimming.CharacterEllipsis;
                        c.DrawText(line, new P(134, 20));
                        double k = Math.Min(920.0 / b.PixelWidth, 537.0 / b.PixelHeight);
                        double w = b.PixelWidth * k, h = b.PixelHeight * k;
                        var rect = new Rect(480 - w / 2, 340 - h / 2, w, h);
                        c.PushClip(new RectangleGeometry(rect, 9, 9));
                        c.DrawImage(b, rect);
                        c.Pop();
                        c.DrawRoundedRectangle(Paint("#51FFFFFF"), null, new Rect(23, 623, 914, 4), 2, 2);
                        c.DrawRoundedRectangle(Paint("#B695FF"), null, new Rect(23, 623, 914.0 * current / total, 4), 2, 2);
                    });
            }
        }
    }
    // 对每帧独立量化并设置百分之一秒为单位的时长，返回带无限循环扩展的 GIF89a 字节。
    static byte[] StoryGif(List<Doc> docs, int duration) => EncodeFrames(StoryFrames(docs), duration);
    // 输入连续的合成帧和百分之一秒间隔，输出循环动画，不临时写盘。
    static byte[] EncodeFrames(IEnumerable<Bmp> frames, int duration)
    {
        var encoder = new GifBitmapEncoder();
        foreach (var frame in frames)
        {
            var indexed = new FormatConvertedBitmap(frame, PixelFormats.Indexed8, new BitmapPalette(frame, 256), 0);
            var timing = new BitmapMetadata("gif");
            timing.SetQuery("/grctlext/Delay", (ushort)duration);
            timing.SetQuery("/grctlext/Disposal", (byte)1);
            encoder.Frames.Add(BitmapFrame.Create(indexed, null, timing, null));
        }
        using var ms = new MemoryStream();
        encoder.Save(ms);
        var bytes = ms.ToArray();
        // 逻辑屏幕描述符后可能跟全局色表，必须越过整张表再插入循环指令。
        int cursor = 13 + ((bytes[10] & 128) == 0 ? 0 : 3 * (2 << (bytes[10] & 7)));
        var loop = new byte[] { 33, 255, 11, 78, 69, 84, 83, 67, 65, 80, 69, 50, 46, 48, 3, 1, 0, 0, 0 };
        bytes[4] = (byte)'9';
        using var output = new MemoryStream();
        output.Write(bytes, 0, cursor);
        output.Write(loop, 0, loop.Length);
        byte[] control = { 0x21, 0xF9, 4, 4, (byte)duration, (byte)(duration >> 8), 0, 0 };
        // 以长度前缀定位子块终止符，拒绝截断的数据。
        void SkipBlocks()
        {
            while (cursor < bytes.Length && bytes[cursor] != 0)
                cursor += bytes[cursor] + 1;
            if (cursor >= bytes.Length)
                throw new InvalidDataException("动图数据块不完整。");
            cursor++;
        }
        while (cursor < bytes.Length)
        {
            int begin = cursor;
            byte tag = bytes[cursor++];
            if (tag == 0x3b)
            {
                output.WriteByte(tag);
                break;
            }
            if (tag == 0x21)
            {
                byte kind = bytes[cursor++];
                SkipBlocks();
                if (kind == 0xf9)
                    continue;
            }
            else if (tag == 0x2c)
            {
                output.Write(control, 0, control.Length);
                int flags = bytes[cursor + 8];
                cursor += 9;
                if ((flags & 128) != 0)
                    cursor += 3 * (2 << (flags & 7));
                cursor++;
                SkipBlocks();
            }
            else
                throw new InvalidDataException("无法解析动图帧。");
            output.Write(bytes, begin, cursor - begin);
        }
        return output.ToArray();
    }
    // 预览逐步聚光效果。窗口关闭时释放计时器，只有点击导出才生成磁盘文件。
    static void Story(List<Doc> docs, bool priv)
    {
        var w = new Shell("聚光连播", 899, 700);
        var preview = new Image();
        int duration = 180;
        var hint = Txt("", 13, Muted);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(duration * 10) };
        var frames = StoryFrames(docs).GetEnumerator();
        int current = -1;
        int total = docs.Sum(d => Math.Max(1, d.Items.Count(m => m.Step && !m.Hidden)));
        if (total > 80)
        {
            Dialog("单个动图最多支持 80 个步骤，请分段导出。");
            return;
        }
        // 向后跳转时重建惰性枚举器，避免常驻大量全尺寸图片。
        void Previous()
        {
            timer.Stop();
            int target = (current + total - 1) % total;
            frames.Dispose();
            frames = StoryFrames(docs).GetEnumerator();
            current = -1;
            while (current < target)
                Next();
        }
        w.PreviewKeyDown += (o, e) =>
        {
            if (e.OriginalSource is ComboBox)
                return;
            if (e.Key == Key.Left)
                Previous();
            else if (e.Key == Key.Right)
            {
                timer.Stop();
                Next();
            }
            else if (e.Key == Key.Space)
            {
                if (timer.IsEnabled)
                    timer.Stop();
                else
                    timer.Start();
            }
            else
                return;
            e.Handled = true;
        };
        // 推进一帧，末尾无缝重回第一步。
        void Next()
        {
            if (!frames.MoveNext())
            {
                frames.Dispose();
                frames = StoryFrames(docs).GetEnumerator();
                if (!frames.MoveNext())
                    return;
            }
            current = (current + 1) % total;
            preview.Source = frames.Current;
        }
        // 输出确认后的循环动图，使用配置停留时长，保留所有源工程。
        void Save()
        {
            timer.Stop();
            if (!Consent(priv))
                return;
            var path = ChoosePath("循环动图", "gif", T("聚光教程"));
            if (path == null)
                return;
            var data = StoryGif(docs, duration);
            var file = Atomic(path, data);
            hint.Text = T("已导出 ") + Path.GetFileName(file) + "  ·  " + SizeOf(data.Length);
        }
        var controls = Stack(true, Tool("左", L("上一步", "Previous"), Previous),
                             Btn("播放 / 暂停",
                                 () =>
                                 {
                                     if (timer.IsEnabled)
                                         timer.Stop();
                                     else
                                         timer.Start();
                                 }),
                             Btn("下一步",
                                 () =>
                                 {
                                     timer.Stop();
                                     Next();
                                 },
                                 "右"),
                             Choices(new[] { "1 秒", "1.8 秒", "3 秒", "5 秒" }, "1.8 秒",
                                     s =>
                                     {
                                         duration = s == "1 秒" ? 100 : s == "3 秒" ? 300 : s == "5 秒" ? 500 : 180;
                                         timer.Interval = TimeSpan.FromMilliseconds(duration * 10);
                                     },
                                     100));
        Docked(w.Host,
               Pad(Pair(controls, Stack(true, Pad(hint, 0, 0, 14), Btn("导出 GIF", Save, "导出", true))), 22, 2, 22, 10),
               Dock.Top);
        w.Host.Children.Add(Pad(preview, 20, 0, 20, 20));
        timer.Tick += (o, e) => Next();
        w.Closed += (o, e) =>
        {
            timer.Stop();
            frames.Dispose();
        };
        Next();
        w.Show();
        if (Animated)
            timer.Start();
    }
}
