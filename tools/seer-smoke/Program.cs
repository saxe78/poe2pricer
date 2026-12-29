using OpenCvSharp;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using System.Text.Json.Nodes;
using Poe2Pricer.App;
int tests = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new Exception("FAIL: " + message);
    Console.WriteLine("OK: " + message);
    tests++;
}
using var locator = new SeerLocator(Path.Combine(args[0], "ui"));
using var shop = Cv2.ImRead(args[1], ImreadModes.Color);
using var dialog = Cv2.ImRead(args[2], ImreadModes.Color);
Check(!shop.Empty() && !dialog.Empty(), "supplied screenshots decoded");
var grid = locator.Locate(shop);
Check(grid != null, "gift shop located");
Console.WriteLine(grid);
Check(Math.Abs(grid!.Bounds.X-72)<=3 && Math.Abs(grid.Bounds.Y-112)<=3 && Math.Abs(grid.CellSize-68.55)<=.5, "grid geometry");
Check(locator.StillThere(shop, grid), "glance recognises shop");
Check(SeerLocator.HasGiftTab(shop, grid), "positive centred gift tab");
using (var noTab = shop.Clone())
{
    Cv2.Rectangle(noTab, new Rect(grid.Bounds.X + grid.Bounds.Width/2 - 40, grid.Bounds.Y - 40, 80, 36), Scalar.All(0), -1);
    Check(!SeerLocator.HasGiftTab(noTab,grid) && locator.Locate(noTab)==null && !locator.StillThere(noTab,grid), "missing or hidden gift tab fails closed");
}
if(args.Length > 5)
{
    // The two supplied real screenshots. Their grid origins were measured
    // from the actual image; rejection is tested independently of frame matching.
    var sites = new[] { (X:98,Y:126,Name:"multi-page vendor"), (X:40,Y:118,Name:"buyback vendor") };
    Check(args.Length == 7, "both ordinary merchant fixtures supplied");
    for(int i=0;i<sites.Length;i++)
    {
        using var merchant = Cv2.ImRead(args[5+i], ImreadModes.Color);
        Check(!merchant.Empty(), sites[i].Name + " decoded");
        var bounds=new Box(sites[i].X,sites[i].Y,(int)Math.Round(12*68.55),(int)Math.Round(11*68.55));
        var vendorGrid=new FavoursGrid(UiMode.Controller,bounds,68.55,1);
        Check(!SeerLocator.HasGiftTab(merchant,vendorGrid), sites[i].Name + " extra controls rejected");
        Check(locator.Locate(merchant)==null, sites[i].Name + " initial scan rejected (zero Seer prices)");
        Check(!locator.StillThere(merchant,vendorGrid), sites[i].Name + " cached scan rejected");
        foreach(double scale in new[] {.90,1.0,1.10})
        {
            using var scaled=new Mat();
            Cv2.Resize(merchant,scaled,new Size(),scale,scale,InterpolationFlags.Linear);
            using var padded=new Mat(1440,2560,MatType.CV_8UC3,Scalar.All(25));
            int ox=260,oy=180;
            using(var dst=new Mat(padded,new Rect(ox,oy,scaled.Width,scaled.Height))) scaled.CopyTo(dst);
            var scaledGrid=new FavoursGrid(UiMode.Controller,new Box(ox+(int)Math.Round(bounds.X*scale),oy+(int)Math.Round(bounds.Y*scale),(int)Math.Round(bounds.Width*scale),(int)Math.Round(bounds.Height*scale)),68.55*scale,1);
            Check(!SeerLocator.HasGiftTab(padded,scaledGrid), sites[i].Name + $" tab rejected at scale {scale}");
            Check(locator.Locate(padded)==null && !locator.StillThere(padded,scaledGrid), sites[i].Name + $" both paths rejected at scale {scale}");
        }
        // Move the merchant's grid to exactly the previous Seer position, as
        // in a direct transition. Even a shared frame must not keep prices.
        using var aligned=new Mat(1200,1400,MatType.CV_8UC3,Scalar.All(25));
        int ax=120+grid.Bounds.X-bounds.X, ay=60+grid.Bounds.Y-bounds.Y;
        using(var dst=new Mat(aligned,new Rect(ax,ay,merchant.Width,merchant.Height))) merchant.CopyTo(dst);
        var prior=grid with { Bounds = new Box(120+grid.Bounds.X,60+grid.Bounds.Y,grid.Bounds.Width,grid.Bounds.Height) };
        Check(!locator.StillThere(aligned,prior), sites[i].Name+" clears previous Seer labels on identical grid position");
    }
}
Check(locator.Locate(dialog) == null, "dialogue rejected");
Check(!locator.StillThere(dialog,grid), "glance rejects closed shop");
var recognizer = new Recognizer(Path.Combine(args[0], "catalog"));
var corners = new RarityCorners(Path.Combine(args[0], "ui"), recognizer.Catalog);
var reading = recognizer.Recognize(shop, grid, SeerLocator.Columns, SeerLocator.Rows, uniquesOnly:true);
foreach(var item in reading.Items)
{
    var tl = corners.TopLeft(shop,item.Bounds);
    var br = corners.BottomRight(shop,item.Bounds);
    Console.WriteLine($"{item.Column},{item.Row} {item.Columns}x{item.Rows} {item.Name} {item.Score:F3} uncertain={item.Uncertain} corners={tl:F2}/{br:F2}");
}
Console.WriteLine($"Recognized {reading.Items.Length}, certain {reading.Items.Count(x=>!x.Uncertain)}, unassigned {reading.UnassignedCells}");
Check(reading.Items.Length == 13 && reading.Items.All(i=>!i.Uncertain), "all 13 pictured unique items confidently identified");
Check(reading.UnassignedCells == 0, "no occupied cells left unread");
using var occluders = new OccluderDetector(Path.Combine(args[0], "ui"));
var pops = occluders.Detect(shop,grid);
foreach(var pop in pops) Console.WriteLine($"Occluder: {pop}");
var eligible = reading.WithoutOccluded(pops).Items.Where(i=>corners.AtSeerUnique(shop,i.Bounds)).ToArray();
Check(eligible.Length == 13, "all 13 survive real popup and orange unique-corner filters");
using(var recolored=shop.Clone())
{
    // Keep every shape/brightness but turn the whole image grayscale: the
    // previous grayscale-only rarity filter could not tell a blue/gray corner.
    Cv2.CvtColor(recolored,recolored,ColorConversionCodes.BGR2GRAY);
    Cv2.CvtColor(recolored,recolored,ColorConversionCodes.GRAY2BGR);
    Check(eligible.All(i=>!corners.AtSeerUnique(recolored,i.Bounds)), "gray/unknown rarity never yields a Seer price");
}
var initialQuick = SeerQuickMask.Capture(shop,grid);
using(var blankTab=shop.Clone())
{
    Cv2.Rectangle(blankTab, new Rect(grid.Bounds.X + grid.Bounds.Width/2 - 40, grid.Bounds.Y - 40, 80, 36), Scalar.All(0), -1);
    Check(!locator.StillThere(blankTab,grid,initialQuick,eligible), "missing tab without covered stock cannot retain cached prices");
}
if(args.Length > 5)
{
    int[] originsX=[98,40], originsY=[126,118];
    for(int i=0;i<2;i++)
    {
        using var merchant=Cv2.ImRead(args[5+i],ImreadModes.Color);
        var vendorGrid=grid with { Bounds=new Box(originsX[i],originsY[i],grid.Bounds.Width,grid.Bounds.Height) };
        var oldStock=eligible.Select(x=>x with { Bounds=FavoursLocator.CellBox(vendorGrid,x.Column,x.Row,x.Columns,x.Rows) }).ToArray();
        Check(!locator.StillThere(merchant,vendorGrid,initialQuick,oldStock), "merchant cannot inherit confirmed Seer stock "+i);
    }
}
// Use deterministic mock data to verify the actual price/label path.
var byName=eligible.Select(i=>i.Name).Distinct().ToArray();
var lines=new JsonArray();
for(int n=0;n<byName.Length;n++)
    lines.Add(new JsonObject { ["name"]=byName[n], ["baseType"]="test", ["primaryValue"]=.1m+n*.2m, ["listingCount"]=25 });
var book=new PriceBook("test");
var json=new JsonObject { ["core"]=new JsonObject { ["primary"]="divine", ["rates"]=new JsonObject { ["exalted"]=100m, ["chaos"]=10m } }, ["lines"]=lines };
book.AddUniques(json,"UniqueArmours");
var labels=Labels.For(eligible,book,0);
Check(labels.Length==13 && labels.All(l=>l.Text!=null),"13 actual label factory prices with fixture data");
Check(labels.Any(l=>l.Unit=="div") && labels.Any(l=>l.Unit=="ex"),"mixed currencies appropriate to selected unit");
Check(labels.Count(l=>l.MostValuable)==eligible.Count(i=>i.Name==byName[^1]),"highest market value highlighted");
Check(Labels.For(eligible,book,100).All(l=>l.Mark=="<"),"minimum price threshold respected");
Check(Labels.For(eligible,new PriceBook("empty"),0).All(l=>l.Mark=="?"),"missing price is not invented");
Check(Labels.For(eligible.Select(i=>i with { Uncertain=true }),book,0).Length==0,"ambiguous unique has no price");

Check(reading.WithoutOccluded([new Occluder("tooltip-unique",reading.Items[0].Bounds,1)]).Items.Length==12, "covered unique has no price");
using(var paddedDialog=new Mat(1440,2560,MatType.CV_8UC3,Scalar.All(25)))
{
    using(var target=new Mat(paddedDialog,new Rect(100,100,dialog.Width,dialog.Height))) dialog.CopyTo(target);
    Check(locator.Locate(paddedDialog)==null,"full screen dialogue rejected");
}
using(var wrong=shop.Clone())
{
    Cv2.Rectangle(wrong,new Rect(252,881,48,51),Scalar.All(0),-1);
    Check(locator.Locate(wrong)==null,"initial detection needs the search button");
    Check(locator.StillThere(wrong,grid),"already open shop tolerates one covered anchor");
}

Check(reading.Items.Any(x=>x.Row+x.Rows==11), "last row included");
Check(RegionPartitioner.Select([new RegionCandidate(11,10,1,1,.9,7),new RegionCandidate(7,0,1,1,.9,8)],12,11).Order().SequenceEqual(new[] {7,8}),"132 cell partition retains last bit");
foreach(double scale in new[] {.95,1.025,1.08})
{
    using var image = new Mat();
    Cv2.Resize(shop,image,new Size(),scale,scale,InterpolationFlags.Linear);
    using var padded = new Mat(1440,2560,MatType.CV_8UC3,Scalar.All(25));
    using(var target=new Mat(padded,new Rect(260,180,image.Width,image.Height))) image.CopyTo(target);
    var at=locator.Locate(padded);
    Check(at!=null,$"shop located on a full screen at scale {scale}");
    Check(Math.Abs(at!.Bounds.X-(260+72*scale))<=4 && Math.Abs(at.Bounds.Y-(180+112*scale))<=4 && Math.Abs(at.CellSize-68.55*scale)<=.7,$"scaled grid coordinates {scale}");
    Check(locator.StillThere(padded,at),$"glance after scaling {scale}");
    var scaledRead=recognizer.Recognize(padded,at,SeerLocator.Columns,SeerLocator.Rows,uniquesOnly:true);
    Check(scaledRead.Items.Length==13 && scaledRead.Items.All(i=>!i.Uncertain),$"all 13 recognised at scale {scale}");
    Check(SeerLocator.HasGiftTab(padded,at), $"positive tab at scale {scale}");
    Check(scaledRead.Items.All(i=>corners.AtSeerUnique(padded,i.Bounds)), $"all 13 orange corner filters at scale {scale}");
}
// Verify retained prices across controller-only movements, actual removal and covered cells.
var obs = SeerStockObservation.Capture(shop,grid);
Check(eligible.All(i=>!obs.Empty(i)), "initial stock has no falsely empty item");
var emptyCells = Enumerable.Range(0,132).Where(c=>!eligible.SelectMany(SeerStockObservation.Cells).Contains(c)).ToArray();
Check(emptyCells.All(obs.Empty), "all ordinary empty cells correctly recognised");
using(var focus=shop.Clone())
{
    var cell=FavoursLocator.CellBox(grid,7,4,1,1);
    var selected=eligible.First().Bounds;
    var gold=new Scalar(120,215,255);
    Cv2.Rectangle(focus,cell.Rect(),gold,4);
    Cv2.Line(focus,new Point(cell.X+cell.Width/2-8,cell.Bottom-4),new Point(cell.X+cell.Width/2,cell.Bottom-12),gold,3);
    Cv2.Line(focus,new Point(cell.X+cell.Width/2,cell.Bottom-12),new Point(cell.X+cell.Width/2+8,cell.Bottom-4),gold,3);
    Cv2.Rectangle(focus,selected.Rect(),gold,4);
    var now=SeerStockObservation.Capture(focus,grid);
    Check(!now.NeedsRead(obs,grid,eligible,[],[]),"controller border and caret are not stock changes");
    var remembered=now.Merge(obs,eligible,[],[]);
    Check(remembered.Length==13 && now.Visible(obs,remembered,[]).Length==13,"all prices retained with focus on occupied and empty cells");
}
using(var bought=shop.Clone())
{
    var removed=eligible.First();
    var emptyCell=FavoursLocator.CellBox(grid,11,0,1,1);
    using var patch=new Mat(shop,emptyCell.Rect());
    foreach(int c in SeerStockObservation.Cells(removed))
    {
        var cell=FavoursLocator.CellBox(grid,c%12,c/12,1,1);
        using var target=new Mat(bought,cell.Rect());
        Cv2.Resize(patch,target,target.Size());
    }
    var now=SeerStockObservation.Capture(bought,grid);
    var remembered=now.Merge(obs,eligible,[],[]);
    Check(now.Empty(removed) && remembered.Length==12 && !remembered.Contains(removed),"purchase removes only purchased item's price");
    Check(now.Visible(obs,remembered,[]).Length==12,"all other prices stay visible after purchase");
}
var cover=new Occluder("tooltip-unique",SeerStockObservation.PriceSpot(eligible[0]),1);
Check(obs.Merge(obs,eligible,[],[cover]).Length==13,"tooltip preserves cached stock");
using(var covered=shop.Clone())
{
    var bottom=eligible[0].Row+eligible[0].Rows-1;
    var box=FavoursLocator.CellBox(grid,eligible[0].Column,bottom,eligible[0].Columns,1);
    using var part=new Mat(covered,box.Rect());
    part.ConvertTo(part,part.Type(),.2);
    var now=SeerStockObservation.Capture(covered,grid);
    Check(now.Visible(obs,eligible,[cover]).Length==12,"tooltip hides only obstructed plate");
    Check(now.Merge(obs,eligible,[],[cover]).Length==13,"covered name retained even while art darkens");
}
Check(obs.Visible(obs,eligible,[cover]).Length==13,"overestimated tooltip bounds do not hide unchanged price");
Check(obs.Visible(obs,eligible,[]).Length==13,"hidden price immediately restored when tooltip goes");
Check(Labels.ForSeer(eligible,book,0).All(l=>l.InlineCurrency && l.Text!=null),"Seer numeric labels select inline currency");
Check(labels.All(l=>!l.InlineCurrency),"other windows retain original price layout");
Check(Labels.ForSeer(eligible,new PriceBook("empty"),0).All(l=>!l.InlineCurrency && l.Mark=="?"),"no currency on unknown prices");
foreach(double width in new[]{56d,68d,136d,204d})
foreach(double tw in new[]{10d,35d,73d})
{
    var fitted=InlinePriceLayout.Fit(100,50,width,72,tw,22,true);
    Check(fitted.X >= 102-1e-6 && fitted.X+fitted.Width*fitted.Scale<=100+width-2+1e-6
        && Math.Abs(fitted.Y+fitted.Height*fitted.Scale-120)<1e-6
        && fitted.OrbX+fitted.OrbSize < fitted.TextX
        && Math.Abs(fitted.X+fitted.Width*fitted.Scale/2-(100+width/2))<1e-6,
        $"one bottom-centred plate: item width {width}, text width {tw}");
}
if(args.Length>3 && args[3].Length>0)
{
    var paths=Directory.GetFiles(args[3],"*.png").Order().ToArray();
    Check(paths.Length>1,"recorded frames available");
    using var first=Cv2.ImRead(paths[0],ImreadModes.Color);
    var replayGrid=locator.Locate(first);
    Check(replayGrid!=null,"shop grid located in actual recording");
    Console.WriteLine(replayGrid);
    var known=eligible.Select(i=>i with { Bounds=FavoursLocator.CellBox(replayGrid!,i.Column,i.Row,i.Columns,i.Rows) }).ToArray();
    var before=SeerStockObservation.Capture(first,replayGrid!);
    var reference=before;
    var quickReference=SeerQuickMask.Capture(first,replayGrid!);
    Occluder[] previousPopups=[];
    int openFrames=0, clearFrames=0, partiallyCovered=0;
    var initial=known.Length;
    int rereads=0;
    foreach(var path in paths)
    {
        using var image=Cv2.ImRead(path,ImreadModes.Color);
        if(!locator.StillThere(image,replayGrid!,quickReference,known))
        {
            Console.WriteLine($"Shop closed at {Path.GetFileName(path)}");
            break;
        }
        openFrames++;
        var now=SeerStockObservation.Capture(image,replayGrid!);
        var actualPopups=occluders.Detect(image,replayGrid!);
        if(now.NeedsRead(before,replayGrid!,known,previousPopups,actualPopups)) rereads++;
        known=now.Merge(before,known,[],actualPopups);
        var visible=now.Visible(reference,known,actualPopups);
        Console.WriteLine($"{Path.GetFileName(path)} cached={known.Length}, visible={visible.Length}, popups={actualPopups.Length}");
        if(known.Length!=initial || visible.Length==0) throw new Exception("Cached price(s) disappeared in "+path);
        if(!actualPopups.Any(p=>p.Bounds.Intersects(replayGrid!.Bounds)))
        {
            clearFrames++;
            if(visible.Length!=initial) throw new Exception("Price missing from unobstructed shop in "+path);
        }
        else if(visible.Length<initial) partiallyCovered++;
        previousPopups=actualPopups;
        before=now;
    }
    Check(known.Length==13 && openFrames>=25,$"all 13 identities retained across {openFrames} recorded open-shop frames ({rereads} potential rereads, no global clear)");
    Check(clearFrames>=20,$"all 13 prices visible in {clearFrames} unobstructed recorded frames");
    Check(partiallyCovered>0,$"uncovered prices preserved during {partiallyCovered} recorded frames with overlapping tooltips");
}
// Fast path: no detector, OCR, recognition or market request. Use the same
// production show-mask state to simulate a follow finishing after a glance.
var baseline=SeerQuickMask.Capture(shop,grid);
Check(baseline.Hidden(baseline,eligible).Length==0,"quick mask: all prices visible on clean frame");
using(var focus=shop.Clone())
{
    var box=FavoursLocator.CellBox(grid,7,4,1,1);
    Cv2.Rectangle(focus,box.Rect(),new Scalar(120,215,255),4);
    Cv2.Rectangle(focus,eligible[0].Bounds.Rect(),new Scalar(120,215,255),4);
    Check(SeerQuickMask.Capture(focus,grid).Hidden(baseline,eligible).Length==0,"quick mask: controller movement alone preserves every price");
}
using(var dim=shop.Clone())
{
    var item=eligible[0];
    var box=SeerStockObservation.PriceSpot(item);
    using var coverArea=new Mat(dim,new Rect(box.X,box.Y-20,box.Width,box.Height+20));
    coverArea.ConvertTo(coverArea, coverArea.Type(), .2);
    var hidden=SeerQuickMask.Capture(dim,grid).Hidden(baseline,eligible);
    Check(hidden.SequenceEqual(new[]{item.Bounds}),"quick mask: only the newly covered price is hidden on the first capture");
    var state=new QuickPriceVisibility();
    var all=Labels.ForSeer(eligible,book,0);
    state.SetFollow([]);
    Check(state.Apply(all).Length==13,"initial follow publishes full prices");
    Check(state.SetQuick(hidden) && state.Apply(all).Length==12,"glance immediately hides a price during a follow");
    state.SetFollow([]); // old, unobstructed capture finishes later
    Check(state.Apply(all).Length==12,"stale follow cannot re-show the covered price");
    Check(state.SetQuick([]) && state.Apply(all).Length==13,"first clear glance restores all cached prices");
    state.SetFollow(hidden); // old covered capture finishes later
    Check(state.Apply(all).Length==13,"stale follow cannot hide restored prices");
    state.SetQuick(hidden);
    state.Reset();
    Check(state.Apply(all).Length==13,"closing shop clears transient mask");
}
if(args.Length>4 && args[4].Length>0)
{
    var paths=Directory.GetFiles(args[4],"*.jpg").Order().ToArray();
    Check(paths.Length>=50,"new tooltip replay frames available");
    using var first=Cv2.ImRead(paths[0],ImreadModes.Color);
    var rg=locator.Locate(first);
    Check(rg!=null,"English shop detected in new recording");
    Console.WriteLine(rg);
    var known=eligible.Select(i=>i with {Bounds=FavoursLocator.CellBox(rg!,i.Column,i.Row,i.Columns,i.Rows)}).ToArray();
    var clean=SeerQuickMask.Capture(first,rg!);
    var state=new QuickPriceVisibility();
    var full=Labels.ForSeer(known,book,0);
    // Verified against the stable tooltip positions in the video viewer
    // (4 fps, first frame t=1.5): shield, armour, robe, belt.
    var expected=new Dictionary<int,int[]>
    {
        [0]=[], [6]=[0,1,2,3,4,6,7], [14]=[3,6,7,9,10],
        [22]=[2,3,6,7,9], [30]=[0,1,2,3], [42]=[], [54]=[]
    };
    int open=0, clear=0, coveredFrames=0;
    double ms=0, worst=0;
    for(int i=0;i<paths.Length;i++)
    {
        using var image=Cv2.ImRead(paths[i],ImreadModes.Color);
        if(!locator.StillThere(image,rg!,clean,known)) { Console.WriteLine($"anchor miss {i}"); continue; }
        open++;
        var timer=System.Diagnostics.Stopwatch.StartNew();
        var hidden=SeerQuickMask.Capture(image,rg!).Hidden(clean,known);
        timer.Stop();
        ms+=timer.Elapsed.TotalMilliseconds; worst=Math.Max(worst,timer.Elapsed.TotalMilliseconds);
        state.SetQuick(hidden);
        state.SetFollow([]); // an old follow tries to draw all prices
        var visible=state.Apply(full);
        var indices=known.Select((item,index)=>(item,index)).Where(p=>hidden.Contains(p.item.Bounds)).Select(p=>p.index).ToArray();
        Console.WriteLine($"{1.5+i*.25:F2}s hidden={string.Join(",",indices)} visible={visible.Length}");
        if(visible.Length!=13-hidden.Length || visible.Length==0) throw new Exception("mask hid unrelated labels");
        if(hidden.Length==0) clear++; else coveredFrames++;
        if(expected.TryGetValue(i,out var wanted))
            Check(indices.SequenceEqual(wanted),$"recorded stable frame {1.5+i*.25:F2}s: exact expected hidden item indices");
    }
    Check(open>=50 && clear>=5 && coveredFrames>=20,$"new replay: {open} open frames, {clear} clean, {coveredFrames} with covered prices; no global clear");
    Console.WriteLine($"Quick-mask processing only (excluding capture): mean {ms/open:F2} ms, max {worst:F2} ms");
}
Console.WriteLine($"Passed {tests} checks");
