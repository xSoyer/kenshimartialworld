using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Collections.Generic;
using Meitou.Simulation;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;

namespace FourGates;

sealed record SchoolDesk(bool Lead,bool Manage,string Rules,string Funds,string Member,string Drill,
    string Branches,string Target,bool CanAssign,bool Closed,string LastHall);
sealed class Charter {
    internal int Cats,Gate,Drill;
    internal bool Delegate;
    internal readonly List<string> Halls=new();
    internal readonly SortedDictionary<ulong,int> Lessons=new();
    internal static readonly string[] Gates={"Open exam","Talent 3+","Third-rate+"};
    internal static readonly string[] Forms={"Mixed","Weapon or fists","Footwork","Conditioning"};
    internal bool Accepts(Disciple d)=>Gate switch {1=>d.Trait(0)>=3,2=>d.Rank>=1,_=>true};
    internal int Course(ulong key)=>Lessons.GetValueOrDefault(key,Drill);
    internal void Write(BinaryWriter b) {
        b.Write(Cats);b.Write(Gate);b.Write(Drill);b.Write(Delegate);
        b.Write(Halls.Count);foreach(var hall in Halls)b.Write(hall);
        b.Write(Lessons.Count);foreach(var (id,mode) in Lessons){b.Write(id);b.Write(mode);}
    }
    internal static Charter Read(BinaryReader b) {
        var p=new Charter{Cats=b.ReadInt32(),Gate=b.ReadInt32(),Drill=b.ReadInt32(),Delegate=b.ReadBoolean()};
        if(p.Cats is <0 or >100000000 || (uint)p.Gate>=Gates.Length || (uint)p.Drill>=Forms.Length)
            throw new InvalidDataException("Invalid school policy");
        int count=b.ReadInt32();
        if((uint)count>3) throw new InvalidDataException("Invalid branch count");
        for(int i=0;i<count;i++){
            string hall=b.ReadString();
            if(hall.Length is 0 or >1024 || p.Halls.Contains(hall)) throw new InvalidDataException("Invalid branch");
            p.Halls.Add(hall);
        }
        count=b.ReadInt32();
        if((uint)count>100000) throw new InvalidDataException("Invalid lesson count");
        for(int i=0;i<count;i++) {
            ulong key=b.ReadUInt64();int mode=b.ReadInt32();
            if(key==0 || (uint)mode>=Forms.Length || !p.Lessons.TryAdd(key,mode))
                throw new InvalidDataException("Invalid pupil");
        }
        return p;
    }
}

sealed partial class Path {
    readonly SortedDictionary<string,Charter> charters=new(StringComparer.Ordinal);
    void WriteCharters(BinaryWriter b) {
        b.Write(charters.Count);
        foreach(var (key,policy) in charters){b.Write(key);policy.Write(b);}
    }
    void ReadCharters(BinaryReader b,bool extended) {
        charters.Clear();
        if(!extended)return;
        int count=b.ReadInt32();
        if((uint)count>100000)throw new InvalidDataException("Invalid charter count");
        for(int i=0;i<count;i++){
            var key=b.ReadString();
            if(!Disciple.IsHome(key)||!charters.TryAdd(key,Charter.Read(b)))throw new InvalidDataException("Invalid charter");
        }
    }
    void HashCharters(ref StateHasher h){
        foreach(var (key,p) in charters){
            h.Add(Disciple.HomeIndex(key));h.Add(p.Cats);h.Add(p.Gate);h.Add(p.Drill);h.Add(p.Delegate);
            h.Add(p.Halls.Count);foreach(var hall in p.Halls){h.Add(hall.Length);foreach(char c in hall)h.Add((int)c);}
            h.Add(p.Lessons.Count);foreach(var (k,v) in p.Lessons){h.Add(k);h.Add(v);}
        }
    }
    bool AcceptsStudent(string key,Disciple d)=>!charters.TryGetValue(key,out var p)||p.Accepts(d);
    int ScheduledDrill(Disciple d,ulong key,double time) {
        int drill=d.HomeSchool && charters.TryGetValue(d.SectId,out var p)?p.Course(key):0;
        return drill==0?ExerciseFor(key,time):9+drill;
    }
    IEnumerable<Fixture> BranchHalls(World w,PopulationData data,Disciple d) {
        if(!d.HomeSchool || !charters.TryGetValue(d.SectId,out var p))yield break;
        int owner=HomeFaction(w,d);
        if(owner<0 && d.SectId=="player") owner=data.PlayerFactionOf(w);
        if(owner<0)yield break;
        foreach(string key in p.Halls)
            if(w.Fixtures.Find(key) is {} f && OwnDummy(data,f,owner))yield return f;
    }
    Fixture? LocalHall(World w,CharacterId id,Disciple d,PopulationData data) {
        var best=TrainingHall(w,d,data);
        if(!d.HomeSchool || !charters.ContainsKey(d.SectId))return best;
        var here=At(w,id);var room=w.Sight.BuildingOf(id.Slot);
        if(best!=null && best.Building==room)return best;
        foreach(var f in BranchHalls(w,data,d)){
            if(f.Building==room)return f;
            if(best==null || Vector3.DistanceSquared(here,f.Position)<Vector3.DistanceSquared(here,best.Position))best=f;
        }
        return best;
    }
    static bool Steward(Disciple d,Charter p)=>d.Acting || d.Standing==4 || p.Delegate && (d.Instructor || d.Heir || d.NpcOffice>=4);
    SchoolDesk? DeskFor(World w,CharacterId id,Disciple d) {
        if(!d.HomeSchool || HomeHead(d) is not {} leader)return null;
        var p=charters.TryGetValue(d.SectId,out var policy)?policy:new Charter();
        var roster=Roster(d);
        var member=roster.Length==0?default:roster[d.RosterIndex%roster.Length];
        var who=w.LastingIds.Find(new LastingId(member.Key));
        string name=member.Key==0?"No other members":w.Characters.IsAlive(who)?w.Characters.NameOf(who):"Away";
        string school=Charter.Forms[p.Drill],course=Charter.Forms[p.Course(member.Key)];
        bool ok=!d.Censured(w) && !d.Captive;
        return new(ok && d.Standing==4,ok && Steward(d,p),
            (leader.Closed?"Closed":Charter.Gates[p.Gate])+"   /   "+school+"   /   "+(p.Delegate?"Officers delegated":"Leader only"),
            $"Treasury  {p.Cats:N0} cats     /     Your merit  {d.Deeds}",
            name+(member.Value==null?"":"   /   "+member.Value.Office+"   /   "+member.Value.MeritSummary),
            course+(p.Lessons.ContainsKey(member.Key)?" (assigned)":" (school)")+"   /   Your drill  "+Charter.Forms[p.Course(w.Characters.Cold(id.Slot)!.LastingId.Value)],
            $"Branches  {p.Halls.Count}/3   /   Register near a separate indoor dummy",
            member.Key.ToString(System.Globalization.CultureInfo.InvariantCulture),member.Value is {Standing:>=1 and <=3},leader.Closed,p.Halls.LastOrDefault()??"");
    }
    internal string Govern(World w,CharacterId id,Disciple d,Intent cmd){
        if(!d.HomeSchool || d.SectId!=SchoolKey(w,id) || d.Captive || d.Censured(w) || HomeHead(d) is not {} leader)
            return "Current members in good standing only.";
        var p=charters.TryGetValue(d.SectId,out var policy)?policy:new Charter();
        int op=cmd.Page;
        if(op==9)return ExerciseOrder(w,id,d,ScheduledDrill(d,w.Characters.Cold(id.Slot)!.LastingId.Value,w.GameHours)-9);
        if(!Steward(d,p) || (d.Standing!=4 && op is not (0 or 1 or 2 or 3)))return "The leader must authorize this order.";
        string Done(string message){charters[d.SectId]=p;return message;}
        if(op==0) {leader.Closed=!leader.Closed;return leader.Closed?"Admissions suspended.":"Admissions resumed.";}
        if(op==1){p.Gate=(p.Gate+1)%3;return Done("Entrance rule / "+Charter.Gates[p.Gate]);}
        if(op==2){p.Drill=(p.Drill+1)%4;return Done("School drill / "+Charter.Forms[p.Drill]);}
        if(op==4){p.Delegate=!p.Delegate;return Done(p.Delegate?"Instructors and heirs may set drills and admissions.":"Only the leader may issue orders.");}
        if(op is 3 or 5){
            var roster=Roster(d);
            if(roster.Length==0)return "No disciples.";
            var (key,n)=roster[d.RosterIndex%roster.Length];
            if(key.ToString(System.Globalization.CultureInfo.InvariantCulture)!=cmd.ExamId || n.Standing is <1 or >3 || n.Censured(w))
                return "Roster changed or disciple unavailable. Review the selection.";
            if(op==3){
                int mode=p.Lessons.GetValueOrDefault(key,-1)+1;
                if(mode>=4)p.Lessons.Remove(key);else p.Lessons[key]=mode;
                return Done(mode>=4?"Following school drills.":"Assigned / "+Charter.Forms[mode]);
            }
            if(!d.GiveMerit(n,5))return "You need 5 personal merit to transfer.";
            return "Transferred 5 merit. Council service stays with the earner.";
        }
        if(op is 6 or 7){
            var wallet=w.Players.Of(Clan(w,id));
            if(wallet==null)return "Clan account unavailable.";
            if(op==6){
                if(wallet.Money<1000 || p.Cats>99999000)return "Deposit unavailable. Need 1,000 cats and treasury room.";
                wallet.Money-=1000;p.Cats+=1000;return Done("Deposited 1,000 cats.");
            }
            if(p.Cats<1000 || wallet.Money>long.MaxValue-1000)return "Withdrawal unavailable.";
            p.Cats-=1000;wallet.Money+=1000;return Done("Withdrew 1,000 cats.");
        }
        if(op==8 && Places(w) is {} data) {
            if(leader.Headquarters=="")return "Register your main hall first.";
            var here=At(w,id);
            var f=w.Fixtures.All.Where(x=>OwnDummy(data,x,Clan(w,id)) && Vector3.DistanceSquared(x.Position,here)<=10000)
                .MinBy(x=>Vector3.DistanceSquared(x.Position,here));
            if(f==null || f.Id.Length is 0 or >1024)return "Stand beside an indoor training dummy your faction owns.";
            if(f.Id==leader.Headquarters || w.Fixtures.Find(leader.Headquarters)?.Building==f.Building ||
                p.Halls.Contains(f.Id) || BranchHalls(w,data,d).Any(h=>h.Building==f.Building))
                return "This building is already registered.";
            if(p.Halls.Count>=3 || p.Cats<2000)return "Requires an open branch slot and 2,000 treasury cats.";
            p.Cats-=2000;p.Halls.Add(f.Id);localSurvey=null;
            return Done("Branch registered. Admissions, instruction, meals and reporting available.");
        }
        if(op==10 && p.Halls.Count>0){
            if(cmd.Bench!=p.Halls[^1])return "Branch list changed. Review before closing.";
            p.Halls.RemoveAt(p.Halls.Count-1);localSurvey=null;
            return Done("Last branch closed. Building and residents retained.");
        }
        return "No applicable school order.";
    }
}
