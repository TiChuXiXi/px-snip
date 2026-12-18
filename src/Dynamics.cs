// 在显示器物理像素坐标中推进桌面贴图。求解器不接触窗口、位图或用户存储。
static partial class Px
{
    static readonly string[] Materials = { "纸张", "玻璃", "橡皮", "便利贴", "果冻" };
    static bool Animated =>
        cfg.Motion && cfg.Mode != "极简" && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
    static bool Simulate => cfg.Physics && Animated && !suspended;
    static bool suspended;
    class Body
    {
        // 各材质依次指定恢复系数、空气阻尼、表面摩擦、相对密度和弹性形变量。
        static readonly(double rebound, double drag, double friction, double density,
                        double spring)[] profiles = { (.29, 2.65, .48, .7, .04), (.49, .85, .12, 2.2, .008),
                                                      (.82, 1.35, .33, 1.35, .105), (.06, 4, .81, .62, .025),
                                                      (.68, 1.6, .42, .95, .19) };
        public int Material;
        public Rect Bounds, Room;
        public Vector Speed, Shock;
        public bool Fixed, Active;
        public double Scale = 1, Bend, Rate;
        double quiet;
        double Weight => Fixed ? 0 : 1 / (Math.Max(4096, Bounds.Width *Bounds.Height) * profiles[Material].density);
        // 输入像素每秒的初速度，唤醒可动贴图，无返回值。
        public void Launch(Vector v)
        {
            if (Fixed)
                return;
            Speed = v;
            Active = true;
            quiet = 0;
        }
        // 立即停止并清空残余弹性，供关闭、暂停与重置调用。
        public void Rest()
        {
            Active = false;
            Speed = Shock = new Vector();
            Bend = Rate = quiet = 0;
        }
        // 输入法向冲量与轴向，用材质弹簧反馈撞击，不更改碰撞框尺寸。
        void Hit(double speed, bool horizontal)
        {
            if (Fixed || speed < 65 * Scale)
                return;
            Rate += (horizontal ? -1 : 1) * profiles[Material].spring * Math.Min(1, speed / (950 * Scale)) * 55;
            quiet = 0;
            Active = true;
        }
        // 将中心限制到工作区，遇边界只反射向外速度，微小落地速度归零以防抖动。
        public void Contain()
        {
            double maxX = Room.Right - Bounds.Width, maxY = Room.Bottom - Bounds.Height;
            bool x = (Bounds.X <= Room.Left && Speed.X < 0) || (Bounds.X >= maxX && Speed.X > 0);
            bool y = (Bounds.Y <= Room.Top && Speed.Y < 0) || (Bounds.Y >= maxY && Speed.Y > 0);
            Bounds.X = Clamp(Bounds.X, Room.Left, maxX);
            Bounds.Y = Clamp(Bounds.Y, Room.Top, maxY);
            var p = profiles[Material];
            if (x)
            {
                if (Math.Abs(Speed.X) > 80 * Scale)
                    Shock.X = -Speed.X;
                Hit(Math.Abs(Speed.X), true);
                Speed.X = Math.Abs(Speed.X) < 55 * Scale ? 0 : -Speed.X * p.rebound;
                Speed.Y *= 1 - p.friction * .24;
            }
            if (y)
            {
                if (Math.Abs(Speed.Y) > 80 * Scale)
                    Shock.Y = -Speed.Y;
                Hit(Math.Abs(Speed.Y), false);
                Speed.Y = Math.Abs(Speed.Y) < 55 * Scale ? 0 : -Speed.Y * p.rebound;
                Speed.X *= 1 - p.friction * .24;
            }
        }
        // 对另一贴图做最小穿透校正和法向冲量交换。固定贴图参与碰撞但不移动。
        void Contact(Body b)
        {
            if (Room != b.Room || (!Active && !b.Active) || (Fixed && b.Fixed))
                return;
            var r = Rect.Intersect(Bounds, b.Bounds);
            if (r.IsEmpty || r.Width <= 0 || r.Height <= 0)
                return;
            bool x = r.Width < r.Height;
            var axis = x ? new Vector(Center(Bounds).X < Center(b.Bounds).X ? -1 : 1, 0)
                         : new Vector(0, Center(Bounds).Y < Center(b.Bounds).Y ? -1 : 1);
            double depth = x ? r.Width : r.Height, share = Weight / (Weight + b.Weight);
            // 沿最短方向分离。另一个贴图靠墙时，把未消解的位移留给后续迭代。
            Bounds.Offset(axis * (depth * share));
            b.Bounds.Offset(-axis * (depth * (1 - share)));
            double approach = Vector.Multiply(b.Speed - Speed, axis);
            if (approach <= 0)
                return;
            var p = profiles[Material];
            var q = profiles[b.Material];
            var tangent = b.Speed - Speed - approach * axis;
            var impulse = axis * approach * (1 + (approach < 65 * Scale ? 0 : Math.Sqrt(p.rebound * q.rebound))) +
                          tangent * Math.Min(.5, Math.Sqrt(p.friction * q.friction) * approach / Math.Max(1, tangent.Length));
            Speed += impulse * share;
            b.Speed -= impulse * (1 - share);
            if (approach > 75 * Scale)
            {
                if (!Fixed)
                    Shock += impulse * share;
                if (!b.Fixed)
                    b.Shock -= impulse * (1 - share);
            }
            Hit(approach, x);
            b.Hit(approach, x);
            if (!Fixed && Speed.Length > 12 * Scale)
                Active = true;
            if (!b.Fixed && b.Speed.Length > 12 * b.Scale)
                b.Active = true;
        }
        // 受拖拽驱动的运动边界沿手势分段移动。只修改实际被碰到的可动贴图，并返回是否需要唤醒时钟。
        public bool Sweep(IList<Body> world, Rect previous, Vector velocity)
        {
            if (Fixed || previous.IsEmpty || world.Count == 0)
                return false;
            var travel = Bounds.TopLeft - previous.TopLeft;
            if (travel.Length < .5 || travel.Length > Math.Max(Room.Width, Room.Height))
                return false;
            if (velocity.Length > 1550 * Scale)
                velocity *= 1550 * Scale / velocity.Length;
            int count = (int)Clamp(Math.Ceiling(travel.Length / 9), 1, 128);
            var proxy = new Body { Material = Material, Room = Room,   Scale = Scale,   Bounds = previous,
                                   Fixed = true,        Active = true, Speed = velocity };
            bool changed = false;
            for (int i = 0; i < count; i++)
            {
                proxy.Bounds.Offset(travel / count);
                foreach (var other in world)
                {
                    if (other == this || other.Fixed || other.Room != Room || !proxy.Bounds.IntersectsWith(other.Bounds))
                        continue;
                    Rect prior = other.Bounds;
                    proxy.Contact(other);
                    if (prior != other.Bounds)
                    {
                        other.Contain();
                        other.Active = true;
                        other.quiet = 0;
                        changed = true;
                    }
                }
            }
            return changed;
        }
        // 输入同屏或跨屏刚体、步长秒数与功能开关。原位更新姿态并让静止对象休眠。
        public static void Step(IList<Body> group, double dt, bool gravity, bool collisions)
        {
            foreach (var a in group)
            {
                if (!a.Active || a.Fixed)
                    continue;
                a.Speed *= Math.Exp(-profiles[a.Material].drag * dt);
                if (gravity)
                    a.Speed.Y += 1820 * a.Scale * dt;
                a.Bounds.Offset(a.Speed * dt);
                a.Rate += (-650 * a.Bend - 21 * a.Rate) * dt;
                a.Bend = Clamp(a.Bend + a.Rate * dt, -.18, .18);
                a.Contain();
            }
            if (collisions)
                for (int pass = 0; pass < 5; pass++)
                {
                    for (int i = 0; i < group.Count; i++)
                        for (int j = i + 1; j < group.Count; j++)
                            group[i].Contact(group[j]);
                    foreach (var a in group)
                        if (!a.Fixed)
                            a.Contain();
                }
            foreach (var a in group)
            {
                if (!a.Active)
                {
                    a.Speed = new Vector();
                    continue;
                }
                a.quiet =
                    a.Speed.Length < 16 * a.Scale && Math.Abs(a.Bend) < .002 && Math.Abs(a.Rate) < .06 ? a.quiet + dt : 0;
                if (a.quiet > .18)
                    a.Rest();
            }
        }
    }
}
