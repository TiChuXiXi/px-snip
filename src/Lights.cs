// 聚光和局部放大仅采样工程底图，编辑器选框及辅助线永远不参与输出。
static partial class Px
{
    // 根据几何名称和局部边界生成高亮或放大镜用轮廓。圆形取短边，其余形状占满矩形。
    static Geometry WindowShape(string kind, Rect r, double radius)
    {
        if (kind == "圆")
        {
            double a = Math.Min(r.Width, r.Height) * .5;
            return new EllipseGeometry(Center(r), a, a);
        }
        if (kind == "矩形")
            return new RectangleGeometry(r);
        if (kind == "圆角矩形")
            return new RectangleGeometry(r, radius, radius);
        if (kind == "气泡")
        {
            var p = new P(r.Left + r.Width * .32, r.Bottom);
            return Geometry.Combine(
                new RectangleGeometry(r, radius, radius),
                PathOf(new[] { p - new Vector(9, 3), p + new Vector(6, -3), p + new Vector(-7, 15) }, true),
                GeometryCombineMode.Union, null);
        }
        return new EllipseGeometry(r);
    }
    partial class Doc
    {
        Bmp backgroundFor, background;
        int backgroundKey = -1;
        // 依照工程中的组名和逻辑序号计算显示编号，避免层序调整破坏步骤顺序。
        public Dictionary<Mark, int> StepNumbers()
        {
            var labels = new Dictionary<Mark, int>();
            foreach (var group in Items.Where(m => m.Step).GroupBy(m => m.Series))
            {
                int i = S.Start;
                foreach (var m in group.OrderBy(m => m.Number))
                    labels[m] = S.Auto ? i++ : m.Number;
            }
            return labels;
        }
        // 按需生成模糊与灰度背景。拖动光区时复用同一份背景，不重复处理全幅图像。
        Bmp Behind(Bmp source)
        {
            int size = (int)Clamp(S.BackBlur, 0, 48);
            int k = size * 2 + (S.Gray ? 1 : 0);
            if (k == 0)
                return null;
            if (backgroundFor == source && backgroundKey == k)
                return background;
            var b = source;
            if (size > 0)
            {
                double scale = Math.Min(1, 1800.0 / Math.Max(W, H));
                b = Blur(Resize(source, scale), Math.Max(1, (int)Math.Round(size * scale)));
            }
            background = S.Gray ? Fx(b, 11, 0, 0, 50) : b;
            backgroundFor = source;
            backgroundKey = k;
            return background;
        }
        // 返回光区的场景轮廓。路径跟随对象旋转，教程中心保持绑定到实际锚点。
        Geometry Opening(Mark m)
        {
            string shape = m.Shape != "" ? m.Shape : S.Shape != "" ? S.Shape : S.Square ? "圆角矩形" : "椭圆";
            if (m.Kind == "教程")
                return WindowShape(shape, new Rect(m.X - 2 * m.Size, m.Y - 2 * m.Size, m.Size * 4, m.Size * 4), m.Radius);
            var g = m.ShapedLight ? m.StrokeGeometry() : WindowShape(shape, m.Area, m.Radius);
            if (m.Angle == 0 && !m.Mirror)
                return g;
            var clone = g.Clone();
            clone.Transform = m.Visual();
            return clone;
        }
        // 合并所有可见光区，统一绘制灰度、模糊、暗部、羽化、外发光和可选描边。
        void PaintLights(DrawingContext c, Bmp source, Rect bounds)
        {
            var list = Items.Where(m => m.Light && !m.Hidden).ToArray();
            if (list.Length == 0)
                return;
            var holes = list.Select(Opening).ToArray();
            Geometry union
            = holes[0];
            for (int i = 1; i < holes.Length; i++)
                union
            = Geometry.Combine(union, holes[i], GeometryCombineMode.Union, null);
            var outside = Geometry.Combine(new RectangleGeometry(bounds), union, GeometryCombineMode.Exclude, null);
            var backdrop = Behind(source);
            int passes = S.Feather <= 0 ? 1 : (int)Clamp(S.Feather / 2, 2, list.Length > 12 ? 4 : 12);
            var shadow = Paint("#0F1222");
            c.PushClip(outside);
            if (backdrop != null)
                c.DrawImage(backdrop, bounds);
            for (int i = 0; i < passes; i++)
            {
                double step = Clamp(S.Darkness * .01, 0, 1) / passes;
                double offset = Clamp(S.Feather, 0, 300) * i / passes;
                var mask = offset <= 0 ? outside
                                       : Geometry.Combine(outside,
                                                          union.GetWidenedPathGeometry(new Pen(
                                                              Brushes.Black, offset * 2) { LineJoin = PenLineJoin.Round }),
                                                          GeometryCombineMode.Exclude, null);
                c.PushOpacity(Clamp(step / (1 - i * step), 0, 1));
                c.DrawGeometry(shadow, null, mask);
                c.Pop();
            }
            if (S.Glow > 0)
                for (int i = 7; i > 0; i--)
                {
                    c.PushOpacity(.09);
                    c.DrawGeometry(null, new Pen(Paint(list[0].Color), Clamp(S.Glow, 1, 50) * i * .33), union);
                    c.Pop();
                }
            c.Pop();
            for (int i = 0; i < list.Length; i++)
            {
                var mark = list[i];
                if (mark.LocalZoom)
                {
                    var p = Center(holes[i].Bounds);
                    c.PushClip(holes[i]);
                    c.PushTransform(new ScaleTransform(mark.Zoom, mark.Zoom, p.X, p.Y));
                    c.DrawImage(source, bounds);
                    c.Pop();
                    c.Pop();
                }
                if (mark.Fill || S.Outline)
                    c.DrawGeometry(null, new Pen(Paint(mark.Color), mark.Width), holes[i]);
            }
        }
        // 根据镜头、源点和倍率在局部坐标中采样，像素模式采用最近邻；返回前恢复绘图状态。
        void DrawLens(DrawingContext c, Mark m, Bmp b, Pen pen, Rect r)
        {
            var src = m.SamplePoint;
            var dest = Center(r);
            double k = Clamp(m.Zoom, 1.5, 10);
            var half = new Vector(r.Width / (2 * k), r.Height / (2 * k));
            var lens = WindowShape(m.Shape, r, m.Radius);
            if ((src - dest).Length > 1)
            {
                var source = new Rect(src - half, src + half);
                var guide = new Pen(pen.Brush, Math.Max(1, pen.Thickness * .48)) { DashStyle = DashStyles.Dash };
                c.PushTransform((Transform)m.Visual().Inverse);
                c.DrawLine(guide, src, dest);
                c.DrawGeometry(null, guide, WindowShape(m.Shape, source, m.Radius / k));
                c.Pop();
            }
            c.PushClip(lens);
            var target = new Rect(dest.X - src.X * k, dest.Y - src.Y * k, W * k, H * k);
            var picture = new ImageDrawing(b, target);
            var group = new DrawingGroup();
            RenderOptions.SetBitmapScalingMode(group,
                                               m.Nearest ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
            group.Children.Add(picture);
            c.DrawDrawing(group);
            c.Pop();
            c.DrawGeometry(null, pen, lens);
        }
        // 用图像画刷重复绘制单个图文水印，限制超长截图所需的绘制指令。
        void Tiles(DrawingContext c, Mark m, Brush ink)
        {
            var drawing = new DrawingGroup();
            double width, height;
            using (var dc = drawing.Open())
            {
                if (m.Kind == "图片水印")
                {
                    m.Photo ??= Decode(Convert.FromBase64String(m.Asset));
                    width = m.Size * 5;
                    height = width * m.Photo.PixelHeight / m.Photo.PixelWidth;
                    dc.DrawImage(m.Photo, new Rect(0, 0, width, height));
                }
                else
                {
                    var t = m.Typeset(ink);
                    width = t.Width;
                    height = t.Height;
                    dc.DrawText(t, new P());
                }
            }
            if (width < 1 || height < 1)
                return;
            var gap = Clamp(m.Gap, 8, 2048);
            var cell = new Rect(0, 0, width + gap, height + gap);
            var brush = new DrawingBrush(drawing) { TileMode = TileMode.Tile,
                                                    Viewbox = cell,
                                                    ViewboxUnits = BrushMappingMode.Absolute,
                                                    Viewport = new Rect(m.X, m.Y, cell.Width, cell.Height),
                                                    ViewportUnits = BrushMappingMode.Absolute,
                                                    Transform = new RotateTransform(-18, m.X, m.Y) };
            c.PushOpacity(.36);
            c.DrawRectangle(brush, null, new Rect(-W, -H, 3 * W, 3 * H));
            c.Pop();
        }
    }
}