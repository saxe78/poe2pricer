"""Portable smoke test for the non-Windows part of Russian name and mod recognition.
Usage: python tools/ru-smoke/run.py [dotnet executable]
The OCR itself (Windows.Media.Ocr), WPF and game screen capture require live Windows.
"""
from pathlib import Path
import tempfile, subprocess, sys
from xml.sax.saxutils import escape

root=Path(__file__).resolve().parents[2]
files=['GameLanguage.cs','GameNames.cs','RemnantText.cs','RumourTexts.cs','Market/PriceBook.cs','Market/ModRows.cs','Waystones/WaystoneMods.cs','Waystones/WaystoneTooltip.cs','Tablets/TabletMods.cs','Tablets/TabletTooltip.cs']
resources=[('names/ru.json','Names.ru.json'),('names/de.json','Names.de.json'),('waystones/mods.json','Waystones.mods.json'),('tablets/mods.json','Tablets.mods.json')]
with tempfile.TemporaryDirectory() as path:
    dst=Path(path)
    project='<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup><ItemGroup>'
    for f in files:
        project+=f'<Compile Include="{escape(str(root / "src/Poe2Pricer.Core" / f))}" />'
    for f,n in resources:
        project+=f'<EmbeddedResource Include="{escape(str(root / "data" / f))}" LogicalName="{n}" />'
    (dst/'smoke.csproj').write_text(project+'</ItemGroup></Project>',encoding='utf-8')
    title=(root/'src/Poe2Pricer.Core/TitleReader.cs').read_text(encoding='utf-8')
    methods=title[title.index('    public static (CatalogItem Item, int Distance)? Match'):]
    stubs='''\npublic record CatalogItem(string NameEn);
public static class Tuning { public static class Labels { public const int ThinBelow=5, MinimumKeyLength=3, EditsPerLetters=8; public const decimal DivineFrom=1; } public static class Titles { public const int MinimumKeyLength=3, DistancePerLength=8; } }
public static class Texts { public static T Failure<T>(Func<string,T> make,string key,params object[] args) => make(key); }
'''
    (dst/'Logic.cs').write_text('namespace Poe2Pricer.Core;\nusing Tune = Tuning.Titles;\npublic static class TitleReader {\n'+methods+stubs,encoding='utf-8')
    (dst/'Program.cs').write_bytes((Path(__file__).parent/'Program.cs').read_bytes())
    # No external packages are necessary for the smoke test.
    (dst/'NuGet.Config').write_text('<configuration><packageSources><clear /></packageSources></configuration>',encoding='utf-8')
    sys.exit(subprocess.run([sys.argv[1] if len(sys.argv)>1 else 'dotnet','run','--project',str(dst/'smoke.csproj'),'-p:NuGetAudit=false']).returncode)
