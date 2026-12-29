#!/usr/bin/env python3
"""Run cross-platform smoke tests against the actual shop locator and recognizer.
Supply the cropped buy/sell and dialogue screenshots as arguments."""
import argparse, platform, subprocess, tempfile
from pathlib import Path
from xml.sax.saxutils import escape
root=Path(__file__).resolve().parents[2]
p=argparse.ArgumentParser()
p.add_argument('--dotnet',default='dotnet')
p.add_argument('--replay',type=Path,help='Optional directory of normalised recorded frames')
p.add_argument('--quick-replay',type=Path,help='Optional ru.11 tooltip-movement recording frames (4 fps starting at 1.5 s)')
p.add_argument('--merchant',type=Path,action='append',default=[],help='Ordinary vendor screenshots, in order: multi-page and buyback')
p.add_argument('shop',type=Path); p.add_argument('dialogue',type=Path)
args=p.parse_args()
win=platform.system()=='Windows'
ver='4.11.0.20250507' if win else '4.13.0.20260627'
native='OpenCvSharp4.runtime.win' if win else 'OpenCvSharp4.official.runtime.linux-x64.slim'
with tempfile.TemporaryDirectory(prefix='seer-smoke-') as tmp:
    d=Path(tmp)
    core=root/'src/Poe2Pricer.Core'
    files=['SeerLocator.cs','SeerStockObservation.cs','SeerQuickMask.cs','QuickPriceVisibility.cs','Anchor.cs','Models.cs','FavoursLocator.cs','Recognizer.cs','ItemGround.cs','RegionPartitioner.cs','RarityCorners.cs','OccluderDetector.cs','GameConfig.cs','GameLanguage.cs','GameNames.cs','Market/Labels.cs','Market/PriceBook.cs']
    includes=''.join(f'<Compile Include="{escape(str(core/f))}" Link="{f}" />' for f in files)
    includes+=f'<Compile Include="{escape(str(root/"src/Poe2Pricer.App/InlinePriceLayout.cs"))}" Link="InlinePriceLayout.cs" />'
    (d/'smoke.csproj').write_text(f'<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup><ItemGroup>{includes}<PackageReference Include="OpenCvSharp4" Version="{ver}" /><PackageReference Include="{native}" Version="{ver}" /></ItemGroup></Project>')
    (d/'Program.cs').write_text(Path(__file__).with_name('Program.cs').read_text())
    tuning=(core/'Tuning.cs').read_text()
    def block(name):
        a=tuning.index('    public static class '+name+'\n')
        b=tuning.index('\n    }',a)+len('\n    }')
        return tuning[a:b]
    (d/'Stubs.cs').write_text('namespace Poe2Pricer.Core;\npublic static class Texts { public static T Failure<T>(Func<string,T> make,string key,params object?[] args) where T: Exception => make(key); }\npublic static class Tuning {\n'+'\n'.join(block(n) for n in ['Stash','Recognition','Favours','RarityCorner','Occluders','TextSizes','Labels'])+'\n}')
    (d/"LabelStubs.cs").write_text(Path(__file__).with_name("LabelStubs.txt").read_text())
    # Image codec in slim OpenCV may not support WebP; use provided PNG copy.
    from PIL import Image
    for name, src in [('shop',args.shop),('dialogue',args.dialogue)]:
        Image.open(src).convert('RGB').save(d/(name+'.png'))
    merchant_paths=[]
    for i, src in enumerate(args.merchant):
        dest=d/f'merchant-{i}.png'
        Image.open(src).convert('RGB').save(dest)
        merchant_paths.append(str(dest))
    raise SystemExit(subprocess.run([args.dotnet,'run','-c','Release','--',str(root/'data'),str(d/'shop.png'),str(d/'dialogue.png')]+[str(args.replay.resolve()) if args.replay else '',str(args.quick_replay.resolve()) if args.quick_replay else '']+merchant_paths,cwd=d).returncode)
