using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Collections.Generic;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Factions;

namespace FourGates;

// One outstanding field mission per disciple, independent of examinations,
// rank duties and paid work for foreign cities.
sealed class FieldDuty {
    internal const int Herbs=18,Hunt=19,Escort=20,Report=21,Cancel=22,Tonic=23;
    // Stable page numbers double as saved duty kinds. The original four keep their IDs.
    internal const int CircuitRide=29,Shield=30,Champion=31,Archive=32,Scout=33,Refuge=34,
        BreakChains=35,Rebuild=36,Rescue=37,Contraband=38;
    internal sealed record Brief(string Code,string Order,int Reward,string Supply="",int Units=0);
    static readonly Brief[] briefs={
        new("court","Inspect the trade road. Visit Heng, then Stoat.",12),
        new("sun","Visit the frontier garrison at Sun Shield.",9),
        new("iron","Win a scored challenge against a peer or higher realm.",12),
        new("scroll","Donate one Ancient Science Book to the archive.",18,Art.Ancient,1),
        new("shadow","Scout Heft in Sneak mode, then leave the city.",10),
        new("reed","Supply the safehouse. Deliver three Dried Meat.",6,"42334-changes_otto.mod",3),
        new("chain","Defeat a hostile Black Ledger slaver or Chain Hound.",14),
        new("wheel","Repair the relay. Deliver two Electrical Components.",8,"42164-gamedata.base",2),
        new("mist","Give first aid to two different wounded people.",10),
        new("eclipse","Smuggle in one stolen Book bearing a theft mark.",10,Art.Book,1)
    };
    internal static bool Special(int page)=>page is >=CircuitRide and <=Contraband;
    internal static int ForSect(string id) {
        var code=Array.Find(Order.All,s=>s.Id==id)?.Code;
        int index=Array.FindIndex(briefs,b=>b.Code==code);
        return index<0?0:CircuitRide+index;
    }
    internal static Brief Details(int page)=>briefs[page-CircuitRide];
    internal static string Offer(int page)=>$"{Details(page).Order} (+{Details(page).Reward} merit)";
    internal static int Goal(int kind)=>kind switch {
        CircuitRide or Scout or Rescue=>2,Shield or Champion or BreakChains=>1,
        Hunt or Tonic=>3,Herbs=>10,_=>0
    };
    internal string SpecialStatus=>Kind switch {
        Rescue when Count<2=>$"First aid {Count}/2. Treat different people.",
        CircuitRide when Count==1=>"Heng inspected. Continue to Stoat.",
        Scout when Count==1=>"Heft scouted. Leave the city.",
        _=>Goal(Kind)>0 && Count==Goal(Kind)?"Complete. Report to your sect.":Details(Kind).Order
    };
    internal void Aid(ulong patient) {
        if(Kind==Rescue && patient!=0 && Count<2 && !Marks.Contains(patient)) Marks[Count++]=patient;
    }
    internal void Visit(string town,bool sneaking) {
        if(Kind==CircuitRide && Count<2 && town==(Count==0?"1074-gamedata.base":"2601-gamedata.base")) Count++;
        if(Kind==Shield && town=="55657-rebirth.mod") Count=1;
        if(Kind==Scout && Count==0 && sneaking && town==Order.All[0].Seat.town) Count=1;
        else if(Kind==Scout && Count==1 && town!=Order.All[0].Seat.town) Count=2;
    }
    internal int Kind,Count,City=-1;
    internal readonly ulong[] Marks=new ulong[3];
    internal bool Delivered;
    internal double Next;
    internal int Merit=>Special(Kind)?Details(Kind).Reward:Kind switch {Tonic=>8,Herbs=>6,Hunt=>10,Escort=>15,_=>0};
    internal void Clear(double next=0) {
        Kind=Count=0; City=-1; Delivered=false; Next=next; Array.Clear(Marks);
    }
    internal void Write(BinaryWriter b) {
        b.Write(Kind); b.Write(Count); b.Write(City); b.Write(Delivered); b.Write(Next);
        foreach(var key in Marks) b.Write(key);
    }
    internal void Read(BinaryReader b) {
        Kind=b.ReadInt32(); Count=b.ReadInt32(); City=b.ReadInt32(); Delivered=b.ReadBoolean(); Next=b.ReadDouble();
        for(int i=0;i<3;i++) Marks[i]=b.ReadUInt64();
        if((!Special(Kind) && Kind is not (0 or Herbs or Hunt or Escort or Tonic)) || !double.IsFinite(Next) || Next<0 ||
           Count<0 || Count>Goal(Kind) ||
           (Kind==Escort?(uint)City>=Order.All.Length:City!=-1 || Delivered) ||
           Marks.Where(x=>x!=0).Distinct().Count()!=(Kind is Hunt or Rescue?Count:0))
            throw new InvalidDataException("Invalid sect field mission");
    }
    internal void Hash(ref StateHasher h) {
        h.Add(Kind); h.Add(Count); h.Add(City); h.Add(Delivered); h.Add(Next);
        foreach(var key in Marks) h.Add(key);
    }
}

sealed partial class Disciple {
    internal readonly FieldDuty Field=new();
    internal int FieldCredit(int kind) {
        if(!Mission || Standing is not (1 or 2) || (Array.Find(Order.All,o=>o.Id==SectId)?.Custom.Mission!=kind && !(FieldDuty.Special(kind) && FieldDuty.ForSect(SectId)==kind))) return 0;
        int before=Contacts;
        for(int i=0;i<3;i++) Contact();
        return Contacts-before;
    }
}

sealed partial class Path {
    const string Convoy="fourgates-supply-caravan";
    static string TagOf(ulong key)=>Convoy+"-"+key;
    internal static void CaravanData(ModDataContext context) {
        if(context.Data.Find("51760-rebirth.mod") is not {} source || source.GetBool("unique")) return;
        foreach(bool lead in new[]{true,false}) {
            var npc=source.ToFcsRecord();
            npc.StringId=Convoy+(lead?"-factor":"-porter");
            npc.Name=lead?"Caravan Steward":"Supply Porter";
            npc.References.Remove("bounties");
            npc.References["inventory"]=new(){new(lead?Art.Book:MedicineId(0),2,100,0)};
            context.Apply(npc);
        }
        var group=context.Add(Convoy,FcsRecordType.SquadTemplate,"Sect supply caravan");
        group.Bools["dont multiply"]=true;
        group.References["leader"]=new(){new(Convoy+"-factor",1,100,0)};
        group.References["squad"]=new(){new(Convoy+"-porter",2,100,0)};
    }
    static int Carrier(PopulationData p,Disciple d)=>p.Relations.IndexOf(d.HomeSchool?"1229-gamedata.base":d.SectId);
    static int Road(PopulationData p,Vector3 at,Disciple d,int faction) {
        int from=p.TownAt(at),carrier=Carrier(p,d),best=-1;
        if(carrier<0 || p.Relations.IsHostile(carrier,faction)) return -1;
        float distance=float.PositiveInfinity;
        for(int i=0;i<Order.All.Length;i++) {
            var site=SeatOf(p,i);
            if(site==null || site.Index==from || Order.All[i].Id==d.SectId) continue;
            int to=p.FactionOfSite(site.Index);
            if(to<0 || p.Relations.IsHostile(carrier,to) || p.Relations.IsHostile(to,carrier) ||
                p.Relations.IsHostile(to,faction) || p.Relations.IsHostile(faction,to)) continue;
            float gap=Range(site.Position,at);
            if(gap<distance) { best=i; distance=gap; }
        }
        return best;
    }
    static string FieldStatus(Disciple d) {
        var m=d.Field;
        if(FieldDuty.Special(m.Kind)) return m.SpecialStatus;
        return m.Kind switch {
            FieldDuty.Tonic=>$"Reedleaf tonics brewed {m.Count}/3. Bring all 3 to a sect officer.",
            FieldDuty.Herbs=>m.Count<10?$"Herbs harvested {m.Count}/10. Bring 10 Reedleaf or Red mountain roots.":"Bring 10 Reedleaf or Red mountain roots to a sect officer.",
            FieldDuty.Hunt=>m.Count<3?$"Bandits defeated {m.Count}/3. Take down different enemies from Dust Ridge, Red Ford or the Famine Outcasts.":"Report 3 bandits defeated to your sect.",
            FieldDuty.Escort=>m.Delivered?"Caravan delivered. Report to your sect.":$"Lead all 3 caravan members to {CityOf(m.City)}. Stay close.",
            _=>"Ask a sect officer for field work."
        };
    }
    static string FieldDirections(World w,CharacterId id,Disciple d) {
        if(d.Field is not {Kind:FieldDuty.Escort,Delivered:false} m || Places(w) is not {} map ||
           SeatOf(map,m.City) is not {} town || Carriers(w,w.Characters.Cold(id.Slot)!.LastingId.Value) is not {} p)
            return FieldStatus(d);
        var pos=At(w,id);
        var lag=new Vector3(p.Position.X,pos.Y,p.Position.Y);
        if(w.Squads.Find(p.SquadId) is {} squad) {
            float gap=-1;
            foreach(var member in squad.Members) if(w.Characters.IsAlive(member)) {
                var other=At(w,member);
                if(Range(pos,other)>gap) { gap=Range(pos,other); lag=other; }
            }
        }
        return $"{CityOf(m.City)} {Bearing(town.Position-pos)} / Caravan {Bearing(lag-pos)}. Keep all three close.";
    }
    static IEnumerable<(int page,string line)> FieldOptions(World w,CharacterId id,Disciple d,PopulationData map) {
        if(d.Standing is <1 or >3 || d.Censured(w)) yield break;
        var m=d.Field;
        if(m.Kind!=0) {
            yield return (FieldDuty.Report,$"Report sect mission (+{m.Merit} merit)");
            yield return (FieldDuty.Cancel,"Abandon my sect mission.");
            yield break;
        }
        if(m.Next>w.GameHours) { yield return (FieldDuty.Report,$"Sect missions in {Math.Ceiling(m.Next-w.GameHours)}h"); yield break; }
        int unique=d.HomeSchool?0:FieldDuty.ForSect(d.SectId);
        if(unique!=0) yield return (unique,FieldDuty.Offer(unique));
        yield return (FieldDuty.Herbs,"Harvest 10 herbs and deliver 10 leaves or roots (+6 merit)");
        yield return (FieldDuty.Hunt,"Hunt 3 hostile bandits (+10 merit)");
        yield return (FieldDuty.Tonic,"Brew and deliver 3 Reedleaf tonics (+8 merit)");
        int route=Road(map,At(w,id),d,Clan(w,id));
        if(route>=0) yield return (FieldDuty.Escort,$"Escort a supply caravan to {CityOf(route)} (+15 merit)");
    }
    internal string FieldAction(World w,CharacterId id,Disciple d,int choice) {
        if((!Player(w,id) && !residents.ContainsKey(id)) || d.Standing is <1 or >3 || Places(w) is not {} map || !Quiet(w,id))
            return "Only a disciple at rest can take sect work.";
        var m=d.Field;
        var actor=w.Characters.Cold(id.Slot)!;
        ulong key=actor.LastingId.Value;
        if(choice==FieldDuty.Cancel && m.Kind!=0) {
            EndField(w,key,d,w.GameHours+2);
            return "Sect mission abandoned. No merit earned.";
        }
        int faction=map.Relations.IndexOf(d.SectId);
        if(d.Censured(w) || key==0 || (d.HomeSchool?!AtSchool(w,id,d):
            (Player(w,id)?!Member(w,id,faction):faction<0 || actor.Faction!=faction) || !NearOfficer(w,id,faction,out _)))
            return "Report to your own officer or school in good standing.";
        if(choice==FieldDuty.Report) {
            if(m.Kind==0) return m.Next>w.GameHours?$"Return in {Math.Ceiling(m.Next-w.GameHours)} hours.":"No active sect mission.";
            bool formula=false;
            if(FieldDuty.Special(m.Kind)) {
                if(d.HomeSchool || FieldDuty.ForSect(d.SectId)!=m.Kind) return "Report to the issuing sect.";
                var brief=FieldDuty.Details(m.Kind);
                if(m.Count<FieldDuty.Goal(m.Kind)) return FieldStatus(d);
                if(brief.Units>0) {
                    if(actor.Inventory is not {} supplies) return FieldStatus(d);
                    var goods=supplies.All().Where(x=>x.Record==brief.Supply && !x.IsLocked &&
                        (m.Kind!=FieldDuty.Contraband || x.StolenFrom>=0)).ToArray();
                    if(goods.Sum(x=>x.Quantity)<brief.Units) return FieldStatus(d);
                    int left=brief.Units;
                    foreach(var item in goods) {
                        int n=Math.Min(left,item.Quantity);
                        for(int i=0;i<n;i++) if(!supplies.RemoveOne(item)) return FieldStatus(d);
                        left-=n;
                        if(left==0) break;
                    }
                }
            } else if(m.Kind==FieldDuty.Tonic && m.Count==3) {
                if(actor.Inventory is not {} pack || Units(pack,2)<3) return "Bring three Reedleaf tonics.";
                UseUnits(pack,2,3);
                if(!d.Formula && d.Contribution+m.Merit>=15) formula=d.Formula=true;
            } else if(m.Kind==FieldDuty.Herbs && m.Count==10) {
                if(actor.Inventory is not {} bag || Units(bag,0)+Units(bag,1)<10) return "Bring 10 Reedleaf or Red mountain roots in your pack.";
                int leaves=Math.Min(10,Units(bag,0));
                UseUnits(bag,0,leaves); UseUnits(bag,1,10-leaves);
            } else if(!(m.Kind==FieldDuty.Hunt && m.Count==3 || m.Kind==FieldDuty.Escort && m.Delivered)) return FieldStatus(d);
            int reward=m.Merit;
            d.Deeds+=reward; d.TermMerit+=reward;
            int credit=d.FieldCredit(m.Kind);
            EndField(w,key,d,w.GameHours+6);
            return $"Sect mission complete. +{reward} merit. {d.MeritSummary}."+(credit>0?$" Promotion trial +{credit}.":"")+" More work in 6 hours."+(formula?" Golden Marrow formula learned.":"");
        }
        if(m.Kind!=0) return FieldStatus(d);
        if(m.Next>w.GameHours || (FieldDuty.Special(choice)
            ?d.HomeSchool || choice!=FieldDuty.ForSect(d.SectId)
            :choice is not (FieldDuty.Herbs or FieldDuty.Hunt or FieldDuty.Escort or FieldDuty.Tonic))) return "No assignment is available yet.";
        if(choice==FieldDuty.Escort) {
            if(escorts.Contains(key)) ReleaseConvoy(w,key);
            int dest=Road(map,At(w,id),d,Clan(w,id));
            if(dest<0 || w.SystemOf<PopulationSystem>() is not {} pop) return "No safe route.";
            var pos=At(w,id);
            var origin=map.TownAt(pos);
            if(origin<0) origin=map.Sites.MinBy(t=>Range(pos,t.Position))!.Index;
            var centre=new Vector2(pos.X,pos.Z);
            int group=pop.SpawnPlatoon(w,Carrier(map,d),Convoy,origin,centre,30,110,maxMembers:3);
            if(group<0) return "No gathering place nearby. Try outside the hall.";
            var p=w.Platoons.Find(group)!;
            if(p.Size!=3 || !PopulationSystem.HoldPlatoon(w,group,"fourgates",true)) {
                pop.DespawnPlatoon(w,group); return "The caravan could not assemble.";
            }
            p.ModTag=TagOf(key);
            m.City=dest;
            escorts.Add(key);
        }
        m.Kind=choice;
        return FieldStatus(d);
    }
    void HerbsPicked(World w,CharacterId id,int gained) {
        if(Trained(w,id)?.Field is not {Kind:FieldDuty.Herbs,Count:<10} m) return;
        m.Count=Math.Min(10,m.Count+gained);
        if(Player(w,id)) w.Notify(id,$"Sect herbs {m.Count}/10."+(m.Count==10?" Return with the herbs.":""));
    }
    internal void HuntCredit(World w,CharacterId killer,CharacterId victim) {
        if(!w.Characters.IsAlive(killer) || (!Player(w,killer) && !residents.ContainsKey(killer)) || Trained(w,killer) is not {Field:{Kind:FieldDuty.Hunt or FieldDuty.BreakChains,Count:<3} m} ||
            victim.IsNone || w.Characters.Cold(victim.Slot) is not {IsPlayer:false,IsImprisoned:false,Animal:null} c ||
            c.SlaveState==1 || !c.CarriedBy.IsNone || Places(w) is not {} map ||
            !map.Relations.IsHostile(c.Faction,w.Characters.Cold(killer.Slot)!.Faction)) return;
        if(m.Kind==FieldDuty.BreakChains) {
            if(m.Count==0 && map.FactionId(c.Faction) is "1084-gamedata.base" or "54587-rebirth.mod") {
                m.Count=1;
                if(Player(w,killer)) w.Notify(killer,"Slaver defeated. Report to Broken Chain.");
            }
            return;
        }
        if(!Brigand(map.FactionId(c.Faction))) return;
        ulong mark=c.LastingId.Value;
        if(mark==0 || m.Marks.Contains(mark)) return;
        m.Marks[m.Count++]=mark;
        if(Player(w,killer)) w.Notify(killer,$"Bandits defeated {m.Count}/3."+(m.Count==3?" Return to your sect.":""));
    }
    readonly SortedSet<ulong> escorts=new();
    static Platoon? Carriers(World w,ulong key) {
        var tag=TagOf(key);
        return w.Platoons.All.FirstOrDefault(p=>p.ModSpawned && p.TemplateId==Convoy && p.ModTag==tag);
    }
    // Native follow movement without the escortee-defence plan of StayCloseToTarget
    // or Bodyguard. Like TalkFollowers, forget our target even after interruption.
    static void StopCarrier(World w,CharacterId member,CharacterId target) {
        if(target.IsNone || !w.Characters.IsAlive(member) || w.Characters.Cold(member.Slot) is not {} c) return;
        bool ours=c.Running is {Task:CharacterTask.Follow,Row:TaskType.FollowSquadleader,Source:TaskSource.Goal} run &&
            run.Target==target;
        if(!ours && c.Running is {Task:CharacterTask.Follow} other && other.Target==target) return;
        if(c.FollowOrder==target) c.FollowOrder=CharacterId.None;
        if(ours && w.Characters.Next[member.Slot].Task==(byte)CharacterTask.Follow)
            TaskStart.End(w,member.Slot,TaskEnd.Done);
    }
    void ReleaseConvoy(World w,ulong key) {
        escorts.Remove(key);
        if(Carriers(w,key) is not {} p) return;
        var target=FindGuest(w,key);
        if(w.Squads.Find(p.SquadId) is {} party)
            foreach(var member in party.Members) StopCarrier(w,member,target);
        p.ModTag="";
        PopulationSystem.HoldPlatoon(w,p.Id,"fourgates",false);
    }
    void EndField(World w,ulong key,Disciple d,double next) {
        if(d.Field.Kind==FieldDuty.Escort && !d.Field.Delivered) ReleaseConvoy(w,key);
        d.Field.Clear(next);
    }
    void EscortTick(World w) {
        if(escorts.Count==0 || w.Tick%30!=0 || Places(w) is not {} map) return;
        foreach(ulong key in escorts.ToArray()) {
            if(!students.TryGetValue(key,out var d) || d.Field.Kind!=FieldDuty.Escort) { ReleaseConvoy(w,key); continue; }
            void Fail() {
                EndField(w,key,d,w.GameHours+2);
                w.Notify(FindGuest(w,key),"Caravan lost. No sect merit awarded.");
            }
            var p=Carriers(w,key);
            if(p==null || p.Dead || p.Imprisoned || p.Faction!=Carrier(map,d) || p.Size<3) { Fail(); continue; }
            var id=FindGuest(w,key);
            if(w.Characters.IsAlive(id) && w.Characters.Cold(id.Slot) is { } leader &&
               (leader.Medical?.Dead==true || leader.IsImprisoned)) { Fail(); continue; }
            if(!Player(w,id) || w.Squads.Find(p.SquadId) is not {} squad) continue;
            var pos=At(w,id);
            if(squad.Members.Count<3) { Fail(); continue; }
            bool arrived=DistrictAt(map,pos)==d.Field.City && Quiet(w,id) && squad.Members.Count==3;
            foreach(var member in squad.Members) {
                if(!w.Characters.IsAlive(member) || w.Characters.Cold(member.Slot) is not {} c ||
                   c.Medical?.Dead==true || c.IsImprisoned || c.IsPlayer || c.Faction!=p.Faction) {
                    Fail(); arrived=false; break;
                }
                var loc=At(w,member);
                float gap=Range(loc,pos);
                if(gap>100*100 || DistrictAt(map,loc)!=d.Field.City || !Quiet(w,member)) arrived=false;
                if(gap>650*650 || c.InCombat || !c.CarriedBy.IsNone || c.Medical?.Incapacitated==true ||
                   w.Characters.Cold(id.Slot)!.FollowOrder==member) {
                    StopCarrier(w,member,id);
                    continue;
                }
                // PopulationSystem and SavedPopulation can spawn a wandering
                // steward and followers with no explicit goal yet.
                var task=(CharacterTask)w.Characters.Next[member.Slot].Task;
                bool spawned=c.Running==null && task is CharacterTask.Wander or CharacterTask.Follow;
                if(!spawned && task!=CharacterTask.Idle ||
                   !c.FollowOrder.IsNone && c.FollowOrder!=id) continue;
                TaskStart.Start(w,member.Slot,new TaskRequest(CharacterTask.Follow,TaskType.FollowSquadleader,TaskSource.Goal){Target=id});
            }
            if(!arrived) continue;
            d.Field.Delivered=true;
            ReleaseConvoy(w,key);
            w.Notify(id,FieldStatus(d));
        }
    }
}

