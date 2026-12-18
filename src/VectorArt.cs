// 专业标注图形和内联文字。工程仅保存数据，不反序列化外部 XAML、远程字体或外部图片链接。
static partial class Px
{
    sealed class SpanStyle
    {
        public int Offset, Count;
        public string Color = "", Family = "";
        public double Size;
        public bool Bold, Italic, Underline;
    }
    partial class Mark
    {
        public List<SpanStyle> Runs = new();
        public string Background = "", EdgeColor = "#242333", Series = "", Variant = "", Shape = "";
        public bool Bold, Italic, Underline, Shadow, RTL, Mirror, Nearest, Linked, LocalZoom;
        public double BorderSize, SampleX, SampleY, Radius = 14, Gap = 72;
        [ScriptIgnore]
        public bool PenPath =>
            Kind is "画笔" or "钢笔" or "马克笔" or "喷枪" or "铅笔" or "手绘箭头" or "荧光笔" or "路径聚光";
        [ScriptIgnore]
        public bool Curve => Kind is "曲线箭头" or "贝塞尔";
        [ScriptIgnore]
        public bool Poly => Kind is "多边形" or "折线" or "多边形聚光";
        [ScriptIgnore]
        public bool ShapedLight => Kind is "多边形聚光" or "路径聚光";
        [ScriptIgnore]
        public bool Light => ShapedLight || Kind is "聚光" or "教程";
        [ScriptIgnore]
        public bool Line => Kind is "直线" or "虚线" or "箭头" or "双向箭头" or "标尺" or "波浪线" or "下划线";
        [ScriptIgnore]
        public bool Typographic => Bubble || Kind is "文字" or "序号" or "贴纸";
        [ScriptIgnore]
        public P SamplePoint => Linked ? new P(SampleX, SampleY) : Center(Area);
        // 校验持久化范围、字体和颜色，拒绝非法格式、远程字体和无界轨迹。返回是否可安全排版。
        public bool ValidStyle()
        {
            // 根据本地字体族名称返回可接受状态，不加载外部资源。
            bool FontOk(string v) => v != null && v.Length < 240 && v.IndexOfAny(new[] { ':', '/', '\\', '#' }) < 0;
            if (Text == null || Series == null || Series.Length > 64 || Runs == null || Runs.Count > 2048 || !FontOk(Font) ||
                Trail == null || Trail.Count > 500000 || Background == null ||
                Trail.Any(p => !(Math.Abs(p.X) <= 200000 && Math.Abs(p.Y) <= 200000)) ||
                !(Math.Abs(Angle) <= 100000 && BorderSize >= 0 && BorderSize <= 24 && Gap >= 8 && Gap <= 2048 &&
                  Radius >= 0 && Radius <= 2048 && Math.Abs(SampleX) <= 200000 && Math.Abs(SampleY) <= 200000))
                return false;
            if (Background != "")
                Col(Background);
            Col(EdgeColor);
            foreach (var s in Runs)
            {
                if (s == null || s.Offset < 0 || s.Count < 0 || s.Offset > Text.Length - s.Count || s.Size < 0 ||
                    s.Size > 500 || !FontOk(s.Family))
                    return false;
                if (!string.IsNullOrEmpty(s.Color))
                    Col(s.Color);
            }
            return true;
        }
        // 返回围绕对象中心的镜像及旋转变换，气泡目标与放大源点始终保存在全图坐标。
        public Transform Visual()
        {
            if (!Mirror && Angle == 0)
                return Transform.Identity;
            var p = Center(Bounds());
            var matrix = Matrix.Identity;
            if (Mirror)
                matrix.ScaleAt(-1, 1, p.X, p.Y);
            matrix.RotateAt(Angle, p.X, p.Y);
            return new MatrixTransform(matrix);
        }
        // 将画布点反投影到图形未旋转的局部空间，返回局部坐标。
        public P Local(P p) => Visual().Inverse.Transform(p);
        // 根据现有节点或端点方向返回三次曲线控制柄，兼容旧版二次曲线。
        public P[] Handles()
        {
            if (Trail.Count == 2)
                return Trail.ToArray();
            var d = Z - A;
            var n = new Vector(d.Y, -d.X) * .32;
            if (Kind == "曲线箭头")
            {
                var ctrl = A + d * .5 + n;
                return new[] { A + (ctrl - A) * (2.0 / 3), Z + (ctrl - Z) * (2.0 / 3) };
            }
            return new[] { A + d * .3 + n, Z - d * .3 - n };
        }
        // 返回真实描线轮廓，贝塞尔和钢笔采用连续曲线，折线及多边形保留精确的角点。
        public Geometry StrokeGeometry()
        {
            if (Curve)
            {
                var points = Handles();
                var g = new StreamGeometry();
                using (var p = g.Open())
                {
                    p.BeginFigure(A, false, false);
                    p.BezierTo(points[0], points[1], Z, true, true);
                }
                return g;
            }
            if (Kind == "钢笔" && Trail.Count > 2)
            {
                var g = new StreamGeometry();
                using (var p = g.Open())
                {
                    p.BeginFigure(Trail[0], false, false);
                    for (int i = 1; i < Trail.Count - 1; i++)
                        p.QuadraticBezierTo(Trail[i], Trail[i] + (Trail[i + 1] - Trail[i]) * .5, true, true);
                    p.LineTo(Trail.Last(), true, true);
                }
                return g;
            }
            if (PenPath || Poly)
                return PathOf(Trail, ShapedLight || Kind == "多边形");
            if (Kind == "椭圆" || Kind == "圆")
                return new EllipseGeometry(Area);
            return new LineGeometry(A, Kind == "下划线" ? new P(U, Y) : Z);
        }
        // 以原文 UTF-16 位置映射用户选区，竖排按文本元素排版，避免拆开代理对和组合字符。
        public FormattedText Typeset(Brush ink)
        {
            string value = Text;
            int[] offsets = null;
            if (Vertical)
            {
                var result = new StringBuilder();
                offsets = new int[Text.Length + 1];
                var iter = StringInfo.GetTextElementEnumerator(Text);
                while (iter.MoveNext())
                {
                    var part = iter.GetTextElement();
                    if (result.Length > 0 && result[result.Length - 1] != '\n' && part != "\n" && part != "\r")
                        result.Append('\n');
                    for (int i = 0; i < part.Length; i++)
                        offsets[iter.ElementIndex + i] = result.Length + i;
                    result.Append(part);
                }
                offsets[Text.Length] = result.Length;
                value = result.ToString();
            }
            var type = new Typeface(new FontFamily(Font), Italic ? FontStyles.Italic : FontStyles.Normal,
                                    Bold ? FontWeights.Bold : FontWeights.SemiBold, FontStretches.Normal);
            var t = new FormattedText(value, CultureInfo.CurrentUICulture,
                                      RTL ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, type, Clamp(Size, 5, 500),
                                      ink, 1.0) { MaxTextWidth = 8000, MaxLineCount = 1024 };
            if (Underline)
                t.SetTextDecorations(TextDecorations.Underline);
            foreach (var s in Runs)
            {
                if (s.Count <= 0 || s.Offset < 0 || s.Offset > Text.Length - s.Count)
                    continue;
                int from = Vertical ? offsets[s.Offset] : s.Offset;
                int length = Vertical ? offsets[s.Offset + s.Count] - from : s.Count;
                if (length < 1)
                    continue;
                if (!string.IsNullOrEmpty(s.Color))
                    t.SetForegroundBrush(Paint(s.Color), from, length);
                if (!string.IsNullOrEmpty(s.Family))
                    t.SetFontFamily(s.Family, from, length);
                if (s.Size > 0)
                    t.SetFontSize(s.Size, from, length);
                if (s.Bold)
                    t.SetFontWeight(FontWeights.Bold, from, length);
                if (s.Italic)
                    t.SetFontStyle(FontStyles.Italic, from, length);
                if (s.Underline)
                    t.SetTextDecorations(TextDecorations.Underline, from, length);
            }
            return t;
        }
        // 以指定起点和默认字色绘制底色、阴影、描边与富文本；无编辑控件入图。
        public void DrawText(DrawingContext c, P origin, Brush ink, bool background = true)
        {
            var t = Typeset(ink);
            if (background && (Fill || Background != ""))
            {
                var box = Bounds();
                box.Inflate(5, 3);
                c.DrawRoundedRectangle(Background == "" ? Brushes.White : Paint(Background), null, box, 6, 6);
            }
            if (RTL)
                origin.X += t.Width;
            if (Shadow || BorderSize > 0)
            {
                var glyph = t.BuildGeometry(origin);
                if (Shadow)
                {
                    for (int i = 4; i >= 1; i--)
                    {
                        c.PushTransform(new TranslateTransform(i * .6, i * .88));
                        c.DrawGeometry(Paint("#20211038"), new Pen(Paint("#0D211038"), i), glyph);
                        c.Pop();
                    }
                }
                if (BorderSize > 0)
                    c.DrawGeometry(null, new Pen(Paint(EdgeColor), BorderSize * 2) { LineJoin = PenLineJoin.Round }, glyph);
            }
            c.DrawText(t, origin);
        }
        // 返回仅包含外观参数的独立预设，无用户文本、图片或引用。可安全用于同工程的格式刷。
        public Mark StyleCopy()
        {
            var copy = new Mark { Kind = Kind };
            copy.StyleFrom(this);
            return copy;
        }
        // 从传入样式复制可见属性，保持原对象内容、编号、锚点与层序。
        public void StyleFrom(Mark other)
        {
            Width = other.Width;
            Size = other.Size;
            Color = other.Color;
            Font = other.Font;
            Fill = other.Fill;
            Alpha = other.Alpha;
            Bold = other.Bold;
            Italic = other.Italic;
            Underline = other.Underline;
            Shadow = other.Shadow;
            RTL = other.RTL;
            Background = other.Background;
            EdgeColor = other.EdgeColor;
            BorderSize = other.BorderSize;
            Radius = other.Radius;
            if (Kind == other.Kind)
            {
                Variant = other.Variant;
                Shape = other.Shape;
                Zoom = other.Zoom;
                LocalZoom = other.LocalZoom;
                Nearest = other.Nearest;
            }
        }
    }
    // 输入当前笔迹和画笔，在同一绘图上下文合成真实笔触，短点也可得到圆头。
    static void PaintStroke(DrawingContext c, Mark m, Pen pen, Brush ink, Brush fill)
    {
        bool broad = m.Kind is "荧光笔" or "马克笔";
        if (broad)
        {
            c.PushOpacity(m.Kind == "荧光笔" ? .36 : .73);
            pen.Thickness *= m.Kind == "荧光笔" ? 5 : 3;
            pen.StartLineCap = pen.EndLineCap = PenLineCap.Square;
        }
        if (m.Trail.Count < 2)
            c.DrawEllipse(ink, null, m.A, pen.Thickness / 2, pen.Thickness / 2);
        else if (m.Kind == "铅笔")
        {
            var shape = m.StrokeGeometry();
            var rng = new Random(87);
            c.PushOpacity(.26);
            for (int i = 0; i < 5; i++)
            {
                var d = m.Width * .72;
                c.PushTransform(new TranslateTransform((rng.NextDouble() - .5) * d, (rng.NextDouble() - .5) * d));
                c.DrawGeometry(null, new Pen(ink, Math.Max(.65, m.Width * .38)), shape);
                c.Pop();
            }
            c.Pop();
        }
        else
            c.DrawGeometry(m.Kind == "多边形" ? fill : null, pen, m.StrokeGeometry());
        if (broad)
            c.Pop();
    }
    // 绘制带引线和独立目标的云朵、漫画、便签、警告或标准气泡；目标已反投影到局部空间。
    static void DrawCallout(DrawingContext c, Mark m, Rect box, Brush ink, P a, P z)
    {
        var border = new Pen(ink, Math.Max(1, m.Width * .62)) { LineJoin = PenLineJoin.Round };
        var center = Center(box);
        var v = a - center;
        double fraction =
            Math.Max(1, Math.Max(Math.Abs(v.X) / Math.Max(1, box.Width / 2), Math.Abs(v.Y) / Math.Max(1, box.Height / 2)));
        var joint = center + v / fraction;
        var fill = m.Background != "" ? Paint(m.Background)
                                      : m.Variant switch { "警告" => Paint("#FFF0D9"), "便签" => Paint("#FFF5B1"),
                                                           _ => Brushes.White };
        if (m.Variant == "云朵")
        {
            for (int i = 0; i < 3; i++)
                c.DrawEllipse(fill, border, a + (joint - a) * (i * .32), 3 + i * 2, 3 + i * 2);
            Geometry cloud = new RectangleGeometry(box, 10, 10);
            for (int j = 0; j < 14; j++)
            {
                double angle = j * Math.PI / 7;
                var p = new P(center.X + Math.Cos(angle) * box.Width * .48, center.Y + Math.Sin(angle) * box.Height * .45);
                cloud = Geometry.Combine(cloud, new EllipseGeometry(p, Math.Max(10, box.Width / 12), 12),
                                         GeometryCombineMode.Union, null);
            }
            c.DrawGeometry(fill, border, cloud);
        }
        else
        {
            c.DrawLine(border, a, joint);
            c.DrawEllipse(ink, new Pen(Brushes.White, 2), a, 5, 5);
            if (m.Variant == "漫画")
            {
                var star = PathOf(
                    Enumerable.Range(0, 36).Select(
                        i =>
                        {
                            double t = i * Math.PI / 18;
                            double d = (i % 2 == 0 ? 1.4 : 1.06) / Math.Max(Math.Abs(Math.Cos(t)), Math.Abs(Math.Sin(t)));
                            return center + new Vector(Math.Cos(t) * box.Width * d * .5, Math.Sin(t) * box.Height * d * .5);
                        }),
                    true);
                c.DrawGeometry(fill, border, star);
            }
            else
            {
                c.DrawRoundedRectangle(fill, border, box, m.Variant == "便签" ? 2 : 10, m.Variant == "便签" ? 2 : 10);
                if (m.Variant == "便签")
                    c.DrawGeometry(ink, null,
                                   PathOf(new[] { box.BottomRight, box.BottomRight - new Vector(14, 0),
                                                  box.BottomRight - new Vector(0, 14) },
                                          true));
                if (m.Variant == "警告")
                {
                    var p = new P(box.Right - 2, box.Top + 2);
                    c.DrawEllipse(Paint("#EB6926"), new Pen(Brushes.White, 2), p, 12, 12);
                    c.DrawText(TextRun("!", 16, Brushes.White), p - new Vector(3, 11));
                }
            }
        }
        m.DrawText(c, z, Paint("#22213A"), false);
    }
}