// 使用两个本地引擎交叉检查英文单词的边界，保留中文正文、标点以及代码中的纯数字。
static partial class Px
{
    static Windows.Media.Ocr.OcrEngine englishEngine;
    // 从 WinRT 读取单词框并转换为当前识别位图坐标，不改变目标文本。
    static Rect WordBox(Windows.Media.Ocr.OcrWord word)
    {
        var box = word.BoundingRect;
        return new Rect(box.X, box.Y, box.Width, box.Height);
    }
    // 为一个中文识别行匹配英文单词。反向替换字符区间，因此早先字词的索引保持稳定。
    static string RefineLine(Windows.Media.Ocr.OcrLine line, List<Windows.Media.Ocr.OcrWord> english)
    {
        if (english == null || english.Count == 0)
            return line.Text;
        var cells = new List<(Rect box, int at, int length)>();
        string text = line.Text;
        int cursor = 0;
        foreach (var word in line.Words)
        {
            int index = text.IndexOf(word.Text, cursor, StringComparison.Ordinal);
            if (index < 0)
                return text;
            cells.Add((WordBox(word), index, word.Text.Length));
            cursor = index + word.Text.Length;
        }
        int last = text.Length;
        foreach (var source in english)
        {
            var box = WordBox(source);
            var matches = cells
                              .Where(c =>
                                     {
                                         var overlap = Rect.Intersect(c.box, box);
                                         return !overlap.IsEmpty && overlap.Height >= c.box.Height * .52 &&
                                                overlap.Width >= c.box.Width * .58;
                                     })
                              .ToArray();
            if (matches.Length == 0)
                continue;
            double width = matches.Last().box.Right - matches.First().box.Left;
            if (box.Width < .75 * width || box.Width > 1.28 * width)
                continue;
            int left = matches[0].at, right = matches.Last().at + matches.Last().length;
            if (right > last)
                continue;
            string original = text.Substring(left, right - left);
            if (!System.Text.RegularExpressions.Regex.IsMatch(original, "[A-Za-z]") || original == source.Text)
                continue;
            // 只处理清晰分隔的字母单词。标点、版本号和符号不通过文本替换推断。
            if (original.Any(c => !char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c)))
                continue;
            int han = original.Count(c => c >= '\u3400' && c <= '\u9fff');
            if (han > 1 || han == 1 && matches.Length < 3)
                continue;
            if (han == 0)
            {
                // 只修正字形相似的识别歧义，其他技术词、专名不被英语词典改写。
                string Key(string input) => input.Replace(" ", "").Replace('I', 'l').Replace('1', 'l').Replace('0', 'O');
                if (!string.Equals(Key(original), Key(source.Text), StringComparison.OrdinalIgnoreCase))
                    continue;
            }
            text = text.Remove(left, right - left).Insert(left, source.Text);
            last = left;
        }
        return text;
    }
    // 运行英文辅助识别，异常时回退到原始行，不会丢弃主引擎的结果。
    static async Task<List<Windows.Media.Ocr.OcrWord>> LatinCandidates(Windows.Graphics.Imaging.SoftwareBitmap plane,
                                                                       Windows.Globalization.Language lang)
    {
        if (lang == null)
            return null;
        try
        {
            englishEngine ??= Windows.Media.Ocr.OcrEngine.TryCreateFromLanguage(lang);
            if (englishEngine == null)
                return null;
            var result = await englishEngine.RecognizeAsync(plane);
            return result.Lines.SelectMany(l => l.Words)
                .Where(w => w.Text.Length >= 3 && w.Text.Length <= 64 &&
                            w.Text.All(c => c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z'))
                .OrderByDescending(w => w.BoundingRect.X)
                .ToList();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }

    // 仅连接同一基线、相邻且一侧为中文另一侧为拉丁文的短间隔。跨列排版保持独立。
    static List<(string text, Rect box, double confidence)> JoinFragments(
        List<(string text, Rect box, double confidence)> rows)
    {
        var ordered = rows.OrderBy(r => Center(r.box).Y).ThenBy(r => r.box.Left).ToList();
        var result = new List<(string text, Rect box, double confidence)>();
        foreach (var current in ordered)
        {
            bool joined = false;
            for (int i = result.Count - 1; i >= 0; i--)
            {
                var other = result[i];
                double height = Math.Min(other.box.Height, current.box.Height);
                double delta = Math.Abs(Center(other.box).Y - Center(current.box).Y);
                if (delta > height * .4)
                    continue;
                var left = other.box.X < current.box.X ? other : current;
                var right = other.box.X < current.box.X ? current : other;
                double gap = right.box.Left - left.box.Right;
                if (gap < 0 || gap > height * 1.8)
                    continue;
                if (!left.text.Any(x => x >= '\u3400' && x <= '\u9fff') ||
                    !right.text.Any(x => x >= 'A' && x <= 'Z' || x >= 'a' && x <= 'z'))
                    continue;
                result[i] = (left.text + " " + right.text, Rect.Union(left.box, right.box), -1);
                joined = true;
                break;
            }
            if (!joined)
                result.Add(current);
        }
        return result.Count == rows.Count ? rows : result;
    }
}
