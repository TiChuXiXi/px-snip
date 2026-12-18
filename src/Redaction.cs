// 不可逆脱敏仅在新缓冲区生成，原工程保留可编辑状态。导出器只收到最终像素。
static partial class Px
{
    // 按最终画布位置保守取整并扩边。旋转遮挡覆盖整个旋转外接矩形，要求用户在预览中复核。
    static Bmp FlatRedaction(Doc doc, out int count)
    {
        count = 0;
        if (doc.Items.Any(m => !m.Hidden &&
                               (m.LocalZoom || m.Kind is "图片水印" or "图片" or "放大镜" or "模糊" or "马赛克")) ||
            doc.S.Filter is 2 or 3 or 4 or 5 or 6 or 7 or 8 or 21)
            throw new InvalidOperationException(
                L("请先移除放大镜、重复图片、模糊、马赛克和会复制局部内容的效果，再用实色遮挡。",
                  "Remove magnifiers, image layers, blur, pixelation and effects that repeat content before redaction."));
        var covers = new List<Int32Rect>();
        foreach (var m in doc.Items.Where(m => m.Kind == "遮挡" && !m.Hidden))
        {
            if (m.Area.IsEmpty || m.Area.Width <= 0 || m.Area.Height <= 0)
                continue;
            var box = m.Visual().TransformBounds(m.Area);
            box.Intersect(new Rect(0, 0, doc.W, doc.H));
            if (box.IsEmpty || box.Width <= 0 || box.Height <= 0)
                continue;
            int left = Math.Max(0, (int)Math.Floor(box.Left) - 2), top = Math.Max(0, (int)Math.Floor(box.Top) - 2);
            int right = Math.Min(doc.W, (int)Math.Ceiling(box.Right) + 2),
                bottom = Math.Min(doc.H, (int)Math.Ceiling(box.Bottom) + 2);
            covers.Add(new Int32Rect(left, top, right - left, bottom - top));
        }
        if (covers.Count == 0)
            throw new InvalidOperationException(
                L("请先在图内绘制至少一个可见的实色遮挡。", "Add at least one visible redaction area inside the image."));
        var raw = Raw(doc.Render());
        for (int i = 0; i < raw.Length; i += 4)
            if (raw[i + 3] == 0)
                raw[i] = raw[i + 1] = raw[i + 2] = 0;
        foreach (var box in covers)
        {
            for (int y = box.Y; y < box.Y + box.Height; y++)
            {
                int i = (y * doc.W + box.X) * 4;
                for (int x = 0; x < box.Width; x++, i += 4)
                {
                    raw[i] = raw[i + 1] = raw[i + 2] = 0;
                    raw[i + 3] = 255;
                }
            }
        }
        count = covers.Count;
        return Bitmap(doc.W, doc.H, raw);
    }
}