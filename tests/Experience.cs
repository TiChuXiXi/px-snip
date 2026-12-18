// 面向用户流程的 STA 集成测试。所有窗口仅加载测试程序自身创建的图文，不读系统剪贴板。
static partial class Px
{
    // 查询指定窗口在系统层叠关系中的邻居，仅用于核对私人测试窗口自身的投影位置。
    [DllImport("user32")]
    static extern IntPtr GetWindow(IntPtr hwnd, uint kind);
    // 实测同色背景、隐藏、最大化和关闭。回调接受断言与说明，写出隔离样例，不触及其他窗口。
    static async Task Edges(Action<bool, string> check)
    {
        int start = Depth.Live;
        var old = cfg.Theme;
        foreach (string name in new[] { "幻雾", "幽夜" })
        {
            cfg.Theme = name;
            var w = new Shell("边缘验证", 480, 250, false);
            w.Host.Children.Add(
                Pad(Box(Stack(false, Txt(L("同色边界", "Window contrast"), 25, Ink, true),
                              Pad(Txt(L("窗口外缘保留投影，内容尺寸保持不变。", "Shadows stay outside the captured content."),
                                      14, Muted),
                                  0, 9)),
                        Paper, 12, 26),
                    20, 6, 20, 20));
            w.Show();
            await Task.Delay(60);
            IntPtr h = new WindowInteropHelper(w).Handle;
            IntPtr s = w.depth.Handle;
            check(w.depth.Visible && IsWindowVisible(s) && GetWindow(h, 2) == s &&
                      (GetStyle(s, -20).ToInt64() & 0x8000020) == 0x8000020,
                  "passive shadow behind " + name);
            w.Left -= 35;
            w.Top += 6;
            await Task.Delay(35);
            GetWindowRect(h, out var front);
            GetWindowRect(s, out var back);
            check(front.l - back.l == back.r - front.r && front.t - back.t == back.b - front.b && front.l - back.l >= 38,
                  "shadow follows move " + name);
            int width = (int)w.ActualWidth, height = (int)w.ActualHeight;
            var sample = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            sample.Render(w);
            var composite = Draw(width + 120, height + 120,
                                 c =>
                                 {
                                     c.DrawRectangle(Paint(Dark ? "#282736" : "#F5F4FC"), null,
                                                     new Rect(0, 0, width + 120, height + 120));
                                     var r = new Rect(60, 60, width, height);
                                     Depth.Render(c, r, true, false, Dark);
                                     c.DrawImage(sample, r);
                                 });
            File.WriteAllBytes(Path.Combine(Root, "edge-" + name + ".png"), Png(composite));
            check(Sample(composite, 58, 160).R < Sample(composite, 47, 160).R &&
                      Sample(composite, 47, 160).R < Sample(composite, 20, 160).R,
                  "shadow contrast falloff " + name);
            w.Hide();
            check(!IsWindowVisible(s), "shadow hidden " + name);
            w.Show();
            w.WindowState = WindowState.Maximized;
            await Task.Delay(35);
            check(!IsWindowVisible(s), "shadow off maximized " + name);
            w.WindowState = WindowState.Normal;
            await Task.Delay(60);
            check(IsWindowVisible(s), "shadow restored " + name);
            w.Close();
            check(Depth.Live == start, "shadow released " + name);
        }
        cfg.Theme = old;
    }

    // 以固定步进逐帧采样角色，回调接收像素与生命周期的断言，结束后还原测试配置。
    static async Task PetChecks(Action<bool, string> check)
    {
        var poses = Enum.GetValues(typeof(Pose)).Cast<Pose>().ToArray();
        // 同一初始条件，给一只猫的线球施加点击冲量并跟踪轨迹，验证独立性和有限边界。
        var cat = new Familiar();
        var peer = new Familiar();
        cat.React(Pose.Pounce);
        peer.React(Pose.Pounce);
        var initial = cat.Ball;
        bool hit = cat.Bat(new P(9 + initial.X * .255, 6 + initial.Y * .255));
        cat.Advance(.09, new P(0, 0));
        peer.Advance(.09, new P(0, 0));
        check(!Animated || hit && cat.Ball.Y < peer.Ball.Y - 9 && !cat.Bat(new P(-100, -100)),
              "yarn reacts only to a local tap");
        bool bounded = true;
        for (int i = 0; i < 128; i++)
        {
            cat.Advance(.016, new P(65, 130));
            bounded &= cat.Ball.X >= 123 && cat.Ball.X <= 334 && cat.Ball.Y >= 305 && cat.Ball.Y <= 514;
        }
        check(bounded, "yarn stays within reach through repeated impacts");
        var frames = new List<Bmp>();
        foreach (var pose in poses)
        {
            var f = new Familiar();
            f.Measure(new Size(178, 168));
            f.Arrange(new Rect(0, 0, 178, 168));
            f.React(pose);
            for (int j = 0; j < 3; j++)
            {
                for (int i = 0; i < 11; i++)
                    f.Advance(.033, new P(135, 82));
                f.InvalidateVisual();
                f.UpdateLayout();
                var rt = new RenderTargetBitmap(178, 168, 96, 96, PixelFormats.Pbgra32);
                rt.Render(f);
                frames.Add(rt);
            }
            check(frames.Skip(frames.Count - 3).Select(Digest).Distinct().Count() == 3, "articulated motion " + pose);
        }
        check(frames.Where((b, i) => i % 3 == 1).Select(Digest).Distinct().Count() == poses.Length,
              "distinct character poses");
        var sheet =
            Draw(890, 576,
                 c =>
                 {
                     c.DrawRectangle(Paint("#EBE7FF"), null, new Rect(0, 0, 890, 576));
                     for (int i = 0; i < poses.Length; i++)
                     {
                         int x = i % 5 * 178, y = i / 5 * 192;
                         c.DrawImage(frames[3 * i + 1], new Rect(x, y, 178, 168));
                         c.DrawText(TextRun(poses[i].ToString(), 13, Paint("#4A397B"), "Segoe UI"), new P(x + 68, y + 159));
                     }
                 });
        File.WriteAllBytes(Path.Combine(Root, "poses.png"), Png(sheet));
        if (Environment.GetEnvironmentVariable("PX_PREVIEWS") == "1")
            File.WriteAllBytes(Path.Combine(Root, "cat.gif"), EncodeFrames(CatFrames(), 6));
        if (Environment.GetEnvironmentVariable("PX_ART_ONLY") == "1")
        {
            File.WriteAllBytes(Path.Combine(Root, "hero.png"), Png(Example().Base));
            return;
        }
        var old = cfg;
        cfg = new Config { Pet = true };
        PetState();
        await Task.Delay(70);
        var actor = (Familiar)((Viewbox)pet.Content).Child;
        for (int i = 0; i < 12; i++)
            actor.StrokeHead(new P(62 + 17 * Math.Sin(i), 40), i * .055);
        check(!Animated || actor.State == Pose.Nuzzle, "stroke forehead triggers nuzzle");
        petReact("放大镜");
        check(!Animated || actor.State == Pose.Read && actor.Running, "read reaction");
        petReact("压缩");
        check(!Animated || actor.State == Pose.Press, "interrupt reaction");
        pet.Hide();
        check(!actor.Running && Familiar.Playing == 0, "hidden stops animation");
        pet.Show();
        cfg.Motion = false;
        PetState();
        check(Familiar.Playing == 0, "reduced motion releases all timers");
        cfg.Pet = false;
        PetState();
        check(pet == null && petReact == null && Familiar.Playing == 0, "disabled pet releases timers");
        cfg = old;
    }

    // 以固定时间步推进实际角色，返回可重复对照的动画帧，背景仅包含纯色。
    static IEnumerable<Bmp> CatFrames()
    {
        var f = new Familiar();
        f.Measure(new Size(178, 168));
        f.Arrange(new Rect(0, 0, 178, 168));
        foreach (var pose in new[] { Pose.Idle, Pose.Wave, Pose.Carry, Pose.Read, Pose.Press, Pose.Recycle, Pose.Spin,
                                     Pose.Nuzzle, Pose.Groom, Pose.Stretch, Pose.Pounce, Pose.Snap, Pose.Sleep })
        {
            f.React(pose);
            for (int i = 0; i < 35; i++)
            {
                f.Advance(.06, new P(89 + Math.Sin(i * .12) * 64, 80 + Math.Cos(i * .24) * 50));
                f.InvalidateVisual();
                f.UpdateLayout();
                var v = new DrawingVisual();
                using (var dc = v.RenderOpen())
                {
                    dc.DrawRectangle(Paint("#EDEAFF"), null, new Rect(0, 0, 356, 336));
                    dc.DrawRectangle(
                        new VisualBrush(f) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 178, 168) },
                        null, new Rect(0, 0, 356, 336));
                }
                var frame = new RenderTargetBitmap(356, 336, 96, 96, PixelFormats.Pbgra32);
                frame.Render(v);
                frame.Freeze();
                yield return frame;
            }
        }
    }

    // 递归枚举测试窗口内部的一类控件，不访问其他进程。
    static IEnumerable<T> Controls<T>(DependencyObject parent)
        where T : DependencyObject
    {
        if (parent is T element)
            yield return element;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            foreach (var child in Controls<T>(VisualTreeHelper.GetChild(parent, i)))
                yield return child;
    }
    // 通过可访问名称触发真实按钮事件，未找到或按钮被禁用就令回归失败。
    static void PressButton(Window w, string name)
    {
        var button = Controls<Button>(w).First(b => System.Windows.Automation.AutomationProperties.GetName(b) == T(name) &&
                                                    b.IsEnabled);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    // 用合成底图重放编辑工作流，断言可见像素、工程数据和撤销序列，快照只保存自己的窗口。
    static void EditorFlows(Action<bool, string> check, Action<Window, string> preview)
    {
        var src = Example().Base;
        var b = new Board(new Doc(src));
        // 接收工具、起终点和修饰键，在当前测试画布提交一笔并返回当前对象。
        Mark Drag(string name, P from, P to, ModifierKeys keys = ModifierKeys.None)
        {
            b.Pick(name);
            b.Press(from);
            b.Travel(to, keys);
            b.Release();
            return b.Current;
        }
        var arrow = Drag("箭头", new P(120, 80), new P(290, 83), ModifierKeys.Shift);
        check(arrow.Y == arrow.V && arrow.U > 289, "constrained drag horizontal");
        var curve = Drag("贝塞尔", new P(40, 200), new P(340, 250));
        var original = curve.Handles()[0];
        var to = original + new Vector(15, -35);
        b.Pick("选择");
        b.Select(curve);
        b.Press(original);
        b.Travel(to);
        b.Release();
        check((curve.Trail[0] - to).Length < .01 && curve.A == new P(40, 200), "bezier control without endpoint drift");
        b.Pick("多边形");
        foreach (var pt in new[] { new P(60, 320), new P(160, 370), new P(80, 450) })
            b.Press(pt);
        b.FinishVertices();
        check(b.Current.Trail.Count == 3 && b.Hit(new P(81, 399)) != null, "polygon points and fill hit");
        var box = Drag("矩形", new P(450, 145), new P(650, 330));
        b.Pick("选择");
        b.Select(box);
        b.Press(box.A);
        b.Travel(new P(420, 125));
        b.Release();
        check(box.A == new P(420, 125) && box.Z == new P(650, 330), "northwest grip keeps opposite corner");
        b.Select(arrow, true);
        b.Select(arrow, true);
        check(b.Selected.Count == 1, "ctrl selection toggles");
        box.Angle = 32;
        var fixedPoint = box.Visual().Transform(box.Z);
        b.Press(box.Visual().Transform(box.A));
        b.Travel(new P(373, 90));
        b.Release();
        check((fixedPoint - box.Visual().Transform(box.Z)).Length < .02, "rotated grip keeps opposite corner");
        b.Undo();
        string state = b.D.State();
        b.Pick("画笔");
        b.Press(new P(11, 10));
        b.Travel(new P(24, 37));
        b.Cancel();
        check(b.D.State() == state && b.CanRedo, "cancel preserves redo");
        b.Undo(true);
        var lens = Drag("放大镜", new P(615, 400), new P(885, 570));
        lens.Shape = "圆角矩形";
        lens.Nearest = true;
        b.Pick("选择");
        b.Select(lens);
        b.Press(Center(lens.Area));
        b.Travel(new P(590, 379));
        b.Release();
        check(lens.SamplePoint == new P(590, 379) && lens.X == 615, "independent lens sampling");
        var raw = Digest(src);
        int count = b.D.Items.Count;
        b.TransformScene("turn");
        b.TransformScene("flip");
        b.TransformScene("vertical");
        b.TransformScene("pad", 1, 3, 5, 4, 6);
        b.TransformScene("size", .5);
        var packed = Doc.Unpack(b.D.Pack());
        check(packed.Items.Count == count && packed.Items.Last().Linked && packed.W == 308,
              "reframe retains objects and linked source");
        for (int i = 0; i < 5; i++)
            b.Undo();
        check(Digest(b.D.Base) == raw && b.D.Items.Last().SamplePoint == new P(590, 379), "undo full reframe");
        var text = new Mark { Kind = "文字", Text = "Hello 你好 🌐", X = 255, Y = 392, Size = 39, Color = "#22213A" };
        app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                                   new Action(() =>
                                              {
                                                  var w = app.Windows.OfType<Shell>().Last();
                                                  var input = Controls<TextBox>(w).First();
                                                  input.Select(0, 5);
                                                  PressButton(w, L("斜体", "Italic"));
                                                  PressButton(w, L("下划线", "Underline"));
                                                  PressButton(w, L("阴影", "Shadow"));
                                                  preview(w, "type");
                                                  PressButton(w, L("应用", "Apply"));
                                              }));
        check(ComposeText(text) && text.Runs.Count == 2 && text.Shadow, "rich text actual controls");
        Retext(text, "NEW " + text.Text);
        check(text.Runs[0].Offset == 4, "range follows text insertion");
        text.Background = "#FFFFFF";
        b.D.Items.Add(text);
        var focus = Drag("聚光", new P(420, 190), new P(689, 375));
        focus.Shape = "圆角矩形";
        b.D.S.Outline = true;
        b.D.S.Gray = true;
        b.D.S.Glow = 20;
        b.D.S.BackBlur = 6;
        b.Pick("选择");
        b.Select(b.D.Items[1]);
        b.Dirty = false;
        var next = Doc.Unpack(b.D.Pack());
        var left = b.D.Render();
        var right = next.Render();
        if (Digest(left) != Digest(right))
        {
            var map = Difference(left, right, 0, out long pixels);
            Difference(left, right, 1, out long strong);
            Console.WriteLine(
                $"DIFF {pixels} strong {strong} state {b.D.State()==next.State()} base {Digest(b.D.Base)==Digest(next.Base)} {b.D.Base.Format} {next.Base.Format}");
            File.WriteAllBytes(Path.Combine(Root, "render-diff.png"), Png(map));
            for (int k = 0; k <= next.Items.Count; k++)
            {
                var d1 = Doc.Open(b.D.Base, b.D.State());
                var d2 = Doc.Open(next.Base, next.State());
                d1.S.Items = d1.Items.Take(k).ToList();
                d2.S.Items = d2.Items.Take(k).ToList();
                Difference(d1.Render(), d2.Render(), 0, out long countDiff);
                Console.WriteLine($"layers {k}: {countDiff}");
            }
        }
        check(Digest(left) == Digest(right) && next.Items.Any(m => m.Runs.Count == 2),
              "rich scene identical after project reopen");
        var ed = new Editor(next);
        ed.Show();
        ed.board.Select(next.Items[1]);
        preview(ed, "advanced");
        ed.Close();
        var steps = Example();
        steps.Items.Add(new Mark { Kind = "序号", X = 450, Y = 350, Number = 3 });
        var sb = new Board(steps);
        sb.Select(steps.Items[1]);
        sb.Delete();
        check(sb.D.StepNumbers().Values.SequenceEqual(new[] { 1, 2 }), "T02 delete renumbers");
        sb.Undo();
        var reopened = Doc.Unpack(sb.D.Pack());
        var keep = reopened.Items[0].Color;
        reopened.Items[1].Color = "#00AA55";
        Encode(reopened.Render(), "JPEG", 60);
        check(reopened.StepNumbers().Count == 3 && reopened.Items[0].Color == keep &&
                  Digest(reopened.Base) == Digest(steps.Base),
              "T02 undo reopen change step 2 export JPEG60");
    }

    // 在临时库及实际透明贴图窗口上检查纸面、误操作、折叠、还原和停止；不读取用户窗口。
    static async Task PinFlows(Action<bool, string> check, Action<Window, string> preview)
    {
        var test = Resize(Example().Base, .48);
        var old = cfg;
        cfg = new Config { RestorePins = true, Physics = true, Motion = true, Mode = "趣味" };
        var toss = new Toss();
        toss.Begin(new D.Point(0, 0), 0);
        for (int i = 1; i <= 6; i++)
            toss.Add(new D.Point(i * 20, 0), i * .012, 1);
        check(toss.Release(new D.Point(120, 0), .075, 1).X > 1250 && toss.Release(new D.Point(120, 0), .25, 1).Length == 0,
              "throw distinguishes release and hold");
        for (int i = 0; i < 5; i++)
            toss.Add(new D.Point((i % 2) * 120, 0), .25 + .07 * i, 1);
        check(toss.Shaken(.55) && !toss.Shaken(.89), "shake requires fresh reversals");
        // 指针位置由宿主决定，碰撞不能把拖住的窗口弹离鼠标。
        Rect work = new Rect(-1920, -200, 1920, 1080);
        var held = new Body { Room = work, Bounds = new Rect(-1010, 50, 130, 90) };
        var loose = new Body { Room = work, Bounds = new Rect(-972, 55, 75, 83) };
        var fixedPin = new Body { Room = work, Bounds = loose.Bounds, Fixed = true };
        var still = fixedPin.Bounds;
        check(held.Sweep(new[] { loose, fixedPin }, new Rect(-1270, 50, 130, 90), new Vector(920, 0)) && loose.Active &&
                  loose.Speed.X > 0 && loose.Bounds.Left >= held.Bounds.Right - 1 && fixedPin.Bounds == still,
              "drag pushes loose pins and respects locked pins");
        var pile = Enumerable.Range(0, 5)
                       .Select(i => new Body { Room = work, Bounds = new Rect(-550, 670 - i * 136, 150, 106), Material = i })
                       .ToArray();
        foreach (var member in pile)
            member.Launch(new Vector());
        for (int i = 0; i < 3600; i++)
            Body.Step(pile, 1d / 240, true, true);
        Console.WriteLine("Stack " + string.Join(" ", pile.Select(v => $"{v.Bounds.Y:0.00}/{v.Speed.Y:0.00}/{v.Active}")));
        check(pile.All(p => !p.Active && p.Speed.Length == 0) &&
                  Enumerable.Range(1, 4).All(i => Math.Abs(pile[i].Bounds.Bottom - pile[i - 1].Bounds.Top) < 1.5),
              "five materials stack then sleep");
        var amplitude = new List<double>();
        for (int i = 0; i < 5; i++)
        {
            var mesh = new PaperMesh(test);
            mesh.Configure(508, 293, i);
            mesh.Grab(new P(0, 0));
            mesh.Pull(new Vector(1450, 220));
            for (int k = 0; k < 5; k++)
                mesh.Step(1.0 / 120);
            amplitude.Add(mesh.Deflection);
            check(mesh.Vertex(0, 0).Length < mesh.Vertex(20, 14).Length * .52 && mesh.Deflection > .01,
                  "point constrained " + Materials[i]);
            mesh.Drop();
            mesh.Impact(new Vector(850, -200));
            mesh.Step(.016);
            check(mesh.Energy > 1 && mesh.Moving, "edge impulse " + Materials[i]);
            for (int k = 0; k < 500; k++)
                mesh.Step(1.0 / 120);
            check(!mesh.Moving && mesh.Deflection == 0, "mesh settles " + Materials[i]);
        }
        check(amplitude.Distinct().Count() == 5 && amplitude[1] < amplitude[0] && amplitude[4] > amplitude[0],
              "five materials respond differently");
        Console.WriteLine("Peak offsets " + string.Join(", ", amplitude.Select(a => a.ToString("0.00"))));
        var pin = new Pin(test);
        pin.Show();
        await Task.Delay(80);
        var hash = Digest(pin.Source);
        var width = pin.Width;
        if (Animated)
        {
            pin.BeginFlex(new P(0, 0));
            pin.Pull(new Vector(1650, 340));
            await Task.Delay(75);
            check(pin.Mesh.Moving && pin.Flexing, "real pin sheet running");
            preview(pin, "paper");
            pin.Mesh.Drop();
            Halt();
            check(!pin.Flexing && pin.Mesh.Deflection == 0, "pause restores flat paper");
            pin.Fold();
            await Task.Delay(240);
            preview(pin, "folding");
            await Task.Delay(400);
            check(pin.Folded && pin.Width < width && pin.Mesh.Crease == 1 && !pin.Flexing, "crumple complete");
            preview(pin, "folded");
            pin.Fold();
            await Task.Delay(580);
            check(pin.Width == width && !pin.Folded && Digest(pin.Source) == hash, "unfold exact original");
        }
        pin.body.Material = 3;
        pin.Topmost = false;
        pin.Scale(119);
        pin.RestoreFold(width);
        pin.ToggleLock();
        StorePins();
        pin.Close();
        Revive();
        check(pins.Count == 1 && pins[0].Folded && pins[0].OpenWidth == width && pins[0].body.Fixed && !pins[0].Topmost,
              "undo close restores folded state, lock and z-order");
        pins[0].Close();
        Restore();
        check(pins.Count == 1 && pins[0].body.Material == 3 && pins[0].Folded && pins[0].body.Fixed && !pins[0].Topmost &&
                  Digest(pins[0].Source) == hash,
              "restart preserves pin flags");
        pins[0].Close();
        closedPins.Clear();
        db.Q("DELETE FROM pins");
        cfg = old;
    }

    // 在万条记录上快速连续切页，检查旧请求丢弃、可视卡片读取数量、页面记忆及年月日展开。
    static async Task GalleryFlows(Action<bool, string> check, Action<Window, string> preview)
    {
        thumbReads = 0;
        lastLibraryRange = "全部";
        lastLibraryPage = 0;
        libraryList = false;
        Library();
        await Task.Delay(530);
        int first = thumbReads;
        check(first > 0 && first < 32, "viewport decodes " + first + " of 32");
        PressButton(library, "下一页");
        library.UpdateLayout();
        PressButton(library, "下一页");
        library.UpdateLayout();
        await Task.Delay(630);
        check(thumbReads > first && thumbReads <= first + 32, "skip stale page");
        preview(library, "history-large");
        library.Close();
        Library();
        await Task.Delay(260);
        check(Controls<TextBlock>(library).Any(t => t.Text.StartsWith("3 / ")), "library page restored");
        PressButton(library, L("按日期", "Dates"));
        await Task.Delay(120);
        var tree = app.Windows.OfType<Shell>().Last();
        preview(tree, "dates");
        var expanders = Controls<Expander>(tree).ToList();
        check(expanders.Count >= 2 && expanders[0].IsExpanded && expanders[1].IsExpanded, "year and month tree");
        var day =
            Controls<Button>(tree).First(b => System.Windows.Automation.AutomationProperties.GetName(b).Contains("  ·  "));
        day.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(170);
        check(library.IsLoaded && Controls<TextBlock>(library).Any(
                                      t => t.Text.Contains(DateTime.Today.ToString("yyyy-MM", CultureInfo.InvariantCulture))),
              "filter actual day");
        library.Close();
        lastLibraryRange = "全部";
        lastLibraryPage = 0;
        var timeline = Timeline(0);
        await Task.Delay(90);
        PressButton(timeline, L("固定参考", "Reference"));
        PressButton(timeline, "下一页");
        var range = Controls<Slider>(timeline).First();
        range.Value = 37;
        check(range.IsEnabled && Controls<Image>(timeline).Any(p => Math.Abs(p.Opacity - .37) < .001),
              "timeline reference overlay");
        preview(timeline, "timeline");
        timeline.Close();
        var lru = new PictureCache(16);
        var dot = Bitmap(2, 1, new byte[8]);
        lru.Put(1, dot);
        lru.Put(2, dot);
        lru.Get(1);
        lru.Put(3, dot);
        check(lru.Used == 16 && lru.Get(2) == null && lru.Get(1) != null, "LRU evicts oldest");
    }

    // 短图和长图效果使用实际像素断言。合成样张仅用于核对，不写入个人图库。
    static void EffectsCheck(Action<bool, string> check, Action<Window, string> preview)
    {
        var sample = Resize(Example().Base, .4);
        var initial = Digest(sample);
        var palette = Palette(sample);
        var cards = new List<Bmp>();
        var digests = new HashSet<string>();
        for (int i = 0; i < CardStyles.Length; i++)
        {
            var tile = Compose(sample, i, 75, "Moment", palette, 0);
            check(tile.PixelWidth > sample.PixelWidth && digests.Add(Digest(tile)), "distinct card " + CardStyles[i]);
            cards.Add(Resize(tile, .45));
        }
        File.WriteAllBytes(Path.Combine(Root, "styles.png"), Png(Join(cards, 2, 12)));
        foreach (int i in Enumerable.Range(1, 23).Where(i => i != 19 && i != 20))
        {
            int value = i is 13 or 14 or 15 ? 85 : 70;
            var processed = Warp(sample, i, 318, 90, value);
            check(Digest(processed) != initial, "effect changes pixels " + i);
        }
        var stroke = new Dab { Erase = true, Radius = 22, Points = new List<P> { new P(41, 81), new P(200, 81) } };
        var erased = Replay(sample, new[] { stroke });
        check(Sample(erased, 100, 81).A == 0 && Sample(erased, 220, 37) == Sample(sample, 220, 37),
              "eraser only affects brushed region");
        var liquid = new Dab { Radius = 45, Points = new List<P> { new P(244, 110), new P(305, 150) } };
        var doc = new Doc(sample);
        doc.S.Strokes.Add(liquid);
        check(Digest(doc.Render()) != initial && Digest(doc.Render()) == Digest(Doc.Unpack(doc.Pack()).Render()),
              "liquify reproducible strokes");
        var board = new Board(doc);
        string before = doc.State();
        app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                                   new Action(() =>
                                              {
                                                  var w = app.Windows.OfType<Shell>().Last();
                                                  Controls<ComboBox>(w).First().SelectedIndex = 21;
                                                  preview(w, "mirror");
                                                  w.Close();
                                              }));
        Play(board);
        check(!board.CanUndo && doc.State() == before && Digest(sample) == initial, "cancel frozen effects preserves scene");
    }

    // 以已知几何尺寸的合成图验证吸附、换算、亚像素圆弧拟合、负屏幕坐标和透明度模板。
    static void MeasureCheck(Action<bool, string> check, Action<Window, string> preview)
    {
        int w = 240, h = 140;
        var src = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                double dx = Math.Max(0, Math.Abs(x + .5 - 120) - 80), dy = Math.Max(0, Math.Abs(y + .5 - 70) - 30);
                bool inside = dx * dx + dy * dy <= 400;
                src[i] = (byte)(inside ? 0 : 255);
                src[i + 1] = (byte)x;
                src[i + 2] = (byte)(inside ? 25 : 235);
                src[i + 3] = 255;
            }
        var sample = Bitmap(w, h, src);
        var data = new Probe(sample);
        check(data.Snap(new P(24, 68)).X == 20 && data.Band(new P(120, 70)).Height == 100, "snap and band");
        check(data.GradientAngle(new Rect(60, 45, 110, 50)) == 0, "gradient horizontal");
        check(ColorText(Color.FromArgb(0, 2, 7, 255), "{hex} {HEX} {r} {g} {b} {a}") == "#0207FF 0207FF 2 7 255 0",
              "color formatting");
        for (int i = 1; i < src.Length; i += 4)
            src[i] = 100;
        data = new Probe(Bitmap(w, h, src));
        check(Math.Abs(data.Radius(new Rect(20, 20, 200, 100)) - 20) <= 1 &&
                  data.GradientAngle(new Rect(50, 45, 60, 30)) == null,
              "corner fit and flat region");
        var win = Measure(Example().Base, true, new P(-1800, -60));
        win.UpdateLayout();
        var plane = Controls<RulerPlane>(win).Single();
        plane.FocusB = false;
        plane.Place(new P(140, 163));
        plane.FocusB = true;
        plane.Place(new P(720, 331), true);
        check(plane.B.Y == plane.A.Y, "measurement locks axis");
        plane.Place(new P(720, 331));
        var fields = Controls<TextBox>(win).ToList();
        fields.Single(f => f.Text == "96").Text = "144";
        check(Controls<TextBlock>(win).Any(l => l.Text.Contains("-1080, 271")) &&
                  Controls<TextBlock>(win).Any(l => l.Text.Contains("112 DIP")),
              "virtual coordinates and DPI");
        preview(win, "measure");
        win.Close();
    }

    // 使用三张图五个步骤，插入第六个，交错图层，核对四个文档格式的目录。
    static void GuideCheck(Action<bool, string> check, Action<Window, string> preview)
    {
        var docs = new List<Doc> { Example(), Example(), Example() };
        var page = docs[1];
        page.Items.Remove(OrderedSteps(page).Last());
        var first = OrderedSteps(docs[0]);
        first[0].Text = "Open";
        first[1].Text = "Finish";
        first[0].Series = "A";
        first[1].Series = "B";
        var steps = Pages(docs, "标准").SelectMany(p => p.Steps).ToList();
        check(steps.Count == 5 && steps.Last().StartsWith("5."), "three pictures five steps");
        var inserted = new Mark { Kind = "教程", X = 591, Y = 320, Size = 21, Text = "确认 <ok>", Color = "#6543DD" };
        PositionBubble(page, inserted);
        ArrangeStep(page, inserted, 0);
        ArrangeStep(docs[0], first[1], 0);
        var original = page.State();
        var edited = GuideScene(page, "局部放大", 3);
        check(edited.StepNumbers()[OrderedSteps(edited).First()] == 3 && OrderedSteps(edited).First().LocalZoom,
              "number on enlarged figure");
        var pages = Pages(docs, "局部放大");
        check(pages.First().Steps.First() == "1. Finish" && pages[1].Steps.First() == "3. 确认 <ok>" &&
                  pages[2].Steps.Last().StartsWith("6."),
              "insert and reorder without z-order drift");
        check(GuideStyles.Skip(1).Select(s => Digest(GuideScene(page, s, 3).Render())).Distinct().Count() == 6 &&
                  page.State() == original,
              "six tutorial skins preserve source");
        string md = Encoding.UTF8.GetString(Markup(pages, false));
        check(md.Contains("(#s1-0)") && md.Contains("<a id='s1-0'") && md.Contains("3. 确认 &lt;ok&gt;"),
              "Markdown navigation and safe text");
        var doc = Word(pages);
        using (var zip = new ZipArchive(new MemoryStream(doc)))
        {
            using var rd = new StreamReader(zip.GetEntry("word/document.xml").Open());
            string xml = rd.ReadToEnd();
            check(xml.Contains("w:anchor='guide2'") && xml.Contains("w:name='guide2'") &&
                      zip.Entries.Count(e => e.FullName.EndsWith(".png")) == 3,
                  "Word bookmarks and images");
        }
        check(Encoding.ASCII.GetString(Pdf(pages)).Contains("/Type /Outlines /Count 9"),
              "PDF six step bookmarks plus three headings");
        Tutorial(page, true);
        var w = app.Windows.OfType<Shell>().Last();
        w.UpdateLayout();
        Controls<ComboBox>(w).First().SelectedIndex = 4;
        preview(w, "tutorial");
        w.Close();
    }

    // 对不含用户截图的动效采样，校验各模式确实存在时间变化及独立绘制路径。
    static void MotionCheck(Action<bool, string> check)
    {
        var signatures = new HashSet<string>();
        var shots = new List<Bmp>();
        foreach (var mode in Motions.Where(s => s != "随机"))
        {
            var samples = new[] { .24, .49, .72 }.Select(t => Draw(240, 210, c => FinishArt.Frame(c, mode, t))).ToList();
            check(samples.Select(Digest).Distinct().Count() == 3 && signatures.Add(Digest(samples[1])),
                  "motion frames " + mode);
            shots.Add(samples[1]);
        }
        File.WriteAllBytes(Path.Combine(Root, "effects.png"), Png(Join(shots, 2, 3)));
        var old = cfg.Mode;
        cfg.Mode = "自定义";
        cfg.FinishEffect = true;
        Celebrate();
        var initial = flourish;
        Celebrate();
        if (Animated)
            check(initial != null && !initial.IsVisible && flourish != initial, "replace effect");
        flourish?.Close();
        cfg.FinishEffect = false;
        Celebrate();
        check(flourish == null, "disable effect closes timer");
        cfg.FinishEffect = true;
        cfg.Mode = old;
    }

    // 在隔离测试库中模拟磁盘紧张和单图超限，先前记录、收藏及时间数据必须不变。
    static void StorageCheck(Action<bool, string> check)
    {
        long prior = db.N("SELECT count(*) FROM shot");
        int limit = cfg.Megabytes;
        try
        {
            check(NoSpace(0, 1234, 0, 2048).Length > 0 && NoSpace(0, 1234, 0, 9999999).Length == 0,
                  "disk admission pause and resume");
            string probe = "定位 AΩ 📷";
            check(db.TextBytes(probe) == db.N("SELECT length(cast(? as blob))", probe),
                  "archive estimates use actual SQLite text encoding");
            check(IdleBatch(.4, "均衡") == 0 && IdleBatch(.5, "均衡") == 8 && IdleBatch(.85, "均衡") == 16 &&
                      IdleBatch(.96, "均衡") == 32 && IdleBatch(1, "极速") == 0,
                  "idle pack escalates for cold images only");
            // UTF-8 估算会漏掉这类纯英文大对象。实际编码预检必须与最终用量一致。
            cfg.Megabytes = 1;
            string heavy = new string('a', 600000);
            bool over = false;
            try
            {
                EnsureArchiveRoom("fixture", new byte[12], 0, heavy);
            }
            catch (IOException)
            {
                over = true;
            }
            check(over == (db.TextBytes(heavy) > 1048576), "metadata alone cannot evict history");
            var sample = new byte[802 * 560 * 4];
            new Random(517).NextBytes(sample);
            for (int i = 3; i < sample.Length; i += 4)
                sample[i] = 255;
            var b = Bitmap(802, 560, sample);
            bool rejected = false;
            try
            {
                Archive(new Doc(b), b, false);
            }
            catch (IOException)
            {
                rejected = storagePause != "";
            }
            check(rejected && prior > 0 && db.N("SELECT count(*) FROM shot") == prior,
                  "single oversize capture cannot evict old images");
            var spare = Path.Combine(Root, "export-" + Guid.NewGuid().ToString("N") + ".db");
            var keep = Path.Combine(Root, "export-family.db");
            File.WriteAllText(spare, "synthetic");
            File.WriteAllText(keep, "retain");
            File.SetLastWriteTimeUtc(spare, DateTime.UtcNow.AddMinutes(-10));
            File.SetLastWriteTimeUtc(keep, DateTime.UtcNow.AddMinutes(-10));
            check(TemporaryFiles().Any(f => f.FullName == spare) && TemporaryFiles().All(f => f.FullName != keep),
                  "safe cache inventory");
        }
        finally
        {
            cfg.Megabytes = limit;
            storagePause = "";
        }
    }

    // 在编辑窗口实际弹出工具库，搜索、切换工具，验证不会因换肤改变工程像素。
    static void ShelfCheck(Action<bool, string> check, Action<Window, string> preview)
    {
        var before = cfg;
        cfg = new Config { Language = "en", PanelOpacity = 82, Density = 108, Roundness = 50, Speed = 150 };
        var doc = Example();
        string digest = Digest(doc.Render());
        var ed = new Editor(doc, true);
        ed.Show();
        var keys = toolSections.SelectMany(g => g.tools).ToArray();
        check(keys.Length == Tools.Length + Extras.Length &&
                  Tools.Concat(Extras).All(s => keys.Contains(s) && paths.ContainsKey(s)),
              "all tools have groups and vector icons");
        app.Dispatcher.BeginInvoke(
            DispatcherPriority.ApplicationIdle,
            new Action(() =>
                       {
                           var w = app.Windows.OfType<Shell>().Last();
                           preview(w, "shelf-en");
                           var input = Controls<TextBox>(w).Single();
                           input.Text = "arrow";
                           w.UpdateLayout();
                           check(Controls<Button>(w).Count(b => b.ToolTip?.ToString()?.IndexOf(
                                                                    "arrow", StringComparison.OrdinalIgnoreCase) >= 0) == 4,
                                 "search all four arrow tools");
                           input.Text = "贝塞尔";
                           w.UpdateLayout();
                           var result = Controls<Button>(w).Single(b => b.ToolTip?.ToString() == "Bézier");
                           result.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                       }));
        ed.ToolShelf();
        check(ed.board.ToolName == "贝塞尔" && !ed.board.Dirty, "keyboard palette picks non-default tool");
        cfg.Theme = "幽夜";
        cfg.Accent = "#FFF7B1";
        ed.Recolor();
        ed.Refresh();
        check(Digest(ed.board.D.Render()) == digest && Milliseconds(900) == 600 && Corners(14) == 7,
              "appearance independent from project");
        ed.Close();
        cfg = before;
    }

    // 在独立目录创建同名文件、坏图与样本，验证取消、实际字节未覆盖及单项失败不阻塞后续输出。
    static async Task BatchCheck(Action<bool, string> check, Action<Window, string> preview)
    {
        var prior = cfg;
        cfg = new Config();
        check(FormatQuality("JPEG") == 95 && FormatQuality("WebP") == 90 && FormatExact("JXL") && FormatExact("WebP"),
              "format defaults");
        cfg.Lossless = false;
        cfg.Quality = 64;
        cfg.WebQuality = 82;
        cfg.JxlQuality = 49;
        check(FormatExact("JXL") && !FormatExact("WebP") && FormatQuality("JXL") == 49 && FormatQuality("JPEG") == 64,
              "per-codec settings");
        var legacy = ParseConfig("{\"Quality\":71,\"Lossless\":false}");
        check(legacy.WebQuality == 71 && legacy.JxlQuality == 71 && !legacy.JxlExact, "legacy settings upgraded");
        string folder = Path.Combine(Root, "batch"), other = Path.Combine(folder, "second");
        Directory.CreateDirectory(other);
        var original = Synthetic(520, 240);
        var files =
            new[] { Path.Combine(folder, "photo.png"), Path.Combine(folder, "bad.png"), Path.Combine(other, "photo.png") };
        File.WriteAllBytes(files[0], Png(original));
        File.WriteAllText(files[1], "broken");
        File.Copy(files[0], files[2]);
        var jobs = PlanBatch(files, folder, "PNG", "{name}");
        check(jobs.All(f => f.Conflict) && jobs.Select(f => f.Planned).Distinct().Count() == 3,
              "batch previews every conflict");
        bool invalid = false;
        try
        {
            PlanBatch(files, folder, "PNG", "..\\");
        }
        catch (IOException)
        {
            invalid = true;
        }
        check(invalid, "batch rejects path injection");
        var shell = BatchWindow(files, folder);
        shell.UpdateLayout();
        Controls<TextBox>(shell).First().Text = "{name}";
        await Task.Delay(560);
        preview(shell, "batch");
        check(Controls<Image>(shell).Any(p => p.Height == 152 && p.Source != null), "batch thumbnail survives rename");
        shell.Close();
        int processed = 0;
        var done = await RunBatch(jobs, "PNG", 50, "px-snip", () => processed == 1, n => processed++);
        if (jobs[0].Failure != null)
            Console.WriteLine("Batch sample " + jobs[0].Failure);
        check(done == 1 && jobs[0].Actual != null && LoadPic(jobs[0].Actual).PixelWidth == 260 && jobs[2].Actual == null,
              "cancel batch keeps completed file");
        var more = PlanBatch(files, folder, "PNG", "{name}");
        File.WriteAllText(more[2].Planned, "race");
        done = await RunBatch(more, "PNG", 100, "", () => false,
                              n =>
                              {});
        check(done == 2 && more[1].Failure != null && File.ReadAllText(more[2].Planned) == "race" &&
                  more[2].Actual != more[2].Planned,
              "batch failure isolated and late conflict safe");
        check(Digest(LoadPic(files[0])) == Digest(original) && Digest(LoadPic(files[2])) == Digest(original),
              "batch originals unchanged");
        cfg = prior;
    }

    // 反解 PNG 确认旋转遮挡之外的透明像素没有隐藏颜色，后加的对象也不能覆盖遮挡。
    static void RedactionCheck(Action<bool, string> check)
    {
        var source = Draw(480, 260, c => c.DrawRectangle(Brushes.White, null, new Rect(8, 8, 464, 244)));
        var d = new Doc(source);
        d.Items.Add(new Mark { Kind = "遮挡", X = 135.25, Y = 82, U = 241.5, V = 124, Angle = 16, Alpha = .1 });
        d.Items.Add(new Mark { Kind = "矩形", X = 183, Y = 98, U = 201, V = 117, Color = "#FE1212", Fill = true });
        d.Items.Add(new Mark { Kind = "文字", X = 5, Y = 4, Hidden = true, Text = "hidden-literal" });
        var before = d.State();
        var flat = FlatRedaction(d, out int count);
        var encoded = Png(flat);
        var pixels = Decode(encoded);
        check(count == 1 && Sample(pixels, 190, 110) == Colors.Black && Sample(pixels, 0, 0).A == 0 &&
                  Sample(pixels, 15, 25) == Colors.White && !Encoding.ASCII.GetString(encoded).Contains("hidden-literal") &&
                  d.State() == before,
              "redaction flatten, no objects, source preserved");
        bool rejected = false;
        d.Items[0].Hidden = true;
        try
        {
            FlatRedaction(d, out _);
        }
        catch (InvalidOperationException)
        {
            rejected = true;
        }
        check(rejected, "hidden mask rejected");
        rejected = false;
        d.Items[0].Hidden = false;
        d.S.Filter = 21;
        try
        {
            FlatRedaction(d, out _);
        }
        catch (InvalidOperationException)
        {
            rejected = true;
        }
        check(rejected, "repeated source effect rejected for redaction");
    }

    // 在隔离取字窗口测试真实引擎、切换采样与取消，不触发将内容写到系统剪贴板的动作。
    static async Task OcrChecks(Action<bool, string> check, Action<Window, string> preview)
    {
        var b = Synthetic(800, 300);
        var cancel = new System.Threading.CancellationTokenSource();
        cancel.Cancel();
        bool stopped = false;
        try
        {
            await ReadLines(b, null, true, cancel.Token);
        }
        catch (OperationCanceledException)
        {
            stopped = true;
        }
        check(stopped && reader == null, "cancelled OCR does not start worker");
        long shots = db.N("SELECT count(*) FROM shot"), words = db.N("SELECT sum(words) FROM stats");
        Recognize(b, true);
        var win = app.Windows.OfType<Shell>().Last();
        win.UpdateLayout();
        var input = Controls<TextBox>(win).Single(f => f.AcceptsReturn);
        for (int i = 0; i < 200 && input.IsReadOnly; i++)
            await Task.Delay(100);
        check(input.Text.Contains("12345") && !input.IsReadOnly, "private OCR editable text");
        preview(win, "ocr-private");
        string modified = input.Text.Replace("12345", "12345 corrected");
        input.Text = modified;
        PressButton(win, "合并段落");
        check(!input.Text.Contains("\n") && input.Text.Contains("corrected") && input.CanUndo,
              "OCR merges edited rows with undo");
        PressButton(win, "原始行");
        check(input.Text == modified, "OCR restores corrected rows after merge");
        PressButton(win, "代码缩进");
        var once = input.Text;
        PressButton(win, "代码缩进");
        check(once == input.Text && once.Contains("corrected"), "OCR code indentation is idempotent");
        PressButton(win, L("适合窗口", "Fit image"));
        var selector = Controls<ComboBox>(win).Single(f => f.Items.Contains("1.25×"));
        selector.SelectedIndex = 3;
        selector.SelectedIndex = 4;
        win.Close();
        for (int i = 0; i < 80 && readerGate.CurrentCount == 0; i++)
            await Task.Delay(100);
        check(readerGate.CurrentCount == 1 && reader == null && shots == db.N("SELECT count(*) FROM shot") &&
                  words == db.N("SELECT sum(words) FROM stats"),
              "cancel OCR on close without data");
    }

    // 故意让一个普通文件占据隔离目录的位置，验证用户拒绝时不写盘、同意时只创建内存数据库。
    static void MemoryModeCheck(Action<bool, string> check)
    {
        string saved = Root;
        var old = cfg;
        cfg = new Config { RestorePins = true, AutoSave = true };
        var locked = Path.Combine(saved, "unavailable");
        File.WriteAllText(locked, "unchanged");
        Root = locked;
        int prompts = 0;
        try
        {
            bool rejected = !InitStorage(message =>
                                         {
                                             prompts++;
                                             return false;
                                         });
            check(rejected && db == null && !memory && prompts == 1, "declined unwritable directory without fallback");
            check(InitStorage(message =>
                              {
                                  prompts++;
                                  return true;
                              }) &&
                      memory && !cfg.History && !cfg.AutoSave && !cfg.RestorePins,
                  "session memory only");
            SaveCfg();
            check(prompts == 2 && db.N("SELECT count(*) FROM shot") == 0 && File.ReadAllText(locked) == "unchanged" &&
                      Root == locked,
                  "portable memory session leaves files untouched");
        }
        finally
        {
            db?.Dispose();
            db = null;
            Root = saved;
            cfg = old;
            memory = false;
        }
    }
    // 通过实际 WPF 工具栏模拟不同 DPI 的双屏，比较底图像素；以随机纹理重放两次滚动，不向桌面派发滚轮。
    static void CaptureFlows(Bmp sample, Action<bool, string> check, Action<Window, string> preview)
    {
        var layer = new CaptureLayer(new D.Rectangle(-410, -160, 1060, 610), sample, "桌面", true);
        var selection = new Rect(344, 129, 630, 452);
        var output = layer.SelectTestArea(selection);
        var a = layer.TrialLayout(new Rect(0, 0, 410, 610), 1);
        var b = layer.TrialLayout(new Rect(410, 0, 650, 610), 1.5);
        check(new Rect(0, 0, 410, 610).Contains(a.tools) && new Rect(410, 0, 650, 610).Contains(b.tools) &&
                  a.tools.Width > 200 && b.tools.Height > a.tools.Height,
              "toolbar visible at 100 and 150 percent");
        check(a.selection == b.selection && b.selection == new Rect(-66, -31, 630, 452) &&
                  Digest(output) == Digest(Crop(sample, 344, 129, 630, 452)),
              "simulated negative-origin selection with exact cross-screen pixels");
        layer.Close();
        const int w = 260, h = 240;
        var pixels = new byte[w * 520 * 4];
        new Random(502).NextBytes(pixels);
        for (int i = 3; i < pixels.Length; i += 4)
            pixels[i] = 255;
        var pattern = Bitmap(w, 520, pixels);
        var flow = new Stitch(new D.Rectangle(-201, 40, w, h), Crop(pattern, 0, 0, w, h), true);
        flow.Show();
        int prompts = 0;
        // 低置信度时模拟用户放弃接缝，累计询问次数并返回取消。
        int Decline(int suggested)
        {
            prompts++;
            return 0;
        }
        var part = flow.Replay(Crop(pattern, 0, 84, w, h), 12, 8, Decline);
        var next = Crop(pattern, 0, 180, w, h);
        var combined = flow.Replay(next, 12, 8, Decline);
        check(part.PixelHeight == 304 && prompts == 0 && Digest(combined) == Digest(Crop(pattern, 0, 12, w, 400)),
              "scroll removes header and footer on three lossless frames");
        check(Digest(flow.Replay(next, 12, 8, Decline)) == Digest(combined) && prompts == 0,
              "scroll pauses on repeated screen");
        var blank = Bitmap(w, h, new byte[w * h * 4]);
        check(Digest(flow.Replay(blank, 12, 8, Decline)) == Digest(combined) && prompts == 1,
              "scroll keeps all frames on uncertain overlap");
        check(flow.Replay(blank, 12, 8, s => 37).PixelHeight == 437, "scroll user seam override");
        preview(flow, "stitch");
        flow.Close();
    }

    // 用临时内存库覆盖连续追加、超限最旧淘汰、收藏切换和时间戳过期，结束后恢复主测试连接。
    static void UsageChecks(Action<bool, string> check)
    {
        var saved = db;
        var old = cfg;
        using var sandbox = new Db(":memory:");
        db = sandbox;
        cfg = new Config { Hours = 1, Limit = 2 };
        try
        {
            var b = Synthetic(180, 100);
            var sample = new Doc(b);
            long first = Archive(sample, b, false);
            var mark = usage;
            long second = Archive(sample, b, false);
            check(mark != null && usage == mark && db.N("SELECT count(*) FROM shot") == 2,
                  "reuse retention totals within allowance");
            long third = Archive(sample, b, false);
            check(db.N("SELECT count(*) FROM shot") == 2 && db.N("SELECT count(*) FROM shot WHERE id=?", first) == 0,
                  "limit still prunes oldest");
            db.Q("UPDATE shot SET fav=1 WHERE id=?", second);
            Prune();
            mark = usage;
            db.Q("UPDATE shot SET t=? WHERE id=?", DateTime.UtcNow.AddHours(-3).Ticks, third);
            Archive(sample, b, false);
            check(db.N("SELECT count(*) FROM shot") == 2 && db.N("SELECT count(*) FROM shot WHERE id=?", third) == 0 &&
                      db.N("SELECT count(*) FROM shot WHERE id=? AND fav=1", second) == 1,
                  "invalidated totals protect favorite and prune expired row");
        }
        finally
        {
            cfg = old;
            db = saved;
            usage = null;
        }
    }

    // 使用不同宽度和旋转角度的对象，验证实际间隙、层序、保存点、长按和组合移动。
    static void LayoutChecks(Action<bool, string> check)
    {
        var doc = new Doc(Synthetic(480, 240));
        // 输入横向位置和宽度；返回新加入可编辑工程的独立矩形。
        Mark BoxAt(double x, double width)
        {
            var m = new Mark { Kind = "矩形", X = x, U = x + width, Y = 20, V = 60 };
            doc.Items.Add(m);
            return m;
        }
        var a = BoxAt(10, 60);
        var b = BoxAt(104, 40);
        var c = BoxAt(340, 90);
        var board = new Board(doc);
        board.Selected.AddRange(new[] { b, a, c });
        check(board.ArrangeSelection(true, 3) && b.X == 185 && b.X - a.U == c.X - b.U,
              "distribute unequal widths by true gaps");
        check(!board.ArrangeSelection(true, 3) && board.Dirty, "no undo for repeated distribution");
        board.Undo();
        check(!board.Dirty, "undo returns to clean project");
        board.Undo(true);
        board.Dirty = false;
        board.Selected.AddRange(board.D.Items.Take(2).Reverse());
        check(board.Reorder(true, true) && board.D.Items.Select(m => m.X).SequenceEqual(new double[] { 340, 10, 185 }),
              "preserve layer order despite reversed clicks");
        board.Undo();
        check(!board.Dirty && board.CanRedo, "saved state restored after layer undo");
        board.Selected.AddRange(board.D.Items.Take(2));
        board.Nudge(1, 0, false);
        for (int i = 0; i < 10; i++)
            board.Nudge(1, 0, true);
        check(board.D.Items[0].X == 21 && board.D.Items[1].X == 196, "repeated nudge moves selection");
        board.Undo();
        check(!board.Dirty && board.D.Items[0].X == 10, "one undo reverses held arrow");
        board.Selected.AddRange(board.D.Items);
        a = board.D.Items[0];
        b = board.D.Items[1];
        c = board.D.Items[2];
        a.Group = b.Group = "pair";
        c.Angle = 90;
        c.Move(0, 84);
        double offset = b.X - a.X;
        check(board.ArrangeSelection(false, 2) && a.X + offset == b.X &&
                  Math.Abs(a.V - c.Visual().TransformBounds(c.Bounds()).Bottom) < .001,
              "rotated bottom alignment respects group");
    }

    // 在创建数据库和托盘之前打开同一个独立预览。逐个触发按钮，检查动作、关窗资源和附加组件清单。
    static void PreviewJourney(Action<bool, string> check, Action<Window, string> preview)
    {
        var missing = MissingComponents(p => !p.EndsWith("VCRUNTIME140_1.dll") && !p.EndsWith("jxl_cms.dll"));
        check(missing.Length == 2 && missing.Contains("VCRUNTIME140_1.dll") && missing.Contains("jxl_cms.dll"),
              "report missing native and VC runtime files separately");
        check(MissingComponents(File.Exists).Length == 0, "all native components present");
        check(LinkError(new BadImageFormatException()) && !LinkError(new InvalidDataException()),
              "runtime errors distinguished from invalid images");
        PreviewCat();
        var w = app.Windows.OfType<Shell>().Last();
        w.UpdateLayout();
        var actor = Controls<Familiar>(w).Single();
        var primary = Controls<System.Windows.Controls.Primitives.UniformGrid>(w).Single(p => p.Columns == 5 && p.Rows == 3);
        var list = Controls<Button>(primary).ToList();
        check(list.Count == Enum.GetValues(typeof(Pose)).Length, "preview contains every posture");
        for (int i = 0; i < list.Count; i++)
        {
            list[i].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(actor.State == (Pose)i, "select pet pose " + (Pose)i);
        }
        PressButton(w, L("挥爪", "Wave"));
        for (int j = 0; j < 15; j++)
            actor.Advance(.047, new P(110, 45));
        actor.InvalidateVisual();
        preview(w, "companion");
        if (Animated)
            PressButton(w, L("自动播放", "Play all"));
        w.Close();
        check(Familiar.Playing == 0 && db == null && events == null && pet == null,
              "standalone pet preview without tray or storage");
    }
}
