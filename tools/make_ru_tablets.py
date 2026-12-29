import json
import os

TABLET_KINDS_RU = {
    "Abyss Tablet": ("Плитка Бездны", ["Добавляет на карту Бездны", "Осталось зарядов - #"]),
    "Breach Tablet": ("Плитка Разлома", ["Добавляет на карту потусторонний Разлом", "Осталось зарядов - #"]),
    "Delirium Tablet": ("Плитка Делириума", ["Добавляет на карту зеркало Делириума", "Осталось зарядов - #"]),
    "Expedition Tablet": ("Плитка Экспедиции", ["Добавляет на карту экспедицию калгууров", "Осталось зарядов - #"]),
    "Irradiated Tablet": ("Заражённая плитка", ["Добавляет Заражение на карту", "Осталось зарядов - #"]),
    "Overseer Tablet": ("Плитка Смотрителя", ["Усиливает босса карты на карте", "Осталось зарядов - #"]),
    "Ritual Tablet": ("Плитка Ритуала", ["Добавляет на карту алтари Ритуала", "Осталось зарядов - #"]),
    "Temple Tablet": ("Плитка храма", ["Добавляет на карту маяки ваал", "Осталось зарядов - #"]),
}

def main():
    base = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    names_path = os.path.join(base, "data", "names", "ru.json")
    names_ru = {}
    if os.path.exists(names_path):
        with open(names_path, "r", encoding="utf-8") as f:
            names_ru = json.load(f)

    mods_path = os.path.join(base, "data", "tablets", "mods.json")
    with open(mods_path, "r", encoding="utf-8") as f:
        doc = json.load(f)

    for k in doc.get("kinds", []):
        en_name = k["name"]
        default_ru, implicit_ru = TABLET_KINDS_RU.get(en_name, (en_name, k["implicit"]))
        k["ru"] = names_ru.get(en_name, k.get("ru", default_ru))
        k["implicitRu"] = list(dict.fromkeys(k.get("implicitRu", []) + implicit_ru))
        print(f"{en_name} -> {k['ru']}")

    with open(mods_path, "w", encoding="utf-8") as f:
        json.dump(doc, f, ensure_ascii=False, indent=1)
        f.write("\n")

    print("\nГотово! data/tablets/mods.json обновлён.")

if __name__ == "__main__":
    main()
