"""Add safe Russian OCR aliases from a reviewed trade2 stats snapshot.

Usage: python tools/make_ru_mods.py ru-stats.json
Reviewed game-client Russian templates remain canonical. Trade filters with
the opposite sign, different placeholder types, or different fixed numbers
must be reviewed manually, never copied over the client text.
"""
import argparse
import json
import re
from collections import defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def safe_alias(client, candidate):
    return (
        client != candidate
        and client.count("#") == candidate.count("#")
        and client.count("-#") == candidate.count("-#")
        and re.findall(r"\d+", client) == re.findall(r"\d+", candidate)
    )


def patch(path, stats):
    doc = json.loads(path.read_bytes())
    changed = False
    for mod in doc["mods"]:
        for line in mod["lines"]:
            client = line.get("ru")
            candidates = stats.get(line.get("trade"), set())
            if not client or line.get("tradeNegated") or len(candidates) != 1:
                continue
            candidate = next(iter(candidates))
            if safe_alias(client, candidate):
                aliases = line.setdefault("ruAliases", [])
                if candidate not in aliases:
                    aliases.append(candidate)
                    changed = True
    if changed:
        path.write_text(json.dumps(doc, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    print(f"{path.name}: {'aliases updated' if changed else 'no change'}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stats", type=Path)
    args = parser.parse_args()
    stats = defaultdict(set)
    for group in json.loads(args.stats.read_bytes())["result"]:
        for entry in group.get("entries", []):
            if entry.get("id") and entry.get("text"):
                stats[entry["id"]].add(entry["text"])
    for kind in ("waystones", "tablets"):
        patch(ROOT / "data" / kind / "mods.json", stats)
