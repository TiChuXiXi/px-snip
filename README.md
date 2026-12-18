# px-snip

面向 Windows 10 / 11 x64 的截图、贴图、标注与离线取字工具。支持简体中文和 English，无需账号。截图与识别在本机处理。

[中文使用指南](使用指南.txt) · [English guide](Guide.txt) · [需求规格](docs/px-snip/文档/px-snip-需求规格说明书.md) · [概要设计](docs/px-snip/文档/px-snip-概要设计说明书.md) · [逐项验收记录](docs/px-snip/文档/px-snip-1.2-逐项验收.md)

## 当前进度

**2026-12-18 · 1.2 开发中 · M6 发布验证尚未完成**

M1–M5 的主要功能已实现，正在补齐跨设备、系统集成与长期稳定性验证。仓库提供源码、构建脚本、设计资料及测试记录。本轮没有发布 Release 或上传安装包。

|阶段|已实现并在本机检查|剩余验证或限制|
|---|---|---|
|M1 日常截图|快捷键、框选、快速标注、复制、贴图、五种图片格式与三套主题|真实混合 DPI 双屏、不同键盘布局、第三方应用粘贴|
|M2 图库与归档|万条合成记录回放、日期筛选、按需加载、收藏保护、无损整图去重|真实大图图库和低速磁盘。分块实验收益约 2.9%，暂未启用|
|M3 专业工具|对象编辑、长截图拼接、离线 OCR、测量、批处理、跨图教程导出|跨浏览器自动滚动、压感笔、小字号混排准确率|
|M4 贴图与交互|五种材质、惯性碰撞、重力、局部形变、揉纸恢复、可中断动效|碰撞使用窗口外接矩形。低性能设备上的连续操作还需验证|
|M5 品牌体验|取景灵猫 15 个动作、本地年鉴、成就和独立开关|长时间驻留和系统休眠、唤醒场景|
|M6 发布验证|便携与安装升级、16 种清理组合、迁移中断恢复、多语种路径复测|Windows 10 实机、系统登录项、只读介质、物理断电、跨天稳定性与代码签名|

### 最新验证结果

- 在 Windows 11 x64 上通过 **382 项应用内断言** 和 **2 项 Rust 测试**。包含中文、空格、韩文、日文和重音字符的目录复测通过，同一套断言只计一次。[查看回归记录](tests/windows-result.txt)
- 已按 R01–R22、T01–T09 逐项记录实现与实测边界。T01、T05、T07、T08 仍为部分通过。其他场景的结论限于文档标明的测试环境。[查看验收表](docs/px-snip/文档/px-snip-1.2-逐项验收.md)
- 在本机重复启动时，热键可接收输入的中位数为 95.4 ms，P95 为 460 ms。OCR 首个样本耗时 574.2 ms，超过 500 ms 的试验目标。同进程第二次识别中位数为 36.2 ms。[查看性能记录](tests/performance.txt)
- 当前构建的独立耐久测试运行 391 秒，完成 78 轮。较早开发构建最长运行 4,764 秒，四组结果分别记录。[查看耐久记录](tests/long-run.txt)

**下一步**优先验证真实混合缩放和跨应用操作，排查启动及首次识别耗时波动，再做 Windows 10、锁屏恢复、跨天驻留和系统集成测试。

## 界面与操作

![px-snip 工作台](docs/px-snip/设计/工作台.png)

[English home](docs/px-snip/设计/Home-English.png) · [编辑器](docs/px-snip/设计/编辑器.png) · [贴图管理](docs/px-snip/设计/贴图管理.png) · [离线 OCR](docs/px-snip/设计/取字校正.png)

|操作|默认按键|
|---|---|
|截图 / 无痕截图|F1 / Shift + F1|
|选区内完成、编辑、贴图、测量|Enter、E、P、I|
|区域取字 / 历史记录|F4 / Ctrl + F1|
|工作台搜索操作 / 编辑器查找绘图工具|Ctrl + K|

快捷键冲突时以「设置 → 快捷键」为准。切换版本前先退出已有的托盘实例，迁移前备份目标图库。

### 取景灵猫

![取景灵猫动作预览窗口](docs/px-snip/设计/角色预览.png)

在「设置 → 实验室」预览动作，或编译后使用 `--preview-cat` 独立试玩。预览不会注册快捷键、打开图库或启动托盘。可轻抚额头、拨线球或用左右键切换动作。常驻宠物默认关闭。

[455 帧动作演示 · 约 18 MiB](docs/px-snip/设计/取景灵猫.gif) · [15 种姿态](docs/px-snip/设计/灵猫动作.png) · [角色设计](docs/px-snip/设计/角色设计.md)

## 从框选到交付

- **桌面边界**　独立的透明阴影窗口跟随主窗移动，不接收点击。焦点描边在浅底和深底都能辨认。最大化和高对比度状态有独立处理。[浅底](docs/px-snip/设计/浅色窗口.png) · [深底](docs/px-snip/设计/深色窗口.png)
- **贴图**　选定纸张、玻璃、橡皮、便利贴或果冻后，抓点、释放速度和碰撞会驱动贴图形变。按 Alt 可临时重叠比较，按空格停下。摇晃折叠、抛出关闭和重力可单独开启。普通贴图关闭栈上限为 8 张及 128 MiB 像素，无痕贴图不进入恢复栈。[贴图管理](docs/px-snip/设计/贴图管理.png) · [拖动](docs/px-snip/设计/纸面受力.png) · [折叠](docs/px-snip/设计/揉纸过程.png)
- **编辑器**　对象有独立节点、旋转中心、锚点和图层。可修改同一段文字中的局部样式，批量调整步骤，按旋转后的外接框对齐，按实际边缘分配间隙。工程可重开，整图旋转、镜像和缩放会换算对象位置。对底图已经应用的效果会在变换后固定到像素。[编辑器](docs/px-snip/设计/编辑器.png) · [绘图工具](docs/px-snip/设计/绘图工具.png) · [排版](docs/px-snip/设计/文字样式.png)
- **离线工作**　Windows 本地 OCR 支持可用语言，中英混排会对齐两组词框。扩展语言可按需导入或手动确认下载。屏幕取色读取桌面合成色。历史支持日期树、按需取缩略图、参考图回看及本地提醒。[取字](docs/px-snip/设计/取字校正.png) · [测量](docs/px-snip/设计/像素测量.png) · [时间轴](docs/px-snip/设计/时间轴.png)
- **分享**　导出 PNG、JPEG、WebP、BMP、JPEG XL。Word、PDF、离线 HTML、Markdown 教程共享顺序，可输出 GIF。批处理会列出冲突并保留已完成项。含敏感内容时使用「遮挡 → 脱敏预览」核对黑色覆盖区域，只分享扁平图。原工程、普通历史及外部备份可能包含原始内容。[导出](docs/px-snip/设计/导出.png) · [批处理](docs/px-snip/设计/批处理.png) · [连播](docs/px-snip/设计/聚光连播示例.gif)

## 运行环境和可选资源

运行需要 x64 Windows、.NET Framework 4.8 和解压目录中的 DLL。JPEG XL 解码、有损编码和 Tesseract 涉及 Visual C++ 运行库。关于页可查缺失文件。如有缺失，按 [微软官方 x64 运行库说明](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist?view=msvc-170) 处理。安装包和程序尚未签名。

应用使用 Rust 处理 GDI 抓取、拼接匹配、像素滤镜和无损 JXL 编码。C# WPF 提供图层、窗口、物理网格与交互，存储使用 winsqlite3。窗口边界兼容 [Windows 圆角策略](https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/ne-dwmapi-dwm_window_corner_preference)。窗口材质为程序绘制的渐变和透明面板。

[libjxl 0.13.0](https://github.com/libjxl/libjxl/releases/tag/v0.13.0) 负责 JXL 静态图解码与有损编码。扩展 OCR 通过 [Tesseract 5.2.0 C 接口](https://raw.githubusercontent.com/tesseract-ocr/tesseract/5.2.0/include/tesseract/capi.h) 调用本地引擎。语言包可选 [tessdata_fast 4.1.0](https://github.com/tesseract-ocr/tessdata_fast/tree/4.1.0) 的 eng、chi_sim 和 chi_tra 文件。下载需确认，原图与识别任务留在本机。运行时许可说明随 [dependencies](dependencies) 一起保留。

## 从源码运行

- 开发机使用 Windows x64、PowerShell 7、.NET Framework 4.8、带 Windows.winmd 的 Windows SDK、MinGW-w64 GCC。使用 [bootstrap.ps1](bootstrap.ps1) 在 .build 下准备工具，保留仓库提供的 dependencies。

在仓库根目录用 PowerShell 7 执行以下命令。初次还原工具链与 Rust 依赖需要网络。

```powershell
# 还原项目专用构建工具，编译原生内核和 Windows 客户端。
./bootstrap.ps1
./build.ps1 -Native

# 只打开独立桌宠预览。需要完整工作台时去掉 --preview-cat。
./.build/app/px-snip.exe --preview-cat
```

## 复现测试

- [build.ps1](build.ps1) 的 `-Check` 开关会生成 `.build/app/checks.exe`。运行 `--test` 执行应用内回归，`--smoke` 检查启动与截图覆盖层。正式程序没有测试开关。
- 验证便携版和安装器前，在本机执行 `./build.ps1 -Native -Package` 生成测试用包和哈希清单，再运行 `./build.ps1 -Check`。本地打包不上传文件。
- [tests/portable.ps1](tests/portable.ps1) 在隔离目录解压，逐个核验文件并运行启动与窗口测试。[tests/install.ps1](tests/install.ps1) 在沙盒目录测试安装、升级、分类清理和卸载，测试构建关闭真实注册表和登录项操作。语言模型测试需把环境变量 `PX_MODEL_SAMPLES` 指向三个原版 traineddata 文件所在目录。
- [多语种目录验证](tests/unicode-path.ps1)复用已构建的检查程序和最终 ZIP。性能采样用 `--profile`，识别倍率比对用 `--ocr-matrix`，隔离耐久检查用 `--soak` 和秒数。用 `PX_RELEASE_READER=1` 选择同一目录中的正式识别进程。
- [Windows 回归](tests/windows-result.txt) · [性能](tests/performance.txt) · [持续运行](tests/long-run.txt) · [分块对照](tests/tiles.jsonl)。受限于实际设备，本轮没有覆盖 Windows 10 实机、真实混合 DPI 负坐标双屏、跨应用粘贴、物理断电与跨天驻留。各项证据和剩余风险见[验收记录](docs/px-snip/文档/px-snip-1.2-逐项验收.md)。
