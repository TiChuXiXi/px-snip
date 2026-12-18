// 冻结画面处理管线。保留画笔轨迹和图像效果参数，每次重开工程都从原始像素生成。
static partial class Px
{
    sealed class Dab
    {
        public bool Erase;
        public double Radius;
        public List<P> Points = new();
    }
    // 读取指定点的双线性内插像素，处理反向映射和半透明边缘，写入独立目标数组。
    static void Interpolate(byte[] src, int w, int h, double u, double v, byte[] dst, int i)
    {
        u = Clamp(u, 0, w - 1);
        v = Clamp(v, 0, h - 1);
        int x = (int)u, y = (int)v;
        int a = (y * w + x) * 4, b = x + 1 < w ? a + 4 : a, c = y + 1 < h ? a + w * 4 : a, d = c + b - a;
        double fx = u - x, fy = v - y;
        double aa = (1 - fx) * (1 - fy) * src[a + 3], ab = fx * (1 - fy) * src[b + 3], ac = (1 - fx) * fy * src[c + 3],
               ad = fx * fy * src[d + 3];
        double alpha = aa + ab + ac + ad;
        dst[i + 3] = (byte)Math.Round(alpha);
        for (int k = 0; k < 3; k++)
            dst[i + k] =
                alpha < .5
                    ? (byte)0
                    : (byte)Math.Round((src[a + k] * aa + src[b + k] * ab + src[c + k] * ac + src[d + k] * ad) / alpha);
    }
    // 按一段轨迹推挤局部网格或柔和擦除透明度。只复制受影响的小矩形，避免每个采样点复制全图。
    static void StrokePixels(byte[] pixels, int w, int h, P from, P to, double radius, bool erase)
    {
        var direction = to - from;
        int samples = (int)Clamp(Math.Ceiling(direction.Length / Math.Max(2, radius * .25)), 1, 900);
        double r = Clamp(radius, 1, 720);
        var step = direction / samples;
        for (int s = 1; s <= samples; s++)
        {
            var at = from + step * s;
            int x0 = Math.Max(0, (int)(at.X - r - 2)), x1 = Math.Min(w, (int)Math.Ceiling(at.X + r + 2));
            int y0 = Math.Max(0, (int)(at.Y - r - 2)), y1 = Math.Min(h, (int)Math.Ceiling(at.Y + r + 2));
            int sw = x1 - x0, sh = y1 - y0;
            if (sw <= 0 || sh <= 0)
                continue;
            byte[] src = null;
            if (!erase)
            {
                src = new byte[sw * sh * 4];
                for (int row = 0; row < sh; row++)
                    Buffer.BlockCopy(pixels, ((y0 + row) * w + x0) * 4, src, row * sw * 4, sw * 4);
            }
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    double dx = x - at.X, dy = y - at.Y, t = (dx * dx + dy * dy) / (r * r);
                    if (t >= 1)
                        continue;
                    int i = (y * w + x) * 4;
                    if (erase)
                    {
                        pixels[i + 3] = (byte)(pixels[i + 3] * Clamp((t - .67) / .33, 0, 1));
                        if (pixels[i + 3] == 0)
                            pixels[i] = pixels[i + 1] = pixels[i + 2] = 0;
                    }
                    else
                    {
                        double weight = Math.Pow(1 - t, 2) * .83;
                        Interpolate(src, sw, sh, x - x0 - step.X * weight, y - y0 - step.Y * weight, pixels, i);
                    }
                }
        }
    }
    // 在指定图上重放有效画笔，scale 决定预览映射，返回新冻结位图，原图不变。
    static Bmp Replay(Bmp b, IEnumerable<Dab> strokes, double scale = 1)
    {
        var raw = Raw(b);
        foreach (var stroke in strokes)
        {
            P prior = new();
            for (int i = 0; i < stroke.Points.Count; i++)
            {
                var pt = stroke.Points[i];
                pt = new P(pt.X * scale, pt.Y * scale);
                if (i == 0)
                    prior = pt;
                if (stroke.Erase || i > 0)
                    StrokePixels(raw, b.PixelWidth, b.PixelHeight, prior, pt, stroke.Radius * scale, stroke.Erase);
                prior = pt;
            }
        }
        return Bitmap(b.PixelWidth, b.PixelHeight, raw);
    }
    // 输入原图、效果编号、中心和强度，返回具有离散镜框或消失点的副本。
    static Bmp Warp(Bmp b, int mode, int x, int y, int value)
    {
        if (mode == 0 || mode is 19 or 20)
            return b;
        if (mode <= 18)
            return Fx(b, mode, x, y, value);
        int w = b.PixelWidth, h = b.PixelHeight;
        var src = Raw(b);
        var dst = new byte[src.Length];
        double ox = Clamp((double)x / w, .05, .95), oy = Clamp((double)y / h, .05, .95),
               fraction = Clamp(value / 100.0, .01, 1);
        System.Threading.Tasks.Parallel.For(
            0, h, new ParallelOptions { MaxDegreeOfParallelism = 4 },
            row =>
            {
                for (int col = 0; col < w; col++)
                {
                    double u = (col + .5) / w, v = (row + .5) / h;
                    int i = (row * w + col) * 4;
                    if (mode == 21)
                    {
                        double scale = .28 + fraction * .49;
                        int layer = 0;
                        while (layer < 14)
                        {
                            double a = ox + (u - ox) / scale, z = oy + (v - oy) / scale;
                            if (a < 0 || a >= 1 || z < 0 || z >= 1)
                                break;
                            u = a;
                            v = z;
                            layer++;
                        }
                        if (layer > 0 && (u < .012 || v < .012 || u > .988 || v > .988))
                        {
                            dst[i] = dst[i + 1] = dst[i + 2] = 246;
                            dst[i + 3] = 255;
                            continue;
                        }
                    }
                    else if (mode == 22)
                    {
                        double yaw = (ox - .5) * 1.35 * fraction, pitch = (oy - .5) * 1.35 * fraction;
                        double denominator =
                            1 - Math.Abs(yaw) * .5 - Math.Abs(pitch) * .5 + yaw * (u - .5) + pitch * (v - .5);
                        if (denominator <= .05)
                            continue;
                        u = .5 + (u - .5) / denominator;
                        v = .5 + (v - .5) / denominator;
                        if (u < 0 || v < 0 || u > 1 || v > 1)
                            continue;
                    }
                    else if (mode == 23)
                    {
                        double edge = .5 + .17 * Math.Sin(col * .042) + .17 * Math.Sin(col * .197) +
                                      .07 * Math.Cos(col * 1.71) + .09 * Math.Cos(col * .008);
                        double border = h * (.025 + .13 * fraction) * edge;
                        if (row < border || row >= h - border * .83)
                            continue;
                        if (row < border + 2 || row >= h - border * .83 - 2)
                        {
                            dst[i] = dst[i + 1] = dst[i + 2] = dst[i + 3] = 255;
                            continue;
                        }
                    }
                    Interpolate(src, w, h, u * w - .5, v * h - .5, dst, i);
                }
            });
        return Bitmap(w, h, dst);
    }
    // 使用分离式滑动窗口进行三次低通滤波。耗时与半径无关，单次读取固定数量的通道样本。
    static Bmp Blur(Bmp b, int radius)
    {
        if (radius < 1)
            return b;
        int w = b.PixelWidth, h = b.PixelHeight;
        var bytes = Raw(b);
        var tmp = new byte[bytes.Length];
        int r = (int)Clamp(radius * .6, 1, 128);
        // 一次横向或纵向盒式滤波，边缘复制最外像素。
        void Pass(int n, int lines, int stride, int pitch, byte[] source, byte[] target)
        {
            Parallel.For(0, lines, new ParallelOptions { MaxDegreeOfParallelism = 4 },
                         k =>
                         {
                             for (int channel = 0; channel < 4; channel++)
                             {
                                 int start = k * pitch + channel;
                                 int sum = source[start] * (r + 1);
                                 for (int a = 1; a <= r; a++)
                                     sum += source[start + Math.Min(a, n - 1) * stride];
                                 for (int j = 0; j < n; j++)
                                 {
                                     target[start + j * stride] = (byte)((sum + r) / (2 * r + 1));
                                     sum += source[start + Math.Min(n - 1, j + r + 1) * stride] -
                                            source[start + Math.Max(0, j - r) * stride];
                                 }
                             }
                         });
        }
        for (int i = 0; i < 3; i++)
        {
            Pass(w, h, 4, w * 4, bytes, tmp);
            Pass(h, w, w * 4, 4, tmp, bytes);
        }
        return Bitmap(w, h, bytes);
    }
}