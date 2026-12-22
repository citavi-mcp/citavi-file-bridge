import importlib.util
from pathlib import Path
import tempfile
import unittest

spec=importlib.util.spec_from_file_location('layout_check',Path(__file__).resolve().parents[1]/'tools'/'pruefe_ablage.py')
layout=importlib.util.module_from_spec(spec)
spec.loader.exec_module(layout)

class LayoutTests(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory()
        self.root=Path(self.tmp.name).resolve()
        assert self.root.parent==Path(tempfile.gettempdir()).resolve()
        self.addCleanup(self.tmp.cleanup)
        for name in layout.ROOT_FILES:
            (self.root/name).write_text('Current document',encoding='utf-8')
    def file(self,name,text='fixture'):
        p=self.root/name;p.parent.mkdir(parents=True,exist_ok=True);p.write_text(text,encoding='utf-8');return p
    def codes(self,**kwargs):
        return [x['code'] for x in layout.check(self.root,**kwargs)['data']['issues']]
    def test_clean_daily_entries(self):
        self.file('Bruecke/Matrix/Main.cs');self.assertEqual(self.codes(),[])
        self.assertEqual(layout.check(self.root)['data']['maximumDailyDepth'],2)
    def test_legacy_root_rejected(self):
        self.file('MCP/old.py');self.assertIn('unexpected-root-directory',self.codes())
    def test_legacy_unpacked_archive_rejected(self):
        self.file('Archiv/Old/version/source.py');self.assertIn('unpacked-legacy-directory',self.codes())
    def test_archive_zip_is_flat_storage(self):
        self.file('Archiv/Altbestand.zip');self.assertEqual(self.codes(),[])
    def test_repository_internals_allowed(self):
        self.file('Quellen/repo/deep/technical/path/script.ps1');self.assertEqual(self.codes(),[])
    def test_protocol_files_not_daily_entries(self):
        self.file('Bruecke/Matrix/bridge-data/session/very/deep/diagnostic.cs');self.assertEqual(self.codes(),[])
    def test_deep_daily_entry_rejected(self):
        self.file('Bruecke/Matrix/Extra/script.ps1');self.assertIn('daily-entry-too-deep',self.codes())
    def test_version_directory_rejected(self):
        self.file('Bruecke/v9.3/Main.cs');self.assertIn('legacy-or-version-directory',self.codes())
    def test_long_bridge_root_rejected(self):
        (self.root/'Bruecke'/('x'*90)/'bridge-data').mkdir(parents=True)
        self.assertIn('bridge-path-too-long',self.codes())
    def test_missing_link_detected(self):
        (self.root/'START-HIER.md').write_text('[Missing](Bruecke/missing.cs)',encoding='utf-8')
        self.assertIn('broken-document-link',self.codes())
    def test_existing_link_and_web_link(self):
        self.file('Bruecke/Matrix/Main.cs')
        (self.root/'START-HIER.md').write_text('[File](Bruecke/Matrix/Main.cs) [Web](https://example.invalid/a)',encoding='utf-8')
        self.assertEqual(self.codes(),[])
    def test_keep_names_and_office_lock(self):
        self.file('ProtectedCopy/deep/file.pdf');self.file('Working.docx');self.file('~$Working.docx')
        self.assertEqual(self.codes(keep_directories=['ProtectedCopy'],keep_files=['Working.docx']),[])
    def test_keep_name_cannot_escape_root(self):
        with self.assertRaises(ValueError):layout.check(self.root,keep_directories=['../outside'])
    def test_missing_required_document(self):
        (self.root/'PLAN.md').unlink();self.assertIn('missing-root-document',self.codes())

if __name__=='__main__':unittest.main()
