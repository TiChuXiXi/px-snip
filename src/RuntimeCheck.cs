// 可选编解码器与本地模型的运行库诊断。仅检查发行目录和 Windows 系统目录，不扫描用户文件。
static partial class Px
{
    // 输入指定路径是否存在的检测函数，返回缺失依赖的文件名。VC++ 运行库允许系统或应用本地部署。
    static string[] MissingComponents(Func<string, bool> present)
    {
        string[] local = { "pxcore.dll",    "libwebp-7.dll",        "libsharpyuv-0.dll", "zlib1.dll",
                           "jxl.dll",       "jxl_cms.dll",          "brotlicommon.dll",  "brotlidec.dll",
                           "brotlienc.dll", "leptonica-1.82.0.dll", "tesseract50.dll" };
        string[] vc = { "MSVCP140.dll", "VCRUNTIME140.dll", "VCRUNTIME140_1.dll" };
        return local.Where(n => !present(Path.Combine(Dir, n)))
            .Concat(vc.Where(n => !present(Path.Combine(Dir, n)) && !present(Path.Combine(Environment.SystemDirectory, n))))
            .ToArray();
    }
    // 仅对真实加载错误补充恢复引导，损坏图片与运行库问题分开处理。
    static bool LinkError(Exception error) =>
        error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException;
    // 返回不带路径的本地提示，用户可选择检查完整性或自行修复运行库。
    static string ComponentError(string name) =>
        name + L(" 无法加载。请在设置 → 关于检查组件及 x64 运行库。",
                 " could not load. Check components and the x64 runtime in Settings → About.");
    // 本地修复说明只呈现可选中文本，不调用浏览器、不修改系统或联网下载。
    static void RuntimeHelp()
    {
        const string url = "https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist?view=msvc-170";
        var help = new Shell(L("修复说明", "Repair help"), 620, 310, false);
        var note = Txt(L("请先完整解压应用。如果缺少 MSVCP 或 VCRUNTIME 文件，请在微软官方网站选择 Visual C++ 运行库 x64 " +
                         "版本。修复完成后重新启动应用。",
                         "Extract the whole package. For missing MSVCP or VCRUNTIME files, use the x64 Visual C++ runtime " +
                         "from Microsoft. Restart the app after repair."),
                       14);
        note.TextWrapping = TextWrapping.Wrap;
        var address = Input();
        address.Text = url;
        address.IsReadOnly = true;
        address.GotKeyboardFocus += (o, e) => address.SelectAll();
        help.Host.Children.Add(Pad(
            Stack(false, note, Pad(Txt(L("微软官方说明", "Microsoft documentation"), 13, Muted), 0, 20), Pad(address, 0, 8)),
            24, 16, 24, 20));
        help.Show();
    }
}
