# 对本机测试生成的教程做离线读取验证。只读传入的测试目录，不访问网络或用户文档。
from base64 import b64decode
from html.parser import HTMLParser
from io import BytesIO
from pathlib import Path
from sys import argv
import re
import pymupdf as fitz
from docx import Document
from PIL import Image


class Guide(HTMLParser):
    """提取 HTML 中的图片与目录链接，仅保留解析出的属性值。"""

    def __init__(self):
        """初始化当前文档的列表，不读取任何外部数据。"""
        super().__init__()
        self.images, self.targets, self.links = [], set(), set()

    def handle_starttag(self, tag, attrs):
        """读取一个起始标签及属性列表，累积本地目标和源图，不产生新文件。"""
        data = dict(attrs)
        if "id" in data:
            self.targets.add(data["id"])
        if tag == "a":
            assert data["href"].startswith("#")
            self.links.add(data["href"][1:])
        if tag == "img":
            self.images.append(data["src"])


def png(data):
    """从传入的字节读取完整图片。成功返回解码尺寸，损坏或空白会抛出异常。"""
    with Image.open(BytesIO(data)) as image:
        image.load()
        assert image.format == "PNG" and image.width > 100 and image.height > 100
        assert image.convert("RGB").getextrema()[0][1] - image.convert("RGB").getextrema()[0][0] > 30
        return image.size


def inline(uri):
    """检查自包含图片 URI，严格读取 Base64 后返回图片大小。"""
    assert uri.startswith("data:image/png;base64,")
    return png(b64decode(uri.split(",", 1)[1], validate=True))


def verify(root):
    """在指定目录读取四种输出，验证目录、图像、文字，向标准输出报告数量。"""
    with fitz.open(root / "guide.pdf") as pdf:
        assert len(pdf) == 3 and len(pdf.get_toc()) == 9
        for page in pdf:
            assert page.get_images()
            raster = page.get_pixmap(matrix=fitz.Matrix(0.5, 0.5))
            assert max(raster.samples) - min(raster.samples) > 80
        print("PASS PDF rendered 3 pages with 9 outline links")
    doc = Document(root / "guide.docx")
    assert len(doc.inline_shapes) == 3
    images = [png(rel.target_part.blob) for rel in doc.part.rels.values() if rel.reltype.endswith("/image")]
    assert len(images) == 3 and "6." in "\n".join(p.text for p in doc.paragraphs)
    print("PASS DOCX read 3 inline images and last label", images)
    page = Guide()
    page.feed((root / "guide.html").read_text("utf-8"))
    assert page.links <= page.targets and len(page.links) == 10
    assert [inline(s) for s in page.images] == images
    print("PASS HTML local links and 3 embedded PNGs")
    md = (root / "guide.md").read_text("utf-8")
    urls = re.findall(r"!\[.*?\]\((data:image/png;base64,[^)]+)\)", md)
    assert [inline(s) for s in urls] == images and md.count("](#s") == 6 and md.count("](#p") == 3
    print("PASS Markdown 3 embedded PNGs and 9 internal links")


# 命令行必须显式传入一次测试的输出目录，避免误读当前文档目录。
if __name__ == "__main__":
    verify(Path(argv[1]))
