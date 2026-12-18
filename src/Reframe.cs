// 独立保留对象的图像坐标变换。像素操作仅处理底图，撤销使用原始位图引用。
static partial class Px
{
    partial class Board
    {
        // 按变换类型及目标缩放系数生成新工程；对源点、目标点、曲线节点和镜像角度进行一致的几何变换。
        public void TransformScene(string kind, double scale = 1, int dx = 0, int dy = 0, int right = 0, int bottom = 0,
                                   string color = "Transparent")
        {
            if (Working)
                return;
            var b = D.Source();
            var source = b;
            var m = Matrix.Identity;
            int w = D.W, h = D.H;
            switch (kind)
            {
            case "turn":
                m.Rotate(90);
                m.Translate(h, 0);
                b = Turn(b, 90);
                break;
            case "flip":
                m.Scale(-1, 1);
                m.Translate(w, 0);
                b = Turn(b, 0, true);
                break;
            case "vertical":
                m.Scale(1, -1);
                m.Translate(0, h);
                b = Turn(b, 0, false, true);
                break;
            case "size":
                if (scale <= 0 || scale * w > 65535 || scale * h > 65535)
                    return;
                m.Scale(scale, scale);
                b = Resize(b, scale);
                break;
            case "pad":
                if (new[] { dx, dy, right, bottom }.Any(value => value < 0 || value > 65535))
                    throw new ArgumentOutOfRangeException();
                m.Translate(dx, dy);
                b = Draw(w + dx + right, h + dy + bottom,
                         c =>
                         {
                             c.DrawRectangle(Paint(color), null, new Rect(0, 0, w + dx + right, h + dy + bottom));
                             c.DrawImage(source, new Rect(dx, dy, w, h));
                         });
                break;
            default:
                throw new ArgumentException(kind);
            }
            var next = Doc.Open(b, D.State());
            next.S.Filter = 0;
            next.S.Strokes.Clear();
            next.S.Cx = next.W / 2;
            next.S.Cy = next.H / 2;
            foreach (var item in next.Items)
            {
                var target = m.Transform(Center(item.Bounds()));
                var anchor = m.Transform(item.A);
                var sample = m.Transform(item.SamplePoint);
                if (item.Linked)
                {
                    item.SampleX = sample.X;
                    item.SampleY = sample.Y;
                }
                if (kind == "size")
                {
                    item.Width = Clamp(item.Width * scale, .1, 500);
                    item.Size = Clamp(item.Size * scale, 1, 500);
                    item.Radius = Clamp(item.Radius * scale, 0, 2048);
                    item.BorderSize = Clamp(item.BorderSize * scale, 0, 24);
                    foreach (var run in item.Runs)
                        if (run.Size > 0)
                            run.Size = Clamp(run.Size * scale, 1, 500);
                    if (!item.Typographic)
                    {
                        var r = item.Bounds();
                        PlaceObject(item, r.X, r.Y, r.Width * scale, r.Height * scale);
                    }
                }
                if (kind == "turn")
                    item.Angle = (item.Angle + 90) % 360;
                if (kind == "flip" || kind == "vertical")
                {
                    item.Mirror = !item.Mirror;
                    item.Angle = ((kind == "vertical" ? 180 : 0) - item.Angle) % 360;
                }
                var delta = target - Center(item.Bounds());
                item.Move(delta.X, delta.Y);
                if (item.Bubble)
                {
                    item.X = anchor.X;
                    item.Y = anchor.Y;
                }
            }
            // 避免过大的用户输入产生无法在下次重开的工程。
            Doc.Open(b, next.State());
            Before();
            D = next;
            Pick("选择");
            Sync(true);
        }
        // 将给定原图范围裁到图片图层，保持其他对象不变；非法输入返回 false。
        public bool ClipPhoto(Mark item, int x, int y, int w, int h)
        {
            if (item == null || item.Locked || item.Kind != "图片" || w <= 0 || h <= 0 || x < 0 || y < 0)
                return false;
            var b = item.Photo ?? Decode(Convert.FromBase64String(item.Asset));
            if (x > b.PixelWidth - w || y > b.PixelHeight - h)
                return false;
            var image = Crop(b, x, y, w, h);
            var data = Convert.ToBase64String(Png(image));
            var region = item.Area;
            var a = new P(region.X + region.Width * x / b.PixelWidth, region.Y + region.Height * y / b.PixelHeight);
            var rect = new Rect(a, new Size(region.Width * w / b.PixelWidth, region.Height * h / b.PixelHeight));
            var d = item.Visual().Transform(Center(rect)) - Center(rect);
            Before();
            item.Photo = image;
            item.Asset = data;
            PlaceObject(item, rect.X + d.X, rect.Y + d.Y, rect.Width, rect.Height);
            Sync(true);
            return true;
        }
    }
    partial class Editor
    {
        // 收集四边留白与颜色，默认透明。校验失败仅提示，绝不提交部分变换。
        void ExtendCanvas()
        {
            var input = Prompt(L("左、上、右、下、底色", "Left, top, right, bottom, color"), "32,32,32,32,Transparent");
            if (input == null)
                return;
            var args = input.Replace('，', ',').Split(',');
            int[] pad = new int[4];
            if (args.Length != 5 ||
                !Enumerable.Range(0, 4).All(i => int.TryParse(args[i], out pad[i]) && pad[i] >= 0 && pad[i] < 65536))
            {
                Dialog(L("请输入四个非负整数和背景色。", "Enter four non-negative integers and a color."));
                return;
            }
            board.TransformScene("pad", 1, pad[0], pad[1], pad[2], pad[3], args[4].Trim());
        }
    }
}