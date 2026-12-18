// 画板手势。输入只依赖图像坐标和修饰键，WPF 与自动重放共用相同的事务边界。
static partial class Px
{
    partial class Board
    {
        enum Grip
        {
            None,
            Move,
            Anchor,
            Sample,
            Rotate,
            Resize,
            Node,
            Draw,
            Box,
            Erase,
            Vertex
        }
        Grip action;
        int handle;
        Mark original;
        (Bmp image, string json) checkpoint;
        Rect initial;
        P pointer;
        double? guideX, guideY;
        bool append;
        public double CropRatio;
        public bool Working => action != Grip.None;
        public bool Placing => action == Grip.Vertex;
        public Mark BrushStyle;
        double Unit => 1 / Clamp(Math.Abs(LayoutTransform.Value.M11), .04, 15);
        // 由未旋转矩形生成顺时针控制点，奇数为边中点。
        static P[] Corners(Rect r) => new[] { r.TopLeft,     new P(Center(r).X, r.Top),
                                              r.TopRight,    new P(r.Right, Center(r).Y),
                                              r.BottomRight, new P(Center(r).X, r.Bottom),
                                              r.BottomLeft,  new P(r.Left, Center(r).Y) };
        // 输入对象，返回其局部控制点，线段和曲线均可分别移动端点。
        static P[] Nodes(Mark m) => m.Curve  ? new[] { m.A, m.Handles()[0], m.Handles()[1], m.Z }
                                    : m.Line ? new[] { m.A, m.Z }
                                    : m.Poly ? m.Trail.ToArray()
                                             : Array.Empty<P>();
        // 输入画布坐标和可选擦除模式，按真实轮廓从最上层向下检测，忽略隐藏和锁定对象。
        public Mark Hit(P p, bool erasing = false)
        {
            for (int i = D.Items.Count - 1; i >= 0; i--)
            {
                var m = D.Items[i];
                if (m.Hidden || m.Locked || erasing && !m.PenPath && !m.Poly && !m.Curve && !m.Line)
                    continue;
                if (m.Bubble && (m.A - p).Length < 9 * Unit)
                    return m;
                var q = m.Local(p);
                var box = m.Bounds();
                double tol = (erasing ? 10 : 4) * Unit;
                double width = m.Width * (m.Kind == "荧光笔" ? 5 : m.Kind == "马克笔" ? 3 : m.Kind == "喷枪" ? 6 : 1);
                box.Inflate(tol + width, tol + width);
                if (!box.Contains(q))
                    continue;
                if (m.Curve || m.PenPath || m.Poly || m.Line || m.Kind is "椭圆" or "圆")
                {
                    var g = m.StrokeGeometry();
                    if (g.StrokeContains(new Pen(Brushes.Black, width + tol * 2) { StartLineCap = PenLineCap.Round,
                                                                                   EndLineCap = PenLineCap.Round },
                                         q) ||
                        (m.Fill || m.ShapedLight || m.Kind is "椭圆" or "圆" or "多边形") && g.FillContains(q) ||
                        (m.A - q).Length <= tol + width)
                        return m;
                    continue;
                }
                return m;
            }
            return null;
        }
        // 解析编辑柄，返回操作和索引。优先独立锚点与路径节点，避免小物件上遮挡主体。
        (Grip op, int index) Locate(P p)
        {
            var m = Current;
            if (m == null || Selected.Count != 1 || m.Locked || m.Hidden)
                return (Grip.None, -1);
            if (m.Bubble && (m.A - p).Length < 9 * Unit)
                return (Grip.Anchor, 0);
            if (m.Kind == "放大镜" && (m.SamplePoint - p).Length < 8 * Unit)
                return (Grip.Sample, 0);
            var r = m.Bounds();
            var q = m.Local(p);
            var handles = Corners(r);
            if ((q - (handles[1] - new Vector(0, 24 * Unit))).Length < 8 * Unit)
                return (Grip.Rotate, 0);
            var nodes = Nodes(m);
            for (int i = 0; i < nodes.Length; i++)
                if ((nodes[i] - q).Length <= 7 * Unit)
                    return (Grip.Node, i);
            if (m.Line || m.Curve || m.Kind is "水印" or "图片水印")
                return (Grip.None, -1);
            for (int i = 0; i < 8; i++)
                if ((i % 2 == 0 || !m.Typographic && Math.Min(r.Width, r.Height) > 28 * Unit) &&
                    (handles[i] - q).Length < 6 * Unit)
                    return (Grip.Resize, i);
            return (Grip.None, -1);
        }
        // 绘制导出前的实时辅助层；控件按屏幕尺寸配置，旋转时与图形一起旋转。
        protected override void OnRender(DrawingContext c)
        {
            D.PaintScene(c);
            var solid = new Pen(Paint(Accent), 1.45 * Unit);
            var line = new Pen(Paint(Accent), Unit) { DashStyle = DashStyles.Dash };
            var guide = new Pen(Paint("#E63EA0"), Unit);
            // 在局部画布点绘制控制柄，圆形表示可独立移动的目标点。
            void Dot(P p, bool round = false)
            {
                double size = 4 * Unit;
                if (round)
                    c.DrawEllipse(Brushes.White, solid, p, size * 1.22, size * 1.22);
                else
                    c.DrawRoundedRectangle(Brushes.White, solid,
                                           new Rect(p - new Vector(size, size), new Size(size * 2, size * 2)), Unit * 1.6,
                                           Unit * 1.6);
            }
            if (guideX.HasValue)
                c.DrawLine(guide, new P(guideX.Value, 0), new P(guideX.Value, D.H));
            if (guideY.HasValue)
                c.DrawLine(guide, new P(0, guideY.Value), new P(D.W, guideY.Value));
            if (ToolName == "选择")
                foreach (var m in Selected.Where(m => !m.Hidden))
                {
                    var r = m.Bounds();
                    var h = Corners(r);
                    c.PushTransform(m.Visual());
                    if (!m.Line && !m.Curve)
                        c.DrawRectangle(null, line, r);
                    if (!m.Locked && Selected.Count == 1)
                    {
                        var pivot = h[1] - new Vector(0, 24 * Unit);
                        c.DrawLine(solid, h[1], pivot);
                        Dot(pivot, true);
                        if (!m.Line && !m.Curve && m.Kind is not("水印" or "图片水印"))
                            for (int i = 0; i < 8; i++)
                                if (i % 2 == 0 || !m.Typographic && Math.Min(r.Width, r.Height) > 28 * Unit)
                                    Dot(h[i]);
                        var n = Nodes(m);
                        if (m.Curve)
                        {
                            c.DrawLine(line, n[0], n[1]);
                            c.DrawLine(line, n[2], n[3]);
                        }
                        foreach (var pt in n)
                            Dot(pt, true);
                    }
                    c.Pop();
                    if (!m.Locked && m.Bubble)
                        Dot(m.A, true);
                    if (!m.Locked && m.Kind == "放大镜")
                        Dot(m.SamplePoint, true);
                }
            if (Placing)
            {
                foreach (var pt in active.Trail)
                    Dot(pt, true);
                c.DrawLine(line, active.Trail.Last(), pointer);
                if (active.Kind != "折线")
                    c.DrawLine(line, pointer, active.Trail[0]);
            }
            if (Cropping is Rect area)
            {
                if (ToolName == "裁剪")
                {
                    var outside = Geometry.Combine(new RectangleGeometry(new Rect(0, 0, D.W, D.H)),
                                                   new RectangleGeometry(area), GeometryCombineMode.Exclude, null);
                    c.DrawGeometry(Paint("#820C0C18"), null, outside);
                    var gridPen = new Pen(Paint("#A5FFFFFF"), Unit);
                    for (int i = 1; i <= 2; i++)
                    {
                        double x = area.X + area.Width * i / 3, y = area.Y + area.Height * i / 3;
                        c.DrawLine(gridPen, new P(x, area.Top), new P(x, area.Bottom));
                        c.DrawLine(gridPen, new P(area.Left, y), new P(area.Right, y));
                    }
                }
                c.DrawRectangle(boxing && ToolName != "裁剪" ? Paint("#247042ED") : null, solid, area);
                var t = TextRun($"{(int)area.Width} × {(int)area.Height}", 14 * Unit, Brushes.White);
                c.DrawRoundedRectangle(Paint("#DF211A39"), null,
                                       new Rect(area.X, area.Y, t.Width + 12 * Unit, t.Height + 5 * Unit), 4 * Unit,
                                       4 * Unit);
                c.DrawText(t, new P(area.X + 6 * Unit, area.Y + 2 * Unit));
            }
        }
        // 保存一次可撤回手势的起点，不清空现有重做栈。仅在实际发生变化后提交。
        void Checkpoint()
        {
            if (checkpoint.json == null)
                checkpoint = (D.Base, D.State());
        }
        // 将按下坐标、组合键和点击次数转换为操作，返回是否应拦截外层截图选区的移动。
        public bool Press(P at, ModifierKeys mods = ModifierKeys.None, int clicks = 1)
        {
            pointer = at;
            if (Placing)
            {
                if (clicks >= 2 || (at - active.Trail[0]).Length < 7 * Unit && active.Trail.Count >= 3)
                    FinishVertices();
                else if ((at - active.Trail.Last()).Length > Unit)
                {
                    active.Trail.Add(at);
                    active.U = at.X;
                    active.V = at.Y;
                    InvalidateVisual();
                }
                return true;
            }
            if (Working)
                return true;
            start = last = at;
            append = mods.HasFlag(ModifierKeys.Control);
            active = null;
            dragging = boxing = false;
            if (ToolName == "选择")
            {
                (action, handle) = Locate(at);
                var m = action == Grip.None ? Hit(at) : Current;
                if (m == null && Quick)
                    return false;
                if (m == null)
                {
                    if (!append)
                        Select(null);
                    boxing = true;
                    action = Grip.Box;
                    return true;
                }
                if (BrushStyle != null)
                {
                    Before();
                    m.StyleFrom(BrushStyle);
                    BrushStyle = null;
                    Select(m);
                    Sync(true);
                    return true;
                }
                if (append && action == Grip.None)
                {
                    Select(m, true);
                    return true;
                }
                if (!Selected.Contains(m))
                    Select(m);
                if (clicks == 2 && m.Text != "")
                {
                    action = Grip.None;
                    EditText(m);
                    return true;
                }
                active = m;
                initial = m.Bounds();
                if (action == Grip.None)
                    action = m.Bubble && (m.A - at).Length < 9 * Unit ? Grip.Anchor : Grip.Move;
                if (action is Grip.Rotate or Grip.Resize or Grip.Node)
                    original = Json().Deserialize<Mark>(Json().Serialize(m));
                if (action == Grip.Move && mods.HasFlag(ModifierKeys.Alt))
                {
                    Checkpoint();
                    var copies = Json().Deserialize<List<Mark>>(Json().Serialize(Selected.Where(o => !o.Locked).ToList()));
                    string group = Guid.NewGuid().ToString("N");
                    foreach (var obj in copies)
                        if (obj.Group != "")
                            obj.Group = group;
                    D.Items.AddRange(copies);
                    Selected.Clear();
                    Selected.AddRange(copies);
                    active = Current;
                    dragging = true;
                }
                return true;
            }
            if (ToolName == "取色")
            {
                ShowColor(Sample(D.Source(), (int)Clamp(at.X, 0, D.W - 1), (int)Clamp(at.Y, 0, D.H - 1)), Private);
                return true;
            }
            if (ToolName == "涂鸦擦除")
            {
                action = Grip.Erase;
                Sweep(at);
                return true;
            }
            if (ToolName is "裁剪" or "框选")
            {
                boxing = true;
                action = Grip.Box;
                return true;
            }
            var item = CreateMark();
            if (item == null)
                return true;
            Checkpoint();
            D.Items.Add(item);
            Selected.Clear();
            Selected.Add(item);
            if (item.Kind is "序号" or "图片" or "图片水印" || item.Text != "")
            {
                Commit();
                return true;
            }
            active = item;
            if (item.PenPath || item.Poly)
                item.Trail.Add(start);
            action = item.Poly ? Grip.Vertex : Grip.Draw;
            InvalidateVisual();
            return true;
        }
        // 按输入坐标连续擦除命中的可编辑笔迹，一笔手势归并为一次撤销。
        void Sweep(P to)
        {
            var segment = to - last;
            int steps = Math.Min(1024, (int)(segment.Length / (7 * Unit)) + 1);
            for (int i = 1; i <= steps; i++)
            {
                var m = Hit(last + segment * i / steps, true);
                if (m == null)
                    continue;
                Checkpoint();
                D.Items.Remove(m);
                Selected.Remove(m);
            }
        }
        // 返回当前拖动区域在两轴上的对齐修正量，并更新可见参考线；超大工程限制候选量。
        Vector SnapDelta(Vector delta)
        {
            var r = initial;
            r.Offset(delta);
            double dx = 5 * Unit, dy = dx;
            double gx = 0, gy = 0;
            // 比较移动边、中心与目标对象三条轴，保留绝对误差最小的候选。
            void Test(Rect other)
            {
                foreach (double x in new[] { other.X, Center(other).X, other.Right })
                    foreach (double edge in new[] { r.X, Center(r).X, r.Right })
                        if (Math.Abs(x - edge) < dx)
                        {
                            gx = x - edge;
                            dx = Math.Abs(gx);
                            guideX = x;
                        }
                foreach (double y in new[] { other.Y, Center(other).Y, other.Bottom })
                    foreach (double edge in new[] { r.Y, Center(r).Y, r.Bottom })
                        if (Math.Abs(y - edge) < dy)
                        {
                            gy = y - edge;
                            dy = Math.Abs(gy);
                            guideY = y;
                        }
            }
            Test(new Rect(0, 0, D.W, D.H));
            foreach (var m in D.Items.Where(m => !m.Hidden && !Selected.Contains(m)).Take(400))
                Test(m.Bounds());
            return new Vector(gx, gy);
        }
        // 根据按下时的局部坐标等比或自由缩放，重算视觉中心的世界坐标，从而锁住对角。
        void ResizeHandle(P p, bool ratio)
        {
            var h = Corners(initial);
            var other = h[(handle + 4) % 8];
            var q = original.Local(p);
            bool x = handle != 1 && handle != 5, y = handle != 3 && handle != 7;
            double sx = Math.Sign(h[handle].X - other.X), sy = Math.Sign(h[handle].Y - other.Y);
            double w = x ? Math.Max(1, (q.X - other.X) * sx) : initial.Width;
            double height = y ? Math.Max(1, (q.Y - other.Y) * sy) : initial.Height;
            if ((ratio || active.Typographic) && x && y && initial.Width > 0 && initial.Height > 0)
            {
                double k = Math.Max(w / initial.Width, height / initial.Height);
                w = initial.Width * k;
                height = initial.Height * k;
            }
            var area = new Rect(x ? Math.Min(other.X, other.X + w * sx) : initial.X,
                                y ? Math.Min(other.Y, other.Y + height * sy) : initial.Y, w, height);
            if (active.Typographic)
            {
                active.Size = Clamp(original.Size * height / Math.Max(1, initial.Height), 5, 500);
                var size = active.Bounds();
                area = new Rect(other.X - (sx < 0 ? size.Width : 0), other.Y - (sy < 0 ? size.Height : 0), size.Width,
                                size.Height);
            }
            else
            {
                active.X = original.X;
                active.Y = original.Y;
                active.U = original.U;
                active.V = original.V;
                active.Trail = new List<P>(original.Trail);
            }
            var offset = original.Visual().Transform(Center(area)) - Center(area);
            area.Offset(offset);
            PlaceObject(active, area.X, area.Y, area.Width, area.Height);
        }
        // 将画布点写回一个节点。反向补偿局部旋转中心的漂移，其他节点留在原画布位置。
        void MoveNode(P p)
        {
            var q = original.Local(p);
            var points = Nodes(original);
            points[handle] = q;
            active.X = points[0].X;
            active.Y = points[0].Y;
            active.U = points.Last().X;
            active.V = points.Last().Y;
            if (active.Curve)
                active.Trail = points.Skip(1).Take(2).ToList();
            if (active.Poly)
                active.Trail = points.ToList();
            var center = Center(active.Bounds());
            var extra = original.Visual().Transform(center) - center;
            active.Move(extra.X, extra.Y);
        }
        // 计算指针拖动中间态；Shift 限制角度或长宽比，Alt 可略过吸附，移动期间不创建额外快照。
        public void Travel(P at, ModifierKeys mods = ModifierKeys.None)
        {
            var p = pointer = new P(Clamp(at.X, 0, D.W), Clamp(at.Y, 0, D.H));
            if (Placing)
            {
                InvalidateVisual();
                return;
            }
            if (!Working)
                return;
            guideX = guideY = null;
            bool shift = mods.HasFlag(ModifierKeys.Shift);
            if (action == Grip.Erase)
                Sweep(p);
            else if (boxing)
            {
                double ratio = ToolName == "裁剪" ? CropRatio : 0;
                if (shift)
                    ratio = 1;
                if (ratio > 0)
                {
                    var delta = p - start;
                    double dx = Math.Min(Math.Abs(delta.X), Math.Abs(delta.Y) * ratio);
                    p = start + new Vector(Math.Sign(delta.X) * dx, Math.Sign(delta.Y) * dx / ratio);
                }
                Cropping = new Rect(start, p);
            }
            else
            {
                var d = p - start;
                if (!dragging && d.Length < .65 * Unit)
                    return;
                Checkpoint();
                dragging = true;
                switch (action)
                {
                case Grip.Move:
                    if (shift)
                    {
                        if (Math.Abs(d.X) > Math.Abs(d.Y))
                            d.Y = 0;
                        else
                            d.X = 0;
                    }
                    if (!Quick && !mods.HasFlag(ModifierKeys.Alt) && !shift)
                        d += SnapDelta(d);
                    var offset = initial.TopLeft + d - active.Bounds().TopLeft;
                    foreach (var m in Selected.Where(m => !m.Locked))
                        m.Move(offset.X, offset.Y);
                    break;
                case Grip.Anchor:
                    active.X = p.X;
                    active.Y = p.Y;
                    break;
                case Grip.Sample:
                    active.Linked = true;
                    active.SampleX = p.X;
                    active.SampleY = p.Y;
                    break;
                case Grip.Rotate:
                    var center = Center(initial);
                    double a = original.Angle + Vector.AngleBetween(start - center, p - center);
                    if (!double.IsNaN(a))
                        active.Angle = shift ? Math.Round(a / 15) * 15 : Math.Round(a, 2);
                    break;
                case Grip.Node:
                    MoveNode(p);
                    break;
                case Grip.Resize:
                    ResizeHandle(p, shift);
                    break;
                case Grip.Draw:
                    if (shift && (active.Line || active.Curve))
                    {
                        double angle = Math.Round(Math.Atan2(d.Y, d.X) * 4 / Math.PI) * Math.PI / 4;
                        p = start + new Vector(Math.Cos(angle), Math.Sin(angle)) * d.Length;
                    }
                    else if ((shift && !active.PenPath) || active.Kind == "圆")
                    {
                        double l = Math.Max(Math.Abs(d.X), Math.Abs(d.Y));
                        p = start + new Vector(d.X < 0 ? -l : l, d.Y < 0 ? -l : l);
                    }
                    if (active.Kind == "下划线")
                        p.Y = start.Y;
                    active.U = p.X;
                    active.V = p.Y;
                    if (active.PenPath && (p - active.Trail.Last()).Length > .45 * Unit)
                        active.Trail.Add(p);
                    break;
                }
            }
            last = p;
            InvalidateVisual();
        }
        // 结束临时状态，不改变工程、撤销或重做内容。
        void ResetGesture()
        {
            guideX = guideY = null;
            active = original = null;
            Cropping = null;
            dragging = boxing = false;
            action = Grip.None;
            checkpoint = default;
            if (IsMouseCaptured)
                ReleaseMouseCapture();
        }
        // 把已更改工程提交为一次历史记录并同步控件；无变化的轻触保持未修改状态。
        void Commit()
        {
            bool changed = checkpoint.json != null;
            if (changed)
                Remember(checkpoint);
            ResetGesture();
            Sync(changed);
        }
        // 放弃尚未提交的工作。记录快照只保存轻量场景，撤销/重做两栈都不受影响。
        void CancelGesture()
        {
            if (checkpoint.json != null)
            {
                D = Doc.Open(checkpoint.image, checkpoint.json);
                Selected.Clear();
            }
            ResetGesture();
            Sync();
        }
        // 结束当前折线或多边形，点数不足撤销本次操作，返回是否处理本按键。
        public bool FinishVertices()
        {
            if (!Placing)
                return false;
            if (active.Trail.Count < (active.Kind == "折线" ? 2 : 3))
                CancelGesture();
            else
                Commit();
            return true;
        }
        // 对鼠标抬起位置提交编辑或选区。裁剪通过单独的工程事务完成。
        public void Release()
        {
            if (!Working || Placing)
                return;
            if (boxing)
            {
                var region = Cropping;
                ResetGesture();
                if (region is Rect r && r.Width >= 1 && r.Height >= 1)
                {
                    if (ToolName == "裁剪")
                        Cut(r);
                    else
                    {
                        ToolName = "选择";
                        Cursor = Cursors.Arrow;
                        if (!append)
                            Selected.Clear();
                        foreach (var m in D.Items.Where(m => !m.Hidden && !m.Locked &&
                                                             r.IntersectsWith(m.Visual().TransformBounds(m.Bounds()))))
                            if (!Selected.Contains(m))
                                Selected.Add(m);
                    }
                }
                Sync();
                return;
            }
            if (action == Grip.Draw && !dragging && !active.PenPath)
            {
                CancelGesture();
                return;
            }
            if (action == Grip.Draw && active.Curve)
                active.Trail = active.Handles().ToList();
            Commit();
        }
        // WPF 按下事件传入指针状态，仅需持续跟踪的操作占用鼠标捕获。
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            e.Handled = Press(e.GetPosition(this), Keyboard.Modifiers, e.ClickCount);
            if (!e.Handled)
                return;
            Focus();
            if (Working && !Placing && !CaptureMouse())
                CancelGesture();
        }
        // WPF 移动时同步局部坐标；空闲时给控制柄和画布展示对应鼠标提示。
        protected override void OnMouseMove(MouseEventArgs e)
        {
            var at = e.GetPosition(this);
            if (Working)
            {
                Travel(at, Keyboard.Modifiers);
                e.Handled = true;
            }
            else if (ToolName == "选择")
            {
                var hit = Locate(at);
                Cursor = hit.op switch { Grip.Anchor or Grip.Node or Grip.Sample => Cursors.Pen, Grip.Rotate => Cursors.Hand,
                                         Grip.Resize => new[] { Cursors.SizeNWSE, Cursors.SizeNS, Cursors.SizeNESW,
                                                                Cursors.SizeWE }[hit.index % 4],
                                         _ => Quick || Hit(at) != null ? Cursors.SizeAll : Cursors.Arrow };
            }
        }
        // WPF 抬起时补齐最后一段快速移动，随后释放鼠标。
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!Working || Placing)
                return;
            var p = e.GetPosition(this);
            if ((p - last).Length > .01)
                Travel(p, Keyboard.Modifiers);
            Release();
            e.Handled = true;
        }
        // 捕获被系统取消时回滚，不把半笔留在工程。
        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            if (Working && !Placing)
                CancelGesture();
        }
        // 处理逐层退出，先放下手势，再退出工具，返回事件是否被消耗。
        public bool Cancel()
        {
            if (Working)
            {
                CancelGesture();
                return true;
            }
            if (BrushStyle != null)
            {
                BrushStyle = null;
                Sync();
                return true;
            }
            if (ToolName != "选择" || Selected.Count > 0)
            {
                Pick("选择");
                return true;
            }
            return false;
        }
        // 修改现有文字的受控副本，只有确认后才替换，返回前清空选择中无效的旧引用。
        public void EditText(Mark m)
        {
            if (m == null || m.Locked || m.Text == "")
                return;
            var copy = Json().Deserialize<Mark>(Json().Serialize(m));
            if (!ComposeText(copy))
                return;
            Before();
            D.Items[D.Items.IndexOf(m)] = copy;
            Selected.Clear();
            Selected.Add(copy);
            Sync(true);
        }
    }
}