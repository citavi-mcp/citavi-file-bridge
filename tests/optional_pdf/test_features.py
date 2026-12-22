import importlib.util
import io
from pathlib import Path
import sys
import unittest

from pypdf import PdfReader, PdfWriter
from pypdf.generic import ArrayObject, NameObject, TextStringObject

HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location('inspect_features', HERE.parents[1]/'scripts'/'inspect_pdf_features.py')
feature = importlib.util.module_from_spec(spec)
spec.loader.exec_module(feature)


class PreservationTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        fixture_spec = importlib.util.spec_from_file_location('make_fixture', HERE.parents[1]/'scripts'/'make_pdf_preservation_fixture.py')
        fixture = importlib.util.module_from_spec(fixture_spec)
        fixture_spec.loader.exec_module(fixture)
        cls.raw = fixture.build_bytes()

    def mutated(self, operation):
        writer = PdfWriter()
        writer.clone_document_from_reader(PdfReader(io.BytesIO(self.raw)))
        operation(writer)
        out = io.BytesIO()
        writer.write(out)
        return out.getvalue()

    def changed_or_rejected(self, raw):
        try:
            result = feature.compare_bytes(self.raw, raw)
        except ValueError:
            return
        self.assertFalse(result['featuresEqual'])

    def test_fixture_has_required_features_and_canonical_values(self):
        s = feature.signature_bytes(self.raw)
        self.assertEqual(len(s['pages']), 2)
        self.assertEqual({a['/Subtype'] for a in s['annotations']}, {'/Text', '/Highlight'})
        self.assertEqual(s['fields']['review_note']['/V'], 'Synthetic note 2026')
        self.assertEqual(s['fields']['review_checked']['/V'], '/Yes')
        self.assertTrue(all(w['appearancePresent'] for w in s['widgets']))
        self.assertEqual([(o['depth'], o['page']) for o in s['outlines']], [(0, 0), (1, 1), (0, 0)])
        self.assertTrue(feature.compare_bytes(self.raw, self.raw)['featuresEqual'])

    def test_lost_annotation_detected(self):
        def change(w):
            w.pages[0][NameObject('/Annots')] = ArrayObject([a for a in w.pages[0]['/Annots']
                if a.get_object().get('/Subtype') != '/Text'])
        self.changed_or_rejected(self.mutated(change))

    def test_lost_widget_detected_even_if_field_tree_survives(self):
        def change(w):
            w.pages[1][NameObject('/Annots')] = ArrayObject([])
        self.changed_or_rejected(self.mutated(change))

    def test_lost_canonical_tree_detected_even_if_widget_survives(self):
        def change(w):
            w.root_object.pop(NameObject('/AcroForm'))
        self.changed_or_rejected(self.mutated(change))

    def test_changed_field_value_detected(self):
        def change(w):
            w.update_page_form_field_values(None, {'review_note': 'Unexpected'}, auto_regenerate=False)
        self.changed_or_rejected(self.mutated(change))

    def test_missing_bookmark_detected(self):
        def change(w):
            w.root_object.pop(NameObject('/Outlines'))
        self.changed_or_rejected(self.mutated(change))

    def test_wrong_bookmark_target_detected(self):
        def change(w):
            w.root_object.pop(NameObject('/Outlines'))
            root = w.add_outline_item('Test start', 0)
            w.add_outline_item('Form and checkbox', 0, parent=root)
            w.add_outline_item('Return to note', 0)
        self.changed_or_rejected(self.mutated(change))

    def test_missing_appearance_detected(self):
        def change(w):
            for a in w.pages[1]['/Annots']:
                a.get_object().pop(NameObject('/AP'), None)
        self.changed_or_rejected(self.mutated(change))



class TimeoutFixtureTests(unittest.TestCase):
    def test_bounded_reproducible_fixture_has_only_synthetic_page_content(self):
        spec = importlib.util.spec_from_file_location('timeout_fixture', HERE.parents[1]/'scripts'/'make_timeout_fixture.py')
        fixture = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(fixture)
        raw = fixture.build_bytes()
        self.assertGreaterEqual(len(raw), 1048576)
        self.assertLessEqual(len(raw), 2097152)
        self.assertLessEqual(len(raw), fixture.MAX_BYTES)
        self.assertEqual(raw, fixture.build_bytes())
        reader = PdfReader(io.BytesIO(raw), strict=True)
        self.assertEqual(len(reader.pages), 1)
        self.assertFalse(reader.get_fields())
        self.assertFalse(reader.outline)
        self.assertFalse(reader.pages[0].get('/Annots'))
        self.assertIn('Synthetic Citavi client-timeout fixture', reader.pages[0].extract_text())

if __name__ == '__main__':
    unittest.main(verbosity=2)
