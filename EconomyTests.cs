using System;
using System.IO;
using System.Linq;
using Meitou.Data;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Combat;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Economy;
using Meitou.Data.Fcs;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Items;
using Meitou.Simulation.Production;
using Meitou.Simulation.Population;
using Meitou.Simulation.Player;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Factions;

namespace FourGates;
static class EconomyTests {
    static void HaulSupplies(PopulationData data,Action<bool,string> check) {
        var floor=new OpenGroundWalkability((_,_)=>150);
        using var world=new World(new WorldSettings(),floor,new ITickSystem[]{
            new PlayerSystem(),new MovementSystem(new PathService(floor,true)),new ProductionSystem(data)});
        world.Player.Faction=0;
        var squad=new Squad{Id=world.Squads.NextId(),TemplateId="haulers",Faction=0};
        world.Squads.Add(squad);
        var human=RaceData.From(data.Db.OfType(FcsRecordType.Race).First(r=>r.Name=="Greenlander"),data.Db);
        for(int i=0;i<17;i++) {
            var pos=new System.Numerics.Vector3(1000+100*i,150,1000);
            string key=Path.SupplyStore(i);
            world.Buildings.Add(new BuildSite{Id=key,Record=key,Position=pos,Owner=0,Town=1,Materials=[],Complete=true});
            var bag=new Inventory();
            bag.Add(data.Items.Create(Path.MedicineId((i+1)%17))!);
            bag.Add(data.Items.Create(Path.MedicineId(i))!);
            var worker=new CharacterCold{Race=human,Medical=MedicalState.Create(human,50),SquadId=squad.Id,
                Stats=new CharacterStats(),Inventory=bag,IsPlayer=true,Faction=0};
            var id=world.Characters.Spawn(new CharacterHot{Position=pos+new System.Numerics.Vector3(0,0,65),
                Health=100,WalkSpeed=15,MaxSpeed=40},worker,0);
            squad.Members.Add(id);
            if(i==0) squad.Leader=id;
        }
        world.RunTicks(2);
        for(int i=0;i<17;i++) {
            string key=Path.SupplyStore(i);
            world.Commands.Enqueue(new AddJob([squad.Members[i]],Meitou.Data.Gameplay.Ai.TaskType.OperateStorage,key){Tick=world.Tick});
        }
        world.RunTicks(600);
        // After the assigned haul, Jobs can also auto-ditch the second item into
        // its own nearby bin. Check the destination and conserve both copies.
        for(int i=0;i<17;i++) {
            string key=Path.SupplyStore(i);
            var stock=world.Machines.Find(key)?.Storage;
            string item=Path.MedicineId(i);
            int carried=squad.Members.Sum(id=>world.Characters.Cold(id.Slot)!.Inventory!.All()
                .Where(x=>x.Record==item).Sum(x=>x.Quantity));
            check(stock!=null && stock.Items.Count>0 && stock.Items.All(x=>x.Record==item) &&
                stock.Items.Sum(x=>x.Quantity)+carried==2,"native hauling job "+key);
        }
    }
    internal static void Run(GameDatabase db,Action<bool,string> check) {
        var factions=new[]{new FactionData{Id="player",Name="School"}};
        var data=new PopulationData{Db=db,Sites=[],Factions=factions,PlayerFaction=0,Relations=FactionRelations.Build(factions)};
        foreach(var (vendor,item) in new[]{
            ("14471-rebirth.mod",Path.MedicineId(4)), ("44862-rebirth.mod",Path.MedicineId(2)),
            ("51746-rebirth.mod",Path.MedicineId(5)), ("50929-rebirth.mod",Path.MedicineId(6)),
            ("49934-rebirth.mod",Folios.Record(Order.All[4].Signature,4)),
            ("48675-rebirth.mod",Folios.Record(Order.All[6].Signature,4)),
            ("62771-rebirth.mod",Folios.Record(Order.All[2].Signature,4))}) {
            var list=VendorList.From(db,db.Find(vendor)!);
            check(list.Entries.Any(x=>x.Id==item && x.Weight>0) && list.Entries.Any(x=>!x.Id.StartsWith("murim-")) &&
                db.OfType(FcsRecordType.SquadTemplate).Any(r=>r.ToFcsRecord().References.Values.Any(l=>l.Any(x=>x.TargetStringId==vendor))),
                "native trade or loot "+vendor);
        }
        Meitou.Data.Gameplay.Construction.MachineData Machine(string key)=>
            Meitou.Data.Gameplay.Construction.MachineData.From(db,db.Find(key)!)!;
        foreach(var (key,i) in new[]{("leaf",0),("root",1)}) {
            var plot=Machine("murim-plot-"+key);
            check(plot.Farm!=null && plot.Output?.Item==Path.MedicineId(i) && plot.Inputs.Count>0,"watered farm "+key);
        }
        foreach(int i in new[]{0,1,7,8,9}) {
            var key=Path.MedicineId(i).Substring("murim-remedy-".Length);
            var farmRow=Machine("murim-herbfarm-"+key);
            check(farmRow.Farm is {Inside:true,Plants:>0,ConsumptionRate:>0} && farmRow.Output?.Item==Path.MedicineId(i) &&
                farmRow.Inputs.Count==1 && farmRow.Inputs[0].Rate>0,"watered indoor medicinal farm "+key);
        }
        check(Machine("40569-small_changes_otto.mod").Output?.Item=="1965-gamedata.base","vanilla hemp unchanged");
        var stove=Machine("murim-pill-stove");
        var kitchen=Machine("1944-gamedata.base").Craft!.Options.Select(x=>x.Item).ToHashSet();
        check(stove.Craft?.Options.Count==5 && stove.Inputs.Count==2 &&
              new[]{"42334-changes_otto.mod","42337-changes_otto.mod","43956-rebirth.mod","43955-rebirth.mod",
                    "43961-rebirth.mod","43959-rebirth.mod","43957-rebirth.mod","43960-rebirth.mod","1016-gamedata.base",
                    "murim-reed-congee"}.All(kitchen.Contains) && !stove.Craft.Options.Any(o=>kitchen.Contains(o.Item)),
            "dedicated stove keeps original nine cooking recipes and congee separate");
        foreach(var option in stove.Craft!.Options) {
            var recipe=stove.Craft.Recipe(db,Meitou.Data.Gameplay.GameConstants.Default,option,stove.Inputs);
            check(recipe.Inputs.Count==2 && recipe.Inputs.All(x=>x.PerItem>0) && new[]{4,11,12,10,16}.Any(i=>option.Item==Path.MedicineId(i)),
                "two ingredients per pill "+option.Item);
        }
        var herbsStore=Machine("murim-herb-store");
        var medicineStore=Machine("murim-remedy-store");
        var unlocked=db.Find("murim-study-herbs")!.GetReferences("enable buildings");
        var supplies=Enumerable.Range(0,17).Select(i=>data.Items.Create(Path.MedicineId(i))!).ToArray();
        for(int i=0;i<17;i++) {
            bool herb=i is 0 or 1 or 7 or 8 or 9;
            check(herbsStore.StorageLimit.Contains(Path.MedicineId(i))==herb &&
                medicineStore.StorageLimit.Contains(Path.MedicineId(i))!=herb,"native haul target "+i);
            string key=Path.SupplyStore(i);
            var bin=Machine(key);
            check(bin.IsStorageBuilding && bin.HasInventory && bin.StorageLimit.Count==1 &&
                unlocked.Count(x=>x.TargetStringId==key)==1 && db.Find(key)!.GetString("building category")=="STORAGE",
                "dedicated storage unlocked "+key);
            for(int j=0;j<supplies.Length;j++)
                check(bin.Accepts(supplies[j].Record,supplies[j].Type)==(i==j),"native haul filter "+key+" / "+j);
            var grid=new Inventory(bin.StorageWidth,bin.StorageHeight){StackBonusMult=bin.StackBonusMult,Limited=true};
            check(grid.Add(data.Items.Create(Path.MedicineId(i))!),"dedicated storage fits "+key);
        }
        HaulSupplies(data,check);
        var school=new Path();
        using var pop=new PopulationSystem(data);
        using var w=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>150),new ITickSystem[]{school,pop,new ProductionSystem(data)});
        var bag=new Inventory();
        var cold=new CharacterCold{IsPlayer=true,Stats=new CharacterStats(),Inventory=bag};
        var herbs=Path.HerbsNear(w,new(0,150,0),250).ToArray();
        var plant=herbs.First();
        check(herbs.Length>1 && herbs.SequenceEqual(Path.HerbsNear(w,new(0,150,0),250)),"stable herbs on open terrain");
        check(plant.Hit(plant.Position+System.Numerics.Vector3.UnitY*50,-System.Numerics.Vector3.UnitY)>0 &&
            plant.Hit(plant.Position+System.Numerics.Vector3.UnitY*50,System.Numerics.Vector3.UnitX)==null,"plant ray pick");
        var id=w.Characters.Spawn(new CharacterHot{Position=plant.Position},cold,0);
        var d=new Disciple{Rank=2,Stage=3,Injury=4};
        school.Seed(w,id,d);
        string Act(int i)=>school.EconomyAction(w,id,d,i);
        int Count(int i)=>bag.All().Where(x=>x.Record==Path.MedicineId(i)).Sum(x=>x.Quantity);
        var other=w.Characters.Spawn(new CharacterHot{Position=plant.Position},new CharacterCold{IsPlayer=true,Stats=new CharacterStats(),Inventory=new Inventory()},0);
        var empty=w.Characters.Spawn(new CharacterHot{Position=new(0,150,0)},new CharacterCold{IsPlayer=true,Stats=new CharacterStats(),Inventory=new Inventory()},0);
        check(school.EconomyAction(w,empty,new Disciple(),0).StartsWith("Cannot reach"),"empty ground yields no herbs without walking");
        d.NextGather=w.GameHours+4;
        check(Act(0).StartsWith("Gathering") && Count(0)+Count(1)==0,"work starts without instant herbs or legacy cooldown");
        check(school.EconomyAction(w,other,new Disciple(),0).Contains("already gathering"),"reserve a plant for one gatherer");
        w.GameHours+=.125; school.EconomyTick(w);
        check(Count(0)+Count(1)==0 && cold.ModTaskBar?.Progress==.5f && school.Pose(w,id,w.Tick)!=null,"half harvest pose and bar");
        check(Act(0).Contains("stopped") && cold.ModTaskBar==null,"stop gathering");
        Act(0); w.GameHours+=.125; school.EconomyTick(w);
        check(Count(0)+Count(1)==0,"restart discards incomplete work");
        w.GameHours+=.125; school.EconomyTick(w);
        int harvest=Count(0)+Count(1);
        check(harvest>0 && cold.ModTaskBar?.Progress==0,"harvest and repeat");
        w.GameHours+=.25; school.EconomyTick(w);
        check(Count(0)+Count(1)==harvest*2,"second harvest");
        school.Inputs(w,new[]{new StopCommand([id]){Tick=w.Tick}});
        w.GameHours+=.3; school.EconomyTick(w);
        check(Count(0)+Count(1)==harvest*2 && cold.ModTaskBar==null,"stop order cancels harvest");
        check(Act(3).StartsWith("Requires"),"no free pills");
        for(int i=0;i<2;i++) for(int n=0;n<8;n++) check(bag.Add(data.Items.Create(Path.MedicineId(i))!),"store supplies");
        int leaves=Count(0),roots=Count(1);
        check(Pharmacy.Herbs.Level(cold.Stats)>0 && Act(3).Contains("workshop"),"Herbalism training and Alchemy gate");
        Pharmacy.Brew.Set(cold.Stats,100);
        check(Act(1).StartsWith("Preparing"),"portable craft begins");
        w.GameHours+=.1; school.EconomyTick(w);
        check(cold.ModTaskBar?.Progress is >0 and <1 && Count(2)==0,"craft work bar");
        school.Inputs(w,new[]{new StopCommand([id]){Tick=w.Tick}});
        check(Count(0)==leaves && Count(2)==0 && cold.ModTaskBar==null,"interrupt preserves ingredients");
        for(int i=1;i<=2;i++) {
            check(Act(i).StartsWith("Preparing") && Count(i+1)==0,"no instant craft "+i);
            w.GameHours+=6; school.EconomyTick(w);
            check(Count(i+1)>0,"recipe "+i);
        }
        check(Count(0)==leaves-3 && Count(1)==roots-1,"correct field costs");
        for(int i=3;i<=5;i++) {
            check(Act(i).Contains("workshop") && Count(i+1)==0,"no workshop bypass "+i);
            bag.Add(data.Items.Create(Path.MedicineId(i+1))!);
        }
        bool Use(int supply)=>school.UseCarried(new ItemUse(w,id,bag.All().First(i=>i.Record==Path.MedicineId(supply)),bag));
        int tonics=Count(2),salves=Count(3);
        check(Use(2) && Use(3) && Count(2)==tonics-1 && Count(3)==salves-1,"native right-click tonic and salve");
        int initialRisk=d.Risk;
        bag.Add(data.Items.Create(Path.MedicineId(13))!);
        check(Use(13) && d.Elixir && Count(13)==0 && d.Risk==Math.Max(0,initialRisk-8),"consume physical elixir");
        d.Elixir=false;
        int risk=d.Risk; Use(4);
        check(d.Qi==24 && d.Injury==0 && d.Clarity && d.Risk==Math.Max(0,risk-15),"medicine effects");
        check(!Act(11).StartsWith("Used") && Count(5)>0,"unarmed keeps poison");
        Act(9); w.GameHours+=.26; school.EconomyTick(w);
        check(d.Qi==14 && d.PoisonEnd>0,"temporary poison");
        Act(10); w.GameHours+=.3; school.EconomyTick(w);
        check(d.Qi==14 && d.PoisonEnd==0,"antidote");
        var combat=CombatDatabase.From(db);
        var maker=combat.Manufacturers.First(m=>m.Models.Any(x=>x.Level==50));
        var steel=combat.WeaponMaterial(maker.Models.First(x=>x.Level==50).ModelStringId)!;
        cold.Fighter=new Fighter(WeaponInstance.Create(.5f,combat.Weapon("476-gamedata.base")!,maker,steel,combat.Constants),[]);
        bag.Add(data.Items.Create(Path.MedicineId(5))!); w.GameHours+=3; school.EconomyTick(w); Act(11);
        using var save=new MemoryStream();
        d.WriteMedicine(new BinaryWriter(save)); save.Position=0;
        var saved=new Disciple();
        saved.ReadMedicine(new BinaryReader(save));
        check(saved.Coating!="" && saved.Clarity && saved.NextGather==d.NextGather,"medicine save");
        var foe=w.Characters.Spawn(default,new CharacterCold{Stats=new CharacterStats()},0);
        var target=new Disciple{Qi=30};
        var hit=new CombatHit{Attacker=id,Victim=foe,Intended=true,VictimWasAlive=true,Source=CombatHitSource.Melee};
        school.EconomyHit(w,hit,saved,target); school.EconomyHit(w,hit,saved,target);
        check(target.Qi==22 && saved.Coating=="","one poisoned hit");
        w.GameHours+=1.2; school.EconomyTick(w);
        check(target.PoisonEnd==0,"poison expired");
        foreach(int i in new[]{10,11,12,12}) bag.Add(data.Items.Create(Path.MedicineId(i))!);
        d.ClearAt=w.GameHours+8;
        check(Act(14).Contains("toxicity") && Count(10)==1,"toxicity preserves dose");
        w.GameHours+=9;
        check(Use(10) && Count(10)==0 && d.Qi==d.Capacity,"Still water pill");
        d.Opened=1; d.Severed=1; d.DantianDamage=3;
        check(Use(11) && Count(11)==1 && d.Severed==1,"cannot undo shatter");
        d.DantianDamage=0;
        check(Use(11) && Count(11)==0 && d.Severed==0,"physical channel pill");
        d.Nature=0;
        check(Use(12) && Use(12) && Count(12)==1 && d.Trait(2)==2,"one permanent improvement");
        check(Pharmacy.Block(12,100,d)!=null && Pharmacy.Failed(4,60,0) && !Pharmacy.Failed(4,75,0),"formula and success gates");
        d.Formula=true;
        var crop=Machine("murim-plot-leaf");
        var farm=new FarmState(3){Growth=1,HarvestProgress=1};
        var output=new OutputSlot(crop.Output!.Value);
        var plotMachine=new Machine{Site="test-plot",Data=crop,Farm=farm,Output=output};
        d.Field.Kind=FieldDuty.Herbs;
        float xp=Pharmacy.Herbs.Level(cold.Stats);
        void Harvest()=>HarmonyLib.AccessTools.Method(typeof(ProductionSystem),"HarvestStep")
            .Invoke(w.SystemOf<ProductionSystem>(),[w,id.Slot,plotMachine,100f,1f,1f]);
        Harvest();
        check(output.Count>0 && d.Field.Count==output.Count && Pharmacy.Herbs.Level(cold.Stats)>xp,
            "farm harvest credits actual output and Herbalism");
        int picked=d.Field.Count;
        xp=Pharmacy.Herbs.Level(cold.Stats);
        output.Count=output.Recipe.Capacity; farm.HarvestProgress=1;
        Harvest();
        check(d.Field.Count==picked && Pharmacy.Herbs.Level(cold.Stats)==xp,"full farm earns no credit");
        var beforeWork=d.CraftHours;
        var originalStanding=d.Standing;
        d.Standing=1;
        void NativeWork()=>HarmonyLib.AccessTools.Method(typeof(ProductionSystem),"WorkStep")
            .Invoke(w.SystemOf<ProductionSystem>(),[w,id.Slot,cold,plotMachine,1f,Array.Empty<int>()]);
        NativeWork();
        check(d.CraftHours==beforeWork,"full farm earns no time from animation");
        output.Count=0; farm.Status=FarmStatus.Harvest; farm.HarvestProgress=1;
        NativeWork();
        check(d.CraftHours>beforeWork,"actual harvest advances craft shift");
        d.Standing=originalStanding;
        d.Field.Kind=0; d.Field.Count=0;
        using var roundtrip=new MemoryStream();
        school.Write(roundtrip); roundtrip.Position=0; school.Read(roundtrip);
        var again=school.Trained(w,id)!;
        var fresh=new CharacterStats();
        again.RestoreTrades(fresh);
        check(again.Formula && again.Fortified && again.ClearAt==d.ClearAt && Pharmacy.Herbs.Level(fresh)>0,"trade save and restore");
        check(again.ClinicalStatus(w.GameHours)==d.ClinicalStatus(w.GameHours),"medicine profile restored");
        w.GameHours+=24;
        var patientBag=new Inventory();
        var medicStats=new CharacterStats();
        medicStats[StatsEnumerated.Medic]=50;
        var npc=w.Characters.Spawn(default,new CharacterCold{Stats=medicStats,Inventory=patientBag},0);
        var aid=new Meitou.Simulation.Factions.FactionDeeds(data.Relations);
        again.Injury=5;
        aid.FirstAid(w,npc.Slot,id.Slot,0);
        check(again.Injury==5,"no first aid credit without treatment");
        aid.FirstAid(w,npc.Slot,id.Slot,.1f);
        aid.FirstAid(w,npc.Slot,id.Slot,.1f);
        check(again.Injury==3,"NPC first aid eases internal injury once");
        var former=cold.Race;
        cold.Race=RaceData.From(db.Find("17946-stick_people.mod")!,db);
        w.GameHours+=5;
        bag.Add(data.Items.Create(Path.MedicineId(3))!);
        int spareSalves=Count(3);
        check(school.RecordFor(w,id)?.Cultivation[0]=="ARTIFICIAL DANTIAN" &&
            school.JournalFor(w,id)?.Artificial==true && again.HealthNotice(true).tip!.Contains("Robotics"),
            "Skeleton cultivation and repair advice use the loaded race");
        check(school.EconomyAction(w,id,again,7).Contains("Robotics") && Count(3)==spareSalves && spareSalves>0,"Skeleton keeps unusable salve");
        aid.FirstAid(w,npc.Slot,id.Slot,.1f);
        check(again.Injury==3,"Field Medic cannot mend a frame");
        medicStats[StatsEnumerated.Robotics]=50;
        aid.FirstAid(w,npc.Slot,id.Slot,.1f);
        check(again.Injury==1,"Robotics treatment restores circulation");
        cold.Race=former;
        check(school.RecordFor(w,id)?.Cultivation[0]=="CULTIVATION" && school.JournalFor(w,id)?.Artificial==false,
            "flesh and blood cultivation display unchanged");
        var patient=new Disciple{Rank=2,Injury=14};
        foreach(int i in new[]{14,15,16}) check(patientBag.Add(data.Items.Create(Path.MedicineId(i))!),"clinical supplies "+i);
        bool Has(int i)=>patientBag.All().Any(x=>x.Record==Path.MedicineId(i));
        school.SelfCare(w,npc,patient);
        check(!Has(15) && Has(14) && patient.Injury==4,"loaded medic spends own lotus balm");
        school.SelfCare(w,npc,patient);
        check(!Has(14) && patient.ClearAt==w.GameHours+4,"NPC uses the same dose budget as player");
        check(!Has(14) && patient.Qi==18 && patient.Injury==0,"mixed dose uses both effects");
        patient.ClearAt=w.GameHours+8; patient.PoisonEnd=w.GameHours+1;
        school.SelfCare(w,npc,patient);
        check(!Has(16) && patient.ClearAt==w.GameHours+2 && patient.PoisonEnd==0,"detox bypasses safety gate");
    }
}
