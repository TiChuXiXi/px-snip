// 教程顺序和布局只修改编排副本。文字、图中序号、动图按同一列表生成。
static partial class Px
{
    static readonly string[] GuideStyles = { "保留原样", "极简", "标准", "聚焦", "局部放大", "产品介绍", "问题反馈" };
    // 返回实际编号顺序的可见步骤，独立于普通对象的叠放层次。
    static List<Mark> OrderedSteps(Doc d) => d.Items.Where(m => m.Step && !m.Hidden).OrderBy(m => m.Number).ToList();
    // 将步骤插入或移到目标位置，重写操作副本序号，普通对象的层序保持不变。
    static void ArrangeStep(Doc d, Mark m, int at)
    {
        var steps = OrderedSteps(d);
        steps.Remove(m);
        if (!d.Items.Contains(m))
            d.Items.Add(m);
        steps.Insert((int)Clamp(at, 0, steps.Count), m);
        for (int i = 0; i < steps.Count; i++)
        {
            steps[i].Number = i + 1;
            steps[i].Series = "";
        }
        d.S.Auto = true;
        d.S.Start = 1;
        d.S.Format = "数字";
        d.S.Prefix = "";
    }
    // 在锚点四周选取一个遮挡最少的气泡位置，惩罚盖住目标、越界、遮住其他步骤等情况。
    static void PositionBubble(Doc d, Mark m)
    {
        Rect size = m.Bounds();
        double width = size.Width, height = size.Height, pad = m.Size * 1.8 + 15;
        double best = double.PositiveInfinity;
        var blocked = d.Items.Where(t => !t.Hidden && t != m).Select(t => t.Bounds()).ToArray();
        foreach (var v in new[] { new Vector(64, -70 - height * .5), new Vector(64, 56),
                                  new Vector(-width - 50, -70 - height * .5), new Vector(-width - 50, 56),
                                  new Vector(-width * .5, -height - 65), new Vector(-width * .5, 70),
                                  new Vector(86, -height * .5), new Vector(-width - 65, -height * .5) })
        {
            double left = Clamp(m.X + v.X, pad, Math.Max(pad, d.W - width - 7));
            double top = Clamp(m.Y + v.Y, 7, Math.Max(7, d.H - height - 7));
            var r = new Rect(left - pad, top, width + pad, height);
            double cost = (Center(r) - m.A).Length;
            var target = new Rect(m.X - m.Size * 2, m.Y - m.Size * 2, m.Size * 4, m.Size * 4);
            if (target.IntersectsWith(r))
                cost += 1e7;
            foreach (var other in blocked)
            {
                var hit = Rect.Intersect(other, r);
                if (!hit.IsEmpty)
                    cost += hit.Width * hit.Height;
            }
            if (cost < best)
            {
                m.U = left + 13;
                m.V = top + 8;
                best = cost;
            }
        }
    }
    // 复制工程，整理编号、隐藏层及预设。原工程及其分组、颜色保持原状。
    static Doc GuideScene(Doc original, string style, int next)
    {
        var d = Doc.Open(original.Base, original.State());
        d.Items.RemoveAll(m => m.Hidden);
        var steps = OrderedSteps(d);
        d.S.Start = next;
        d.S.Auto = true;
        d.S.Format = "数字";
        d.S.Prefix = "";
        for (int i = 0; i < steps.Count; i++)
        {
            var m = steps[i];
            m.Series = "";
            m.Number = i + next;
            if (style == "保留原样")
                continue;
            m.Color = style switch { "极简" => "#30394B",     "问题反馈" => "#C83243", "产品介绍" => "#1257CA",
                                     "局部放大" => "#007A78", "聚焦" => "#8043D5",
                                     _ => "#6142CD" };
            m.LocalZoom = style == "局部放大";
            if (m.LocalZoom)
            {
                m.Zoom = 2.25;
                m.Shape = "圆";
            }
            if (style == "问题反馈" && m.Kind == "教程")
                m.Variant = "警告";
            if (style == "产品介绍" && m.Kind == "教程")
                m.Variant = "便签";
            // 纯序号没有自带光区。聚焦或放大时为它加独立的局部光区。
            if ((style == "聚焦" || m.LocalZoom) && m.Kind != "教程")
            {
                double r = 2 * m.Size;
                d.Items.Insert(0,
                               new Mark { Kind = "聚光", X = m.X - r, Y = m.Y - r, U = m.X + r, V = m.Y + r, Color = m.Color,
                                          LocalZoom = m.LocalZoom, Zoom = m.Zoom, Shape = "圆", Width = 2 });
            }
        }
        if (style != "保留原样")
        {
            d.S.Darkness = style switch { "极简" => 0, "聚焦" => 67, "产品介绍" => 20, "问题反馈" => 40,
                                          _ => 32 };
            d.S.Gray = style == "聚焦";
            d.S.BackBlur = style == "聚焦" ? 3 : 0;
            d.S.Glow = style == "产品介绍" ? 6 : 0;
            d.S.Outline = style == "问题反馈" || style == "局部放大";
            d.S.Feather = style == "极简" ? 0 : 14;
        }
        return d;
    }
    // 通过模态预览点选新目标，输入说明后插入指定位置。放弃时不修改列表。
    static bool InsertStep(Window owner, Doc d, int at)
    {
        var w = new Shell(L("选择步骤目标", "Choose step target"), 930, 640) { Owner = owner };
        var input = Input("");
        var preview = GuideScene(d, "保留原样", 1).Render();
        var area = new Image { Source = preview, Stretch = Stretch.Uniform, Cursor = Cursors.Cross };
        var overlay = new Canvas { IsHitTestVisible = false };
        var target = Box(null, "#55FFFFFF", 17, 0, Accent);
        target.Width = target.Height = 34;
        target.BorderThickness = new Thickness(3);
        overlay.Children.Add(target);
        var grid = Layer(area, overlay);
        grid.Background = Paint(Pane);
        P p = new P(d.W / 2, d.H / 2);
        // 将提示圈限定在图像内，并在用户调整窗口时跟随同一源坐标。
        void Locate()
        {
            double k = Math.Min(grid.ActualWidth / d.W, grid.ActualHeight / d.H);
            Canvas.SetLeft(target, (grid.ActualWidth - d.W * k) * .5 + p.X * k - 17);
            Canvas.SetTop(target, (grid.ActualHeight - d.H * k) * .5 + p.Y * k - 17);
        }
        grid.SizeChanged += (o, e) => Locate();
        grid.MouseLeftButtonDown += (o, e) =>
        {
            P a = e.GetPosition(grid);
            double k = Math.Min(grid.ActualWidth / d.W, grid.ActualHeight / d.H);
            p = new P(Clamp((a.X - grid.ActualWidth * .5) / k + d.W * .5, 0, d.W - 1),
                      Clamp((a.Y - grid.ActualHeight * .5) / k + d.H * .5, 0, d.H - 1));
            Locate();
            input.Focus();
        };
        // 确认后才生成真实对象，避免空步骤影响后续页。
        void Commit()
        {
            if (string.IsNullOrWhiteSpace(input.Text))
            {
                input.Focus();
                return;
            }
            var step = new Mark {
                Kind = "教程", Text = input.Text.Trim(), X = p.X, Y = p.Y, Size = Clamp(Math.Min(d.W, d.H) * .041, 12, 26),
                Color = Accent
            };
            PositionBubble(d, step);
            ArrangeStep(d, step, at);
            w.DialogResult = true;
        }
        input.MaxLength = 500;
        input.KeyDown += (o, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Commit();
            }
        };
        Docked(w.Host,
               Pad(Txt(L("在图片上点击目标，再输入这一步的说明。", "Click a target on the image and enter its instructions."),
                       14, Muted),
                   20, 0, 20, 10),
               Dock.Top);
        Docked(w.Host, Pad(Pair(input, Btn(L("插入步骤", "Insert step"), Commit, "加", true)), 20, 14, 20, 20), Dock.Bottom);
        w.Host.Children.Add(Pad(grid, 20, 0, 20));
        return w.ShowDialog() == true;
    }
}