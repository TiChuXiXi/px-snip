// 专业编辑窗口。属性绑定当前对象，独立工程保存与扁平图输出分开处理。
static partial class Px
{
    static string copiedMarks;
    partial class Editor : Shell
    {
        public Board board;
        readonly bool priv;
        readonly long id;
        StackPanel left = Stack(false), right = Stack(false);
        ScrollViewer viewport;
        TextBlock percent = Txt("100%", 13, Muted), status = Txt("", 12, Muted);
        readonly Button undoButton, redoButton;
        double zoom = 1;
        bool fit = true;
        string lastOutput = "";
        // 加载传入工程，历史记录在窗口打开期间受保护。关闭时询问未保存更改。
        public Editor(Doc doc, bool priv = false, long id = 0) : base(priv ? "无痕编辑器" : "编辑器", 1210, 810)
        {
            this.priv = priv;
            this.id = id;
            if (id != 0)
                leases.Add(id);
            board = new Board(doc, priv);
            board.Changed = RefreshBoard;
            Closing += (o, e) =>
            {
                if (!board.Dirty)
                    return;
                var result = Dialog(lastOutput == "" ? "保留可编辑工程吗？选择「否」将放弃未保存的修改。"
                                                     : "图片已输出。还要保留可编辑工程吗？",
                                    MessageBoxButton.YesNoCancel);
                if (result == MessageBoxResult.Cancel || result == MessageBoxResult.Yes && !SaveProject())
                    e.Cancel = true;
            };
            Closed += (o, e) =>
            {
                if (id != 0 && !app.Windows.OfType<Editor>().Any(other => other != this && other.id == id))
                {
                    leases.Remove(id);
                    Prune();
                }
            };
            undoButton = Tool("撤销", "撤销  Ctrl+Z", () => board.Undo());
            redoButton = Tool("重做", "重做  Ctrl+Y", () => board.Undo(true));
            var commands = Stack(true, undoButton, redoButton, Pad(Tool("最小", "缩小", () => Zoom(zoom / 1.2)), 16),
                                 ButtonOf(percent,
                                          () =>
                                          {
                                              fit = true;
                                              Fit();
                                          },
                                          "适应画布", 62),
                                 Tool("加", "放大", () => Zoom(zoom * 1.2)), Btn("1:1", () => Zoom(1)));
            var output =
                Stack(true, Btn("美化", () => Cards(board.D.Render(), priv), "魔法"),
                      Btn("取字", () => Recognize(board.D.Render(), priv), "识别"), Btn("贴图", () => Send("贴图"), "贴图"),
                      Btn("复制", () => Send("复制"), "复制"), Pad(Btn("导出", () => Send("保存"), "导出", true), 6));
            Docked(Host, Pad(Box(Pair(commands, output), Paper, 13, 5), 16, 0, 16, 10), Dock.Top);
            Header.Children.Add(Btn(L("工具    Ctrl K", "Tools    Ctrl K"), ToolShelf, "搜索"));
            Header.Children.Add(Btn("保存工程", () => SaveProject(), "保存"));
            Header.Children.Add(Pad(Tool("更多", "更多操作", More), 2, 0, 10));
            var footer = Pair(status, Txt("滚轮缩放   ·   Ctrl + 点选多选   ·   双击改文字", 12, Muted));
            Docked(Host, Pad(footer, 21, 9, 21, 11), Dock.Bottom);
            Docked(Host, Pad(Box(Scroll(left), Paper, 14, 5), 16, 0, 10), Dock.Left);
            right.Width = 218;
            Docked(Host, Pad(Box(Scroll(right), Paper, 14, 14), 10, 0, 16), Dock.Right);
            var frame = Box(board, "Transparent", 0, 0, "");
            frame.VerticalAlignment = VerticalAlignment.Center;
            frame.HorizontalAlignment = HorizontalAlignment.Center;
            frame.Effect = null;
            viewport =
                new ScrollViewer { Content = frame, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                                   HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, CanContentScroll = false };
            viewport.PreviewMouseWheel += (o, e) =>
            {
                if (Keyboard.Modifiers == ModifierKeys.Shift)
                    return;
                // 以鼠标下的图片坐标为缩放中心，保持用户当前目标在视口内。
                var before = e.GetPosition(board);
                var pointer = e.GetPosition(viewport);
                Zoom(zoom * Math.Pow(1.15, e.Delta / 120.0));
                viewport.UpdateLayout();
                viewport.ScrollToHorizontalOffset(before.X * zoom - pointer.X);
                viewport.ScrollToVerticalOffset(before.Y * zoom - pointer.Y);
                e.Handled = true;
            };
            // 按住中键可拖动放大后的视口，不打断当前绘画工具。
            P origin = new();
            double ox = 0, oy = 0;
            viewport.PreviewMouseDown += (o, e) =>
            {
                if (e.ChangedButton != MouseButton.Middle || board.IsMouseCaptured)
                    return;
                origin = e.GetPosition(viewport);
                ox = viewport.HorizontalOffset;
                oy = viewport.VerticalOffset;
                viewport.CaptureMouse();
                e.Handled = true;
            };
            viewport.PreviewMouseMove += (o, e) =>
            {
                if (!viewport.IsMouseCaptured)
                    return;
                var shift = e.GetPosition(viewport) - origin;
                viewport.ScrollToHorizontalOffset(ox - shift.X);
                viewport.ScrollToVerticalOffset(oy - shift.Y);
            };
            viewport.PreviewMouseUp += (o, e) =>
            {
                if (e.ChangedButton == MouseButton.Middle)
                    viewport.ReleaseMouseCapture();
            };
            Host.Children.Add(Box(viewport, Dark ? "#14141D" : "#B6DCD9EE", 14, 12));
            viewport.SizeChanged += (o, e) =>
            {
                if (fit)
                    Fit();
            };
            Loaded += (o, e) => Fit();
            PreviewKeyDown += Keys;
            Refresh = RefreshBoard;
            RefreshBoard();
        }
        // 自动适应画布，保持图像比例，小图适度放大方便标注。
        void Fit()
        {
            if (viewport.ActualWidth > 0)
                Zoom(Math.Min(2, Math.Min((viewport.ActualWidth - 5) / board.D.W, (viewport.ActualHeight - 5) / board.D.H)),
                     true);
        }
        // 更新视图比例，不改变工程尺寸。
        void Zoom(double factor, bool auto = false)
        {
            fit = auto;
            zoom = Clamp(factor, .005, 12);
            percent.Text = zoom.ToString("P0");
            board.LayoutTransform = new ScaleTransform(zoom, zoom);
        }
        // 根据选择状态重建工具区与属性面板，不改变对象。
        void RefreshBoard()
        {
            undoButton.IsEnabled = board.CanUndo;
            redoButton.IsEnabled = board.CanRedo;
            if (fit)
                Fit();
            var doc = board.D;
            left.Children.Clear();
            right.Children.Clear();
            foreach (var s in Tools)
                left.Children.Add(Pad(Tool(s, ToolHint(s), () => board.Pick(s), board.ToolName == s, 36), 1, 1, 1, 1));
            left.Children.Add(Tool(Extras.Contains(board.ToolName) ? board.ToolName : "更多", T("更多绘图工具") + "   Ctrl+K",
                                   ToolShelf, Extras.Contains(board.ToolName)));
            status.Text =
                $"{doc.W} × {doc.H} px    ·    {doc.Items.Count} {L("个对象","objects")}    ·    {T(board.ToolName)}" +
                (priv ? T("    ·    无痕") : "");
            var current = board.Current;
            // 向右侧属性列表追加一个行控件，使用统一垂直间距。
            void Add(FrameworkElement e, int gap = 10) => right.Children.Add(Pad(e, 0, gap));
            // 生成可实时预览的滑杆，按下时只保存一次撤销记录。
            void Slide(string title, int low, int high, double value, Action<int> set, bool scene = false)
            {
                bool changing = false;
                var val = Txt(((int)value).ToString(), 12, Accent, true);
                Add(Pair(Txt(title, 13, Muted), val), 15);
                var s = Range(low, high, value,
                              v =>
                              {
                                  val.Text = v.ToString();
                                  bool edit = scene || current != null && !current.Locked;
                                  if (edit && !changing)
                                  {
                                      board.Before();
                                      undoButton.IsEnabled = true;
                                      redoButton.IsEnabled = false;
                                  }
                                  changing = Mouse.LeftButton == MouseButtonState.Pressed;
                                  set(v);
                                  if (edit)
                                      board.Dirty = true;
                                  board.InvalidateVisual();
                              });
                // 仅在值确实改变时记录快照，避免单次点击或 Tab 键清除重做。
                s.PreviewMouseLeftButtonUp += (o, e) => changing = false;
                s.LostMouseCapture += (o, e) => changing = false;
                System.Windows.Automation.AutomationProperties.SetName(s, T(title));
                Add(s, 5);
            }
            Add(Pair(Txt(current?.Kind ?? (board.ToolName == "选择" ? "绘图属性" : board.ToolName), 17, Ink, true),
                     Tool("更多", "图像处理与教程", More)),
                0);
            if (board.ToolName == "裁剪")
            {
                var ratios = new[] { "自由", "1 : 1", "4 : 3", "3 : 2", "16 : 9", "9 : 16", "2 : 3" };
                double[] values = { 0, 1, 4.0 / 3, 1.5, 16.0 / 9, 9.0 / 16, 2.0 / 3 };
                Add(Pair(Txt(L("比例", "Ratio")), Choices(ratios, ratios[Math.Max(0, Array.IndexOf(values, board.CropRatio))],
                                                          s => board.CropRatio = values[Array.IndexOf(ratios, s)], 110)));
            }
            if (board.ToolName is "折线" or "多边形" or "多边形聚光")
            {
                var note = Txt(L("单击放置节点，双击或按 Enter 完成。Esc 放弃。",
                                 "Click for nodes. Double-click or Enter to finish. Esc to discard."),
                               13, Muted);
                note.TextWrapping = TextWrapping.Wrap;
                Add(note);
            }
            if (board.Selected.Count == 1 && !current.Locked && current.Kind is not("水印" or "图片水印"))
                Add(GeometryPanel(current), 4);
            Add(Pair(Txt("标注颜色", 13, Muted),
                     Btn(current?.Color ?? board.Tint, CustomColor, "取色", false, double.NaN, 30)));
            var colors = Stack(true);
            foreach (var s in Swatches)
            {
                var dot = Box(null, s, 6, 0, (current?.Color ?? board.Tint) == s ? Ink : "#607E7698");
                dot.Width = dot.Height = 21;
                colors.Children.Add(ButtonOf(dot,
                                             () =>
                                             {
                                                 board.Tint = s;
                                                 board.Change(m => m.Color = s);
                                             },
                                             s, 27, 28));
            }
            Add(colors, 4);
            Slide("线宽  ·  px", 1, 30, current?.Width ?? board.Stroke,
                  n =>
                  {
                      board.Stroke = n;
                      foreach (var m in board.Selected.Where(m => !m.Locked))
                          m.Width = n;
                  });
            if (current == null || current.Typographic || current.Kind.Contains("水印"))
                Slide("字号 / 序号大小", 5, 240, current?.Size ?? board.FontSizePx,
                      n =>
                      {
                          board.FontSizePx = n;
                          foreach (var m in board.Selected.Where(m => !m.Locked))
                              m.Size = n;
                      });
            if (current != null && !current.Locked)
            {
                if (current.Kind != "遮挡")
                    Slide("不透明度  ·  %", 5, 100, current.Alpha * 100,
                          v =>
                          {
                              foreach (var item in board.Selected.Where(m => !m.Locked && m.Kind != "遮挡"))
                                  item.Alpha = v * .01;
                          });
                if (current.Kind == "放大镜")
                {
                    Add(Pair(Txt(L("镜头", "Lens"), 13),
                             Choices(new[] { "椭圆", "圆", "矩形", "圆角矩形" }, current.Shape == "" ? "椭圆" : current.Shape,
                                     v => board.Change(m => m.Shape = v), 122)));
                    Add(Stack(true,
                              Btn(current.Nearest ? L("像素", "Pixel") : L("平滑", "Smooth"),
                                  () => board.Change(m => m.Nearest = !m.Nearest)),
                              Btn(L("重置源点", "Recenter"), () => board.Change(m => m.Linked = false))));
                    var note = Txt(L("拖动中心圆点改变采样位置。", "Drag the center dot to move the source."), 12, Muted);
                    note.TextWrapping = TextWrapping.Wrap;
                    Add(note);
                }
                if (current.Kind == "图片")
                    Add(Btn(L("裁剪此图层", "Crop image layer"),
                            () =>
                            {
                                var ph = current.Photo ?? Decode(Convert.FromBase64String(current.Asset));
                                var s = Prompt("输入左、上、宽、高，用逗号分隔", $"0,0,{ph.PixelWidth},{ph.PixelHeight}");
                                if (s == null)
                                    return;
                                var parts = s.Replace('，', ',').Split(',');
                                var v = new int[4];
                                if (parts.Length != 4 || !Enumerable.Range(0, 4).All(i => int.TryParse(parts[i], out v[i])) ||
                                    !board.ClipPhoto(current, v[0], v[1], v[2], v[3]))
                                    Dialog(L("请检查裁剪区域。", "Check the crop area."));
                            },
                            "裁剪"));
                if (current.Bubble)
                    Add(Pair(Txt(L("气泡", "Callout"), 13), Choices(new[] { "对话", "云朵", "漫画", "警告", "便签", "编号" },
                                                                    current.Variant == "" ? "对话" : current.Variant,
                                                                    v => board.Change(m => m.Variant = v), 118)));
                if (current.Kind == "圆角矩形" || current.Shape == "圆角矩形")
                    Slide(L("圆角", "Radius"), 0, 100, current.Radius, v => current.Radius = v);
                if (current.Kind.Contains("水印"))
                    Slide(L("平铺间隔", "Tile gap"), 8, 300, current.Gap, v => current.Gap = v);
                if (current.Light)
                    Add(Btn(current.LocalZoom ? L("关闭局部放大", "Disable zoom") : L("局部放大", "Local zoom"),
                            () => board.Change(m => m.LocalZoom = !m.LocalZoom)));
                if (current.Kind == "放大镜" || current.Light && current.LocalZoom)
                    Slide("放大倍率  ·  ×0.1", 15, 100, current.Zoom * 10, v => current.Zoom = v * .1);
                if (current.Text != "")
                    Add(Btn(L("文字与排版", "Text styles"), () => board.EditText(current), "文字"));
                Add(Stack(true, Btn("填充", () => board.Change(m => m.Fill = !m.Fill)),
                          Btn("旋转", () => board.Change(m => m.Angle = (m.Angle + 15) % 360)),
                          Tool("删除", "删除选中对象", board.Delete), Tool("更多", "图层操作", Layers)));
            }
            if (doc.Items.Any(m => m.Light) || board.ToolName.Contains("聚光"))
            {
                // 显式修改场景参数，不改变对象自身的外观。
                void Lighting(Action change)
                {
                    board.Before();
                    change();
                    board.Sync(true);
                }
                var section = new Expander { Header = Txt(L("聚光背景", "Spotlight"), 14, Ink, true),
                                             IsExpanded = current?.Light == true || board.ToolName.Contains("聚光") };
                var controls = Stack(false);
                var parent = right;
                right = controls;
                Slide("背景暗度  ·  %", 0, 100, doc.S.Darkness, v => doc.S.Darkness = v, true);
                Slide("边缘羽化  ·  px", 0, 150, doc.S.Feather, v => doc.S.Feather = v, true);
                Slide(L("背景模糊", "Blur"), 0, 36, doc.S.BackBlur, v => doc.S.BackBlur = v, true);
                Slide(L("外发光", "Glow"), 0, 36, doc.S.Glow, v => doc.S.Glow = v, true);
                var shapes = new[] { "椭圆", "圆角矩形", "矩形", "圆", "气泡" };
                var sel = current?.Light == true && !current.ShapedLight ? current : null;
                string chosen = !string.IsNullOrEmpty(sel?.Shape) ? sel.Shape
                                : doc.S.Shape != ""               ? doc.S.Shape
                                : doc.S.Square                    ? "圆角矩形"
                                                                  : "椭圆";
                Add(Pair(Txt("光区形状", 13), Choices(shapes, chosen,
                                                      v => Lighting(() =>
                                                                    {
                                                                        if (sel != null)
                                                                            sel.Shape = v;
                                                                        else
                                                                            doc.S.Shape = v;
                                                                    }),
                                                      110)));
                Add(Stack(true,
                          Btn((doc.S.Gray ? "✓  " : "") + L("灰度", "Gray"), () => Lighting(() => doc.S.Gray = !doc.S.Gray)),
                          Btn((doc.S.Outline ? "✓  " : "") + L("轮廓", "Outline"),
                              () => Lighting(() => doc.S.Outline = !doc.S.Outline))));
                right = parent;
                section.Content = controls;
                Add(section, 14);
            }
            if (doc.Items.Any(m => m.Step) || board.ToolName == "教程" || board.ToolName == "序号")
            {
                Add(Pair(Txt("步骤编号", 13), Choices(new[] { "数字", "字母", "补零", "罗马", "中文" }, doc.S.Format,
                                                      v =>
                                                      {
                                                          board.Before();
                                                          doc.S.Format = v;
                                                          board.Sync(true);
                                                      },
                                                      110)));
                Add(Stack(true,
                          Btn("编号设置", () => Menu(Item("修改起点",
                                                          () =>
                                                          {
                                                              if (int.TryParse(Prompt("起始序号", doc.S.Start.ToString()),
                                                                               out int n) &&
                                                                  n > 0 && n < 99999)
                                                              {
                                                                  board.Before();
                                                                  doc.S.Start = n;
                                                                  board.Sync(true);
                                                              }
                                                          }),
                                                     Item("自定义前缀",
                                                          () =>
                                                          {
                                                              var v = Prompt("前缀", doc.S.Prefix);
                                                              if (v != null)
                                                              {
                                                                  board.Before();
                                                                  doc.S.Prefix = v;
                                                                  board.Sync(true);
                                                              }
                                                          }),
                                                     Item(doc.S.Auto ? "固定原号" : "自动顺延",
                                                          () =>
                                                          {
                                                              board.Before();
                                                              if (doc.S.Auto)
                                                                  foreach (var pair in doc.StepNumbers())
                                                                      pair.Key.Number = pair.Value;
                                                              doc.S.Auto = !doc.S.Auto;
                                                              board.Sync(true);
                                                          }))),
                          Btn("导出教程", () => Tutorial(doc, priv))));
            }
            if (current?.Step == true)
            {
                Add(Stack(true,
                          Btn(L("层级 / 组", "Group"),
                              () =>
                              {
                                  var key = Prompt(L("分组前缀，例如 2.1", "Group prefix, e.g. 2.1"), current.Series);
                                  if (key != null && key.Length <= 64)
                                      board.Change(m =>
                                                   {
                                                       if (m.Step)
                                                           m.Series = key;
                                                   });
                              }),
                          Btn(L("同步组样式", "Style group"),
                              () =>
                              {
                                  board.Before();
                                  foreach (var m in doc.Items.Where(m => m.Step && !m.Locked && m.Series == current.Series))
                                      m.StyleFrom(current);
                                  board.Sync(true);
                              })));
            }
            Add(Pair(Txt("对象图层", 15, Ink, true), Btn("管理", Layers)), 18);
            if (doc.Items.Count == 0)
            {
                var tip = Txt("从左侧选择工具，在画布上拖动或点击添加标注。", 13, Muted);
                tip.TextWrapping = TextWrapping.Wrap;
                Add(tip);
            }
            foreach (var m in doc.Items.AsEnumerable().Reverse().Take(150))
            {
                var label =
                    Txt((m.Locked ? "◇ " : "") + (m.Hidden ? T("隐藏  ") : "") + T(m.Kind) + "  " + m.Text.Replace("\n", " "),
                        13, board.Selected.Contains(m) ? Accent : Ink);
                label.Width = 129;
                var btn = ButtonOf(label,
                                   () =>
                                   {
                                       board.ToolName = "选择";
                                       board.Select(m, Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
                                   },
                                   "选择图层", 136, 32, board.Selected.Contains(m) ? Paint(Soft) : null);
                Add(Stack(true, btn,
                          Tool("无痕", "切换显示",
                               () =>
                               {
                                   board.Before();
                                   m.Hidden = !m.Hidden;
                                   board.Sync(true);
                               },
                               m.Hidden, 31),
                          ButtonOf(Txt(m.Locked ? "解锁" : "锁定", 11),
                                   () =>
                                   {
                                       board.Before();
                                       m.Locked = !m.Locked;
                                       board.Sync(true);
                                   },
                                   "切换锁定", 44, 31)),
                    3);
            }
        }
        // 按选中集合组合、置顶、对齐或等距排列，不影响锁定对象。
        void Layers()
        {
            var items = board.Selected.Where(m => !m.Locked).ToList();
            if (items.Count == 0)
            {
                Notify("先选择一个对象");
                return;
            }
            string group = Guid.NewGuid().ToString("N");
            // 分开显示排列和层序，避免对象增多时菜单溢出小尺寸屏幕。
            void Align() => Menu(Item("左对齐", () => board.ArrangeSelection(true, 0)),
                                 Item(L("水平居中", "Center horizontally"), () => board.ArrangeSelection(true, 1)),
                                 Item(L("右对齐", "Align right"), () => board.ArrangeSelection(true, 2)),
                                 Item("顶部对齐", () => board.ArrangeSelection(false, 0)),
                                 Item(L("垂直居中", "Center vertically"), () => board.ArrangeSelection(false, 1)),
                                 Item(L("底部对齐", "Align bottom"), () => board.ArrangeSelection(false, 2)), null,
                                 Item("水平等距", () => board.ArrangeSelection(true, 3)),
                                 Item("垂直等距", () => board.ArrangeSelection(false, 3)));
            Menu(Item(L("格式刷 · 点击目标", "Style brush · click target"),
                      () =>
                      {
                          board.BrushStyle = items.Last().StyleCopy();
                          board.Pick("选择");
                      }),
                 Item(L("保存样式预设", "Save style"),
                      () =>
                      {
                          board.Before();
                          var list = board.D.S.Presets;
                          if (list.Count >= 12)
                              list.RemoveAt(0);
                          list.Add(items.Last().StyleCopy());
                          board.Sync(true);
                      }),
                 Item(L("应用预设", "Apply preset"),
                      () =>
                      {
                          var list = board.D.S.Presets;
                          if (list.Count == 0)
                          {
                              Notify(L("请先保存预设", "Save a style first."));
                              return;
                          }
                          Menu(list.Select((s, i) => Item($"{i+1}  {T(s.Kind)}   {s.Color}   {s.Width}px",
                                                          () => board.Change(o => o.StyleFrom(s))))
                                   .ToArray());
                      }),
                 Item("移到最上层", () => board.Reorder(true, true)), Item("移到最下层", () => board.Reorder(false, true)),
                 Item(L("上移一层    Ctrl + ]", "Bring forward    Ctrl + ]"), () => board.Reorder(true, false)),
                 Item(L("下移一层    Ctrl + [", "Send backward    Ctrl + ["), () => board.Reorder(false, false)),
                 Item("组合", () => board.Change(m => m.Group = group)), Item("解组", () => board.Change(m => m.Group = "")),
                 Item(L("对齐与等距…", "Align and distribute…"), Align),
                 Item("复制对象到其他工程  Ctrl+Shift+C", CopyObjects),
                 Item("应用末项样式", () => board.Change(m =>
                                                         {
                                                             m.Color = items.Last().Color;
                                                             m.Width = items.Last().Width;
                                                             m.Size = items.Last().Size;
                                                         })));
        }
        // 只在程序内缓存普通对象；无痕图层不进入跨工程剪贴板。
        void CopyObjects()
        {
            if (priv)
                return;
            copiedMarks = Json().Serialize(board.Selected);
            Notify("已复制对象 · Ctrl + V 粘贴");
        }
        // 提供图像变换、创意特效与安全合成导出入口。
        void More()
        {
            var d = board.D;
            Menu(Item("灵感卡片 · 自动配色", () => Cards(d.Render(), priv)),
                 Item("像素测量", () => Px.Measure(d.Render(), priv)), Item("图像调整 / 冻结画面玩具", () => Play(board)),
                 Item("导出图文教程", () => Tutorial(d, priv)),
                 Item("聚光连播 · 生成 GIF 动图", () => Story(new List<Doc> { Doc.Open(d.Base, d.State()) }, priv)),
                 Item("脱敏预览 · 仅导出黑色遮挡图", Redact), null,
                 Item("顺时针旋转 90°", () => board.TransformScene("turn")),
                 Item("水平翻转", () => board.TransformScene("flip")),
                 Item("垂直翻转", () => board.TransformScene("vertical")),
                 Item("按宽度缩放",
                      () =>
                      {
                          if (int.TryParse(Prompt("目标宽度（像素）", d.W.ToString()), out int w) && w > 0)
                              board.TransformScene("size", w / (double)d.W);
                      }),
                 Item("定尺寸裁剪",
                      () =>
                      {
                          var s = Prompt("输入左、上、宽、高，用逗号分隔", $"0,0,{d.W},{d.H}")?.Replace('，', ',').Split(',');
                          if (s?.Length == 4)
                          {
                              var n = s.Select(int.Parse).ToArray();
                              board.Cut(new Rect(n[0], n[1], n[2], n[3]));
                          }
                      }),
                 Item("去白边", () => board.Cut(TrimArea(d.Render()))),
                 Item("添加留白",
                      () =>
                      {
                          if (int.TryParse(Prompt("白边宽度", "36"), out int n) && n > 0)
                              board.TransformScene("pad", 1, n, n, n, n, "White");
                      }),
                 Item(L("扩展画布", "Extend canvas"), ExtendCanvas), Item("另存可编辑工程", () => SaveProject()),
                 Item("粘贴对象", PasteObjects));
        }
        // 以不透明黑色区域为最后一层，拒绝可能再次暴露原文的图层组合。
        void Redact()
        {
            Bmp flat;
            int count;
            try
            {
                flat = FlatRedaction(board.D, out count);
            }
            catch (InvalidOperationException error)
            {
                Dialog(error.Message);
                return;
            }
            if (!Consent(priv))
                return;
            if (Ask(L(
                    $"将覆盖 {count} 处。旋转区域会遮盖整个外接矩形。请逐处核对下一步预览。历史、工程和外部备份仍可能包含原文。",
                    $"Cover {count} areas. Rotated masks cover their full bounding boxes. Check every area in the preview. Earlier copies, history and projects may still contain the source.")))
                Export(flat);
        }
        // 保存带原图的工程包；失败或取消时仍标记为未保存。
        bool SaveProject()
        {
            if (!Consent(priv) || !Ask("可编辑工程包含完整底图和隐藏对象，请勿直接分享含敏感信息的工程。继续另存吗？"))
                return false;
            string path = ChoosePath("可编辑工程", "pxsnip");
            if (path == null)
                return false;
            var file = Atomic(path, board.D.Pack());
            board.Dirty = false;
            Notify(priv ? L("已另存无痕工程", "Private project saved") : T("工程已保存  ") + Path.GetFileName(file), !priv);
            return true;
        }
        // 向输出通道发送当前工程并记录已导出状态。
        void Send(string action)
        {
            if (Dispatch(board.D, action, priv))
            {
                lastOutput = action;
            }
        }
        // 恢复内部对象副本，避免原工程和新工程共享引用。
        void PasteObjects()
        {
            if (string.IsNullOrEmpty(copiedMarks))
                return;
            InsertCopies(Json().Deserialize<List<Mark>>(copiedMarks));
        }
        // 将独立对象副本加入当前工程。重新映射组合号以便原件和副本可以分开选择。
        void InsertCopies(List<Mark> list)
        {
            board.Before();
            board.ToolName = "选择";
            foreach (var g in list.Where(m => !string.IsNullOrEmpty(m.Group)).GroupBy(m => m.Group).ToList())
            {
                string key = Guid.NewGuid().ToString("N");
                foreach (var mark in g)
                    mark.Group = key;
            }
            board.Selected.Clear();
            foreach (var m in list)
            {
                m.Move(16, 16);
                board.D.Items.Add(m);
                board.Selected.Add(m);
            }
            board.Sync(true);
        }
        // 输入框优先，其余热键控制选中对象和导出。
        void Keys(object sender, KeyEventArgs e)
        {
            if (e.OriginalSource is TextBox || e.OriginalSource is ComboBox || e.OriginalSource is Slider)
                return;
            bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            var k = e.Key;
            e.Handled = true;
            if (k == Key.Enter && board.FinishVertices())
                return;
            if (board.Working && k != Key.Escape)
            {
                if (ctrl && k == Key.Z)
                    board.Cancel();
                return;
            }
            if (ctrl && k == Key.K)
            {
                ToolShelf();
                return;
            }
            if (DrawingKey(board, k))
                return;
            int step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
            if (k == Key.Escape)
            {
                if (!board.Cancel())
                    Close();
            }
            else if (ctrl && k == Key.C)
            {
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                    CopyObjects();
                else
                    Send("复制");
            }
            else if (ctrl && k == Key.V)
                PasteObjects();
            else if (ctrl && k == Key.S)
                Send("保存");
            else if (ctrl && (k == Key.Y || k == Key.Z))
                board.Undo(k == Key.Y || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
            else if (ctrl && k == Key.A)
            {
                board.Pick("选择");
                board.Selected.AddRange(board.D.Items.Where(a => !a.Hidden && !a.Locked));
                board.Sync();
            }
            else if (ctrl && k == Key.D && board.Selected.Count > 0)
            {
                var list = Json().Deserialize<List<Mark>>(Json().Serialize(board.Selected.Where(a => !a.Locked).ToArray()));
                if (list.Count > 0)
                    InsertCopies(list);
            }
            else if (ctrl && k == Key.G && board.Selected.Any(m => !m.Locked))
            {
                string group = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? "" : Guid.NewGuid().ToString("N");
                if (group == "" || board.Selected.Count(m => !m.Locked) > 1)
                    board.Change(m => m.Group = group);
            }
            else if (ctrl && (k == Key.OemOpenBrackets || k == Key.OemCloseBrackets))
                board.Reorder(k == Key.OemCloseBrackets, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
            else if (ctrl && k == Key.D0)
                Fit();
            else if (ctrl && k == Key.D1)
                Zoom(1);
            else if (k == Key.Delete)
                board.Delete();
            else if (k == Key.O)
                Recognize(board.D.Render(), priv);
            else if (k >= Key.Left && k <= Key.Down)
                board.Nudge(k == Key.Left    ? -step
                            : k == Key.Right ? step
                                             : 0,
                            k == Key.Up     ? -step
                            : k == Key.Down ? step
                                            : 0,
                            e.IsRepeat);
            else
                e.Handled = false;
        }
    }
}
