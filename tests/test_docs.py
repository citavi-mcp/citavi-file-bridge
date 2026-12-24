import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


class LocalWritesIsExperimental(unittest.TestCase):
    def test_entry_pages_mark_the_mode(self):
        for name in ("README.md", ".github/README.md"):
            with self.subTest(document=name):
                lines = [line for line in (ROOT / name).read_text(encoding="utf-8").splitlines() if "LocalWrites" in line]
                self.assertTrue(lines)
                for line in lines:
                    self.assertIn("experimentell", line.casefold())


if __name__ == "__main__":
    unittest.main()
