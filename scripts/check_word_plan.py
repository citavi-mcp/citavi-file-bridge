"""Read-only counts/hash evidence against a provided snapshot, never the live database."""
import argparse
import hashlib
import json
from pathlib import Path
from plan_word_chapters import plan_chapters, safe_xml


def check(word, snapshot, profile):
    word, snapshot = Path(word), Path(snapshot)
    wb, sb = word.read_bytes(), snapshot.read_bytes()
    plan = plan_chapters(word, snapshot, profile)
    root = safe_xml(sb)
    cats = {n.get('id'): n.findtext('Name') or '' for n in root.findall('./Categories/Category')}
    parents = {}
    for row in root.findall('./CategoryCategories/OnetoN'):
        ids = (row.text or '').split(';')
        for child in ids[1:]:
            if child in parents and parents[child] != ids[0]:
                raise ValueError('Multiple category parents')
            parents[child] = ids[0]

    def chain(cid):
        result = []
        while cid in cats:
            if cid in result:
                raise ValueError('Category cycle')
            result.append(cid)
            cid = parents.get(cid)
        return list(reversed(result))

    chains = {cid: chain(cid) for cid in cats}
    wanted = {tuple(p) for p in plan['categories']}
    planned_links = {(a['id'], tuple(p)) for a in plan['assignments'] for p in a['paths']}
    matches = []
    for rid in cats:
        if parents.get(rid) in cats:
            continue
        paths = {cid: tuple(cats[c] for c in ids[1:]) for cid, ids in chains.items()
                 if len(ids) > 1 and ids[0] == rid}
        if set(paths.values()) != wanted or len(paths) != len(wanted):
            continue
        existing = set()
        for row in root.findall('./ReferenceCategories/OnetoN'):
            ids = (row.text or '').split(';')
            existing.update((ids[0], paths[c]) for c in ids[1:] if c in paths)
        matches.append((len(paths), len(existing), existing == planned_links))
    if word.read_bytes() != wb or snapshot.read_bytes() != sb:
        raise ValueError('Input changed during read-only analysis')
    exact = len(matches) == 1 and matches[0][2]
    return {'comparison_basis': 'provided-snapshot-not-current-database',
            'word_sha256': hashlib.sha256(wb).hexdigest(), 'snapshot_sha256': hashlib.sha256(sb).hexdigest(),
            'citations': plan['citations'], 'matched_sources': plan['matched_sources'],
            'planned_categories': len(wanted), 'planned_links': len(planned_links),
            'issues': len(plan['issues']), 'unresolved': len(plan['unresolved']),
            'matching_category_roots': len(matches), 'category_paths_and_links_identical': exact,
            'ready_for_review': plan['ready_for_review'], 'inputs_unchanged': True, 'read_only': True}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ('word', 'snapshot', 'profile', 'output'):
        parser.add_argument('--'+name, required=True, type=Path)
    args = parser.parse_args()
    result = check(args.word, args.snapshot, json.loads(args.profile.read_text(encoding='utf-8-sig')))
    args.output.parent.mkdir(parents=True, exist_ok=True)
    with args.output.open('x', encoding='utf-8') as stream:
        json.dump(result, stream, ensure_ascii=False, indent=2)
    print(json.dumps(result))


if __name__ == '__main__':
    main()
