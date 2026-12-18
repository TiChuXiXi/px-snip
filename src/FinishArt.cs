// 完成提示使用程序绘制的山景样片，永不将用户的截图内容带到动效层。
static partial class Px
{
    sealed class FinishArt : FrameworkElement
    {
        public string StyleName;
        public double Phase;
        // 将 0..1 的时间段映射到连续速度，超出时固定在端点，无副作用。
        static double Ease(double t)
        {
            t = Clamp(t, 0, 1);
            return t * t * (3 - 2 * t);
        }
        // 绘制在本地坐标中的白边相片，使用剪裁确保插画保留在相纸内。
        static void Photo(DrawingContext dc)
        {
            var r = new Rect(-48, -51, 96, 105);
            dc.DrawRoundedRectangle(Paint("#36413760"), null, new Rect(-46, -46, 96, 105), 8, 8);
            dc.DrawRoundedRectangle(Brushes.White, new Pen(Paint("#AFACC9"), 1.2), r, 8, 8);
            var frame = new RectangleGeometry(new Rect(-41, -44, 82, 76), 4, 4);
            dc.DrawGeometry(Gradient("#8961EF", "#B187EE", "#FFC4C3"), null, frame);
            dc.PushClip(frame);
            dc.DrawEllipse(Paint("#FFE7A0"), null, new P(15, -17), 11, 11);
            dc.DrawGeometry(
                Paint("#8076D2"), null,
                PathOf(new[] { new P(-44, 21), new P(-7, -11), new P(37, 29), new P(43, 39), new P(-47, 39) }, true));
            dc.DrawGeometry(
                Paint("#5148A5"), null,
                PathOf(new[] { new P(-44, 12), new P(-23, -3), new P(6, 20), new P(36, 1), new P(51, 36), new P(-44, 36) },
                       true));
            dc.Pop();
            dc.DrawRoundedRectangle(Paint("#C3AAFD"), null, new Rect(-12, 41, 24, 4), 2, 2);
        }
        // 用星形闪光标记关键帧，输入位置、角度和半径，输出到传入的绘制上下文。
        static void Shine(DrawingContext dc, P p, double r, double angle)
        {
            dc.PushTransform(new RotateTransform(angle, p.X, p.Y));
            dc.DrawGeometry(
                Paint("#FFE79D"), new Pen(Brushes.White, 1),
                PathOf(Enumerable.Range(0, 8).Select(i =>
                                                     {
                                                         double a = i * Math.PI * .25, rad = i % 2 == 0 ? r : r * .31;
                                                         return p + new Vector(Math.Cos(a) * rad, Math.Sin(a) * rad);
                                                     }),
                       true));
            dc.Pop();
        }
        // 在中心坐标系中绘制一帧，所有分支的状态取决于进度，销毁即可终止。
        public static void Frame(DrawingContext dc, string kind, double t)
        {
            double enter = Ease(t / .2), outro = Ease((t - .76) / .24), sweep = Ease((t - .17) / .64), burst = Ease(t / .72);
            dc.PushOpacity(enter * (1 - outro));
            dc.PushTransform(new TranslateTransform(120, 105));
            var violet = Paint("#6742CB");
            var pen = new Pen(Brushes.White, 2);
            switch (kind)
            {
            case "拍立得":
                dc.DrawRoundedRectangle(Paint("#51378F"), pen, new Rect(-66, 13, 132, 60), 14, 14);
                dc.DrawRoundedRectangle(Paint("#221F41"), null, new Rect(-54, 21, 108, 10), 5, 5);
                dc.PushClip(new RectangleGeometry(new Rect(-75, -102, 150, 127)));
                dc.PushTransform(new TranslateTransform(0, 78 - 113 * Ease(t / .82) + 6 * Math.Sin(16 * t) * (1 - t)));
                dc.PushTransform(new RotateTransform(-5 * burst));
                Photo(dc);
                dc.Pop();
                dc.Pop();
                dc.Pop();
                dc.DrawEllipse(Paint("#FFE1A0"), null, new P(46, 48), 6, 6);
                Shine(dc, new P(66, -65), 15 * sweep, 30 * t);
                break;
            case "撕纸":
                // 左右两半使用同一条锯齿曲线，不会在撕开前露出缝隙。
                for (int side = -1; side <= 1; side += 2)
                {
                    var edge = Enumerable.Range(0, 31)
                                   .Select(i => new P(Math.Sin(i * 1.23) * 4 + Math.Cos(i * 3) * 2, -62 + i * 4.3))
                                   .ToList();
                    edge.Add(new P(60 * side, 68));
                    edge.Add(new P(60 * side, -63));
                    dc.PushTransform(new TranslateTransform(side * 36 * sweep, 25 * sweep * sweep));
                    dc.PushTransform(new RotateTransform(22 * side * sweep, 0, 44));
                    dc.PushClip(PathOf(edge, true));
                    Photo(dc);
                    dc.DrawGeometry(null, new Pen(Brushes.White, 5), PathOf(edge.Take(31)));
                    dc.Pop();
                    dc.Pop();
                    dc.Pop();
                }
                break;
            case "挖洞":
                double hole = 1 + 79 * sweep;
                dc.PushTransform(new RotateTransform(-8));
                var arc = new EllipseGeometry(new P(), hole, hole * .96);
                dc.PushClip(Geometry.Combine(new RectangleGeometry(new Rect(-60, -60, 120, 120)), arc,
                                             GeometryCombineMode.Exclude, null));
                Photo(dc);
                dc.DrawGeometry(null, new Pen(Paint("#80372450"), 9), arc);
                dc.Pop();
                dc.DrawGeometry(null, new Pen(Paint("#E0CBFF"), 3), arc);
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI * .25 + t * 2;
                    Shine(dc, new P(Math.Cos(a) * hole, Math.Sin(a) * hole), 5, 45 * t);
                }
                dc.Pop();
                break;
            case "像素消散":
                for (int y = 0; y < 8; y++)
                    for (int x = 0; x < 8; x++)
                    {
                        double delay = .35 * ((x * 7 + y * 3) % 13) / 12 + .21 * (7 - y) / 7;
                        double r = Ease((t - delay) / .47), cx = x * 12 - 42, cy = y * 12 - 42;
                        dc.PushTransform(new TranslateTransform(cx * (1 + r * .9) + Math.Sin(y + x * 3.4) * 17 * r,
                                                                cy - 40 * r + Math.Sin(x) * 16 * r));
                        dc.PushTransform(new RotateTransform(175 * r));
                        double k = (1 - r) * 5.7;
                        var fill = (x - 5) * (x - 5) + (y - 2) * (y - 2) < 2 ? Paint("#FFE899")
                                                                             : Paint(y <= 3   ? "#B19AFC"
                                                                                     : y <= 6 ? "#6953BE"
                                                                                              : "#FFFFFF");
                        dc.DrawRoundedRectangle(fill, null, new Rect(-k, -k, 2 * k, 2 * k), 1.4, 1.4);
                        dc.Pop();
                        dc.Pop();
                    }
                break;
            case "磁吸收纳":
                dc.DrawRoundedRectangle(Paint("#443081"), pen, new Rect(32, 22, 64, 48), 10, 10);
                for (int i = 0; i < 3; i++)
                {
                    double m = Ease((t - i * .09) / .69), s = .48 - .15 * m;
                    dc.PushTransform(
                        new TranslateTransform(-68 + 132 * m, i * 24 - 28 - 57 * Math.Sin(m * Math.PI) + (64 - i * 24) * m));
                    dc.PushTransform(new RotateTransform((-16 + i * 18) * (1 - m)));
                    dc.PushTransform(new ScaleTransform(s, s));
                    Photo(dc);
                    dc.Pop();
                    dc.Pop();
                    dc.Pop();
                }
                dc.DrawRoundedRectangle(Gradient("#AFA4FF", "#653ACC"), pen, new Rect(29, 39, 70, 38), 8, 8);
                dc.DrawRoundedRectangle(Brushes.White, null, new Rect(54, 48, 20, 4), 2, 2);
                Shine(dc, new P(99, 18), 13 * sweep, -30 * burst);
                break;
            case "星光快门":
                dc.DrawEllipse(Paint("#392356"), pen, new P(), 66, 66);
                var boundary = new EllipseGeometry(new P(), 59, 59);
                dc.PushClip(boundary);
                Photo(dc);
                double opening = 54 * (1 - Math.Sin(Math.PI * Ease((t - .06) / .71)));
                for (int i = 0; i < 8; i++)
                {
                    dc.PushTransform(new RotateTransform(i * 45 + 70 * burst));
                    dc.DrawGeometry(Paint(i % 2 == 0 ? "#724CDF" : "#9676EA"), new Pen(Paint("#D3CBF9"), 1.2),
                                    PathOf(new[] { new P(opening, -opening * .415), new P(110, 46), new P(110, -70),
                                                   new P(opening, -opening * .415) },
                                           true));
                    dc.Pop();
                }
                dc.Pop();
                Shine(dc, new P(), 32 * Math.Exp(-120 * (t - .45) * (t - .45)), 55 * t);
                break;
            case "水波纹":
                for (int i = 0; i < 4; i++)
                {
                    double k = Ease((t - i * .095) / .67);
                    dc.PushOpacity(1 - k);
                    dc.DrawEllipse(Paint("#1468DBEB"), new Pen(Paint(i % 2 == 0 ? "#79E3EF" : "#A998FF"), 1 + 4 * (1 - k)),
                                   new P(), 104 * k, 84 * k);
                    dc.Pop();
                }
                break;
            case "魔法选区":
                double width = 18 + 133 * burst, height = 14 + 94 * burst;
                var box = new Rect(-width / 2, -height / 2, width, height);
                dc.PushOpacity(.24);
                dc.DrawRectangle(violet, null, box);
                dc.Pop();
                dc.DrawRoundedRectangle(null, new Pen(violet, 4), box, 5, 5);
                dc.DrawRoundedRectangle(
                    null, new Pen(Brushes.White, 2) { DashStyle = new DashStyle(new[] { 4d, 4 }, 20 * t) }, box, 5, 5);
                foreach (P point in new[] { box.TopLeft, box.BottomLeft, box.TopRight, box.BottomRight })
                    dc.DrawEllipse(violet, pen, point, 5, 5);
                Shine(dc, box.TopLeft + new Vector(width * sweep, 0), 16, 100 * t);
                Shine(dc, box.BottomRight - new Vector(width * sweep, 0), 10, 120 * t);
                break;
            default:
                // 兼容旧设置中的投递效果，沿抛物线滑入并轻轻弹起。
                dc.PushTransform(new TranslateTransform(-45 + 90 * burst, 25 - 60 * Math.Sin(burst * Math.PI)));
                dc.PushTransform(new RotateTransform(-18 + 28 * burst));
                dc.PushTransform(new ScaleTransform(.77, .77));
                Photo(dc);
                dc.Pop();
                dc.Pop();
                dc.Pop();
                Shine(dc, new P(77, -51), 13, 90 * t);
                break;
            }
            dc.Pop();
            dc.Pop();
        }
        // WPF 通过重绘请求当前帧，不需要给每个粒子创建 UI 控件。
        protected override void OnRender(DrawingContext dc) => Frame(dc, StyleName, Phase);
    }
}