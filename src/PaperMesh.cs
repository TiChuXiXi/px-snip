// 贴图的三维弹性表面。力学网格只引用不可变原图作材质，位移、折痕和投影不进入用户图像。
using System.Windows.Media.Media3D;
static partial class Px
{
    sealed class PaperMesh
    {
        const int Cols = 20, Rows = 14, Count = (Cols + 1) * (Rows + 1);
        readonly Vector3D[] offset = new Vector3D[Count], velocity = new Vector3D[Count], force = new Vector3D[Count];
        readonly MeshGeometry3D mesh = new();
        readonly GeometryModel3D sheet = new();
        readonly OrthographicCamera camera =
            new() { Position = new Point3D(0, 0, 5000), LookDirection = new Vector3D(0, 0, -1),
                    UpDirection = new Vector3D(0, 1, 0), NearPlaneDistance = 1, FarPlaneDistance = 10000 };
        readonly Point3DCollection points = new(Count);
        public readonly Viewport3D View =
            new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed, ClipToBounds = true };
        // 返回不同材质的边缘刚度、弯折衰减、力传递速度和受力响应。
        static readonly(double stiffness, double damping, double tension,
                        double give)[] profiles = { (184, 17, 1850, .72), (590, 32, 3400, .055), (214, 12, 1210, 1.08),
                                                    (135, 21, 1620, .45), (124, 8.7, 830, 1.4) };
        public bool Moving { get; private set; }
        public double Deflection => offset.Max(v => v.Length);
        public double Energy => velocity.Sum(v => v.LengthSquared);
        public double Crease { get; private set; }
        // 获取指定网格节点的局部位移，用于验证抓取端差异，不修改网格。
        public Vector3D Vertex(int x, int y) => offset[y * (Cols + 1) + x];
        P grip;
        bool held;
        double w = 1, h = 1, settled;
        int material;
        Vector input;
        // 生成共享顶点和双面三角形，仅在第一次使用物理贴图时建立。
        public PaperMesh(Bmp b)
        {
            var indices = new Int32Collection();
            var uv = new PointCollection();
            for (int j = 0; j <= Rows; j++)
                for (int i = 0; i <= Cols; i++)
                {
                    int a = j * (Cols + 1) + i;
                    uv.Add(new P(i / (double)Cols, j / (double)Rows));
                    points.Add(new Point3D());
                    if (i == Cols || j == Rows)
                        continue;
                    int bottom = a + Cols + 1;
                    foreach (int n in new[] { a, bottom, a + 1, bottom, bottom + 1, a + 1 })
                        indices.Add(n);
                }
            uv.Freeze();
            indices.Freeze();
            mesh.TextureCoordinates = uv;
            mesh.TriangleIndices = indices;
            mesh.Positions = points;
            sheet.Geometry = mesh;
            var model = new Model3DGroup();
            model.Children.Add(new AmbientLight(Color.FromRgb(177, 177, 184)));
            model.Children.Add(new DirectionalLight(Color.FromRgb(100, 99, 95), new Vector3D(.48, -.64, -1)));
            model.Children.Add(sheet);
            View.Camera = camera;
            View.Children.Add(new ModelVisual3D { Content = model });
            SetImage(b);
        }
        // 替换源图材质。冻结画刷以避免每一帧复制像素或持有活动控件。
        public void SetImage(Bmp image)
        {
            var brush = new ImageBrush(image) { Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
            var coating = new DiffuseMaterial(brush);
            coating.Freeze();
            sheet.Material = coating;
            sheet.BackMaterial = coating;
        }
        // 更新镜头逻辑尺寸和材质，不允许面积退化为零。
        public void Configure(double width, double height, int kind)
        {
            w = Math.Max(1, width);
            h = Math.Max(1, height);
            material = (int)Clamp(kind, 0, profiles.Length - 1);
            camera.Width = w;
        }
        // 输入抓取点的归一化坐标，固定局部网格并保留其他顶点的惯性。
        public void Grab(P point)
        {
            grip = new P(Clamp(point.X, 0, 1), Clamp(point.Y, 0, 1));
            held = true;
            settled = 0;
            input = new Vector();
        }
        // 输入桌面逻辑速度，限制极端跳变。放手后的弹簧将继续自然回正。
        public void Pull(Vector speed)
        {
            if (speed.Length > 2800)
                speed *= 2800 / speed.Length;
            input = speed;
            Moving = true;
            settled = 0;
        }
        // 解除抓点约束，速度和形变量保留，无需持续输入。
        public void Drop()
        {
            held = false;
            input = new Vector();
        }
        // 碰撞冲量按与接触边的距离衰减；沿法向压缩，垂直于平面方向起皱。
        public void Impact(Vector impulse)
        {
            if (impulse.Length < 60)
                return;
            var p = profiles[material];
            if (impulse.Length > 2400)
                impulse *= 2400 / impulse.Length;
            for (int j = 0; j <= Rows; j++)
                for (int i = 0; i <= Cols; i++)
                {
                    double u = i / (double)Cols - .5, v = j / (double)Rows - .5;
                    double dist = .5 + (u * impulse.X + v * impulse.Y) / impulse.Length;
                    double k = p.give * Math.Exp(-4 * Math.Max(0, dist));
                    velocity[j * (Cols + 1) + i] += new Vector3D(impulse.X * .32, impulse.Y * .32, impulse.Length * .28) * k;
                }
            Moving = true;
            settled = 0;
        }
        // 按给定时间步积分各点位移。先收集邻接力再同步写回，防止从左到右计算产生方向偏差。
        public void Step(double dt)
        {
            if (!Moving)
                return;
            var p = profiles[material];
            double flex = Math.Min(1, Math.Min(w, h) / 185);
            int steps = (int)Clamp(Math.Ceiling(dt * 180), 1, 12);
            double tick = Clamp(dt, 0, .05) / steps;
            for (int k = 0; k < steps; k++)
            {
                for (int j = 0; j <= Rows; j++)
                    for (int i = 0; i <= Cols; i++)
                    {
                        int id = j * (Cols + 1) + i;
                        var d = offset[id];
                        var lap = new Vector3D();
                        if (i > 0)
                            lap += offset[id - 1] - d;
                        if (i < Cols)
                            lap += offset[id + 1] - d;
                        if (j > 0)
                            lap += offset[id - Cols - 1] - d;
                        if (j < Rows)
                            lap += offset[id + Cols + 1] - d;
                        double u = i / (double)Cols - grip.X, v = j / (double)Rows - grip.Y;
                        double near = held ? Math.Exp(-32 * (u * u + v * v)) : 0;
                        var f = lap * p.tension - d * (p.stiffness + near * 2400) - velocity[id] * (p.damping + near * 60);
                        if (held)
                        {
                            double weight = (1 - near) * Math.Min(1, .22 + u * u + v * v) * flex * p.give;
                            double drag = material == 3 ? (.48 + .52 * j / Rows) : 1;
                            f += new Vector3D(-input.X, -input.Y, (input.X * v - input.Y * u) * .83) * weight * 8 * drag;
                        }
                        force[id] = f;
                    }
                double peak = 0;
                for (int i = 0; i < Count; i++)
                {
                    velocity[i] += force[i] * tick;
                    var d = offset[i] + velocity[i] * tick;
                    double limit = Math.Min(65, Math.Min(w, h) * .19);
                    if (d.Length > limit)
                    {
                        d *= limit / d.Length;
                        velocity[i] *= .62;
                    }
                    offset[i] = d;
                    peak = Math.Max(peak, d.LengthSquared + velocity[i].LengthSquared * .001);
                }
                input *= Math.Exp(-13 * tick);
                settled = peak < .038 && input.Length < 2 ? settled + tick : 0;
                if (settled > .085)
                {
                    Clear();
                    break;
                }
            }
        }
        // 输入揉纸进度与缩小比例，绘制真实曲面。折线交错且深度非零，纹理坐标不随投影改变。
        public void Render(double crease = 0, double ratio = 1)
        {
            Crease = Clamp(crease, 0, 1);
            var data = new Point3DCollection(Count);
            double s = Math.Min(w, h);
            double compression = 1 - Crease * (1 - ratio);
            for (int j = 0; j <= Rows; j++)
                for (int i = 0; i <= Cols; i++)
                {
                    int id = j * (Cols + 1) + i;
                    var d = offset[id];
                    double u = i / (double)Cols - .5, v = j / (double)Rows - .5;
                    // 折线在稳定的网格索引上生成，不使用逐帧随机数，以便反向展开时严格沿原路径返回。
                    double zig = Math.Sin(i * 1.72 + j * .76) * Math.Cos(j * 1.65 - i * .52);
                    double ripple = Math.Cos(j * 1.68 - u * 3);
                    double x = w * u + d.X, y = h * v + d.Y;
                    double compact = .83 - .35 * (u * u + v * v);
                    double q = 1 + (compact - 1) * Crease;
                    x = x * q + Crease * s * .048 * zig;
                    y = y * q + Crease * s * .054 * ripple;
                    double z = d.Z + Crease * s * (.075 * zig + .058 * ripple + .095 * (1 - 2 * (u * u + v * v)));
                    data.Add(new Point3D(Clamp(x, -w / 2, w / 2) * compression, -Clamp(y, -h / 2, h / 2) * compression,
                                         z * compression));
                }
            mesh.Positions = data;
        }
        // 清除动力学临时量，返回原始平面。静止状态由普通图像控件显示，停止渲染三维场景。
        public void Clear()
        {
            Array.Clear(offset, 0, Count);
            Array.Clear(velocity, 0, Count);
            input = new Vector();
            Moving = false;
            settled = 0;
            Crease = 0;
        }
    }
}