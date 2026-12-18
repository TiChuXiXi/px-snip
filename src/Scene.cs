// 持久化的对象场景。全部坐标均为底图像素，缩放和主题独立于图像内容。
static partial class Px
{
    static readonly string[] Swatches = { "#FF5247", "#FF8514", "#FFD43D", "#20BF8A",
                                          "#2684FF", "#9258EF", "#242333", "#FFFFFF" };
    static readonly string[] Tools = { "选择", "矩形", "椭圆",   "箭头", "画笔", "文字", "序号",
                                       "气泡", "聚光", "马赛克", "遮挡", "裁剪", "教程", "取色" };
    static readonly string[] Extras = { "放大镜",   "荧光笔",     "模糊",     "圆角矩形", "三角形", "星形",     "直线",
                                        "虚线",     "双向箭头",   "曲线箭头", "波浪线",   "手绘圈", "标尺",     "涂鸦擦除",
                                        "贴纸",     "水印",       "图片",     "下划线",   "框选",   "多边形",   "喷枪",
                                        "折线",     "贝塞尔",     "钢笔",     "铅笔",     "马克笔", "手绘箭头", "图片水印",
                                        "路径聚光", "多边形聚光", "圆" };
    partial class Mark
    {
        public string Kind = "矩形", Color = "#FF5247", Text = "", Group = "", Font = "Microsoft YaHei UI", Asset = "";
        public double X, Y, U, V, Width = 4, Size = 22, Alpha = 1, Angle = 0, Zoom = 2;
        public int Number;
        public bool Hidden, Locked, Vertical, Fill;
        public List<P> Trail = new();
        [ScriptIgnore]
        public P A => new(X, Y);
        [ScriptIgnore]
        public P Z => new(U, V);
        [ScriptIgnore]
        public bool Step => Kind == "教程" || Kind == "序号" || Kind == "气泡" && Variant == "编号";
        [ScriptIgnore]
        public bool Bubble => Kind == "教程" || Kind == "气泡";
        [ScriptIgnore]
        public Rect Area => new(A, Z);
        [ScriptIgnore]
        public Bmp Photo;
        // 根据文字格式和描边计算可点击范围，忽略不可见的气泡锚点。
        public Rect Bounds()
        {
            if (Kind == "图片水印" || Kind == "水印")
                return new Rect(X, Y, Math.Max(36, Size * 3), Math.Max(24, Size));
            if (Kind == "序号")
                return new Rect(X - Size, Y - Size, Size * 2, Size * 2);
            if (Kind == "文字" || Bubble || Kind == "贴纸")
            {
                var t = Typeset(Brushes.Black);
                return new Rect(Bubble ? U - 13 : X, Bubble ? V - 8 : Y, t.Width + (Bubble ? 26 : 2),
                                t.Height + (Bubble ? 16 : 2));
            }
            if (Trail.Count > 0 && (PenPath || Poly || Curve || ShapedLight))
            {
                var r = new Rect(A, Z);
                foreach (var p in Trail)
                    r.Union(p);
                return r;
            }
            return Area;
        }
        // 移动图形或气泡主体，气泡目标只在单独移动锚点时发生变化。
        public void Move(double dx, double dy, bool anchor = false)
        {
            if (!Bubble || anchor)
            {
                X += dx;
                Y += dy;
            }
            if (!anchor)
            {
                U += dx;
                V += dy;
                for (int i = 0; i < Trail.Count; i++)
                    Trail[i] = new P(Trail[i].X + dx, Trail[i].Y + dy);
            }
        }
    }
    class Scene
    {
        public int Version = 1, Start = 1, Darkness = 55, Feather = 16, Filter = 0, Strength = 50, Cx, Cy;
        public string Format = "数字", Prefix = "", Hash = "";
        public bool Auto = true, Square = false;
        public int BackBlur, Glow;
        public bool Gray, Outline;
        public string Shape = "";
        public List<Mark> Presets = new();
        public List<Dab> Strokes = new();
        public List<Mark> Items = new();
    }
    // 格式化步骤编号，按当前工程设置添加前缀，超出范围时使用数字。
    static string Label(Scene s, int n)
    {
        string t = n.ToString();
        if (s.Format == "字母" && n > 0)
        {
            t = "";
            for (int i = n; i > 0; i = (i - 1) / 26)
                t = (char)(65 + (i - 1) % 26) + t;
        }
        if (s.Format == "补零")
            t = n.ToString("D2");
        if (s.Format == "中文" && n >= 0 && n <= 10)
            t = "零一二三四五六七八九十" [n].ToString();
        if (s.Format == "罗马" && n > 0 && n < 40)
            t = new string('X', n / 10) + new[] { "", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX" }[n % 10];
        return s.Prefix + t;
    }
    // 创建带中文回退字体的独立文字对象，宽度和行数设上限。
    static FormattedText TextRun(string value, double size, Brush color, string font = "Microsoft YaHei UI") =>
        new FormattedText(value ?? "", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                          new Typeface(new FontFamily(font), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                          Clamp(size, 5, 500), color, 1.0) { MaxTextWidth = 8000, MaxLineCount = 512 };
    // 用一组点生成线段或闭合路径，返回只读几何图形。
    static Geometry PathOf(IEnumerable<P> points, bool closed = false)
    {
        var a = points.ToList();
        var g = new StreamGeometry();
        if (a.Count > 0)
            using (var c = g.Open())
            {
                c.BeginFigure(a[0], closed, closed);
                c.PolyLineTo(a.Skip(1).ToArray(), true, true);
            }
        g.Freeze();
        return g;
    }
    // 返回形状中心点，无副作用。
    static P Center(Rect r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);
    partial class Doc
    {
        public Bmp Base;
        public Scene S = new();
        public int W => Base.PixelWidth;
        public int H => Base.PixelHeight;
        public List<Mark> Items => S.Items;
        Bmp effect;
        string key;
        // 使用指定冻结图建立工程，配置仅作为新工程的初值。
        public Doc(Bmp b)
        {
            // WPF 的预乘位图与解码后的直通 Alpha 走不同混合路径。统一一次，避免重开后出现单色阶差。
            Base = b.Format == PixelFormats.Bgra32 ? b : Bitmap(b.PixelWidth, b.PixelHeight, Raw(b));
            S.Start = cfg.Start;
            S.Auto = cfg.AutoSteps;
            S.Format = cfg.NumberFormat;
            S.Prefix = cfg.Prefix;
            S.Cx = W / 2;
            S.Cy = H / 2;
        }
        // 序列化可编辑图层，返回 JSON，不包含底图。
        public string State() => Json().Serialize(S);
        // 用给定原图和对象数据恢复工程，版本不兼容或数据异常时拒绝加载。
        public static Doc Open(Bmp b, string scene)
        {
            var s = Json().Deserialize<Scene>(scene);
            if (s?.Version != 1 || s.Items == null || s.Items.Count > 10000 || s.Filter < 0 || s.Filter > 23 ||
                s.Strokes == null || s.Strokes.Count > 5000 ||
                s.Strokes.Any(t => t == null || t.Points == null || t.Points.Count > 100000 || t.Radius <= 0 ||
                                   t.Radius > 800 || t.Points.Any(p => Math.Abs(p.X) > 200000 || Math.Abs(p.Y) > 200000)) ||
                s.Presets == null || s.Presets.Count > 12 ||
                s.Items.Concat(s.Presets).Any(
                    m => m == null || !m.ValidStyle() || m.Trail == null || m.Width <= 0 || m.Width > 500 || m.Size < 1 ||
                         m.Size > 500 || m.Text == null || m.Font == null || m.Font.Contains(":") || m.Font.Contains("/") ||
                         m.Font.Contains("\\") || m.Text.Length > 100000 || m.Zoom < 1 || m.Zoom > 20 || m.Alpha < 0 ||
                         m.Alpha > 1 || new[] { m.X, m.Y, m.U, m.V }.Any(v => double.IsNaN(v) || Math.Abs(v) > 200000)))
                throw new InvalidDataException("不支持该工程版本或对象参数不完整。");
            foreach (var m in s.Items.Concat(s.Presets))
                Col(m.Color);
            return new Doc(b) { S = s };
        }
        // 输出单文件工程，打包原始无损源图和含校验值的图层说明。
        public byte[] Pack()
        {
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            {
                S.Hash = Digest(Base);
                using (var s = zip.CreateEntry("source.png", CompressionLevel.NoCompression).Open())
                {
                    var a = Png(Base);
                    s.Write(a, 0, a.Length);
                }
                using var writer = new StreamWriter(zip.CreateEntry("scene.json").Open());
                writer.Write(State());
            }
            return ms.ToArray();
        }
        // 读取用户选择的项目包，仅在内存解析已知条目，不释放路径到磁盘。
        public static Doc Unpack(byte[] file)
        {
            using var zip = new ZipArchive(new MemoryStream(file), ZipArchiveMode.Read);
            // 返回指定条目的受限字节数组，拒绝过大内容。
            byte[] Read(string name, int max)
            {
                var part = zip.GetEntry(name);
                if (part == null || part.Length > max)
                    throw new InvalidDataException("工程文件不完整或过大。");
                using var stream = part.Open();
                using var br = new BinaryReader(stream);
                return br.ReadBytes((int)part.Length);
            }
            var d = Open(Decode(Read("source.png", 300000000)),
                         Encoding.UTF8.GetString(Read("scene.json", 96000000)).TrimStart('\uFEFF'));
            if (Digest(d.Base) != d.S.Hash)
                throw new InvalidDataException("工程底图校验失败。");
            return d;
        }
        // 笔刷重绘后清空效果缓存，不修改原始像素。
        public void InvalidateEffect()
        {
            key = null;
            effect = null;
        }
        // 返回特效底图，仅在特效参数变化时重新生成。
        public Bmp Source()
        {
            if (S.Filter == 0 && S.Strokes.Count == 0)
                return Base;
            string k = $"{S.Filter}/{S.Cx}/{S.Cy}/{S.Strength}/{S.Strokes.Count}";
            if (k != key)
            {
                effect = Warp(Base, S.Filter, S.Cx, S.Cy, S.Strength);
                if (S.Strokes.Count > 0)
                    effect = Replay(effect, S.Strokes);
                key = k;
            }
            return effect;
        }
        // 合成可见图层，无对象时直接返回底图。绝不包含拖柄、选框或桌面其他区域。
        public Bmp Render() => Items.Any(m => !m.Hidden) ? Draw(W, H, c => PaintScene(c)) : Source();
        // 绘制底图、单次聚光遮罩和上层对象，输入上下文仅在当前调用中生效。
        public void PaintScene(DrawingContext c)
        {
            var b = Source();
            var bounds = new Rect(0, 0, W, H);
            c.PushClip(new RectangleGeometry(bounds));
            c.DrawImage(b, bounds);
            PaintLights(c, b, bounds);
            var numbers = StepNumbers();
            foreach (var m in Items.Where(m => !m.Hidden))
                DrawObject(c, m, b, m.Step ? numbers[m] : 0);
            c.Pop();
        }
        // 在给定上下文绘制一个对象。遮挡和放大镜均从未经界面加工的像素读取。
        void DrawObject(DrawingContext c, Mark m, Bmp b, int label)
        {
            var ink = Paint(m.Color);
            var pen = new Pen(ink, m.Width) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round,
                                              EndLineCap = PenLineCap.Round };
            P a = m.A, z = m.Z;
            var r = m.Area;
            var mid = Center(r);
            var fill = m.Fill ? ink : null;
            var center = Center(m.Bounds());
            c.PushTransform(m.Visual());
            if (m.Bubble)
                a = m.Local(m.A);
            c.PushOpacity(m.Kind == "遮挡" ? 1 : m.Alpha);
            // 在 tip 点绘制箭头，other 指定来源，长度依线宽自适应。
            void Head(P tip, P other)
            {
                var v = tip - other;
                if (v.Length < .01)
                    return;
                v.Normalize();
                var p = tip - v * (9 + 2 * m.Width);
                var k = new Vector(v.Y, -v.X) * (5 + m.Width);
                c.DrawGeometry(ink, pen, PathOf(new[] { tip, p + k, p - k }, true));
            }
            // 将带白边的序号置于指定中心。
            void Badge(P p)
            {
                var t = TextRun((string.IsNullOrWhiteSpace(m.Series) ? "" : m.Series + ".") + Label(S, label), m.Size * .9,
                                Brushes.White);
                c.DrawEllipse(ink, new Pen(Brushes.White, 2), p, Math.Max(m.Size * .85, t.Width / 2 + 7), m.Size * .85);
                c.DrawText(t, new P(p.X - t.Width / 2, p.Y - t.Height / 2));
            }
            switch (m.Kind)
            {
            case "矩形":
            case "圆角矩形":
                double radius = m.Kind == "矩形" ? 0 : m.Radius;
                c.DrawRoundedRectangle(fill, pen, r, radius, radius);
                break;
            case "圆":
            case "椭圆":
                c.DrawEllipse(fill, pen, mid, r.Width / 2, r.Height / 2);
                break;
            case "手绘圈":
            case "星形":
            case "三角形":
                int count = m.Kind == "手绘圈" ? 70 : m.Kind == "星形" ? 10 : 3;
                c.DrawGeometry(
                    fill, pen,
                    PathOf(Enumerable.Range(0, count).Select(i =>
                                                             {
                                                                 double t = i * Math.PI * 2 / count,
                                                                        k = count == 10 && i % 2 == 1 ? .45
                                                                            : count == 70 ? 1 + Math.Sin(i * .7) * .04
                                                                                          : 1;
                                                                 return new P(mid.X + Math.Sin(t) * r.Width * k / 2,
                                                                              mid.Y - Math.Cos(t) * r.Height * k / 2);
                                                             }),
                           true));
                break;
            case "虚线":
                pen.DashStyle = DashStyles.Dash;
                goto case "直线";
            case "直线":
            case "箭头":
            case "双向箭头":
            case "下划线":
            case "标尺":
                if (m.Kind == "下划线")
                    z.Y = a.Y;
                c.DrawLine(pen, a, z);
                if (m.Kind.Contains("箭头"))
                    Head(z, a);
                if (m.Kind == "双向箭头")
                    Head(a, z);
                if (m.Kind == "标尺")
                {
                    var t =
                        TextRun($"{(z-a).Length:0.0} px   {Math.Atan2(z.Y-a.Y,z.X-a.X)*180/Math.PI:0.0}°", 16, Brushes.White);
                    c.DrawRoundedRectangle(Paint("#E01C1C32"), null, new Rect(mid.X - 6, mid.Y - 32, t.Width + 12, 30), 6, 6);
                    c.DrawText(t, new P(mid.X, mid.Y - 29));
                }
                break;
            case "曲线箭头":
            case "贝塞尔":
                c.DrawGeometry(null, pen, m.StrokeGeometry());
                if (m.Kind == "曲线箭头")
                    Head(z, m.Handles().Last());
                break;
            case "波浪线":
                c.DrawGeometry(
                    null, pen,
                    PathOf(Enumerable.Range(0, 151).Select(
                        i => new P(a.X + (z.X - a.X) * i / 150, a.Y + (z.Y - a.Y) * i / 150 + Math.Sin(i * .42) * 4))));
                break;
            case "喷枪":
                var random = new Random(1);
                foreach (var p in m.Trail)
                    for (int i = 0; i < 9; i++)
                        c.DrawEllipse(ink, null,
                                      new P(p.X + (random.NextDouble() - .5) * m.Width * 6,
                                            p.Y + (random.NextDouble() - .5) * m.Width * 6),
                                      1, 1);
                break;
            case "荧光笔":
            case "画笔":
            case "铅笔":
            case "钢笔":
            case "手绘箭头":
            case "马克笔":
            case "折线":
            case "多边形":
                PaintStroke(c, m, pen, ink, fill);
                if (m.Kind == "手绘箭头" && m.Trail.Count > 1)
                    Head(m.Trail.Last(), m.Trail[Math.Max(0, m.Trail.Count - 4)]);
                break;
            case "文字":
            case "贴纸":
                m.DrawText(c, a, ink);
                break;
            case "图片水印":
            case "水印":
                Tiles(c, m, ink);
                break;
            case "图片":
                if (m.Photo == null)
                    m.Photo = Decode(Convert.FromBase64String(m.Asset));
                c.DrawImage(m.Photo, r);
                break;
            case "聚光":
            case "多边形聚光":
            case "路径聚光":
                break;
            case "序号":
                Badge(a);
                break;
            case "气泡":
            case "教程":
                var box = m.Bounds();
                DrawCallout(c, m, box, ink, a, z);
                if (m.Step || m.Variant == "编号")
                    Badge(new P(box.X - 12, box.Y + box.Height / 2));
                break;
            case "遮挡":
                c.DrawRectangle(Brushes.Black, null,
                                new Rect(Math.Floor(r.X), Math.Floor(r.Y), Math.Ceiling(r.Right) - Math.Floor(r.X),
                                         Math.Ceiling(r.Bottom) - Math.Floor(r.Y)));
                break;
            case "放大镜":
                if (r.Width < 1 || r.Height < 1)
                    break;
                DrawLens(c, m, b, pen, r);
                break;
            case "模糊":
            case "马赛克":
                r.Intersect(new Rect(0, 0, W, H));
                if (r.IsEmpty || r.Width < 1 || r.Height < 1)
                    break;
                int ksize = Math.Max(3, (int)m.Width * 3);
                var region = Crop(b, (int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);
                if (m.Kind == "马赛克")
                    c.DrawImage(Fx(region, 1, 0, 0, Math.Min(99, ksize * 3)), r);
                else
                    c.DrawImage(Blur(region, Math.Min(60, ksize)), r);
                break;
            }
            c.Pop();
            c.Pop();
        }
    }
}
