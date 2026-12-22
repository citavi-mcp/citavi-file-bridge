"""Read-only semantic PDF-feature signature and before/after comparison."""
import argparse
import hashlib
import io
import json
from pathlib import Path

from pypdf import PdfReader


def plain(value):
    if value is None:
        return None
    if isinstance(value, (list, tuple)):
        return [plain(v) for v in value]
    if isinstance(value, bool):
        return value
    if isinstance(value, (int, float)):
        return float(value)
    return str(value)


def inherited(widget, key):
    visited = set()
    current = widget
    while current is not None:
        current = current.get_object()
        identity = id(current)
        if identity in visited:
            raise ValueError('Cyclic field parent')
        visited.add(identity)
        if key in current:
            return current[key]
        current = current.get('/Parent')
    return None


def field_name(widget):
    names = []
    visited = set()
    current = widget
    while current is not None:
        current = current.get_object()
        if id(current) in visited:
            raise ValueError('Cyclic field name')
        visited.add(id(current))
        if '/T' in current:
            names.insert(0, str(current['/T']))
        current = current.get('/Parent')
    return '.'.join(names)


def signature_bytes(raw):
    reader = PdfReader(io.BytesIO(raw), strict=True)
    if reader.is_encrypted:
        raise ValueError('Encrypted fixture is unsupported')
    fields = reader.get_fields() or {}
    canonical = {str(name): {k: plain(value.get(k)) for k in ('/FT', '/V', '/DV', '/Ff')}
                 for name, value in fields.items()}
    pages, annotations, widgets = [], [], []
    for page_index, page in enumerate(reader.pages):
        pages.append({'text': page.extract_text(), 'mediaBox': plain(list(page.mediabox)),
                      'cropBox': plain(list(page.cropbox)), 'rotation': page.rotation})
        for indirect in page.get('/Annots', []):
            annotation = indirect.get_object()
            if annotation.get('/Subtype') != '/Widget':
                annotations.append({'page': page_index, **{k: plain(annotation.get(k)) for k in
                    ('/Subtype', '/Contents', '/T', '/Rect', '/QuadPoints', '/F', '/C', '/Name', '/Open')}})
                continue
            name = field_name(annotation)
            if not name or name not in canonical:
                raise ValueError('Widget absent from canonical field tree')
            value = plain(inherited(annotation, '/V'))
            flags = plain(inherited(annotation, '/Ff'))
            field_type = plain(inherited(annotation, '/FT'))
            if any((value != canonical[name]['/V'], flags != canonical[name]['/Ff'],
                    field_type != canonical[name]['/FT'])):
                raise ValueError('Canonical field and widget disagree')
            appearance = annotation.get('/AP')
            normal = appearance.get_object().get('/N') if appearance else None
            normal = normal.get_object() if normal is not None else None
            state = plain(annotation.get('/AS'))
            if hasattr(normal, 'get_data'):
                appearance_ok = bool(normal.get_data())
                states = []
            elif normal is not None:
                states = sorted(str(k) for k in normal)
                selected = normal.get(state)
                appearance_ok = selected is not None and bool(selected.get_object().get_data())
            else:
                states, appearance_ok = [], False
            if not appearance_ok:
                raise ValueError('Missing or empty selected widget appearance')
            widgets.append({'page': page_index, 'name': name, 'value': value, 'flags': flags,
                            'type': field_type, 'rect': plain(annotation.get('/Rect')),
                            'annotationFlags': plain(annotation.get('/F')), 'state': state,
                            'appearanceStates': states, 'appearancePresent': appearance_ok})
    represented = {w['name'] for w in widgets}
    if represented != set(canonical):
        raise ValueError('Canonical field has no page widget')
    outlines = []

    def visit(items, depth=0):
        for item in items:
            if isinstance(item, list):
                visit(item, depth + 1)
            else:
                outlines.append({'depth': depth, 'title': str(item.title),
                                 'page': reader.get_destination_page_number(item),
                                 'fit': str(item.get('/Type'))})
    visit(reader.outline)
    return {'pages': pages, 'annotations': sorted(annotations, key=lambda x: json.dumps(x, sort_keys=True)),
            'fields': canonical, 'widgets': sorted(widgets, key=lambda x: (x['page'], x['name'])),
            'outlines': outlines}


def compare_bytes(before, after):
    a, b = signature_bytes(before), signature_bytes(after)
    return {'bytesEqual': hashlib.sha256(before).digest() == hashlib.sha256(after).digest(),
            'featuresEqual': a == b,
            'changedComponents': [key for key in a if a[key] != b[key]],
            'before': a, 'after': b,
            'remoteVerified': False, 'visualAndFunctionalVerificationPerformed': False}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('before', type=Path)
    parser.add_argument('after', type=Path, nargs='?')
    args = parser.parse_args()
    a = args.before.read_bytes()
    result = compare_bytes(a, args.after.read_bytes()) if args.after else {
        'sha256': hashlib.sha256(a).hexdigest(), 'signature': signature_bytes(a)}
    print(json.dumps(result, ensure_ascii=False, indent=2))


if __name__ == '__main__':
    main()
