import json
import os
import traceback
import urllib.request

HEADERS = {
    "User-Agent": "Mozilla/5.0 (Windows NT 10.0; Win64; x64) poe2pricer-ru-mods/1.0",
    "Accept": "application/json",
}

def fetch_ru_stats():
    domain = ".".join(["ru", "pathofexile", "com"])
    url = f"https://{domain}/api/trade2/data/stats"
    print(f"Скачиваю: {url}")
    req = urllib.request.Request(url, headers=HEADERS)
    with urllib.request.urlopen(req, timeout=30) as resp:
        data = json.loads(resp.read().decode("utf-8"))
    by_id = {}
    for group in data.get("result", []):
        for entry in group.get("entries", []):
            stat_id = entry.get("id")
            text = entry.get("text")
            if stat_id and text and stat_id not in by_id:
                by_id[stat_id] = text
    return by_id

def patch_mods(path, by_id):
    with open(path, "r", encoding="utf-8") as f:
        doc = json.load(f)
    updated = 0
    total = 0
    for mod in doc.get("mods", []):
        for line in mod.get("lines", []):
            total += 1
            trade_id = line.get("trade")
            if trade_id and trade_id in by_id:
                line["ru"] = by_id[trade_id]
                updated += 1
    with open(path, "w", encoding="utf-8") as f:
        json.dump(doc, f, ensure_ascii=False, indent=1)
        f.write("\n")
    print(f"{path}: добавлено {updated} из {total} русских строк")

def main():
    base = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    by_id = fetch_ru_stats()
    print(f"Загружено {len(by_id)} статов из API")
    patch_mods(os.path.join(base, "data", "waystones", "mods.json"), by_id)
    patch_mods(os.path.join(base, "data", "tablets", "mods.json"), by_id)

if __name__ == "__main__":
    try:
        main()
    except Exception:
        traceback.print_exc()
    input("\nНажмите Enter, чтобы закрыть окно...")
