using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using HarmonyLib;
using Meitou.Data;
using Meitou.Data.World;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation.Bodies;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Combat;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using FourGates;

if(args is ["careers"]) { CareerStudy.Run(); return; }
int checks = 0;
void Assert(bool pass, string what) {
    if (!pass) throw new Exception(what);
    checks++;
}
if(args is ["compatibility"]) {
    var release=System.Reflection.Assembly.LoadFrom("mod/Kenshi Martial World/MartialWorld.dll");
    var contract=Compatibility.Contract();
    var notices=new List<string>();
    var plan=Compatibility.Inspect(release,contract,notices.Add);
    Assert(plan.Count>50 && notices.Count==0,"clean preflight: "+string.Join("; ",notices));
    foreach(var optional in plan.Where(t=>Compatibility.Optional(t)!=null)) {
        notices.Clear();
        var changed=contract.Where(s=>!s.StartsWith(optional.FullName+"|",StringComparison.Ordinal)).ToArray();
        var remaining=Compatibility.Inspect(release,changed,notices.Add);
        Assert(remaining.SequenceEqual(plan.Where(t=>t!=optional)) && notices.Count==1 &&
            notices[0].Contains(Compatibility.Optional(optional)!),"isolated optional hook "+optional);
    }
    foreach(string key in new[]{"SaveLoader.","ProductionSystem.","CombatSystem.","AutonomySave."}) {
        var changed=contract.Where(s=>!s.Contains(key)).ToArray();
        bool refused=false;
        try { Compatibility.Inspect(release,changed,notices.Add); }
        catch(InvalidOperationException e) { refused=e.Message.Contains(key); }
        Assert(refused,"required binding "+key);
    }
    int calls=0;
    notices.Clear();
    var effect=Compatibility.Cosmetic<int>("test",_=>{calls++;throw new MissingMethodException();},notices.Add);
    effect(0); effect(1);
    Assert(calls==1 && notices.Count==1,"one warning for a missing draw API");
    Console.WriteLine($"{checks} compatibility checks passed");
    return;
}
NetCommandTests.Run(Assert);
foreach(var gender in new[]{"male","female"}) {
    string folder=gender+"_skeleton";
    var rig=new Meitou.Data.Characters.SkeletonRig(Meitou.Data.Ogre.OgreSkeletonReader.ReadFile(
        System.IO.Path.Combine(args[0],"data","character","meshes",folder,folder+".skeleton")));
    var sample=rig.Rent();
    sample.PoseDerived(null,[new Meitou.Data.Characters.ActiveLayer(rig.Layer(null,"sitting idle")!,0,1)],Meditation.Build(rig));
    Vector3 At(string name)=>sample.BoneTransform(rig.Handle("Bip01 "+name)!.Value).Translation;
    Assert(At("L Calf").X>3 && At("R Calf").X< -3 && At("L Foot").X<At("R Foot").X &&
        At("L Foot").Y>At("R Foot").Y && At("Head").Y>8,gender+" crossed ankles and upright spine");
    rig.Return(sample);
}
foreach(bool home in new[]{false,true}) for(int rank=0;rank<=(home?4:3);rank++) {
    var actor=new Disciple{Standing=rank,SectId=home?"player":Order.All[0].Id,ApplicantSect=rank==0?Order.All[0].Id:""};
    var commands=FourGates.Path.SectCommands(actor);
    Assert(commands.Length<=10 && commands.Select(x=>(x.Action,x.Page)).Distinct().Count()==commands.Length,"sect buttons fit");
    Assert(commands.Any(x=>x.Action==Move.Mission)==(home && rank is 1 or 2) &&
        commands.Any(x=>x.Action==Move.HallJob)==(!home && rank>0) &&
        commands.Any(x=>x.Action==Move.Heir)==(home && rank is 2 or 3),"sect actions by rank");
    Assert(commands.Any(x=>x.Action==Move.Living && x.Page==2)==(home && rank>0) &&
        commands.Any(x=>x.Action==Move.Commission)==(home && rank is >=1 and <=3) &&
        !commands.Any(x=>x.Action==Move.WithdrawExam) &&
        commands.Any(x=>x.Confirm && x.Action==(rank==4?Move.Retire:Move.Leave))==(rank>0),"registrar handles exams and work");
}
var file = FcsReader.ReadFile("mod/Kenshi Martial World/Kenshi Martial World.mod");
Assert(file.Records.Count==0,"data header");
var db=new GameDatabase();
foreach(var name in new[]{"gamedata.base","Newwworld.mod","Dialogue.mod","rebirth.mod"})
    db.Apply(FcsReader.ReadFile(System.IO.Path.Combine(args[0],"data",name)),name);
if(args.Length>1 && args[1]!="duels") {
    if(args.Length>2 && args[2]=="installed") {
        var install=Meitou.Content.GameInstall.Open(args[0]);
        Assert(Meitou.Content.ModList.ReadEnabled(install).SequenceEqual(new[]{"Kenshi Martial World"}),"load order");
        Assert(Meitou.Modding.ModHost.EnabledCodeMods(install).Select(m=>m.Name).SequenceEqual(new[]{"Kenshi Martial World"}),"discovery");
        Console.WriteLine("Only Kenshi Martial World enabled and discovered.");
    }
    var info = new Meitou.Content.ModInfo("Kenshi Martial World",System.IO.Path.GetFullPath(args[1]),Meitou.Content.ModSource.Local);
    var mods=new[]{info};
    var version = ClientVersion.Read();
    Console.WriteLine($"ModHost compatibility check {version} using client {ClientVersion.Read()}");
    var host = Meitou.Modding.ModHost.Prepare(mods,null,version);
    host.EditData(db,new System.Collections.Generic.HashSet<string>{"Kenshi Martial World"});
    for(int size=2;size<=4;size++) {
        var shifts=Enumerable.Range(0,96).Select(i=>Enumerable.Range(0,size).Count(k=>FourGates.Path.WatchShift(k,size,i/4d))).ToArray();
        Assert(shifts.All(n=>n>=1) && shifts.Any(n=>n>=2),"guard shifts overlap across midnight");
        Assert(Enumerable.Range(0,size).All(k=>Enumerable.Range(0,96*size).Count(i=>FourGates.Path.WatchShift(k,size,i/4d))<=56*size),"wardens have off-duty time");
    }
    Assert(!FourGates.Path.WatchShift(0,1,0) && FourGates.Path.WatchShift(0,1,12),"lone tower warden can sleep");
    if(args.Length>2 && args[2]=="chapters") {
        var levels=WorldLevelData.LoadBaseGame(Meitou.Content.GameInstall.Open(args[0]),true);
        Assert(db.Find("51707-rebirth.mod")?.Type==FcsRecordType.Faction,"road news Drifters faction");
        foreach(var relic in Afterfall.Leaves) {
            var foundSites=levels.Towns().Where(s=>s.TownId==relic.town).ToArray();
            Assert(foundSites.Length>0,"placed inheritance "+relic.title);
            Console.WriteLine($"Road site {relic.title} / {relic.town} / {foundSites[0].InstanceId} / {foundSites[0].Position}");
        }
        var bathParts=db.Find("murim-bath")!.GetReferences("parts");
        Assert(bathParts.Select(p=>p.TargetStringId).SequenceEqual(new[]{"murim-bath-part","murim-bath-water"}),"bath shell and infusion");
        var timber=db.Find(db.Find("murim-bath-part")!.GetReferences("material").Single().TargetStringId)!;
        foreach(var map in new[]{"texture map","normal map","metalness map"})
            Assert(timber.Filenames[map]==db.Find("3403-otto.mod")!.Filenames[map+" 2"],"worn barrel "+map);
        var layouts=new BuildingLayouts(db,levels.Interiors);
        ResidentRuins.Apply(db,levels,layouts);
        var buildings=TownBuildings.Build(db,levels,layouts,(_,_)=>0,true);
        var fallen=levels.Towns().Where(x=>x.TownId=="47958-rebirth.mod")
            .SelectMany(t=>buildings[t.InstanceId]).Where(b=>b.BuildingId=="4104-D-TwoStorey.mod").ToArray();
        Assert(fallen.Length==2 && fallen.Count(b=>b.Position.X < -80000)==1,"two distinct fallen watchtower walls");
        var chapterShapes=new Meitou.Simulation.Navigation.BuildingFootprints(Meitou.Content.GameInstall.Open(args[0]),db,levels);
        using var topo=TerrainHeightmap.Open(Meitou.Content.GameInstall.Open(args[0]));
        var campusPieces=levels.Buildings().Where(b=>Grounds.Added(b.InstanceId)).ToArray();
        foreach(var b in campusPieces) {
            var role=b.InstanceId.Split("-yard-")[1];
            if(!Grounds.Sites.Any(st=>st.Homes.Any(p=>p.Role==role)))continue;
            var pos=b.Position;
            pos.Y=b.WorldY!.Value;
            var fp=chapterShapes;
            var f=fp.Wait(b.BuildingId)!;
            var ps=f.Place(pos,b.Rotation);
            foreach(var o in campusPieces) {
                if(b==o || Math.Abs(b.Position.X-o.Position.X)>640 || Math.Abs(b.Position.Z-o.Position.Z)>640)continue;
                var other=fp.Wait(o.BuildingId);if(other==null)continue;
                var gap=Math.Min(ps.Min(v=>other.Gap(o.Position,o.Rotation,v)),other.Place(o.Position,o.Rotation).Min(v=>f.Gap(pos,b.Rotation,v)));
                Assert(gap>=12,$"clearance {b.InstanceId} {o.InstanceId} {gap}");
            }
            var m=fp.Mesh(b.BuildingId,false);var doors=fp.MeshDoors(b.BuildingId,false);
            for(int i=0;i<m.Count;i++)if(doors[i]>=0) {
                var v=m[i].Vertices.Select(x=>Vector3.Transform(x,b.Rotation)+pos).ToArray();
                float x=v.Average(p=>p.X),doorZ=v.Average(p=>p.Z);
                Console.WriteLine($"ACCESS {b.InstanceId} {x:F0} {doorZ:F0} {v.Min(p=>p.Y)-topo.HeightAt(x,doorZ):F1} {ps.Max(v=>topo.HeightAt(v.X,v.Y))-pos.Y:F1}");
            }
        }
        var auditSites=new System.Collections.Generic.List<Meitou.Simulation.Population.TownSite>();
        foreach(var sect in Order.All) {
            Assert(db.Find(sect.Registrar)?.Type==FcsRecordType.Character,"chapter officer "+sect.Name);
            var hallMembers=db.Find(sect.Chapter)!.GetReferences("squad");
            bool district=true;
            string quarters="murim-"+sect.Code+"-quarters";
            if(district) {
                var household=db.Find(quarters)!;
                Assert(!hallMembers.Any(x=>x.TargetStringId==sect.Junior) &&
                    household.GetReferences("leader").Single().TargetStringId==sect.Junior &&
                    household.GetReferences("squad").Single(x=>x.TargetStringId==sect.Junior).Values.Value0==5,
                    "six juniors assigned once "+sect.Name);
            } else Assert(hallMembers.Single(x=>x.TargetStringId==sect.Junior).Values.Value0==6,"resident juniors "+sect.Name);
            Assert(
                (sect.Code!="mist"?!hallMembers.Any(x=>x.TargetStringId==sect.Peer):hallMembers.Single(x=>x.TargetStringId==sect.Peer).Values.Value0==2) &&
                hallMembers.Single(x=>x.TargetStringId==sect.Tutor).Values.Value0==1 &&
                hallMembers.Any(x=>x.TargetStringId==sect.Senior)==sect.Principal(sect.Registrar),"chapter staffing "+sect.Name);
            Assert(db.Find(sect.Junior)?.GetInt("combat stats")==30 && db.Find(district?quarters:sect.Chapter)!.GetReferences("squad").Any(r=>r.TargetStringId==sect.Junior),"chapter junior "+sect.Name);
            var site=levels.Towns().First(x=>x.TownId==sect.Seat.town);
            var town=TownData.From(db.Find(site.TownId)!);
            var houses=buildings[site.InstanceId];
            auditSites.Add(new Meitou.Simulation.Population.TownSite(auditSites.Count,town,default,default){Buildings=houses});
            var homes=ResidentHomes.Assign(db,town,FactionData.From(db.Find(town.Faction!)!),houses,null);
            if(district) {
                var dorm=homes.Single(x=>x.Template.Id==quarters).Building;
                Assert(dorm.HasInterior && !dorm.Destroyed && dorm.Beds>=6 && dorm.ResidentsTemplate==quarters &&
                    !dorm.IsShop && !dorm.IsBar,"six usable beds "+sect.Name+" "+dorm.Beds);
                Console.WriteLine($"District {sect.Code} {dorm.Key} {dorm.Name} {dorm.Position} beds {dorm.Beds}");
                var protectedHomes=ResidentHomes.Assign(db,town,FactionData.From(db.Find(town.Faction!)!),houses,null,
                    new HashSet<string>{dorm.Key});
                Assert(!protectedHomes.Any(x=>x.Building.Key==dorm.Key),"protect player property "+sect.Code);
            }
            if(Grounds.For(sect.Code) is {} sitePlan) {
                var existing=ResidentHomes.Assign(db,town,FactionData.From(db.Find(town.Faction!)!),houses.Where(b=>!Grounds.Added(b.InstanceId)).ToArray(),null);
                Assert(existing.Select(x=>(x.Building.Key,x.Template.Id)).SequenceEqual(homes.Take(existing.Count()).Select(x=>(x.Building.Key,x.Template.Id))),"preserve addresses "+sect.Code);
                foreach(var pad in sitePlan.Homes) {
                    var room=homes.SingleOrDefault(x=>x.Building.InstanceId==sitePlan.Prefix+pad.Role);
                    Assert(room.Building!=null && room.Template.Id==Grounds.Template(sect.Code,pad.Role) &&
                           !room.Building.Destroyed && room.Building.HasInterior && !room.Building.IsShop && !room.Building.IsBar,
                           "ground "+sect.Code+" "+pad.Role);
                    if(sect.Code=="mist" && pad.Role=="quarters") {
                        var barracks=layouts.Find(db.Find(room.Building!.BuildingId)!,room.Template.LayoutInterior,false)!;
                        var targets=layouts.Items(barracks,room.Building.Resolved!.Value.Placement)
                            .Select(x=>x.Building.StringId).Where(x=>x is "898-gamedata.base" or "1893-gamedata.base" or "1896-gamedata.base");
                        Assert(targets.SequenceEqual(new[]{"898-gamedata.base","898-gamedata.base","1893-gamedata.base","1896-gamedata.base"}),
                            "Mongrel tiered tower practice");
                    }
                    Console.WriteLine($"Ground {sect.Code} {pad.Role} {room.Building!.Beds} {room.Building.Position}");
                }
            }
            if(sect.Code=="sun") {
                var yard=homes.Where(x=>x.Building.InstanceId.StartsWith(SunCompound.Prefix,StringComparison.Ordinal)).ToArray();
                Assert(yard.All(y=>SunCompound.Within(y.Building.Position)) &&
                    !SunCompound.Within(new(SunCompound.X-650,0,SunCompound.Z)),"Sun seat defence perimeter");
                Assert(yard.Length==14 && yard.Select(x=>x.Building.Key).Distinct().Count()==14,"distinct Sun households");
                foreach(var spec in SunHomes.Homes) {
                    var room=yard.Single(x=>x.Template.Id=="murim-sun-"+spec.Suffix);
                    var b=room.Building;
                    Assert(b.InstanceId==SunCompound.Prefix+spec.Suffix && b.BuildingId==spec.Model &&
                        b.HasInterior && !b.Destroyed && !b.IsShop && !b.IsBar,"Sun "+spec.Suffix);
                    var protectedSite=ResidentHomes.Assign(db,town,FactionData.From(db.Find(town.Faction!)!),houses,null,new HashSet<string>{b.Key});
                    Assert(!protectedSite.Any(x=>x.Building.Key==b.Key),"protected Sun "+spec.Suffix);
                    if(spec.Suffix=="leader") Assert(room.Template.Leader==null,"reserve residence without spawning a second ruler");
                    for(int rank=0;rank<=7;rank++) {
                        var member=new Disciple{SectId=sect.Id,Standing=Math.Min(3,rank),NpcOffice=rank>=4?rank:0};
                        bool access=spec.Suffix switch {
                            "leader"=>rank==6,"elders"=>rank>=5,"inner"=>rank>=2,"core"=>rank>=3,
                            "northwatch" or "southwatch" or "guard"=>rank>=4,_=>rank>0};
                        Assert(FourGates.Path.SunRank(room.Template.Id,member)==access,"Sun rank "+rank+" "+spec.Suffix);
                    }
                }
            }
            var hall=homes.FirstOrDefault(x=>x.Template.Id==sect.Chapter);
            Assert(hall.Building!=null && hall.Template.Leader?.Id==sect.Registrar && hall.Template.Faction==sect.Id,"housed registrar "+sect.Name);
            var interior=layouts.Find(db.Find(hall.Building!.BuildingId)!,hall.Template.LayoutInterior,false)!;
            var placed=layouts.Items(interior,hall.Building.Resolved!.Value.Placement).ToArray();
            var equipment=placed.Select(x=>x.Building).ToArray();
            var tub=placed.Single(o=>o.Building.StringId=="murim-bath");
            Assert(hall.Building.Spots.Any(f=>f.Kind==HomeSpotKind.Bed && f.Record=="murim-bath") && equipment.Any(e=>e.StringId=="3460-otto.mod"),"separate tub and beds "+sect.Name);
            Console.WriteLine($"Bath {sect.Name} {tub.Position}");
            var tubShape=chapterShapes.Wait("murim-bath")!;
            var edge=tubShape.Place(tub.Position,tub.Rotation);
            foreach(var obj in placed.Where(o=>o!=tub && o.Floor==0 && Math.Abs(o.Position.Y-tub.Position.Y)<10)) {
                if(chapterShapes.Wait(obj.Building.StringId) is not {} shape) continue;
                Assert(edge.All(p=>shape.Gap(obj.Position,obj.Rotation,p)>0) &&
                       shape.Place(obj.Position,obj.Rotation).All(p=>tubShape.Gap(tub.Position,tub.Rotation,p)>0),
                       sect.Name+" tub overlaps "+obj.Building.Name);
            }
            var stations=placed.Where(x=>FourGates.Path.Stations.ContainsKey(x.Building.StringId) || Scribe.Hall(x.Building.StringId) || x.Building.StringId is Workshop.Cushion or Workshop.ElderSeat or Workshop.LeaderSeat).ToArray();
            foreach(var fixture in stations) {
                var shape=chapterShapes.Wait(fixture.Building.StringId)!;
                var hull=shape.Place(fixture.Position,fixture.Rotation);
                Assert(hull.All(p=>System.Numerics.Vector2.Distance(p,new(fixture.Position.X,fixture.Position.Z))<15),"compact "+fixture.Building.Name);
                if(hall.Template.LayoutInterior=="Outpost" && FourGates.Path.Stations.ContainsKey(fixture.Building.StringId))
                    Assert(hull.All(p=>p.X>=-66 && p.X<-46),"clear door "+sect.Name);
                foreach(var neighbor in placed.Where(x=>x!=fixture && x.Floor==0 && Math.Abs(x.Position.Y-fixture.Position.Y)<10)) {
                    if(chapterShapes.Wait(neighbor.Building.StringId) is not {} nearby) continue;
                    Assert(hull.All(p=>nearby.Gap(neighbor.Position,neighbor.Rotation,p)>0) &&
                        nearby.Place(neighbor.Position,neighbor.Rotation).All(p=>shape.Gap(fixture.Position,fixture.Rotation,p)>0),
                        sect.Name+" "+fixture.Building.Name+" overlaps "+neighbor.Building.Name);
                }
                foreach(var other in stations.Where(x=>x!=fixture))
                    Assert(shape.Gap(fixture.Position,fixture.Rotation,new(other.Position.X,other.Position.Z))>14,"station spacing "+sect.Name+" "+fixture.Building.Name+" / "+other.Building.Name);
            }
            Assert(equipment.Any(x=>x.StringId=="898-gamedata.base") && !equipment.Any(x=>x.Name.Contains("Cage")),"safe Mk I hall "+sect.Name);
            var built=hall.Building;
            foreach(var station in FourGates.Path.Stations.Keys.Concat(new[]{"murim-hall-scribe","murim-hall-tailor",Workshop.Cushion,Workshop.ElderSeat,Workshop.LeaderSeat})) Assert(built.LayoutBuildings.Count(p=>p.RecordId==station && p.Floor==0)==(station=="murim-cultivation-seat"?2:1) &&
                (station=="murim-cultivation-seat"?built.Spots.Any(p=>p.Record==station && p.Kind==HomeSpotKind.Chair):built.Pieces.Any(p=>p.RecordId==station)),"missing usable seat "+station+" "+sect.Name);
            Assert(!built.Spots.Any(p=>p.Record is Workshop.ElderSeat or Workshop.LeaderSeat),"no ordinary sitting on reserved platforms "+sect.Name);
            Assert(built.Furnished && built.HasInterior && !built.Destroyed && built.ResidentsTemplate==sect.Chapter && built.InteriorLayout==hall.Template.LayoutInterior,"chapter housing "+sect.Name);
            Assert(!built.IsBar && !built.IsShop && !built.Fixtures.Any(x=>x.IsCage) && built.Furniture.Any(x=>x.Kind==HomeSpotKind.Training && x.Record=="898-gamedata.base"),"chapter fixtures "+sect.Name+" "+string.Join(",",built.Furniture.Select(x=>x.Record).Distinct()));
            var original=ResidentHomes.Assign(db,town with {Residents=town.Residents.Where(x=>x.Id!=sect.Chapter).ToArray()},FactionData.From(db.Find(town.Faction!)!),houses.Where(b=>!Grounds.Added(b.InstanceId) && !b.InstanceId.StartsWith(SunCompound.Prefix,StringComparison.Ordinal)).ToArray(),null);
            foreach(var service in original.Where(h=>h.Template.HasShop || h.Template.BuildingDesignation==3 ||
                h.Template.LayoutInterior=="Bar" || h.Template.LayoutInterior.Contains("Shop")).GroupBy(h=>h.Template.Id))
                Assert(service.All(old=>homes.Any(h=>h.Template.Id==service.Key && h.Building.Key==old.Building.Key)),"protected service "+sect.Name+" / "+service.First().Template.Name);
            var lost=original.GroupBy(x=>x.Template.Id).Where(g=>g.Count()>homes.Count(x=>x.Template.Id==g.Key)).Select(g=>g.First().Template.Name);
            Console.WriteLine(sect.Code+" "+town.Name+" "+built.Name+" / displaced "+string.Join(",",lost));
        }
        var yardFactions=FactionData.LoadAll(db);
        var yardRelations=FactionRelations.Build(yardFactions);
        var townOwners=auditSites.Select(x=>yardRelations.IndexOf(x.Record.Faction!)).ToArray();
        var yardMap=new Meitou.Simulation.Population.PopulationData{Db=db,Sites=auditSites.ToArray(),
            Factions=yardFactions,Relations=yardRelations,SiteFactions=townOwners};
        foreach(var order in Order.All.Where(x=>x.Code is "shadow" or "wheel")) {
            var city=auditSites.Single(x=>x.Record.Id==order.Seat.town);
            var posts=city.Buildings.Where(b=>b.InstanceId.StartsWith("murim-"+order.Code+"-yard-forms-")).ToArray();
            int municipal=townOwners[city.Index], school=yardRelations.IndexOf(order.Id);
            Assert(posts.Length==(order.Code=="shadow"?8:4) && municipal>=0 && school>=0 && municipal!=school,"split ownership "+order.Code);
            var seats=city.Buildings.Where(b=>b.InstanceId.StartsWith("murim-"+order.Code+"-yard-seat-")).ToArray();
            Assert(seats.Length==posts.Length,"matching courtyard seats "+order.Code);
            foreach(var post in posts.Concat(seats)) {
                Assert(YardOwnership.Resolve(yardMap,post,municipal)==school,"sect owns "+post.Key);
                Assert(YardOwnership.Resolve(yardMap,post with {InstanceId="ordinary"},municipal)==municipal,"vanilla post unchanged");
                Assert(YardOwnership.Resolve(yardMap,post,yardRelations.IndexOf(Order.All[1].Id))==yardRelations.IndexOf(Order.All[1].Id),"preserve other owner");
            }
        }
        // Optional regression fixture from a pre-Stationhouse campaign. Never serialize the source.
        if(args.Length>3) {
            var save=Meitou.Data.Save.SaveGame.Load(args[3]);
            var data34=new Meitou.Simulation.Population.PopulationData{Db=db,Sites=auditSites.ToArray(),Factions=[]};
            var states=Meitou.Simulation.Saving.HeldSave.BuildingStates(save);
            var hub=states["20.32:4-Newwworld-INGAME"];
            var previous=hub.Strings["residents template"];
            hub.Bools["meitou town construction"]=true;
            HallFurnishing.Align(save,data34);
            Assert(hub.Strings["residents template"]==previous,"protect rebuilds");
            hub.Bools.Remove("meitou town construction");
            HallFurnishing.Align(save,data34);
            HallFurnishing.Align(save,data34);
            foreach(var order in Order.All.Where(x=>x.Code is "court" or "eclipse")) {
                var building=auditSites.SelectMany(s=>s.Buildings).Single(b=>b.ResidentsTemplate==order.Chapter);
                var dest=states[building.Key];
                Assert(states.Values.Count(s=>s.Strings.GetValueOrDefault("residents template")==order.Chapter)==1 &&
                    !dest.Bools["destroyed"] && dest.Strings["interior layout name"]==building.InteriorLayout &&
                    dest.Strings["owner faction ID"]==order.Id,"one restored hall "+order.Name);
                Assert(save.Platoons.Any(p=>p.Record.Strings.GetValueOrDefault("squad template")==order.Chapter &&
                    Meitou.Data.Save.Hand.Read(p.Record,"homebuilding")==Meitou.Data.Save.Hand.Read(dest,"handle")),"residents moved "+order.Name);
            }
        }
        Population56Tests.Run(db,Assert); HeirloomTests.Run(db,Assert);
        Console.WriteLine($"{checks} chapter checks passed");
        return;
    }
    host.Start(new Meitou.Modding.ModHostOptions(mods,db,null!,()=>null,GameVersion:version));
    CircuitTests.Invite(db,Assert);
    Assert(host.Mods.Count==mods.Length && host.KeyActions.Count==11 && host.WantsFrames && host.Simulation!=null,"loader "+string.Join(", ",host.Notices));
    Assert(db.OfType(FcsRecordType.CombatTechnique).Count(r=>r.StringId.StartsWith("four-gates-"))==0,"no manual forms");
    Assert(db.OfType(FcsRecordType.Faction).Any(x=>x.Name=="Blazing Sun Sect"),"sect rename");
    Assert(db.OfType(FcsRecordType.Item).Count(x=>x.StringId.StartsWith("murim-manual-"))==24,"manual records");
    foreach(var (keys,width,height,limit,kg) in new[]{
        ("leaf",2,3,5,.3f),("root",2,2,5,.4f),("mint",2,2,5,.2f),("lotus",2,2,3,.2f),("ginseng",2,2,3,.3f),
        ("tonic decoction",2,3,2,1f),("elixir",2,2,2,.6f),("poison antidote",1,2,2,.3f),
        ("salve balm",2,1,3,.2f),("clarity qi restore marrow detox",1,1,5,.1f)})
        foreach(string key in keys.Split(' ')) {
            var supply=Meitou.Simulation.Items.ItemInfo.From(db.Find("murim-remedy-"+key)!);
            Assert((supply.Width,supply.Height,supply.StackLimit,supply.Weight,supply.Function)==(width,height,limit,kg,0),"supply profile "+key);
        }
    foreach(var record in db.OfType(FcsRecordType.Item).Where(r=>r.StringId.StartsWith("murim-"))) {
        string icon=record.GetPath("icon");
        var carryInfo=Meitou.Simulation.Items.ItemInfo.From(record);
        if(icon.Contains("mw-") || record.StringId.StartsWith("murim-road-leaf-") ||
           record.StringId.StartsWith("murim-trace-") || record.StringId.StartsWith("murim-archive-")) {
            Assert(!record.GetBool("artifact"),"wrong research tooltip "+record.StringId);
            if(record.StringId.EndsWith("-seal"))
                Assert((carryInfo.Width,carryInfo.Height,carryInfo.StackLimit,carryInfo.Function,carryInfo.Weight)==(1,2,1,0,.2f),"seal profile");
            else if(!record.StringId.StartsWith("murim-remedy-"))
                Assert((carryInfo.Width,carryInfo.Height,carryInfo.StackLimit,carryInfo.Function)==(2,2,1,13),"document "+record.StringId);
        }
        Assert(icon!=db.Find(Art.Book)!.GetPath("icon") || ItemIcons.Renders(record),"inherited Book icon "+record.StringId);
        if(icon.Contains("mw-"))
            Assert(!ItemIcons.Renders(record) && File.Exists(System.IO.Path.Combine("mod","Kenshi Martial World","items","icons",System.IO.Path.GetFileName(icon))),"missing icon "+icon);
    }
    var floor=new OpenGroundWalkability((_,_)=>150);
    var fs=FactionData.LoadAll(db);
    {
        Assert(FeatureCount()==10,"ten sects");
        Assert(db.Find("16092-Dialogue.mod")?.GetString("text6")=="shameless","Sun reprimand word swap");
        Assert(db.Find("16864-Dialogue.mod")?.GetString("text0")=="I keep the First Discipline. (Bow)" &&
            db.Find("16868-Dialogue.mod")?.GetString("text3")=="I keep the Second Discipline. (Bow)","distinct right and wrong Sun salutes");
        Assert(db.Find("42322-changes_otto.mod")?.Name=="The First Discipline" &&
            db.Find("1533445-Dialogue.mod")?.Name=="Sun Patriarch's Seal","patrol items retain IDs");
        Assert(db.Find("1533582-rebirth.mod")?.Name=="Sun Valley Citizen","school start");
        Assert(db.Find("1083-gamedata.base")?.GetString("negative rank1")=="Oathbreaker","school standing");
        foreach(var seat in Order.All) {
            Assert(db.Find(seat.Seat.town)?.Name==seat.Seat.city,"capital "+seat.Seat.city);
            Assert(db.Find("murim-seat-"+seat.Code+"-10-"+seat.Seat.town)?.Name==seat.Seat.city,"claimed capital "+seat.Seat.city);
        }
        FrontiersTests.Run(db,Assert); FrontiersTests.Run(db,Assert,true);
        int FeatureCount()=>Order.All.Count(s=>db.Find(s.Id)?.Name==s.Name && db.Find(s.Token)!=null);
        var items=new Meitou.Simulation.Items.ItemFactory(db,GameConstants.FromDatabase(db));
        Assert(Order.All.Select(x=>x.Main).Distinct().Count()==10,"distinct sect palettes");
        foreach(var s in Order.All) for(int level=1;level<=6;level++){
            var cloth=db.Find(s.Robe(level))!;
            var dye=db.Find(s.Dye(level))!;
            Assert(!cloth.GetBool("dont colorise") && dye.GetInt("color 1")==s.Main && dye.GetInt("color 2")==s.Accent(level) &&
                cloth.GetReferences("material").Any(m=>db.Find(m.TargetStringId)?.GetPath("color map") is {Length:>0}),"dye mask and colours "+s.Name);
            var robe=items.Create(s.Robe(level));
            Assert(robe!=null && robe.EquipmentSection=="armour" && robe.ColourId==s.Dye(level),"robe "+s.Name+" "+robe?.EquipmentSection+" "+robe?.ColourId);
        }
        Assert(db.Find("200-gamedata.base")!.Name=="Dust Ridge Brotherhood" && db.Find("1088-gamedata.base")!.Name=="Silk Road Merchant Alliance","independent guilds");
        Assert(Order.Find(db,"200-gamedata.base")==null && Order.Find(db,"1088-gamedata.base")==null,"guilds remain independent");
    }
    var pop=new Meitou.Simulation.Population.PopulationData{Db=db,Sites=[],Factions=fs,Relations=FactionRelations.Build(fs)};
    var actual=StandardSystems.Build(pop,floor,new StandardSystemOptions{Parts=StandardParts.Population|StandardParts.Player|StandardParts.Movement|StandardParts.Ai,
        SynchronousPaths=true,Extensions=host.Simulation});
    using var loaded=new World(new WorldSettings{PublishSnapshots=true},floor,actual.Systems);
    loaded.TellReady(false);
    loaded.RunTicks(3);
    // ModHost loads the packaged assembly separately from the test executable.
    var runtime=loaded.Systems.Single(x=>x.GetType().FullName==typeof(RealmSource).FullName).GetType().Assembly;
    Assert(ModSkills.All.Any(x=>x.Id==Pharmacy.Herbs.Id) && ModSkills.All.Any(x=>x.Id==Pharmacy.Brew.Id),"native medicine skills");
    Assert(loaded.Systems.Count(x=>host.OwnerOf(x)!=null)==3 && loaded.Snapshot.Extras.Any(e=>e.GetType()==runtime.GetType("FourGates.RealmBook")),"live mod systems and HUD snapshot");
    var faction=pop.Relations.IndexOf(Order.All[0].Id);
    var squadAi=new Meitou.Simulation.Factions.Squad{Id=473,TemplateId="practice",Faction=faction,Ai=new([])};
    loaded.Squads.Add(squadAi);
    var actorAi=new CharacterCold{Inventory=new Meitou.Simulation.Items.Inventory(),Name="Trainee",Stats=new CharacterStats(),Fighter=new Fighter(null,[]),
        Faction=faction,SquadId=squadAi.Id};
    var trainee=loaded.Characters.Spawn(new CharacterHot{Position=new(810,150,810),Health=100,MaxSpeed=65,WalkSpeed=30},actorAi,loaded.Tick);
    squadAi.Leader=trainee;
    squadAi.Members.Add(trainee);
    var goals=pop.Ai.OwnGoals(null,Order.All[0].Id,true);
    Assert(goals.Count(g=>g.Task.Type==MeditationJob.Type)==1,"one native meditation goal");
    loaded.RunTicks(3);
    var livePath=loaded.Systems.Single(x=>x.GetType().FullName=="FourGates.Path");
    var disciple=AccessTools.Method(livePath.GetType(),"Trained").Invoke(livePath,new object[]{loaded,trainee})!;
    double QiOfTrainee()=>(double)AccessTools.Property(disciple.GetType(),"VisibleQi").GetValue(disciple)!;
    double beforeChoice=QiOfTrainee();
    loaded.GameHours+=.25;
    loaded.RunTicks(1);
    Assert(!Held() && QiOfTrainee()==beforeChoice,"no meditation credit for idle time without a goal");
    actorAi.Ai=new Meitou.Simulation.Ai.AiMind{Squad=squadAi,RaceGoals=goals};
    loaded.RunTicks(180);
    bool Held()=>Meitou.Simulation.Ai.ModGoals.Holds(loaded,trainee.Slot,MeditationJob.Type);
    Assert(Held() && actorAi.Running?.Row==MeditationJob.Type,"NPC chose meditation "+actorAi.Ai?.Goal+" "+actorAi.Running);
    double beforeBreath=QiOfTrainee();
    loaded.GameHours+=.2;
    loaded.RunTicks(1);
    Assert(QiOfTrainee()>beforeBreath,"native meditation grants fractional progress");
    actorAi.InCombat=true;
    loaded.RunTicks(1);
    Assert(!Held(),"NPC drops meditation in combat");
    actorAi.InCombat=false;
    loaded.RunTicks(180);
    Assert(Held(),"NPC can choose to meditate again after danger");
    void SetProfile(string field,object value)=>AccessTools.Field(disciple.GetType(),field).SetValue(disciple,value);
    SetProfile("Rank",1);
    SetProfile("Study",0);
    var volume=new Meitou.Simulation.Items.ItemFactory(db,GameConstants.FromDatabase(db)).Create(Manuals.Record(0))!;
    Assert(actorAi.Inventory!.Add(volume),"NPC receives a physical manual");
    loaded.RunTicks(180);
    Assert(actorAi.Running?.Row==WorkOrder.Study,"NPC chooses study");
    for(int k=0;k<4;k++) {loaded.GameHours+=.25; loaded.RunTicks(1);}
    Assert(((int)AccessTools.Field(disciple.GetType(),"Learned").GetValue(disciple)!&1)!=0,"NPC studied one hour");
    SetProfile("PoisonEnd",loaded.GameHours+.9);
    SetProfile("NextLeak",loaded.GameHours+.25);
    SetProfile("Injury",3);
    loaded.RunTicks(31);
    bool EffectOn(string name)=>actorAi.Stats!.EffectsOrNull?.Get("fourgates."+name)!=null;
    Assert(EffectOn("poison") && EffectOn("injury"),"native poison and injury states");
    SetProfile("PoisonEnd",0d);
    SetProfile("Injury",0);
    loaded.RunTicks(31);
    Assert(!EffectOn("poison") && !EffectOn("injury"),"native conditions clear after treatment");
    Assert(goals.Count(g=>g.Task.Type==FourGates.Path.YardRow)==1 &&
        goals.Count(g=>g.Task.Type==FourGates.Path.PetitionRow)==1 &&
        goals.Count(g=>g.Task.Type==FourGates.Path.SupplyRow)==1,"one goal per NPC occupation");
    SetProfile("Qi",AccessTools.Property(disciple.GetType(),"Capacity").GetValue(disciple)!);
    SetProfile("Sessions",9);
    SetProfile("Standing",1);
    var fieldDuty=AccessTools.Field(disciple.GetType(),"Field").GetValue(disciple)!;
    AccessTools.Field(fieldDuty.GetType(),"Kind").SetValue(fieldDuty,FieldDuty.Herbs);
    loaded.GameHours+=.51;
    loaded.RunTicks(180);
    Assert(!Meitou.Simulation.Ai.ModGoals.Holds(loaded,trainee.Slot,FourGates.Path.SupplyRow) &&
        (int)AccessTools.Field(fieldDuty.GetType(),"Kind").GetValue(fieldDuty)! ==0,"retire autonomous harvest without stock");
    {
        SetProfile("Standing",3);
        SetProfile("SectId",Order.All[0].Id);
        SetProfile("Sect",Order.All[0].Name);
        SetProfile("Rank",4);
        actorAi.Stats![StatsEnumerated.MeleeAttack]=80;
        var neutral=Array.FindIndex(fs.ToArray(),s=>s.Id=="1088-gamedata.base");
        pop.Relations.Set(neutral,faction,0);
        var visitors=new Meitou.Simulation.Factions.Squad{Id=474,TemplateId="visitors",Faction=neutral,Ai=new([])};
        loaded.Squads.Add(visitors);
        var visitorCold=new CharacterCold{Inventory=new Meitou.Simulation.Items.Inventory(),Name="Lin",Stats=new CharacterStats(),Fighter=new Fighter(null,[]),
            Faction=neutral,SquadId=visitors.Id};
        var guest=loaded.Characters.Spawn(new CharacterHot{Position=loaded.Characters.Previous[trainee.Slot].Position+new Vector3(220,0,0),Health=100,MaxSpeed=65,WalkSpeed=30},visitorCold,loaded.Tick);
        visitors.Leader=guest;
        visitors.Members.Add(guest);
        loaded.RunTicks(3);
        var guestProfile=AccessTools.Method(livePath.GetType(),"Trained").Invoke(livePath,new object[]{loaded,guest})!;
        AccessTools.Field(guestProfile.GetType(),"Teacher").SetValue(guestProfile,actorAi.LastingId.Value);
        visitorCold.Ai=new Meitou.Simulation.Ai.AiMind{Squad=visitors,RaceGoals=goals};
        bool petition=false,visitorBar=false;
        for(int tick=0;tick<1100 && visitorCold.Faction!=faction;tick++) {
            loaded.RunTick();
            petition|=Meitou.Simulation.Ai.ModGoals.Holds(loaded,guest.Slot,FourGates.Path.PetitionRow);
            visitorBar|=visitorCold.ModTaskBar!=null;
            if(visitorCold.Running?.Row==FourGates.Path.PetitionRow) loaded.GameHours+=.1;
        }
        Assert(!visitorBar,"NPC exam proceeds without a floating activity bar");
        Assert(petition && visitorCold.Faction==faction,"applicant walks to instructor, earns exam credit and joins via native AI "+petition+" "+visitorCold.Running+" "+loaded.Characters.Previous[guest.Slot].Position+" "+AccessTools.Field(guestProfile.GetType(),"ApplicantSect").GetValue(guestProfile)+" "+AccessTools.Field(guestProfile.GetType(),"SkillTest").GetValue(guestProfile));
        loaded.Characters.Remove(guest);
    }
    loaded.Characters.Remove(trainee);
    var walker=loaded.Characters.Spawn(new CharacterHot{Position=new(500,150,500),Health=100,MaxSpeed=65,WalkSpeed=30},
        new CharacterCold{Name="Walker",IsPlayer=true,Stats=new CharacterStats()},loaded.Tick);
    loaded.Commands.Enqueue(new MoveOrder(new[]{walker},new(500,150,472)){Tick=loaded.Tick});
    loaded.RunTicks(8);
    float z=loaded.Characters.Previous[walker.Slot].Position.Z;
    Assert(z<500,"WASD walk "+z);
    loaded.Commands.Enqueue(new StopCommand(new[]{walker}){Tick=loaded.Tick});
    loaded.RunTicks(12);
    float stop=loaded.Characters.Previous[walker.Slot].Position.Z;
    loaded.RunTicks(10);
    Console.WriteLine($"walk from 500 to {z} then {stop} then {loaded.Characters.Previous[walker.Slot].Position.Z} task {loaded.Characters.Previous[walker.Slot].Task}");
    Assert(stop>472 && Math.Abs(stop-loaded.Characters.Previous[walker.Slot].Position.Z)<.01f,"release stops walking");
    var shown=loaded.Snapshot.Characters.Single(c=>c.Id==walker);
    var inspect=AccessTools.Method(runtime.GetType("FourGates.RealmHud"),"Inspect");
    Assert(inspect.Invoke(null,new object[]{loaded.Snapshot,shown}) as string=="Uninitiated" && shown.LastingId.IsNone,"no journal or profile needed");
    var ui=new Meitou.Game.Ui.UiHost();
    var registrations=host.RegisterUi(x=>ui.Register(x));
    Assert(registrations.Count==1,"journal registration");
    foreach(var reg in registrations) reg.Dispose();
    Console.WriteLine("ModHost loaded Four Gates, autonomous melee, three art strikes and eleven bindings.");
    return;
}
file.Records.AddRange(Forms.Create(db));
Assert(file.Records.Count==13,"variant count "+file.Records.Count);
file.Records.AddRange(Techniques.Build(db));
file.Records.AddRange(Manuals.Create(db));
db.Apply(file,"FourGates.mod");
var all=db.OfType(FcsRecordType.CombatTechnique).Select(CombatTechnique.From).ToArray();

var harmony = new Harmony("fourgates.test");
harmony.PatchAll(typeof(Mod).Assembly);
// A signature change can leave every patch installed and still stop a world
// on the first admission, spar, or finished order. Bind these before play.
foreach(var owner in typeof(Mod).Assembly.GetTypes().Where(t=>t.Namespace=="FourGates" &&
        t.GetFields(System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic)
            .Any(f=>typeof(Delegate).IsAssignableFrom(f.FieldType)))) {
    System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(owner.TypeHandle);
}

var kitButton=AccessTools.Method(typeof(Meitou.Game.Ui.UiRegistration).Assembly.GetType("Meitou.Game.Ui.Kit.KitCanvas"),"ForgedButton");
Assert(kitButton.GetParameters().Length==10 && kitButton.GetParameters()[9].Name=="silent","native aptitude, STA and ARTS button signature");
var patched=harmony.GetPatchedMethods().ToArray();
Assert(patched.Any(m=>m.Name=="MachineSiteOf") && patched.Any(m=>m.Name=="Say") && patched.Any(m=>m.Name=="FirstAid" && m.DeclaringType?.Name=="FactionDeeds") && patched.Any(m=>m.Name=="DrawOpenPanels") && patched.Any(m=>m.Name=="ResolveBounds") && patched.Any(m=>m.Name=="StartHaul") && patched.Any(m=>m.Name=="HarvestStep") && patched.Any(m=>m.Name=="ModJobText") && !patched.Any(m=>m.Name is "QueueNotice" or "LogMessage") && patched.Any(m=>m.DeclaringType==typeof(Meitou.Simulation.Movement.MovementSystem) && m.Name=="MoveCharacter") &&
    new[]{"ActOne","Move","ApplyBlow","Relocate"}.All(name=>patched.Any(m=>m.Name==name)) && !patched.Any(m=>m.DeclaringType?.Name=="MeitouStatsWindow" && m.Name=="DrawDetailBar") &&
    !patched.Any(m=>m.DeclaringType?.Name is "OverviewFactionTab" or "OverviewSquadsTab"),"native skill details preserved without SQD patches "+patched.Length);
if(args.Length>1){Duels.Run(db,args[0],int.Parse(args[2]),args.Length>3?int.Parse(args[3]):-1);return;}
{
    var seat=new Meitou.Simulation.Player.SeatView {Exists=true};
    Assert(!Journal.IntroReady(Meitou.Simulation.Player.SeatView.None,false) &&
        !Journal.IntroReady(seat with {NobodyLeft=true},false),"no intro before clan creation or during restart");
    Assert(!Journal.IntroReady(seat with {InCreation=true},false) &&
        !Journal.IntroReady(seat with {Starter=new CharacterId(1,0)},false) &&
        !Journal.IntroReady(seat with {CreationMembers=[new CharacterId(1,0)]},false),"wait for all creation state to clear");
    Assert(!Journal.IntroReady(seat,true) && Journal.IntroReady(seat,false),"intro waits for editor close");
}
Assert(RealmHud.CanDrawLabels,"character HUD matches the Meitou text renderer including the shadow argument");
foreach(var scale in new[]{.75f,1f,1.5f,2f}) {
    var r=new Meitou.Data.Ui.UiRect(10,20,428*scale,38*scale);
    var (name,faction,realm,office)=RealmHud.Layout(r,scale,100*scale,147*scale,192*scale);
    Assert(name.X+name.Width<office.X && office.Y+office.Height<=realm.Y+.01f && office.X+office.Width<=r.X+r.Width-114*scale+.01f,"sect rank spacing "+scale);
    Assert(name.Y+name.Height<=faction.Y+2*scale && faction.X+faction.Width<realm.X &&
        realm.X+realm.Width<r.X+r.Width-114*scale && realm.Y+realm.Height<=r.Y+r.Height,"inspector columns "+scale);
}
var lookup=new FourGates.Path();
using(var inspection=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),new ITickSystem[]{lookup,new RealmSource()})){
    CharacterId SpawnShown(bool isPlayer)=>inspection.Characters.Spawn(default,new CharacterCold{IsPlayer=isPlayer,Name="Same name",Stats=new CharacterStats()},0);
    var pc=SpawnShown(true);
    var npc=SpawnShown(false);
    inspection.Player.Selection.Add(pc);
    lookup.Seed(inspection,pc,new Disciple{Rank=1,Stage=1,Experience=12,Qi=42,Opened=2,Learned=1});
    lookup.Seed(inspection,npc,new Disciple{Rank=4,Stage=2});
    inspection.RunTick();
    string? ReadRealm(CharacterId who)=>RealmHud.Inspect(inspection.Snapshot,inspection.Snapshot.Characters.Single(x=>x.Id==who));
    Assert(ReadRealm(pc)=="Third-rate / Middle" && ReadRealm(npc)=="Peak / Late","player and NPC same name, independent realms");
    var oldBook=inspection.Snapshot.Extra<RealmBook>()!;
    Assert(oldBook.Record is {} rec && rec.Who==pc && rec.Summary.Contains("Third-rate / Middle") &&
        rec.Summary.Contains("42 /") && rec.Combat[1].Contains("+9") && rec.Aptitude.Any(x=>x.Contains("Martial talent")),"snapshot before opening ARTS");
    lookup.Trained(inspection,pc)!.Diagnosed=true;
    Assert(lookup.RecordFor(inspection,pc)!.Aptitude.Any(x=>x.Contains("Martial talent")) &&
        oldBook.Record!.Aptitude.Any(x=>x.Contains("Constitution")) && lookup.RecordFor(inspection,npc)==null,"ARTS diagnosis and selection isolation");
    var key=inspection.Characters.Cold(pc.Slot)!.LastingId;
    Assert(oldBook.Label(key,true)==null,"animals excluded");
    var draft=new RealmHud.Rolls();
    var starter=SpawnShown(true);
    var other=SpawnShown(true);
    var first=draft.Get(starter).Nature;
    var untouched=draft.Get(other).Nature;
    var chosen=draft.Get(starter,true).Nature;
    Assert(first!=chosen && draft.Get(starter).Nature==chosen && draft.Get(other).Nature==untouched,"per-character draft rolls");
    Intent Birth(CharacterId who,ulong nature)=>new Intent(who,Move.Birth,0){Nature=nature,Tick=inspection.Tick};
    lookup.Inputs(inspection,new[]{Birth(starter,chosen),Birth(other,untouched),Birth(npc,chosen),Birth(starter,first)});
    Assert(lookup.Trained(inspection,starter) is {Diagnosed:true} born && born.Nature==chosen &&
        lookup.Trained(inspection,other)?.Nature==untouched && lookup.Trained(inspection,npc)?.Nature!=chosen,"commit only once per starter");
    foreach(var start in Afterfall.Starts.Where(x=>x.Rank>0 || x.XP>0)) {
        var newcomer=inspection.Characters.Spawn(default,new CharacterCold{IsPlayer=true,Name=start.Title,Stats=new CharacterStats(),RecordId=Afterfall.StartId(start)+"-walker"},0);
        lookup.Inputs(inspection,new[]{Birth(newcomer,chosen),Birth(newcomer,first)});
        var student=lookup.Trained(inspection,newcomer)!;
        Assert(student.Diagnosed && student.Nature==chosen && student.Rank==start.Rank && student.Stage==start.Stage &&
            student.Injury==start.Injury && student.Experience==start.XP && student.Qi==(start.Injury==0?student.Capacity:0),"aptitude roll preserves "+start.Title);
    }
    var learner=lookup.Trained(inspection,pc)!;
    learner.Qi=learner.Capacity; learner.Experience=learner.Required;
    inspection.Commands.Enqueue(new Intent(pc,Move.Breakthrough,0){Tick=inspection.Tick});
    inspection.RunTick();
    Assert(ReadRealm(pc)=="Third-rate / Late" && ReadRealm(npc)=="Peak / Late" && oldBook.Label(key,false)=="Third-rate / Middle","HUD refresh after breakthrough");
}
foreach(float heading in new[]{0f,1.2f,-2.9f}) {
    var camera=new Meitou.Game.Rendering.Frame.WorldCamera();
    var centre=new Vector3(50,150,80);
    Controls.Shoulder(camera,centre,heading,.15f);
    Assert(camera.Yaw==heading && camera.Distance==55 &&
        Vector3.Distance(camera.Target,centre+Vector3.UnitY*18+Controls.Right(heading)*5)<.001f &&
        Vector3.Distance(Controls.Forward(camera.Yaw),Controls.Direction(heading,0,1))<.001f,"RC2 shoulder tracks attack and W");
}
{
    const string bull="47929-rebirth.mod";
    var jin=new Disciple{Rank=2,Opened=20};
    Assert(FourGates.Path.GrowthFactor(0)==.25f && FourGates.Path.GrowthFactor(1)==1 && FourGates.Path.GrowthFactor(1.2f)==1,"age clamps at adult");
    Assert(FourGates.Path.WildlifeReinforcement(bull,jin)==.73f && FourGates.Path.WildlifeReinforcement(bull,new Disciple())==0,"realm protection");
    Assert(FourGates.Path.WildlifeReinforcement("2859-gamedata.base",jin)==0 && FourGates.Path.WildlifeReinforcement("unknown",jin)==0,"large predators and unknown species unchanged");
    jin.Policy=3;
    Assert(FourGates.Path.WildlifeReinforcement(bull,jin)==0,"suppressed qi");
    jin.Policy=1;
    var school=new FourGates.Path();
    using var test=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>150),[school]);
    CharacterId Spawn(bool isPlayer)=>test.Characters.Spawn(new CharacterHot{Health=100},new CharacterCold{IsPlayer=isPlayer,Stats=new CharacterStats()},0);
    var one=Spawn(true); var two=Spawn(false);
    school.Seed(test,one,jin); school.Seed(test,two,new Disciple{Rank=1});
    var hit=new PendingHit{Source=CombatHitSource.Melee,Attacker=one,Victim=two,Packet=new(100,0,0,0,1,0)};
    school.HitLanding(test,ref hit);
    Assert(Math.Abs(hit.Packet.Cut-107)<.001f,"human melee keeps prior formula");
}
var gesture = new Gesture();
foreach (var (delta,side) in new[]{(new Vector2(-3,0),Gate.Left),(new Vector2(5,0),Gate.Right),
    (new Vector2(0,-3),Gate.Overhead),(new Vector2(0,4),Gate.Thrust)}) {
    gesture.Track(delta,.05);
    Assert(gesture.Side==side,"gesture "+side);
    Strikes.Requested=Strikes.Impact(side);
    foreach(int skill in new[]{1,50})
    foreach(int category in new[]{0,1,2,3,4,5,8}) {
        var query=new AttackQuery {Category=category,Scale=1,LeftArm=true,RightArm=true,
            Previous=-1,WeaponLength=10,Skill=skill,UnarmedSkill=skill};
        int i=TechniqueChooser.ChooseAttack(all,query,.5f,out _);
        Assert(i>=0 && all[i].AttackDirection1==(int)Strikes.Requested &&
            (category==5)==(all[i].Animal==5),$"attack {category} {side} index {i}");
        Assert(TechniqueChooser.ChooseAttack(all,query with {Gap=1000},.5f,out _)==-1,"reach");
    }
}
Strikes.Requested=0;
var path=new FourGates.Path();
using var w=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),new ITickSystem[]{path});
var id=w.Characters.Spawn(default,new CharacterCold{IsPlayer=true},0);
var enemy=w.Characters.Spawn(default,new CharacterCold(),0);
w.Post("Unrelated notice");
w.Feedback(id,"The next lesson starts in 221 minutes.");
w.Feedback(id,"The next lesson starts in 220 minutes.");
w.Feedback(id,"Study interrupted.");
w.Feedback(id,"Study interrupted.");
w.Feedback(enemy,"Study interrupted.");
w.Post("Study interrupted.");
Assert(w.TakeMessages().SequenceEqual(new[]{"Unrelated notice","The next lesson starts in 221 minutes.","Study interrupted."}),
    "only Four Gates command replies share the burst limit");
Assert(w.TakeSaid().Select(x=>x.Text).SequenceEqual(new[]{"Study interrupted.","Study interrupted."}),
    "different replies retain native history per actor without duplicate clicks");
void Send(Move m,Gate g=0)=>path.Inputs(w,new[]{new Intent(id,m,g){Tick=w.Tick}});
Send(Move.Toggle); Send(Move.Draw);
Assert(path.Owner==id && w.SystemOf<FourGates.Path>()==path,"manual mode");
Send(Move.Guard,Gate.Left);
Assert(path.Defence(w,new DefenceChoiceAsk(0,id,enemy,1,0,3,false,80,0,4))==-1,"wrong guard");
path.Defended(w,new CombatDefence(0,enemy,id,1,0,CombatDefenceKind.Blocked,false,true));
float Damage(bool incoming=false){
    var h=new PendingHit{Source=CombatHitSource.Melee,Intended=true,Attacker=incoming?enemy:id,
        Victim=incoming?id:enemy,Packet=new DamagePacket(100,0,0,0,1,0)};
    path.HitLanding(w,ref h);
    return h.Packet.Cut;
}
Assert(Math.Abs(Damage()-120)<.001f,"riposte");
for(int i=0;i<10;i++) path.HitResolved(w,new CombatHit{Source=CombatHitSource.Melee,Attacker=id,
    Victim=enemy,Sequence=i,Intended=true,VictimWasAlive=true});
Assert(Damage()==100,"riposte consumed");
var combatStudent=path.Trained(w,id)!;
Assert(combatStudent.Experience>=combatStudent.Required && combatStudent.Qi<combatStudent.Capacity,"combat alone leaves Qi short");
Send(Move.Breakthrough);
Assert(combatStudent.Rank==0,"combat XP alone cannot advance");
for(int i=0;i<32 && combatStudent.Qi<combatStudent.Capacity;i++) combatStudent.Meditate(false,false);
Send(Move.Breakthrough);
Assert(Damage()==104,"rank bonus");
using var stream=new MemoryStream();
path.Write(stream);
stream.Position=0;
path.Read(stream);
Assert(path.Owner.IsNone && Damage()==104,"reset control");
{
    var student=path.Trained(w,id)!;
    Assert(student.Revelations==0 && !student.HasClinical,"old campaign has neutral cultivation history");
    student.Revelations=257;
    student.ClearAt=w.GameHours+4;
    using var updated=new MemoryStream();
    path.Write(updated);
    Assert(BitConverter.ToInt32(updated.ToArray(),0)==30,"cultivation history promotes save");
    updated.Position=0;
    path.Read(updated);
    Assert(path.Trained(w,id)!.ClinicalStatus(w.GameHours)==student.ClinicalStatus(w.GameHours),"dose limit survives campaign reload");
    Assert(updated.Position==updated.Length && path.Trained(w,id)!.Revelations==257,"revelations survive campaign reload");
    stream.Position=0;
    path.Read(stream);
    Assert(path.Trained(w,id)!.Revelations==0 && !path.Trained(w,id)!.HasClinical,"loading older history clears revelations and medicine timers");
}
Send(Move.Toggle); Send(Move.Draw);
Assert(Damage()==104,"load rank");
Send(Move.Guard,Gate.Left);
for(int i=0;i<2;i++) path.Defended(w,new CombatDefence(0,enemy,id,i,0,CombatDefenceKind.Blocked,false,true));
Send(Move.Release);
Assert(Math.Abs(Damage(true)-97)<.001,"release");
var reloadedFighter=path.Trained(w,id)!;
Assert(reloadedFighter.Qi==0,"blocks do not refuel Iron Shirt");
for(int i=0;i<32 && reloadedFighter.Qi<reloadedFighter.Capacity;i++) reloadedFighter.Meditate(false,false);
Send(Move.Channel);
Assert(Math.Abs(Damage(true)-72)<.001f,"iron shirt");
var data=CombatDatabase.From(db);
var race=RaceData.From(db.OfType(FcsRecordType.Race).First(r=>r.Name=="Greenlander"),db);
var markers=new Markers();
Assert(!markers.Flash(0,0) && markers.Flash(1,1) && markers.Flash(1,1.29) && !markers.Flash(1,1.31),"block flash duration");
Assert(Markers.Player(Gate.Left,Gate.None,false)==(Gate.Left,Vector4.One),"white selection");
Assert(Markers.Player(Gate.Right,Gate.None,true)==(Gate.Right,Markers.Cyan),"cyan guard");
float nearest=1600;
Assert(!Markers.Closer(-Vector3.UnitZ,Vector3.UnitZ,ref nearest) &&
    Markers.Closer(Vector3.UnitZ*30,Vector3.UnitZ,ref nearest) &&
    Markers.Closer(Vector3.UnitZ*20,Vector3.UnitZ,ref nearest) &&
    !Markers.Closer(Vector3.UnitZ*25,Vector3.UnitZ,ref nearest),"nearest frontal attacker");
var atlas=System.IO.Path.Combine(args[0],"data","gui","gfx","Kenshi_UI.png");
Assert(File.Exists(atlas),"native direction icon source");
var clips=AnimationLengths.Load(args[0]);
var maker=data.Manufacturers.First(m=>m.Models.Any(x=>x.Level==50));
var steel=data.WeaponMaterial(maker.Models.First(x=>x.Level==50).ModelStringId)!;
foreach(bool armed in new[]{false,true})
foreach(float range in new[]{9,12,20,32,44,70}) {
    var ground=new OpenGroundWalkability((_,_)=>150);
    var combat=new CombatSystem(data.Techniques,data.Constants,GameConstants.FromDatabase(db),BodyOptions.Default,clips);
    var school=new FourGates.Path();
    using var sim=new World(new WorldSettings{Seed=42,PublishSnapshots=true},ground,
        [new Meitou.Simulation.Player.PlayerSystem(),new Meitou.Simulation.Movement.MovementSystem(new Meitou.Simulation.Movement.PathService(ground,true)),combat,school,new RealmSource()]);
    CharacterId Actor(bool pc){
        var stats=new CharacterStats();
        foreach(var stat in Realm.CombatStats) stats[stat]=1;
        var blade=WeaponInstance.Create(.5f,data.Weapon("476-gamedata.base")!,maker,steel,data.Constants);
        return sim.Characters.Spawn(new CharacterHot{Position=new(1000,150,pc?1000:1000+range),Health=100,MaxSpeed=65,WalkSpeed=30},
            new CharacterCold{Name=pc?"Hero":"Enemy",Faction=pc?0:1,IsPlayer=pc,Stats=stats,Race=race,Medical=MedicalState.Create(race,1),Fighter=new Fighter(armed?blade:null,[]){Fists=WeaponInstance.Create(1,data.Weapon("FISTS")!,null,null,data.Constants)}},0);
    }
    var a=Actor(true);
    var b=Actor(false);
    void Order(SimCommand command)=>sim.Commands.Enqueue(command);
    Order(new StopCommand([a]){Tick=sim.Tick}); Order(new Intent(a,Move.Toggle,0){Tick=sim.Tick}); Order(new Intent(a,Move.Draw,0){Tick=sim.Tick});
    sim.RunTicks(5);
    Order(new MoveOrder([a],new Vector3(1000,150,1028)){Tick=sim.Tick});
    sim.RunTicks(3);
    var player=sim.Snapshot.Characters.Single(x=>x.Id==a);

    var click=sim.Tick;
    Order(new StopCommand([a]){Tick=click});
    var input=new Controls(null!);
    AccessTools.Field(typeof(Controls),"owner").SetValue(input,a);
    AccessTools.Field(typeof(Controls),"lastFrame").SetValue(input,Environment.TickCount64);
    Assert(!input.Button(Meitou.Game.Host.Input.MouseButton.Right,true) &&
        !input.Button(Meitou.Game.Host.Input.MouseButton.Left,true),"manual mouse capture");
    var pressed=(Gate)AccessTools.Field(typeof(Controls),"strike").GetValue(input)!;
    Assert(pressed==Gate.Overhead,"attack from held guard");
    if(!armed) {
        foreach(var kick in new[]{Gate.Thrust,Gate.Overhead}) {
            Controls.IssueSwing(sim.Snapshot,player,Vector3.UnitZ,kick,sim.Tick,Order);
            sim.RunTicks(2);
            Assert(combat.StateOf(a).AttackSeq==0 && school.Markers(sim)?.Contact.Contains("KICK")==true,"RC2 level 1 kick locked");
        }
        click=sim.Tick;
        pressed=Gate.Right;
    }
    Controls.IssueSwing(sim.Snapshot,player,Vector3.UnitZ,pressed,click,Order);
    sim.RunTicks((int)(.55/sim.TickSeconds));
    Assert(sim.Snapshot.Extra<RealmBook>()!.SwingOwner==a && school.Markers(sim)?.Strike==pressed,
        $"swing still playing when WASD used to interrupt it {armed} {range}");
    
    if(!armed) Assert(school.Markers(sim)?.Clip=="badpunch","mirrored beginner punch");
    int waiting=0;
    while(Controls.WaitingOnSwing(click,sim.Snapshot.Tick,a,sim.Snapshot.Extra<RealmBook>()!.SwingOwner) && waiting++<240) sim.RunTick();
    float resume=sim.Characters.Previous[a.Slot].Position.X;
    Order(new MoveOrder([a],new Vector3(1028,150,1000)){Tick=sim.Tick});
    sim.RunTicks(120);
    var slot=combat.StateOf(a);
    bool hit=range<=(armed?sim.Characters.Cold(a.Slot)!.Fighter!.WeaponLength:11.5f)+2;
    Assert(waiting is >0 and <240,"targetless strike and release movement");
    Assert(slot.AttackSeq==1 && slot.Landed==(hit?1:0),$"one swing, held movement {armed} {range}");

    Assert(sim.Characters.Previous[a.Slot].Position.X>resume,$"movement resumes {armed} {range} {sim.Characters.Previous[a.Slot].Position}");
}
foreach(var side in new[]{Gate.Left,Gate.Right,Gate.Overhead,Gate.Thrust}){
    var combat=new CombatSystem(data.Techniques,data.Constants,GameConstants.FromDatabase(db),BodyOptions.Default,clips);
    var school=new FourGates.Path();
    using var sim=new World(new WorldSettings{Seed=42,Threads=2,MinPartitionSize=1,PublishSnapshots=false},
        new OpenGroundWalkability((_,_)=>150),new ITickSystem[]{combat,school});
    CharacterId FighterAt(float x,bool player){
        var stats=new CharacterStats();
        foreach(var stat in new[]{StatsEnumerated.Katanas,StatsEnumerated.MeleeAttack,StatsEnumerated.Dexterity,StatsEnumerated.Strength})
            stats[stat]=50;
        var blade=WeaponInstance.Create(.5f,data.Weapon("476-gamedata.base")!,maker,steel,data.Constants);
        return sim.Characters.Spawn(new CharacterHot{Position=new(x,150,1000),Health=100},
            new CharacterCold{IsPlayer=player,Stats=stats,Race=race,Medical=MedicalState.Create(race,50),Fighter=new Fighter(blade,[])},0);
    }
    var a=FighterAt(1000,true);
    var b=FighterAt(1014,false);
    sim.Commands.Enqueue(new Intent(a,Move.Toggle,0){Tick=0});
    sim.Commands.Enqueue(new Intent(a,Move.Draw,0){Tick=0});
    sim.Commands.Enqueue(new AttackOrder([a],b){Tick=0});
    sim.RunTicks(10);
    Assert(school.Owner==a && combat.StateOf(a).AttackSeq==0,"no automatic swing");
    sim.Commands.Enqueue(new Intent(a,Move.Guard,side){Tick=sim.Tick});
    sim.RunTicks(5);
    int block=school.Defence(sim,new DefenceChoiceAsk(sim.Tick,a,b,1,0,(int)side,false,10,0,-1));
    Assert(block>=0 && combat.Techniques[block].AttackDirection1==(int)side,"matched guard "+side);
    sim.Commands.Enqueue(new Intent(a,Move.Strike,side){Tick=sim.Tick,Field=Vector3.UnitX});
    for(int n=0;n<95 && combat.StateOf(a).AttackSeq==0;n++)sim.RunTick();
    var state=combat.StateOf(a);
    Assert(state.AttackTech>=0 && combat.Techniques[state.AttackTech].AttackDirection1==(int)Strikes.Impact(side),"duel "+side+" seq "+state.AttackSeq);
    var cues=school.Markers(sim);
    Assert(cues?.Strike==side && Markers.Player(Gate.None,side,false)==(side,Markers.Amber),"committed attack "+side);
    var arrow=Markers.Arrow("test",atlas,new(100,100),side,Markers.Orange);
    Assert(!arrow.Pickable && arrow.ImageAngle==(side switch{Gate.Left=>-MathF.PI/2,Gate.Right=>MathF.PI/2,Gate.Thrust=>MathF.PI,_=>0}),"arrow "+side);
    Assert(FourGates.Path.Incoming(combat,state,b,sim.Tick,false)==Strikes.Impact(side),"defender cue "+side);
    Assert(FourGates.Path.Incoming(combat,state,a,sim.Tick,false)==Gate.None,"wrong victim suppressed");
    Assert(FourGates.Path.Incoming(combat,state,b,state.AttackStart+state.AttackTicks+1,false)==Gate.None,"after impact");
    sim.RunTicks(120);
    Assert(school.Markers(sim)?.Strike==Gate.None,"ready after recovery");
    school.Inputs(sim,new[]{new Intent(a,Move.Inspect,0){Tick=sim.Tick}});
    Assert(sim.TakeMessages().Last().Contains("Combat XP 1/6"),"combat training "+side);
    school.Inputs(sim,new[]{new Intent(a,Move.Guard,side){Tick=sim.Tick}});
    school.Defended(sim,new CombatDefence(sim.Tick,b,a,1,1,CombatDefenceKind.Dodged,false,true));
    Assert(school.Markers(sim)?.Block==0,"dodge is not a block");
    school.Defended(sim,new CombatDefence(sim.Tick,b,a,1,1,CombatDefenceKind.Blocked,false,true));
    Assert(school.Markers(sim)?.Block==sim.Tick+1,"block signal");
    school.Inputs(sim,new[]{new Intent(a,Move.Draw,0){Tick=sim.Tick}});
    Assert(school.Markers(sim)==null,"no sheathed marker");
    Assert(combat.StateOf(a).AttackSeq==1,"exactly one attack");
    Assert(combat.StateOf(a).Landed==1,"one contact "+side);
}
SchoolTests.Run(db,Assert);
Duels.ValidateProfiles(db,Assert);
TechniqueTests.Run(db,data,race,clips,Assert); TacticsTests.Run(Assert); ImpairmentTests.Run(Assert,db);
HallTests.Run(db,Assert); HallTests.Run(db,Assert,true);
NpcTests.Run(db,Assert);
FolioTests.Run(db,Assert);
EconomyTests.Run(db,Assert);
RetreatTests.Run(Assert); ClinicalTests.Run(Assert); RefiningTests.Run(db,Assert);
CushionTests.Run(db,Assert);
FieldsTests.Run(db,Assert);
EncounterTests.Run(db,Assert);
PoliticsTests.Run(db,Assert); CareersTests.Run(db,Assert); DisciplineTests.Run(db,Assert); StylesTests.Run(db,Assert);
Roads56Tests.Run(db,Assert); LivingTests.Run(db,Assert); ScarTests.Run(db,Assert); DepthTests.Run(db,Assert); HeritageTests.Run(db,Assert); CircuitTests.Run(db,Assert); CircuitTests.Run(db,Assert,true);
FrontiersTests.Run(db,Assert); FrontiersTests.Run(db,Assert,true); WorkshopTests.Run(db,Assert); AfterfallTests.Run(db,Assert); CustomsTests.Run(db,Assert);
OldEmpireTests.Run(db,Assert); LiberationTests.Run(db,Assert); RegionalLoreTests.Run(db,Assert);
JianghuTests.Run(db,Assert);
Console.WriteLine($"{checks} checks passed");























static class CareerStudy {
    public static void Run() {
        foreach(string mode in new[]{"loss","even","win","mixed","light","junior","profound","late"})
        foreach(int aptitude in new[]{1,3,5}) {
            var rng=new Random(42);
            var times=new List<double>();
            double meditation=0,peak=0,trans=0,prof=0,lessons=0;
            int hard=0,light=0,bouts=0;
            for(int j=0;j<2000;j++) {
                Disciple d;
                do {
                    ulong n=(ulong)(rng.Next(50)*5+aptitude-1)<<40;
                    for(int i=0;i<5;i++)n|=(ulong)(rng.Next(51)*5)<<(8*i);
                    d=new Disciple{Nature=n};
                } while(d.Special!=0);
                if(!Enumerable.Range(0,6).All(i=>d.Trait(i)==aptitude)) throw new Exception("aptitude fixture");
                double t=0,m=0,next=0,p=0,tr=0,pr=0;
                int taught=0;
                hard=light=bouts=0;
                int teacher=mode=="profound"?7:mode=="junior"?2:0;
                int Guidance()=>teacher>d.Rank?FourGates.Path.TeachingGap(teacher-d.Rank,teacher==7?75:15,0):0;
                void Fill() {
                    int g=Guidance();
                    while(d.Injury>0 || d.Qi<d.Capacity) {
                        double step=mode=="late"?.05:.01;
                        t+=step;m+=step;
                        d.Settle(t,step,g>0,false,"hall",false,false,g);
                    }
                    d.LeaveSeat();
                }
                while(mode=="late"?d.Rank<8:d.Rank<3 || d.Stage<3) {
                    if(d.DantianDamage>=3)break;
                    while(mode is not ("loss" or "even" or "win") && d.Experience<d.DrillLimit) {
                        int g=Guidance();
                        if(g>0 && t>=next) {
                            t+=.5;next=t+4;taught++;
                            int credit=FourGates.Path.LessonCredit(g);
                            d.Train(credit);
                            d.Experience=Math.Min(d.DrillLimit,d.Experience+credit);
                            if(g>=4)d.Purity=Math.Min(100,d.Purity+g/2);
                            continue;
                        }
                        if(d.Qi<6)Fill();
                        bool h=mode!="light" && d.DrillLimit-d.Experience>=2 && d.Qi>=12;
                        if(h)hard++;else light++;
                        d.Qi-=h?12:6;d.Experience+=h?2:1;t+=(h?37.30:19.39)/World.SecondsPerGameHour;
                    }
                    while(d.Experience<d.Required) {
                        bouts++;d.ScoredExperience();t+=43.51/World.SecondsPerGameHour;
                    }
                    Fill();d.Advance(Guidance());
                    if(d.Rank==4 && p==0)p=t;
                    if(d.Rank==5 && tr==0)tr=t;
                    if(d.Rank==7 && pr==0)pr=t;
                }
                if(d.DantianDamage==3)continue;
                times.Add(t);meditation+=m;peak+=p;trans+=tr;prof+=pr;lessons+=taught;
            }
            times.Sort();
            int count=times.Count;
            Console.WriteLine($"{mode} apt={aptitude} n={count} days={times.Average()/8:f2} median={times[count/2]/8:f2} p90={times[count*9/10]/8:f2} medHours={meditation/count:f2} H{hard} L{light} C{bouts} lessons={lessons/count:f1} Peak={peak/count/8:f1} Trans={trans/count/8:f1} Profound={prof/count/8:f1}");
        }
    }
}

static class ClientVersion {
    public static Meitou.Content.CodeModVersion Read() {
        var tag=typeof(Meitou.Modding.ModHost).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute),false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>().Single(a=>a.Key=="GitTag").Value;
        return Meitou.Content.CodeModVersion.OfTag(tag) ?? throw new Exception("Unknown Meitou client tag");
    }
}
