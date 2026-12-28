using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Player;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Ai;
using Meitou.Data.Gameplay.Ai;

namespace FourGates;

static class Manuals
{
    static readonly int[] FirstPrice=[5,10,15,25,40,75,150];
    internal static int FullPrice(int grade,int page) {
        if((uint)grade>=FirstPrice.Length || page is <0 or >4) throw new ArgumentOutOfRangeException();
        return page==0?0:FirstPrice[grade]<<(page-1);
    }
    // Cumulative pages credit the highest learned edition once. A held item grants no credit.
    internal static int Price(int slot,int page,int learned) {
        int grade=Art.All[slot].GradeIndex;
        return Math.Max(0,FullPrice(grade,page)-FullPrice(grade,learned));
    }
    internal static int Affordable(int slot,int ceiling,int learned,int merit) {
        for(int page=ceiling;page>learned;page--)
            if(Price(slot,page,learned)<=merit) return page;
        return 0;
    }
    // The original six IDs are complete editions, including books already in saves.
    public static string Record(int i,int page=4)=>$"murim-manual-{i}"+(page==4?"":"-p"+page);
    internal static string Project(int i,int page)=>$"murim-study-manual-{i}-{page}";
    internal static readonly Dictionary<string,(int art,int page)> Index=
        (from i in Enumerable.Range(0,Art.All.Length) from page in Enumerable.Range(1,4)
         select (i,page)).ToDictionary(x=>Record(x.i,x.page));
    internal static int Highest(Inventory? bag,int i) {
        int result=0;
        if(bag!=null) foreach(var item in bag.All())
            if(item.Quantity>0 && Index.TryGetValue(item.Record,out var pair) && pair.art==i)
                result=Math.Max(result,pair.page);
        return result;
    }
    internal static readonly int[] Goals={0,12,55,140,300};
    internal static string Ceiling(int page)=>new[]{"Entry","Minor Accomplishment","Major Accomplishment","Perfection","Transcendence"}[page];
    public static IEnumerable<FcsRecord> Create(GameDatabase db)
    {
        if(db.Find(Art.Book) is not {} book) yield break;
        foreach(var (key,(i,page)) in Index) {
            var row=book.ToFcsRecord();
            row.StringId=key;
            InventoryArt.Written(row,"manual"+page,.5f);
            row.Name=Art.All[i].Name+" - Page "+page;
            row.Strings["description"]=$"Right-click to study for one hour. Includes pages 1 to {page}. Train to {Ceiling(page)}. "+Art.All[i].Effect;
            row.Ints["value"]=120*page;
            yield return row;
        }
    }
}

sealed partial class Disciple {
    // Two bits per art. Zero means unrestricted, the historical default.
    internal ushort CommonCaps;
    internal int CommonPages(int i)=>(Learned&(1<<i))==0?0:4-((CommonCaps>>(2*i))&3);
    internal void LearnCommon(int i,int page) {
        if(page is <1 or >4 || page<=CommonPages(i)) return;
        Learned|=1<<i;
        CommonCaps=(ushort)((CommonCaps&~(3<<(2*i)))|((4-page)<<(2*i)));
    }
    internal int CommonLimit(int i)=>CommonPages(i) is >0 and var cap?cap:4;
}

sealed partial class Path
{
    // Personal outputs depend on the writer's design and the patient's lasting
    // injuries. The order owns the work, and inventory changes only at completion.
    sealed record DeskWork(int Page,Design? Art,bool Library,bool Bath,string Site,double Until) {
        // Only this explicit order can spend supplies. Ordinary Sleep on the same
        // fixture, including a later replacement order, stays ordinary Sleep.
        public int Edition {get;init;}=4;
        public OrderEntry? BedOrder {get; init;}
        public int Applied {get; init;}
        public bool Scar {get; init;}
        public TaskType Row=>Bath?WorkOrder.Bath:WorkOrder.Copy;
        public string Caption=>Bath?"Medicinal bath":"Copy manual";
    }
    readonly Dictionary<CharacterId,DeskWork> desk=new();
    string? WorkSite(World w,CharacterId id,Disciple d,bool bath,string? required=null) {
        if(Places(w) is not {} data) return null;
        var here=At(w,id);
        bool Accept(string key)=>required==null?desk.Values.All(j=>j.Site!=key):key==required;
        if(bath && StationAt(w,id,d,2,required) is {} station && Accept(station.Id) &&
            !gathering.Values.Any(h=>h.Bench==station.Id)) return station.Id;
        if(!bath && ChapterRoom(w,id,d) is {} room && Accept(room.Key)) return room.Key;
        foreach(var b in w.Buildings.All) {
            if(b.Record!=(bath?Workshop.Dispensary:"murim-study-desk") || b.Owner!=w.Characters.Cold(id.Slot)!.Faction ||
               !b.Complete || b.Destroyed || b.Stowed || Vector3.DistanceSquared(here,b.Position)>18*18 ||
               !Accept(b.Id) || !w.Walkability.LineOfSight(here,b.Position)) continue;
            if(!bath || w.Machines.Find(b.Id) is {Active:true,Broken:false,PowerOn:true,HasPower:true})
                return b.Id;
        }
        return null;
    }
    static string? Materials(Disciple d,Inventory bag,DeskWork j,World w) {
        if(j.Bath) {
            if(d.Severed>0 || d.DantianDamage>0) return ScarRequirements(bag,d);
            if(d.Injury==0 && d.Qi==d.Capacity) return "Already rested.";
            return Units(bag,2)<1 || Units(bag,3)<1?"Bring one tonic and one salve.":null;
        }
        if(j.Library) {
            if(d.Censured(w) || d.Standing<1 || j.Page is <1 or >4 || d.Lineage!=j.Art || d.Entitled<j.Page || d.Deeds<5)
                return "Library copies require authorization and 5 merit.";
        } else if(j.Art is {} art) {
            if(d.Progress(art).pages<j.Page && !Folios.Has(bag,art,j.Page)) return "Carry or learn this page first.";
        } else if(d.CommonPages(j.Page)<j.Edition && Manuals.Highest(bag,j.Page)<j.Edition)
            return "Carry or learn this page first.";
        return Blank(bag)==null?"Copying costs one Book.":null;
    }
    static ItemInstance? Blank(Inventory bag)=>bag.All().FirstOrDefault(i=>i.Record==Art.Book && i.Quantity>0 && !i.IsLocked);
    string StartDesk(World w,CharacterId id,Disciple d,int page,Design? art=null,bool library=false,bool bath=false,int edition=4) {
        if(!Player(w,id) || !Quiet(w,id) || Owner==id || InEncounter(id) || gathering.ContainsKey(id) ||
           desk.ContainsKey(id) || w.Characters.Cold(id.Slot)?.Inventory is not {} bag ||
           (lessons.TryGetValue(id,out var l) && (bath || library || l.Page!=page || l.Art!=art)))
            return "Finish other work and stand still.";
        if(WorkSite(w,id,d,bath) is not {} site)
            return bath?"Stand by a free, powered Chapter Dispensary or your Sect Hall Alchemy Bench.":
                "Stand by a free Martial Study Desk or inside your Sect Hall.";
        var job=new DeskWork(page,art,library,bath,site,w.GameHours+1){Edition=edition};
        if(Materials(d,bag,job,w) is {} error) return error;
        if(!WorkOrder.Begin(w,id,job.Row)) return "Finish other work first.";
        StopStudy(w,id);
        StopPractice(w,id);
        desk[id]=job;
        ShowWork(w,id,job.Caption,0);
        return job.Caption+" started. Remain here for one hour.";
    }
    bool BathAllowed(World w,CharacterId id,Disciple d,Fixture f) {
        if(f.Kind!=FixtureKind.Bed || f.RecordId!="murim-bath" || f.Rack) return false;
        if(w.Buildings.Find(f.Building) is {} site)
            return site.Complete && !site.Stowed && !site.Destroyed && site.Owner==w.Characters.Cold(id.Slot)!.Faction;
        return !d.Censured(w) && Dorm(w,id,f);
    }
    static Fixture? BathFixture(World w,string key) {
        if(w.Fixtures.Find(key) is {Kind:FixtureKind.Bed} direct) return direct;
        if(w.Fixtures.OfBuilding(key).FirstOrDefault(f=>f.RecordId=="murim-bath") is {} built) return built;
        // Some inspectors refer to a chapter layout item, while sleep orders
        // address its bed fixture by house key and index.
        if(Places(w) is {} map) foreach(var town in map.Sites) foreach(var house in town.Buildings)
            foreach(var item in house.LayoutBuildings)
                if(item.RecordId=="murim-bath" && (item.Id==key || "townwork:"+item.Id==key))
                    return w.Fixtures.OfBuilding(house.Key).Where(f=>f.RecordId==item.RecordId)
                        .MinBy(f=>Vector3.DistanceSquared(f.Position,item.Position));
        return null;
    }
    string StartBathBed(World w,CharacterId id,Disciple d,string key) {
        if(!Player(w,id) || id==Owner || InEncounter(id) || gathering.ContainsKey(id) || lessons.ContainsKey(id) ||
           desk.ContainsKey(id) || w.Characters.Cold(id.Slot) is not {InCombat:false,Inventory:{} bag} c)
            return "Finish your current work first.";
        if(w.SystemOf<BedSystem>() is not {} beds || BathFixture(w,key) is not {} bed || !BathAllowed(w,id,d,bed))
            return "Choose your own medicinal bath or one in your Sect Hall.";
        if(beds.Reserved(w.Characters,bed,id) || desk.Values.Any(j=>j.Site==bed.Id))
            return "That bath is already in use.";
        var order=new OrderEntry(TaskType.UseBed,beds){Site=bed.Id,TaskPoint=bed.Position};
        var job=new DeskWork(0,null,false,true,bed.Id,-1){BedOrder=order};
        if(Materials(d,bag,job,w) is {} problem) return problem;
        if(PlayerOrders.CanRun(w,id.Slot,order).Verdict!=OrderVerdict.Run) return "Unable to use this bath.";
        StopPractice(w,id);
        PlayerOrders.Give(w,id.Slot,order,false);
        if(c.OrderQueue.Front!=order || !PlayerOrders.Runs(w,id.Slot,order)) return "Could not start treatment.";
        if(c.InSomething==HeldState.Bed && c.InWhat==bed.Id) {
            job=EnterBath(w,job,bag,d);
            ShowWork(w,id,job.Caption,0);
        }
        desk[id]=job;
        return "Medicinal bath. Treatment takes one hour after arrival.";
    }
    static DeskWork EnterBath(World w,DeskWork job,Inventory bag,Disciple d) {
        bool scar=d.DantianDamage>0 || d.Severed>0;
        UseUnits(bag,2); UseUnits(bag,3);
        return job with {Until=w.GameHours+1,Scar=scar};
    }
    void Soak(World w,CharacterId id,Disciple d,DeskWork job,Inventory bag) {
        // Twelve doses per game hour. Credit deltas so tick frequency, speed
        // changes and repeated updates at the same clock cannot increase yield.
        float progress=(float)Math.Clamp(1+w.GameHours-job.Until,0,1);
        int now=w.GameHours>=job.Until?12:Math.Min(11,(int)(progress*12));
        if(now>job.Applied) {
            int Gain(int total)=>total*now/12-total*job.Applied/12;
            d.Qi=Math.Min(d.Capacity,d.Qi+Gain(32+d.MedicineBonus));
            d.Injury=Math.Max(0,d.Injury-Gain(6+d.MedicineBonus));
            desk[id]=job with {Applied=now};
        }
        if(now==12) {
            StopDesk(w,id);
            w.Notify(id,job.Scar?RestoreScar(d,bag):"Medicinal bath complete.");
            if(job.Scar) Realm.Apply(w,id,d);
        } else ShowWork(w,id,job.Caption,progress);
        Conditions(w,id,d);
    }
    void StopDesk(World w,CharacterId id) {
        if(!desk.Remove(id,out var j)) return;
        if(j.BedOrder is {} order) {
            if(w.Characters.IsAlive(id) && w.Characters.Cold(id.Slot) is {} c && c.OrderQueue.Front==order) {
                if(PlayerOrders.Runs(w,id.Slot,order)) TaskStart.End(w,id.Slot,j.Until<0?TaskEnd.Stopped:TaskEnd.Done);
                if(c.InWhat==j.Site && c.InSomething==HeldState.Bed && c.Medical is {Incapacitated:false,Dead:false})
                    w.Fixtures.GetOutOfBed(w,id);
            }
        } else WorkOrder.Finish(w,id,j.Row);
        HideWork(w,id);
    }
    internal void DeskTick(World w) {
        foreach(var (id,j) in desk) {
            if(!Player(w,id) || id==Owner || InEncounter(id) || Trained(w,id) is not {} d ||
               w.Characters.Cold(id.Slot) is not {Inventory:{} bag} c) {
                StopDesk(w,id); continue;
            }
            if(j.BedOrder is {} order) {
                if(c.OrderQueue.Front!=order || !PlayerOrders.Runs(w,id.Slot,order) || c.InCombat ||
                   c.Medical is not {Incapacitated:false,Dead:false} || w.Fixtures.Find(j.Site) is not {} bed ||
                   !BathAllowed(w,id,d,bed)) { StopDesk(w,id); continue; }
                if(c.InSomething!=HeldState.Bed || c.InWhat!=bed.Id) {
                    if(j.Until>=0) StopDesk(w,id);
                    continue;
                }
                if(j.Until<0) {
                    if(Materials(d,bag,j,w) is {} missing) { StopDesk(w,id); w.Notify(id,missing); continue; }
                    desk[id]=EnterBath(w,j,bag,d);
                    ShowWork(w,id,j.Caption,0);
                } else if(d.DantianDamage>=3) StopDesk(w,id);
                else Soak(w,id,d,j,bag);
                continue;
            } else if(!Quiet(w,id) || !WorkOrder.Active(w,id,j.Row) || WorkSite(w,id,d,j.Bath,j.Site)==null) {
                StopDesk(w,id); continue;
            }
            if(Materials(d,bag,j,w) is {} problem) { StopDesk(w,id); w.Notify(id,problem); continue; }
            if(w.GameHours<j.Until) { ShowWork(w,id,j.Caption,(float)(1+w.GameHours-j.Until)); continue; }
            StopDesk(w,id);
            if(j.Bath) {
                if(d.Severed>0 || d.DantianDamage>0) { w.Notify(id,RepairScars(bag,d)); Realm.Apply(w,id,d); }
                else {
                    UseUnits(bag,2); UseUnits(bag,3);
                    d.Qi=Math.Min(d.Capacity,d.Qi+32+d.MedicineBonus);
                    d.Injury=Math.Max(0,d.Injury-6-d.MedicineBonus);
                    w.Notify(id,"Medicinal bath complete. Check ARTS for remaining internal injuries.");
                }
                Conditions(w,id,d);
                continue;
            }
            var book=Blank(bag)!;
            if(j.Art is {} art ? !GivePage(w,bag,art,j.Page) :
                Places(w)?.Items.Create(Manuals.Record(j.Page,j.Edition)) is not {} copy || !bag.Add(copy)) {
                w.Notify(id,"No room for a copy. Book retained."); continue;
            }
            bag.RemoveOne(book);
            if(j.Library) d.SpendMerit(5);
            w.Notify(id,"Copied "+(j.Art is {} text?$"{text.Name} / page {j.Page}":Art.All[j.Page].Name));
        }
    }
    sealed record Lesson(int Page,double Until,CharacterId Teacher,Design? Art=null,int Edition=4);
    readonly Dictionary<CharacterId,Lesson> lessons=new();
    static bool Carries(World w,CharacterId id,int page)=>Manuals.Highest(w.Characters.Cold(id.Slot)?.Inventory,page)>0;
    int CommonSource(World w,CharacterId id,Disciple d,int i,bool guided,out CharacterId teacher) {
        teacher=CharacterId.None;
        int carried=Manuals.Highest(w.Characters.Cold(id.Slot)?.Inventory,i);
        if(guided && students.TryGetValue(d.Teacher,out var master) && master.CommonPages(i)>carried) {
            teacher=w.LastingIds.Find(new LastingId(d.Teacher));
            if(w.Characters.IsAlive(teacher)) return master.CommonPages(i);
            teacher=CharacterId.None;
        }
        return carried;
    }
    string Training(World w,CharacterId id,Disciple d,Move action,int edition=0)
    {
        if(!Quiet(w,id) || id==Owner || lessons.ContainsKey(id))
            return "Finish the current drill and stand still.";
        int page=d.Page,known=d.CommonPages(page);
        if(action==Move.Write) return StartDesk(w,id,d,page,edition:edition>0?edition:Math.Max(1,known));
        if(action==Move.Lesson) {
            if(known==0 && !d.Room) return d.Full;
            int source=CommonSource(w,id,d,page,edition==0 && Guided(w,id,d),out var teacher);
            if(edition==0) edition=source;
            if(source<edition || source==0) return "Carry a manual or learn from a master. Research pages in TEC / Martial arts.";
            if(known>=edition) return "Already learned.";
            if(gathering.ContainsKey(id) || lessons.ContainsKey(id) || !WorkOrder.Begin(w,id,WorkOrder.Study))
                return "Finish the current task before studying.";
            StopPractice(w,id);
            lessons[id]=new(page,w.GameHours+1,teacher,Edition:edition);
            return "Study started. Remain still for one hour.";
        }
        return "Choose a nearby sparring partner.";
    }
    void LessonsTick(World w)
    {
        DeskTick(w);
        foreach(var (id,lesson) in lessons) {
            if(!Player(w,id) || !Quiet(w,id) || Owner==id || !WorkOrder.Active(w,id,WorkOrder.Study)) { StopStudy(w,id); continue; }
            var d=students[w.Characters.Cold(id.Slot)!.LastingId.Value];
            ShowWork(w,id,lesson.Teacher.IsNone?"Studying":"Instruction",(float)(1+ w.GameHours-lesson.Until));
            if(lesson.Art is {} art) {
                if(!Folios.Has(w.Characters.Cold(id.Slot)?.Inventory,art,lesson.Page) || !d.CanLearn(art)) {
                    StopStudy(w,id); w.Notify(id,"Study interrupted."); continue;
                }
                if(w.GameHours<lesson.Until) continue;
                StopStudy(w,id);
                Folios.RecordStudy(d,w.Characters.Cold(id.Slot)?.Inventory,art,lesson.Page);
                d.LearnPage(art,lesson.Page);
                if(d.HasArt(Design.Slot,art)) Art.Apply(w,id,d);
                w.Notify(id,$"Learned {art.Name} through page {lesson.Page}.");
                continue;
            }
            if(d.CommonPages(lesson.Page)==0 && !d.Room) { StopStudy(w,id); w.Notify(id,d.Full); continue; }
            if(lesson.Teacher.IsNone?Manuals.Highest(w.Characters.Cold(id.Slot)?.Inventory,lesson.Page)<lesson.Edition:!Guided(w,id,d) || !students.TryGetValue(d.Teacher,out var tutor) || tutor.CommonPages(lesson.Page)<lesson.Edition || w.LastingIds.Find(new LastingId(d.Teacher))!=lesson.Teacher) {
                StopStudy(w,id); w.Notify(id,"Study interrupted."); continue;
            }
            if(w.GameHours<lesson.Until) continue;
            StopStudy(w,id);
            d.LearnCommon(lesson.Page,lesson.Edition);
            if(d.HasArt(lesson.Page)) Art.Apply(w,id,d);
            w.Notify(id,$"Learned {Art.All[lesson.Page].Name} through page {lesson.Edition}.");
        }
    }
    static void Fundamentals(World w,CharacterId who,Disciple d,int gain,bool restoreQi=true,bool worthy=true) {
        if(restoreQi)d.Train(gain);
        // Practice develops fundamentals but cannot replace the second half of live experience.
        if(worthy && d.Experience<d.DrillLimit) d.Experience=Math.Min(d.DrillLimit,d.Experience+gain);
        if(d.Equipped>=0) {
            int level=d.Level(d.Equipped);
            d.PracticeEquipped(gain,true);
            if(level!=d.Level(d.Equipped)) Art.Apply(w,who,d);
        }
    }
}
