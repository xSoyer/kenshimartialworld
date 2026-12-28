using System;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using HarmonyLib;
using Meitou.Data;
using Meitou.Data.World;
using Meitou.Game.Ui;
using Meitou.Simulation.Perception;
using Meitou.Simulation.Factions;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Data.Gameplay.Combat;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
namespace FourGates;

static class HallTests
{
    sealed class Room : ISightSource {
        public InteriorVolume? RoomOf(TownBuilding b)=>new(b.Key,new Vector2[]{new(-20,-20),new(20,-20),new(20,20),new(-20,20)},-10,60);
        InteriorVolume? ISightSource.Room(TownBuilding b)=>RoomOf(b);
        public IReadOnlyList<WorldLight> Lights(TownBuilding b)=>Array.Empty<WorldLight>();
    }
    public static void Run(GameDatabase db,Action<bool,string> check,bool unattended=false) {
        if(!unattended) {
            var mods=new[]{"Kenshi Martial World"}.Select(n=>new Meitou.Content.ModInfo(n,System.IO.Path.GetFullPath($"mod/{n}/{n}.mod"),Meitou.Content.ModSource.Local)).ToArray();
            var host=Meitou.Modding.ModHost.Prepare(mods,null,ClientVersion.Read());
            host.EditData(db,new HashSet<string>{"Kenshi Martial World"});
        }
        var s=Order.All[0];
        var fs=new[]{new FactionData{Id="player",Name="Four Gates"},new FactionData{Id=s.Id,Name=s.Name},
            new FactionData{Id=Order.All[1].Id,Name=Order.All[1].Name},new FactionData{Id="wanderers",Name="Wanderers"}};
        var home=new TownBuilding("hall","", "Sect Hall",Vector3.Zero,0,false,false,Array.Empty<HomeSpot>()){
            RuntimeKey="hall",ResidentsTemplate=s.Chapter,
            LayoutBuildings=Path.Stations.Keys.Concat(new[]{"murim-hall-scribe","murim-hall-tailor",Workshop.Cushion,Workshop.Cushion,Workshop.ElderSeat,Workshop.LeaderSeat}).Select((key,index)=>new TownLayoutBuilding("hall/"+index,key,false,Vector3.Zero,Quaternion.Identity)).ToArray()};
        var town=new TownData{Id=s.Seat.town,Name="Heft",Type=TownType.Town,IsPublic=true};
        var data=new PopulationData{Db=db,Factions=fs,PlayerFaction=0,Relations=FactionRelations.Build(fs),
            Sites=new[]{new TownSite(0,town,Vector3.Zero,default){Buildings=[home]}},SiteFactions=new[]{1}};
        var path=new Path();
        var beds=new BedSystem(data);
        using var pop=new PopulationSystem(data);
        using var w=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),new ITickSystem[]{path,pop,beds,new Meitou.Simulation.Production.ProductionSystem(data)});
        check(Path.InternalHost(data,2,w.Seed,out int venue)==s && venue==0 && Path.InternalHost(data,1,w.Seed,out _)==null,"internal competitions rotate through occupied seats");
        check(Path.MayCompete(w,new Disciple{Standing=1,SectId=s.Id},s) && !Path.MayCompete(w,new Disciple{Standing=1,SectId=s.Id,CensureUntil=w.GameHours+2},s) && !Path.MayCompete(w,new Disciple(),s),"competition requires good standing");
        CharacterId Make(string name,int faction=0) {
            var c=new CharacterCold{Name=name,IsPlayer=faction==0,Faction=faction,Stats=new CharacterStats(),Inventory=new Inventory()};
            c.Stats[StatsEnumerated.MeleeAttack]=faction==0?25:80;
            return w.Characters.Spawn(new CharacterHot{Health=100},c,0);
        }
        var jin=Make("Jin");var wei=Make("Wei");var chen=Make("Chen");var bo=Make("Bo");var elder=Make("Sun",1);
        foreach(int finish in new[]{1,2,3}) {
            var athlete=new Disciple{SectId=s.Id,Standing=1,Event=2,Round=finish==3?1:2};
            Path.SettleRound(w,elder,athlete,finish==1);
            int expectedMerit=(4-finish)*4;
            check(athlete.Deeds==expectedMerit && athlete.TermMerit==expectedMerit,"sect podium merit "+finish);
            Path.SettleRound(w,elder,athlete,true);
            check(athlete.Deeds==expectedMerit,"no repeat podium award");
        }
        var npc=w.Characters.Cold(elder.Slot)!;
        check(Path.BenchBusy(w,"townwork:hall/0",Vector3.Zero),"player approach takes priority without reserving the bench");
        check(!SectDress.Dress(data,npc,Path.InitialRank(npc),true),"uninitiated sect fighter keeps kit");
        npc.Stats![StatsEnumerated.Toughness]=80;
        npc.RecordId=s.Senior;
        check(SectDress.Dress(data,npc,Path.InitialRank(npc),true) && npc.Inventory!.Items.Single(x=>x.Section=="armour").Record==s.Robe(5),"elder robe");
        check(npc.Inventory!.Items.Any(x=>x.Section=="legs" && x.Record==s.Trousers && x.ColourId==s.Dye(5)),"elder trousers");
        CharacterCold Armoured(int faction=3) {
            var c=new CharacterCold{Faction=faction,Stats=new CharacterStats(),Inventory=new Inventory()};
            c.Stats[StatsEnumerated.Toughness]=40;
            c.Stats[StatsEnumerated.MeleeAttack]=40;
            foreach(string number in new[]{"2122","2150","549","2145","2210"}) {
                var piece=data.Items.Create(number+"-gamedata.base")!;
                check(InventoryCommands.TryEquip(c.Inventory,piece,c),"equip "+piece.Name+" "+piece.EquipmentSection);
            }
            return c;
        }
        var wanderer=Armoured();
        check(!SectDress.Dress(data,wanderer,0,true) && wanderer.Inventory!.Items.Count==5,"uninitiated independent");
        check(SectDress.Dress(data,wanderer,Path.InitialRank(wanderer),true),"clothe independent");
        var kit=wanderer.Inventory!.Items;
        check(kit.Count==5 && kit.All(x=>x.Uniform=="" && db.Find(x.Record)!.GetInt("class")==0) &&
            kit.Any(x=>x.Record=="2189-gamedata.base"),"independent cloth kit "+string.Join(",",kit.Select(x=>x.Name)));
        var boxer=Armoured();
        boxer.Stats![StatsEnumerated.MartialArts]=60;
        check(SectDress.Dress(data,boxer,1,true) && boxer.Inventory!.Items.Any(x=>x.Record=="564-gamedata.base") &&
            boxer.Inventory.Items.Any(x=>x.Record=="2193-gamedata.base"),"unarmed gi");
        var disciple=Armoured(1); disciple.RecordId=s.Peer;
        check(SectDress.Dress(data,disciple,1,true) && disciple.Inventory!.Items.All(x=>db.Find(x.Record)!.GetInt("class")==0) &&
            disciple.Inventory.Items.Any(x=>x.Record==s.Robe(2) && x.ColourId==s.Dye(2)),"disciple cloth");
        var saved=Armoured();
        var originals=saved.Inventory!.Items.ToArray();
        check(SectDress.Dress(data,saved,2) && originals.All(x=>saved.Inventory.All().Contains(x)) &&
            originals.Any(x=>x.Section=="main"),"saved armour kept");
        int after=saved.Inventory.Items.Count;
        check(!SectDress.Dress(data,saved,2) && saved.Inventory.Items.Count==after,"repeat load");
        var full=Armoured();
        var tight=new Inventory(1,1);
        tight.Items.AddRange(full.Inventory!.Items);
        var blocked=new CharacterCold{Inventory=tight,Stats=full.Stats,Faction=3};
        check(!SectDress.Dress(data,blocked,2) && tight.Items.Count==5,"no room preserves armour");
        blocked.IsPlayer=true;
        check(!SectDress.Dress(data,blocked,2,true),"player keeps own equipment");
        var f=new List<Fixture>();
        Fixture Add(string id,string record,FixtureKind kind=FixtureKind.Training){
            var x=new Fixture{Building="hall",Id=id,Kind=kind,Owner=1,RecordId=record}; f.Add(x); return x;
        }
        var basic=Add("hall@dummy0","898-gamedata.base");
        var advanced=Add("hall@dummy1","1893-gamedata.base");
        var core=Add("hall@dummy2","1896-gamedata.base");
        var bed=Add("bed","",FixtureKind.Bed);
        var bath=Add("hall@bed1","murim-bath",FixtureKind.Bed);
        var chest=Add("safe","",FixtureKind.Container);
        AccessTools.Method(typeof(FixtureRegistry),"IndexBuilding").Invoke(w.Fixtures,new object[]{"hall",f});
        var owner=AccessTools.Method(typeof(DialogueSystem),"TrainingDummyOwner");
        int Reaction(CharacterId id,Fixture item) {
            w.Characters.Cold(id.Slot)!.OperateSite=item.Id;
            var result=(int)owner.Invoke(null,new object[]{w,id.Slot})!;
            w.Characters.Cold(id.Slot)!.OperateSite=null;
            return result;
        }
        string Send(Move move,string? target=null){
            path.Inputs(w,new[]{new Intent(jin,move,0){Tick=w.Tick,ExamId=target}});
            return ((JournalView)path.Publish(w)!).Feedback;
        }
        path.Seed(w,jin,new Disciple{Rank=1});
        path.Seed(w,wei,new Disciple{Standing=2,SectId=s.Id});
        path.Seed(w,chen,new Disciple{Standing=3,SectId=Order.All[1].Id});
        npc.RecordId=""; npc.Stats![StatsEnumerated.MeleeAttack]=20;
        check(Send(Move.Join).Contains("senior") && path.Trained(w,jin)!.Standing==0,"junior cannot recruit");
        npc.RecordId=s.Registrar;
        var applicant=path.Trained(w,jin)!;
        applicant.Rank=0;
        Send(Move.Join);
        check(applicant.ApplicantSect==s.Id && applicant.Standing==0 && !applicant.Passed(s),"applicant exam");
        applicant.ExamBreath(); applicant.ExamBreath(); applicant.ExamBreath(); applicant.ExamSpar();
        check(applicant.Passed(s),"practical exam passed");
        Send(Move.WithdrawExam);
        check(applicant.ApplicantSect=="","exam withdrawal");
        string Ask(int page=0) {
            path.Inputs(w,new[]{Path.Speech(jin,elder,page,w.Tick)});
            return ((JournalView)path.Publish(w)!).Feedback;
        }
        var otherSchool=Order.All[1];
        applicant.Entrance(otherSchool);
        applicant.ExamBreath(); applicant.ExamContact();
        string blockedExam=Ask();
        check(blockedExam.Contains(otherSchool.Name) && blockedExam.Contains("Meditation 1/") &&
            blockedExam.Contains("practical 1/3") && blockedExam.Contains("Withdraw"),"conflicting registrar names active exam and progress");
        w.RunTicks(2);
        var examUI=new UiHost();
        using(var registration=examUI.Register(new Journal(new Controls(null!),_=>{},""))) {
            var talkExam=new Meitou.Simulation.Dialogue.ConversationView(elder,jin,elder,"Sun","Jin","",[],[],0);
            Intent? command=null;
            string Choose(string starts) {
                var snapshot=new WorldSnapshot(w.Tick,[]){Extras=[(JournalView)path.Publish(w)!]};
                var options=examUI.DialogueReplies(new UiDialogueContext(talkExam,snapshot,()=>w.Tick,c=>command=c as Intent));
                check(options.Any(o=>o.Text.Contains(otherSchool.Name) && o.Text.Contains("practical 1/3")),"progress visible in native replies "+string.Join("/",options.Select(o=>o.Text)));
                options.Single(o=>o.Text.StartsWith(starts)).Press();
                check(command?.Speaker==elder && command.ExamId==otherSchool.Id,"reply bound to exam and registrar");
                path.Inputs(w,[command!]);
                return ((JournalView)path.Publish(w)!).Feedback;
            }
            check(Choose(otherSchool.Name).Contains("examination spar"),"review combat alternative");
            check(Choose("Withdraw").Contains("confirm") && applicant.BreathTest==1 && applicant.SkillTest==1,"request preserves progress");
            check(path.Speak(w,jin,applicant,Path.Speech(jin,elder,Path.ConfirmWithdrawal,w.Tick,examId:s.Id)).Contains("changed"),"wrong application protected");
            applicant.WithdrawUntil=w.Tick;
            check(path.Speak(w,jin,applicant,Path.Speech(jin,elder,Path.ConfirmWithdrawal,w.Tick,examId:otherSchool.Id)).Contains("first"),"expired withdrawal protected");
            Choose("Withdraw");
            check(Choose("Confirm withdrawal").Contains("withdrawn") && applicant.ApplicantSect=="" &&
                applicant.BreathTest==0 && applicant.SkillTest==0,"confirmed cross-sect withdrawal through registrar");
        }
        Ask();
        check(applicant.ApplicantSect==s.Id && !applicant.Passed(s),"targeted registrar opens novice exam");
        for(int i=0;i<3;i++) applicant.Meditate(false,false);
        for(int i=0;i<3;i++) Contact(elder);
        check(applicant.Passed(s) && applicant.Rank==0,"novice qualifies through breath and intended contacts");
        check(Ask().Contains(s.Name) && path.Trained(w,jin)!.Standing==0,"review terms before joining");
        var originalPack=w.Characters.Cold(jin.Slot)!.Inventory!;
        w.Characters.Cold(jin.Slot)!.Inventory=new Inventory(1,1);
        string admission=Ask();
        check(applicant.Due(s.Signature)==1,"no page lost on full pack "+admission);
        w.Characters.Cold(jin.Slot)!.Inventory=originalPack;
        check(Path.KitDue(applicant),"registrar offers a deferred kit");
        Ask(Path.ClaimKit);
        check(applicant.Due(s.Signature)==0 && !Path.KitDue(applicant),"registrar retries missing page and closes offer");
        Ask(Path.ClaimKit);
        Send(Move.Collect);
        check(originalPack.All().Where(x=>Folios.Read(x)==(s.Signature,1)).Sum(x=>x.Quantity)==1,"repeated collection cannot duplicate first page");
        npc.Stats![StatsEnumerated.MeleeAttack]=80;
        var d=path.Trained(w,jin)!;
        var bag=w.Characters.Cold(jin.Slot)!.Inventory!;
        check(d.Standing==1 && d.SectId==s.Id && bag.All().Any(i=>i.Record==s.Token) && bag.All().Any(i=>i.Record==s.Robe(1)),"induction "+admission);
        var firstPair=bag.All().Single(x=>x.Record==s.Trousers);
        check(firstPair.Section=="legs" && firstPair.Uniform=="","empty legs equipped without disguise");
        bag.Items.Remove(firstPair);
        Send(Move.Collect);
        check(!bag.All().Any(x=>x.Record==s.Trousers),"lost trousers cannot be farmed");
        d.Issued&=~Disciple.PantsIssued; // prior save has only robe and seal
        var personalPants=data.Items.Create("51746-Dialogue.mod")!;
        personalPants.Section="legs";bag.Items.Add(personalPants);
        check(Send(Move.Collect).Contains("Make space") && (d.Issued&Disciple.PantsIssued)==0,"blocked trousers remain claimable");
        bag.Items.Single(x=>x.Record==s.Robe(1)).Section="armour";
        Send(Move.Collect);
        check(personalPants.Section=="legs" && bag.All().Single(i=>i.Record==s.Trousers).Section!="legs","existing disciple keeps personal trousers");
        bag.Items.Remove(personalPants);
        bag.Items.Single(i=>i.Record==s.Trousers).Section="legs";
        bag.Items.Single(i=>i.Record==s.Robe(1)).Section="main";
        path.Recognize(w,jin);
        check(d.Lineage==s.Signature && Folios.Has(bag,s.Signature,1) && d.Knowledge==0 && d.Learned==0,"only page one on admission");
        check(!d.CanLearn(s.Signature) && d.ApplicantSect=="","Uninitiated receives a physical page without a knowledge slot");
        var noviceView=path.JournalFor(w,jin)!;
        var issuedPage=bag.All().First(x=>Folios.Read(x)==(s.Signature,1));
        var manualTip=new UiItemTooltipContext(issuedPage.Record,issuedPage.Name,"",1,0,0){Tags=issuedPage.Tags};
        check(Fieldwork.Tooltip(manualTip,noviceView).Any(x=>x.Label=="Requires" && x.Value=="Third-rate" && x.Style!=null) &&
            Fieldwork.Tooltip(new UiItemTooltipContext(Manuals.Record(0,1),"","",1,0,0),noviceView).Any(x=>x.Value=="Third-rate"),
            "both manual types explain the first realm before use");
        for(int i=0;i<3;i++) Contact(elder);
        for(int i=0;i<30 && d.Need!="";i++) d.Meditate(false,false);
        Send(Move.Breakthrough);
        check(d.Rank==1 && d.CanLearn(s.Signature),"first breakthrough permits sect art");
        check(Fieldwork.Tooltip(manualTip,path.JournalFor(w,jin)).Any(x=>x.Value=="Study for 1 hour"),"study prompt after breakthrough");
        void Study(int page) {
            var item=bag.All().Single(i=>Folios.Read(i)==(s.Signature,page));
            check(path.UseCarried(new ItemUse(w,jin,item,bag)),"study issued page "+page);
            w.GameHours+=1.1; path.SlowWorld(w);
            check(d.Progress(s.Signature).pages==page && d.Knowledge==1,"page upgrade in one slot "+page);
        }
        Study(1);
        check(Reaction(jin,basic)==-1 && Reaction(wei,basic)==-1 && Reaction(chen,basic)==1 && Reaction(bo,basic)==1,"four squadmates");
        var source=new RealmSource();
        RealmBook Hud()=>(RealmBook)source.Publish(w)!;
        w.Player.Selection.Add(jin);
        w.Player.Inspected=elder;
        var initial=Hud();
        check(initial.Role(jin).Office=="Outer Disciple" && initial.Role(jin).School==s.Name,"individual sect in player HUD");
        check(initial.Role(elder).Office=="Registrar" && initial.Role(bo).Office==null,"inspected registrar and no rank bleed");
        path.Seed(w,elder,new Disciple{Rank=3});
        check(Hud().Role(elder).Office=="Elder / Registrar","NPC chapter office and rank");
        npc.RecordId="";
        foreach(int skill in new[]{20,30,45,60,75,100}) {
            npc.Stats![StatsEnumerated.MeleeAttack]=skill;
            check(Hud().Role(elder).Office=="Outer Disciple","skill alone never grants office "+skill);
        }
        npc.FactionImportance=100;
        check(Hud().Role(elder).Office=="Outer Disciple","importance alone does not confer office");
        foreach(var role in new[]{FundamentalType.Civilian,FundamentalType.Trader,FundamentalType.Diplomat}) {
            npc.NpcClass=role;
            check(SectDress.Grade(s,npc)==0 && Hud().Role(elder).Office==null,"ordinary resident "+role);
        }
        npc.NpcClass=FundamentalType.Military;
        foreach(var (record,grade) in new[]{(s.Junior,1),(s.Peer,2),(s.Dispatch,3),(s.Tutor,4),(s.Senior,5)}) {
            npc.RecordId=record;check(SectDress.Grade(s,npc)==grade,"native post "+record);
        }
        npc.FactionImportance=1;
        npc.RecordId="59030-Dialogue.mod";
        check(SectDress.Grade(Order.All[6],npc)==6 && SectDress.Grade(s,npc)==1,"named leader requires correct faction");
        npc.RecordId=s.Registrar;
        npc.Stats![StatsEnumerated.MeleeAttack]=80;
        w.Player.Inspected=CharacterId.None;
        check(Hud().Role(elder).Office==null && Hud().Role(jin).Office=="Outer Disciple","return to selected fighter in slot zero");
        w.Fixtures.SetPublic("hall",false);
        w.Sight.Add(new Room(),home);
        w.Player.Faction=0;
        w.RunTick();
        // A fixture provides the room to the sight map in this mesh-free test.
        foreach(var who in new[]{jin,wei,chen,bo,elder}) w.Characters.Cold(who.Slot)!.InWhat=bed.Id;
        w.Sight.Update(w);
        foreach(var who in new[]{jin,wei,chen,bo,elder}) w.Characters.Cold(who.Slot)!.InWhat=null;
        w.Squads.Add(new Squad{Id=42,TemplateId="test",Faction=1,HomeBuilding=home});
        npc.SquadId=42;
        var talk=new DialogueSystem(data);
        var homeCheck=AccessTools.Method(typeof(World).Assembly.GetType("Meitou.Simulation.Perception.SightCrimes"),"HomeIntruder");
        bool Intrudes(CharacterId target)=>(bool)homeCheck.Invoke(null,new object[]{w,talk,elder.Slot,npc,target.Slot,w.Characters.Cold(target.Slot)!})!;
        check(w.Sight.BuildingOf(jin.Slot)=="hall" && !Intrudes(jin) && !Intrudes(wei) && Intrudes(chen) && Intrudes(bo),$"private hall resident reaction {w.Sight.BuildingOf(jin.Slot)} {Intrudes(jin)} {Intrudes(wei)} {Intrudes(chen)} {Intrudes(bo)} player {w.Player.Faction} public {w.Fixtures.IsPublic("hall")}");
        var rations=new[]{"Dried Meat","Rice Bowl","Meatwrap","Dustwich","Gohan","Ration Pack","Ration Pack"};
        for(int i=0;i<rations.Length;i++) {
            var member=new Disciple{Standing=Math.Min(i+1,3),Personal=i==3,NpcOffice=i>=4?i:0};
            check(data.Items.Create(member.MealRecord)?.Name==rations[i],"meal grade "+i);
        }
        var diner=path.Trained(w,wei)!;
        var pack=w.Characters.Cold(wei.Slot)!.Inventory!;
        path.HallMeal(w,chen,path.Trained(w,chen)!);
        check(path.Trained(w,chen)!.MealDay==-1,"wrong hall refuses meal");
        diner.CensureUntil=w.GameHours+1;
        path.HallMeal(w,wei,diner);
        check(diner.MealDay==-1,"suspended member cannot draw rations");
        diner.CensureUntil=0;
        w.Characters.Cold(wei.Slot)!.Inventory=new Inventory(1,1);
        path.HallMeal(w,wei,diner);
        check(diner.MealDay==-1,"no room retains meal");
        w.Characters.Cold(wei.Slot)!.Inventory=pack;
        path.HallMeal(w,wei,diner);
        check(pack.All().Any(x=>x.Name=="Rice Bowl"),"inner meal");
        int count=pack.All().Count();
        diner.Standing=3;
        path.HallMeal(w,wei,diner);
        check(pack.All().Count()==count && diner.MealDay==(int)(w.GameHours/24),"promotion grants no second meal");
        diner.Standing=2;
        double previousTime=w.GameHours;
        w.GameHours+=72;
        path.HallMeal(w,wei,diner);
        check(diner.MealDay==(int)(w.GameHours/24) && pack.All().Count()==count+1,"one meal after three days away");
        w.GameHours=previousTime;
        diner.MealDay=(int)(previousTime/24);
        check(((JournalView)path.Publish(w)!).Hall.Contains("Authorized"),"hall status");
        check(path.ChapterRoom(w,jin,d)==home && path.ChapterRoom(w,chen,path.Trained(w,chen)!)==null,"chapter-only medicine stations");
        {
            var senior=path.Trained(w,elder)!;
            foreach(var (who,member) in new[]{(jin,d),(elder,senior)}) {
                var seatPrior=(member.Standing,member.SectId,member.NpcOffice,member.CensureUntil);

                member.Standing=3;
                member.SectId=s.Id;
                member.CensureUntil=0;
                int[] Seats()=>path.HallSeats(w,who,member).Select(x=>x.Bonus).Order().ToArray();
                foreach(int office in new[]{5,7,6,4,0}) {
                    member.NpcOffice=office;
                    check(Seats().SequenceEqual(office switch {5 or 7=>new[]{15,15,35},6=>new[]{15,15,50},_=>new[]{15,15}}),
                        "hall seats "+who+" office "+office);
                }
                member.NpcOffice=6;
                member.CensureUntil=w.GameHours+1;
                check(Seats().Length==0,"suspension closes seats "+who);
                member.CensureUntil=0;
                member.SectId=Order.All[1].Id;
                check(Seats().Length==0,"visiting leader cannot claim a seat "+who);
                (member.Standing,member.SectId,member.NpcOffice,member.CensureUntil)=seatPrior;
            }
        }
        {
            var originalBag=w.Characters.Cold(jin.Slot)!.Inventory;
            var previous=(d.Standing,d.NpcOffice,d.Deeds,d.CensureUntil,npc.InCombat);
            npc.InCombat=true;
            d.Deeds=96;
            d.Standing=1;
            var libraryBag=w.Characters.Cold(jin.Slot)!.Inventory=new Inventory();
            string Buy(int slot,int page,int quote) {
                path.Inputs(w,new[]{new Intent(jin,Move.Library,0){Tick=w.Tick,Destination=slot,Page=page,MeritQuote=quote}});
                return ((JournalView)path.Publish(w)!).Feedback;
            }
            var priorLearned=d.Learned; var caps=d.CommonCaps;
            d.Learned=0;d.CommonCaps=0;
            check(!Buy(3,2,50).StartsWith("Issued") && d.Deeds==96,"Outer cannot withdraw page two");
            int earnedBeforeBook=d.Contribution;
            check(Buy(3,1,25).StartsWith("Issued") && d.Deeds==71 && d.Contribution==earnedBeforeBook,"Outer can buy first page");
            libraryBag.Items.Clear();
            d.Standing=3; d.NpcOffice=4;
            d.CensureUntil=w.GameHours+1;
            check(Buy(3,1,25).Contains("suspended") && d.Deeds==71,"suspension closes library");
            d.CensureUntil=0;
            check(!Send(Move.Library).StartsWith("Issued") && d.Deeds==71,"no automatic purchase");
            check(!Buy(3,4,200).StartsWith("Issued") && d.Deeds==71,"no higher edition");
            check(!Buy(3,3,100).StartsWith("Issued") && d.Deeds==71,"insufficient merit");
            check(!Buy(3,2,25).StartsWith("Issued") && d.Deeds==71,"stale price rejected");
            check(Buy(3,2,50).StartsWith("Issued") && d.Deeds==21 && libraryBag.All().Single().Record==Manuals.Record(3,2),"lower page without registrar sight");
            check(Buy(3,2,50).Contains("pack") && d.Deeds==21,"repeat blocked");
            d.LearnCommon(3,2);
            libraryBag.Items.Clear();
            check(Buy(3,1,25).Contains("learned") && d.Deeds==21,"lower known volume blocked");
            d.Deeds=50;
            check(Buy(3,3,50).StartsWith("Issued") && d.Deeds==0,"credit learned edition");
            d.LearnCommon(3,3);
            d.Personal=true; d.Deeds=102;
            check(Buy(3,4,100).StartsWith("Issued") && d.Deeds==2,"Still Water IV costs 100 with III");
            d.Personal=false;
            libraryBag.Items.Clear();
            d.Learned=priorLearned; d.CommonCaps=caps;
            (d.Standing,d.NpcOffice,d.Deeds,d.CensureUntil,npc.InCombat)=previous;
            w.Characters.Cold(jin.Slot)!.Inventory=originalBag;
        }
        ScribeTests.Hall(w,path,jin,d,chen,data,check);
        var character=new CharacterSnapshot(jin,new Meitou.Data.Characters.CharacterAppearance{Race=db.OfType(Meitou.Data.Fcs.FcsRecordType.Race).First()},default,0,[]);
        path.EnsureHallMachines(w,jin,d);
        var medicineView=new WorldSnapshot(w.Tick,[character]){Extras=[(JournalView)path.Publish(w)!]};
        var journal=new Journal(new Controls(null!),_=>{},"");
        Intent? batch=null;
        var portrait=new UiMenuTargetContext(new UiMenuTarget(UiMenuTargetKind.Character,"Self",default){Character=character},[jin],default,()=>false,()=>w.Tick,c=>batch=c as Intent);
        check(!Fieldwork.Rows(portrait,journal,medicineView).Any(),"no portrait recipes in a sect workshop");
        var selectedBench=new UiSelectedBuilding("hall/0","murim-hall-nursery","townwork:hall/0","Herb Nursery",false);
        var panel=new UiBuildingContext(selectedBench,medicineView,()=>w.Tick,c=>batch=c as Intent);
        var memberView=medicineView.MurimJournal()!.Audience!;
        const string nurseryKey="townwork:hall/0";
        check(Fieldwork.Facilities(panel,jin).Single().Name=="Authorized","native facility authorization row");
        {
            var standingBefore=(d.Standing,d.CensureUntil);
            d.Standing=1;
            check(path.JournalFor(w,jin)!.Audience!.Facilities[core.Id].Name=="Core required","dummy rank explained");
            d.CensureUntil=w.GameHours+1;
            check(path.JournalFor(w,jin)!.Audience!.Facilities["hall/0"].Name=="Suspended","suspended workshop explains restriction");
            d.Standing=0;
            check(path.JournalFor(w,jin)!.Audience!.Facilities["hall/0"].Name=="Members only","outsider workshop explains restriction");
            (d.Standing,d.CensureUntil)=standingBefore;
        }
        check(Fieldwork.Building(panel,journal,jin).Select(a=>a.Caption).SequenceEqual(["Queue...","Assign job"]) &&
              !Fieldwork.Building(panel,journal,chen).Any(),"only the selected disciple sees the native nursery queue");
        var rootRecipe=memberView.HallOptions[nurseryKey].Single(o=>o.Product?.Record==Path.MedicineId(1) || o.Key==Path.MedicineId(1));
        batch=HallCraft.Order(memberView,nurseryKey,new Meitou.Simulation.Production.QueueCraft(nurseryKey,rootRecipe.Key){Tick=w.Tick});
        check(batch is {Action:Move.HallBatch,Page:1,Bench:"hall/0",Trim:1} && batch.Who==jin,"selected nursery dispatches a native recipe for its worker");
        check(HallCraft.Order(memberView,nurseryKey,new Meitou.Simulation.Production.QueueCraft(nurseryKey,"bad"){Tick=w.Tick})==null,
              "foreign recipes do not route to the hall");
        int Count(int product)=>bag.All().Where(x=>x.Record==Path.MedicineId(product)).Sum(x=>x.Quantity);
        var savedPack=bag;
        w.Characters.Cold(jin.Slot)!.Inventory=bag=new Inventory();
        foreach(int i in new[]{1,2,4}) {
            var (a,n,b,m)=Path.Ingredients(i);
            if(n>0) bag.Add(data.Items.Create(Path.MedicineId(a),n)!);
            if(m>0) bag.Add(data.Items.Create(Path.MedicineId(b),m)!);
            string key="hall/"+(i==1?0:i==2?1:2);
            if(i==4) {
                check(path.OrderStation(w,jin,d,i,key).Contains("Alchemy 60"),"hall requires skill");
                Pharmacy.Brew.Set(w.Characters.Cold(jin.Slot)!.Stats!,80);
            }
            check(path.OrderStation(w,jin,d,i,key).StartsWith("Queued"),"member queues station "+i);
            var machine=w.Machines.Find("townwork:"+key)!;
            check(Path.BenchBusy(w,machine.Site,new Vector3(10000,0,10000)),"queued player work takes priority even before arrival "+i);
            check(machine.Craft?.Queue.Count==1 && machine.Craft.Queue[0].Option.Item==Path.MedicineId(i) &&
                path.CanOperateHall(w,jin,machine) && !path.CanOperateHall(w,chen,machine),"real station and individual permission "+i);
        }
        var tonicBench=w.Machines.Find("townwork:hall/1")!;
        var codec=new Multiplayer.Codec();
        using(var stream=new System.IO.MemoryStream()) {
            var view=(JournalView)path.Publish(w)!;
            codec.Write(new System.IO.BinaryWriter(stream),new(new(){[0]=new(view,null,default,default,[])},new(),null,[]));
            stream.Position=0;
            var received=codec.Read(new System.IO.BinaryReader(stream)).Views[0].Journal!.Audience!;
            foreach(var bench in new[]{"0","1","2"}) {
                string site="townwork:hall/"+bench;
                check(received.HallMachines.TryGetValue(site,out var published) && published.Craft!=null,
                    "multiplayer station with native queue "+site);
                var recipes=received.HallOptions[site];
                check(recipes.Length==Path.Stations[published!.Record].Length && recipes.All(r=>r.Inputs.Count>0 && r.Listed),
                    "all native recipes and costs "+site+" got "+recipes.Length);
            }
        }
        bag.Add(data.Items.Create(Path.MedicineId(0),4)!);
        int carried=Count(0);
        var put=AccessTools.Method(typeof(Meitou.Simulation.Production.ProductionSystem),"PutCarried");
        put.Invoke(null,[bag,tonicBench,null]);
        put.Invoke(null,[bag,tonicBench,null]);
        check(Count(0)==carried-2 && tonicBench.Inputs.Sum(x=>x.Count)==2,"a communal bench takes only one recipe");
        check(path.OrderStation(w,jin,d,3,"hall/1").StartsWith("Queued") &&
              w.Machines.Find("townwork:hall/1")!.Craft!.Queue.Count==2,"two batches in the town machine queue");
        check(path.OrderStation(w,jin,d,0,"hall/1").StartsWith("Resuming") && tonicBench.Craft!.Queue.Count==2,"resume supplied tonic without duplicating order");
        var state=tonicBench.Craft!;
        Intent Edit(int action,int row,int to=-1)=>new(jin,Move.HallBatch,Gate.None) {
            Tick=w.Tick,Page=action,Bench="hall/1",Destination=row,Cloth=to,Nature=(ulong)Path.HallRevision(state)};
        string Apply(Intent cmd)=>path.OrderStation(w,cmd.Who,path.Trained(w,cmd.Who)!,cmd.Page,cmd.Bench,cmd);
        Apply(Edit(100,1) with {Who=chen});
        check(state.Queue.Count==2,"nonmember cannot cancel a squadmate's batches");
        w.SystemOf<Meitou.Simulation.Production.ProductionSystem>()!.Inputs(w,
            [new Meitou.Simulation.Production.CancelCraft(tonicBench.Site,1){Tick=w.Tick}]);
        check(state.Queue.Count==2,"raw faction command cannot bypass individual hall permission");
        var oldCancel=Edit(100,1);
        Apply(Edit(102,1));
        check(state.Repeat && Apply(oldCancel).Contains("changed") && state.Queue.Count==2,"stale edit rejected");
        Apply(Edit(102,0));
        var firstJob=state.Queue[0];
        Apply(Edit(101,1,0));
        check(!state.Repeat && state.Queue[1]==firstJob,"native reorder keeps existing work");
        Apply(Edit(100,0));
        check(state.Queue.Count==1 && state.Queue[0]==firstJob,"cancel targets correct batch");
        using(var checkpoint=new System.IO.MemoryStream()){
            state.Queue[0].Progress=.25f;
            state.Repeat=true;
            path.Write(checkpoint);
            checkpoint.Position=0;
            var reloaded=new Path();
            reloaded.Read(checkpoint);
            state.Queue.Clear(); state.Repeat=false;
            foreach(var slot in tonicBench.Inputs)slot.Count=0;
            reloaded.RestoreBenches(w);
            reloaded.RestoreBenches(w);
            check(state.Queue.Count==1 && state.Queue[0].Progress==.25f && state.Repeat &&
                tonicBench.Inputs.Sum(s=>s.Count)==2,"hall reload restores one copy of queue, work and inputs");
            state.Repeat=false;state.Queue[0].Progress=0;
        }
        if(unattended) {
            var worker=w.Characters.Cold(jin.Slot)!;
            worker.SquadId=10;
            worker.Race=RaceData.From(db.OfType(Meitou.Data.Fcs.FcsRecordType.Race).First(r=>r.Name=="Greenlander"),db);
            worker.Medical=MedicalState.Create(worker.Race,25);
            worker.Jobs.Clear();
            worker.Orders&=~Meitou.Simulation.Player.CharacterOrders.Jobs;
            int peer=NetCommandTests.SharedSeat(w,jin);
            var toggle=Edit(102,1);
            path.Inputs(w,[NetCommandTests.Receive(w,0,toggle),NetCommandTests.Receive(w,peer,Edit(100,0))]);
            check(state.Repeat && state.Queue.Count==1,"concurrent stale remote cancellation preserves repeat queue");
            var selectedTonic=new UiSelectedBuilding("hall/1","murim-hall-alchemy",tonicBench.Site,"Alchemy Bench",false);
            var stationPanel=new UiBuildingContext(selectedTonic,medicineView,()=>w.Tick+1,c=>w.Defer(c with {Seat=peer}));
            Fieldwork.Building(stationPanel,journal,jin).Single(x=>x.Caption=="Assign job").Press();
            w.RunTicks(9000);
            int made=Count(2);
            check(made>=5 && Count(0)==1 && worker.Jobs.Count==1 && worker.OperateSite==null,"repeat job stops with half a recipe "+made+" "+Count(0)+" "+worker.OperateSite);
            w.RunTicks(120);
            check(Count(2)==made && worker.OperateSite==null,"no idle restart loop");
            bag.Add(data.Items.Create(Path.MedicineId(0),4)!);
            w.RunTicks(900);
            check(worker.Running?.Source==Meitou.Simulation.Ai.TaskSource.Job && state.Queue[0].Progress>0,"resupplied permanent job resumes without an order");
            w.RunTicks(3600);
            check(Count(2)>=made+2 && Count(0)==1 && worker.OperateSite==null,"second shortage stops repeat again");
            Console.WriteLine($"Native repeat before and after resupply {made} -> {Count(2)}");
            // A finished order must survive inventory pressure without tying up the operator.
            var normal=bag;
            worker.Inventory=bag=new Inventory(2,3);
            check(bag.Add(data.Items.Create(Path.MedicineId(0),3)!),"one stack of Reedleaf");
            w.RunTicks(3200);
            check(state.Queue[0].Progress>=.999f && Count(0)==1 && Count(2)==0 && worker.OperateSite==null,
                "finished tonic waits and releases worker");
            bag.Items.Clear();
            w.RunTicks(1800);
            check(Count(2) is 1 or 2 && state.Queue[0].Progress==0 && worker.OperateSite==null,
                "completed batch resumes without new ingredients");
            worker.Inventory=bag=normal;
            state.Repeat=false;
            state.Queue.Clear();
            var secondWorker=w.Characters.Cold(wei.Slot)!;
            secondWorker.SquadId=11;
            secondWorker.Race=worker.Race;
            secondWorker.Medical=MedicalState.Create(worker.Race,25);
            secondWorker.Orders|=Meitou.Simulation.Player.CharacterOrders.Jobs;
            secondWorker.Jobs.Clear();
            secondWorker.Inventory=new Inventory();
            Pharmacy.Brew.Set(secondWorker.Stats!,80);
            foreach(int recipe in new[]{1,4}) {
                var site="townwork:hall/"+(recipe==1?"0":"2");
                var q=w.Machines.Find(site)!.Craft!;
                var actor=recipe==1?jin:wei;
                var supplies=w.Characters.Cold(actor.Slot)!.Inventory!;
                check(path.CanOperateHall(w,actor,w.Machines.Find(site)!),"eligible co-op worker "+site);
                var (ingredient,units,second,amount)=Path.Ingredients(recipe);
                supplies.Add(data.Items.Create(Path.MedicineId(ingredient),units*2)!);
                if(amount>0)supplies.Add(data.Items.Create(Path.MedicineId(second),amount*2)!);
                q.Repeat=true;
                w.Defer(new Meitou.Simulation.Production.AddJob([actor],Meitou.Data.Gameplay.Ai.TaskType.OperateMachinery,site){Tick=w.Tick+1,Seat=recipe==1?0:peer});
            }
            int priorRoots=Count(1);
            w.RunTicks(400);
            check(worker.OperateSite==nurseryKey && secondWorker.OperateSite=="townwork:hall/2",
                "two native jobs operate simultaneously "+worker.OperateSite+" "+secondWorker.OperateSite);
            w.RunTicks(8600);
            check(Count(1)>=priorRoots+2,"nursery repeated through native jobs");
            check(secondWorker.Inventory.All().Where(i=>i.Record==Path.MedicineId(4)).Sum(i=>i.Quantity)>=2,
                "pill furnace repeated through native jobs");
            return;
        }
        check(!path.OrderStation(w,jin,d,2,"hall/0").StartsWith("Queued"),"cannot brew tonic in nursery");
        w.Characters.Cold(jin.Slot)!.Inventory=bag=savedPack;
        bag.Add(data.Items.Create(Path.MedicineId(2),1)!);
        bag.Add(data.Items.Create(Path.MedicineId(3),1)!);
        int Copies()=>bag.All().Where(item=>Folios.Read(item)==(s.Signature,1)).Sum(item=>item.Quantity);
        int before=Copies();
        bag.Add(data.Items.Create(Art.Book)!); d.Deeds=5;
        check(path.HeritageAction(w,jin,d,2).Contains("started") && d.Deeds==5 && Copies()==before,"sect library starts authorized copy");
        w.GameHours+=1.1; path.DeskTick(w);
        check(d.Deeds==0 && Copies()==before+1,"rank-limited library charges merit on completion");
        d.Injury=5;
        int beforeBath=Count(2),beforeSalve=Count(3);
        check(path.DepthAction(w,jin,d,4).Contains("started") && WorkOrder.Active(w,jin,WorkOrder.Bath),"bath starts at alchemy bench");
        w.GameHours+=.4; path.DeskTick(w);
        check(Count(2)==beforeBath && Count(3)==beforeSalve && d.Injury==5,"bath waits for completion");
        f.Remove(basic); w.GameHours+=.8; path.DeskTick(w);
        check(Count(2)==beforeBath && Count(3)==beforeSalve && d.Injury==5 && !WorkOrder.Active(w,jin,WorkOrder.Bath),"revocation cancels treatment");
        f.Insert(0,basic);
        path.DepthAction(w,jin,d,4); w.GameHours+=1.1; path.DeskTick(w);
        check(Count(2)==beforeBath-1 && Count(3)==beforeSalve-1 && d.Injury==0 && !Intrudes(jin),"completed hall bath spends one of each");

        var patient=w.Characters.Cold(jin.Slot)!;
        var raceForBath=RaceData.From(db.OfType(Meitou.Data.Fcs.FcsRecordType.Race).First(r=>r.Name=="Greenlander"),db);
        patient.Medical=MedicalState.Create(raceForBath,25);
        d.Injury=6; d.Qi=0;
        bag.Add(data.Items.Create(Path.MedicineId(2))!); bag.Add(data.Items.Create(Path.MedicineId(3))!);
        int charge=Count(2);
        check(!path.DepthAction(w,bo,new Disciple(),4,bath.Id).Contains("after arrival"),"no outsider bath");
        check(!path.DepthAction(w,jin,d,4,bed.Id).Contains("after arrival") && Count(2)==charge,"ordinary bed never takes bath supplies");
        string treatment=path.DepthAction(w,jin,d,4,bath.Id);
        check(patient.InWhat==bath.Id && patient.InSomething==HeldState.Bed && Count(2)==charge-1,"member lies in chapter bath and pays on arrival "+treatment);
        w.GameHours+=.5; path.DeskTick(w);
        check(d.Injury is >0 and <6 && d.Qi>0 && patient.ModTaskBar is {Progress:>.49f and <.51f},"medicinal soak applies gradually");
        w.GameHours+=.51; path.DeskTick(w);
        check(d.Injury==0 && patient.InWhat==null && patient.ModTaskBar==null && Count(2)==charge-1,"member gets out after one hour");
        patient.Medical=null;
        bag.Add(data.Items.Create(Path.MedicineId(0),2)!);
        check(path.CanOperateHall(w,jin,w.Machines.Find("townwork:hall/1")!),"start while authorized");
        int leaves=bag.All().Where(x=>x.Record==Path.MedicineId(0)).Sum(x=>x.Quantity);
        f.Remove(basic);
        w.GameHours+=3; path.EconomyTick(w);
        check(!path.CanOperateHall(w,jin,w.Machines.Find("townwork:hall/1")!) && bag.All().Where(x=>x.Record==Path.MedicineId(0)).Sum(x=>x.Quantity)==leaves,"permission loss cancels without spending");
        check(Intrudes(jin) && !Intrudes(wei) && !path.Dorm(w,jin,bed),"advanced only hall");
        f.Insert(0,basic);
        check(Reaction(jin,advanced)==1 && Reaction(wei,advanced)==-1 && Reaction(wei,core)==1,"rank restrictions");
        check(!path.TrainingAllowed(w,jin,chest) && chest.Owner==1 && basic.Owner==1 && w.Characters.Cold(jin.Slot)!.Faction==0,"ownership preserved");
        check(path.Allows(w,new BedAsk(0,jin,bed.Id,"hall",1,false)) && !path.Allows(w,new BedAsk(0,bo,bed.Id,"hall",1,false)) &&
            beds.Pay(w,jin.Slot,bed,-1) && !beds.Pay(w,bo.Slot,bed,-1),"individual beds");
        var pair=bag.All().Single(x=>x.Record==s.Trousers);
        check(pair.ColourId==s.Dye(1) && pair.EquipmentSection=="legs","matching trousers claimed once");
        var robe=bag.Items.Single(x=>x.Record==s.Robe(1));
        robe.Section="armour";path.Recognize(w,jin);
        check(robe.Uniform=="","legitimate uniform");
        bag.Items.Remove(robe);w.Characters.Cold(bo.Slot)!.Inventory!.Items.Add(robe);path.Recognize(w,bo);
        check(robe.Uniform==s.Id && Reaction(bo,basic)==1 && Reaction(jin,basic)==-1,"borrowed robe cannot grant access");
        string job=Send(Move.HallJob);
        check(d.Drill==basic.Id && w.Characters.Cold(jin.Slot)!.Jobs.Any(j=>j.Site==basic.Id),"permanent job "+job);
        check(Send(Move.Directory).Contains("Sun"),"find chapter officer");
        var outsider=Make("Wanderer",3);
        check(Send(Move.Commission).Contains("0/3"),"commission accepted");
        void Contact(CharacterId foe)=>path.Defended(w,new Meitou.Simulation.Combat.CombatDefence(w.Tick,foe,jin,1,1,Meitou.Simulation.Combat.CombatDefenceKind.Blocked,false,true));
        Contact(outsider);Contact(wei);Contact(elder);
        check(d.Duty==0,"neutral encounters and allies excluded");
        data.Relations.Set(3,1,-100);
        Contact(outsider); Contact(outsider); Contact(outsider);
        check(d.Duty==3 && Send(Move.Commission).Contains("Earned 3") && d.Deeds==3,"watch reward");
        check(Send(Move.Commission).Contains("hours") && d.Deeds==3,"commission cooldown");
        Send(Move.SectMaster);
        check(d.Teacher!=0 && d.Standing==1 && Reaction(jin,advanced)==-1 && Reaction(jin,core)==1,"supervised training");
        Ask(1);
        for(int i=0;i<6;i++) Contact(outsider);
        for(int i=0;i<2;i++) d.Meditate(false,false);
        Ask(1);
        check(d.Standing==1 && d.Contacts==6 && d.Sessions==2,"officer enforces minimum service");
        w.GameHours+=25;
        var report=Ask(1);
        check(d.Entitled==2 && d.Standing==2 && d.Teacher!=0 && bag.All().Any(i=>i.Record==s.Robe(2)),"inner "+report);
        check(Hud().Role(jin).Office=="Inner Disciple" && initial.Role(jin).Office=="Outer Disciple","promotion updates only new snapshot");
        Send(Move.ReleaseMaster);
        check(Reaction(jin,advanced)==-1 && Reaction(jin,core)==1,"rank survives master");
        Study(2);
        var arms=CombatDatabase.From(db);
        var maker=arms.Manufacturers.First(m=>m.Models.Any(x=>x.Level==50));
        var steel=arms.WeaponMaterial(maker.Models.First(x=>x.Level==50).ModelStringId)!;
        var sabre=arms.Weapons.Where(x=>!x.IsUnarmed).Select(x=>WeaponInstance.Create(.5f,x,maker,steel,arms.Constants)).First(x=>x.Skill==s.Signature.Target);
        w.Characters.Cold(jin.Slot)!.Fighter=new Fighter(sabre);
        Send(Move.EquipSignature);
        Ask(1);
        for(int i=0;i<6;i++) d.Meditate(false,false);
        for(int i=0;i<15;i++) Contact(outsider);
        w.GameHours+=49;
        Ask(1);
        check(d.Standing==2 && d.Contacts==15 && d.Sessions==6,"officer enforces Second-rate");
        for(int i=0;i<4;i++) {
            for(int j=0;j<100 && d.Need!="";j++) {
                if(d.Opened<d.ChannelGoal && d.Qi>=15) Send(Move.Open);
                d.Meditate(false,false); Contact(outsider);
            }
            Send(Move.Breakthrough);
        }
        check(d.Rank==2 && d.Level(Design.Slot)>=1,$"earned Second-rate with Minor signature {d.Status} {d.Need} {d.Drills} {d.WrongWeapon}");
        Ask(1);
        check(Hud().Role(jin).Office=="Core Disciple","Core HUD");
        check(d.Entitled==3 && d.Standing==3 && Reaction(jin,core)==-1,"core");
        if(d.Issued!=31) {
            check(!bag.All().Any(i=>i.Record==s.Robe(3)),"no lost kit on full inventory");
            bag.Items.RemoveAll(i=>i.Record==s.Robe(2));
            Send(Move.Collect);
        }
        check(bag.All().Any(i=>i.Record==s.Robe(3)),"core robe");
        check(bag.All().Single(i=>i.Record==s.Trousers)==pair && pair.ColourId==s.Dye(3),"promotion updates existing trousers");
        Study(3);
        Send(Move.SectMaster);
        var task=Send(Move.Task);
        check(d.PersonalTask && d.MasterGoal==9,"page four trial "+task);
        for(int i=0;i<7;i++) Contact(outsider);
        Send(Move.Task);
        check(d.Entitled==3 && d.MasterGoal==2,"early report");
        Contact(outsider);
        w.Characters.Cold(jin.Slot)!.Inventory=new Inventory(1,1);
        check(Send(Move.Task).Contains("Collect kit") && d.Due(s.Signature)==8,"personal trial explains deferred fourth page");
        w.Characters.Cold(jin.Slot)!.Inventory=bag;
        check(Send(Move.Collect).Contains("manuals issued") && d.Due(s.Signature)==0,"claim fourth page with previously complete kit");
        check(d.Personal && Hud().Role(jin).Office=="Personal Disciple","personal page and HUD");
        Study(4);
        var training=d.Drills;
        using var save=new System.IO.MemoryStream();
        int mealDay=diner.MealDay;
        path.Write(save);save.Position=0;path.Read(save);path.Ready(w,true);
        check(mealDay>=0 && path.Trained(w,wei)!.MealDay==mealDay,"meal survives save");
        check(path.Trained(w,jin)!.Personal && Reaction(jin,core)==-1 && path.Trained(w,jin)!.Issued==31,"rank and gear persisted "+Reaction(jin,core)+" "+path.Trained(w,jin)!.Issued);
        var rogue=new Disciple{Standing=1,SectId=s.Id};
        check(!Path.Tempted(rogue) && Path.YardChoice(w,rogue,"0:murim-"+s.Code+"-yard-library") &&
              !Path.YardChoice(w,rogue,"0:murim-"+s.Code+"-yard-core") && Path.YardChoice(w,rogue,"shop"),"voluntary choices respect rank");
        rogue.Notoriety=10;
        var store=new Inventory();
        var archive=new Fixture{Id="shelf",Building="library",Owner=1,Kind=FixtureKind.Container,Contents=store,
            Lock=new LockState{Locked=true,Level=10}};
        check(Path.Tempted(rogue) && store.Add(data.Items.Create(Art.Ancient)!) && Path.Temptation(archive)<0,"locked scrolls protected");
        archive.Lock!.Locked=false;
        check(Path.Temptation(archive)==0,"unlocked physical research can tempt a notorious disciple");
        var cabinet=AccessTools.Field(typeof(Path),"stockedLibraries");
        cabinet.SetValue(path,5);
        using(var savedShelves=new System.IO.MemoryStream()) {
            path.Write(savedShelves); savedShelves.Position=0;
            var history=new Path();
            history.Read(savedShelves);
            check((int)cabinet.GetValue(history)! ==5,"library stock history survives reload");
        }
        cabinet.SetValue(path,0);
        var oldBag=npc.Inventory;
        npc.Inventory=new Inventory();
        var takeShelf=AccessTools.Field(typeof(Path),"WithdrawOne").GetValue(null) as Delegate;
        takeShelf!.DynamicInvoke(w.SystemOf<Meitou.Simulation.Production.ProductionSystem>(),w,archive,npc,
            new Meitou.Simulation.Production.TakeFromMachine(elder,archive.Id,-1,0,1){Tick=w.Tick});
        check(!store.Items.Any() && npc.Inventory.Items.Single().Record==Art.Ancient,"native physical withdrawal moves the original item");
        npc.Inventory=oldBag;
        var testOutput=new Meitou.Simulation.Production.CraftState();
        testOutput.Done.Add(data.Items.Create(Art.Book)!);
        testOutput.Done.Add(data.Items.Create(Art.Book)!);
        check(Path.NewPiece(testOutput,[1,1])==-1 && Path.NewPiece(testOutput,[1])==1,"no collection of old stock");
        testOutput.Done[0].Quantity++;
        check(Path.NewPiece(testOutput,[1,1])==0,"new unit in earlier stack only");
        check(Path.ChapterPlot("townwork:24.23:murim-sun-yard-garden-leaf","murim-field-leaf") &&
              !Path.ChapterPlot("townwork:24.23:ordinary","murim-field-leaf"),"garden scope");
        var issued=bag.All().First(i=>i.Record==s.Robe(3));
        issued.Section="armour";
        path.CrimeNoted(w,new Meitou.Simulation.Crime.CrimeEvent(w.Tick,Meitou.Simulation.Crime.CrimeEventKind.Witnessed,
            jin,Meitou.Simulation.Crime.CrimeCode.Theft,1,0,elder){VictimFaction=1});
        path.Recognize(w,jin);
        check(issued.Uniform=="" && path.Trained(w,jin)!.Censured(w) && !path.TrainingAllowed(w,jin,basic) && !path.Dorm(w,jin,bed),
            "suspension stops training while issued robes remain legitimate");
        Send(Move.Leave);
        check(issued.Uniform==s.Id && pair.Uniform==s.Id,"resignation removes uniform authorization");
        check(path.Trained(w,jin)!.Progress(s.Signature)==(4,training),"four learned pages survive reload and resignation");
        check(Hud().Role(jin).Office==null,"resignation clears rank");
        check(!w.Characters.Cold(jin.Slot)!.Jobs.Any(j=>j.Site==basic.Id) && Intrudes(jin) && Reaction(jin,basic)==1 && !path.Dorm(w,jin,bed),"leave revokes access");
        path.CrimeNoted(w,new Meitou.Simulation.Crime.CrimeEvent(1,Meitou.Simulation.Crime.CrimeEventKind.Witnessed,
            chen,Meitou.Simulation.Crime.CrimeCode.Theft,1,0,elder){VictimFaction=1});
        check(path.Trained(w,chen)!.Standing==3,"unrelated victim faction");
        path.CrimeNoted(w,new Meitou.Simulation.Crime.CrimeEvent(1,Meitou.Simulation.Crime.CrimeEventKind.Witnessed,
            chen,Meitou.Simulation.Crime.CrimeCode.Assault,1,0,elder){VictimFaction=2});
        check(path.Trained(w,chen)!.Standing==2,"assault demotes core");
        path.CrimeNoted(w,new Meitou.Simulation.Crime.CrimeEvent(2,Meitou.Simulation.Crime.CrimeEventKind.Witnessed,
            chen,Meitou.Simulation.Crime.CrimeCode.Murder,1,0,elder){VictimFaction=2});
        check(path.Trained(w,chen)!.Standing==0 && path.Tag(w,chen).Office==null,"expulsion");
        var hallDummy=new Fixture{Building="school",Id="school@training",Kind=FixtureKind.Training,Owner=0,RecordId="898-gamedata.base"};
        AccessTools.Method(typeof(FixtureRegistry),"IndexBuilding").Invoke(w.Fixtures,new object[]{"school",new List<Fixture>{hallDummy}});
        w.Buildings.Add(new Meitou.Simulation.Construction.BuildSite{Id="school",Record=Workshop.Hall,Owner=0,Materials=[],Complete=true});
        // Shelve the old sect's 2x2 manuals and store the spare robe before founding.
        bag.Items.RemoveAll(x=>x.Record.StartsWith("murim-folio-court-"));
        // The wardrobe needs room to pack the worn Core robe after the four founder pages arrive.
        bag.Items.RemoveAll(x=>x.Record==s.Robe(2) && x.Section!="armour");
        path.Trained(w,jin)!.Rank=2;
        path.Inputs(w,new[]{new Intent(jin,Move.Found,0){Tick=w.Tick,Cloth=0x335577,Trim=0xEE9955}});
        ItemInstance Worn(CharacterId who)=>w.Characters.Cold(who.Slot)!.Inventory!.Items.Single(i=>i.Section=="armour");
        string Dye(int grade,int main=0x335577,int trim=0xEE9955)=>ItemColours.CustomId(main,Order.AccentFor(main,trim,grade));
        check(Worn(jin).Record==RobeColours.Record && Worn(jin).ColourId==Dye(6),$"leader in custom gold-trimmed robe {Worn(jin).Record} {((JournalView)path.Publish(w)!).Feedback} {string.Join(",",bag.All().Select(x=>x.Record))}");
        check(Send(Move.Headquarters).Contains("registered"),"founder registers headquarters");
        string As(CharacterId who,Move move) {
            path.Inputs(w,new[]{new Intent(who,move,0){Tick=w.Tick}});
            return ((JournalView)path.Publish(w)!).Feedback;
        }
        void Prepare(CharacterId who) {
            if(path.Trained(w,who) is {Rank:>0}) return;
            As(who,Move.Home);
            var applicant=path.Trained(w,who)!;
            for(int i=0;i<3;i++) applicant.ExamBreath();
            applicant.ExamSpar();
        }
        Prepare(bo);
        As(bo,Move.Home);
        var pupil=path.Trained(w,bo)!;
        var artDesign=new Design("Winter Reed",2,3,5);
        void Teach(CharacterId teacher)=>path.Inputs(w,new[]{new Intent(teacher,Move.TeachSignature,0){Tick=w.Tick,Design=artDesign}});
        Teach(bo); check(pupil.Lineage==Design.Default,"only leader can redesign");
        Teach(jin);
        check(pupil.Lineage==artDesign && path.Trained(w,jin)!.Lineage==artDesign,"teach existing school members");
        pupil.Rank=1;
        path.Inputs(w,new[]{new Intent(bo,Move.StudyPage,0){Tick=w.Tick,Page=1,Design=artDesign}});
        w.GameHours+=1.1; path.SlowWorld(w);
        As(bo,Move.EquipSignature);
        pupil.ExperienceOf(false,false);
        check(pupil.Drills>0 && path.Trained(w,jin)!.Progress(artDesign).drills==0 &&
            path.Trained(w,jin)!.Progress(s.Signature)==(4,training),"separate discipline mastery");
        var uniform=Worn(bo);
        check(uniform.Record==RobeColours.Record && uniform.ColourId==Dye(1) &&
            w.Characters.Cold(bo.Slot)!.Inventory!.All().Contains(robe) && robe.Section=="main","Outer equipped, prior armour safely stowed");
        path.Inputs(w,new[]{new Intent(bo,Move.SetColours,0){Tick=w.Tick,Cloth=0,Trim=0}});
        check(Worn(bo).ColourId==Dye(1),"disciple cannot override palette");
        check(pupil.Standing==1 && pupil.HomeSchool && As(bo,Move.Heir).Contains("Inner"),"recruit and rank restriction");
        As(bo,Move.Mission);
        pupil.Contacts=6;pupil.Sessions=2;
        As(bo,Move.Mission);
        check(pupil.Standing==1,"player school enforces service");
        w.GameHours+=25; pupil.Rank=1;
        As(bo,Move.Mission);
        check(Worn(bo)==uniform && uniform.ColourId==Dye(2),"Inner dye in place");
        check(pupil.Standing==2 && As(bo,Move.Appoint).Contains("appointed") && As(bo,Move.Heir).Contains("named"),"instructor and named heir");
        check(uniform.ColourId==Dye(4),"instructor silver trim");
        var tightBag=new Inventory(1,1);
        var prior=data.Items.Create("51707-Dialogue.mod")!;
        var recruit=w.Characters.Cold(chen.Slot)!;
        recruit.Inventory=tightBag;
        check(InventoryCommands.TryEquip(tightBag,prior,recruit),"full bag equipment fixture");
        Prepare(chen);
        check(As(chen,Move.Home).Contains("Make space") && Worn(chen)==prior && tightBag.Items.Count==1 &&
            !path.Trained(w,chen)!.ReceivedRobe,"enrolment keeps old equipment when full");
        var larger=new Inventory();
        tightBag.Items.Remove(prior);
        larger.Items.Add(prior);
        recruit.Inventory=larger;
        As(chen,Move.WearRobes);
        check(Worn(chen).Record==RobeColours.Record && larger.Items.Contains(prior) && prior.Section=="main","retry claims first issue");
        As(chen,Move.WearRobes);
        check(larger.Items.Count==3,"wearing twice never creates another issue");
        path.Inputs(w,new[]{new Intent(jin,Move.SetColours,0){Tick=w.Tick,Cloth=0x613927,Trim=0xCCEEDD}});
        string Updated(int grade)=>Dye(grade,0x613927,0xCCEEDD);
        check(larger.Items.Single(x=>x.Section=="legs").ColourId==Updated(1),"school trousers follow palette");
        check(Worn(bo)==uniform && uniform.ColourId==Updated(4) && Worn(chen).ColourId==Updated(1) &&
            Worn(jin).ColourId==Updated(6) && robe.ColourId==s.Dye(1),"sect recoloured, unrelated gear untouched");
        var folded=Worn(chen);
        larger.Items.Remove(folded);
        check(larger.Add(folded),"fold robe");
        As(chen,Move.WearRobes);
        check(Worn(chen)==folded && larger.Items.Count==3,"re-equip carried issue");
        As(chen,Move.Meditate);
        var novice=path.Trained(w,chen)!;
        check(novice.Lineage==artDesign && novice.Drills==0,"new recruits start at entry");
        novice.Qi=0; novice.PracticeCount=0;
        w.GameHours+=.6; path.SlowWorld(w);
        int bonus=(w.Sight.BuildingOf(chen.Slot) is {Length:>0} || w.GameHours%24 is >=20 or <6?10:0)
            +(novice.Constitution=="Frail"?15:0);
        check(Math.Abs(novice.VisibleQi-14.4*(1+bonus/100.0))<.00001,"continuous instructor guidance at headquarters "+novice.RetreatSummary+" "+novice.VisibleQi);
        As(bo,Move.Commission);
        string Govern(CharacterId actor,int order,string? target=null)=>path.Govern(w,actor,path.Trained(w,actor)!,
            new Intent(actor,Move.Govern,0){Tick=w.Tick,Page=order,ExamId=target});
        w.Player.Faction=0;
        w.Player.Money=3000;
        check(Govern(bo,6).Contains("authorize") && w.Player.Money==3000,"instructor cannot spend clan funds");
        check(Govern(jin,4).Contains("Instructors") && Govern(bo,2).Contains("Weapon") && Govern(bo,6).Contains("authorize"),"delegated drills without financial access");
        check(Govern(jin,6).Contains("Deposited") && Govern(jin,6).Contains("Deposited") && w.Player.Money==1000,"real school deposits");
        check(Govern(jin,8).Contains("already registered"),"no duplicate hall");
        var branch=new Fixture{Building="annex",Id="annex@training",Kind=FixtureKind.Training,Owner=0,RecordId="898-gamedata.base"};
        AccessTools.Method(typeof(FixtureRegistry),"IndexBuilding").Invoke(w.Fixtures,new object[]{"annex",new List<Fixture>{branch}});
        hallDummy.Owner=1;
        check(Govern(jin,8).Contains("Branch registered") && Govern(jin,7).Contains("unavailable"),"separate hall consumes school funds");
        hallDummy.Owner=0;
        check(Govern(jin,6).Contains("Deposited") && w.Player.Money==0 && Govern(jin,6).Contains("unavailable"),"no negative balances");
        As(jin,Move.Read);
        var desk=((JournalView)path.Publish(w)!).Desk!;
        check(desk.LastHall==branch.Id && desk.CanAssign && Govern(jin,3,"0").Contains("changed") &&
            Govern(jin,3,desk.Target).Contains("Mixed"),"stale roster rejected and individual policy applied");
        var head=path.Trained(w,jin)!;
        head.Deeds=5;
        int founderCredit=head.Contribution;
        check(Govern(jin,5,desk.Target).Contains("Transferred") && head.Deeds==0 &&
            Govern(jin,5,desk.Target).Contains("need"),"merit transfers cannot mint points");
        head.Rubbings=(1L<<49)|1;
        using var chapterSave=new System.IO.MemoryStream();
        path.Write(chapterSave);chapterSave.Position=0;path.Read(chapterSave);path.Ready(w,true);
        check(path.Trained(w,jin) is {Deeds:0} founder && founder.Contribution==founderCredit,"founder contribution persists after spending and reload");
        check(path.Trained(w,bo) is {Instructor:true,Heir:true,Goal:5} && path.Trained(w,jin)!.Headquarters==hallDummy.Id,"chapter save");
        check(Worn(bo)==uniform && uniform.ColourId==Updated(4) && path.Trained(w,bo)!.ReceivedRobe,"persistent uniform and palette");
        var named=path.RecordFor(w,jin)!.Sect.HeirKey;
        check(named!=0 && named==w.Characters.Cold(bo.Slot)!.LastingId.Value &&
            Send(Move.Retire).Contains("heir changed") && Send(Move.Retire,(named+1).ToString()).Contains("heir changed")
            && path.Trained(w,jin)!.Standing==4 && path.Trained(w,bo)!.Heir,"stale retirement cannot install an unconfirmed heir");
        check(Send(Move.Retire,named.ToString()).Contains("transferred") && path.Trained(w,bo) is {Standing:4,Goal:0,Heir:false} && path.Trained(w,jin)!.Standing==3,"retirement");
        check(path.Tag(w,bo).Office=="Sect Leader" && path.Tag(w,jin).Office=="Core Disciple / Instructor","retirement and instructor HUD");
        As(bo,Move.Read);
        check(path.Trained(w,jin)!.Rubbings==((1L<<49)|1) && ((JournalView)path.Publish(w)!).Desk?.LastHall==branch.Id &&
            Govern(bo,7).Contains("Withdrew") && w.Player.Money==1000,"treasury, branches and extended rubbing flags survive reloading and succession");
        check(Worn(bo)==uniform && uniform.ColourId==Updated(6) && Worn(jin).ColourId==Updated(4),"retirement transfers trim");
        Send(Move.Heir);
        check(path.Tag(w,jin).Office=="Core Disciple / Instructor / Heir","heir HUD");
        w.Characters.Cold(bo.Slot)!.InSomething=Meitou.Simulation.Locks.HeldState.Imprisoned;
        path.ReviewOffices(w);
        check(path.Trained(w,jin)!.Acting && path.Trained(w,bo)!.Reigning && Govern(jin,6).Contains("authorize"),
            "interim heir has no treasury access");
        w.Characters.Cold(bo.Slot)!.InSomething=default;
        path.ReviewOffices(w);
        check(!path.Trained(w,jin)!.Acting,"release ends school regency");
        path.Died(w,new CharacterDeath(w.Tick,bo,"",0,0,default,default,CharacterId.None,-1));
        check(path.Trained(w,jin) is {Standing:4,Heir:false} && path.Trained(w,jin)!.Headquarters==hallDummy.Id && path.Trained(w,bo)!.Standing==0,"heir inherits hall");
        path.Died(w,new CharacterDeath(w.Tick,jin,"",0,0,default,default,CharacterId.None,-1));
        check(path.Trained(w,chen)!.Standing==4 && path.Tag(w,chen).Office=="Sect Leader","fallback succession");
        check(path.Trained(w,chen)!.Lineage==artDesign,"succession preserves the school art");
        check(Worn(chen).ColourId==Updated(6),"death succession transfers trim");
        larger.Items.Remove(folded);
        As(chen,Move.WearRobes);
        check(Worn(chen).ColourId==Updated(6),"leader can replace lost robe without disciple missions");
        basic.Owner=2;
        check(Reaction(wei,basic)==2 && Reaction(wei,advanced)==1,"contested hall");
        basic.Owner=1;Add("cage","",FixtureKind.Cage);
        check(!path.Dorm(w,wei,bed) && Reaction(wei,basic)==1,"no prison exemption");
    }
}
