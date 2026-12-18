# 独立的无损分块实验，全部图片确定性合成，不读取用户截图。生产数据库不依赖此脚本。
import ctypes as c
import hashlib
import io
import json
import random
import sys
import time
from collections import Counter
from pathlib import Path
from PIL import Image, ImageDraw

zstd = c.CDLL("C:/msys64/mingw64/bin/libzstd.dll")
zstd.ZSTD_compress.argtypes = [c.c_void_p, c.c_size_t, c.c_void_p, c.c_size_t, c.c_int]
zstd.ZSTD_decompress.argtypes = [c.c_void_p, c.c_size_t, c.c_void_p, c.c_size_t]
zstd.ZSTD_compress.restype = zstd.ZSTD_decompress.restype = c.c_size_t
out = c.create_string_buffer(262144)
W, H = 320, 180


def sample(i):
    """根据序号生成 RGB 图，返回完整像素图像。每 50 张更换基础场景，不读外部文件。"""
    group, variant = divmod(i, 50)
    rng = random.Random(18226 + group)
    if group % 10 == 9:
        # 独立噪声模拟缺乏重复纹理的极端样本，不将其当作真实照片。
        return Image.frombytes("RGB", (W, H), random.Random(i).randbytes(W * H * 3))
    base = Image.new("RGB", (W, H), ("#181b28", "#edf2ff", "#fbf9f4")[group % 3])
    draw = ImageDraw.Draw(base)
    for y in range(8, H, 13):
        for x in range(8, W, 76):
            draw.rectangle((x, y, x + rng.randrange(12, 70), y + 4), fill=rng.randrange(16777216))
    if variant >= 10:
        x, y = variant * 29 % 281, variant * 37 % 145
        draw.ellipse((x, y, x + 29, y + 27), fill="#7d4ce6")
    if variant > 39:
        base = base.transform((W, H), Image.Transform.AFFINE, (1, 0, [1, 5, 16][i % 3], 0, 1, 0))
    return base


def encode(raw):
    """将块用 Zstd 压缩并返回独立字节，固定复用单一工作缓冲。"""
    length = zstd.ZSTD_compress(out, len(out), raw, len(raw), 4)
    assert length <= len(out)
    return out[:length]


def decode(data, n):
    """将压缩块还原到工作缓冲，检查准确字节数后返回副本。"""
    assert zstd.ZSTD_decompress(out, len(out), data, len(data)) == n
    return out[:n]


def experiment(total, side):
    """模拟一种边长的内容寻址存储，输出压缩、延迟、恢复和引用回收报告。"""
    store, manifests, refs = {}, [], Counter()
    for i in range(total):
        image = sample(i)
        keys = []
        for y in range(0, H, side):
            for x in range(0, W, side):
                tile = image.crop((x, y, min(x + side, W), min(y + side, H)))
                raw = tile.tobytes()
                digest = hashlib.sha256(raw).digest()
                if digest not in store:
                    store[digest] = encode(raw)
                else:
                    assert decode(store[digest], len(raw)) == raw
                keys.append((digest, x, y, *tile.size))
                refs[digest] += 1
        manifests.append(keys)

    def read(i):
        """对第 i 幅按清单还原，回读并逐字节比对；不更改清单。"""
        image = Image.new("RGB", (W, H))
        for digest, x, y, w, h in manifests[i]:
            tile = decode(store[digest], w * h * 3)
            image.paste(Image.frombytes("RGB", (w, h), tile), (x, y))
        return image.tobytes()

    def size():
        """返回编码长度与清单估算开销，不等同文件系统已分配空间。"""
        return sum(map(len, store.values())) + sum(refs.values()) * 40 + len(store) * 48

    before = size()
    times = []
    for i in random.Random(831).sample(range(total), 200):
        tick = time.perf_counter()
        read(i)
        times.append((time.perf_counter() - tick) * 1000)
    for i in range(total):
        assert read(i) == sample(i).tobytes()
    for i in range(1, total, 2):
        for key, *_ in manifests[i]:
            refs[key] -= 1
            if not refs[key]:
                del store[key]
    for i in range(0, total, 2):
        assert read(i) == sample(i).tobytes()
    return dict(count=total, tile=side, bytes_estimate=before, after_deleting_half=size(),
                reads=total * 3 // 2, random_ms_p95=round(sorted(times)[189], 4))


def baseline(total):
    """按整图去重，比较 PNG 和 WebP 编码的总长度，不产生临时图片。"""
    sizes = {"PNG": 0, "WEBP": 0}
    seen = set()
    for i in range(total):
        b = sample(i)
        digest = hashlib.sha256(b.tobytes()).digest()
        if digest in seen:
            continue
        seen.add(digest)
        for fmt in sizes:
            stream = io.BytesIO()
            b.save(stream, format=fmt, lossless=True, method=0, compress_level=3)
            sizes[fmt] += stream.tell()
            assert Image.open(stream).convert("RGB").tobytes() == b.tobytes()
    return dict(count=total, unique=len(seen), whole=sizes)


if __name__ == "__main__":
    # 逐轮追加结果，独立进程退出后不保留任何样本的像素。
    with Path(sys.argv[1]).open("w", encoding="utf8") as report:
        for count in (1000, 10000):
            for block in (64, 128, 256, None):
                result = experiment(count, block) if block else baseline(count)
                print(json.dumps(result), file=report, flush=True)
