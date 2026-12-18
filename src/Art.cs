// 用可缩放矢量路径绘制白色小幽灵及其轻盈的星轨。
static partial class Px
{
    // 返回指定尺寸的幽灵图像，badge 控制渐变底座，sleep 控制眼睛和表情。
    static Image Ghost(double size, bool badge = false, bool sleep = false)
    {
        var art = new DrawingGroup();
        using (var c = art.Open())
        {
            c.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 120, 120));
            if (badge)
                c.DrawRoundedRectangle(Gradient(Sky ? "#7DCBFF" : "#C394FF", Sky ? "#356BEE" : "#6941E2"), null,
                                       new Rect(0, 0, 120, 120), 31, 31);
            else
            {
                c.PushTransform(new ScaleTransform(1.12, 1.12, 60, 60));
            }
            var body = Geometry.Parse(
                "M10,66 C19,65 29,56 34,43 C40,23 54,14 74,15 C97,16 110,33 108,55 C107,74 93,91 76,99 Q67,102 70,91 " +
                "Q55,105 44,103 Q34,102 42,91 Q22,100 14,92 Q10,88 22,81 Q30,76 27,74 Q8,75 10,66Z");
            c.PushTransform(new TranslateTransform(0, 4));
            c.DrawGeometry(Paint("#423F1AA2"), null, body);
            c.Pop();
            c.DrawGeometry(Gradient("White", "#FAFAFF", "#D9DAFF"), new Pen(Paint("White"), 1.6), body);
            c.DrawGeometry(Paint("#CEFFFFFF"), null, Geometry.Parse("M52,29 Q76,7 97,32 Q83,22 66,27 Q46,37 52,29"));
            c.DrawGeometry(Gradient("#F7F8FF", "#CDC9FA"), null,
                           Geometry.Parse("M54,59 Q38,52 33,57 Q30,67 50,73 Q62,75 54,59"));
            foreach (var x in new[] { 70, 91 })
            {
                if (!sleep)
                {
                    c.DrawEllipse(Paint("#3C297E"), null, new P(x, 49), 5.2, 9);
                    c.DrawEllipse(Brushes.White, null, new P(x - 1, 45), 1.75, 2.1);
                }
                else
                    c.DrawGeometry(
                        null,
                        new Pen(Paint("#42357F"), 3.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round },
                        Geometry.Parse($"M{x-5},48 q5,6 10,0"));
                c.DrawEllipse(Paint("#FFB6D6"), null, new P(x == 70 ? 60 : 99, 61), 5.2, 2.9);
            }
            c.DrawGeometry(null,
                           new Pen(Paint("#563E99"), 2.3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round },
                           Geometry.Parse("M77,60 Q80,64 84,60"));
            if (!badge)
                c.Pop();
        }
        return new Image { Width = size, Height = size, Source = new DrawingImage(art) };
    }
    // 按预设尺寸写入含 PNG 图层的 ICO，供 Windows EXE 与托盘共同使用。
    static void MakeIcon(string path)
    {
        int[] sizes = { 16, 24, 32, 48, 64, 128, 256 };
        var blobs =
            sizes.Select(n => Png(Draw(n, n, c => c.DrawImage(Ghost(n, true).Source, new Rect(0, 0, n, n))))).ToArray();
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write((short)0);
        writer.Write((short)1);
        writer.Write((short)sizes.Length);
        int offset = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++)
        {
            writer.Write((byte)sizes[i]);
            writer.Write((byte)sizes[i]);
            writer.Write((short)0);
            writer.Write((short)1);
            writer.Write((short)32);
            writer.Write(blobs[i].Length);
            writer.Write(offset);
            offset += blobs[i].Length;
        }
        foreach (var blob in blobs)
            writer.Write(blob);
    }
    // 为指定元素施加轻微上下漂浮，禁用动效时保持静止。
    static void Float(UIElement el, double depth)
    {
        if (!Animated)
            return;
        var t = new TranslateTransform();
        el.RenderTransform = t;
        t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-depth, depth, TimeSpan.FromSeconds(2.2)) {
            AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        });
    }
    // 绘制分层山景、取景线和取景灵猫，插画与按钮独立排版，无外部图像依赖。
    static Viewbox Landscape()
    {
        var art = new DrawingGroup();
        using (var c = art.Open())
        {
            var bg = new Rect(0, 0, 350, 180);
            c.PushClip(new RectangleGeometry(bg, 15, 15));
            c.DrawRectangle(Dark  ? Gradient("#171C47", "#514684", "#B790CF")
                            : Sky ? Gradient("#58AEF9", "#ABCFFC", "#FFE3C0")
                                  : Gradient("#8685F6", "#D8BBFF", "#FFDDBD"),
                            null, bg);
            var sun = new P(256, 65);
            c.DrawEllipse(Paint("#28FFFFFF"), null, sun, 56, 56);
            c.DrawEllipse(Gradient("#FFF8D7", "#FFE2BE"), null, sun, 36, 36);
            var rng = new Random(72);
            for (int i = 0; i < 38; i++)
            {
                double size = .45 + rng.NextDouble();
                c.DrawEllipse(Paint("#AEFFFFFF"), null, new P(rng.Next(345), rng.Next(88)), size, size);
            }
            // 山脊用贝塞尔曲线叠出远近，颜色随三个主题变化。
            void Ridge(string shape, string a, string b) => c.DrawGeometry(Gradient(a, b), null, Geometry.Parse(shape));
            Ridge("M0 88 Q35 65 81 94 L133 70 Q155 65 209 106 L272 90 L355 52 V185 H0Z", Sky ? "#7AADEC" : "#9984E1",
                  Sky ? "#B4D8FF" : "#EDB9E0");
            Ridge("M0 95 Q62 52 127 117 Q157 132 211 115 T355 71 V185 H0Z", Sky ? "#3886DB" : "#7663CD",
                  Sky ? "#92CBFF" : "#BE94E1");
            Ridge("M0 104 C50 78 111 140 168 146 C215 148 280 104 355 100 L355 188 H0Z", Sky ? "#2D66BD" : "#554BB5",
                  Sky ? "#609DF7" : "#9772D4");
            Ridge("M0 137 Q33 111 116 155 T248 144 T355 120 V186 H0Z", Sky ? "#254989" : "#403683",
                  Sky ? "#3479CE" : "#5944AA");
            var line = new Pen(Paint("#EAFFFFFF"), 2.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round,
                                                          LineJoin = PenLineJoin.Round };
            c.DrawGeometry(null, line, Geometry.Parse("M43 48 V28 H63 M286 28 H306 V48 M43 132 V152 H63 M286 152 H306 V132"));
            Familiar.Illustration(c, Pose.Snap, new Rect(81, 4, 187, 174));
            foreach (var pt in new[] { new P(77, 94), new P(222, 31), new P(266, 116) })
            {
                c.PushTransform(new TranslateTransform(pt.X, pt.Y));
                c.DrawGeometry(Brushes.White, null, Geometry.Parse("M0 -9 Q1 -1 8 0 Q1 1 0 9 Q-1 1 -8 0 Q-1 -1 0 -9"));
                c.Pop();
            }
            c.Pop();
        }
        return new Viewbox { Child = new Image { Source = new DrawingImage(art), Width = 350, Height = 180 },
                             Stretch = Stretch.Uniform, Margin = new Thickness(0, 10, 12, 10), IsHitTestVisible = false };
    }
}
