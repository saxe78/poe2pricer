import json
import os
import traceback
import urllib.request

HEADERS = {
    "User-Agent": "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36",
    "Accept": "application/json",
}

def fetch_json(sub, endpoint):
    domain = ".".join([sub, "pathofexile", "com"])
    url = f"https://{domain}/api/trade2/data/{endpoint}"
    print(f"Скачиваю: {url}")
    req = urllib.request.Request(url, headers=HEADERS)
    with urllib.request.urlopen(req, timeout=30) as resp:
        return json.loads(resp.read().decode("utf-8"))

def main():
    mapping = {}

    # 1. Валюта, руны, фрагменты, саги, сущности, камни
    en_static = fetch_json("www", "static")["result"]
    ru_static = fetch_json("ru", "static")["result"]

    ru_by_id = {}
    for group in ru_static:
        for entry in group.get("entries", []):
            if entry.get("id") and entry.get("text"):
                ru_by_id[entry["id"]] = entry["text"]

    for group in en_static:
        for entry in group.get("entries", []):
            item_id = entry.get("id")
            en_text = entry.get("text")
            if item_id and en_text and item_id in ru_by_id and en_text != ru_by_id[item_id]:
                mapping[en_text] = ru_by_id[item_id]

    # 2. Уникальные предметы и базы
    en_items = fetch_json("www", "items")["result"]
    ru_items = fetch_json("ru", "items")["result"]

    for en_cat, ru_cat in zip(en_items, ru_items):
        for en_entry, ru_entry in zip(en_cat.get("entries", []), ru_cat.get("entries", [])):
            en_name = en_entry.get("name") or en_entry.get("type")
            ru_name = ru_entry.get("name") or ru_entry.get("type")
            if en_name and ru_name and en_name != ru_name:
                mapping[en_name] = ru_name

    # Сохраняем рядом со скриптом в папку data/names/ru.json
    base_dir = os.path.dirname(os.path.abspath(__file__))
    out_dir = os.path.join(base_dir, "data", "names")
    os.makedirs(out_dir, exist_ok=True)
    out_path = os.path.join(out_dir, "ru.json")

    sorted_mapping = dict(sorted(mapping.items()))
    with open(out_path, "w", encoding="utf-8") as f:
        json.dump(sorted_mapping, f, ensure_ascii=False, indent=2)

    print(f"\nГотово! Сохранено {len(sorted_mapping)} переводов в:\n{out_path}")

if __name__ == "__main__":
    try:
        main()
    except Exception:
        print("\nПроизошла ошибка:")
        traceback.print_exc()
    input("\nНажмите Enter, чтобы закрыть окно...")
