"""Optional PDF fixture checks; no Citavi or network access."""
import importlib.util
import io
from pathlib import Path
import unittest

from pypdf import PdfReader

SPEC = importlib.util.spec_from_file_location(
    'c5_pdf_fixture', Path(__file__).resolve().parents[2] / 'scripts' / 'make_pdf_preservation_fixture.py')
fixture = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(fixture)


class C5MarkerTests(unittest.TestCase):
    def test_default_stays_deterministic(self):
        self.assertEqual(fixture.build_bytes(), fixture.build_bytes())

    def test_marker_is_deterministic_and_distinguishes_uploads(self):
        self.assertEqual(fixture.build_bytes('C5_one'), fixture.build_bytes('C5_one'))
        self.assertNotEqual(fixture.build_bytes('C5_one'), fixture.build_bytes('C5_two'))
        self.assertNotEqual(fixture.build_bytes(), fixture.build_bytes('C5_one'))

    def test_marker_visible_on_both_pages_and_in_canonical_field(self):
        marker = 'C5_' + '1' * 32
        reader = PdfReader(io.BytesIO(fixture.build_bytes(marker)))
        self.assertEqual(len(reader.pages), 2)
        for page in reader.pages:
            self.assertIn(marker, page.extract_text())
        fields = reader.get_fields()
        self.assertEqual(fields['review_note']['/V'], 'C5 ' + marker)
        self.assertEqual(fields['review_checked']['/V'], '/Yes')

    def test_interactive_features_and_appearances_remain(self):
        reader = PdfReader(io.BytesIO(fixture.build_bytes('C5_features')))
        kinds = []
        widgets = []
        for page in reader.pages:
            for raw in page.get('/Annots', []):
                annotation = raw.get_object()
                kinds.append(str(annotation['/Subtype']))
                if annotation['/Subtype'] == '/Widget':
                    widgets.append(annotation)
                    self.assertTrue(annotation['/AP']['/N'])
        self.assertEqual(kinds.count('/Highlight'), 1)
        self.assertEqual(kinds.count('/Text'), 1)
        self.assertEqual(len(widgets), 2)
        self.assertTrue(reader.outline)

    def test_invalid_markers_rejected_before_pdf_creation(self):
        for marker in ('', 'x' * 41, 'line\nbreak', '../path', 'quote"', 'ümlaut'):
            with self.subTest(marker=marker), self.assertRaises(ValueError):
                fixture.build_bytes(marker)


if __name__ == '__main__':
    unittest.main()
