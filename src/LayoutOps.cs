// 编辑器对象排列。所有几何运算以原图像素为单位，保留对象顺序、组合内相对位置和独立气泡锚点。
static partial class Px
{
    partial class Board
    {
        Mark[] moveKeys;
        // 在一次方向键长按内共用撤销点；选择改变、完成其他操作或重新按键时分开启用历史记录。
        public void Nudge(int dx, int dy, bool repeat)
        {
            var list = Selected.Where(m => !m.Locked && !m.Hidden).ToArray();
            if (list.Length == 0 || dx == 0 && dy == 0)
                return;
            if (!repeat || moveKeys == null || !moveKeys.SequenceEqual(list))
                Before();
            foreach (var m in list)
                m.Move(dx, dy);
            Sync(true);
            moveKeys = list;
        }
        // 输入水平或垂直方向和目标位置（0 起点，1 中线，2 末端，3 等间隙）。返回是否真正移动。
        public bool ArrangeSelection(bool horizontal, int kind)
        {
            // 同组只计算一次边界。旋转对象以变换后的外接框参与对齐。
            var groups = Selected.Where(m => !m.Locked && !m.Hidden)
                             .GroupBy(m => string.IsNullOrEmpty(m.Group) ? (object)m : m.Group)
                             .Select(g =>
                                     {
                                         var box = Rect.Empty;
                                         foreach (var item in g)
                                             box.Union(item.Visual().TransformBounds(item.Bounds()));
                                         return (items: g.ToArray(), start: horizontal ? box.Left : box.Top,
                                                 end: horizontal ? box.Right : box.Bottom);
                                     })
                             .OrderBy(g => g.start)
                             .ToList();
            if (groups.Count < (kind == 3 ? 3 : 2))
                return false;
            double lo = groups.Min(g => g.start), hi = groups.Max(g => g.end);
            double gap = (groups.Last().end - lo - groups.Sum(g => g.end - g.start)) / (groups.Count - 1);
            double cursor = lo;
            bool changed = false;
            foreach (var g in groups)
            {
                double d = kind == 0   ? lo - g.start
                           : kind == 1 ? (lo + hi - g.start - g.end) / 2
                           : kind == 2 ? hi - g.end
                                       : cursor - g.start;
                cursor += g.end - g.start + gap;
                if (Math.Abs(d) < .00001)
                    continue;
                if (!changed)
                    Before();
                changed = true;
                foreach (var m in g.items)
                    m.Move(horizontal ? d : 0, horizontal ? 0 : d);
            }
            if (changed)
                Sync(true);
            return changed;
        }
        // 整批置顶或置底，或者仅跨过相邻的一层。相对层序以工程为准，不取决于点击的先后顺序。
        public bool Reorder(bool above, bool extreme)
        {
            var set = new HashSet<Mark>(Selected.Where(m => !m.Locked && !m.Hidden));
            if (set.Count == 0)
                return false;
            var list = D.Items.ToList();
            if (extreme)
                list = list.OrderBy(m => set.Contains(m) == above ? 1 : 0).ToList();
            else
            {
                int step = above ? 1 : -1;
                for (int i = above ? list.Count - 2 : 1; i >= 0 && i < list.Count; i -= step)
                {
                    int k = i + step;
                    if (set.Contains(list[i]) && !set.Contains(list[k]))
                        (list[i], list[k]) = (list[k], list[i]);
                }
            }
            if (D.Items.SequenceEqual(list))
                return false;
            Before();
            D.Items.Clear();
            D.Items.AddRange(list);
            Sync(true);
            return true;
        }
    }
}
