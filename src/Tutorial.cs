// 教程以独立场景副本编排，变更顺序会重算跨页编号。四种文档离线可读。
static partial class Px
{
    class Page
    {
        public Bmp Image;
        public string[] Steps;
        public string Title;
    }
    // 复制各页对象并自动延续编号，生成最终插图和一致的步骤文字，不修改原工程。
    static List<Page> Pages(List<Doc> docs, string style)
    {
        int next = 1;
        var pages = new List<Page>();
        foreach (var original in docs)
        {
            var d = GuideScene(original, style, next);
            var p = new Page {
                Title = T("第 ") + (pages.Count + 1) + T(" 页"), Image = d.Render(),
                Steps = OrderedSteps(d).Select(m => (next++) + ". " + (m.Text == "" ? T("查看图中标记") : m.Text)).ToArray()
            };
            pages.Add(p);
        }
        return pages;
    }
    // 显示可排序的多页清单，支持新增图片和独立工程，导出时再做隐私提示。
    static void Tutorial(Doc source, bool priv)
    {
        var w = new Shell("图文教程", 1020, 700);
        w.MinWidth = Math.Min(w.Width, 895);
        var docs = new List<Doc> { Doc.Open(source.Base, source.State()) };
        var panel = Stack(false);
        string style = "保留原样";
        var view = Scroll(panel);
        // 预览当前页的可编辑副本；关闭返回时保留本次编排。
        void EditPage(int at)
        {
            var ed = new Editor(docs[at], priv) { Owner = w };
            ed.board.Edited = () =>
            {
                docs[at] = ed.board.D;
                ed.board.Dirty = false;
            };
            ed.board.Pick("教程");
            ed.ShowDialog();
            Render();
        }
        // 重新排列页码并提供缩略预览。
        void Render()
        {
            panel.Children.Clear();
            var pages = Pages(docs, style);
            for (int i = 0; i < docs.Count; i++)
            {
                int k = i;
                var p = pages[i];
                var picture = new Image { Source = p.Image, Width = 270, Height = 152 };
                var desc = Stack(false);
                var steps = OrderedSteps(docs[k]);
                if (steps.Count == 0)
                    desc.Children.Add(Txt("点击添加步骤，然后在图上点击目标。", 14, Muted));
                for (int j = 0; j < steps.Count; j++)
                {
                    int pos = j;
                    var mark = steps[j];
                    var text = Txt(p.Steps[pos], 14, Ink);
                    text.TextWrapping = TextWrapping.Wrap;
                    // 重新排序、插入与修改均仅作用于教程草稿。
                    var before = Tool("加", L("在此前插入", "Insert before"),
                                      () =>
                                      {
                                          if (InsertStep(w, docs[k], pos))
                                              Render();
                                      });
                    var up = Tool("上移", "上移",
                                  () =>
                                  {
                                      ArrangeStep(docs[k], mark, pos - 1);
                                      Render();
                                  });
                    var down = Tool("下移", "下移",
                                    () =>
                                    {
                                        ArrangeStep(docs[k], mark, pos + 1);
                                        Render();
                                    });
                    up.IsEnabled = pos > 0;
                    down.IsEnabled = pos + 1 < steps.Count;
                    var edit = Tool("画笔", L("编辑说明", "Edit instructions"),
                                    () =>
                                    {
                                        string changed = Prompt("输入这一步的说明", mark.Text, true);
                                        if (!string.IsNullOrWhiteSpace(changed) && changed != mark.Text)
                                        {
                                            mark.Text = changed;
                                            mark.Runs.Clear();
                                            Render();
                                        }
                                    });
                    desc.Children.Add(Pair(text, Stack(true, before, edit, up, down)));
                }
                var commands = Stack(true,
                                     Btn("添加步骤",
                                         () =>
                                         {
                                             if (InsertStep(w, docs[k], steps.Count))
                                                 Render();
                                         },
                                         "加"),
                                     Btn("上移",
                                         () =>
                                         {
                                             if (k > 0)
                                             {
                                                 var d = docs[k];
                                                 docs.RemoveAt(k);
                                                 docs.Insert(k - 1, d);
                                                 Render();
                                             }
                                         }),
                                     Btn("下移",
                                         () =>
                                         {
                                             if (k < docs.Count - 1)
                                             {
                                                 var d = docs[k];
                                                 docs.RemoveAt(k);
                                                 docs.Insert(k + 1, d);
                                                 Render();
                                             }
                                         }),
                                     Tool("删除", "移除此页",
                                          () =>
                                          {
                                              if (docs.Count > 1)
                                              {
                                                  docs.RemoveAt(k);
                                                  Render();
                                              }
                                          }));
                commands.Children[1].IsEnabled = k > 0;
                commands.Children[2].IsEnabled = k < docs.Count - 1;
                commands.Children[3].IsEnabled = docs.Count > 1;
                commands.Children.Add(Tool("画笔", "编辑", () => EditPage(k)));
                var row = new DockPanel();
                Docked(row, Pad(picture, 0, 0, 20), Dock.Left);
                row.Children.Add(Stack(false, Pair(Txt(p.Title, 17, Ink, true), commands), Pad(desc, 0, 15)));
                panel.Children.Add(Pad(Box(row, Paper, 14, 14), 0, 0, 0, 12));
            }
        }
        // 添加用户指定的图片或工程，取消后保留原排序。
        void Add()
        {
            var dlg = new OpenFileDialog { Filter = T("图片与工程|*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.jxl;*.pxsnip"),
                                           Multiselect = true };
            if (dlg.ShowDialog() != true)
                return;
            foreach (var f in dlg.FileNames)
                docs.Add(LoadFile(f));
            Render();
        }
        // 输出指定扩展名的文档，写入采用与截图一致的原子提交。
        void Save(string ext)
        {
            if (!Consent(priv))
                return;
            var path = ChoosePath("图文教程", ext, T("操作教程"));
            if (path == null)
                return;
            var pages = Pages(docs, style);
            byte[] bytes = ext == "docx" ? Word(pages) : ext == "pdf" ? Pdf(pages) : Markup(pages, ext == "html");
            var file = Atomic(path, bytes);
            Notify(T("已导出 ") + Path.GetFileName(file));
        }
        var bar = Stack(true, Btn("添加图片或工程", Add, "加"),
                        Pad(Choices(GuideStyles, style,
                                    s =>
                                    {
                                        style = s;
                                        Render();
                                    }),
                            8));
        var formats =
            Stack(true, Btn("聚光连播", () => Story(docs.Select(d => Doc.Open(d.Base, d.State())).ToList(), priv), "魔法"));
        foreach (var ext in new[] { "md", "html", "docx", "pdf" })
            formats.Children.Add(Btn(ext.ToUpperInvariant(), () => Save(ext), null, ext == "pdf"));
        Docked(w.Host, Pad(Pair(bar, formats), 20, 0, 20, 16), Dock.Top);
        w.Host.Children.Add(Pad(view, 20, 0, 20, 18));
        Render();
        w.Show();
    }
    // 将用户文字安全转义为纯文本，禁止向 HTML 或 XML 注入标记。
    static string Esc(string s) => System.Security.SecurityElement.Escape(s);
    // 把用户输入变为普通 Markdown 文本，阻止注入外部图片或可点击的脚本链接。
    static string MarkdownPlain(string input) => Esc(input)
                                                     .Replace("\\", "\\\\")
                                                     .Replace("[", "\\[")
                                                     .Replace("]", "\\]")
                                                     .Replace("*", "\\*")
                                                     .Replace("_", "\\_")
                                                     .Replace("`", "\\`")
                                                     .Replace("\r", " ")
                                                     .Replace("\n", " ");
    // 生成自包含网页或带内嵌图片的 Markdown。使用本地数据 URI，不产生远程引用。
    static byte[] Markup(List<Page> pages, bool html)
    {
        string title = T("操作教程"), language = English ? "en" : "zh-CN";
        var sb = new StringBuilder(
            html ? "<!doctype html><!-- Offline guide. Images are embedded. --><html lang='" + language +
                       "'><meta charset=utf-8><meta name=viewport content='width=device-width, initial-scale=1'><title>" +
                       title + "</title>" +
                       ("<style>/* Responsive reading and print layout */ body{font:17px/1.65 " +
                        "system-ui,sans-serif;margin:auto;max-width:960px;padding:4vw;background:#f4f3fb;color:#222036}" +
                        "article{background:white;border-radius:16px;padding:3vw;margin:2em " +
                        "0;break-inside:avoid}img{max-width:100%;border-radius:8px}a{color:#5532c2}summary{cursor:pointer;" +
                        "font-weight:600}p{overflow-wrap:anywhere}nav{display:grid;gap:.5em}a:focus-visible{outline:3px " +
                        "solid #9955ed}@media " +
                        "print{nav{display:none}body{padding:0;background:white}article{break-before:page}}</style><h1 " +
                        "id='top'>") +
                       title + "</h1><nav>"
                 : "# " + title + "\n\n");
        for (int i = 0; i < pages.Count; i++)
        {
            var page = pages[i];
            string item = page.Title + " · " + page.Steps.Length + L(" 步", " steps");
            if (html)
            {
                sb.AppendLine($"<details open><summary><a href='#p{i}'>{Esc(item)}</a></summary>");
                for (int j = 0; j < page.Steps.Length; j++)
                    sb.AppendLine($"<div><a href='#s{i}-{j}'>{Esc(page.Steps[j])}</a></div>");
                sb.AppendLine("</details>");
            }
            else
            {
                sb.AppendLine($"- [{item}](#p{i})");
                for (int j = 0; j < page.Steps.Length; j++)
                    sb.AppendLine($"  - [{MarkdownPlain(page.Steps[j])}](#s{i}-{j})");
            }
        }
        if (html)
            sb.AppendLine("</nav>");
        int k = 0;
        foreach (var p in pages)
        {
            string src = "data:image/png;base64," + Convert.ToBase64String(Png(p.Image));
            sb.AppendLine(html ? $"<article id='p{k}'><h2>{Esc(p.Title)}</h2><img alt='{Esc(p.Title)}' src='{src}'>"
                               : $"\n<a id='p{k}'></a>\n## {p.Title}\n\n![{p.Title}]({src})\n");
            for (int j = 0; j < p.Steps.Length; j++)
            {
                var s = Esc(p.Steps[j]);
                sb.AppendLine(html ? $"<p id='s{k}-{j}'>{s}</p>" : $"<a id='s{k}-{j}'></a> {MarkdownPlain(p.Steps[j])}\n");
            }
            if (html)
                sb.AppendLine("<a href='#top'>" + L("返回目录", "Back to contents") + "</a></article>");
            k++;
        }
        if (html)
            sb.AppendLine("</html>");
        return Encoding.UTF8.GetBytes(sb.ToString());
    }
    // 构造标准 Office Open XML 档案，各页图片使用独立的内部关系。
    static byte[] Word(List<Page> pages)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            // 写入包内已知 XML 条目，不使用用户提供的路径。
            void Xml(string name, string body)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write("<?xml version='1.0' encoding='UTF-8'?>" + body);
            }
            const string office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships",
                         drawing = "http://schemas.openxmlformats.org/drawingml/2006",
                         rels = "http://schemas.openxmlformats.org/package/2006/relationships";
            Xml("[Content_Types].xml",
                "<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'><Default Extension='rels' " +
                    "ContentType='application/vnd.openxmlformats-package.relationships+xml'/><Default Extension='png' " +
                    "ContentType='image/png'/><Default Extension='xml' ContentType='application/xml'/><Override " +
                    "PartName='/word/document.xml' " +
                    "ContentType='application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml'/></" +
                    "Types>");
            Xml("_rels/.rels",
                $"<Relationships xmlns='{rels}'><Relationship Id='doc' Type='{office}/officeDocument' Target='word/document.xml'/></Relationships>");
            var links = new StringBuilder($"<Relationships xmlns='{rels}'>");
            var body = new StringBuilder(
                $"<w:document xmlns:w='http://schemas.openxmlformats.org/wordprocessingml/2006/main' xmlns:r='{office}' xmlns:wp='{drawing}/wordprocessingDrawing' xmlns:a='{drawing}/main' xmlns:pic='{drawing}/picture'><w:body>");
            // Word 使用内部书签，目录项指向包含对应插图的页面。
            body.Append($"<w:p><w:r><w:rPr><w:b/><w:sz w:val='40'/></w:rPr><w:t>{T("操作教程")}</w:t></w:r></w:p>");
            for (int j = 0; j < pages.Count; j++)
            {
                body.Append(
                    $"<w:p><w:hyperlink w:anchor='guide{j+1}'><w:r><w:rPr><w:b/></w:rPr><w:t>{pages[j].Title}</w:t></w:r></w:hyperlink></w:p>");
                foreach (var step in pages[j].Steps)
                    body.Append(
                        $"<w:p><w:hyperlink w:anchor='guide{j+1}'><w:r><w:rPr><w:color w:val='5532C2'/></w:rPr><w:t>{Esc(step)}</w:t></w:r></w:hyperlink></w:p>");
            }
            int i = 0;
            foreach (var p in pages)
            {
                i++;
                var img = p.Image;
                var scale = Math.Min(5450000.0 / img.PixelWidth, 6000000.0 / img.PixelHeight);
                long x = (long)(img.PixelWidth * scale), y = (long)(img.PixelHeight * scale);
                using (var s = zip.CreateEntry($"word/media/p{i}.png").Open())
                {
                    var a = Png(img);
                    s.Write(a, 0, a.Length);
                }
                links.Append($"<Relationship Id='i{i}' Type='{office}/image' Target='media/p{i}.png'/>");
                body.Append("<w:p><w:r><w:br w:type='page'/></w:r></w:p>");
                body.Append(
                    $"<w:p><w:bookmarkStart w:id='{i}' w:name='guide{i}'/><w:bookmarkEnd w:id='{i}'/><w:r><w:rPr><w:b/><w:sz w:val='34'/></w:rPr><w:t>{T("操作教程")} · {p.Title}</w:t></w:r></w:p>");
                body.Append(
                    $"<w:p><w:r><w:drawing><wp:inline><wp:extent cx='{x}' cy='{y}'/><wp:docPr id='{i}' name='Page{i}'/><a:graphic><a:graphicData uri='{drawing}/picture'><pic:pic><pic:nvPicPr><pic:cNvPr id='{i}' name='p{i}.png'/><pic:cNvPicPr/></pic:nvPicPr><pic:blipFill><a:blip r:embed='i{i}'/><a:stretch><a:fillRect/></a:stretch></pic:blipFill><pic:spPr><a:xfrm><a:off x='0' y='0'/><a:ext cx='{x}' cy='{y}'/></a:xfrm><a:prstGeom prst='rect'><a:avLst/></a:prstGeom></pic:spPr></pic:pic></a:graphicData></a:graphic></wp:inline></w:drawing></w:r></w:p>");
                foreach (var s in p.Steps)
                    body.Append($"<w:p><w:r><w:t>{Esc(s)}</w:t></w:r></w:p>");
            }
            Xml("word/document.xml", body + "</w:body></w:document>");
            Xml("word/_rels/document.xml.rels", links + "</Relationships>");
        }
        return ms.ToArray();
    }
    // 将图文排成高分辨率页面，再内嵌到 PDF，保证无中文字体的设备也能显示。
    static byte[] Pdf(List<Page> pages)
    {
        using var ms = new MemoryStream();
        var offsets = new List<long>();
        // 只把 PDF 控制结构编码为 ASCII，图像字节直接写入。
        void Put(string s)
        {
            var data = Encoding.ASCII.GetBytes(s);
            ms.Write(data, 0, data.Length);
        }
        // 标记一个对象的实际字节偏移，供交叉引用表使用。
        void Start()
        {
            offsets.Add(ms.Position);
            Put($"{offsets.Count} 0 obj\n");
        }
        Put("%PDF-1.4\n");
        Start();
        int indexRoot = 3 + 3 * pages.Count;
        Put($"<< /Type /Catalog /Pages 2 0 R /Outlines {indexRoot} 0 R /PageMode /UseOutlines >>\nendobj\n");
        Start();
        Put($"<< /Type /Pages /Count {pages.Count} /Kids [" +
            string.Join(" ", Enumerable.Range(0, pages.Count).Select(i => $"{3+i*3} 0 R")) + "] >>\nendobj\n");
        foreach (var p in pages)
        {
            var b = p.Image;
            var label = TextRun(string.Join("\n", p.Steps), 34, Paint("#282037"));
            label.MaxTextWidth = 1410;
            int height = Math.Max(2262, (int)label.Height + 1660);
            double k = Math.Min(1420.0 / b.PixelWidth, 1370.0 / b.PixelHeight);
            var pic = Draw(1600, height,
                           c =>
                           {
                               c.DrawRectangle(Brushes.White, null, new Rect(0, 0, 1600, height));
                               c.DrawText(TextRun(T("操作教程") + "   /   " + p.Title, 45, Paint("#6541D3")), new P(90, 75));
                               c.DrawImage(b, new Rect(90, 190, b.PixelWidth * k, b.PixelHeight * k));
                               c.DrawText(label, new P(90, 230 + b.PixelHeight * k));
                           });
            var jpeg = Encode(pic, "jpg", 96);
            int n = offsets.Count + 1, h = (int)(height * 595.0 / 1600);
            Start();
            Put($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 {h}] /Resources << /XObject << /Image {n+2} 0 R >> >> /Contents {n+1} 0 R >>\nendobj\n");
            var content = $"q 595 0 0 {h} 0 0 cm /Image Do Q\n";
            Start();
            Put($"<< /Length {content.Length} >>\nstream\n{content}endstream\nendobj\n");
            Start();
            Put($"<< /Type /XObject /Subtype /Image /Width 1600 /Height {height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {jpeg.Length} >>\nstream\n");
            ms.Write(jpeg, 0, jpeg.Length);
            Put("\nendstream\nendobj\n");
        }
        // PDF 书签用 UTF-16BE 十六进制，中文、括号和控制符不能改变对象结构。
        var entries =
            pages.SelectMany((p, i) => new[] { p.Title }.Concat(p.Steps).Select(s => (name: s, page: 3 + 3 * i))).ToArray();
        Start();
        Put($"<< /Type /Outlines /Count {entries.Length} /First {indexRoot+1} 0 R /Last {indexRoot+entries.Length} 0 R >>\nendobj\n");
        for (int i = 0; i < entries.Length; i++)
        {
            var title = "FEFF" + BitConverter.ToString(Encoding.BigEndianUnicode.GetBytes(entries[i].name)).Replace("-", "");
            string prev = i == 0 ? "" : $" /Prev {indexRoot+i} 0 R";
            string next = i + 1 == entries.Length ? "" : $" /Next {indexRoot+i+2} 0 R";
            Start();
            Put($"<< /Title <{title}> /Parent {indexRoot} 0 R{prev}{next} /Dest [{entries[i].page} 0 R /Fit] >>\nendobj\n");
        }
        long pos = ms.Position;
        Put($"xref\n0 {offsets.Count+1}\n0000000000 65535 f \n");
        foreach (var off in offsets)
            Put($"{off:D10} 00000 n \n");
        Put($"trailer\n<< /Size {offsets.Count+1} /Root 1 0 R >>\nstartxref\n{pos}\n%%EOF");
        return ms.ToArray();
    }
}
