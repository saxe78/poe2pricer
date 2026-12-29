using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Core.Waystones;
using Poe2Pricer.Core.Tablets;
using System.Text.Json.Nodes;

int checks=0;
void Check(bool ok,string name) { if(!ok) throw new Exception("FAIL: "+name); Console.WriteLine("OK: "+name); checks++; }
Check(GameLanguage.Known("ru")=="ru" && GameLanguage.Known("de")=="de" && GameLanguage.Known("fr")=="en","language dispatch");
Check(GameNames.Of("ru").Count>=3800,"Russian embedded dictionary");
Check(GameNames.In("ru","Divine Orb")=="Божественная сфера","divine orb");
Check(GameNames.In("ru","Exalted Orb")=="Сфера возвышения","exalted orb");
Check(GameNames.In("ru","Omen of Whittling")=="Предзнаменование оттачивания","omen");
Check(GameNames.In("de","Divine Orb")!="Divine Orb","German dictionary regression");
var book=new PriceBook("test");
book.AddExchange(JsonNode.Parse("""
{"core":{"primary":"divine","rates":{"exalted":100,"chaos":20}},"items":[{"id":"divine","name":"Divine Orb"},{"id":"exalted","name":"Exalted Orb"},{"id":"omen","name":"Omen of Whittling"},{"id":"gem19","name":"Uncut Skill Gem (Level 19)"},{"id":"gem20","name":"Uncut Skill Gem (Level 20)"}],"lines":[{"id":"divine","primaryValue":1},{"id":"exalted","primaryValue":0.01},{"id":"omen","primaryValue":4},{"id":"gem19","primaryValue":1},{"id":"gem20","primaryValue":8}]}
""")!,"Currency");
Check(book.Match("БОЖЕСТВЕННАЯ СФЕРА","ru")?.Name=="Divine Orb","Russian price lookup");
Check(book.Match("Предзнаменование оттачивания","ru")?.Price.Divine==4,"Russian omen exact price");
Check(book.Match("Неограненный камень умения (уровень 20)","ru")?.Name=="Uncut Skill Gem (Level 20)","level preserved and е/ё");
Check(book.Match("Неогранённый камень умения (уровень 18)","ru")==null,"unknown level rejected");
Check(book.Match("Exalted Orb","en")?.Price.Exalted==1,"English price lookup");
Check(TitleReader.Match(["Предзнаменование оттачивания"],[new("Omen of Whittling"),new("Divine Orb")],"ru")?.Item.NameEn=="Omen of Whittling","Ritual title matching");
Check(WaystoneMods.Match("35% увеличение урона монстров")?.Mod.Text=="#% increased Monster Damage","Russian waystone mod");
Check(WaystoneTooltip.Parse(["Путевой камень (Ур. 15)","Редкость предметов: +20%","35% увеличение урона монстров","Осквернено","Можно использовать в Машине карт"]) is {Tier:15,ItemRarity:20,Corrupted:true,Ended:true,Mods.Count:1},"Russian waystone parse");
Check(TabletMods.KindOf("Плитка Бездны")?.Name=="Abyss Tablet","Russian tablet kind");
Check(TabletMods.Match("20% увеличение количества получаемого опыта на карте",TabletMods.KindNamed("Abyss Tablet")!)?.Mod.Text=="#% increased Experience gain in Map","Russian tablet mod");
Check(TabletTooltip.Parse(["Плитка Бездны","5 осталось использований","20% увеличение количества получаемого опыта на карте","Можно использовать в личной машине карт"]) is {Uses:5,Mods.Count:1,Ended:true},"Russian tablet parse");
Check(RemnantText.Parse("Сфера возвышения (2)", "ru") is (2, "Сфера возвышения"), "Russian trailing reward count");
Check(RemnantText.Parse("Сфера возвышения (З)", "ru") is (3, "Сфера возвышения"), "Russian OCR count lookalike");
Check(RemnantText.Parse("Вх Сфера возвышения", "ru") is (8, "Сфера возвышения"), "Cyrillic quantity prefix");
Check(RemnantText.Parse("Неогранённый камень умения (уровень 2)", "ru") is (1, "Неогранённый камень умения (уровень 2)"), "reward gem level not quantity");
Check(RemnantText.Parse("2x Exalted Orb", "en") is (2, "Exalted Orb"), "English reward prefix");
Check(RemnantText.Parse("Exalted Orb (2)", "en") is (1, "Exalted Orb (2)"), "English reward suffix unchanged");
Check(book.Match("Умение: Неограненный камень умения (уровень 20)", "ru")?.Name=="Uncut Skill Gem (Level 20)", "Russian prefix before gem title");
Check(book.Match("Уровень поддержки 3: Неограненный камень умения (уровень 20)", "ru")==null, "conflicting gem level prefix");
for (int i=1;i<=5;i++)
    Check(GameNames.In("ru",$"Uncut Support Gem (Level {i})")==$"Неогранённый камень поддержки (уровень {i})", $"support gem level {i} preserved");
var supportBook=new PriceBook("support-test");
supportBook.AddExchange(JsonNode.Parse("""
{"core":{"primary":"divine","rates":{"exalted":100,"chaos":20}},"items":[{"id":"support1","name":"Uncut Support Gem (Level 1)"},{"id":"support2","name":"Uncut Support Gem (Level 2)"},{"id":"resin","name":"Sanguar Resin"}],"lines":[{"id":"support1","primaryValue":1},{"id":"support2","primaryValue":2},{"id":"resin","primaryValue":3}]}
""")!,"Currency");
Check(supportBook.Match("Неогранённый камень поддержки (уровень 2)", "ru")?.Price.Divine==2, "support level 2 actual price distinct from level 1");
Check(supportBook.Match("Сангуарская смола", "ru")?.Name=="Sanguar Resin", "Sanguar Resin keeps correct trade name");
Check(WaystoneTooltip.Parse(["Путевой камень (Ур. 1 5)","Доступно возрождений: 2","Путевые камни одноразовые"]) is {Tier:15,Revives:2,Ended:true}, "Russian split tier and ending");
Check(WaystoneTooltip.Parse(["Незнакомый предмет (Ур. 15)","Доступно возрождений: 2"])==null, "unknown waystone title rejected");
Check(WaystoneTooltip.Parse(["Путевой камень (Ур. 0)"])==null && WaystoneTooltip.Parse(["Путевой камень (Ур. 17)"])==null, "invalid tiers rejected");
Check(WaystoneTooltip.Parse(["Путевой камень (Ур. 15)","Неопознанный"]) is {Unidentified:true}, "unidentified Russian waystone");
Check(TabletTooltip.Parse(["Плитка Бездны","Добавляет на карту Бездны","Осталось зарядов - 5","20% увеличение получаемого опыта","Можно использовать в личной машине картоходца"]) is {Uses:5,Mods.Count:1,Ended:true,Unread.Count:0}, "PR Russian tablet wording and charge");
Check(TabletTooltip.Parse(["Abyss Tablet","Adds Abysses to a Map","10 uses remaining","20% increased Experience gain in Map","Can be used in a personal Map Device"]) is {Uses:10,Mods.Count:1,Ended:true}, "English charges not overwritten by mod number");
Check(TabletTooltip.Parse(["Плитка Бездны","20% увеличение получаемого опыта","Можно использовать в личной машине картоходца"]) is {Uses:null,Mods.Count:1}, "numeric mod never mistaken for charges");
Check(TabletTooltip.Parse(["Плитка Бездны","Осталось зарядов - 25","Можно использовать в личной машине картоходца"]) is {Uses:null,Unread.Count:1}, "invalid charge count rejected");
Check(TabletMods.KindOf("Плитка Бездн")?.Name=="Abyss Tablet", "Russian one-letter tablet OCR error");
Check(RumourTexts.Russian.Count==20 && RumourTexts.RussianIslands.Count==20 && RumourTexts.In("ru").All(r=>RumourTexts.Shown("ru",r.English)?.Rumour==r.Shown), "20 Russian rumour and island pairs");
Check(RumourTexts.Shown("ru","Sulphite!") is ("Сульфит!","Выжженный островок"), "localized rumour lookup");
Check(GameLanguage.Known("Russian")=="ru" && GameLanguage.IsSupported("Russian") && !GameLanguage.IsSupported("fr"), "PR language alias remains supported");
Check(WaystoneTooltip.Parse(["Путевой камень (Ур. 15)","Доступно возрождений: ???","Путевые камни одноразовые"]) is {Tier:15,Revives:null,Unread.Count:1,Ended:true}, "unreadable Russian summary stays unread");
Console.WriteLine($"Passed {checks} checks");
