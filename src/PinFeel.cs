// 贴图手势输入与局部纸面反馈，所有源像素均由现有 Pin 实例持有。
static partial class Px
{
    sealed class Toss
    {
        readonly Queue<(D.Point p, double t)> samples = new();
        int sign, turns;
        double extreme, turned;
        // 初始化一次手势的坐标和时间，不继承上次甩动速度。
        public void Begin(D.Point start, double now)
        {
            samples.Clear();
            samples.Enqueue((start, now));
            sign = turns = 0;
            extreme = start.X;
            turned = now;
        }
        // 写入一次物理指针采样，返回最近一次移动的速度，防止触控板在相同时间戳上产生除零。
        public Vector Add(D.Point point, double now, double dpi)
        {
            if (samples.Count == 0)
            {
                Begin(point, now);
                return new Vector();
            }
            var prev = samples.Last();
            double dt = Math.Max(.006, now - prev.t);
            var motion = new Vector(point.X - prev.p.X, point.Y - prev.p.Y) / dt;
            samples.Enqueue((point, now));
            while (samples.Count > 2 && (now - samples.Peek().t > .105 || samples.Count > 24))
                samples.Dequeue();
            int next = Math.Sign(point.X - extreme);
            if (sign == next)
                extreme = point.X;
            else if (Math.Abs(point.X - extreme) > 58 * dpi)
            {
                turns = now - turned < .34 ? turns + 1 : 1;
                turned = now;
                sign = next;
                extreme = point.X;
            }
            return motion;
        }
        // 返回是否刚完成连续三次以上大幅反向，慢速整理和停止后的点击不触发揉纸。
        public bool Shaken(double now) => turns >= 4 && now - turned < .24;
        // 输入松手位置和时间，从最近 105 毫秒轨迹做最小二乘估速。悬停超过 90 毫秒完全消除误抛。
        public Vector Release(D.Point point, double now, double dpi)
        {
            if (samples.Count < 2 || now - samples.Last().t >= .09)
                return new Vector();
            var data = samples.Where(x => now - x.t <= .105).ToList();
            if (data.Count < 2)
                return new Vector();
            double gap = now - data.Last().t;
            if (gap > .002)
                data.Add((point, now));
            double mean = data.Average(x => x.t);
            double denom = data.Sum(x => (x.t - mean) * (x.t - mean));
            if (denom < .000035)
                return new Vector();
            var speed =
                new Vector(data.Sum(x => (x.p.X - point.X) * (x.t - mean)), data.Sum(x => (x.p.Y - point.Y) * (x.t - mean))) /
                denom;
            speed *= Clamp((.09 - gap) / .055, 0, 1);
            if (speed.Length > 2600 * dpi)
                speed *= 2600 * dpi / speed.Length;
            return speed;
        }
    }
    partial class Pin
    {
        readonly Toss gesture = new();
        readonly DispatcherTimer animation = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        readonly Stopwatch flexTime = new();
        PaperMesh sheet;
        Grid layers;
        double foldedAt, compactWidth, pressWidth;
        bool folding, unfolding, scaling;
        P pivot;
        public bool Folded => expanded > 0;
        public bool Flexing => animation.IsEnabled;
        public double OpenWidth => expanded > 0 ? expanded : Width;
        public PaperMesh Mesh => sheet;
        // 建立一次性的三维视图，绑定实际源图。未启用物理时不会创建网格或运行时钟。
        PaperMesh Surface()
        {
            if (sheet == null)
            {
                sheet = new PaperMesh(Source);
                layers.Children.Insert(1, sheet.View);
                animation.Tick += Frame;
            }
            sheet.Configure(Width - 4, Height - 4, body.Material);
            return sheet;
        }
        // 在二维与三维显示之间切换，阴影和工具条从不混入用户图像。
        void DepthMode(bool enable)
        {
            if (sheet == null)
                return;
            sheet.View.Visibility = enable ? Visibility.Visible : Visibility.Collapsed;
            img.Visibility = enable ? Visibility.Hidden : Visibility.Visible;
            surface.Background = enable ? Brushes.Transparent : Paint(Pane);
            surface.BorderBrush = enable ? Brushes.Transparent : Paint(body.Fixed ? Muted : Private ? "#FF8669" : Accent);
        }
        // 初始化指定局部抓点的物理反馈，锁定、折叠和减少动画时保持静止。
        public void BeginFlex(P local)
        {
            if (!Simulate || body.Fixed || Folded || scaling)
                return;
            Surface().Grab(new P(local.X / Width, local.Y / Height));
        }
        // 向接触部位施加速度，按需启动共享窗口的局部表面时钟。
        public void Pull(Vector speed)
        {
            if (!Simulate || body.Fixed || Folded || scaling)
                return;
            Surface().Pull(speed / body.Scale);
            WakeSurface();
        }
        // 开始渲染，避免在手势未改变时重复注册订阅。
        void WakeSurface()
        {
            if (animation.IsEnabled)
                return;
            flexTime.Restart();
            animation.Start();
        }
        // 恢复原始尺寸或缩略状态并移除形变，不影响原图、历史或编辑内容。
        void ResetFlex()
        {
            animation.Stop();
            flexTime.Reset();
            if (sheet == null)
                return;
            sheet.Drop();
            sheet.Clear();
            if (folding)
                CompleteFold();
            if (Folded && Animated)
            {
                Surface().Render(1);
                DepthMode(true);
            }
            else
                DepthMode(false);
        }
        // 处理渲染帧，按实时时间步更新弹性，每次空闲立即停表。
        void Frame(object sender, EventArgs e)
        {
            double dt = flexTime.Elapsed.TotalSeconds;
            flexTime.Restart();
            if (!IsVisible || !Animated || (!folding && !Simulate))
            {
                ResetFlex();
                return;
            }
            if (folding)
            {
                double t = Clamp((watch.Elapsed.TotalSeconds - foldedAt) / (Milliseconds(420) * .001), 0, 1);
                double s = t * t * (3 - 2 * t);
                sheet.Render(unfolding ? 1 - s : s, compactWidth / Width);
                if (t >= 1)
                {
                    CompleteFold();
                    animation.Stop();
                }
                return;
            }
            sheet.Step(dt);
            if (!sheet.Moving)
            {
                animation.Stop();
                DepthMode(false);
                return;
            }
            sheet.Render();
            DepthMode(true);
        }
        // 在生效的折叠状态下收起窗口空白，展开时移除网格并保持显示中心位置。
        void CompleteFold()
        {
            folding = false;
            if (!unfolding)
            {
                ResizeAtCenter(compactWidth);
                if (Animated)
                {
                    Surface().Render(1);
                    DepthMode(true);
                }
                else
                    DepthMode(false);
            }
            else
            {
                expanded = 0;
                DepthMode(false);
            }
            RefreshPins();
        }
        // 在桌面物理坐标内等比改变大小，保持原中心，避免折叠后越界。
        void ResizeAtCenter(double width)
        {
            ReadBounds();
            var mid = Center(body.Bounds);
            Scale(width);
            Position(Clamp(mid.X - Width * body.Scale / 2, body.Room.X, body.Room.Right - Width * body.Scale),
                     Clamp(mid.Y - Height * body.Scale / 2, body.Room.Y, body.Room.Bottom - Height * body.Scale));
            ReadBounds();
        }
        // 收拢或还原。手动触发也遵守减少动效，关闭窗口不会把折痕烘焙到源图。
        public void Fold()
        {
            if (folding || body.Fixed)
                return;
            Stop();
            unfolding = Folded;
            if (unfolding)
            {
                compactWidth = Width;
                ResizeAtCenter(expanded);
            }
            else
            {
                expanded = Width;
                compactWidth = Math.Min(126, Math.Max(30, Width * .55));
            }
            if (!Animated)
            {
                CompleteFold();
                return;
            }
            folding = true;
            foldedAt = watch.Elapsed.TotalSeconds;
            Surface().Render(unfolding ? 1 : 0, compactWidth / Width);
            DepthMode(true);
            WakeSurface();
        }
        // 恢复保存的展开宽度，直接显示静止折叠状态，不在启动时重播动画。
        public void RestoreFold(double width)
        {
            if (width <= 0)
                return;
            expanded = width;
            if (Animated)
            {
                Surface().Render(1);
                DepthMode(true);
            }
        }
        // 清除静态折叠。仅对主动滚轮缩放、换图和重新排布调用。
        public void Flatten()
        {
            expanded = 0;
            folding = false;
            ResetFlex();
        }
    }
}