// 在原始物理像素空间编辑对象，滚轮缩放及选区布局均由外层处理。
static partial class Px
{
    partial class Board : FrameworkElement
    {
        public Doc D;
        public string ToolName = "选择", Tint = Swatches[0];
        public int Stroke = 4, FontSizePx = 22;
        public readonly List<Mark> Selected = new();
        public Mark Current => Selected.LastOrDefault();
        public Action Changed, Edited;
        public bool Private;
        public bool Quick;
        bool touched;
        WeakReference<Bmp> savedImage;
        string savedScene;
        // 只在关闭或保存时比较场景，避免拖动每帧序列化。弱引用防止大底图超出撤销上限后仍被保留。
        public bool Dirty
        {
            get => touched && (savedImage == null || !savedImage.TryGetTarget(out var image) || image != D.Base ||
                               savedScene != D.State());
            set {
                touched = value;
                if (!value)
                {
                    savedImage = new WeakReference<Bmp>(D.Base);
                    savedScene = D.State();
                }
            }
        }
        public Rect? Cropping;
        public bool CanUndo => undo.Count > 0;
        public bool CanRedo => redo.Count > 0;
        Mark active;
        P start, last;
        bool dragging, boxing;
        readonly Stack<(Bmp, string)> undo = new(), redo = new();
        // 以指定工程创建交互绘图表面，编辑或选择变化时通知宿主。
        public Board(Doc d, bool priv = false, bool quick = false)
        {
            D = d;
            Private = priv;
            Quick = quick;
            ClipToBounds = true;
            Width = d.W;
            Height = d.H;
            Focusable = true;
            UseLayoutRounding = false;
            Cursor = quick ? Cursors.SizeAll : Cursors.Arrow;
        }
        // 刷新选择与宿主属性区，可选地标记未保存更改。
        public void Sync(bool dirty = false)
        {
            moveKeys = null;
            if (dirty)
            {
                Dirty = true;
                Edited?.Invoke();
            }
            Width = D.W;
            Height = D.H;
            InvalidateVisual();
            Changed?.Invoke();
        }
        // 设置当前工具，不清空原始像素。
        public void Pick(string name)
        {
            if (Working)
                CancelGesture();
            ToolName = name;
            Selected.Clear();
            Cropping = null;
            Cursor = name == "选择" ? (Quick ? Cursors.SizeAll : Cursors.Arrow) : Cursors.Cross;
            Sync();
        }
        // 保存变更前的工程快照，同一笔拖动只记录一次。
        public void Before()
        {
            Remember((D.Base, D.State()));
        }
        // 保存给定底图和场景的编辑前快照，控制历史长度以释放旧引用。
        void Remember((Bmp, string)snapshot)
        {
            // 首次修改前的快照即打开工程时的状态，快速截图不需要维护保存点。
            if (!Quick && !touched && savedImage == null)
            {
                savedImage = new WeakReference<Bmp>(snapshot.Item1);
                savedScene = snapshot.Item2;
            }
            undo.Push(snapshot);
            redo.Clear();
            if (undo.Count > 40)
            {
                var keep = undo.Take(36).Reverse().ToList();
                undo.Clear();
                foreach (var e in keep)
                    undo.Push(e);
            }
        }
        // 在撤销与重做堆栈之间转移状态，返回是否发生切换。
        public bool Undo(bool forward = false)
        {
            if (Working)
            {
                CancelGesture();
                return true;
            }
            var from = forward ? redo : undo;
            var to = forward ? undo : redo;
            if (from.Count == 0)
                return false;
            to.Push((D.Base, D.State()));
            var prior = from.Pop();
            D = Doc.Open(Quick ? D.Base : prior.Item1, prior.Item2);
            Selected.Clear();
            Cropping = null;
            Sync(true);
            return true;
        }
        // 对所有未锁定的选中对象应用同一变更，刷新界面。
        public void Change(Action<Mark> change)
        {
            if (!Selected.Any(m => !m.Locked))
            {
                Sync();
                return;
            }
            Before();
            foreach (var m in Selected.Where(m => !m.Locked))
                change(m);
            Sync(true);
        }
        // 删除未锁定的选中对象，自动序号在绘图阶段重新计算。
        public void Delete()
        {
            if (!Selected.Any(m => !m.Locked))
                return;
            Before();
            D.Items.RemoveAll(m => Selected.Contains(m) && !m.Locked);
            Selected.Clear();
            Sync(true);
        }
        // 选择指定对象或所属组合，可使用追加模式多选。
        public void Select(Mark mark, bool add = false)
        {
            if (!add)
                Selected.Clear();
            if (mark != null)
            {
                bool remove = add && Selected.Contains(mark);
                foreach (var m in D.Items.Where(m => m == mark || !string.IsNullOrEmpty(mark.Group) && m.Group == mark.Group))
                {
                    if (remove)
                        Selected.Remove(m);
                    else if (!Selected.Contains(m))
                        Selected.Add(m);
                }
            }
            Sync();
        }
        // 裁剪、镜像等像素操作在新工程副本上执行，之前的对象可通过撤销恢复。
        public void Replace(Bmp image)
        {
            Before();
            D = new Doc(image);
            Pick("选择");
            Sync(true);
        }
        // 将给定区域限制在原图内，非空时执行裁剪。
        public void Cut(Rect r)
        {
            r.Intersect(new Rect(0, 0, D.W, D.H));
            if (!r.IsEmpty && r.Width >= 1 && r.Height >= 1)
            {
                // 仅裁剪可见底图，保留相交对象，连同气泡锚点一起平移。已应用的底图滤镜固定到像素。
                int x = (int)r.X, y = (int)r.Y;
                int w = (int)r.Width, h = (int)r.Height;
                var next = Doc.Open(Crop(D.Source(), x, y, w, h), D.State());
                var region = new Rect(x, y, w, h);
                next.S.Filter = 0;
                next.S.Strokes.Clear();
                next.S.Cx = w / 2;
                next.S.Cy = h / 2;
                next.Items.RemoveAll(m => m.Kind != "水印" && !region.IntersectsWith(m.Bounds()) &&
                                          !(m.Bubble && region.Contains(m.A)));
                foreach (var m in next.Items)
                {
                    m.Move(-x, -y);
                    if (m.Bubble)
                        m.Move(-x, -y, true);
                    if (m.Linked)
                    {
                        m.SampleX -= x;
                        m.SampleY -= y;
                    }
                }
                Before();
                D = next;
                Pick("选择");
                Sync(true);
            }
        }

        // 在起点为当前工具准备对象，必要时打开本地输入窗口。取消返回空值，图章菜单自行提交。
        Mark CreateMark()
        {
            var item =
                new Mark { Kind = ToolName,
                           Color = Tint,
                           Width = Stroke,
                           Size = FontSizePx,
                           X = start.X,
                           Y = start.Y,
                           U = start.X,
                           V = start.Y,
                           Number =
                               D.Items.Where(m => m.Step).Select(m => m.Number).DefaultIfEmpty(D.S.Start - 1).Max() + 1 };
            if (item.Kind == "文字" || item.Bubble || item.Kind == "水印" || item.Kind == "贴纸")
            {
                if (item.Kind == "贴纸")
                {
                    string[] stamps = { "✓", "✕", "！", "？", "⊘", "★", "♥", "✧" };
                    Menu(stamps
                             .Select(value => Item(value,
                                                   () =>
                                                   {
                                                       item.Text = value;
                                                       item.Size *= 2;
                                                       Before();
                                                       D.Items.Add(item);
                                                       Select(item);
                                                       Sync(true);
                                                   }))
                             .Concat(new[] { Item("自定义图章",
                                                  () =>
                                                  {
                                                      var s = Prompt("图章文字", "已确认");
                                                      if (string.IsNullOrEmpty(s))
                                                          return;
                                                      item.Text = s;
                                                      item.Size *= 1.5;
                                                      Before();
                                                      D.Items.Add(item);
                                                      Select(item);
                                                      Sync(true);
                                                  }) })
                             .ToArray());
                    return null;
                }
                if (!Quick && item.Kind == "文字")
                {
                    if (!ComposeText(item))
                        return null;
                }
                else
                    item.Text = Prompt(item.Bubble ? "输入这一步的说明" : item.Kind, "", item.Kind == "文字");
                if (string.IsNullOrWhiteSpace(item.Text))
                    return null;

                if (item.Bubble)
                {
                    PositionBubble(D, item);
                }
            }
            if (item.Kind == "图片" || item.Kind == "图片水印")
            {
                var file = PickImage();
                if (file == null)
                    return null;
                item.Photo = LoadPic(file);
                item.Asset = Convert.ToBase64String(Png(item.Photo));
                double k = Math.Min(1, D.W * .5 / item.Photo.PixelWidth);
                item.U += item.Photo.PixelWidth * k;
                item.V += item.Photo.PixelHeight * k;
            }

            return item;
        }
    }
}