// 使用 Windows 已安装的离线 OCR 资源，取字任务只接触选区内存。
static partial class Px
{
    // 工作进程串行处理请求，复用当前语言识别器，切换语言或关闭进程时释放。
    static Windows.Media.Ocr.OcrEngine currentEngine;
    static string engineLanguage;
    // 对指定图片和可选语言进行本地识别，返回逐行文本与原始坐标。
    static async Task<List<(string text, Rect box, double confidence)>> SystemText(Bmp image, string language = null,
                                                                                   double factor = 2)
    {
        var langs = Windows.Media.Ocr.OcrEngine.AvailableRecognizerLanguages;
        var lang = langs.FirstOrDefault(l => l.LanguageTag == language) ??
                   langs.FirstOrDefault(l => l.LanguageTag.StartsWith("zh")) ?? langs.FirstOrDefault();
        if (lang == null)
            throw new InvalidOperationException("未安装文字识别资源。请在 Windows 的语言选项中安装中文或英文 OCR。");
        if (currentEngine == null || engineLanguage != lang.LanguageTag)
        {
            currentEngine = Windows.Media.Ocr.OcrEngine.TryCreateFromLanguage(lang);
            engineLanguage = lang.LanguageTag;
        }
        var engine = currentEngine;
        if (engine == null)
            throw new InvalidOperationException("该语言无法识别。");
        var b = Resize(image, Math.Min(factor, Math.Min(3100, Windows.Media.Ocr.OcrEngine.MaxImageDimension) /
                                                   (double)Math.Max(image.PixelWidth, image.PixelHeight)));
        double scale = (double)b.PixelWidth / image.PixelWidth, verticalScale = (double)b.PixelHeight / image.PixelHeight;
        using var software =
            new Windows.Graphics.Imaging.SoftwareBitmap(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, b.PixelWidth,
                                                        b.PixelHeight, Windows.Graphics.Imaging.BitmapAlphaMode.Ignore);
        var pixels = Raw(b);
        // 系统识别器忽略 alpha。先将透明区域合成白底，避免全透明黑色遮住前景字形。
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int a = pixels[i + 3];
            if (a == 255)
                continue;
            for (int c = 0; c < 3; c++)
                pixels[i + c] = (byte)(255 - (255 - pixels[i + c]) * a / 255);
            pixels[i + 3] = 255;
        }
        software.CopyFromBuffer(
            System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.AsBuffer(pixels));
        bool dual = (string.IsNullOrEmpty(language) || language == "中文 + English") && lang.LanguageTag.StartsWith("zh");
        var helper = dual ? LatinCandidates(software, langs.FirstOrDefault(l => l.LanguageTag.StartsWith("en"))) : null;
        var result = await engine.RecognizeAsync(software);
        var replacements = helper == null ? null : await helper;
        var rows = new List<(string text, Rect box, double confidence)>();
        foreach (var line in result.Lines)
        {
            var box = Rect.Empty;
            foreach (var word in line.Words)
            {
                var r = word.BoundingRect;
                box.Union(new Rect(r.X / scale, r.Y / verticalScale, r.Width / scale, r.Height / verticalScale));
            }
            if (!box.IsEmpty)
                rows.Add((System.Text.RegularExpressions.Regex.Replace(RefineLine(line, replacements),
                                                                       @"(?<=[\u3400-\u9fff]) +(?=[\u3400-\u9fff])", ""),
                          box, -1));
        }
        return dual ? JoinFragments(rows) : rows;
    }
    // 打开本地取字面板，点击行框复制、编辑或提取链接。只有明确启用历史索引才写入。
    static void Recognize(Bmp b, bool priv, long id = 0)
    {
        var win = new Shell(priv ? "无痕取字" : "离线取字", 1040, 658);
        var canvas = new Canvas { Width = b.PixelWidth, Height = b.PixelHeight, Background = new ImageBrush(b) };
        var input = Input();
        input.AcceptsReturn = true;
        input.AcceptsTab = true;
        input.FontSize = 16;
        input.TextWrapping = TextWrapping.Wrap;
        input.VerticalContentAlignment = VerticalAlignment.Top;
        input.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        var hint = Txt("正在识别…", 13, Muted);
        hint.TextWrapping = TextWrapping.Wrap;
        var selected = new SortedSet<int>();
        var borders = new List<Border>();
        var token = new System.Threading.CancellationTokenSource();
        double factor = 0;
        int anchor = -1;
        Button copySelected = null;
        var langs = AvailableLanguages();
        // 默认优先操作系统语言及界面语言，用户仍可选择任意本机已安装语言。
        string lang = langs.Contains("中文 + English")
                          ? "中文 + English"
                          : langs.FirstOrDefault(s => s.StartsWith(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName,
                                                                   StringComparison.OrdinalIgnoreCase)) ??
                                langs.FirstOrDefault(s => s.StartsWith(English ? "en" : "zh")) ?? langs.FirstOrDefault();
        int version = 0;
        var rows = new List<(string text, Rect box, double confidence)>();
        // 文本行数变化时保留最近一次有效映射。格式化不覆盖识别原文，便于复核。
        string[] reviewed = Array.Empty<string>();
        bool mapped = false;
        int caretRow = -1;
        string[] Lines() => reviewed.Length == rows.Count ? reviewed : rows.Select(r => r.text).ToArray();
        // 每个替换操作作为一个可撤销的编辑单元，保留 Ctrl+Z，避免合并段落后无法恢复校正。
        void SetText(string text)
        {
            if (text == input.Text)
                return;
            input.BeginChange();
            try
            {
                input.SelectAll();
                input.SelectedText = text;
                input.Select(0, 0);
            }
            finally
            {
                input.EndChange();
            }
        }
        // 按照原行、低置信、当前光标和显式多选的优先关系着色，复用已有框。
        void ColorRow(int i)
        {
            if (i < 0 || i >= borders.Count || i >= rows.Count)
                return;
            bool low = rows[i].confidence >= 0 && rows[i].confidence < 70;
            var frame = borders[i];
            frame.Background = Paint(selected.Contains(i) ? "#706943E4"
                                     : caretRow == i      ? "#405D78FF"
                                     : low                ? "#33ED9213"
                                                          : "#227B45FF");
            frame.BorderBrush = Paint(selected.Contains(i) ? "#6E36D4"
                                      : caretRow == i      ? "#355BE8"
                                      : low                ? "#D97F00"
                                                           : "#997B45FF");
            frame.BorderThickness = new Thickness(caretRow == i ? 2 : 1);
        }
        // 从右侧光标定位左图对应的逻辑行，长行自动换行不改变对应关系。多个选区保持原状态。
        void Caret()
        {
            int old = caretRow;
            caretRow = -1;
            if (mapped && input.IsKeyboardFocusWithin && rows.Count > 0 && selected.Count <= 1)
            {
                int row = 0;
                string value = input.Text;
                for (int j = 0; j < Math.Min(value.Length, input.CaretIndex); j++)
                    if (value[j] == '\n')
                        row++;
                if (row < borders.Count)
                    caretRow = row;
            }
            if (old == caretRow)
                return;
            ColorRow(old);
            ColorRow(caretRow);
            if (caretRow >= 0)
                borders[caretRow].BringIntoView();
        }
        input.SelectionChanged += (o, e) => Caret();
        input.GotKeyboardFocus += (o, e) => Caret();
        input.TextChanged += (o, e) =>
        {
            var parts = input.Text.Replace("\r", "").Split('\n');
            bool was = mapped;
            mapped = parts.Length == rows.Count && rows.Count > 0;
            if (mapped)
                reviewed = parts;
            if (!mapped && was && rows.Count > 0)
                hint.Text = L("行数已改变。复制行沿用合并前的校正，Ctrl+Z 可撤销。",
                              "Line mapping paused. Copy lines uses prior edits. Ctrl+Z undoes.");
            if (mapped && !was && borders.Count > 0)
                hint.Text = L("已恢复行定位", "Line mapping restored");
            Caret();
        };
        // 根据组合键选择一行、追加离散行或扩展范围。选中行为界面状态，不写入项目。
        void Select(int i, ModifierKeys mods)
        {
            if (i < 0 || i >= rows.Count)
                return;
            if (!mods.HasFlag(ModifierKeys.Control))
                selected.Clear();
            if (mods.HasFlag(ModifierKeys.Shift) && anchor >= 0)
            {
                for (int j = Math.Min(i, anchor); j <= Math.Max(i, anchor); j++)
                    selected.Add(j);
            }
            else
            {
                if (!selected.Add(i))
                    selected.Remove(i);
                anchor = i;
            }
            for (int j = 0; j < borders.Count; j++)
                ColorRow(j);
            copySelected.IsEnabled = selected.Count > 0;
            if (selected.Count == 1 && mapped)
            {
                int index = selected.Min;
                int offset = input.Text.Split('\n').Take(index).Sum(s => s.Length + 1);
                input.Focus();
                input.Select(offset, Math.Min(Lines()[index].Length, Math.Max(0, input.Text.Length - offset)));
            }
            hint.Text = L($"已选 {selected.Count} 行 · Ctrl 多选，Shift 连选，双击复制",
                          $"{selected.Count} selected · Ctrl adds, Shift ranges, double-click copies");
        }
        // 丢弃过期识别结果；关闭窗口时不再保存识别结果。
        async void Run()
        {
            int gen = ++version;
            token.Cancel();
            token.Dispose();
            token = new System.Threading.CancellationTokenSource();
            var requestToken = token.Token;
            borders.Clear();
            selected.Clear();
            anchor = -1;
            copySelected.IsEnabled = false;
            hint.Text = T("正在识别…");
            canvas.Children.Clear();
            rows.Clear();
            reviewed = Array.Empty<string>();
            mapped = false;
            caretRow = -1;
            // 重识别时保留旧文本在界面和撤销栈内，只有当前请求成功才替换。

            input.IsReadOnly = true;
            try
            {
                var lines = await ReadLines(b, lang, priv, requestToken, factor);
                if (!win.IsVisible || gen != version)
                    return;
                input.IsReadOnly = false;
                rows = lines;
                canvas.Children.Clear();
                reviewed = rows.Select(r => r.text).ToArray();
                SetText(string.Join(Environment.NewLine, reviewed));
                mapped = rows.Count > 0;
                int weak = rows.Count(r => r.confidence >= 0 && r.confidence < 70);
                hint.Text = rows.Count == 0 ? T("没找到文字，试试其他语言。")
                                            : L($"{rows.Count} 行 · 点击高亮行进行校正，双击复制",
                                                $"{rows.Count} lines · Select to edit, double-click to copy");
                if (weak > 0)
                    hint.Text += L($" · 橙色 {weak} 行建议复核", $" · Review {weak} lines in orange");
                foreach (var line in rows)
                {
                    var r = line.box;
                    var border = Box(null, "#227B45FF", 2, 0, "#997B45FF");
                    border.Width = r.Width;
                    border.Height = r.Height;
                    border.ToolTip = line.text + (line.confidence >= 0 ? L($"  ·  行置信度 {line.confidence:0}%",
                                                                           $"  ·  Line confidence {line.confidence:0}%")
                                                                       : "");
                    if (line.confidence >= 0 && line.confidence < 70)
                    {
                        border.Background = Paint("#33ED9213");
                        border.BorderBrush = Paint("#D97F00");
                    }
                    border.Cursor = Cursors.Hand;
                    Canvas.SetLeft(border, r.X);
                    Canvas.SetTop(border, r.Y);
                    canvas.Children.Add(border);
                    int rowId = borders.Count;
                    borders.Add(border);
                    border.MouseLeftButtonDown += (o, e) =>
                    {
                        if (e.ClickCount >= 2)
                        {
                            CopyText(Lines()[rowId], priv);
                            return;
                        }
                        Select(rowId, Keyboard.Modifiers);
                        e.Handled = true;
                    };
                }
                if (!priv && rows.Count > 0)
                {
                    petReact?.Invoke("放大镜");
                    try
                    {
                        ShowBadge(Record(null, false, input.Text.Length));
                        if (id > 0 && cfg.IndexText)
                            db.Q("UPDATE shot SET ocr=? WHERE id=?", input.Text, id);
                    }
                    catch (IOException)
                    {
                        hint.Text += L(" · 内容可用，历史未更新", " · Text ready. History update failed.");
                    }
                }
            }
            catch (Exception ex)
            {
                if (!win.IsVisible || gen != version)
                    return;
                hint.Text = T("取字不可用");
                input.IsReadOnly = false;
                hint.Text += " · " + T(ex.Message);
            }
        }
        // 提供链接、号码和 IP 提取，只复制用户选择的内容。
        void Extract()
        {
            var values = System.Text.RegularExpressions.Regex
                             .Matches(input.Text, @"https?://[^\s]+|(?:\d{1,3}\.){3}\d{1,3}|\+?\d[\d -]{6,}\d")
                             .Cast<System.Text.RegularExpressions.Match>()
                             .Select(m => m.Value)
                             .Distinct()
                             .Take(35)
                             .ToArray();
            if (values.Length == 0)
            {
                Notify("未找到网址、电话或 IP");
                return;
            }
            Menu(values
                     .Select(v => Item(v,
                                       () =>
                                       {
                                           if (!Uri.TryCreate(v, UriKind.Absolute, out var url) ||
                                               !(url.Scheme == "http" || url.Scheme == "https"))
                                           {
                                               CopyText(v, priv);
                                               return;
                                           }
                                           Menu(Item("复制", () => CopyText(v, priv)),
                                                Item(L("在浏览器打开", "Open in browser"),
                                                     () =>
                                                     {
                                                         if (Ask(L("确认打开以下网址？外部浏览器可能保留记录。",
                                                                   "Open this URL? Your browser may retain it.") +
                                                                 "\n" + url.AbsoluteUri))
                                                             Process.Start(new ProcessStartInfo(
                                                                 url.AbsoluteUri) { UseShellExecute = true });
                                                     }));
                                       }))
                     .ToArray());
        }
        // 安装完成后刷新候选语言，保持原文与未保存的校正内容。
        var languages = Choices(langs, lang,
                                v =>
                                {
                                    lang = v;
                                    Run();
                                },
                                171);
        var factors = new[] { "Auto", "1×", "1.25×", "1.5×", "1.75×", "2×", "2.5×" };
        var options = Stack(
            true, languages,
            Pad(Choices(factors, "Auto",
                        v =>
                        {
                            factor = v == "Auto" ? 0 : double.Parse(v.TrimEnd('×'), CultureInfo.InvariantCulture);
                            Run();
                        },
                        91),
                7),
            Btn("原始行",
                () =>
                {
                    if (!input.IsReadOnly && rows.Count > 0)
                        SetText(string.Join("\r\n", Lines()));
                }),
            Btn("合并段落",
                () =>
                {
                    if (!input.IsReadOnly)
                        SetText(input.Text.Replace("\r", "").Replace("\n", " "));
                }),
            Btn("代码缩进",
                () =>
                {
                    if (rows.Count == 0)
                        return;
                    var current = Lines();
                    double margin = rows.Min(k => k.box.X);
                    SetText(string.Join(
                        "\r\n", rows.Select((r, i) => new string(' ', Math.Min(180, (int)((r.box.X - margin) /
                                                                                          Math.Max(2, r.box.Height * .55)))) +
                                                      current[i].TrimStart(' ', '\t'))));
                }),
            Btn("提取号码和网址", Extract));
        if (!priv)
            win.Header.Children.Insert(0, Btn(L("模型管理", "Models"),
                                              () => ManageModels(() =>
                                                                 {
                                                                     if (win.IsVisible)
                                                                     {
                                                                         langs = AvailableLanguages();
                                                                         var cb = Choices(langs, lang,
                                                                                          v =>
                                                                                          {
                                                                                              lang = v;
                                                                                              Run();
                                                                                          },
                                                                                          171);
                                                                         options.Children.RemoveAt(0);
                                                                         options.Children.Insert(0, cb);
                                                                     }
                                                                 }),
                                              "设置"));
        Docked(win.Host, Pad(options, 20, 4, 20, 12), Dock.Top);
        copySelected = Btn(L("复制所选行", "Copy lines"),
                           () =>
                           {
                               var current = Lines();
                               CopyText(string.Join(Environment.NewLine, selected.Select(i => current[i])), priv);
                           });
        var actions = Stack(true, copySelected, Btn("复制全部", () => CopyText(input.Text, priv), "复制", true));
        if (id > 0 && !priv && cfg.IndexText)
            actions.Children.Insert(
                0, Btn(L("保存校正", "Save corrections"), () =>
                                                          {
                                                              if (input.IsReadOnly || rows.Count == 0 || !cfg.IndexText ||
                                                                  db.N("SELECT count(*) FROM shot WHERE id=?", id) != 1)
                                                                  return;
                                                              db.Q("UPDATE shot SET ocr=? WHERE id=?", input.Text, id);
                                                              Notify(L("识别索引已更新", "Text index updated"));
                                                          }));
        Docked(win.Host, Pad(Pair(hint, actions), 22, 12, 22, 16), Dock.Bottom);
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
        // 查看倍率独立于 OCR 采样倍率。缩放后滚动到刚才指针所指的像素，识别结果和校正不失效。
        var imageScroll = new ScrollViewer { Content = canvas,
                                             HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                                             VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                                             CanContentScroll = false,
                                             Focusable = false,
                                             Background = Brushes.Transparent };
        canvas.VerticalAlignment = VerticalAlignment.Center;
        canvas.HorizontalAlignment = HorizontalAlignment.Center;
        double inspect = 1;
        Button reset = null;
        reset = Btn(L("适合窗口", "Fit image"), () =>
                                                {
                                                    inspect = 1;
                                                    AdjustView();
                                                });
        options.Children.Add(reset);
        // 以无滚动条的真实内容区域为基准计算适合窗口比例，复位后居中显示。
        void AdjustView()
        {
            if (imageScroll.ActualWidth < 8 || imageScroll.ActualHeight < 8)
                return;
            var fit = Math.Min((imageScroll.ActualWidth - 4) / b.PixelWidth, (imageScroll.ActualHeight - 4) / b.PixelHeight);
            var k = fit * inspect;
            canvas.LayoutTransform = new ScaleTransform(k, k);
            reset.ToolTip = L($"查看 {k:P0} · 滚轮缩放，双击空白复位",
                              $"View {k:P0} · Scroll to zoom. Double-click outside a line to reset.");
        }
        imageScroll.SizeChanged += (o, e) => AdjustView();
        imageScroll.PreviewMouseWheel += (o, e) =>
        {
            double next = Clamp(inspect * Math.Pow(1.2, e.Delta / 120d), 1, 12);
            if (Math.Abs(next - inspect) < .0001)
                return;
            var pixel = e.GetPosition(canvas);
            var point = e.GetPosition(imageScroll);
            inspect = next;
            AdjustView();
            imageScroll.UpdateLayout();
            var after = canvas.TranslatePoint(pixel, imageScroll);
            imageScroll.ScrollToHorizontalOffset(imageScroll.HorizontalOffset + after.X - point.X);
            imageScroll.ScrollToVerticalOffset(imageScroll.VerticalOffset + after.Y - point.Y);
            e.Handled = true;
        };
        imageScroll.MouseDoubleClick += (o, e) =>
        {
            if (e.OriginalSource == canvas)
            {
                inspect = 1;
                AdjustView();
                e.Handled = true;
            }
        };
        grid.Children.Add(Pad(Box(imageScroll, Paper, 14, 12), 0, 0, 9));
        grid.Children.Add(input);
        win.Host.Children.Add(Pad(grid, 20, 0, 20));
        win.Closed += (o, e) =>
        {
            version++;
            token.Cancel();
            token.Dispose();
        };
        win.Loaded += (o, e) => Run();
        win.Show();
    }
    // 生成桌面合成像素的十六进制表示。
    static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    // 根据 sRGB 相对亮度计算前景与背景对比度。
    static double Contrast(Color a, Color b)
    {
        // 转换一个颜色通道到线性空间。
        double L(byte channel)
        {
            double v = channel / 255.0;
            return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
        }
        // 加权合成亮度，包含对比度公式的常量。
        double Y(Color c) => .2126 * L(c.R) + .7152 * L(c.G) + .0722 * L(c.B) + .05;
        return Math.Max(Y(a), Y(b)) / Math.Min(Y(a), Y(b));
    }
    // 提供颜色复制、对比度和收藏；无痕模式下不修改任何颜色记录。
    static void ShowColor(Color color, bool priv, bool composite = true)
    {
        var w = new Shell("像素取色", 505, 748, false);
        string hex = Hex(color);
        if (!priv)
        {
            cfg.Colors.Remove(hex);
            cfg.Colors.Insert(0, hex);
            cfg.Colors = cfg.Colors.Take(32).ToList();
            SaveCfg();
        }
        var data = D.Color.FromArgb(color.R, color.G, color.B);
        var rgb = $"{color.R}, {color.G}, {color.B}";
        var panel = Stack(false);
        var swatch = Box(Txt("  " + hex, 26, Contrast(color, Colors.White) > 4 ? "White" : "Black", true), hex, 13, 14);
        panel.Children.Add(swatch);
        foreach (string s in new[] { hex, $"rgb({rgb})",
                                     "rgba(" + rgb + ", " + (color.A / 255d).ToString("0.###", CultureInfo.InvariantCulture) +
                                         ")",
                                     $"hsl({data.GetHue():0}, {data.GetSaturation()*100:0}%, {data.GetBrightness()*100:0}%)",
                                     "0x" + color.A.ToString("X2") + hex.Substring(1), $"QColor({rgb})",
                                     "--accent: " + hex + ";" })
        {
            panel.Children.Add(Pair(Txt(s, 14), Btn("复制", () => CopyText(s, priv), "复制")));
        }
        // 复制时才保存用户模板，隐私会话不改变任何偏好或颜色记录。
        var template = Input(cfg.ColorTemplate);
        template.MaxLength = 256;
        var formatted = Txt(ColorText(color, template.Text), 13, Accent);
        template.TextChanged += (o, e) => formatted.Text = ColorText(color, template.Text);
        panel.Children.Add(
            Pad(Txt(L("自定义模板", "Custom format") + "   {hex}  {HEX}  {r}  {g}  {b}  {a}", 12, Muted), 0, 9, 0, 4));
        panel.Children.Add(Pair(template, Btn("复制",
                                              () =>
                                              {
                                                  if (!priv)
                                                  {
                                                      cfg.ColorTemplate = template.Text;
                                                      SaveCfg();
                                                  }
                                                  CopyText(formatted.Text, priv);
                                              },
                                              "复制")));
        panel.Children.Add(formatted);
        var sample = Input("#FFFFFF", 115);
        var result = Txt("", 14, Accent, true);
        sample.TextChanged += (o, e) =>
        {
            try
            {
                var other = Col(sample.Text);
                if (other.A != 255)
                    throw new FormatException();
                // 对比度基于在指定背景上合成后的实际颜色。
                var ratio = Contrast(Mix(other, color, color.A / 255d), other);
                result.Text = T("对比度") + $"  {ratio:0.00} : 1   " +
                              (ratio >= 7     ? "AAA"
                               : ratio >= 4.5 ? "AA"
                               : ratio >= 3   ? L("大字 AA", "AA large")
                                              : L("偏低", "Low"));
                result.Foreground = Paint(ratio < 3 ? (Dark ? "#FF99AC" : "#A5183E") : Ink);
                sample.Background = new SolidColorBrush(other);
                sample.Foreground = Contrast(other, Colors.White) > 4.5 ? Brushes.White : Brushes.Black;
                sample.CaretBrush = sample.Foreground;
            }
            catch
            {
                result.Text = T("请输入 HEX");
            }
        };
        sample.Text = "#ffffff";
        panel.Children.Add(Pad(Pair(result, sample), 0, 10));
        if (!priv)
            panel.Children.Add(
                Pad(Stack(true,
                          Btn(cfg.Stars.Contains(hex) ? "取消收藏" : "收藏颜色",
                              () =>
                              {
                                  if (!cfg.Stars.Remove(hex))
                                      cfg.Stars.Add(hex);
                                  SaveCfg();
                                  Notify("收藏已更新");
                              },
                              "收藏"),
                          Btn("最近取色", () => Menu(cfg.Stars.Concat(cfg.Colors)
                                                         .Distinct()
                                                         .Select(s => Item((cfg.Stars.Contains(s) ? "★ " : "") + s,
                                                                           () => ShowColor(Col(s), false)))
                                                         .ToArray()))),
                    0, 12));
        panel.Children.Add(Pad(Txt(composite ? "取自桌面合成色，源图透明度未知。"
                                             : L("图片原色 · 透明度参与对比度计算", "Source color · contrast includes alpha"),
                                   12, Muted),
                               0, 11));
        w.Host.Children.Add(Pad(Scroll(panel), 24, 6, 24, 14));
        w.Show();
    }
}
