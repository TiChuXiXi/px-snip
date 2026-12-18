// 取景灵猫。身体曲线、尾巴、目光、双手与道具分层绘制，动画不读取屏幕图像。
static partial class Px
{
    enum Pose
    {
        Idle,
        Peek,
        Wave,
        Carry,
        Read,
        Recycle,
        Press,
        Sleep,
        Drag,
        Spin,
        Nuzzle,
        Groom,
        Stretch,
        Pounce,
        Snap
    }
    sealed class Familiar : FrameworkElement
    {
        public Pose State { get; private set; } = Pose.Peek;
        double age, clock, still, lookX, lookY, lean, speed, anticipation, smile;
        int cycle;
        readonly Stopwatch watch = Stopwatch.StartNew();
        readonly DispatcherTimer loop = new(DispatcherPriority.Background);
        double previous, petting, dragLean, dragTarget, lastTouch;
        P previousTouch;
        // 线球位置采用角色的 640 单位局部坐标，速度与碰撞响应在独立的固定小步上计算。
        double yarnX, yarnY, yarnVX, yarnVY, spin, yarnTurn, cooldown;
        public P Ball => new P(yarnX, yarnY);
        // 把视图坐标还原到角色的手部空间，命中线球时添加一次向上的冲量并延长游戏。
        public bool Bat(P local)
        {
            if (State != Pose.Pounce || !Animated)
                return false;
            var hit = new P((local.X - 9) / .255, (local.Y - 6) / .255);
            if ((hit - Ball).Length > 83)
                return false;
            yarnVX = Clamp((yarnX - hit.X) * 8 - yarnVX * .56, -420, 420);
            if (Math.Abs(yarnVX) < 115)
                yarnVX = yarnX < 225 ? 255 : -255;
            yarnVY = -510;
            spin = yarnVX / 46;
            cooldown = .28;
            age = Math.Min(age, .44);
            still = 0;
            InvalidateVisual();
            return true;
        }
        // 传入帧时长及指针，以重力与两只爪的接触面约束线球，按接触位置反弹和自转。
        void Roll(double dt, P pointer)
        {
            int count = Math.Max(1, (int)Math.Ceiling(dt * 150));
            double step = dt / count;
            var hand = new P((pointer.X - 9) / .255, (pointer.Y - 6) / .255);
            for (int i = 0; i < count; i++)
            {
                cooldown = Math.Max(0, cooldown - step);
                if (cooldown <= 0 && (hand - Ball).Length < 58)
                {
                    yarnVX = yarnX > hand.X ? 320 : -320;
                    yarnVY = -365;
                    cooldown = .35;
                }
                yarnVY += 1540 * step;
                yarnX += yarnVX * step;
                yarnY += yarnVY * step;
                // 左右两只爪击球的位置不同，回抛速度随下落速度变化。
                if (yarnX < 123 || yarnX > 334)
                {
                    yarnVX = (yarnX < 123 ? 1 : -1) * Math.Max(254, Math.Abs(yarnVX) * .9);
                    yarnX = Clamp(yarnX, 123, 334);
                    yarnVY = Math.Min(yarnVY, -146);
                }
                double contact = 513 - 17 * Math.Abs(yarnX - 228) / 105;
                if (yarnY > contact)
                {
                    yarnY = contact;
                    yarnVY = -Clamp(Math.Abs(yarnVY) * .78 + 52, 262, 410);
                    yarnVX = Clamp(yarnVX * .3 + (yarnX < 228 ? 272 : -272), -340, 340);
                }
                spin += (yarnVX / 46 - spin) * (1 - Math.Exp(-11 * step));
                yarnTurn += spin * step;
            }
        }
        bool touching;
        // 接收头顶局部坐标与时间，只对连续轻抚做出回应。路径不离开组件或进入日志。
        public void StrokeHead(P p, double now)
        {
            if (!Animated || State == Pose.Drag || State == Pose.Sleep || State == Pose.Nuzzle)
                return;
            if (p.X < 32 || p.X > 111 || p.Y < 19 || p.Y > 66)
            {
                touching = false;
                petting = 0;
                return;
            }
            if (!touching || now - lastTouch > .22)
                petting = 0;
            else
                petting += Math.Min(18, (p - previousTouch).Length);
            previousTouch = p;
            lastTouch = now;
            touching = true;
            if (petting >= 70)
            {
                petting = 0;
                touching = false;
                React(Pose.Nuzzle);
            }
        }
        // 输入拖动窗口的水平速度，驱动耳朵和身体的滞后，不改变窗口实际位置。
        public void Swing(double dx)
        {
            dragTarget = Clamp(dx / 1300, -1, 1);
        }
        public bool Running => loop.IsEnabled;
        public static int Playing { get; private set; }
        static readonly Brush pink = Paint("#FF9AC3");
        // 创建一个空闲时低帧率的独立组件，根据可见性决定是否唤醒。
        public Familiar()
        {
            Width = 178;
            Height = 168;
            SnapsToDevicePixels = false;
            loop.Tick += (o, e) =>
            {
                double now = watch.Elapsed.TotalSeconds;
                var pos = Mouse.GetPosition(this);
                Advance(Math.Min(.18, now - previous), pos);
                previous = now;
                loop.Interval = TimeSpan.FromMilliseconds(State == Pose.Sleep ? 170 : State == Pose.Idle ? 65 : 33);
                InvalidateVisual();
            };
            MouseMove += (o, e) => StrokeHead(e.GetPosition(this), watch.Elapsed.TotalSeconds);
            IsVisibleChanged += (o, e) => Power(IsVisible);
            Unloaded += (o, e) => Power(false);
        }
        // 传入窗口是否可见，返回前完成定时器启停；减少动效时保留静止角色。
        public void Power(bool on)
        {
            bool play = on && Animated;
            if (!play && loop.IsEnabled)
            {
                loop.Stop();
                Playing--;
            }
            if (play && !loop.IsEnabled)
            {
                previous = watch.Elapsed.TotalSeconds;
                loop.Interval = TimeSpan.FromMilliseconds(33);
                loop.Start();
                Playing++;
            }
            if (on && !play)
            {
                State = Pose.Idle;
                age = 0;
                InvalidateVisual();
            }
        }
        // 以给定动作替换当前动作；取消上一件道具，保留身体动量，实现连续打断。
        public void React(Pose value)
        {
            State = value;
            age = still = 0;
            if (value == Pose.Pounce)
            {
                yarnX = 225;
                yarnY = 498;
                yarnVX = 319;
                yarnVY = -314;
                spin = yarnVX / 46;
                yarnTurn = cooldown = 0;
            }
            speed = value == Pose.Drag ? -50 : value == Pose.Press ? 6 : 24;
            smile = value is Pose.Wave or Pose.Spin or Pose.Nuzzle ? 1 : 0;
            InvalidateVisual();
        }
        // 根据时间步与局部指针计算视线、重心、弹簧倾角和闲置行为；只更新内存状态。
        public void Advance(double dt, P pointer)
        {
            dt = Clamp(dt, 0, .18);
            still += dt;
            dt *= Clamp(cfg.Speed * .01, .5, 1.75);
            age += dt;
            clock += dt;
            dragLean += (dragTarget - dragLean) * (1 - Math.Exp(-dt * 10));
            dragTarget *= Math.Exp(-dt * 5.5);
            double k = 1 - Math.Exp(-dt * 9);
            var delta = pointer - new P(99, 70);
            double dx = Clamp(delta.X / 105, -1, 1), dy = Clamp(delta.Y / 100, -1, 1);
            if (delta.Length > 650 || State == Pose.Sleep)
            {
                dx = Math.Sin(clock * .8) * .45;
                dy = 0;
            }
            if (State == Pose.Read || State == Pose.Press || State == Pose.Recycle)
            {
                dx = .48;
                dy = .7;
            }
            if (State == Pose.Pounce)
            {
                Roll(dt, pointer);
                dx = Clamp((yarnX - 225) / 88, -1, 1);
                dy = Clamp((yarnY - 300) / 130, 0, 1);
            }
            if (State == Pose.Groom)
            {
                dx = -.75;
                dy = .8;
            }
            if (State == Pose.Nuzzle)
            {
                dx = 0;
                dy = -.35;
            }
            lookX += (dx - lookX) * k;
            lookY += (dy - lookY) * k;
            double goal = State == Pose.Drag     ? -9 * dx + 16 * dragLean
                          : State == Pose.Read   ? 11
                          : State == Pose.Sleep  ? 10
                          : State == Pose.Nuzzle ? 12 * Math.Sin(age * 6)
                          : State == Pose.Groom  ? -8
                                                 : lookX * 4;
            for (int i = 0; i < 4; i++)
            {
                speed += ((goal - lean) * 110 - speed * 15) * dt * .25;
                lean += speed * dt * .25;
            }
            smile = Math.Max(0, smile - dt * .7);
            anticipation += ((State == Pose.Sleep ? 1 : 0) - anticipation) * k * .5;
            if (State != Pose.Drag && State != Pose.Sleep && State != Pose.Idle &&
                age > (State == Pose.Read   ? 3.3
                       : State == Pose.Peek ? 1.6
                                            : 2.4))
            {
                State = Pose.Idle;
                age = 0;
            }
            if (still > 48 && State == Pose.Idle)
            {
                State = Pose.Sleep;
                age = 0;
            }
            else if (State == Pose.Idle && age > 11 && still < 39)
            {
                State = (cycle++ % 5) switch {
                    0 => Pose.Peek,
                    1 => Pose.Groom,
                    2 => Pose.Stretch,
                    3 => Pose.Pounce,
                    _ => Pose.Wave
                };
                age = 0;
            }
        }
        // 返回圆端和圆接合的描线笔，颜色为主题无关的角色色。
        static Pen Stroke(string color, double width) => new Pen(Paint(color), width) { StartLineCap = PenLineCap.Round,
                                                                                        EndLineCap = PenLineCap.Round,
                                                                                        LineJoin = PenLineJoin.Round };
        // 由输入点生成一条二次曲线，局部用作眼睑、微笑和折纹，不分配位图。
        static void Arc(DrawingContext c, Pen stroke, P a, P control, P b)
        {
            var g = new StreamGeometry();
            using (var p = g.Open())
            {
                p.BeginFigure(a, false, false);
                p.QuadraticBezierTo(control, b, true, true);
            }
            c.DrawGeometry(null, stroke, g);
        }
        // 输入局部中心、大小和颜色，绘制四角星作为交互反馈。
        static void Star(DrawingContext c, P at, double size, Brush ink)
        {
            c.DrawGeometry(ink, null,
                           PathOf(Enumerable.Range(0, 8).Select(i =>
                                                                {
                                                                    double r = i % 2 == 0 ? size : size * .3;
                                                                    return at + new Vector(Math.Cos(i * Math.PI / 4) * r,
                                                                                           Math.Sin(i * Math.PI / 4) * r);
                                                                }),
                                  true));
        }
        static readonly Brush plum = Paint("#322162"), mid = Paint("#7051B3"), light = Paint("#C9B5EF");
        static readonly Brush fur = Gradient("#FFFFFF", "#FFF9FF", "#E3D6FA");
        static readonly Brush tuft = Gradient("#F6E8FF", "#D7B9FF", "#AD90F5");
        static readonly Brush velvet = Gradient("#B287E4", "#E9BCFF", "#B185E4");
        static readonly Brush ribbon = Gradient("#483090", "#7652BC", "#342270");
        static readonly Brush gold = Gradient("#FFF8CD", "#FFD274", "#EB8A3D");
        static readonly Brush jewel = Gradient("#1B092E", "#381250", "#7742AA");
        static readonly Brush pad = Gradient("#FFCEDB", "#FF84AB");
        static readonly Brush rose = Paint("#F2739B");
        static readonly Dictionary<string, Geometry> strokes = new();
        // 从局部路径说明取得只读形状。角色动画仅改变关节矩阵，缓存不会因不同帧增长。
        static Geometry PathShape(string data)
        {
            if (!strokes.TryGetValue(data, out var g))
            {
                g = Geometry.Parse(data);
                g.Freeze();
                strokes.Add(data, g);
            }
            return g;
        }
        // 以固定圆角描边绘制角色部件，颜色及局部轮廓均由调用者提供。
        static void Part(DrawingContext c, string shape, Brush fill, Brush border = null, double width = 5.5)
        {
            c.DrawGeometry(fill,
                           border == null
                               ? null
                               : new Pen(border, width) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round,
                                                          EndLineCap = PenLineCap.Round },
                           PathShape(shape));
        }
        // 输入椭圆中心、双轴半径与颜色，绘制局部柔软体积。
        static void Oval(DrawingContext c, double x, double y, double rx, double ry, Brush ink, Brush edge = null,
                         double size = 5) => c.DrawEllipse(ink, edge == null ? null : new Pen(edge, size), new P(x, y), rx,
                                                           ry);
        // 将当前位置和转角作为关节原点并施加局部缩放，调用者完成部件后弹出一层变换。
        static void Joint(DrawingContext c, double x, double y, double angle = 0, double sx = 1, double sy = 1)
        {
            var m = Matrix.Identity;
            m.Scale(sx, sy);
            m.Rotate(angle);
            m.Translate(x, y);
            c.PushTransform(new MatrixTransform(m));
        }
        // 从尾根到尾尖绘制三层卷曲长毛。睡眠时单独画环抱身体的前景尾巴。
        static void Tail(DrawingContext c, double t, double curl, bool front)
        {
            if (front)
            {
                Joint(c, 275, 466, Math.Sin(t * 2) * 2, .85 + curl * .15, .85 + curl * .15);
                Part(c,
                     "M155,-10 C82,63 -13,-86 -108,-107 C-212,-129 -258,-48 -234,17 Q-227,-19 -193,-35 C-252,51 -170,130 " +
                         "-78,110 Q-117,92 -112,65 C-10,133 156,111 190,20Z",
                     fur, plum, 6);
                Part(c,
                     "M-86,107 C-222,123 -238,-29 -129,-52 Q-173,-52 -195,-30 C-174,-101 -82,-81 -28,-22 Q-88,-45 -104,-13 " +
                         "Q-58,-33 -6,29 Q-51,0 -97,14 Q-69,13 -47,43 Q-128,18 -86,107",
                     tuft);
                Part(c, "M-220,28 Q-178,-102 -63,-27 Q-157,-62 -183,38 Q-175,2 -142,-5 Q-186,50 -103,101 Q-191,93 -220,28",
                     Paint("#6DAA85F0"));
                Part(c, "M-186,-69 C-123,-119 -87,-87 -47,-71 Q-132,-101 -186,-69", Brushes.White);
                c.Pop();
                return;
            }
            c.PushTransform(new RotateTransform(5 * Math.Sin(t * 2.2 - .8) + curl * 17, 345, 447));
            Part(c,
                 "M312,403 C402,490 475,415 443,368 Q431,350 407,362 C420,324 459,294 499,307 C539,268 492,224 454,256 " +
                     "C498,194 603,237 594,338 Q608,434 519,483 C500,541 391,551 320,475Z",
                 fur, plum, 6);
            Part(c,
                 "M434,416 C513,380 506,317 424,348 Q459,301 502,313 C538,271 501,227 462,248 C533,200 607,268 585,347 " +
                     "Q597,330 592,311 C594,383 540,452 461,449 Q513,434 531,398 Q507,423 454,431 Q478,423 483,401Z",
                 tuft);
            Part(c,
                 "M481,236 Q574,219 587,322 Q578,283 551,271 Q572,301 546,352 Q563,279 515,256 Q533,279 519,308 Q530,245 " +
                     "481,236",
                 Paint("#9B9878E6"));
            Part(c, "M432,353 C497,301 516,392 466,418 Q486,388 466,371 Q478,391 438,412 Q466,366 432,353", Paint("#DBC5FF"));
            Part(c, "M337,447 C390,527 488,493 513,482 Q476,530 404,510 Q367,500 337,447", Paint("#A9CFBAFA"));
            Part(c, "M392,462 Q443,486 475,470 Q442,495 401,477 L425,501 Q382,487 365,464", Brushes.White);
            c.Pop();
        }
        // 输入耳根位置、左右及抖动角度。内耳和耳缘共用转轴，耳朵位于额发之后。
        static void Ear(DrawingContext c, double x, double y, bool right, double tilt)
        {
            Joint(c, x, y, (right ? 38 : -2) + tilt, right ? -.96 : 1, 1);
            Part(c, "M-58,41 C-77,-14 -48,-109 0,-145 Q10,-154 25,-145 C69,-118 104,-74 116,-25 L49,41Z", fur, plum, 6);
            Part(c, "M-38,7 C-48,-40 -23,-105 2,-132 C17,-131 31,-61 35,-28Z", velvet, mid, 3.5);
            Part(c, "M-38,2 Q-43,-71 4,-124 Q-24,-75 -25,-3", Paint("#74FFF6FF"));
            Part(c, "M-37,-12 Q-28,-37 -12,-34 L-16,-47 Q-2,-56 20,-40 L21,-52 Q49,-47 54,-17", fur, Paint("#A481D3"), 3.3);
            c.Pop();
        }
        // 输入面部局部视线、眨眼程度和情绪。眼窝、瞳孔、反射高光随眼睑一起裁剪。
        static void Eye(DrawingContext c, double x, double y, bool right, double dx, double dy, double closed, bool glad)
        {
            Joint(c, x, y, right ? 5 : -4, right ? 1 : -1, 1);
            if (closed > .84)
            {
                Part(c,
                     glad ? "M-32,9 Q-6,-26 30,7 L40,3 Q31,14 25,13 Q0,-10 -32,9"
                          : "M-34,-3 Q-2,21 29,-6 L39,-7 L34,0 L40,1 Q2,34 -34,4Z",
                     Paint("#231038"), Paint("#241337"), 4);
                c.Pop();
                return;
            }
            Joint(c, 0, 4, 0, 1, 1 - closed);
            string orbit = glad ? "M-36,22 C-47,-41 9,-56 31,-15 Q43,1 37,25 Q-7,11 -36,22Z"
                                : "M-36,22 C-47,-42 11,-61 35,-13 Q48,22 22,34 Q-31,36 -36,22Z";
            Part(c, orbit, Brushes.White);
            c.PushClip(PathShape(orbit));
            Joint(c, (right ? dx : -dx) - 4, 0);
            Oval(c, 0, 0, 35, 39, jewel);
            Oval(c, -2, 25, 20, 13, Paint("#57DEFF"));
            Oval(c, -3, 31, 16, 7, Paint("#B9F6FF"));
            Star(c, new P(-10, -14), 14, Brushes.White);
            Star(c, new P(13, 8), 7, Paint("#FFE4A8"));
            Oval(c, 12, -17, 4, 4, Brushes.White);
            c.Pop();
            c.Pop();
            Part(c, "M-36,14 C-42,-36 12,-69 42,-9 L51,-3 L40,6 Q40,20 29,27 C52,-14 -6,-61 -30,3Z", Paint("#210F35"));
            c.Pop();
            c.Pop();
        }
        // 画发夹和三瓣刘海；发梢随头部加速产生轻微滞后，面部特征始终可辨。
        static void Fringe(DrawingContext c, double t)
        {
            c.PushTransform(new RotateTransform(Math.Sin(t * 2.4 - .9) * 1.5, 271, 120));
            Part(c,
                 "M291,124 C241,105 257,205 160,217 L181,193 C141,234 40,259 66,308 Q43,295 49,254 Q51,236 66,225 Q28,241 " +
                     "32,273 C8,229 46,200 80,186 Q55,180 60,161 Q81,184 139,136 Q208,78 298,111",
                 tuft, plum, 5);
            Part(c,
                 "M164,211 Q208,154 249,122 Q160,202 88,224 Q66,235 46,255 Q60,216 135,184 Q118,187 100,187 Q198,100 " +
                     "265,111 Q181,132 169,158 Q209,132 224,132Z",
                 Paint("#69B394ED"));
            Part(c, "M103,165 Q181,101 255,108 Q218,110 184,130 L200,130 L162,146 L167,139 Q131,159 103,165",
                 Paint("#BEFFFFFF"));
            Joint(c, 162, 167, 12 + 2 * Math.Sin(t));
            Part(c, "M0,-28 L9,-9 L26,0 L8,9 L0,29 L-9,9 L-26,0 L-9,-9Z", gold, plum, 4);
            Part(c, "M0,-24 L0,0 L-22,0 L-8,-7Z", Brushes.White);
            Part(c, "M0,0 L22,0 L7,7 L0,24Z", Paint("#E69252"));
            c.Pop();
            c.Pop();
        }
        // 由当前动作和指针决定耳根、面部角度、眨眼和口型。睡眠时头靠向前方尾巴。
        void Head(DrawingContext c, double t, double nap, double peek, double joy)
        {
            double action = Envelope(age);
            double bow = State == Pose.Nuzzle    ? 24 * action
                         : State == Pose.Stretch ? 38 * action
                         : State == Pose.Pounce  ? 22 * action
                         : State == Pose.Groom   ? 19 * action
                                                 : 0;
            double twitch = Math.Pow(Math.Max(0, Math.Cos(t * 1.3)), 26) * Math.Sin(t * 17);
            c.PushTransform(new RotateTransform(lean * .52 + 2 * Math.Sin(t * 2.4) - 25 * nap - 9 * peek, 243, 326));
            c.PushTransform(new TranslateTransform(10 * lookX, lookY * 6 + nap * 27 - peek * 14 + bow));
            Ear(c, 157, 166, false, -9 * twitch - 9 * nap + joy * 4 - bow * .39 + dragLean * 10);
            Ear(c, 352, 180, true, 8 * twitch + 10 * nap - joy * 5 + bow * .39 + dragLean * 10);
            string face = "M94,249 C107,164 150,103 241,99 Q317,94 361,153 C401,199 442,276 412,323 C373,391 211,390 " +
                          "130,347 Q62,312 94,249Z";
            Part(c, face, fur, plum, 6.6);
            c.PushClip(PathShape(face));
            Part(c, "M68,268 C89,370 328,385 376,292 Q378,306 371,320 Q400,296 399,269 Q438,373 314,390 L117,382Z",
                 Paint("#8CC5A5EF"));
            Part(c, "M81,278 Q81,213 142,152 Q263,55 349,136 Q258,91 164,145 Q89,220 81,278", Paint("#CFFFFFFF"));
            c.Pop();
            Joint(c, 17 * lookX + nap * 12, 9 * lookY);
            double shut = Math.Max(nap, Math.Pow(Math.Max(0, Math.Cos(t * 1.55 + .65)), 95));
            if (State is Pose.Stretch or Pose.Nuzzle)
                shut = Math.Max(shut, action);
            if (State == Pose.Groom)
                shut = Math.Max(shut, action * Clamp(Math.Sin(age * 8) * .7 + .68, 0, 1));
            bool glad = joy > .25 || State == Pose.Nuzzle || State == Pose.Groom;
            foreach (int sign in new[] { -1, 1 })
            {
                double x = 220 + sign * 73;
                Oval(c, x + sign * 20, 301, 24, 15, Paint("#9FFF9BBB"));
                Arc(c, Stroke("#97F787AD", 2.5), new P(x + sign * 20 - 7, 302), new P(x + sign * 20 - 3, 297),
                    new P(x + sign * 20, 295));
                Eye(c, x, 250, sign > 0, lookX * 7, lookY * 6, State == Pose.Snap && sign < 0 ? Math.Max(shut, action) : shut,
                    glad);
            }
            Part(c, "M274,176 Q289,161 305,184 Q291,174 274,176", Paint("#A182CE"));
            Part(c, "M210,267 Q219,264 228,267 L219,274Z", pad, rose, 2.6);
            if (State == Pose.Stretch)
            {
                Oval(c, 219, 301, 9 + 9 * action, 6 + 17 * action, Paint("#7D2853"), plum, 3);
                Oval(c, 219, 305 + 10 * action, 7 + 3 * action, 6, pad);
            }
            else if (State == Pose.Groom || State == Pose.Nuzzle)
            {
                Part(c, "M196,282 Q198,295 218,283 Q235,296 243,283", null, Paint("#311847"), 4.8);
                if (State == Pose.Groom)
                    Oval(c, 215, 289, 7, 5 + 9 * Clamp(Math.Cos(age * 8), 0, 1), pad, rose, 2);
            }
            else if (State == Pose.Drag)
                Oval(c, 219, 297, 10, 12, plum);
            else if (glad)
            {
                Part(c, "M196,281 Q202,289 219,284 Q230,293 242,285 C226,347 193,338 196,281Z", Paint("#AB3D74"), plum, 3.8);
                Part(c, "M199,310 Q214,297 233,310 Q214,343 199,310", pad);
            }
            else
                Part(c, "M196,282 Q198,295 218,283 Q235,296 243,283", null, Paint("#311847"), 4.8);
            c.Pop();
            Fringe(c, t);
            c.Pop();
            c.Pop();
        }
        // 画围巾和可变光圈镜头；调用时输入按键反馈和观察时间，镜头高光独立移动。
        static void Camera(DrawingContext c, double t, double glow)
        {
            Part(c,
                 "M147,363 Q218,388 330,360 L337,382 Q352,392 315,402 L239,431 Q183,433 150,406 Q141,401 149,388 Q136,376 " +
                     "147,363Z",
                 ribbon, plum, 6);
            Part(c, "M164,381 Q208,405 298,377 Q238,408 217,410 Q179,413 164,381", Paint("#462B85"));
            Joint(c, 211, 416, 4 * Math.Sin(t * 2 - .4));
            Part(c,
                 "M-34,10 L-34,-17 Q-34,-22 -23,-22 L-15,-22 L-10,-30 L11,-30 L16,-22 L28,-22 Q35,-22 35,-15 L35,15 L-34,15Z",
                 gold, plum, 4);
            Oval(c, 0, 0, 30, 30, gold, plum, 4.8);
            Oval(c, 0, 0, 21, 21, Gradient("#201343", "#135BB1", "#4DFAFF"), plum, 4);
            Oval(c, 2, 3, 12 + glow * 5, 12 + glow * 5, Paint("#A913B7F1"));
            Oval(c, -6 + Math.Sin(t) * 4, -9, 7, 5, Brushes.White);
            Oval(c, 11, 11, 3, 3, Paint("#E0FFFF"));
            if (glow > .02)
                Star(c, new P(18, -13), glow * 27, Brushes.White);
            c.Pop();
        }
        // 肩部是旋转原点，沿前臂连续绘制前爪，长度随发力变化。右爪镜像，肉垫保持固定大小。
        static void WavePaw(DrawingContext c, P shoulder, bool right, double tilt, double length, double bend)
        {
            Joint(c, shoulder.X, shoulder.Y, right ? -tilt : tilt, right ? -1 : 1, 1);
            var shape = new StreamGeometry();
            using (var line = shape.Open())
            {
                // 以掌心为局部原点，腕骨向指尖略微收拢，避免出现单独拼接的腕截线。
                line.BeginFigure(new P(-30, 11), true, true);
                line.BezierTo(new P(-39, -1), new P(-51, -26), new P(-33, -34), true, true);
                line.QuadraticBezierTo(new P(-30, -55), new P(-13, -48), true, true);
                line.QuadraticBezierTo(new P(-1, -65), new P(13, -48), true, true);
                line.QuadraticBezierTo(new P(31, -53), new P(34, -32), true, true);
                line.QuadraticBezierTo(new P(52, -26), new P(32, 13), true, true);
                line.BezierTo(new P(19, 38), new P(30 + bend, length * .67), new P(33, length - 7), true, true);
                line.BezierTo(new P(38, length + 17), new P(10, length + 29), new P(-18, length + 18), true, true);
                line.QuadraticBezierTo(new P(-38, length + 11), new P(-42, length - 8), true, true);
                line.QuadraticBezierTo(new P(-47, length - 24), new P(-41 + bend, length * .44), true, true);
                line.QuadraticBezierTo(new P(-35, 19), new P(-30, 11), true, true);
            }
            c.PushTransform(new TranslateTransform(0, -length));
            c.DrawGeometry(fur, Stroke("#322162", 5), shape);
            c.PushClip(shape);
            // 靠近身体的阴影与趾尖高光共同标明掌心朝向，阴影受轮廓裁切。
            Arc(c, Stroke("#65B594E1", 18), new P(-37, 0), new P(-40, length * .86), new P(-17, length + 18));
            Arc(c, Stroke("#B3FFFFFF", 9), new P(28, 13), new P(15, length * .47), new P(23, length - 9));
            c.Pop();
            foreach (var v in new[] { new P(-27, -16), new P(-10, -32), new P(10, -32), new P(27, -16) })
            {
                Oval(c, v.X, v.Y, 7, 9, pad, rose, 2.3);
                Oval(c, v.X + 2, v.Y - 3, 2, 2, Paint("#A6FFFFFF"));
            }
            Part(c, "M-17,5 Q-11,-2 -9,-9 Q-2,-19 7,-12 Q10,-4 18,3 C30,16 12,22 5,18 Q0,16 -6,19 C-20,25 -26,14 -17,5Z", pad,
                 rose, 2.4);
            Arc(c, Stroke("#A4FFF9FA", 3), new P(-4, -7), new P(0, -11), new P(3, -7));
            c.Pop();
            c.Pop();
        }
        // 画抓握、脚掌与放松猫爪，掌心朝前的动作由全臂轮廓单独绘制。
        static void Paw(DrawingContext c, P p, bool right, double angle, int kind, double k = 1)
        {
            Joint(c, p.X, p.Y, angle, right ? -k : k, k);
            if (kind == 2)
            {
                Part(c, "M-26,17 C-49,-23 -9,-46 16,-31 Q32,-27 31,-13 Q39,-6 31,5 Q34,21 17,29 Q-10,42 -26,17Z", fur, plum,
                     5);
                Part(c, "M-30,-4 Q-13,29 28,11 Q20,31 -5,31 Q-29,25 -30,-4", Paint("#89D4BEF5"));
                Part(c, "M30,-13 Q22,-16 12,-11 M31,6 Q22,2 13,8", null, Paint("#B4A2DC"), 3.4);
            }
            else if (kind == 3)
            {
                Oval(c, 0, 0, 30, 40, fur, plum, 5);
                Oval(c, 1, 9, 14, 11, pad, rose, 2);
                for (int i = -1; i <= 1; i++)
                    Oval(c, i * 13, -14 + Math.Abs(i) * 6, 4.8, 7, pad, rose, 2);
            }
            else
            {
                Part(c, "M-23,-29 C-36,-15 -37,21 -17,32 Q-8,39 1,36 Q19,39 26,21 Q42,-9 22,-34", fur, plum, 5);
                Part(c, "M-24,8 Q-10,35 22,17 Q17,36 -1,33 Q-21,33 -24,8", Paint("#82D8C1F6"));
                Part(c, "M-14,21 Q-12,30 -7,34 M1,19 Q0,30 5,35", null, Paint("#AE99DF"), 3.5);
            }
            c.Pop();
        }
        // 输入动作时长内的秒数，给出发力与收回共用的平滑进度。
        static double Envelope(double seconds)
        {
            double a = Clamp(seconds / .36, 0, 1) * Clamp((2.4 - seconds) / .42, 0, 1);
            return a * a * (3 - 2 * a);
        }
        // 由肩和腕的二维骨点确定短前肢轮廓，爪子遮住末端；旋转不改变爪垫的宽度。
        static void Reach(DrawingContext c, P shoulder, P wrist, bool right, double angle = 0, int paw = 2, double k = 1)
        {
            var v = wrist - shoulder;
            double len = v.Length;
            if (len > 32)
            {
                Joint(c, shoulder.X, shoulder.Y, Math.Atan2(v.Y, v.X) * 180 / Math.PI);
                var limb = new StreamGeometry();
                using (var line = limb.Open())
                {
                    line.BeginFigure(new P(-4, -24), true, true);
                    line.QuadraticBezierTo(new P(len * .48, -43), new P(len, -23), true, true);
                    line.LineTo(new P(len, 22), false, true);
                    line.QuadraticBezierTo(new P(len * .4, 44), new P(-4, 25), true, true);
                    line.QuadraticBezierTo(new P(-23, 0), new P(-4, -24), false, true);
                }
                c.DrawGeometry(fur, Stroke("#322162", 5), limb);
                Arc(c, Stroke("#B5D2BAFA", 7), new P(2, 17), new P(len * .4, 39), new P(len - 5, 15));
                c.Pop();
            }
            Paw(c, wrist, right, angle, paw, k);
        }
        // 按球心和累积转角绘制线圈与松线，反弹时球面花纹保持连续。
        static void Yarn(DrawingContext c, double x, double y, double angle)
        {
            Arc(c, Stroke("#432C73", 11), new P(96, 529), new P(154, 555), new P(x, y + 18));
            Arc(c, Stroke("#F7A1C8", 6), new P(96, 529), new P(154, 555), new P(x, y + 18));
            Joint(c, x, y, angle * 180 / Math.PI);
            Oval(c, 0, 0, 46, 46, Gradient("#FFF1CB", "#FF9BBA", "#E961A0"), plum, 5);
            Part(c,
                 "M-41,-17 Q-11,-4 -16,41 M-34,-26 Q3,-4 -7,44 M-26,-35 Q0,-23 2,5 M-14,-42 Q11,-20 12,-6 M-4,43 Q2,15 " +
                     "43,8 M7,41 Q20,17 43,20 M-5,10 Q2,-11 37,-20 M-14,2 Q-3,-20 27,-33",
                 null, Paint("#BE4F88"), 3.2);
            Part(c, "M-33,-15 Q-22,-1 -21,9 M-4,16 Q4,5 22,1 M-2,-21 Q6,-30 16,-32", null, Brushes.White, 3.4);
            c.Pop();
        }
        // 探头时在前景露出圆角小窗的标题栏，爪子跨在边缘。
        static void PartAtPeek(DrawingContext c, double y)
        {
            for (int i = 0; i < 3; i++)
                Oval(c, 115 + i * 20, y + 32, 6, 6, i == 0 ? pink : i == 1 ? gold : mid);
            c.DrawRoundedRectangle(Brushes.White, null, new Rect(193, y + 23, 178, 17), 8, 8);
        }
        // 输入时间和手势进度，绘制双爪和实际握持的道具。动作可中断，离开时收回道具。
        void Paws(DrawingContext c, double t, double u, double wave, double nap)
        {
            double sway = Math.Sin(t * 3.2), lift = Math.Sin(t * 2.7), a = Envelope(u);
            if (State == Pose.Nuzzle)
            {
                Reach(c, new P(192, 438), new P(176 + 17 * a, 444 - 55 * a + 4 * lift), false, -46);
                Reach(c, new P(285, 430), new P(283 - 23 * a, 446 - 53 * a - 4 * lift), true, 48);
                return;
            }
            if (State == Pose.Groom)
            {
                double swipe = .5 - .5 * Math.Cos(u * 8);
                Reach(c, new P(188, 411), new P(172 + (18 - 60 * swipe) * a, 449 - (110 + 46 * swipe) * a), false,
                      -40 + 24 * swipe, 2, 1.08);
                Paw(c, new P(286, 451 + lift * 5), true, 24, 0);
                return;
            }
            if (State == Pose.Stretch)
            {
                Reach(c, new P(196, 430), new P(174 - 80 * a, 446 + 61 * a), false, -17, 0, 1.1);
                Reach(c, new P(299, 444), new P(283 - 86 * a, 448 + 72 * a), true, 11, 0, 1.12);
                return;
            }
            if (State == Pose.Pounce)
            {
                double roll = Clamp((yarnX - 225) / 106, -1, 1);
                double x = yarnX, y = yarnY;
                if (a > .01)
                {
                    c.PushOpacity(a);
                    Yarn(c, x, y, yarnTurn);
                    c.Pop();
                }
                double left = Clamp((.45 - roll) * 1.4, 0, 1) * a, right = Clamp((roll + .45) * 1.4, 0, 1) * a;
                Reach(c, new P(184, 427), new P(170 + (x - 180) * left, 448 + (y - 491) * left * .53), false, -7, 2);
                Reach(c, new P(288, 422), new P(291 + (x - 272) * right, 438 + (y - 477) * right * .55), true, 13, 2);
                return;
            }
            if (State == Pose.Snap)
            {
                double y = 409 - 108 * a;
                var cam = new P(219 + 70 * a, y);
                Joint(c, cam.X, cam.Y, -6 + 6 * a, 1 + .33 * a, 1 + .33 * a);
                c.DrawRoundedRectangle(ribbon, new Pen(plum, 5), new Rect(-79, -42, 158, 90), 16, 16);
                c.DrawRoundedRectangle(gold, new Pen(plum, 4), new Rect(-61, -51, 28, 10), 3, 3);
                c.DrawRoundedRectangle(fur, null, new Rect(46, -28, 17, 12), 3, 3);
                Oval(c, 0, 0, 47, 47, gold, plum, 4);
                Oval(c, 0, 0, 37, 37, Gradient("#392172", "#3066BA", "#54E6EF"), plum, 5);
                Oval(c, 0, 0, 25, 25, jewel, mid, 3);
                Oval(c, -10, -12, 8, 8, Brushes.White);
                double flash = Clamp(1 - Math.Abs(u - 1.2) * 5, 0, 1);
                Star(c, new P(53, -21), 10 + 48 * flash, Brushes.White);
                if (flash > 0)
                    Star(c, new P(53, -21), 27 * flash, gold);
                c.Pop();
                Reach(c, new P(194, 376), cam + new Vector(-88, 30), false, -16, 2, 1.14);
                Reach(c, new P(325, 385), cam + new Vector(84, 33), true, 18, 2, 1.16);
                return;
            }
            if (State == Pose.Sleep)
            {
                Paw(c, new P(207, 418 + lift * 3), false, -50, 2, .94);
                Paw(c, new P(290, 428 + lift * 3), true, 25, 2, .94);
                return;
            }
            if (State == Pose.Peek)
            {
                double liftOut = Math.Sin(Math.PI * Clamp(u / 1.6, 0, 1));
                double y = 492 - 105 * liftOut;
                c.PushOpacity(liftOut);
                c.DrawRoundedRectangle(Gradient("#F8F4FF", "#D9D3FF", "#BBB0F5"), new Pen(plum, 4), new Rect(89, y, 318, 61),
                                       16, 16);
                PartAtPeek(c, y);
                c.Pop();
                Paw(c, new P(174 - 21 * liftOut, y - 1), false, 26, 2, .93);
                Paw(c, new P(279 + 41 * liftOut, y - 3), true, 17, 2, .96);
                return;
            }
            if (State == Pose.Wave)
            {
                double arm = Math.Sin(u * 12);
                WavePaw(c, new P(182, 417), false, -149 + 104 * a + arm * 14 * a, 59 + 35 * a, arm * 4);
                Paw(c, new P(283, 452 - 16 * a + 5 * lift), true, 18, 0, 1.01);
                return;
            }
            if (State is Pose.Drag or Pose.Spin)
            {
                double j = State == Pose.Drag ? 17 : 8;
                WavePaw(c, new P(186, 430), false, -57 + Math.Sin(u * 12) * j, 72 + wave * 9, 4 * sway);
                WavePaw(c, new P(300, 432), true, -54 + Math.Cos(u * 13) * j, 73 + wave * 9, -4 * sway);
                return;
            }
            if (State is Pose.Carry or Pose.Recycle or Pose.Press)
            {
                double toss = State == Pose.Recycle ? Clamp((u - .93) / .98, 0, 1) : 0;
                double squash = State == Pose.Press ? Math.Pow(.5 - .5 * Math.Cos(u * 4.8), 2) * a : 0;
                double x = 226 - 115 * toss, y = 403 - 125 * Math.Sin(Math.PI * toss) + 75 * toss + lift * 4;
                if (State == Pose.Recycle)
                {
                    Part(c, "M36,438 L141,438 L127,537 Q91,548 53,537Z", tuft, plum, 5);
                    c.DrawRoundedRectangle(ribbon, new Pen(plum, 4), new Rect(28, 424, 121, 18), 8, 8);
                    for (int i = 0; i < 3; i++)
                        c.DrawLine(Stroke("#8665BF", 5), new P(70 + i * 19, 464), new P(70 + i * 19, 516));
                }
                if (toss < .98)
                {
                    Joint(c, x, y, -8 + 3 * sway - 122 * toss, (1 - toss) * (.76 + .24 * wave) * (1 - .26 * squash),
                          (1 - toss) * (1 - .58 * squash) * (.76 + .24 * wave));
                    c.DrawRoundedRectangle(fur, new Pen(plum, 5), new Rect(-74, -65, 148, 130), 8, 8);
                    c.DrawRoundedRectangle(Gradient("#917CEA", "#E8BFF9", "#FFF0D6"), null, new Rect(-58, -51, 116, 87), 4,
                                           4);
                    Oval(c, 29, -25, 13, 13, Paint("#FFE5BE"));
                    Part(c, "M-58,5 Q-45,-24 -31,-6 Q-11,-14 -9,5 L-58,8 M12,4 Q18,-10 28,-8 Q44,-31 58,-16 L58,8Z", fur);
                    Part(c, "M-58,11 L-19,-6 L11,10 L34,0 L58,16 L58,36 L-58,36Z", Paint("#A486DC"));
                    Part(c, "M-58,21 L-14,8 L33,36 L-58,36Z", Paint("#7458B5"));
                    c.Pop();
                }
                if (State == Pose.Press)
                {
                    c.PushOpacity(squash);
                    Part(c, "M133,382 L103,372 M130,399 L93,402 M320,351 L346,333 M326,369 L364,361", null, mid, 7);
                    c.Pop();
                }
                double grip = wave * (1 - .28 * squash);
                Paw(c, new P(226 - 69 * grip - 40 * toss, 418 - 14 * squash - 30 * Math.Sin(Math.PI * toss) + sway * 4),
                    false, -8 - 26 * squash, 2, 1.03);
                Paw(c, new P(226 + 70 * grip - 34 * toss, 396 + 4 * squash - 40 * Math.Sin(Math.PI * toss) + sway * 4), true,
                    -9 + 33 * squash, 2, 1.03);
                return;
            }
            if (State == Pose.Read)
            {
                var glass = new P(303 + 20 * sway, 256 + 12 * lift);
                c.DrawLine(Stroke("#331756", 27), glass + new Vector(32, 60), glass + new Vector(98, 167));
                c.DrawLine(Stroke("#966BE5", 15), glass + new Vector(32, 60), glass + new Vector(94, 160));
                c.DrawEllipse(Paint("#5057CFFF"), new Pen(plum, 17), glass, 76, 76);
                c.DrawEllipse(null, new Pen(gold, 8), glass, 76, 76);
                Arc(c, Stroke("#EAFFFFFF", 8), glass + new Vector(-54, -6), glass + new Vector(-52, -48),
                    glass + new Vector(-12, -55));
                Paw(c, glass + new Vector(67, 131), true, -27, 2, 1.16);
                Paw(c, new P(173, 457), false, -12, 0, .86);
                return;
            }
            Paw(c, new P(171, 454 + 5 * sway), false, -20, 0, .88);
            Paw(c, new P(268, 453 - 6 * sway), true, 31, 0, 1.04);
        }
        // 渲染一个与运行时关节相同的静态姿势，输入姿势及目标框。该离屏实例从不启用动画计时器。
        public static void Illustration(DrawingContext c, Pose pose, Rect area)
        {
            var cat = new Familiar();
            cat.React(pose);
            cat.clock = .92;
            cat.age = .79;
            cat.lean = -2.1;
            cat.lookX = -.28;
            cat.lookY = -.18;
            if (pose == Pose.Sleep)
                cat.anticipation = 1;
            double scale = Math.Min(area.Width / cat.Width, area.Height / cat.Height);
            Joint(c, area.X + (area.Width - cat.Width * scale) / 2, area.Y + (area.Height - cat.Height * scale) / 2, 0, scale,
                  scale);
            cat.OnRender(c);
            c.Pop();
        }
        // 预览任意动作。减少动态效果时直接显示代表性一帧，不启动循环。
        public void Demonstrate(Pose pose)
        {
            React(pose);
            if (!Animated)
            {
                anticipation = pose == Pose.Sleep ? 1 : 0;
                age = pose == Pose.Recycle ? 1.35 : .92;
                clock = .92;
                InvalidateVisual();
            }
        }
        // 对每一帧按景深顺序绘制尾巴、身体、围巾、头、爪和前景。通过部件关节表达视线和运动。
        protected override void OnRender(DrawingContext c)
        {
            double t = clock, u = age, nap = anticipation, breath = Math.Sin(t * 2.7);
            double peek = State == Pose.Peek ? Math.Sin(Math.PI * Clamp(u / 1.6, 0, 1)) : 0;
            double joy = State is Pose.Wave or Pose.Spin ? 1 : smile;
            double jump = State == Pose.Spin ? Math.Sin(Math.PI * Clamp(u / 2.4, 0, 1)) : 0;
            double wave = Clamp(u / .26, 0, 1) * Clamp((2.4 - u) / .25, 0, 1);
            double bob = 10 * breath + 26 * nap - 17 * peek - 26 * jump +
                         (State == Pose.Stretch  ? 19 * Envelope(u)
                          : State == Pose.Pounce ? Clamp(yarnVY / 52, -8, 8)
                                                 : 0);
            var shadow = new RadialGradientBrush(Col("#51492E88"), Colors.Transparent);
            c.DrawEllipse(shadow, null, new P(84, 157), 52 + bob * .2, 7.2);
            Joint(c, 9 + nap * 12, 6 + bob * .25, 0, .255, .255);
            c.PushTransform(new RotateTransform(lean * .26 + 1.5 * breath + 5 * jump, 243, 322));
            if (nap < .52)
                Tail(c, t, nap, false);
            c.PushTransform(new RotateTransform(-4 + Math.Sin(t * 4) * 5, 297, 386));
            Part(c, "M272,394 Q355,362 417,402 L389,415 L383,453 Q352,419 283,426Z", ribbon, plum, 6);
            Part(c, "M279,402 Q338,415 367,459 L339,449 L325,481 Q299,447 262,421Z", ribbon, plum, 5);
            c.Pop();
            if (joy < .2 && nap < .5)
            {
                Paw(c, new P(248, 515 + breath * 9), false, -29, 0, .87);
                Paw(c, new P(297, 505 - breath * 9), true, 26, 0, .78);
            }
            Joint(c, nap * 54, nap * 18, 0, 1 + nap * .09, 1 - nap * .065);
            Part(c, "M179,372 C146,419 158,486 213,492 Q240,531 307,515 C359,513 368,434 309,378Z", fur, plum, 6);
            Part(c, "M191,475 Q225,497 278,473 Q262,502 323,503 Q286,535 222,488Z", Paint("#8BD0B5F4"));
            c.Pop();
            if (State != Pose.Snap)
                Camera(c, t, joy);
            else
                Part(c,
                     "M147,363 Q218,388 330,360 L337,382 Q352,392 315,402 L239,431 Q183,433 150,406 Q141,401 149,388 " +
                         "Q136,376 147,363Z",
                     ribbon, plum, 6);
            Head(c, t, nap, peek, joy);
            if (nap >= .52)
                Tail(c, t, nap, true);
            if (joy >= .2 || nap >= .5)
            {
                Paw(c, nap > .5 ? new P(318, 509) : new P(201, 506), false, -41, 3, .94);
                Paw(c, nap > .5 ? new P(390, 490) : new P(311, 512), true, nap > .5 ? -38 : 24, 3, .93);
            }
            Paws(c, t, u, wave, nap);
            c.Pop();
            c.Pop();
            if (State == Pose.Nuzzle)
                for (int i = 0; i < 3; i++)
                {
                    var h = Clamp((u - i * .31) / 1.4, 0, 1);
                    if (h <= 0 || h >= 1)
                        continue;
                    double k = .35 * Math.Sin(Math.PI * h);
                    Joint(c, 123 + 15 * Math.Sin(h * 4 + i), 67 - 45 * h, -12 + 25 * h, k, k);
                    Part(c, "M0,19 C-9,10 -37,-7 -19,-20 Q-9,-25 0,-13 Q12,-28 22,-16 Q37,-5 0,19Z", pad, plum, 3);
                    c.Pop();
                }
            if (State == Pose.Sleep)
                for (int i = 0; i < 3; i++)
                {
                    double z = (t * .36 + i / 3.0) % 1;
                    c.PushOpacity(Math.Sin(z * Math.PI));
                    c.DrawText(TextRun("z", 12 + 10 * z, mid, "Segoe UI"), new P(138 + 15 * z, 51 - 46 * z));
                    c.Pop();
                }
            if (State == Pose.Spin)
                for (int i = 0; i < 7; i++)
                {
                    double angle = i * 2 * Math.PI / 7 + u * 3;
                    Star(c, new P(88 + 69 * Math.Cos(angle), 79 + 65 * Math.Sin(angle)), jump * 9, i % 2 == 0 ? pink : gold);
                }
        }
    }

    // 本地交互预览。切换任意姿态不启用桌宠，窗口销毁时立即释放预览时钟。
    static void PreviewCat()
    {
        var w = new Shell(L("取景灵猫", "Viewfinder cat"), 664, 562, false);
        var actor = new Familiar();
        var stage = new Viewbox { Child = actor, Stretch = Stretch.Uniform };
        var strip = new System.Windows.Controls.Primitives.UniformGrid { Columns = 5, Rows = 3 };
        var names = new[] { L("漂浮", "Float"),   L("探头", "Peek"),      L("挥爪", "Wave"),   L("携图", "Carry"),
                            L("观察", "Inspect"), L("回收", "Recycle"),   L("压缩", "Press"),  L("打盹", "Nap"),
                            L("拖动", "Drag"),    L("庆祝", "Celebrate"), L("蹭蹭", "Nuzzle"), L("洗脸", "Groom"),
                            L("伸展", "Stretch"), L("线球", "Yarn"),      L("拍照", "Camera") };
        var buttons = new List<Button>();
        int active = 0;
        var playText = Txt(L("自动播放", "Play all"), 13, Ink, true);
        var playlist = new DispatcherTimer(DispatcherPriority.Background);
        var notes = Txt("", 12, Muted);
        // 控制演示的单个定时器。手动选择、最小化、关闭及减少动态效果都会停止巡回。
        void Playing(bool enabled)
        {
            enabled = enabled && Animated && w.IsVisible && w.WindowState != WindowState.Minimized;
            playlist.Stop();
            if (enabled)
                playlist.Start();
            playText.Text = enabled ? L("暂停播放", "Pause") : L("自动播放", "Play all");
        }
        // 输入姿态下标，循环处理首尾并更新选中态。不同动作按自身节奏完整演示。
        void ShowPose(int index, bool manual = true)
        {
            if (manual)
                Playing(false);
            active = (index + names.Length) % names.Length;
            var pose = (Pose)active;
            actor.Demonstrate(pose);
            for (int i = 0; i < buttons.Count; i++)
            {
                buttons[i].Background = i == active ? MainBrush : Brushes.Transparent;
                ((TextBlock)buttons[i].Content).Foreground =
                    Paint(i == active ? (SystemParameters.HighContrast ? SystemColors.HighlightTextColor.ToString() : "White")
                                      : Ink);
            }
            notes.Text =
                pose == Pose.Pounce ? L("用指针拨动线球，点一下把球抛高。", "Brush the yarn or tap to bounce it higher.")
                : pose == Pose.Snap ? L("这里只演示拍照动作，不会截取屏幕。", "The camera pose never captures your screen.")
                : pose == Pose.Drag ? L("在角色上左右移动指针，观察耳朵和身体的重心。",
                                        "Move the pointer sideways to sway the ears and body.")
                                    : L("试试轻抚额头。按 ← → 切换动作，空格重新播放。",
                                        "Stroke the forehead. Use ← → to switch poses or Space to replay.");
            int period = pose == Pose.Peek ? 1700 : pose == Pose.Read ? 3300 : pose == Pose.Sleep ? 2950 : 2400;
            playlist.Interval = TimeSpan.FromMilliseconds(Milliseconds(period));
        }
        foreach (Pose p in Enum.GetValues(typeof(Pose)))
        {
            var label = names[(int)p];
            var entry =
                ButtonOf(Txt(label, 13, Ink, true), () => ShowPose((int)p), label, double.NaN, 38, Brushes.Transparent);
            buttons.Add(entry);
            strip.Children.Add(Pad(entry, 2, 2, 2, 2));
        }
        var play = ButtonOf(playText, () => Playing(!playlist.IsEnabled), L("自动播放", "Play all"), 110, 33, Paint(Paper));
        play.IsEnabled = Animated;
        w.Header.Children.Add(Pad(play, 0, 0, 18));
        playlist.Tick += (o, e) => ShowPose(active + 1, false);
        stage.MouseLeftButtonDown += (o, e) =>
        {
            Playing(false);
            if (!actor.Bat(e.GetPosition(actor)))
                ShowPose((int)Pose.Wave);
        };
        stage.MouseMove += (o, e) =>
        {
            if (actor.State == Pose.Drag && Animated)
                actor.Swing((e.GetPosition(actor).X - 89) * 18);
        };
        w.PreviewKeyDown += (o, e) =>
        {
            if (e.Key != Key.Left && e.Key != Key.Right && e.Key != Key.Space)
                return;
            if (e.Key == Key.Space && e.OriginalSource is Button)
                return;
            ShowPose(active + (e.Key == Key.Left ? -1 : e.Key == Key.Right ? 1 : 0));
            e.Handled = true;
        };
        w.StateChanged += (o, e) =>
        {
            if (w.WindowState == WindowState.Minimized)
            {
                Playing(false);
                actor.Power(false);
            }
            else
                actor.Power(w.IsVisible);
        };
        Docked(w.Host, Pad(Box(strip, Paper, 15, 6), 22, 0, 22, 18), Dock.Bottom);
        Docked(w.Host, Pad(notes, 25, 0, 22, 9), Dock.Bottom);
        var scene = Box(stage, Soft, 16, 6);
        if (!SystemParameters.HighContrast)
            scene.Background = Dark  ? Gradient("#262447", "#40315A", "#28253C")
                               : Sky ? Gradient("#DBEDFF", "#F4FBFF", "#DBF8FB")
                                     : Gradient("#E5DEFF", "#F7F5FF", "#FCE6ED");
        w.Host.Children.Add(Pad(scene, 22, 0, 22, 12));
        w.Closed += (o, e) =>
        {
            Playing(false);
            actor.Power(false);
        };
        w.Show();
        ShowPose((int)Pose.Wave);
    }
}
