#!/usr/bin/env python3
"""Den Katalog der Erkennung (data/catalog) um neue Gegenstände ergänzen, ohne poe.ninja.

catalog_update.py baut den Katalog aus dem, was poe.ninja listet. In den ersten Tagen einer Liga
ist das fast nichts, und ein Neubau würde die Uniques löschen (12.12.2026, PoE2 1.0: 590
Einträge). Dieses Skript lässt den Katalog stehen und ergänzt nur, was fehlt:

  - Uniques aus den Spieldateien: `UniqueStashLayout` (welche es gibt) mit `Words` (Name) und
    `ItemVisualIdentity` (Bildpfad), das Bild aus den Bundles. Geprüft am 12.12.2026 an 231
    Uniques des bisherigen Katalogs (Bilder von poe2db): dieselben Bilder, 106 px je Feld; das
    Maß aus der Bildgröße stimmt bei allen außer den Kampfstäben, deren Bild ein Feld breit
    ist und die im Spiel zwei belegen (WIDER).
  - umbenannte Uniques: liegt das Bild schon unter einem Namen im Katalog, den das Spiel nicht
    mehr kennt, bekommt der Eintrag den neuen Namen.
  - Währung aus https://www.pathofexile.com/api/trade2/data/static mit Bildern von poecdn, wie
    in catalog_update.py.

  tools/catalog_add_game.py --out <ordner> [--existing data/catalog] [--cache <ordner>]

--out: Zielordner (catalog.json, images/, recognition-model.json, report.txt): erst ein
Probeordner, nach der Messung (Poe2Pricer.Cli analyze, tools/evaluate.py, Vollsuite) nach
data/catalog. Voraussetzungen: die Werkzeugkiste (~/.claude/tools/poe-dat), die
Steam-Installation, Pillow, Netz. Die Bilder sind Material von Grinding Gear Games.
"""
import argparse
import hashlib
import json
import os
import shutil
import subprocess
import sys
import tempfile
from collections import defaultdict
from datetime import datetime, timezone

from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import catalog_update as cu  # noqa: E402

TOOL = os.path.expanduser("~/.claude/tools/poe-dat/poe-dat.mjs")
CELL = 106   # Bildpunkte je Feld in den Bildern des Spiels (106 bis 108)
TALLEST = 4   # kein Gegenstand belegt mehr Felder übereinander
WIDER = {"/WarStaves/": 2}   # Bildpfad -> Breite in Feldern, wo das Bild schmaler ist


def poe_dat(*args):
    done = subprocess.run(["node", TOOL, *args], capture_output=True, text=True)
    return None if done.returncode == 0 else (done.stderr or done.stdout).strip()


def flask(sheet):
    """Ein Fläschchen liegt als drei Bilder nebeneinander: Glas, leeres Glas, Füllung. Das Spiel
    zeichnet die Füllung und darüber das Glas (an sechs Uniques des Katalogs verglichen)."""
    width = sheet.width // 3
    if width >= sheet.height:
        return sheet
    whole = sheet.crop((2 * width, 0, 3 * width, sheet.height))
    whole.alpha_composite(sheet.crop((0, 0, width, sheet.height)))
    return whole


def game_uniques(work):
    """name -> (koreanischer Name, [Bildpfade]) aller Uniques des Truhen-Tabs."""
    error = poe_dat("export", work, "--sprache", "English", "--sprache", "Korean",
                    "UniqueStashLayout:WordsKey,ItemVisualIdentityKey", "Words:Text2", "ItemVisualIdentity:DDSFile")
    if error:
        sys.exit("poe-dat: " + error)

    def table(name, language="English"):
        with open(os.path.join(work, language, name + ".json"), encoding="utf-8") as f:
            return json.load(f)

    words, korean, art = table("Words"), table("Words", "Korean"), table("ItemVisualIdentity")
    found = {}
    for row in table("UniqueStashLayout"):
        if row["WordsKey"] is None or row["ItemVisualIdentityKey"] is None:
            continue
        path = art[row["ItemVisualIdentityKey"]]["DDSFile"]
        name = words[row["WordsKey"]]["Text2"].strip()
        if name and path:
            found.setdefault(name, (korean[row["WordsKey"]]["Text2"].strip(), []))[1].append(path)
    return found


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    ap.add_argument("--out", required=True)
    ap.add_argument("--existing", default="data/catalog")
    ap.add_argument("--cache", default=os.path.join(tempfile.gettempdir(), "poe2pricer-catalog-cache"))
    a = ap.parse_args()
    report = []

    def log(line):
        print(line)
        report.append(line)

    with open(os.path.join(a.existing, "catalog.json"), encoding="utf-8") as f:
        items = json.load(f)["items"]
    before = len(items)
    shutil.copytree(os.path.join(a.existing, "images"), os.path.join(a.out, "images"), dirs_exist_ok=True)
    by_name = {i["nameEn"]: i for i in items}
    by_art = {i["art"]: i for i in items if i["kind"] == "unique"}

    work = tempfile.mkdtemp(prefix="catalog-game-")
    game = game_uniques(work)
    used = defaultdict(set)
    for name, (_, paths) in game.items():
        for path in paths:
            used[path].add(name)

    renamed, added, skipped = [], [], []
    for name, (korean, paths) in sorted(game.items()):
        if name in by_name:
            continue
        path = paths[0]
        art = path[len("Art/"):-len(".dds")]
        old = by_art.get(art)
        if old is not None and old["nameEn"] in game:
            skipped.append(f"{name}: dasselbe Bild wie {old['nameEn']}")
            continue
        if old is not None:
            renamed.append(f"{old['nameEn']} -> {name}")
            old.update(id=cu.id_of(name), nameEn=name, nameKo=korean)
            continue
        error = poe_dat("dateien", os.path.join(work, "art"), path)
        picture = os.path.join(work, "art", path[:-len(".dds")] + ".png")
        if error or not os.path.exists(picture):
            skipped.append(f"{name}: kein Bild im Spiel ({path})")
            continue
        image = flask(Image.open(picture).convert("RGBA")) if "/Flasks/" in path else Image.open(picture).convert("RGBA")
        width, height = (max(1, round(side / CELL)) for side in image.size)
        width = next((w for part, w in WIDER.items() if part in path), width)
        if height > TALLEST:
            skipped.append(f"{name}: Bild {image.width}x{image.height}, größer als jeder Platz — Maß unklar")
            continue
        source = "Path of Exile 2: " + path
        target = "images/" + hashlib.sha256(source.encode()).hexdigest()[:24] + ".png"
        image.save(os.path.join(a.out, target), "PNG", optimize=True)
        items.append({"id": cu.id_of(name), "nameEn": name, "nameKo": korean, "kind": "unique", "image": target,
                      "width": width, "height": height, "source": "Path of Exile 2 (UniqueStashLayout)",
                      "imageSource": source, "art": art, "maxStackSize": None})
        shared = used[path] - {name}
        added.append(f"{name} {width}x{height}" + (f"  (dasselbe Bild: {', '.join(sorted(shared))})" if shared else ""))

    currency = []
    fetcher = cu.Fetcher(a.cache, fresh=False)
    for group in fetcher.json(cu.STATIC, "trade2-static")["result"]:
        for e in group["entries"]:
            name, url = e["text"], e.get("image")
            if not url or name in by_name:
                continue
            by_name[name] = e
            url = cu.POECDN + url if url.startswith("/") else url
            p = cu.payload(url)
            src = fetcher.image(url)
            target = "images/" + os.path.basename(src)
            shutil.copy(src, os.path.join(a.out, target))
            items.append({"id": cu.id_of(name), "nameEn": name, "nameKo": "", "kind": "currency", "image": target,
                          "width": p.get("w") or 1, "height": p.get("h") or 1, "source": f"{cu.STATIC} ({group['id']})",
                          "imageSource": url, "art": p.get("f", ""), "maxStackSize": None})
            currency.append(f"{name} ({group['id']})")

    ids = [i["id"] for i in items]
    if len(ids) != len(set(ids)):
        sys.exit(f"doppelte Ids: {sorted(i for i in set(ids) if ids.count(i) > 1)}")
    items.sort(key=lambda i: (i["kind"], i["nameEn"]))
    version = hashlib.sha256(json.dumps(items, sort_keys=True).encode()).hexdigest()[:16]
    with open(os.path.join(a.out, "catalog.json"), "w", encoding="utf-8") as f:
        json.dump({"version": version, "retrievedAt": datetime.now(timezone.utc).isoformat(), "items": items}, f, ensure_ascii=False, indent=2)
    with open(os.path.join(a.existing, "recognition-model.json"), encoding="utf-8") as f:
        model = json.load(f)
    model["catalogVersion"] = version
    with open(os.path.join(a.out, "recognition-model.json"), "w", encoding="utf-8") as f:
        json.dump(model, f, ensure_ascii=False, separators=(",", ":"))

    log(f"Katalog {version}: {before} -> {len(items)} Einträge")
    for title, lines in (("UNIQUES NEU", added), ("UMBENANNT", renamed), ("WÄHRUNG NEU", currency), ("AUSGELASSEN", skipped)):
        log(f"{title}: {len(lines)}")
        for line in lines:
            log("  " + line)
    with open(os.path.join(a.out, "report.txt"), "w", encoding="utf-8") as f:
        f.write("\n".join(report) + "\n")


if __name__ == "__main__":
    main()
