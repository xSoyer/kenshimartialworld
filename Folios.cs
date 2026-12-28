using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Simulation;
using Meitou.Simulation.Items;

namespace FourGates;

// A custom book carries the entire immutable design in its native item tag.
// World books have stable, individually named records even outside the journal.
static class Folios
{
    internal const string Prefix="murim-folio-";
    static readonly Dictionary<string,(Design? art,int page)> records=new();
    internal static IEnumerable<string> Records=>records.Keys;
    internal static string Fragment(int i)=>"murim-fragment-"+Order.All[i].Code;
    static readonly Dictionary<string,Design> fragments=new();
    static readonly Dictionary<string,(int ruin,int tale)> papers=Afterfall.Leaves.ToDictionary(x=>PaperId(x.town),
        x=>(Array.FindIndex(Path.Inheritances,r=>r.town==x.town),Array.FindIndex(Afterfall.Tales,t=>t.Town==x.town)));
    internal static string PaperId(string town)=>"murim-road-leaf-"+town.Split('-')[0];
    internal static bool Paper(string key)=>papers.ContainsKey(key);
    internal static IEnumerable<string> Studiable=>Records.Concat(fragments.Keys).Concat(papers.Keys);
    internal static void RecordPaper(Disciple d,string key) {
        if(!papers.TryGetValue(key,out var p)) return;
        if(p.ruin>=0) d.Rubbings|=1L<<p.ruin;
        if(p.tale>=0) {
            d.Tale=p.tale;
            d.Inscriptions|=1<<p.tale;
            d.Transcripts|=1<<p.tale;
        }
    }
    internal static void RecordStudy(Disciple d,Inventory? bag,Design art,int page) {
        if(bag?.All().FirstOrDefault(i=>Read(i)==(art,page)) is {} item) RecordPaper(d,item.Record);
    }
    internal static bool Matches(string key,Design art)=>fragments.TryGetValue(key,out var match) && match==art;
    static Folios() {
        for(int i=0;i<Order.All.Length;i++) fragments.Add(Fragment(i),Order.All[i].Signature);
        for(int p=1;p<=4;p++) {
            foreach(var s in Order.All) records.Add(Prefix+s.Code+"-"+p,(s.Signature,p));
            records.Add(Prefix+"school-"+p,(null,p));
        }
        // Append to preserve the indices of existing manuscript recipes.
        foreach(var tale in Afterfall.Tales.Where(x=>x.Lost!=null))
            for(int p=1;p<=4;p++) records.Add(Record(tale.Art,p),(tale.Art,p));
        foreach(var book in Disciplines.All)
            for(int p=1;p<=4;p++) records.Add(Record(book.Art,p),(book.Art,p));
    }
    internal static IEnumerable<FcsRecord> Create(GameDatabase db) {
        if(db.Find(Art.Book) is not {} book) yield break;
        foreach(var (key,spec) in fragments) {
            var fragment=book.ToFcsRecord();
            fragment.StringId=key;
            InventoryArt.Written(fragment,"torn",.2f);
            fragment.Name=spec.Name+" - Torn scroll";
            fragment.Strings["description"]="A Skeleton traced the missing strokes in the air. 'I remember the lesson. I wish I could remember whose hands these were.'\n\nRight-click to study page 1. At a Martial Writing Desk, queue "+spec.Name+" page 3 with a Book. Carry this scroll and an Ancient Science Book. A Third-rate or higher Skeleton who knows page 1 and has Robotics 40 can recall the missing strokes without the Ancient Science Book. A guiding First-rate or higher Skeleton master skilled in this art can also supply the memory.";
            fragment.Ints["value"]=240;
            yield return fragment;
        }
        foreach(var (key,(art,page)) in records) {
            var row=book.ToFcsRecord();
            row.StringId=key;
            InventoryArt.Written(row,(art==null?"school":"folio")+page,.5f);
            row.Name=(art?.Name??"School manuscript")+" - Page "+page;
            row.Strings["description"]="Right-click to study for one hour. This page includes all earlier lessons. A copy costs one Book."+
                (art!=null && Depth.School(art) is {} t?" "+Design.Labels[art.Focus]+". "+t.Guide+"."+
                    (page==4?" At Transcendence, Automatic mode can follow an opening move with "+t.Move+". "+t.Effect+".":""):"");
            if(art!=null && Afterfall.Tales.FirstOrDefault(x=>x.Lost==art) is {} tale)
                row.Strings["description"]+=" "+tale.Origin+" / "+Design.Labels[art.Focus]+". "+tale.Last;
            if(art!=null) {
                row.Strings["description"]+=" "+Disciplines.Label(Disciplines.Grade(art))+".";
                if(Disciplines.Find(art) is {} discipline) {
                    string origin=discipline.Sect==""?"Independent":Order.All.First(s=>s.Code==discipline.Sect).Name;
                    row.Strings["description"]+=$" {origin} / {discipline.Style} / {Design.Labels[art.Focus]} up to +{art.Cap}%.";
                }
            }
            row.Ints["value"]=120*page;
            yield return row;
        }
    }
    static string? LostKey(Design art)=>Afterfall.Tales.FirstOrDefault(x=>x.Lost==art) is {} tale?"lost-"+tale.Town.Split('-')[0]:null;
    internal static string Record(Design art,int page)=>Prefix+(Order.All.FirstOrDefault(x=>x.Signature==art)?.Code??LostKey(art)??Disciplines.Find(art)?.Key??"school")+"-"+page;
    internal static bool Template(string item,out Design? art,out int page) {
        bool exists=records.TryGetValue(item,out var info);
        (art,page)=info;
        return exists;
    }
    internal static void Mark(ItemInstance item,Design art) {
        if(records[item.Record].art==null) item.SetTag("fourgates",$"{(char)('A'+art.Focus)}{art.Power}{art.Form}{art.Name}");
    }
    internal static (Design? art,int page) Read(ItemInstance item) {
        if(item.Quantity<=0) return default;
        if(papers.TryGetValue(item.Record,out var paper)) {
            if(paper.ruin>=0) return (Path.Teaching(paper.ruin),Path.Inheritances[paper.ruin].page);
            var t=Afterfall.Tales[paper.tale];
            return (t.Art,t.Page);
        }
        if(fragments.TryGetValue(item.Record,out var fragment)) return (fragment,1);
        if(!records.TryGetValue(item.Record,out var info)) return default;
        if(info.art!=null) return info;
        string tag=item.TagOf("fourgates");
        if(tag.Length is <4 or >27) return default;
        var art=new Design(tag[3..],tag[0]-'A',tag[1]-'0',tag[2]-'0');
        return art.Valid?(art,info.page):default;
    }
    internal static bool Has(Inventory? bag,Design art,int page)=>
        bag?.All().Any(i=>Read(i)==(art,page))==true;
    internal static void Hash(ref StateHasher h,Design? a) {
        h.Add(a!=null);
        if(a==null) return;
        h.Add(a.Focus); h.Add(a.Power); h.Add(a.Form);
        h.Add(a.Name.Length); foreach(char c in a.Name) h.Add((int)c);
    }
}

sealed record Shelf(Design Art,int Pages,int Drills,int Carried,int Due,bool Equipped,int Common=-1);
sealed partial class Disciple
{
    // Signature is the combat selection. Lineage is the current school's curriculum.
    // Keep the hot combat fields on the disciple. Archive them only on a selection change.
    public Design? Lineage;
    internal readonly Dictionary<Design,(int pages,int drills)> Archive=new();
    internal readonly Dictionary<Design,int> Distributed=new();
    public int Entitled=>Standing==4 || Personal || NpcOffice>=5?4:Standing;
    public (int pages,int drills) Progress(Design art)=>Signature==art?(Pages,Drills):Archive.GetValueOrDefault(art);
    public void Select(Design art) {
        if(Signature==art) return;
        if(Signature is {} old) Archive[old]=(Pages,Drills);
        (Pages,Drills)=Archive[art]; Archive.Remove(art);
        Signature=art;
        if(Equipped==Design.Slot) { Equipped=-1; MirrorUntil=0; }
    }
    public void LearnPage(Design art,int page) {
        var prior=Progress(art);
        if(page<=prior.pages) return;
        if(Forgotten.Remove(art,out var saved)) prior.drills=saved;
        if(Signature==art) Pages=page;
        else if(Signature==null) { Archive.Remove(art); Signature=art; Pages=page; Drills=prior.drills; }
        else Archive[art]=(page,prior.drills);
    }
    public int Due(Design art) {
        int sent=Distributed.GetValueOrDefault(art);
        if(Lineage==art) return ((1<<Entitled)-1)&~sent;
        foreach(var course in Disciplines.Curriculum(this))
            if(course.Art==art && Standing>=course.Standing)
                return (1<<(Entitled-1))&~sent;
        return 0;
    }
    internal bool Outstanding {
        get {
            if(Lineage==null) return false;
            if(Due(Lineage)!=0) return true;
            foreach(var course in Disciplines.Curriculum(this)) if(Due(course.Art)!=0) return true;
            return false;
        }
    }
    public readonly Dictionary<Design,int> Forgotten=new();
    public void WriteLibrary(BinaryWriter b) {
        b.Write(Lineage!=null); Lineage?.Write(b);
        b.Write(Forgotten.Count);
        foreach(var (a,n) in Forgotten) { a.Write(b); b.Write(n); }
        b.Write(Archive.Count);
        foreach(var (a,p) in Archive) { a.Write(b); b.Write(p.pages); b.Write(p.drills); }
        b.Write(Distributed.Count);
        foreach(var (a,mask) in Distributed) { a.Write(b); b.Write(mask); }
    }
    public void ReadLibrary(BinaryReader b) {
        if(b.ReadBoolean()) Lineage=Design.Read(b);
        int count=b.ReadInt32();
        if(count is <0 or >100000) throw new InvalidDataException();
        for(int i=0;i<count;i++) {
            var a=Design.Read(b); int n=b.ReadInt32();
            if(n<0 || n>a.Goal(4) || !Forgotten.TryAdd(a,n)) throw new InvalidDataException("Invalid practice history");
        }
        count=b.ReadInt32();
        if(count is <0 or >100000) throw new InvalidDataException();
        for(int i=0;i<count;i++) {
            var art=Design.Read(b); int pages=b.ReadInt32(),drills=b.ReadInt32();
            if(art==Signature || pages is <1 or >4 || drills<0 || drills>art.Goal(4) || !Archive.TryAdd(art,(pages,drills)))
                throw new InvalidDataException("Invalid archived art");
        }
        count=b.ReadInt32();
        if(count is <0 or >100000) throw new InvalidDataException();
        for(int i=0;i<count;i++) {
            var art=Design.Read(b); int mask=b.ReadInt32();
            if(mask is <1 or >15 || !Distributed.TryAdd(art,mask)) throw new InvalidDataException("Invalid manual issue");
        }
    }
    internal void HashLibrary(ref StateHasher h) {
        Folios.Hash(ref h,Lineage);
        h.Add(Forgotten.Count);
        foreach(var (a,n) in Forgotten) { Folios.Hash(ref h,a); h.Add(n); }
        h.Add(Archive.Count);
        foreach(var (a,p) in Archive) { Folios.Hash(ref h,a); h.Add(p.pages); h.Add(p.drills); }
        h.Add(Distributed.Count);
        foreach(var (a,m) in Distributed) { Folios.Hash(ref h,a); h.Add(m); }
    }
}

sealed partial class Path
{
    static Shelf[] Books(World w,CharacterId id,Disciple d) {
        var carried=new Dictionary<Design,int>();
        if(w.Characters.Cold(id.Slot)?.Inventory is {} bag)
            foreach(var item in bag.All()) {
                var (art,p)=Folios.Read(item);
                if(art!=null) carried[art]=carried.GetValueOrDefault(art)|(1<<(p-1));
            }
        var list=new List<Shelf>();
        var seen=new HashSet<Design>();
        void Add(Design? a) {
            if(a==null || !seen.Add(a)) return;
            var progress=d.Progress(a);
            list.Add(new(a,progress.pages,progress.drills,carried.GetValueOrDefault(a),d.Due(a),
                d.HasArt(Design.Slot,a)));
        }
        Add(d.Lineage); Add(d.Signature);
        foreach(var course in Disciplines.Curriculum(d)) if(d.Due(course.Art)!=0) Add(course.Art);
        foreach(var a in d.Archive.Keys) Add(a);
        foreach(var a in carried.Keys) Add(a);
        // A view-only identity distinguishes the six legacy slots from custom designs.
        // Commands use the numeric slot, never this display value.
        var physical=new int[Art.All.Length];
        if(w.Characters.Cold(id.Slot)?.Inventory is {} inventory)
            foreach(var item in inventory.All())
                if(item.Quantity>0 && Manuals.Index.TryGetValue(item.Record,out var m))
                    physical[m.art]|=1<<(m.page-1);
        for(int i=0;i<Art.All.Length;i++)
            if(d.CommonPages(i)>0 || physical[i]!=0)
                list.Add(new(new Design(Art.All[i].Name,-1,1,i),d.CommonPages(i),d.Uses[i],physical[i],0,d.HasArt(i),i));
        return list.ToArray();
    }
    static bool GivePage(World w,Inventory bag,Design art,int page) {
        var copy=Places(w)?.Items.Create(Folios.Record(art,page));
        if(copy==null) return false;
        Folios.Mark(copy,art);
        return bag.Add(copy);
    }
    internal static bool IssuePages(World w,Inventory? bag,Disciple d,Design? requested=null) {
        if(d.Lineage is not {} signature || !d.Outstanding) return true;
        if(bag==null) return false;
        bool Issue(Design a,bool currentOnly=false) {
            int due=d.Due(a);
            for(int p=currentOnly?d.Entitled:1;p<=d.Entitled;p++) {
                int bit=1<<(p-1);
                if((due&bit)==0) continue;
                if(!GivePage(w,bag,a,p)) return false;
                d.Distributed[a]=d.Distributed.GetValueOrDefault(a)|bit;
            }
            return true;
        }
        // Extra courses are opt-in for players. Keep automatic promotions
        // from filling a pack before the signature and robe have been issued.
        if(!d.Npc) return Issue(requested??signature);
        // An elder may only have room for a few books. Issue each current
        // cumulative edition first. Back copies stay due until they fit.
        if(!Issue(signature,true)) return false;
        foreach(var course in Disciplines.Curriculum(d)) if(!Issue(course.Art,true)) return false;
        return Issue(signature);
    }
    string Forget(World w,CharacterId id,Disciple d,Intent cmd) {
        bool equipped;
        if(cmd.Action==Move.ForgetSignature) {
            if(cmd.Design is not {} art || d.Progress(art).pages==0) return "Unknown discipline.";
            d.ClearTactic(Design.Slot,art);
            d.Forgotten[art]=d.Progress(art).drills;
            equipped=d.HasArt(Design.Slot,art); if(equipped) d.ToggleArt(Design.Slot,art);
            if(d.Signature==art) { d.Signature=null; d.Pages=0; d.Drills=0; }
            else d.Archive.Remove(art);
        } else {
            if((uint)cmd.Page>=Art.All.Length || (d.Learned&(1<<cmd.Page))==0) return "Unknown discipline.";
            equipped=d.HasArt(cmd.Page); if(equipped) d.ToggleArt(cmd.Page);
            d.ClearTactic(cmd.Page,null);
            d.Learned&=~(1<<cmd.Page);
            d.CommonCaps=(ushort)(d.CommonCaps&~(3<<(2*cmd.Page)));
        }
        if(equipped) Art.Apply(w,id,d);
        return "Art forgotten. Relearn it to recover prior training.";
    }
    string ManualAction(World w,CharacterId id,Disciple d,Intent cmd) {
        if(cmd.Design is not {Valid:true} a || cmd.Page is <1 or >4) return "Select a manual.";
        var bag=w.Characters.Cold(id.Slot)?.Inventory;
        int p=cmd.Page;
        var known=d.Progress(a);
        if(cmd.Action==Move.ClaimPages) {
            if(d.Due(a)==0) return "No pages due.";
            if(d.Censured(w)) return "Your library privileges are suspended.";
            return IssuePages(w,bag,d,a)?"Manuals collected.":"Make room and collect again.";
        }
        if(cmd.Action==Move.StudyPage) {
            if(p<=known.pages) return "Already studied.";
            if(!d.CanLearn(a)) return d.Full;
            if(!Folios.Has(bag,a,p)) return "Carry this page to study it.";
            if(id==Owner) return "Stand still outside combat to study.";
            if(gathering.ContainsKey(id) || lessons.ContainsKey(id) || !WorkOrder.Begin(w,id,WorkOrder.Study))
                return "Finish the current task before studying.";
            StopPractice(w,id);
            lessons[id]=new(p,w.GameHours+1,CharacterId.None,a);
            return "Keep the manual and remain still for one hour.";
        }
        return StartDesk(w,id,d,p,a);
    }
}
