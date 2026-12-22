import copy
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest
import uuid
import xml.etree.ElementTree as ET

tool = Path(__file__).resolve().parents[1] / 'scripts' / 'compare_restore.py'
if not tool.is_file():
    tool = Path(__file__).with_name('compare_restore.py')
spec = importlib.util.spec_from_file_location('restore_compare_test_target', tool)
restore = importlib.util.module_from_spec(spec)
spec.loader.exec_module(restore)


def ident(n):
    return str(uuid.UUID(int=n))


def fixture(offset=0):
    root = ET.Element('CitaviExchangeData', ConnectionIdentifier='synthetic-' + str(offset))
    for s in ('ProjectSettings', 'ProjectUserSettings', *restore.ENTITIES, *restore.RELATIONS):
        ET.SubElement(root, s)
    def entity(section, i, attrs):
        node = ET.SubElement(root.find(section), restore.ENTITIES[section], id=ident(offset+i))
        for k, v in attrs.items():
            ET.SubElement(node, k).text = v
        return node
    for i, title in ((1, 'Edited book'), (2, 'Contribution')):
        entity('References', i, {'Title': title, 'Year': '2026', 'Notes': 'Must survive',
               'StaticIDs': json.dumps([ident(100+i)]), 'CreatedBy': 'migration-' + str(offset),
               'CreatedOn': '2026-01-01', 'ReferenceType': 'BookEdited' if i == 1 else 'Contribution'})
    for i in (3, 4):
        entity('Persons', i, {'UniqueFullName': 'person-' + str(i), 'FirstName': 'Test', 'LastName': str(i), 'Sex': '0'})
    for i in (5, 6):
        entity('Categories', i, {'Name': 'Same category name', 'StaticIDs': json.dumps([ident(100+i)])})
    entity('Locations', 7, {'ReferenceID': ident(offset+2), 'Notes': 'PDF', 'LocationType': '0',
                           'PreviewBehaviour': '0', 'Address': json.dumps({'UriString': ident(offset+7)})})
    def relation(s, values):
        ET.SubElement(root.find(s), 'OnetoN').text = ';'.join(ident(offset+i) if i else restore.ZERO for i in values)
    relation('ReferenceAuthors', [2, 3, 4])
    relation('ReferenceCategories', [2, 5])
    relation('CategoryCategories', [0, 5, 6])
    relation('ReferenceReferences', [1, 2])
    return root


class RestoreComparisonTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.a, self.b = fixture(), fixture(1000)

    def run_compare(self):
        paths = []
        for name, data in (('before.xml', self.a), ('after.xml', self.b)):
            p = Path(self.temp.name) / name
            ET.ElementTree(data).write(p, encoding='utf-8')
            paths.append(p)
        before = [p.read_bytes() for p in paths]
        result = restore.compare(*paths)
        self.assertEqual(before, [p.read_bytes() for p in paths])
        return result

    def test_new_ids_and_same_named_categories_map_without_title_matching(self):
        r = self.run_compare()
        self.assertTrue(r['control']['semanticMetadataEqual'])
        self.assertEqual(r['data']['counts']['References']['sameIds'], 0)
        self.assertEqual(r['data']['idMaps']['References'][ident(1)], ident(1001))
        self.assertFalse(r['control']['restorationVerified'])
        self.assertFalse(r['control']['remoteVerified'])
        self.assertFalse(r['control']['pdfContentVerified'])

    def test_same_title_does_not_conceal_changed_year(self):
        self.b.find('References/Reference/Year').text = '2025'
        r = self.run_compare()
        self.assertFalse(r['control']['semanticMetadataEqual'])
        self.assertEqual(r['data']['fieldDifferences'][0]['field'], 'Year')

    def test_changed_notes_and_unexpected_field_are_detected(self):
        self.b.find('References/Reference/Notes').text = 'lost note'
        ET.SubElement(self.b.find('References/Reference'), 'NewField').text = 'unreviewed'
        r = self.run_compare()
        self.assertEqual({x['field'] for x in r['data']['fieldDifferences']}, {'Notes', 'NewField'})

    def test_created_on_is_not_ignored_as_migration_noise(self):
        self.b.find('References/Reference/CreatedOn').text = '2020-01-01'
        self.assertFalse(self.run_compare()['control']['semanticMetadataEqual'])

    def test_person_profile_is_fully_compared_after_unique_identity(self):
        self.b.find('Persons/Person/Sex').text = '1'
        self.assertFalse(self.run_compare()['control']['semanticMetadataEqual'])

    def test_duplicate_person_composite_is_rejected(self):
        nodes = list(self.b.find('Persons'))
        for field in ('UniqueFullName', 'FirstName', 'LastName'):
            nodes[1].find(field).text = nodes[0].find(field).text
        with self.assertRaises(restore.UnsafeMapping):
            self.run_compare()

    def test_duplicate_static_identity_is_rejected(self):
        nodes = list(self.b.find('References'))
        nodes[1].find('StaticIDs').text = nodes[0].find('StaticIDs').text
        with self.assertRaises(restore.UnsafeMapping):
            self.run_compare()

    def test_title_only_fallback_is_not_allowed(self):
        self.b.find('References/Reference').remove(self.b.find('References/Reference/StaticIDs'))
        with self.assertRaises(restore.UnsafeMapping):
            self.run_compare()

    def test_changed_parent_relationship_is_detected(self):
        self.b.find('ReferenceReferences/OnetoN').text = ident(1002)+';'+ident(1001)
        self.assertFalse(self.run_compare()['control']['semanticMetadataEqual'])

    def test_author_order_is_preserved(self):
        self.b.find('ReferenceAuthors/OnetoN').text = ';'.join(ident(x) for x in (1002, 1004, 1003))
        self.assertFalse(self.run_compare()['control']['semanticMetadataEqual'])

    def test_changed_author_role_is_detected(self):
        old = self.b.find('ReferenceAuthors/OnetoN')
        self.b.find('ReferenceAuthors').remove(old)
        self.b.find('ReferenceEditors').append(old)
        self.assertFalse(self.run_compare()['control']['semanticMetadataEqual'])

    def test_relationship_row_order_can_change(self):
        for tree, offset in ((self.a, 0), (self.b, 1000)):
            row = ET.SubElement(tree.find('ReferenceCategories'), 'OnetoN')
            row.text = ident(offset+1)+';'+ident(offset+6)
        section = self.b.find('ReferenceCategories')
        section[:] = list(reversed(section))
        self.assertTrue(self.run_compare()['control']['semanticMetadataEqual'])

    def test_dangling_relationship_is_rejected(self):
        self.b.find('ReferenceCategories/OnetoN').text = ident(1002)+';'+ident(9999)
        with self.assertRaises(restore.UnsafeMapping):
            self.run_compare()

    def test_missing_category_or_pdf_is_rejected(self):
        for section in ('Categories', 'Locations'):
            with self.subTest(section=section):
                self.b = fixture(1000)
                node = self.b.find(section)
                node.remove(node[0])
                with self.assertRaises(restore.UnsafeMapping):
                    self.run_compare()

    def test_wrong_pdf_owner_cannot_match_by_notes(self):
        self.b.find('Locations/Location/ReferenceID').text = ident(1001)
        with self.assertRaises(restore.UnsafeMapping):
            self.run_compare()

    def test_ambiguous_pdf_attachment_mapping_is_rejected(self):
        duplicate = copy.deepcopy(self.b.find('Locations/Location'))
        duplicate.set('id', ident(1008))
        self.b.find('Locations').append(duplicate)
        with self.assertRaises(restore.UnsafeMapping):
            self.run_compare()

    def test_unsupported_section_is_not_silently_ignored(self):
        ET.SubElement(self.b, 'NewSDKRelation')
        with self.assertRaises(restore.UnsafeMapping):
            self.run_compare()

    def test_duplicate_entity_id_is_rejected(self):
        self.b.find('Persons').append(copy.deepcopy(self.b.find('Persons/Person')))
        with self.assertRaises(restore.UnsafeMapping):
            self.run_compare()

    def test_dtd_is_rejected_in_utf8_and_utf16(self):
        for encoding in ('utf-8', 'utf-16'):
            with self.subTest(encoding=encoding):
                p = Path(self.temp.name) / 'dtd.xml'
                p.write_bytes(('<?xml version="1.0" encoding="'+encoding+'"?><!DOCTYPE x [<!ENTITY x "bad">]><CitaviExchangeData/>').encode(encoding))
                with self.assertRaises(restore.UnsafeMapping):
                    restore.read_snapshot(p)

    def test_empty_snapshots_never_imply_success(self):
        self.a = ET.Element('CitaviExchangeData')
        self.b = ET.Element('CitaviExchangeData')
        with self.assertRaises(restore.UnsafeMapping):
            self.run_compare()

    def test_missing_required_section_is_rejected(self):
        self.b.remove(self.b.find('ReferenceCategories'))
        with self.assertRaises(restore.UnsafeMapping):
            self.run_compare()

    def test_unexpected_structure_attributes_are_rejected(self):
        for path in ('.', 'References', 'References/Reference', 'Locations/Location/ReferenceID'):
            with self.subTest(path=path):
                self.b = fixture(1000)
                self.b.find(path).set('unreviewed', 'value')
                with self.assertRaises(restore.UnsafeMapping):
                    self.run_compare()

    def test_nested_reference_id_is_rejected(self):
        ET.SubElement(self.b.find('Locations/Location/ReferenceID'), 'extra').text = 'unreviewed'
        with self.assertRaises(restore.UnsafeMapping):
            self.run_compare()

    def test_sdk_version_change_is_not_silently_ignored(self):
        self.a.set('Version', '7.0')
        self.b.set('Version', '8.0')
        self.assertFalse(self.run_compare()['control']['semanticMetadataEqual'])


if __name__ == '__main__':
    unittest.main()
