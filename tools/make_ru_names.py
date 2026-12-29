"""Generate Russian names from a reviewed, paired Trade API snapshot.

Usage: python tools/make_ru_names.py SNAPSHOT_DIR
SNAPSHOT_DIR must contain www-items.json, ru-items.json,
www-static.json and ru-static.json fetched at the same time.
Do not use independently updated locale data. The generator fails closed on
a changed group layout rather than silently shifting all entries.
"""
import argparse
import collections
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def generate(src):
    def groups(lang, endpoint):
        return {g["id"]: g["entries"] for g in
                json.loads((src / f"{lang}-{endpoint}.json").read_text(encoding="utf-8"))["result"]}

    en, ru = groups("www", "items"), groups("ru", "items")
    if en.keys() != ru.keys():
        raise ValueError("Localized item groups differ")
    stat = {lang: {(group, x["id"]): x["text"]
                   for group, items in groups(lang, "static").items() for x in items}
            for lang in ("www", "ru")}
    if stat["www"].keys() != stat["ru"].keys():
        raise ValueError("Localized static IDs differ")
    static_pairs = collections.defaultdict(set)
    for k, v in stat["www"].items():
        if v and stat["ru"][k]:
            static_pairs[v].add(stat["ru"][k])
    pairs = collections.defaultdict(set)
    for name, translations in static_pairs.items():
        pairs[name].update(translations)
    numeral = lambda s: re.findall(r"\b(?:I{1,3}|IV|V|\d+)\b", s)

    for group, es in en.items():
        rs = ru[group]
        # Reviewed exception in the 2026-12-25 snapshot: the Russian list lacks
        # Elemental Confluence. Validate the neighbours, never remove by index alone.
        if group == "gem" and len(es) == len(rs) + 1:
            if len(es) <= 640 or len(rs) <= 640 or (
                es[640].get("type"), rs[639].get("type"), rs[640].get("type")
            ) != ("Elemental Confluence", "Стихийное оружие I", "Стихийное оружие II"):
                raise ValueError("Unreviewed gem alignment")
            es = es[:640] + es[641:]
        if len(es) != len(rs):
            raise ValueError(f"Unreviewed group length: {group}")
        for e, r in zip(es, rs):
            if e.keys() != r.keys() or e.get("flags") != r.get("flags") or e.get("disc") != r.get("disc"):
                raise ValueError(f"Unreviewed group structure: {group}, {e}")
            # Weapon bases are not in the same order in this snapshot. Only
            # use the base of a corresponding named unique.
            for key in ("type", "name"):
                if key not in e or (group == "weapon" and "name" not in e):
                    continue
                name, translation = e[key], r[key]
                if not name or not translation or name == "INCOMPLETE" or name in static_pairs:
                    continue
                if key == "type" and group == "gem" and numeral(name) != numeral(translation):
                    continue
                pairs[name].add(translation)
    out = {k: next(iter(v)) for k, v in pairs.items() if len(v) == 1}
    for item in json.loads((ROOT / "data/catalog/catalog.json").read_text(encoding="utf-8"))["items"]:
        name = item["nameEn"]
        if name and name not in out:
            translations = {v for k, v in out.items() if k.casefold() == name.casefold()}
            if len(translations) == 1:
                out[name] = next(iter(translations))
    return out


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("snapshot", type=Path)
    parser.add_argument("--output", type=Path, default=ROOT / "data/names/ru.json")
    args = parser.parse_args()
    out = generate(args.snapshot)
    args.output.write_bytes((json.dumps(out, ensure_ascii=False, indent=2, sort_keys=True) + "\n").replace("\n", "\r\n").encode("utf-8"))
    print(f"{len(out)} localized names (ambiguous entries omitted)")
