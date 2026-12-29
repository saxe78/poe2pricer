# Russian client regression checks

Run from the repository root with .NET SDK 10.0.402 and Python 3:

```sh
python tools/ru-smoke/run.py
```

The test harness compiles the non-Windows recognition code directly with its
embedded localization resources. It uses synthetic prices and OCR text, not
a live trade API. It covers English/German regressions, Russian localized
price lookup, distinct gem levels, reward quantities, tablet charges and
modifiers, waystone summaries, and rumour names. It does not exercise the
Windows OCR engines, screen capture, overlays or the game.

## Updating Russian data

The checked-in name table (3,873 non-empty entries) was generated from paired
English/Russian Trade API responses on 2026-12-25. To repeat the generation,
save the items and static responses as `www-items.json`, `ru-items.json`,
`www-static.json` and `ru-static.json` in one snapshot directory.

```sh
python tools/make_ru_names.py /path/to/snapshot --output /path/to/reviewed-ru.json
```

Compare the generated table with the checked-in table before replacing it.
The static entries use IDs; non-static entries rely on reviewed alignment of
matching item groups, including a known missing gem and reordered weapon
bases. Equal group lengths alone are not proof of correct translation; a
later snapshot must be manually reviewed. Ambiguous names are omitted.
The checked-in map was checked against all 657 unique matching ID/art pairs
in that snapshot.

The mod updater takes a saved Russian stats response; it only adds candidate
OCR aliases and does not replace reviewed client text or reverse the signs
of trade-negated modifiers. Review every proposed alias before committing.

```sh
python tools/make_ru_mods.py /path/to/ru-stats.json
python tools/make_ru_tablets.py
python tools/ru-smoke/run.py
```

The Russian client is supported for names and prices, with experimental
tooltip and rumour reading. Stash regular-expression generation remains
disabled for Russian until actual client strings are verified.
