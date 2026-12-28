using System;
using System.Linq;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.Gameplay.Combat;
using Meitou.Data.Gameplay.Economy;
using Meitou.Simulation.Construction;
using Meitou.Simulation;
using Meitou.Simulation.Production;
using Meitou.Simulation.Population;
using Meitou.Simulation.Bodies;
using System.Numerics;
using Meitou.Game.Ui;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Movement;
namespace FourGates;
static class WorkshopTests {
    static void TestBath(GameDatabase db,PopulationData map,Action<bool,string> check) {
        var path=new Path();
        var beds=new BedSystem(map);
        var floor=new OpenGroundWalkability((_,_)=>150);
        using var pop=new PopulationSystem(map);
        using var w=new World(new WorldSettings(),floor,new ITickSystem[]{new MovementSystem(new PathService(floor,true)),pop,path,beds});
        var race=RaceData.From(db.OfType(FcsRecordType.Race).First(r=>r.Name=="Greenlander"),db);
        var items=new Meitou.Simulation.Items.Inventory();
        var actor=new CharacterCold{IsPlayer=true,Faction=0,Race=race,Stats=new CharacterStats(),Medical=MedicalState.Create(race,25),Inventory=items};
        var patient=w.Characters.Spawn(new CharacterHot{Position=new(1000,150,1000),Health=100,WalkSpeed=30,MaxSpeed=65},actor,0);
        var bath=new BuildSite{Id="bath",Record="murim-bath",Owner=0,Materials=[],Position=new(1130,150,1000),Complete=true};
        w.Buildings.Add(bath);
        w.TellReady(false); w.RunTicks(2);
        w.Fixtures.RegisterPlayerBuilding(w,map,bath);
        var bed=w.Fixtures.OfBuilding(bath.Id).Single(f=>f.Kind==FixtureKind.Bed);
        check(beds.FindFor(w,patient.Slot)==null && !path.Allows(w,new BedAsk(w.Tick,patient,bed.Id,bed.Building,bed.Owner,true)),"AI sleep search excludes treatment bed");
        var d=new Disciple{DantianDamage=1,Injury=6,Rank=1};
        path.Seed(w,patient,d);
        foreach(int i in new[]{2,3,4}) items.Add(map.Items.Create(Path.MedicineId(i))!);
        var selected=new UiSelectedBuilding(bath.Id,bath.Record,bath.Id,"Medicinal Bath",true);
        var context=new UiBuildingContext(selected,w.Snapshot,()=>w.Tick,c=>w.Commands.Enqueue(c));
        var journal=new Journal(new Controls(null!),_=>{},"");
        Fieldwork.Building(context,journal,patient).Single(b=>b.Caption=="Soak").Press(); w.RunTick();
        string result=((JournalView)path.Publish(w)!).Feedback;
        check(beds.Reserved(bed,CharacterId.None) && actor.InWhat==null && items.All().Count()==3,"native bath walk reserves without spending "+result);
        w.Commands.Enqueue(new StopCommand([patient]){Tick=w.Tick}); w.RunTick();
        check(!beds.Reserved(bed,CharacterId.None) && items.All().Count()==3,"cancelled walk frees bath and keeps supplies");
        var target=new UiMenuTarget(UiMenuTargetKind.Building,selected.Name,bath.Position){Id=bath.Id,Record=bath.Record};
        var menu=new UiMenuTargetContext(target,[patient],default,()=>false,()=>w.Tick,c=>w.Commands.Enqueue(c));
        Fieldwork.Rows(menu,journal,w.Snapshot).Single(b=>b.Caption=="Medicinal soak").Choose(); w.RunTick();
        for(int i=0;i<900 && actor.InWhat==null;i++) w.RunTick();
        path.DeskTick(w);
        check(actor.InWhat==bed.Id && actor.InSomething==HeldState.Bed && actor.ModTaskBar!=null,$"bath walk arrives {actor.InWhat} at {w.Characters.Next[patient.Slot].Position} task {actor.Running?.Row}, queue {actor.OrderQueue.Front?.Row}, {actor.ModTaskBar?.Progress}");
        w.GameHours+=.5; path.DeskTick(w);
        check(d.DantianDamage==1 && items.All().Single().Record==Path.MedicineId(4) && d.Injury is >0 and <6,"scar requires full hour");
        w.GameHours+=.51; path.DeskTick(w);
        for(int i=0;i<180 && actor.InSomething==HeldState.Bed;i++) w.RunTick();
        check(d.DantianDamage==0 && !items.All().Any() && actor.InSomething==HeldState.None,"bath repairs and releases");
        d.Injury=6;
        foreach(int i in new[]{2,3}) items.Add(map.Items.Create(Path.MedicineId(i))!);
        w.Commands.Enqueue(new UseBedOrder([patient],bed.Id){Tick=w.Tick}); w.RunTick();
        for(int i=0;i<180 && actor.InWhat==null;i++) w.RunTick();
        w.GameHours+=1.1; path.DeskTick(w);
        check(actor.InWhat==bed.Id && items.All().Count()==2 && d.Injury==6,$"ordinary sleep in bath never triggers paid treatment {actor.InWhat} {actor.Running?.Row} {items.All().Count()} {d.Injury}");
    }
    internal static void Run(GameDatabase db,Action<bool,string> check) {
        MachineData Bench(string id)=>MachineData.From(db,db.Find(id)!)!;
        var smith=Bench("2033-gamedata.base");
        var projects=db.OfType(FcsRecordType.Research).Where(r=>r.StringId.StartsWith("murim-study-")).Select(ResearchData.From).ToArray();
        check(projects.Length==31 && projects.All(p=>p.Time>0 && p.Level>0 && !p.BlueprintOnly &&
            p.Requirements.All(q=>db.Find(q)?.Type==FcsRecordType.Research) && p.Cost.Any(c=>c.Count>0 && db.Find(c.Item)!=null)),"school research costs and requirements");
        var state=new ResearchState();
        state.Set(db,new[]{"1892-gamedata.base"});
        check(state.Offered(false).Contains(Workshop.GrandHall) && state.Offered(false).Contains(Workshop.Hall) && state.Offered(false).Contains("3384-TwoStorey.mod") &&
            db.Find(Workshop.Hall)!.GetReferences("interior").Count>0,"Small House offers original and furnishable Sect Hall");
        var town=TownData.From(db.Find(Order.All[0].Seat.town)!);
        var factions=new[]{new FactionData{Id="player",Name="School"},new FactionData{Id="outsider",Name="Other"}};
        var map=new PopulationData{Db=db,Sites=[new TownSite(0,town,default,default)],Factions=factions,
            SiteFactions=[1],PlayerFaction=0,Relations=FactionRelations.Build(factions)};
        TestBath(db,map,check);
        ScribeTests.Run(db,map,check);
        var school=new Path();
        using(var pop=new PopulationSystem(map))
        using(var w=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),new ITickSystem[]{pop,school})) {
            var id=w.Characters.Spawn(default,new CharacterCold{IsPlayer=true,Faction=0,Stats=new CharacterStats()},0);
            var hall=new BuildSite{Id="school",Record=Workshop.Hall,Owner=0,Materials=[],Position=Vector3.Zero};
            w.Buildings.Add(hall);
            check(!Path.CanFound(w,id),"unfinished hall");
            hall.Complete=true;
            check(Path.CanFound(w,id),"completed player hall");
            w.TellReady(false);
            w.RunTicks(1);
            var menu=new UiMenuTargetContext(new UiMenuTarget(UiMenuTargetKind.Building,"Sect Hall",default)
                {Id=hall.Id,Record=hall.Record},[id],default,()=>false,()=>w.Tick,_=>{});
            var choices=Fieldwork.Rows(menu,new Journal(new Controls(null!),_=>{},""),w.Snapshot);
            check(choices.Any(r=>r.Caption=="Found a sect"),"completed hall in native site menu");
            var journal=new Journal(new Controls(null!),_=>{},"");
            var ui=new UiHost();
            using var registration=ui.Register(journal);
            Intent? issued=null;
            void Send(SimCommand c)=>issued=c as Intent;
            var target=new UiSelectedBuilding(hall.Id,hall.Record,hall.Id,"Hall",true);
            var panel=new UiBuildingContext(target,w.Snapshot,()=>w.Tick,Send);
            check(Fieldwork.Building(panel,journal,id).Any(b=>b.Caption=="Found a sect"),"native hall button");
            var fighter=w.Snapshot.Characters.Single(x=>x.Id==id);
            var self=new UiMenuTargetContext(new UiMenuTarget(UiMenuTargetKind.Character,"Self",default){Character=fighter},
                [id],default,()=>false,()=>w.Tick,Send);
            var selfRows=Fieldwork.Rows(self,journal,w.Snapshot).ToArray();
            var recipes=selfRows.Where(r=>r.Caption.StartsWith("Make ")).ToArray();
            var drills=selfRows.Where(r=>!r.Caption.StartsWith("Make ")).ToArray();
            check(drills.Length==3,"three continuous training choices");
            for(int i=0;i<3;i++) {
                drills[i].Choose();
                check(issued?.Who==id && issued.Action==Move.Exercise && issued.Page==i+1,"menu practice "+i);
            }
            check(recipes.Length==2,"field remedies only");
            for(int i=0;i<recipes.Length;i++) {
                recipes[i].Choose();
                check(issued?.Who==id && issued.Action==Move.Medicine && issued.Page==i+1,"menu recipe "+i);
            }
            var jobContext=new UiCharacterContext(fighter,w.Snapshot,()=>w.Tick,Send);
            var jobs=ui.JobPanelButtons(jobContext);
            jobs.Single(b=>b.Caption=="Gather").Press();
            check(issued is {Action:Move.Medicine,Page:0},"gather herbs in Jobs");
            jobs.Single(b=>b.Caption=="Meditation job").Press();
            check(issued is {Action:Move.Job} && !jobs.Any(b=>b.Caption=="Advance"),"meditation job and no premature breakthrough");
            var ready=new Disciple{Experience=6};
            ready.Qi=ready.Capacity;
            school.Seed(w,id,ready);
            school.Inputs(w,[new Intent(id,Move.Read,0){Tick=w.Tick}]);
            w.RunTicks(1);
            var advance=ui.JobPanelButtons(new UiCharacterContext(fighter,w.Snapshot,()=>w.Tick,Send)).Single(b=>b.Caption=="Advance");
            advance.Press();
            check(issued is {Action:Move.Breakthrough} && advance.Tooltip!.Contains("Success 100%"),"native breakthrough prompt and action");
            ready.SectId="player"; ready.Standing=4; ready.Rank=2;
            w.RunTicks(1);
            var founder=Fieldwork.Building(new UiBuildingContext(target,w.Snapshot,()=>w.Tick,Send),journal,id).ToArray();
            check(founder.Any(x=>x.Caption=="Robe colours") && founder.Any(x=>x.Caption=="Art Creator") &&
                !founder.Any(x=>x.Caption=="Found a sect"),"founder tools on the hall");
            ready.Standing=1;
            w.RunTicks(1);
            check(!Fieldwork.Building(new UiBuildingContext(target,w.Snapshot,()=>w.Tick,Send),journal,id)
                .Any(x=>x.Caption is "Robe colours" or "Art Creator" or "Found a sect"),"disciples cannot amend the school");
            var remedyTips=ui.ItemTooltipLines(new UiItemTooltipContext(Path.MedicineId(5),"Needle","",1,0,0));
            check(remedyTips.Any(t=>t.Value=="1 Red mountain root") && db.Find(Path.MedicineId(5))!.GetString("description").Contains("Right-click to use. Coat weapon"),"inventory poison actions and recipe");
            foreach(int product in new[]{1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16}) {
                var tips=ui.ItemTooltipLines(new UiItemTooltipContext(Path.MedicineId(product),"Medicine","",1,0,0));
                check(tips.Any(t=>t.Value==Path.CostLine(product)) && tips.Any(t=>t.Value==Path.Workstation(product)),"workstation and ingredients "+product);
            }
            check(Path.Workstation(10)=="Alchemy Bench" && Path.Workstation(13)=="Elixir Furnace","pill and elixir production");
            var item=map.Items.Create(Folios.Record(Design.Default,3))!;
            Folios.Mark(item,Design.Default);
            var artTips=ui.ItemTooltipLines(new UiItemTooltipContext(item.Record,item.Name,"",1,0,0){Tags=item.Tags});
            check(artTips.Any(t=>t.Value==Design.Default.Name) && artTips.Any(t=>t.Value=="1 through 3"),"native tooltip reads tagged custom art");
            var clinic=new BuildSite{Id="clinic",Record=Workshop.Dispensary,Owner=0,Materials=[],Complete=true};
            w.Buildings.Add(clinic);
            var powered=new ProductionSystem(map).Ensure(w,clinic)!;
            powered.HasPower=true;
            var medicine=w.Characters.Cold(id.Slot)!.Inventory=new Meitou.Simulation.Items.Inventory();
            foreach(int ingredient in new[]{2,3,4}) medicine.Add(map.Items.Create(Path.MedicineId(ingredient))!);
            ready.DantianDamage=1;
            check(school.DepthAction(w,id,ready,4).Contains("started"),"powered dispensary accepts scar treatment");
            powered.PowerOn=false;
            w.GameHours+=1.1; school.DeskTick(w);
            check(ready.DantianDamage==1 && medicine.All().Count()==3 && !WorkOrder.Active(w,id,WorkOrder.Bath),"power failure keeps supplies and cancels bath");
            powered.PowerOn=true;
            school.DepthAction(w,id,ready,4); w.GameHours+=1.1; school.DeskTick(w);
            check(ready.DantianDamage==0 && !medicine.All().Any(),"scar bath consumes tonic, salve and Clarity pill");
            hall.Owner=1;
            check(!Path.CanFound(w,id),"someone else's hall");
            hall.Owner=0; hall.Destroyed=true;
            check(!Path.CanFound(w,id),"destroyed hall");
        }
        state.Set(db,new[]{"murim-study-herbs","murim-study-hall"});
        check(state.Offered(false).Contains(Workshop.Dispensary) && state.Offered(false).Contains("murim-archive") &&
            state.UnlockedCrafts.Contains((CraftKind.Item,Path.MedicineId(2))) &&
            !state.UnlockedCrafts.Contains((CraftKind.Item,Path.MedicineId(4))),"basic research unlocks pharmacy and archive only");
        state.Set(db,projects.Select(p=>p.Id));
        check(state.UnlockedCrafts.Contains((CraftKind.Item,Path.MedicineId(4))) &&
            Workshop.Patterns.All(p=>state.UnlockedCrafts.Contains((CraftKind.Weapon,Workshop.Arm(p.code)))),"native research unlocks advanced patterns");
        foreach(var p in Workshop.Patterns) {
            var id=Workshop.Arm(p.code);
            var weapon=WeaponData.From(db.Find(id)!);
            var source=WeaponData.From(db.Find(p.source)!);
            int expected=p.code switch {"shadow" or "mist"=>0,"court" or "eclipse"=>1,"scroll" or "wheel"=>2,"iron"=>3,"sun"=>4,_=>8};
            check(weapon.SkillCategory==expected,"signature skill "+p.code);
            check(weapon.SkillCategory==source.SkillCategory && weapon.AttackMod==source.AttackMod+p.balance &&
                weapon.DefenceMod==source.DefenceMod-p.balance && weapon.Length==source.Length,"pattern tradeoff "+p.code);
            check(VendorList.From(db,db.Find(p.vendor)!).Entries.Any(x=>x.Id==id),"vendor and manufacturer "+p.code);
            var craft=smith.Craft!.Options.First(x=>x.Item==id);
            var recipe=smith.Craft.Recipe(db,GameConstants.Default,craft,smith.Inputs);
            check(recipe.Inputs.Any(x=>x.PerItem>0) && projects.Count(y=>y.EnableCrafts.Any(t=>t.Id==id))==1,"researchable forged weapon "+p.code);
        }
        check(CraftBench.From(db,db.Find("2931-gamedata.base")!)!.Options.Any(x=>x.Item==Workshop.Arm("chain")),"unarmed bindings");
        foreach(var (key,products) in new[]{("nursery",new[]{1,7,8,9}),("alchemy",new[]{2,3,10,5,6,14,15}),("poison",new[]{5,6}),("furnace",new[]{4,11,12,16})}) {
            var bench=Bench("murim-"+key);
            check(state.Offered(false).Contains("murim-"+key) && bench.Stat==0 && bench.Craft!.Options.Count==products.Length,"station "+key);
            foreach(int i in products) {
                var option=bench.Craft!.Options.Single(x=>x.Item==Path.MedicineId(i));
                var recipe=bench.Craft.Recipe(db,GameConstants.Default,option,bench.Inputs);
                check(recipe.Inputs.Count==(i is 1 or 2 or 5 or 6?1:2) && recipe.Inputs.All(x=>x.PerItem>0) &&
                    state.UnlockedCrafts.Contains((CraftKind.Item,option.Item)), "inputs and research "+option.Item);
            }
        }
        check(state.Offered(false).Contains("murim-pill-stove") && state.Offered(false).Contains("murim-bath") &&
            state.Offered(false).Count(x=>x.StartsWith("murim-herbfarm-"))==5,"new stove, tub and all five farms offered");
        var production=new ProductionSystem(map);
        using(var world=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),new ITickSystem[]{production,school})) {
            var plans=new[]{"murim-qi-platform","murim-ancient-chamber"};
            var learned=world.Players.Factions[0].Research;
            learned.Set(db,projects.Select(p=>p.Id));
            foreach(string seat in new[]{Workshop.Cushion,"murim-platform","murim-refined-platform"}.Concat(plans)) {
                var build=BuildingBuildData.From(db.Find(seat)!);
                check(build.Materials.All(m=>m.Required>0 && db.Find(m.Item)?.Type==FcsRecordType.Item) &&
                    build.Materials.Count>0 && learned.Offered(false).Contains(seat)==!plans.Contains(seat),"ordinary research and materials "+seat);
                {
                    check(db.Find(seat)!.GetReferences("parts").Count(part=>part.TargetStringId==seat+"-frame")==1,"dedicated seat model "+seat);
                    foreach(var part in db.Find(seat)!.GetReferences("parts").Where(p=>p.TargetStringId!=seat+"-frame")) {
                        var trim=db.Find(part.TargetStringId)!;
                        var sub=Meitou.Data.Ogre.OgreMeshReader.ReadFile("mod/Kenshi Martial World/"+part.TargetStringId+".mesh");
                        var mat=db.Find(trim.GetReferences("material").Single().TargetStringId)!;
                        check(sub.Bounds!=null && sub.SubMeshes.Count==1 && trim.GetPath("xml collision")=="" &&
                            mat.Filenames["texture map"].Contains(@"data\buildings\materials"),"native trim "+part.TargetStringId);
                    }
                    var frame=db.Find(seat+"-frame")!;
                    var mesh=Meitou.Data.Ogre.OgreMeshReader.ReadFile("mod/Kenshi Martial World/"+seat+".mesh");
                    check(frame.Filenames["phs or mesh"].EndsWith(seat+".mesh") && mesh.Bounds!=null && mesh.SubMeshes.Count==1,"readable mesh "+seat);
                }
            }
            foreach(string id in new[]{"52319-rebirth.mod","48675-rebirth.mod","51378-rebirth.mod"}) {
                var list=VendorList.From(db,db.Find(id)!);
                var tables=new Meitou.Simulation.Items.VendorTables();
                int found=0,other=0;
                for(ulong seed=1; seed<=16384; seed++) {
                    var rng=new RandomStream(seed,7,RngPurpose.Loot);
                    var pool=tables.Fetch(map,list,0);
                    var rolled=Meitou.Simulation.Items.ItemSlots.Roll(map,list,pool,0,ref rng).Item;
                    if(rolled?.CompanyId=="plans-"+plans[0]) found++;
                    if(rolled?.CompanyId=="plans-"+plans[1]) other++;
                }
                Console.WriteLine($"Furniture plans, {id}: platform {found}/16384, chamber {other}/16384 first draws");
                check(found>0 && other>0 && found+other<16384,"native blueprint rolls "+id);
            }
            foreach(string seat in plans) {
                var key="plans-"+seat;
                var sheet=map.Items.Create(key)!;
                check(ResearchData.From(db.Find(key)!).BlueprintOnly && map.Items.ResearchOf(sheet)?.StringId==key,"physical plan "+key);
                foreach(var id in new[]{"52319-rebirth.mod","48675-rebirth.mod","51378-rebirth.mod"})
                    check(VendorList.From(db,db.Find(id)!).Entries.Any(e=>e.Id==key && e.Type==FcsRecordType.Research),"stock "+key+id);
                check(production.Learn(world,sheet) && learned.Offered(false).Contains(seat) && !production.Learn(world,sheet),"read once "+key);
            }
            var restored=new ResearchState();
            restored.Set(db,plans.Select(x=>"plans-"+x));
            check(plans.All(id=>restored.Offered(false).Contains(id)),"restore learned designs without ordinary research");
            foreach(bool player in new[]{true,false}) {
                var stats=new CharacterStats();
                var who=world.Characters.Spawn(default,new CharacterCold{Stats=stats,IsPlayer=player},0);
                var student=new Disciple(); school.Seed(world,who,student);
                student.Field.Kind=FieldDuty.Tonic;
                foreach(int i in new[]{1,2,10,14,15}) {
                    if(i>=14) Pharmacy.Brew.Set(stats,0);
                    var bench=Bench(i==1?"murim-nursery":"murim-alchemy");
                    var option=bench.Craft!.Options.Single(x=>x.Item==Path.MedicineId(i));
                    var recipe=bench.Craft.Recipe(db,GameConstants.Default,option,bench.Inputs);
                    var queue=new CraftState();
                    var job=new CraftJob(recipe);
                    queue.Queue.Add(job);
                    var machine=new Machine{Site="test",Data=bench,Smith=who,Craft=queue,Inputs=bench.Inputs.Select(x=>new InputSlot(x)).ToArray()};
                    bool Work()=> (bool)HarmonyLib.AccessTools.Method(typeof(ProductionSystem),"CraftStep").Invoke(production,[world,machine,0f,1f,2f,true])!;
                    check(!Work() && job.Progress==0,"blocked or empty");
                    if(i>=10) {
                        check(queue.Bound==null,"unskilled operator blocked before binding");
                        Pharmacy.Brew.Set(stats,i==10?50:85);
                        Work();
                    }
                    foreach(var input in machine.Inputs) input.Count=(int)input.Rate;
                    var operatorCold=world.Characters.Cold(who.Slot)!;
                    operatorCold.OperateSite=machine.Site;
                    bool Partial()=>(bool)HarmonyLib.AccessTools.Method(typeof(ProductionSystem),"CraftStep").Invoke(production,[world,machine,0f,1f,.01f,true])!;
                    check(Partial() && job.Progress is >0 and <1,"partial native recipe "+i);
                    if(player){
                        check(operatorCold.ModTaskBar is {} bar && bar.Progress==job.Progress && bar.Text==Path.ProductName(i),"bar mirrors native work");
                        operatorCold.OperateSite=null;
                        school.ClearBenchBars(world);
                        check(operatorCold.ModTaskBar==null,"walking away clears the bench bar");
                        operatorCold.OperateSite=machine.Site;
                        operatorCold.ModTaskBar=new TaskBar("Different task",.2f);
                        check(Partial() && operatorCold.ModTaskBar?.Text=="Different task","preserve other task bars");
                        operatorCold.ModTaskBar=null;
                    }
                    check(Work() && queue.Done.Single().Record==option.Item && machine.Inputs.All(x=>x.Count==0) &&
                        Pharmacy.Trade(i).Level(stats)>(i==10?50:i>=14?85:0),"native craft "+i+" player="+player);
                }
                check(student.Field.Count==1,"tonic credit only");
                foreach(string vessel in new[]{"murim-pill-stove","murim-elixir-stove","murim-hall-furnace"}) {
                var pills=Bench(vessel);
                check(pills.Inputs.Count==2 && pills.Craft!.Options.Count==(vessel=="murim-pill-stove"?5:vessel=="murim-elixir-stove"?1:6),"furnace options "+vessel);
                Pharmacy.Brew.Set(stats,100);
                student.Formula=true;
                foreach(var pill in pills.Craft!.Options) {
                    var recipe=pills.Craft.Recipe(db,GameConstants.Default,pill,pills.Inputs);
                    var q=new CraftState();
                    q.Queue.Add(new CraftJob(recipe));
                    var m=new Machine{Site="pill-test",Data=pills,Smith=who,Craft=q,Inputs=pills.Inputs.Select(x=>new InputSlot(x)).ToArray()};
                    bool Cook()=>(bool)HarmonyLib.AccessTools.Method(typeof(ProductionSystem),"CraftStep").Invoke(production,[world,m,0f,1f,2f,true])!;
                    Cook();
                    m.Inputs[0].Count=(int)m.Inputs[0].Rate;
                    check(!Cook() && q.Done.Count==0 && q.Queue[0].Progress==0,"one ingredient never makes "+pill.Item);
                    m.Inputs[1].Count=(int)m.Inputs[1].Rate;
                    check(Cook() && q.Queue.Count==0 && q.Done.Single().Record==pill.Item && m.Inputs.All(x=>x.Count==0),"two inputs and native output "+pill.Item);
                }
            }
        }
        }
        var pharmacy=Bench(Workshop.Dispensary);
        check(pharmacy.Craft!.Options.Count==5,"dispensary queue");
        for(int i=2;i<=6;i++) {
            var item=Path.MedicineId(i);
            var option=pharmacy.Craft.Options.Single(x=>x.Item==item);
            var recipe=pharmacy.Craft.Recipe(db,GameConstants.Default,option,pharmacy.Inputs);
            check(recipe.Inputs.Count==(i is 3 or 4?2:1) && recipe.Inputs.All(x=>x.PerItem>=1 && db.Find(x.Item)!=null) &&
                projects.Any(y=>y.EnableCrafts.Any(t=>t.Id==item)),"medicine recipe "+item);
        }
        check(Bench("murim-study-desk").Function==MachineData.ResearchFunction && Bench("murim-archive").IsStorage,"functional desk and archive");
        var stove=Bench("1944-gamedata.base");
        var meal=stove.Craft!.Options.First(x=>x.Item=="murim-reed-congee");
        check(stove.Craft.Recipe(db,GameConstants.Default,meal,stove.Inputs).Inputs.Any(x=>x.Item==Path.MedicineId(0)),"inn meal uses herbs");
        var inns=db.OfType(FcsRecordType.SquadTemplate).Where(x=>x.GetReferences("vendors").Any(v=>v.TargetStringId=="murim-inn-menu")).ToArray();
        check(inns.Length>=5 && inns.All(x=>x.GetBool("public beds") && x.GetBool("is trader") && x.GetReferences("vendors").Count>1),"inn rental and vendors");
    }
}
