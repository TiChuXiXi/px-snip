// 图像美化合成器。每个样式以原图像素和内边距计算画幅，手绘装饰与设备外壳独立于程序主题。
static partial class Px
{
    static readonly string[] CardStyles = { "取色明信片", "深海胶片", "浏览器窗口", "手机样机", "拍立得",  "纯净渐变",
                                            "毛玻璃",     "扩散背景", "立体倾斜",   "手绘贴纸", "纸胶带",  "图钉",
                                            "桌面窗口",   "平板样机", "显示器样机", "撕纸边缘", "画廊边框" };
    // 传入源图、样式、留白、文字和选中色卡，返回真实扁平合成副本。模糊采样仅处理缩小的背景副本。
    static Bmp ComposeFrame(Bmp b, int style, int gap, string caption, string start, string end)
    {
        int w = b.PixelWidth, h = b.PixelHeight;
        double u = Clamp(Math.Max(w, h) / 920.0, .18, 4);
        int pad = Math.Max(2, (int)Math.Round(Math.Max(style == 14 ? 46 : 28, gap) * u));
        int head = style == 12 ? (int)(39 * u) : 0;
        int bottom = style == 14 ? (int)(126 * u) : 0;
        int W = w + pad * 2, H = h + pad * 2 + head + bottom;
        var page = new Rect(0, 0, W, H);
        var frame = new Rect(pad, pad, w, h + head);
        var pic = new Rect(pad, pad + head, w, h);
        var center = Center(frame);
        var background = style is 6 or 7 ? Blur(Resize(b, Math.Min(1, 550.0 / Math.Max(w, h))), 28) : null;
        var image = style == 8 ? Warp(b, 22, (int)(.83 * w), (int)(.31 * h), 74) : style == 15 ? Warp(b, 23, 0, 0, 82) : b;
        return Draw(
            W, H,
            c =>
            {
                c.DrawRectangle(Gradient(start, end), null, page);
                if (background != null)
                {
                    c.DrawImage(background, page);
                    c.DrawRectangle(Paint(style == 6 ? "#55C7BDE5" : "#40FFFFFF"), null, page);
                }
                double r = style is 10 or 11 or 15 or 16 ? 0 : style == 13 ? 24 * u : 12 * u;
                if (style == 6)
                {
                    var glass = frame;
                    glass.Inflate(16 * u, 16 * u);
                    c.DrawRoundedRectangle(Gradient("#A5FFFFFF", "#30FFFFFF", "#80DDF1FF"),
                                           new Pen(Paint("#EEFFFFFF"), 1.7 * u), glass, r + 12 * u, r + 12 * u);
                }
                if (style == 14)
                {
                    var neck = new Rect(center.X - 46 * u, frame.Bottom + 15 * u, 92 * u, 80 * u);
                    c.DrawRoundedRectangle(Gradient("#726F83", "#CCCBD7", "#8C8B9D"), null, neck, 8 * u, 8 * u);
                    c.DrawRoundedRectangle(Gradient("#CACBD4", "#FCFCFF", "#9D9EAA"), null,
                                           new Rect(center.X - 124 * u, frame.Bottom + 85 * u, 248 * u, 13 * u), 6 * u,
                                           6 * u);
                    c.DrawRoundedRectangle(Gradient("#D0CFD6", "#F9F8FB"), new Pen(Paint("#AAABB0"), u),
                                           new Rect(frame.Left - 16 * u, frame.Bottom - 21 * u, frame.Width + 32 * u, 66 * u),
                                           13 * u, 13 * u);
                    c.DrawEllipse(Paint("#888693"), null, new P(center.X, frame.Bottom + 29 * u), 4 * u, 4 * u);
                }
                if (style is 13 or 14)
                {
                    var bezel = frame;
                    bezel.Inflate(15 * u, 15 * u);
                    c.DrawRoundedRectangle(Gradient("#323344", "#080812", "#2E303A"), new Pen(Paint("#64657B"), 2 * u), bezel,
                                           r + 12 * u, r + 12 * u);
                    c.DrawEllipse(Paint("#48435F"), null, new P(center.X, frame.Y - 8 * u), 3.3 * u, 3.3 * u);
                    c.DrawEllipse(Paint("#7360BA"), null, new P(center.X, frame.Y - 8 * u), 1.45 * u, 1.45 * u);
                }
                // 倾斜与撕纸只按实际透明蒙版投影，避免出现矩形底板遮住缺口。
                if (style == 8 || style == 15)
                {
                    c.PushOpacityMask(new ImageBrush(image) { Stretch = Stretch.Fill });
                    c.DrawRectangle(Paint("#45342657"), null, new Rect(pic.X, pic.Y + 10 * u, pic.Width, pic.Height));
                    c.Pop();
                }
                else
                {
                    for (int i = 12; i > 0; i--)
                    {
                        var halo = frame;
                        halo.Inflate(i * u, i * u);
                        halo.Offset(0, 6 * u);
                        c.DrawRoundedRectangle(Paint("#05241940"), null, halo, r + i * u, r + i * u);
                    }
                }
                if (style == 12)
                {
                    c.DrawRoundedRectangle(Paint("#F8F9FF"), null, frame, r, r);
                    double x = frame.Right - 21 * u, y = frame.Top + 19 * u;
                    var line = new Pen(Paint("#383849"), 1.4 * u);
                    c.DrawLine(line, new P(x - 6 * u, y - 6 * u), new P(x + 6 * u, y + 6 * u));
                    c.DrawLine(line, new P(x + 6 * u, y - 6 * u), new P(x - 6 * u, y + 6 * u));
                    c.DrawRectangle(null, line, new Rect(x - 47 * u, y - 5 * u, 10 * u, 10 * u));
                    c.DrawLine(line, new P(x - 89 * u, y), new P(x - 77 * u, y));
                    var title = TextRun(caption, 14 * u, Paint("#272341"));
                    title.MaxTextWidth = Math.Max(12, w - 160 * u);
                    title.MaxLineCount = 1;
                    title.Trimming = TextTrimming.CharacterEllipsis;
                    c.DrawText(title, new P(frame.Left + 18 * u, frame.Top + 10 * u));
                }
                if (style == 16)
                {
                    var panel = frame;
                    panel.Inflate(21 * u, 21 * u);
                    c.DrawRectangle(Brushes.White, new Pen(Paint("#312D3B"), 7 * u), panel);
                    c.DrawRectangle(null, new Pen(Paint("#D6D3E0"), u), frame);
                }
                if (style == 9)
                    c.DrawRoundedRectangle(Brushes.White, new Pen(Brushes.White, 14 * u), frame, r, r);
                c.PushClip(new RectangleGeometry(pic, r, r));
                c.DrawImage(image, pic);
                c.Pop();
                if (style == 10)
                    foreach (var sign in new[] { -1, 1 })
                    {
                        var at = sign < 0 ? frame.TopLeft : frame.BottomRight;
                        c.PushTransform(new RotateTransform(-33, at.X, at.Y));
                        var tape = new Rect(at.X - 51 * u, at.Y - 14 * u, 102 * u, 28 * u);
                        c.DrawRectangle(Paint("#D2FFF3B8"), new Pen(Paint("#97FAD48C"), u), tape);
                        for (int i = 0; i < 12; i++)
                            c.DrawLine(new Pen(Paint("#80F0B68A"), 2 * u), new P(tape.X + (i * 8 + 3) * u, tape.Y),
                                       new P(tape.X + i * 8 * u, tape.Bottom));
                        c.Pop();
                    }
                if (style == 11)
                    foreach (var pos in new[] { new P(frame.X + 26 * u, frame.Y + 10 * u),
                                                new P(frame.Right - 26 * u, frame.Y + 10 * u) })
                    {
                        c.DrawEllipse(Paint("#4F1D1132"), null, pos + new Vector(4 * u, 7 * u), 14 * u, 7 * u);
                        c.DrawLine(new Pen(Paint("#5C5469"), 3 * u), pos, pos - new Vector(6 * u, 13 * u));
                        var brush =
                            new RadialGradientBrush(Col("#FFB1A0"), Col("#BE3058")) { GradientOrigin = new P(.26, .15) };
                        c.DrawEllipse(brush, null, pos - new Vector(6 * u, 13 * u), 12 * u, 12 * u);
                    }
                if (style == 9)
                {
                    foreach (var sign in new[] { -1, 1 })
                    {
                        var p = sign < 0 ? frame.BottomLeft : frame.TopRight;
                        var star = PathOf(Enumerable.Range(0, 10).Select(i =>
                                                                         {
                                                                             double a = Math.PI * i / 5 - .36;
                                                                             return p + new Vector(Math.Cos(a), Math.Sin(a)) *
                                                                                            (i % 2 == 0 ? 29 : 14) * u;
                                                                         }),
                                          true);
                        c.DrawGeometry(Paint(sign < 0 ? "#FFBE67" : "#F379A7"),
                                       new Pen(Brushes.White, u * 6) { LineJoin = PenLineJoin.Round }, star);
                        c.DrawGeometry(null, new Pen(Paint("#62316F"), u * 2) { LineJoin = PenLineJoin.Round }, star);
                    }
                }
            });
    }
}