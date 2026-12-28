using HarmonyLib;
using System.Reflection;
using System.Reflection.Emit;
using Meitou.Simulation.Production;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using Meitou.Game.Ui;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;

namespace FourGates;

sealed record HerbPatch(string Id,Vector3 Position,int Crop) {
    internal string Name=>"Wild "+Path.ProductName(Crop);
    internal float? Hit(Vector3 eye,Vector3 ray) {
        var offset=Position+Vector3.UnitY*4-eye;
        float t=Vector3.Dot(ray,offset);
        float disc=36-(offset-ray*t).LengthSquared();
        return t>6 && disc>=0?t-MathF.Sqrt(disc):null;
    }
}
static class Fieldwork {
    static UiWorldObject? PickHerb(UiPickContext ctx) {
        if(ctx.Snapshot.MurimJournal() is not {} view) return null;
        UiWorldObject? hit=null;
        foreach(var p in view.Patches) {
            if(p.Hit(ctx.Origin,ctx.Direction) is not float t || (hit!=null && t>=hit.T) || ctx.Obscured(t)) continue;
            hit=new(p.Id,p.Name,p.Position,t) {
                Quick=ctx.Selected.Count==1 && ctx.Selected[0]==view.Who ?
                    ()=>ctx.Enqueue(new Intent(view.Who,Move.Medicine,0){Field=p.Position,Tick=ctx.Tick}) : null
            };
        }
        if(view.Cuts is {Studied:false} cuts && Vector3.Dot(ctx.Direction,cuts.Normal)<-.01f) {
            float depth=Vector3.Dot(cuts.Centre-ctx.Origin,cuts.Normal)/Vector3.Dot(ctx.Direction,cuts.Normal);
            if(depth>0 && Vector3.DistanceSquared(ctx.Origin+ctx.Direction*depth,cuts.Centre)<18*18 &&
                !ctx.Obscured(Math.Max(0,depth-6))) {
                hit=new("sword-cuts","Sword scars",cuts.Centre,depth) {
                    Quick=ctx.Selected.Count==1 && ctx.Selected[0]==view.Who?
                        ()=>ctx.Enqueue(new Intent(view.Who,Move.Heritage,0){Page=9+cuts.Index,Tick=ctx.Tick}):null
                };
            }
        }
        return hit;
    }
    static void Plants(ModContext c,JournalView view) {
        int leaf=0,root=0;
        foreach(var p in view.Patches) {
            bool red=p.Crop==1;
            string key=red?"root-"+root++:"reed-"+leaf++;
            string file=red?"Crop_Zuchini2.mesh":"Crop_Hemp1.mesh";
            var matrix=Matrix4x4.CreateRotationY(p.Position.X%6)*Matrix4x4.CreateTranslation(p.Position);
            c.Meshes.Draw(key,[new ModMesh("buildings/Crops/Meshes/"+file,matrix)],red?new Vector3(1,.62f,.42f):new Vector3(.72f,1,.68f));
        }
    }
    static WorldSnapshot? current;
    internal static AudienceReply? WorkshopMember=>current?.MurimJournal()?.Audience is {} member &&
        member.Player==focused && !focused.IsNone?member:null;
    static CharacterId focused=CharacterId.None;
    static readonly Dictionary<CharacterId,string> announced=new();
    static int epoch=-1;
    static string Risk(JournalView view) {
        int i=view.Conditions.LastIndexOf("Success ",StringComparison.Ordinal);
        return i<0?"Check odds in ARTS":view.Conditions[i..].Replace(" (+"," (master +");
    }
    internal static void Register(ModContext c,Journal journal) {
        c.AddWorldObjects(PickHerb);
        c.AddObjectPanels(id=>
            current?.MurimJournal()?.Patches.FirstOrDefault(p=>p.Id==id) is {} p?
            new UiObjectPanel(p.Name){Status="Right-click to gather",Lines=[("Skill","Herbalism"),("Harvest",p.Crop==0?"2 leaves":"1 root")]}:null);
        c.AddFrame(f=>{
            if(epoch!=f.WorldNumber || f.TitleOpen) { announced.Clear(); epoch=f.WorldNumber; }
            current=f.TitleOpen?null:f.Snapshot;
            focused=current!=null && f.Selected.Count==1?f.Selected[0]:CharacterId.None;
            if(current?.MurimJournal() is not {} view || view.Who!=focused) return;
            Plants(c,view);
            if(view.Cuts is {} cuts)
                c.Meshes.Draw("old-sword-cuts",[new ModMesh("mods/Kenshi Martial World/sword_scars.mesh",
                    cuts.Pose)],new Vector3(.11f,.075f,.055f));
            if(view.Need.Length!=0) { announced.Remove(view.Who); return; }
            if(!f.UiVisible || f.ModalOpen || f.DialogueOpen || announced.GetValueOrDefault(view.Who)==view.Realm) return;
            announced[view.Who]=view.Realm;
            f.Notify(view.Name+" can break through. "+Risk(view)+". Use Advance in Jobs or Ctrl+B.");
        });
        c.AddItemUse(Heirlooms.Formula,Use);
        foreach(string record in Folios.Studiable) c.AddItemUse(record,Use);
        foreach(var key in Manuals.Index.Keys) c.AddItemUse(key,Use);
        foreach(int i in new[]{2,3,4,5,6,10,11,12,13,14,15,16}) c.AddItemUse(Path.MedicineId(i),Use);
    }
    static bool Use(ItemUse use)=>use.World.SystemOf<Path>()?.UseCarried(use)==true;

    internal static void Menus(UiRegistration r,Journal journal) {
        r.AddMenuVerbs(ctx=>Rows(ctx,journal,current));
        r.AddBuildingActions(ctx=>Building(ctx,journal,focused));
        r.AddBuildingRows(ctx=>Facilities(ctx,focused));
        r.AddJobPanelButtons(ctx=>Jobs(ctx,journal));
        r.AddItemTooltipLines(item=>Tooltip(item,current?.MurimJournal() is {} view && view.Who==focused ? view : null));
    }
    internal static IEnumerable<UiBuildingRow> Facilities(UiBuildingContext ctx,CharacterId who) {
        var b=ctx.Building;
        if(b.Owned || b.Record==null) yield break;
        if(ctx.Snapshot.MurimJournal()?.Audience is {} view && view.Player==who &&
           (view.Facilities.TryGetValue(b.Instance,out var row) ||
            b.SiteId!=null && view.Facilities.TryGetValue(b.SiteId.StartsWith("townwork:")?b.SiteId[9..]:b.SiteId,out row))) {
            yield return row;
        } else if(Path.Stations.ContainsKey(b.Record) || Scribe.Hall(b.Record)) {
            yield return new("Sect workshop",0,"","Select one disciple inside this Sect Hall. Outsiders must join through its registrar.");
        }
    }
    static IEnumerable<UiJobButton> Jobs(UiCharacterContext ctx,Journal journal) {
        if(!ctx.Character.IsPlayer || ctx.Character.Animal) yield break;
        if(journal.GroupJob) {
            yield return new UiJobButton("Group meditate",journal.MeditationTip,()=> {
                if(journal.GroupJob) journal.Meditate(true);
            });
            yield break;
        }
        var view=ctx.Snapshot.MurimJournal();
        if(view?.Who!=ctx.Id) view=null;
        UiJobButton Action(string label,string hint,Move move,bool lit=false)=>new(label,hint,()=>
            ctx.Enqueue(new Intent(ctx.Id,move,0){Tick=ctx.Tick})){Lit=lit};
        if(view is {Exercise:>0}) {
            yield return Action("Stop practice","Stop physical practice and review skill gains.",Move.Exercise,true);
            yield break;
        }
        bool job=view?.JobAssigned==true;
        if(job || view?.DantianDamage!=3)
            yield return Action(job?"Stop job":"Meditation job",job?"Remove the meditation job.":"Add meditation to Jobs. Enable Jobs and unpause to practise when safe.",Move.Job,job);
        bool working=view?.Medicine[0] is {} activity && (activity.StartsWith("Gathering ") || activity.StartsWith("Preparing ") || activity.StartsWith("Walking to herbs"));
        if(!working && view is {AtTrainingHall:true})
            yield return new UiJobButton("Forms","30m / equipped mastery, practice to half, Qi and sect bonus.",
                ()=>ctx.Enqueue(new Intent(ctx.Id,Move.Heritage,0){Page=1,Tick=ctx.Tick}));
        else yield return Action(working?(view?.Medicine[0].StartsWith("Preparing")==true?"Stop batch":"Stop gather"):"Gather",view?.Medicine.FirstOrDefault()??"Gather outdoors. Collect from the plant or haul to storage.",Move.Medicine,working);
        if(view is {Need:""}) {
            string extra=view.DantianDamage==2?" A third wound shatters the Dantian permanently.":" Failure can cause lasting injuries.";
            yield return Action("Advance",view.Realm+" breakthrough. "+Risk(view)+"."+extra,Move.Breakthrough,true);
        }
        if(view!=null && (view.Exam!="" || view.FieldMission) && !view.Sitting && view.Need!="")
            yield return new UiJobButton(view.Exam!=""?"Exam":"Mission",view.Exam!=""?view.Exam:view.FieldOrder,()=>journal.OpenStatus(ctx.Id));
        if(view is {Sitting:true})
            yield return new UiJobButton($"Qi {Journal.Amount(view.Qi)}/{view.Capacity}",
                Journal.Reserves(view)+". Open cultivation details.",()=>journal.OpenTraining(ctx.Id)){Lit=true};
    }
    internal static IEnumerable<UiBuildingAction> Building(UiBuildingContext ctx,Journal journal,CharacterId who) {
        if(who.IsNone) yield break;
        var b=ctx.Building;
        if(b.Record=="murim-bath") {
            yield return new("Soak","One hour. Bring a Reedleaf tonic and root salve. For scars bring a Clarity pill or two roots as well.",
                ()=>ctx.Enqueue(new Intent(who,Move.Depth,0){Page=4,Bench=b.SiteId??b.Instance,Tick=ctx.Tick}));
            yield break;
        }
        if(b.Record!=null && (Path.Stations.ContainsKey(b.Record) || Scribe.Hall(b.Record)) && ctx.Snapshot.MurimJournal()?.Audience is {} member && member.Player==who &&
            member.Benches.FirstOrDefault(x=>x.Id==b.Instance || x.Id==b.SiteId || "townwork:"+x.Id==b.SiteId) is {} workstation) {
            if(Scribe.Hall(workstation.RecordId)) {
                string desk="townwork:"+workstation.Id;
                if(member.HallMachines.TryGetValue(desk,out var shared) && shared.Craft is {Queue.Count:>0} pending) {
                    yield return new("Assign job","Work this queue whenever you have the materials and room for the finished item.",
                        ()=>ctx.Enqueue(new AddJob([who],Meitou.Data.Gameplay.Ai.TaskType.OperateMachinery,desk){Tick=ctx.Tick}));
                    yield return new(pending.Repeat?"Stop repeat":"Repeat","Toggle repetition of the shared queue. Each batch needs fresh materials.",
                        ()=>ctx.Enqueue(new Intent(who,Move.HallBatch,0){Tick=ctx.Tick,Bench=workstation.Id,Page=102,
                            Destination=pending.Repeat?0:1,Nature=(ulong)pending.QueueRevision}));
                }
                if(member.Crafts.TryGetValue(workstation.Id,out var choices) && choices.Length>0) {
                    int start=journal.CraftOffset>=choices.Length?0:journal.CraftOffset;
                    foreach(var option in choices.Skip(start).Take(4))
                        yield return new(option.name,option.name+" / "+option.cost,
                            ()=>ctx.Enqueue(new Intent(who,Move.HallBatch,0){Tick=ctx.Tick,Page=-option.index,Bench=workstation.Id}));
                    if(choices.Length>4) yield return new("More recipes","Show next four recipes",()=>journal.CraftOffset=start+4>=choices.Length?0:start+4);
                } else yield return new("No recipes","Bring a manual or learn an art. Robes require sect standing.",()=>{});
                yield break;
            }
            string hallSite="townwork:"+workstation.Id;
            if(member.HallMachines.TryGetValue(hallSite,out var machine) && machine.Craft is {} craft) {
                yield return new("Queue...","Open Crafting. Supply ingredients from your pack and collect the finished product there.",
                    ()=>HallCraft.Open(who,hallSite));
                yield return new("Assign job","Add this bench to the selected disciple's Jobs. Enable Repeat in Crafting for continuous work. Carry ingredients for each batch.",
                    ()=>ctx.Enqueue(new AddJob([who],Meitou.Data.Gameplay.Ai.TaskType.OperateMachinery,hallSite){Tick=ctx.Tick}));
                if(craft.Queue.Count>0 && machine.Operators==0)
                    yield return new("Resume","Work the existing queue without adding another order.",
                        ()=>ctx.Enqueue(new Intent(who,Move.HallBatch,0){Tick=ctx.Tick,Bench=workstation.Id,Nature=(ulong)craft.QueueRevision}));
            }
            yield break;
        }
        bool dummy=b.Record is "898-gamedata.base" or "1893-gamedata.base" or "1896-gamedata.base";
        if(!dummy && Workshop.SeatBonus(b.Record)==0 && b.Record is not (Workshop.Hall or Workshop.GrandHall or Workshop.Dispensary or "murim-archive" or "murim-study-desk" or "murim-cultivation-seat" or "murim-cushion")) yield break;
        var site=ctx.Snapshot.Buildings.FirstOrDefault(s=>s.Id==(b.SiteId??b.Instance));
        if(site is {Complete:false} or {Destroyed:true}) yield break;
        var fixture=site==null && dummy?ctx.Snapshot.Dummies.FirstOrDefault(d=>d.Id==b.Instance):null;
        if(site==null && fixture==null) yield break;
        var target=new UiMenuTarget(UiMenuTargetKind.Building,b.Name,site?.Position??fixture!.Position){Id=site?.Id??b.Instance,Record=b.Record};
        var menu=new UiMenuTargetContext(target,[who],default,()=>false,()=>ctx.Tick,ctx.Enqueue);
        var rows=Rows(menu,journal,ctx.Snapshot);
        // The inspector clips after its own stats. Keep longer action lists on hold right-click.
        if(b.Record is (Workshop.Hall or Workshop.GrandHall)) rows=rows.Where(a=>a.Caption is "Found a sect" or "Robe colours" or "Art Creator" or "Register headquarters" or "Wear school robes");
        else if(b.Record==Workshop.Dispensary) rows=rows.OrderByDescending(a=>a.Caption=="Medicinal bath");
        else if(dummy) rows=rows.OrderByDescending(a=>a.Caption is "Collect sect kit" or "Toggle dummy job" or "Practice school form (30 min)");
        else if(b.Record=="murim-archive") rows=rows.OrderByDescending(a=>a.Caption.StartsWith("Collect") || a.Caption.StartsWith("Copy"));
        foreach(var row in rows.Take(3)) {
            string hint=row.Caption switch {
                "Found a sect"=>"Stand within 75 units at Second-rate or higher. Choose robe colours and a signature art.",
                "Register headquarters"=>"Select the founder beside a player-owned indoor training dummy.",
                "Medicinal bath"=>"One hour with tonic and salve. For scars add a Clarity pill or two roots.",

                _=>"Use with the selected disciple. Hold right-click for further actions."
            };
            yield return new(row.Caption,hint,row.Choose);
        }
    }
    static readonly UiLineStyle LockedManual=new(new Vector4(1,.2f,.15f,1),new Vector4(1,.2f,.15f,1));
    static UiItemTooltipLine StudyHint(JournalView? view,int pages,int edition) {
        if(pages>=edition) return new("Study","Already learned");
        if(pages==0 && view is {Limit:0}) return new("Requires","Third-rate"){Style=LockedManual};
        if(pages==0 && view!=null && view.Slots>=view.Limit)
            return new("Requires","Free an art slot or advance a realm"){Style=LockedManual};
        return new("Right-click","Study for 1 hour");
    }
    internal static IEnumerable<UiItemTooltipLine> Tooltip(UiItemTooltipContext item,JournalView? view) {
        if(item.Owner is {Holder:ItemHolder.Character} holder && holder.Character!=view?.Who) view=null;
        string record=item.Record;
        if(record.StartsWith("murim-remedy-",StringComparison.Ordinal)) {
            int product=Path.SupplyIndex(record);
            if(product is 0 or 1) yield return new("Gather","Use Gather near wild herbs outdoors");
            if(product is 0 or 1 or 7 or 8 or 9) yield return new("Grow","Herb Farm");
            if(product>0) {
                yield return new("Make at",Path.Workstation(product));
                if(Pharmacy.Need(product)>0) yield return new("Requires",Pharmacy.Trade(product).Label+" "+Pharmacy.Need(product));
                yield return new("Ingredients",Path.CostLine(product));
            }
            if(product is >=2 and <=6 or >=10) {
                // The native wrapping description already explains right-click use.
                yield return new("Refining",Refining.Hint(product));
            }
            if(product is 2 or 3) yield return new("Bath","1 tonic + 1 salve");
            if(product==4) yield return new("Elixir","1 pill + 1 tonic");
        } else if(record.StartsWith(Folios.Prefix,StringComparison.Ordinal) || Folios.Paper(record)) {
            var page=new ItemInstance{Record=record,Quantity=1};
            string tag=item.TagOf("fourgates");
            if(tag.Length>0) page.SetTag("fourgates",tag);
            var (art,n)=Folios.Read(page);
            if(art==null) { yield return new("Manuscript","Unreadable"); yield break; }
            yield return new("Discipline",art.Name);
            yield return new("Pages",n==1?"1":$"1 through {n}");
            yield return StudyHint(view,view?.Books.FirstOrDefault(x=>x.Common<0 && x.Art==art)?.Pages??0,n);
            yield return new(Design.Labels[art.Focus],$"+{art.Percent(n)}% at page mastery");
            yield return new("Practice goal",art.Goal(n).ToString());
            if(Depth.School(art) is {} school) {
                yield return new("Training",school.Guide);
                if(n==4) yield return new("Transcendence",school.Summary);
            }
            yield return new("Copy","Right-click twice at a desk or Sect Hall, 1 Book");
        } else if(Manuals.Index.TryGetValue(record,out var common)) {
            yield return StudyHint(view,view?.Books.FirstOrDefault(x=>x.Common==common.art)?.Pages??0,common.page);
            yield return new("Copy","Right-click twice at a desk or Sect Hall, 1 Book");
        } else if(record.StartsWith("murim-pattern-",StringComparison.Ordinal)) {
            var school=Order.All.FirstOrDefault(o=>Workshop.Arm(o.Code)==record);
            if(school==null) yield break;
            yield return new("School",school.Name);
            yield return new("Signature",school.Signature.Name);
            yield return new("Craft",school.Code=="chain"?"Clothing bench":"Weapon smith");
        }
    }
    internal static IEnumerable<UiMenuVerb> Rows(UiMenuTargetContext ctx,Journal journal,WorldSnapshot? snapshot) {
        if(snapshot==null || ctx.Selected.Count!=1) yield break;
        var t=ctx.Target;
        var who=ctx.Selected[0];
        if(snapshot.MurimJournal() is {} selected && selected.Who==who && t.Kind is UiMenuTargetKind.ModObject or UiMenuTargetKind.WorldPoint) {
            if(t.Kind==UiMenuTargetKind.ModObject && t.Record=="fourgates" && t.Id=="sword-cuts" && selected.Cuts is {Studied:false} cuts)
                yield return new("Examine sword scars",()=>ctx.Enqueue(new Intent(who,Move.Heritage,0){Page=9+cuts.Index,Tick=ctx.Tick}));
            if(t.Kind==UiMenuTargetKind.WorldPoint && snapshot.MurimRealm()?.Ground is {} ground &&
               Vector3.DistanceSquared(t.Position,ground.Centre)<22*22)
                yield return new("Enter tournament ring",()=>ctx.Enqueue(new Intent(who,Move.Enter,0){Tick=ctx.Tick}));
        }
        if(t.Kind==UiMenuTargetKind.ModObject && t.Record=="fourgates" &&
           snapshot.MurimJournal()?.Patches.FirstOrDefault(p=>p.Id==t.Id) is {} patch) {
            yield return new("Gather "+Path.ProductName(patch.Crop),()=>ctx.Enqueue(new Intent(who,Move.Medicine,0){Field=patch.Position,Tick=ctx.Tick}));
            yield break;
        }
        if(t.Record=="murim-bath" && t.Id!=null) {
            yield return new("Medicinal soak",()=>ctx.Enqueue(new Intent(who,Move.Depth,0){Page=4,Bench=t.Id,Tick=ctx.Tick}));
            yield break;
        }
        if(t.Record!=null && Path.Stations.ContainsKey(t.Record)) yield break;
        if(t.Kind==UiMenuTargetKind.Character && t.Character is {IsPlayer:true} targetActor && targetActor.Id==who) {
            if(!targetActor.Animal) {
                UiMenuVerb Drill(string label,int mode)=>new(label,()=>ctx.Enqueue(new Intent(who,Move.Exercise,0){Page=mode,Tick=ctx.Tick}));
                if(snapshot.MurimJournal() is {Exercise:>0} active && active.Who==who)
                    yield return Drill("Stop practice",0);
                else {
                    yield return Drill("Drill weapon / fists",1);
                    yield return Drill("Footwork / Dodge, run",2);
                    yield return Drill("Condition / Strength",3);
                }
            }
            if(snapshot.MurimJournal()?.Audience is {Benches.Length:>0}) yield break;
            for(int i=0;i<2;i++) {
                int recipe=i+1;
                yield return new("Make "+(i==0?"Reedleaf tonic":"Root salve")+" ("+Path.CostLine(i+2)+")",()=>ctx.Enqueue(new Intent(who,Move.Medicine,0){Page=recipe,Tick=ctx.Tick}));
            }
            yield break;
        }
        if(t.Kind is not (UiMenuTargetKind.Building or UiMenuTargetKind.WorldPoint or UiMenuTargetKind.Container or UiMenuTargetKind.Door)) yield break;
        var actor=snapshot.Characters.FirstOrDefault(c=>c.Id==who);
        if(actor==null || !actor.IsPlayer || Vector3.DistanceSquared(actor.Position,t.Position)>10000) yield break;
        var v=snapshot.MurimJournal();
        if(v?.Who!=who) v=null;
        UiMenuVerb Row(string text,Move action,int page=0,Design? art=null)=>new(text,()=>
            ctx.Enqueue(new Intent(who,action,0){Tick=ctx.Tick,Page=page,Design=art}));
        bool local=t.Kind==UiMenuTargetKind.WorldPoint;
        var target=t.Kind==UiMenuTargetKind.Door?snapshot.DoorPicks.FirstOrDefault(d=>d.Id==t.Id)?.Building:t.Id;
        var site=local?null:snapshot.Buildings.FirstOrDefault(b=>b.Id==target);
        if(site!=null && (!site.Complete || site.Destroyed || site.Owner!=actor.Faction)) yield break;
        var record=site?.Record??t.Record;
        bool hall=site?.Record is (Workshop.Hall or Workshop.GrandHall);
        bool dummy=record is "898-gamedata.base" or "1893-gamedata.base" or "1896-gamedata.base";
        bool library=record is "murim-archive" or "murim-study-desk";
        bool nearDuty=local && snapshot.Dummies.Any(d=>Vector3.DistanceSquared(d.Position,t.Position)<25*25);
        bool yard=local && v?.Yard is {} y && Vector3.DistanceSquared(y.Centre,t.Position)<22*22;
        if(hall && (v==null || v.Standing==0)) yield return new("Found a sect",()=>journal.OpenPalette(who));
        if((hall || dummy || library) && v is {Home:true,Standing:4}) {
            yield return new("Robe colours",()=>journal.OpenPalette(who));
            yield return new("Art Creator",()=>journal.OpenCreator(who));
            yield return Row("Register headquarters",Move.Headquarters);
        }
        if(hall || dummy || nearDuty || yard) {
            if(v?.Home==true || hall) yield return Row("Wear school robes",Move.WearRobes);
            if(v?.Home!=true && v is {Standing:>0}) {
                yield return Row("Collect sect kit",Move.Collect);
                yield return Row("Toggle dummy job",Move.HallJob);
            }
            yield return Row("Practice school form (30 min)",Move.Heritage,1);
        }
        if(hall || library || nearDuty || yard) {
            if(v is {Standing:>0}) yield return new("Sect Library",()=>journal.SectPage(who,11));
            if(library || nearDuty) yield return Row("Copy library page (1 Book, 5 merit)",Move.Heritage,2);
        }
        if(Workshop.SeatBonus(record)>0) {
            yield return Row(v?.JobAssigned==true?"Remove meditation job":"Assign meditation job",Move.Job);
        } else if(hall || record is "murim-cushion" or "murim-study-desk") {
            yield return Row(v?.Sitting==true?"Stop meditating":"Meditate",Move.Meditate);
            yield return Row(v?.JobAssigned==true?"Remove meditation job":"Assign meditation job",Move.Job);
        }
        if(record==Workshop.Dispensary || yard) {
            if(!yard) yield return Row("Medicinal bath",Move.Depth,4);

        }
    }
}

sealed partial class Path {
    internal static bool CanFound(World w,CharacterId id) {
        // Headless training worlds have no campaign settlements or construction catalogue.
        if(Places(w) is not {} p || !Campaign(p) || !p.Sites.Any(t=>Order.All.Any(o=>o.Seat.town==t.Record.Id))) return true;
        var at=At(w,id);
        return w.Buildings.All.Any(b=>b.Record is (Workshop.Hall or Workshop.GrandHall) && b.Owner==Clan(w,id) && b.Complete &&
            !b.Destroyed && !b.Stowed && (w.Sight.BuildingOf(id.Slot)==b.Id || Vector3.DistanceSquared(at,b.Position)<=75*75));
    }
    (CharacterId who,ItemInstance item,double expires)? pendingCopy;
    internal bool UseCarried(ItemUse use) {
        var (w,id,item,bag)=use;
        if(!Player(w,id) || item.Quantity<=0 || item.IsLocked || !ReferenceEquals(w.Characters.Cold(id.Slot)?.Inventory,bag) ||
           !bag.All().Any(i=>ReferenceEquals(i,item))) return false;
        var key=w.LastingIds.GetOrGive(id);
        if(key.IsNone) return false;
        if(!students.TryGetValue(key.Value,out var d)) students[key.Value]=d=Create(w,id);
        bool Say(string message) { w.Notify(id,message); Note(id,message); return true; }
        if(id==Owner || InEncounter(id) || !Quiet(w,id)) return Say("Stop moving and wait until combat ends.");
        foreach(int i in new[]{2,3,4,5,6,10,11,12,13,14,15,16}) if(item.Record==MedicineId(i)) {
            pendingCopy=null;
            if(lessons.ContainsKey(id)) return Say("Finish studying first.");
            return Say(EconomyAction(w,id,d,i==5?11:i+4,item));
        }
        if(item.Record==Heirlooms.Formula) {
            if(d.Formula)return Say("Already learned Golden Marrow.");
            d.Formula=true;
            return Say("Learned Golden Marrow. Brew at Alchemy 95.");
        }
        var (art,page)=Folios.Read(item);
        if(art!=null) Folios.RecordPaper(d,item.Record);
        int basic=-1;
        if(Manuals.Index.TryGetValue(item.Record,out var common)) { basic=common.art; page=common.page; }
        if(art==null && basic<0) return Say("Damaged or unrecognized manuscript.");
        bool known=art!=null?d.Progress(art).pages>=page:d.CommonPages(basic)>=page;
        bool studying=lessons.TryGetValue(id,out var lesson);
        if(studying && (lesson!.Art!=art || lesson.Page!=(art!=null?page:basic))) return Say("Finish the other lesson first.");
        bool copy=pendingCopy is {} prompt && prompt.who==id && ReferenceEquals(prompt.item,item) &&
            prompt.expires>=w.GameHours && prompt.expires<=w.GameHours+.2;
        pendingCopy=null;
        if(!copy) {
            pendingCopy=(id,item,w.GameHours+.2);
            if(known || studying) return Say("Right-click this manual again to spend one Book on a copy.");
        }
        string result;
        if(art!=null) result=ManualAction(w,id,d,new Intent(id,copy?Move.CopyPage:Move.StudyPage,0){Design=art,Page=page,Tick=w.Tick});
        else {
            d.Page=basic;
            if(copy) return Say(StartDesk(w,id,d,basic,edition:page));
            result=Training(w,id,d,Move.Lesson,page);
        }
        return Say(result+(copy?"":" Right-click again to copy for 1 Book."));
    }
}

// Both 0.44 skins share ProductionWindows. Give only the selected disciple a view of
// eligible town machines. Never change the faction-wide crafts list or site ownership.
static class HallCraft {
    const string Prefix="townwork:";
    static Type Client(string name)=>typeof(UiRegistration).Assembly.GetType("Meitou.Game."+name,true)!;
    static MethodInfo Production(string name)=>AccessTools.Method(Client("Ui.ProductionWindows"),name);
    static readonly PropertyInfo instance=AccessTools.Property(Client("Building.BuildingSelection+SelectedBuilding"),"Instance");
    static WeakReference<object>? windows;
    internal static void Open(CharacterId who,string site) {
        if(Fieldwork.WorkshopMember is {} member && member.Player==who && member.HallMachines.ContainsKey(site) &&
            windows!=null && windows.TryGetTarget(out var ui)) Production("OpenCraftTab").Invoke(ui,[site]);
    }

    [HarmonyPatch]
    static class Selection {
        static MethodBase TargetMethod()=>Production("MachineSiteOf");
        static void Postfix(object __instance,object? __0,ref string? __result) {
            if(windows==null || !windows.TryGetTarget(out var ui) || ui!=__instance) windows=new(__instance);
            if(__result!=null || __0==null || Fieldwork.WorkshopMember is not {} member || member.HallMachines.Count==0) return;
            string site=Prefix+instance.GetValue(__0);
            if(member.HallMachines.ContainsKey(site)) __result=site;
        }
    }

    [HarmonyPatch]
    static class Lookup {
        static MethodBase TargetMethod()=>Production("Machine");
        static void Postfix(string? __0,ref MachineSnapshot? __result) {
            if(__0!=null && __0.StartsWith(Prefix,StringComparison.Ordinal) &&
                Fieldwork.WorkshopMember?.HallMachines.TryGetValue(__0,out var machine)==true) __result=machine;
        }
    }

    [HarmonyPatch]
    static class Stations {
        static MethodBase TargetMethod()=>Production("CraftStations");
        static void Postfix(List<MachineSnapshot> __result) {
            __result.RemoveAll(m=>m.Site.StartsWith(Prefix,StringComparison.Ordinal) && Path.Stations.ContainsKey(m.Record));
            if(Fieldwork.WorkshopMember is {} member)
                foreach(var m in member.HallMachines.Values)
                    if(m.Craft!=null) __result.Add(m);
        }
    }

    [HarmonyPatch]
    static class Labels {
        static MethodBase TargetMethod()=>Production("StationName");
        static void Postfix(MachineSnapshot __0,ref string __result) {
            if(!__0.Site.StartsWith(Prefix,StringComparison.Ordinal)) return;
            __result=__0.Record switch {
                "murim-hall-nursery"=>"Herb Nursery", "murim-hall-alchemy"=>"Alchemy Bench",
                "murim-hall-furnace"=>"Pill Furnace", _=>__result
            };
        }
    }

    [HarmonyPatch]
    static class Recipes {
        static IEnumerable<MethodBase> TargetMethods() {
            yield return Production("AddCraftContent");
            yield return AccessTools.Method(Client("Ui.Hud.OverviewCraftTab"),"Draw");
        }
        static IReadOnlyDictionary<string,IReadOnlyList<CraftOptionView>> Options(WorldSnapshot snapshot) {
            if(Fieldwork.WorkshopMember is not {} member || member.HallOptions.Count==0) return snapshot.Crafts;
            var merged=new Dictionary<string,IReadOnlyList<CraftOptionView>>(snapshot.Crafts,StringComparer.Ordinal);
            foreach(var pair in member.HallOptions) merged[pair.Key]=pair.Value;
            return merged;
        }
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) {
            var getter=AccessTools.PropertyGetter(typeof(WorldSnapshot),nameof(WorldSnapshot.Crafts));
            foreach(var op in instructions) {
                if(op.Calls(getter)) {
                    op.opcode=OpCodes.Call;
                    op.operand=AccessTools.Method(typeof(Recipes),nameof(Options));
                }
                yield return op;
            }
        }
    }

    // Stock crafting commands identify a faction, but no individual worker. Route hall
    // orders through the same validated, seat-owned command used by Resume.
    internal static Intent? Order(AudienceReply member,string site,SimCommand command) {
        if(!site.StartsWith(Prefix,StringComparison.Ordinal) || !member.HallMachines.TryGetValue(site,out var machine) ||
            machine.Craft is not {} craft || !Path.Stations.TryGetValue(machine.Record,out var recipes)) return null;
        var order=new Intent(member.Player,Move.HallBatch,0){
            Tick=command.Tick,Bench=site[Prefix.Length..],Nature=(ulong)craft.QueueRevision
        };
        switch(command) {
            case QueueCraft add when member.HallOptions.TryGetValue(site,out var choices) &&
                choices.FirstOrDefault(o=>o.Key==add.Option && o.Unlocked) is {} option:
                int product=Array.Find(recipes,i=>Path.MedicineId(i)==option.Product?.Record || Path.MedicineId(i)==option.Key);
                return product==0?null:order with {Page=product,Trim=add.Count};
            case CancelCraft cancel:
                return order with {Page=100,Destination=cancel.Index};
            case MoveCraft move when (move.ExpectedRevision==null || move.ExpectedRevision==craft.QueueRevision) &&
                craft.Queue.Select(row=>row.Key).SequenceEqual(move.Expected):
                return order with {Page=101,Destination=move.From,Cloth=move.To};
            case RepeatCrafts repeat:
                return order with {Page=102,Destination=repeat.Repeat?1:0};
            default: return null;
        }
    }

    [HarmonyPatch]
    static class Commands {
        static MethodBase TargetMethod()=>AccessTools.Method(Client("PlayerInterface"),"Say");
        static bool Prefix(ref SimCommand __0) {
            string? site=__0 switch {
                QueueCraft q=>q.Site, CancelCraft c=>c.Site, MoveCraft m=>m.Site, RepeatCrafts r=>r.Site, _=>null
            };
            if(site==null || !site.StartsWith(HallCraft.Prefix,StringComparison.Ordinal) ||
                Fieldwork.WorkshopMember is not {} member || !member.HallMachines.ContainsKey(site)) return true;
            if(Order(member,site,__0) is not {} order) return false;
            __0=order;
            return true;
        }
    }
}
