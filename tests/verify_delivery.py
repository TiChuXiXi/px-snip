# 在合成素材目录复核最终的安装包摘要、ZIP 白名单、JPEG XL 输出和逐帧动画。任何不一致都会返回非零退出码。
import hashlib
import subprocess
import sys
import tempfile
import zipfile
from pathlib import Path

from PIL import Image


def fingerprint(path):
    """输入本地文件路径，只读计算大写 SHA-256，返回与交付清单相同的十六进制格式。"""
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def packages(root):
    """逐项比对 release 清单和压缩包内容。返回校验通过的条目数，不解压到用户数据目录。"""
    dest = root / "release"
    files = dest / "px-snip-1.2"
    names = {"px-snip.exe", "pxcore.dll", "portable.flag", "Guide.txt", "使用指南.txt"}
    names.update(item.name for item in (root / "dependencies").iterdir() if item.is_file())
    listing = (dest / "SHA256.txt").read_text(encoding="ascii").strip().splitlines()
    assert len(listing) == 2
    for line in listing:
        expected, name = line.split()
        assert name in {"px-snip-Portable-x64.zip", "px-snip-Setup-x64.exe"}
        assert fingerprint(dest / name) == expected, name
    with zipfile.ZipFile(dest / "px-snip-Portable-x64.zip") as archive:
        assert len(names) == len(archive.namelist()) and set(archive.namelist()) == names
        for name in names:
            assert archive.read(name) == (files / name).read_bytes(), name
            if name in {"Guide.txt", "使用指南.txt"}:
                assert (files / name).read_bytes() == (root / name).read_bytes(), name
    return len(names)


def verify_jxl(case, tool, label):
    """调用独立解码程序回读指定 RGB 或 RGBA 样本。逐字节比较四个通道，结束时清除临时解码文件。"""
    with tempfile.TemporaryDirectory(prefix="decode-", dir=case) as directory:
        output = Path(directory) / "pixels.png"
        # 文件名全部使用工作目录内相对路径，保持旧版 Windows 原生程序兼容中文路径。
        subprocess.run([str(tool), label + ".jxl", str(output.relative_to(case))],
                       cwd=case, check=True, capture_output=True, timeout=60)
        with Image.open(case / (label + ".png")) as source, Image.open(output) as decoded:
            assert source.size == decoded.size
            a = source.convert("RGBA").tobytes()
            b = decoded.convert("RGBA").tobytes()
            assert a == b, (label, sum(x != y for x, y in zip(a, b)))
            print("PASS djxl", label, source.size, len(a), "bytes identical")


def animation(path, count, delay):
    """检查循环标志、各帧停留时间和画面变化，逐帧解码但不编辑文件。"""
    with Image.open(path) as frames:
        assert frames.n_frames == count and frames.info.get("loop") == 0
        unique = set()
        for index in range(count):
            frames.seek(index)
            assert frames.info.get("duration") == delay
            unique.add(hashlib.sha256(frames.convert("RGBA").tobytes()).digest())
        assert len(unique) >= min(count, 20)
        print("PASS GIF", path.name, frames.size, count, "frames", delay, "ms")


def verify(case, tool):
    """输入便携测试样本目录和 djxl 工具路径。只接受 .build 下的合成素材，返回前完成全部校验。"""
    project = Path(__file__).resolve().parent.parent
    assert (project / ".build") in case.parents and case.name.startswith("test-")
    assert tool.name.lower() == "djxl.exe" and tool.is_file()
    print("PASS release SHA-256 and identical ZIP entries", packages(project))
    for label in ("rgb", "rgba"):
        verify_jxl(case, tool, label)
    animation(case / "demo.gif", 2, 1800)
    animation(case / "guide.gif", 4, 1800)
    animation(project / "docs" / "px-snip" / "设计" / "取景灵猫.gif", 455, 60)


# 由调用者传入本轮的合成图目录和外部解码器，实际项目数据不参与验证。
if __name__ == "__main__":
    verify(Path(sys.argv[1]).resolve(), Path(sys.argv[2]).resolve())
