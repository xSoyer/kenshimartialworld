using System;
using System.Linq;
using System.IO;
using System.Numerics;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Bodies;

namespace FourGates;

static class AfterfallTests {
    internal static void Run(GameDatabase db,Action<bool,string> check) {
        check(Afterfall.Leaves.Length==80 && Path.Inheritances.Length==50 && Afterfall.Tales.Length==30 &&
            Afterfall.Leaves.Select(x=>x.town.Split('-')[0]).Distinct().Count()==80,"independent locations and clue ids");
        foreach(var (pool,school) in new[]{("49934","52210"),("49934","96498"),("48675","96219"),("62771","55663")}) {
            var tale=Afterfall.Tales.Single(t=>t.Town.StartsWith(school+"-"));
            string item=Folios.Record(tale.Art,4);
            check(tale.Lost!=null && db.Find(item)!=null && db.Find(pool+"-rebirth.mod")!.GetReferences("items").Any(r=>
                r.TargetStringId==item && r.Values.Value0==1),"lost school recovered separately "+school);
        }
        foreach(var (id,town) in new[]{("rain","50321-rebirth.mod"),("stone","50994-rebirth.mod"),("ink","55656-rebirth.mod")}) {
            string master="murim-hermit-"+id;
            string weapon="murim-legacy-"+id;
            var actor=db.Find(master)!;
            var profile=new Disciple{Rank=3,Nature=13};
            profile.SeedExpert(new CharacterCold{Name=actor.Name,RecordId=master});
            check(actor.GetBool("unique") && profile.Concealed && actor.GetInt("combat stats")>=75 &&
                db.Find(town)!.GetReferences("bar squads").Any(x=>x.TargetStringId==master+"-guest") &&
                db.Find(weapon)!.GetString("description").Length>60 && actor.GetReferences("weapons").Single().TargetStringId==weapon,
                "unique master and weapon "+id);
        }
        foreach(var (pool,key) in new[]{("49934","ink"),("48675","pulse"),("62771","chainlock")})
            check(db.Find(pool+"-rebirth.mod")!.GetReferences("items").Any(x=>x.TargetStringId=="murim-folio-"+key+"-4"),
                "archival curriculum "+key);
        var archive=db.Find("49932-rebirth.mod")!;
        check(archive.GetReferences("animals").Any(a=>a.TargetStringId=="48670-rebirth.mod" && a.Values.Value0==1)
            && archive.GetReferences("AI packages").Any(a=>a.TargetStringId=="48677-rebirth.mod")
            && archive.GetReferences("vendors").Count==2
            && db.Find("49357-rebirth.mod")!.GetReferences("animals").Count==0,"guard intact archives only");
        foreach(var (town,code,zone,seed,plant) in new[]{
            ("50243-rebirth.mod","bell","3395","4317761","mint"),
            ("50992-rebirth.mod","shields","51632","4317762","ginseng"),
            ("963-gamedata.base","mill","3247","4317763","lotus")}) {
            var key="murim-hermit-"+code;
            var npc=db.Find(key)!;
            var profile=new Disciple{Rank=3,Nature=13};
            profile.SeedExpert(new CharacterCold{Name=npc.Name,RecordId=key});
            check(profile.Concealed && npc.GetInt("combat stats")>=75 && npc.GetBool("unique") &&
                db.Find(town)!.GetReferences("bar squads").Any(x=>x.TargetStringId==key+"-guest" && x.Values.Value1==100) &&
                db.Find(key+"-guest")!.GetReferences("leader").Any(x=>x.TargetStringId==key) &&
                db.Find(key+"-guest")!.GetReferences("faction").Single().TargetStringId=="51707-rebirth.mod","concealed drifter "+code);
            check(db.OfType(FcsRecordType.SquadTemplate).Any(s=>s.GetBool("is trader") && s.GetReferences("vendors").Any(x=>x.TargetStringId==key+"-letters"))
                && db.Find(key+"-letters")!.GetReferences("items").Single().TargetStringId==key+"-note","road clue "+code);
            var biome=db.Find(zone+"-Newwworld.mod")!;
            check(biome.GetReferences("foliage").Any(x=>x.TargetStringId==Path.FieldLayer)
                && biome.GetReferences("foliage").Any(x=>x.TargetStringId==seed+"-murim-grove") &&
                db.Find(seed+"-murim-grove")!.GetReferences("meshes").Single().TargetStringId=="murim-plant-"+plant,"regional gathering "+code);
        }
        var fragments=db.OfType(FcsRecordType.VendorList).Where(r=>r.GetReferences("items").Any(x=>x.TargetStringId.StartsWith("murim-fragment-"))).ToArray();
        check(fragments.Length==4 && Enumerable.Range(0,10).All(i=>db.Find(Folios.Fragment(i))!=null &&
            fragments.Any(r=>r.GetReferences("items").Any(x=>x.TargetStringId==Folios.Fragment(i)))),"ten damaged folios in four ruin lists");
        check(Afterfall.Leaves.Select(x=>x.town).OrderBy(x=>x).SequenceEqual(
            Path.Inheritances.Select(x=>x.town).Concat(Afterfall.Tales.Select(x=>x.Town)).OrderBy(x=>x)),"each ruin or settlement has an independent leaf");
        foreach(var leaf in Afterfall.Leaves) {
            string item="murim-road-leaf-"+leaf.town.Split('-')[0];
            check(db.Find(item)!.GetPath("icon").EndsWith(leaf.pool is "49934" or "49936"?"BlueprintsLargegreen.png":"BlueprintsLargeyellow.png")
                && Folios.Studiable.Contains(item),"inventory research "+leaf.title);
            var pool=db.Find(leaf.pool+"-rebirth.mod")!.GetReferences("items");
            check(db.Find(item)?.GetString("description").Contains(leaf.line)==true &&
                pool.Any(x=>x.TargetStringId==item && x.Values.Value0==1) &&
                pool.Any(x=>x.TargetStringId.StartsWith("murim-fragment-")) &&
                pool.Any(x=>!x.TargetStringId.StartsWith("murim-")),"native salvage with old stock "+leaf.title);
        }
        // Either half of the first awakening can turn up first. Keep the record
        // of Seven and the later Alliance investigation independent as well.
        foreach(var (site,pool,detail) in new[]{
            ("58703","48675","promised Brother Wen immortality"),
            ("1366","62771","Brother Wen's soul"),
            ("1532834","49936","Seven struck the rack"),
            ("96390","62771","Murim Alliance sent twelve elders"),
            ("62796","48675","finger joint the length of a ferry"),
            ("1532814","49936","giants at Obedience"),
            ("1533506","49934","sky over Venge"),
            ("1533507","62771","carried the prisoners out")}) {
            var key="murim-road-leaf-"+site;
            check(db.Find(key)!.GetString("description").Contains(detail) &&
                db.Find(pool+"-rebirth.mod")!.GetReferences("items").Count(x=>x.TargetStringId==key && x.Values.Value0==1)==1,
                "independent puppet history in native salvage "+site);
        }
        foreach(var (zone,herb,seed,weight,_) in Afterfall.Gardens) {
            var layer=seed+"-murim-garden";
            var flora=db.Find(zone+"-Newwworld.mod")!.GetReferences("foliage");
            check(flora.Any(x=>x.TargetStringId==Path.FieldLayer) && flora.Any(x=>x.TargetStringId==layer) &&
                db.Find(layer)!.GetReferences("meshes").Any(x=>x.TargetStringId=="murim-plant-"+herb && x.Values.Value0==weight),
                "independent harvestable grove "+herb);
        }
        var starts=NewGameStart.LoadAll(db);
        foreach(var start in starts)
            check(start.Description.Contains("Sect Hall") && start.Description.Contains("Talk To") && (start.Description.Contains("examination spar") || start.Description.Contains("without an exam")) &&
                Order.All.Any(o=>start.Description.Contains(o.Seat.city) && start.Description.Contains(o.Way.Keeper)),"start directions "+start.Name);
        check(starts.Single(x=>x.Name=="Sun Valley Citizen").Description.Contains("Seek Yan Zhao at the Blazing Sun Sect Hall about 500 metres southeast of Blister Hill"),"Sun Valley directions");
        check(Afterfall.Starts.Select(x=>x.Seat).Distinct().Count()==10,"one local origin per sect");
        foreach(var o in Afterfall.Starts) {
            var id=Afterfall.StartId(o);
            var start=starts.Single(s=>s.Id==id);
            var record=db.Find(id)!;
            check(start.Name==o.Title && start.Money==o.Money && start.ForceRace.Count==0 &&
                start.FactionRelations.Count==0 && !start.ForceStartPos,"free start "+o.Key);
            check(record.GetReferences("town").Single().TargetStringId==Order.All[o.Seat].Seat.town,"start city "+o.Key);
            var squad=db.Find(record.GetReferences("squad").Single().TargetStringId)!;
            var member=squad.GetReferences(o.Count==1?"leader":"squad").Single();
            var walker=db.Find(member.TargetStringId)!;
            var pupil=new Disciple();
            o.Begin(pupil);
            check(Afterfall.OriginOf(walker.StringId)==o && start.Description.Contains(o.Summary) && !start.Description.Contains("\\n"),"origin summary "+o.Key);
            check(pupil.Rank==o.Rank && pupil.Stage==o.Stage && pupil.Experience==o.XP && pupil.Injury==o.Injury &&
                pupil.Opened==o.Rank*2 && pupil.Qi==(o.Injury==0 && (o.Rank>0 || o.XP>0)?pupil.Capacity:0) &&
                (o.Form==""?pupil.Learned==0:pupil.Equipped>=0 && Art.All[pupil.Equipped].Name==o.Form && pupil.Learned==(1<<pupil.Equipped)),"martial start "+o.Key);
            check(walker.GetReferences("inventory").Single().Values.Value0==o.Units && walker.GetReferences("weapons").Any()==o.Stick,"supplies "+o.Key);
            check(member.Values.Value0==o.Count && walker.Type==FcsRecordType.Character &&
                walker.GetReferences("inventory").Single().TargetStringId==o.Supply &&
                walker.GetReferences("clothing").Any(x=>x.TargetStringId==o.Gear),"start kit "+o.Key);
        }
        check(starts.Count(s=>s.Id=="1980-gamedata.base")==1,"Wanderer survives");
        check(Afterfall.Tales.Where(x=>x.Owner>=0).Select(x=>x.Owner).Concat(Path.Inheritances.Select(x=>x.order)).Distinct().Count()==10,
            "ruin pages cover every school");
        check(Afterfall.Tales.Take(4).Select(t=>t.Town).SequenceEqual(new[]{"47959-rebirth.mod","44852-rebirth.mod","51362-rebirth.mod","49943-rebirth.mod"}) &&
            Afterfall.Tales.Length<31,"old inscription indices and new masks");
        var lost=Afterfall.Tales.Where(t=>t.Lost!=null).ToArray();
        check(lost.Length==8 && lost.Select(t=>t.Art).Distinct().Count()==8 && lost.All(t=>t.Art.Valid &&
            !Order.All.Any(s=>s.Signature==t.Art)),"independent lost schools");
        foreach(var (t,i) in Afterfall.Tales.Select((t,i)=>(t,i))) {
            var factions=new[]{new FactionData{Id="player",Name="School"}};
            var town=TownData.From(db.Find(t.Town)!);
            var data=new PopulationData{Db=db,Sites=[new TownSite(0,town,new Vector3(0,150,0),default){Buildings=[]}],
                Factions=factions,PlayerFaction=0,Relations=FactionRelations.Build(factions),SiteFactions=[0]};
            var school=new Path();
            using var pop=new PopulationSystem(data);
            using var w=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>150),new ITickSystem[]{school,pop});
            var bag=new Inventory();
            var cold=new CharacterCold{IsPlayer=true,Stats=new CharacterStats(),Inventory=bag,Faction=0};
            var id=w.Characters.Spawn(new CharacterHot{Position=new Vector3(0,150,0)},cold,0);
            var d=new Disciple{Tale=i};
            school.Seed(w,id,d);
            string Act(int a)=>school.AfterfallAction(w,id,d,a);
            var paper=data.Items.Create(Folios.PaperId(t.Town))!;
            check(!Act(6).Contains("Copied") && d.Inscriptions==0,"no paper from standing on the ground");
            check(bag.Add(paper) && Folios.Read(paper)==(t.Art,t.Page),"physical research "+t.Name);
            check(Folios.Studiable.Contains(paper.Record) && Folios.Has(bag,t.Art,t.Page),"study from inventory");
            Folios.RecordStudy(d,bag,t.Art,t.Page);
            check(d.Inscriptions==(1<<i) && d.Transcripts==d.Inscriptions,"journal progress "+t.Name);
            if(t.Lost!=null) {
                var key=Folios.Record(t.Art,t.Page);
                check(db.Find(key)?.Name.Contains(t.Art.Name)==true && Scribe.Knows(d,bag,key),"native lost manuscript "+t.Name);
                check(school.NearbyRoadHint(w,id)=="","old leads clear after copying "+t.Name);
            }
            check(d.Knowledge==0 && d.Rank==0 && d.Standing==0,"copying grants no training or membership "+t.Name);
            Act(0); Act(1);
            check(d.Tale==i && school.AfterfallView(w,id,d).Contains(t.Last),"field notes persist "+t.Name);
            using var save=new MemoryStream();
            d.WriteAfterfall(new BinaryWriter(save)); save.Position=0;
            check(d.Transcripts==(1<<i),"paper discovered "+t.Name);
            var copy=new Disciple(); copy.ReadAfterfall(new BinaryReader(save));
            check(copy.Tale==i && copy.Transcripts==(1<<i) && copy.Inscriptions==copy.Transcripts,"inscription saved "+t.Name);
        }
        using var invalid=new MemoryStream();
        var inconsistent=new Disciple{Transcripts=1};
        inconsistent.WriteAfterfall(new BinaryWriter(invalid)); invalid.Position=0;
        bool rejected=false;
        try { new Disciple().ReadAfterfall(new BinaryReader(invalid)); }
        catch(InvalidDataException) { rejected=true; }
        check(rejected,"reject a transcript without an inscription");
    }
}

