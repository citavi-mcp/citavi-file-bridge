"""Read-only check of daily entry paths and current documentation links."""
import argparse
import json
import os
import re
from pathlib import Path
from urllib.parse import unquote

ROOT_DIRS = {'Archiv', 'Bruecke', 'Claude-App', 'Nachweise', 'Quellen', 'Sicherungen', 'Verbindung-Testprojekt'}
ROOT_FILES = {'START-HIER.md', 'PLAN.md', 'FORTSCHRITT.md'}
TECHNICAL = {'bridge-data', 'fixture', 'importtest-daten', 'server-test-daten', 'imports', 'citavi attachments', 'technik', 'cache'}
DOCUMENTS = ['START-HIER.md', 'PLAN.md', 'FORTSCHRITT.md', 'Bruecke/ANLEITUNG.md',
             'Claude-App/ANLEITUNG.md', 'Claude-App/ABNAHME.md', 'Nachweise/ZIEL-1.md',
             'Nachweise/ZIEL-2.md', 'Nachweise/ABNAHME-APP.md', 'Nachweise/TORE-ORIGINAL.md']

def simple_name(value):
    if not value or value in {'.', '..'} or '/' in value or '\\' in value or ':' in value:
        raise ValueError('Keep names must be single root entry names')
    return value

def check(root, keep_directories=(), keep_files=()):
    root = Path(root).resolve()
    if not root.is_dir():
        raise ValueError('Root directory does not exist')
    allowed_dirs = ROOT_DIRS | {simple_name(x) for x in keep_directories}
    allowed_files = ROOT_FILES | {simple_name(x) for x in keep_files}
    issues, bridges, entries = [], [], []
    def issue(code, path):
        issues.append({'code':code, 'path':str(path)})
    for entry in root.iterdir():
        if entry.name.startswith('~$'):
            continue  # transient Office lock file; never touch it
        if entry.is_symlink() or entry.is_junction():
            issue('unexpected-reparse-entry', entry.name)
        elif entry.is_dir() and entry.name not in allowed_dirs:
            issue('unexpected-root-directory', entry.name)
        elif entry.is_file() and entry.name not in allowed_files:
            issue('unexpected-root-file', entry.name)
    for name in ROOT_FILES:
        if not (root/name).is_file():
            issue('missing-root-document', name)
    archive = root/'Archiv'
    if archive.is_dir():
        for entry in archive.iterdir():
            if entry.is_dir():
                issue('unpacked-legacy-directory', entry.relative_to(root))
    bridge = root/'Bruecke'
    if bridge.is_dir():
        for parent, directories, files in os.walk(bridge, followlinks=False):
            parent = Path(parent)
            relative = parent.relative_to(root)
            for name in list(directories):
                child=parent/name
                if child.is_symlink() or child.is_junction():
                    issue('unexpected-reparse-directory', child.relative_to(root))
                    directories.remove(name)
            if len(relative.parts) >= 3 and relative.parts[2].casefold() in TECHNICAL:
                directories[:] = []
                continue
            if parent.name == 'Pruefungen' or re.search(r'(?i)^v\d|version[-_ ]?\d|[-_]\d+\.\d+', parent.name):
                issue('legacy-or-version-directory', relative)
            data = parent/'bridge-data'
            if data.is_dir():
                bridges.append({'path':str(data), 'length':len(str(data))})
                if len(str(data)) > 130:
                    issue('bridge-path-too-long', data.relative_to(root))
            for name in files:
                if name.startswith('~$'):
                    continue
                path=parent/name
                if path.suffix.casefold() in {'.cs','.ps1','.cmd','.docx','.ctv6','.ctv6archive','.md'}:
                    depth=len(path.relative_to(root).parts)-1
                    entries.append({'path':str(path.relative_to(root)), 'depth':depth})
                    if depth > 2:
                        issue('daily-entry-too-deep', path.relative_to(root))
    for name in DOCUMENTS:
        document = root/name
        if not document.is_file():
            continue
        text=document.read_text(encoding='utf-8-sig')
        for match in re.finditer(r'(?<!!)\[[^\]]+\]\(([^)]+)\)', text):
            target=match[1].strip().strip('<>')
            if target.startswith('#') or re.match(r'^[a-z][a-z0-9+.-]*:',target,re.I):
                continue
            target=unquote(target.split('#',1)[0])
            if not target:
                continue
            destination=(document.parent/target.replace('\\','/')).resolve()
            if not destination.is_relative_to(root):
                issue('document-link-outside-root', name+' -> '+target)
            elif not destination.exists():
                issue('broken-document-link', name+' -> '+target)
    return {'control':{'clean':not issues, 'readOnly':True},
            'data':{'root':str(root), 'issues':issues, 'dailyEntryCount':len(entries),
                    'maximumDailyDepth':max((x['depth'] for x in entries),default=0),
                    'bridgePaths':bridges,
                    'scope':'Daily entries and allowed current documents; repository internals, protected roots and protocol/data trees are not flattened.'}}

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--root',required=True,type=Path)
    parser.add_argument('--keep-directory',action='append',default=[])
    parser.add_argument('--keep-file',action='append',default=[])
    args=parser.parse_args()
    result=check(args.root,args.keep_directory,args.keep_file)
    print(json.dumps(result,ensure_ascii=True,indent=2))
    return 0 if result['control']['clean'] else 1

if __name__=='__main__':
    raise SystemExit(main())
