"""Read-only semantic comparison of Citavi snapshots after ID reassignment.

No live bridge access, plan rewriting, journal rewriting, or PDF downloads.
"""
import argparse
from collections import Counter, defaultdict
import hashlib
import json
from pathlib import Path
import uuid
import xml.etree.ElementTree as ET

AUDIT = {"CreatedBy", "ModifiedBy", "ModifiedOn"}
ENTITIES = {"References": "Reference", "Persons": "Person", "Categories": "Category", "Locations": "Location"}
RELATIONS = {
    "CategoryCategories": ("Categories", "Categories"),
    "ReferenceAuthors": ("References", "Persons"),
    "ReferenceEditors": ("References", "Persons"),
    "ReferenceCollaborators": ("References", "Persons"),
    "ReferenceCategories": ("References", "Categories"),
    "ReferenceReferences": ("References", "References"),
}
ZERO = str(uuid.UUID(int=0))


class UnsafeMapping(ValueError):
    pass


def read_snapshot(path):
    with Path(path).open("rb") as stream:
        raw = stream.read(67108865)
    if len(raw) > 67108864 or any(x in raw.upper().replace(b"\x00", b"") for x in (b"<!DOCTYPE", b"<!ENTITY")):
        raise UnsafeMapping("Oversize XML or forbidden DTD/entity")
    root = ET.fromstring(raw)
    if root.tag != "CitaviExchangeData":
        raise UnsafeMapping("Unexpected snapshot root")
    if set(root.attrib) - {"Version", "ConnectionIdentifier", "Changeset"}:
        raise UnsafeMapping("Unsupported root attribute")
    sections = {}
    for section in root:
        if section.tag in sections or section.tag not in ENTITIES | RELATIONS | {"ProjectSettings": None, "ProjectUserSettings": None}:
            raise UnsafeMapping("Duplicate or unsupported section: " + section.tag)
        if section.attrib or (section.text or "").strip():
            raise UnsafeMapping("Unsupported section structure")
        sections[section.tag] = section
    required = set(ENTITIES) | {"CategoryCategories", "ReferenceAuthors", "ReferenceCategories", "ReferenceReferences"}
    if required - sections.keys() or not len(sections["References"]):
        raise UnsafeMapping("Missing required sections or empty reference set")
    return root, sections, hashlib.sha256(raw).hexdigest()


def entity_index(sections, name):
    result = {}
    for node in sections.get(name, []):
        ident = node.get("id", "")
        try:
            valid = str(uuid.UUID(ident)) == ident and ident != ZERO
        except ValueError:
            valid = False
        if node.tag != ENTITIES[name] or not valid or ident in result or set(node.attrib) != {"id"}:
            raise UnsafeMapping("Invalid or duplicate entity ID: " + name)
        result[ident] = node
    return result


def representation(node):
    return (node.tag, tuple(sorted(node.attrib.items())), node.text or "", tuple(representation(c) for c in node))


def fields(node, skip=frozenset()):
    values = defaultdict(list)
    for child in node:
        if child.tag not in skip:
            values[child.tag].append(representation(child))
    return dict(values)


def static_key(node):
    entries = node.findall("StaticIDs")
    if len(entries) != 1:
        raise UnsafeMapping("Exactly one StaticIDs field required")
    ids = json.loads(entries[0].text or "null")
    if not isinstance(ids, list) or not ids or len(set(ids)) != len(ids):
        raise UnsafeMapping("Invalid StaticIDs list")
    for ident in ids:
        if not isinstance(ident, str) or str(uuid.UUID(ident)) != ident or ident == ZERO:
            raise UnsafeMapping("Invalid static ID")
    return tuple(sorted(ids))


def person_key(node):
    parts = []
    for field in ("UniqueFullName", "FirstName", "LastName"):
        values = node.findall(field)
        if len(values) != 1 or not values[0].text:
            raise UnsafeMapping("Incomplete person identity")
        parts.append(values[0].text)
    return tuple(parts)


def unique_mapping(before, after, key, label):
    old_keys, new_keys = {}, {}
    for nodes, keys in ((before, old_keys), (after, new_keys)):
        for ident, node in nodes.items():
            value = key(node)
            if value in keys:
                raise UnsafeMapping("Ambiguous " + label + " identity")
            keys[value] = ident
    if old_keys.keys() != new_keys.keys():
        raise UnsafeMapping("Missing, extra or changed " + label + " identity")
    return {old_id: new_keys[key_value] for key_value, old_id in old_keys.items()}


def compare(before_path, after_path):
    a, sa, ha = read_snapshot(before_path)
    b, sb, hb = read_snapshot(after_path)
    old = {s: entity_index(sa, s) for s in ENTITIES}
    new = {s: entity_index(sb, s) for s in ENTITIES}
    maps = {}
    for section in ("References", "Categories", "Persons"):
        maps[section] = unique_mapping(old[section], new[section], person_key if section == "Persons" else static_key, section)

    def location_key(node, old_side):
        ref_fields = node.findall("ReferenceID")
        if len(ref_fields) != 1 or ref_fields[0].attrib or len(ref_fields[0]):
            raise UnsafeMapping("Unsupported PDF reference structure")
        ref = node.findtext("ReferenceID")
        if old_side:
            if ref not in maps["References"]:
                raise UnsafeMapping("Dangling old PDF reference")
            ref = maps["References"][ref]
        elif ref not in new["References"]:
            raise UnsafeMapping("Dangling new PDF reference")
        return (ref, node.findtext("LocationType"), node.findtext("Notes"), node.findtext("PreviewBehaviour"))

    # Build location correspondence without trusting transient addresses/paths.
    old_loc = {i: (n, True) for i, n in old["Locations"].items()}
    new_loc = {i: (n, False) for i, n in new["Locations"].items()}
    maps["Locations"] = unique_mapping(old_loc, new_loc, lambda pair: location_key(*pair), "Locations")
    differences, audit, addresses = [], [], []
    if a.get("Version") != b.get("Version"):
        differences.append({"section": "snapshot", "field": "Version"})
    for section, mapping in maps.items():
        for oi, ni in mapping.items():
            x, y = old[section][oi], new[section][ni]
            xf, yf = fields(x), fields(y)
            for name in sorted(xf.keys() | yf.keys()):
                if name == "ReferenceID" and section == "Locations":
                    if len(x.findall(name)) != 1 or len(y.findall(name)) != 1 or maps["References"].get(x.findtext(name)) != y.findtext(name):
                        differences.append({"section": section, "beforeId": oi, "afterId": ni, "field": name})
                elif xf.get(name) != yf.get(name):
                    item = {"section": section, "beforeId": oi, "afterId": ni, "field": name}
                    if name in AUDIT:
                        audit.append(item)
                    elif name == "Address" and section == "Locations":
                        addresses.append(item)
                    else:
                        differences.append(item)

    relation_counts = {}
    for section, (owner_type, target_type) in RELATIONS.items():
        def rows(sections, old_side):
            result = []
            for node in sections.get(section, []):
                if node.tag != "OnetoN" or node.attrib or len(node):
                    raise UnsafeMapping("Unsupported relationship representation")
                ids = (node.text or "").split(";")
                if len(ids) < 2:
                    raise UnsafeMapping("Incomplete relationship")
                mapped = []
                for index, ident in enumerate(ids):
                    kind = owner_type if index == 0 else target_type
                    if ident == ZERO and section == "CategoryCategories" and index == 0:
                        mapped.append(ZERO)
                    elif old_side and ident in maps[kind]:
                        mapped.append(maps[kind][ident])
                    elif not old_side and ident in new[kind]:
                        mapped.append(ident)
                    else:
                        raise UnsafeMapping("Dangling or wrong-type relationship: " + section)
                result.append(tuple(mapped))
            return Counter(result)
        x, y = rows(sa, True), rows(sb, False)
        relation_counts[section] = {"beforeRows": sum(x.values()), "afterRows": sum(y.values()), "equal": x == y}
        if x != y:
            differences.append({"section": section, "field": "ordered-relationship-values"})
    counts = {s: {"before": len(old[s]), "after": len(new[s]), "mapped": len(maps[s]),
                  "sameIds": sum(x == y for x, y in maps[s].items())} for s in ENTITIES}
    project_changes = {name: {"before": fields(sa.get(name, ET.Element(name))), "after": fields(sb.get(name, ET.Element(name)))}
                       for name in ("ProjectSettings", "ProjectUserSettings")
                       if fields(sa.get(name, ET.Element(name))) != fields(sb.get(name, ET.Element(name)))}
    return {"control": {"semanticMetadataEqual": not differences, "idMappingUnique": True,
                         "pdfContentVerified": False, "wordRelinkVerified": False, "remoteVerified": False,
                         "restorationVerified": False, "projectMutationAttempted": False},
            "data": {"snapshotSha256": {"before": ha, "after": hb}, "counts": counts, "idMaps": maps,
                     "snapshotAttributes": {"before": a.attrib, "after": b.attrib},
                     "fieldDifferences": differences, "auditDifferences": audit, "addressChanges": addresses,
                     "projectSettingsChanges": project_changes, "relations": relation_counts}}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--before", required=True)
    parser.add_argument("--after", required=True)
    parser.add_argument("--report")
    args = parser.parse_args()
    try:
        result = compare(args.before, args.after)
    except (UnsafeMapping, ValueError, ET.ParseError, OSError, TypeError) as error:
        result = {"control": {"semanticMetadataEqual": False, "idMappingUnique": False,
                              "restorationVerified": False, "remoteVerified": False, "projectMutationAttempted": False},
                  "data": {"error": str(error)}}
    if args.report:
        with open(args.report, "x", encoding="utf-8") as stream:
            json.dump(result, stream, ensure_ascii=False, indent=2)
    counts = result.get("data", {}).get("counts", {})
    print(json.dumps({"control": result["control"], "counts": counts,
                      "fieldDifferences": result.get("data", {}).get("fieldDifferences"),
                      "error": result.get("data", {}).get("error")}, ensure_ascii=False))
    return 0 if result["control"]["semanticMetadataEqual"] else 2


if __name__ == "__main__":
    raise SystemExit(main())
