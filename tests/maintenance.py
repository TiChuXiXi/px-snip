# 构建无内容的卸载测试专用数据库，验证卸载器对各分类的写入范围。
import re
import sqlite3
import subprocess
from pathlib import Path
from sys import argv


def check(root, helper):
    """在确认带隔离标记的随机目录下逐项执行清理，失败抛出断言，不访问工作区外的数据库。"""
    assert root.parent.name == ".build" and re.fullmatch("test-[0-9a-f]{32}", root.name)
    assert helper.name == "cleanup-test.exe" and helper.parent == root.parent
    folder = root / "data"
    assert (folder / "isolated.flag").is_file()
    archive = folder / "library.db"
    assert not archive.exists() or archive.read_text().strip() == "test archive"
    if archive.exists():
        archive.unlink()
    temporary = folder / ("import-" + "7" * 32 + ".db")
    unrelated = folder / "import-family.db"
    unrelated.write_text("family")
    # 四个独立复选框应支持所有排列，最后一组会移除整个合成数据库。
    for bits in range(16):
        mask = format(bits, "04b")
        temporary.write_text("partial")
        connection = sqlite3.connect(archive)
        try:
            for table in ("shot", "pack", "src", "pins", "stats", "savings", "badge_start"):
                connection.execute(f"CREATE TABLE IF NOT EXISTS {table}(thumb BLOB)")
                connection.execute(f"DELETE FROM {table}")
                connection.execute(f"INSERT INTO {table} VALUES(?)", (b"placeholder",))
            connection.commit()
        finally:
            connection.close()
        subprocess.run([str(helper), mask, str(folder)], check=True, timeout=25)
        assert temporary.exists() == (mask[3] == "0")
        assert unrelated.read_text() == "family"
        if mask == "1111":
            assert not archive.exists()
        else:
            connection = sqlite3.connect(archive)
            try:
                for table, part in (("shot", 0), ("pack", 0), ("src", 0), ("pins", 1), ("stats", 2), ("savings", 2)):
                    rows = connection.execute(f"SELECT * FROM {table}").fetchall()
                    assert len(rows) == int(mask[part] == "0"), (mask, table, rows)
                    if rows and table == "shot":
                        assert (rows[0][0] is None) == (mask[3] == "1")
                # 重置起点是统计的一部分，其他清理类型不能挪用这一选项。
                present = connection.execute("SELECT count(*) FROM sqlite_master WHERE type='table' AND name='badge_start'").fetchone()
                assert present == (int(mask[2] == "0"),), mask
                assert connection.execute("PRAGMA integrity_check").fetchone() == ("ok",)
            finally:
                connection.close()
        print("PASS isolated selection", mask)
    archive.write_text("test archive")


# 测试入口只接受脚本创建的临时目录和测试辅助程序。
if __name__ == "__main__":
    check(Path(argv[1]).resolve(), Path(argv[2]).resolve())
