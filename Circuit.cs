using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Movement;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Fcs;
using Meitou.Modding;
using Meitou.Simulation.Population;

namespace FourGates;

sealed partial class Path
{
    // The winners of pair i occupy slot 8+i. Each fighter advances on a real
    // result in the ring. Never simulate a fight against an unloaded character.
    sealed class Draw(int meet) {
        public readonly int Meet=meet;
        public readonly ulong[] Slots=new ulong[15];
        public readonly ulong[] Gallery=new ulong[5]; // marshal, spectators
        public int Index;
        public ulong Left=>Slots[Index*2];
        public ulong Right=>Slots[Index*2+1];
        public string Stage=>Index<4?$"Quarterfinal {Index+1}/4":Index<6?$"Semifinal {Index-3}/2":"Final";
    }
    Draw? draw;
    int completedMeet=-1;
    long waiting;
    double nextVisit;
    readonly record struct Result(string City,ulong Winner,string Name,bool Gold);
    readonly Queue<Result> results=new();
    internal bool CircuitRunning(World w)=>draw!=null && draw.Meet==Meet(w).number;
    void ResetCircuit() { draw=null; completedMeet=-1; waiting=0; nextVisit=0; results.Clear(); }
    internal void WriteCircuit(BinaryWriter b) {
        b.Write(nextVisit);
        b.Write(completedMeet);
        b.Write(results.Count);
        foreach(var r in results) { b.Write(r.City); b.Write(r.Winner); b.Write(r.Name); b.Write(r.Gold); }
        b.Write(draw!=null);
        if(draw==null) return;
        b.Write(draw.Meet); b.Write(draw.Index);
        foreach(var k in draw.Slots) b.Write(k);
        foreach(var k in draw.Gallery) b.Write(k);
    }
    internal void ReadCircuit(BinaryReader b) {
        ResetCircuit();
        nextVisit=b.ReadDouble();
        completedMeet=b.ReadInt32();
        int n=b.ReadInt32();
        if(!double.IsFinite(nextVisit) || completedMeet< -1 || n is <0 or >128) throw new InvalidDataException("Invalid circuit history.");
        for(int i=0;i<n;i++) {
            Result r=new(b.ReadString(),b.ReadUInt64(),b.ReadString(),b.ReadBoolean());
            if(r.Winner==0) throw new InvalidDataException("Invalid circuit winner.");
            results.Enqueue(r);
        }
        if(!b.ReadBoolean()) return;
        var tree=new Draw(b.ReadInt32()){Index=b.ReadInt32()};
        if(tree.Meet<0 || tree.Index is <0 or >6) throw new InvalidDataException("Invalid draw.");
        var roster=new HashSet<ulong>();
        for(int i=0;i<15;i++) {
            ulong k=tree.Slots[i]=b.ReadUInt64();
            if(i<8 ? k==0 || !roster.Add(k) : i>=8+tree.Index ? k!=0 :
               k!=tree.Slots[(i-8)*2] && k!=tree.Slots[(i-8)*2+1])
                throw new InvalidDataException("Invalid pairing.");
        }
        for(int i=0;i<5;i++) {
            ulong k=tree.Gallery[i]=b.ReadUInt64();
            if(k!=0 && !roster.Add(k)) throw new InvalidDataException("Invalid spectator.");
        }
        draw=tree;
    }
    void HashCircuit(ref StateHasher h) {
        h.Add(nextVisit); h.Add(completedMeet); h.Add(waiting); h.Add(results.Count);
        foreach(var r in results) {
            h.Add(r.Winner); h.Add(r.Gold);
            h.Add(r.City.Length); foreach(char c in r.City) h.Add((int)c);
            h.Add(r.Name.Length); foreach(char c in r.Name) h.Add((int)c);
        }
        h.Add(draw!=null);
        if(draw==null) return;
        h.Add(draw.Meet); h.Add(draw.Index);
        foreach(var k in draw.Slots) h.Add(k);
        foreach(var k in draw.Gallery) h.Add(k);
    }
    static CharacterId FindGuest(World w,ulong k)=>k==0?CharacterId.None:w.LastingIds.Find(new LastingId(k));
    static string GuestName(World w,ulong k) {
        var id=FindGuest(w,k);
        return w.Characters.IsAlive(id)?w.Characters.NameOf(id):"absent entrant";
    }
    string CallPair(World w,Draw tree) {
        var marshal=FindGuest(w,tree.Gallery[0]);
        string voice=w.Characters.IsAlive(marshal) && Ground!=null && Fit(w,marshal) &&
            Vector3.DistanceSquared(At(w,marshal),Ground.Centre)<60*60 ? w.Characters.NameOf(marshal)+" calls ":"";
        return $"{voice}{tree.Stage} / {GuestName(w,tree.Left)} vs {GuestName(w,tree.Right)}"+
            (Player(w,FindGuest(w,tree.Left))?" / Ctrl+T in the ring":"");
    }
    // Local public and sect bouts share a roll. Use the saved ring results
    // directly so an older campaign also has defending champions.
    static string HostName(string city)=>city.StartsWith("Sect / ",StringComparison.Ordinal)?city.Substring(7):city;
    IEnumerable<(ulong Key,string Name,int Points,int Titles)> RollOf(string city)=>
        results.Where(r=>HostName(r.City)==HostName(city)).GroupBy(r=>r.Winner)
            .Select(g=>(Key:g.Key,Name:g.Last().Name,Points:g.Sum(r=>r.Gold?4:1),Titles:g.Count(r=>r.Gold)))
            .OrderByDescending(r=>r.Points).ThenByDescending(r=>r.Titles).ThenBy(r=>r.Key);
    string? LocalRoll(World w,PopulationData map,CharacterId id) {
        if(results.Count==0 || !w.Characters.IsAlive(id)) return null;
        var towns=results.Select(r=>HostName(r.City)).ToHashSet();
        var here=At(w,id);
        return map.Sites.Where(t=>towns.Contains(t.Town.Name) && Vector3.DistanceSquared(here,t.Position)<=5000f*5000)
            .OrderBy(t=>Vector3.DistanceSquared(here,t.Position)).Select(t=>t.Town.Name).FirstOrDefault();
    }
    internal int RegionalPlace(World w,CharacterId id) {
        if(Places(w) is not {} map || LocalRoll(w,map,id) is not {} city) return 0;
        ulong key=w.Characters.Cold(id.Slot)!.LastingId.Value;
        int n=0;
        foreach(var row in RollOf(city)) { n++; if(row.Key==key) return n; }
        return 0;
    }
    internal string CircuitReport(World w,CharacterId id) {
        var meet=Meet(w);
        if(meet.site<0 || Places(w) is not {} map) return meet.text;
        string city=(InternalHost(w,meet.number)==null?"":"Sect / ")+map.Sites[meet.site].Town.Name;
        city=LocalRoll(w,map,id)??HostName(city);
        var top=RollOf(city).Take(3).Select((row,i)=>$"#{i+1} {row.Name} {row.Points}"+
            (row.Titles>0?$" ({row.Titles} gold)":"")).ToArray();
        string news=top.Length==0?"No results in "+city:city+" / "+string.Join(", ",top);
        if(CircuitRunning(w)) return news+" / "+CallPair(w,draw!);
        var rumour=completedMeet==meet.number?"Draw complete":meet.text;
        if(Player(w,id) && Trained(w,id) is {} d) {
            var self=w.Characters.Cold(id.Slot)!;
            var p=At(w,id);
            foreach(var (other,r) in residents) {
                if(!IdleAt(w,other,p,500) || !Fit(w,other) || r.D.Concealed || r.D.Rank<1 ||
                   r.D.Teacher==self.LastingId.Value || InEncounter(other)) continue;
                var c=w.Characters.Cold(other.Slot)!;
                if(c.Name.Length==0 || Hunter(c) || map.Relations.IsHostile(c.Faction,self.Faction) ||
                   map.Relations.IsHostile(self.Faction,c.Faction)) continue;
                string role=r.Key.Value==d.Challenger?"Challenger":r.Key.Value==d.Teacher?"Your teacher":
                    r.D.Legend?"Master":d.Teacher==0 && r.D.Rank>=d.Rank && Coach(self,d,c,r.D).Guidance>0 &&
                    d.Welcome(r.D.SectId)?"Possible teacher":"";
                if(role=="") continue;
                rumour+=" / "+role+" "+c.Name+" / "+Bearing(At(w,other)-p);
                break;
            }
        }
        return news+" / "+rumour;
    }
    static bool IdleAt(World w,CharacterId who,Vector3 p,float radius)=>
        w.Characters.IsAlive(who) && !w.Characters.Previous[who.Slot].Dormant && !Player(w,who) && w.Characters.Cold(who.Slot) is {} volunteer && !ProtectedStaff(volunteer) &&
        (CharacterTask)w.Characters.Previous[who.Slot].Task==CharacterTask.Idle &&
        Vector3.DistanceSquared(At(w,who),p)<=radius*radius;
    bool Travel(World w,CharacterId who,Vector3 destination) {
        if(!IdleAt(w,who,destination,450) || !Fit(w,who) || InEncounter(who) ||
           w.SystemOf<MovementSystem>()==null || w.Walkability.AwaitsMesh(destination.X,destination.Z) ||
           !w.Walkability.TryStand(destination.X,destination.Z,destination.Y,out float y) ||
           Math.Abs(y-destination.Y)>12 || w.Walkability.InteriorNear(new(destination.X,y,destination.Z),2)!=null)
            return false;
        if(TaskStart.Walk(w,who.Slot,new Vector2(destination.X,destination.Z),SpeedMode.Run,
            TaskType.MoveCusOrdered,TaskSource.Goal)!=StartResult.Started) return false;
        sitting.Remove(who);
        return true;
    }
    Draw? SeedDraw(World w,CharacterId first,TournamentGround ring,CharacterId? challenger=null) {
        if(Trained(w,first) is not {} a || a.Event==ring.Meet && a.Round!=0) return null;
        var map=Places(w)!;
        var candidates=new List<(float Distance,ulong Key,CharacterId Id)>();
        var origin=At(w,first);
        foreach(var (id,r) in residents) {
            if(id==first || InEncounter(id) || !IdleAt(w,id,ring.Centre,375) || r.D.Event==ring.Meet && r.D.Round!=0 ||
               !Fit(w,id) || r.Key.IsNone || w.Characters.Cold(id.Slot)!.LastingId!=r.Key) continue;
            candidates.Add((Vector3.DistanceSquared(origin,At(w,id)),r.Key.Value,id));
        }
        if(candidates.Count<(challenger.HasValue?6:7)) return null;
        var meet=Meet(w);
        string city=meet.site>=0?map.Sites[meet.site].Town.Name:"";
        var champion=results.LastOrDefault(r=>r.Gold && HostName(r.City)==city).Winner;
        var seeds=RollOf(city).Take(3).Select(t=>t.Key).ToHashSet();
        int Seed(ulong k)=>k==champion?0:seeds.Contains(k)?1:2;
        candidates.Sort((x,y)=>Seed(x.Key)!=Seed(y.Key)?Seed(x.Key).CompareTo(Seed(y.Key)):
            x.Distance==y.Distance?x.Key.CompareTo(y.Key):x.Distance.CompareTo(y.Distance));
        var tree=new Draw(ring.Meet);
        tree.Slots[0]=w.Characters.Cold(first.Slot)!.LastingId.Value;
        int next=1;
        var factions=new HashSet<int>{w.Characters.Cold(first.Slot)!.Faction};
        // Two consenting clans take the first pairing. Their winner still
        // advances on the left for the rounds called by the marshal.
        if(challenger is {} second) {
            if(!CrossClan(w,first,second) || !Eligible(w,first,second,3,true)) return null;
            var rival=w.Characters.Cold(second.Slot)!;
            tree.Slots[next++]=rival.LastingId.Value;
            factions.Add(rival.Faction);
        }
        foreach(var (_,key,id) in candidates) {
            int faction=w.Characters.Cold(id.Slot)!.Faction;
            if(!Eligible(w,first,id,3) || factions.Any(f=>map.Relations.IsHostile(f,faction) ||
                map.Relations.IsHostile(faction,f))) continue;
            tree.Slots[next++]=key;
            factions.Add(faction);
            if(next==8) break;
        }
        if(next<8) return null;
        // Place a returning champion on the far side of the bracket.
        // Keep the two consenting clan entrants paired.
        int defending=Array.IndexOf(tree.Slots,champion,0,8);
        if(defending>=(challenger.HasValue?2:1))
            (tree.Slots[defending],tree.Slots[7])=(tree.Slots[7],tree.Slots[defending]);
        int seat=0;
        foreach(var (_,key,id) in candidates) {
            if(Array.IndexOf(tree.Slots,key)>=0) continue;
            int faction=w.Characters.Cold(id.Slot)!.Faction;
            if(factions.Any(f=>map.Relations.IsHostile(f,faction) || map.Relations.IsHostile(faction,f))) continue;
            tree.Gallery[seat++]=key;
            if(seat==5) break;
        }
        return tree;
    }
    void Convene(World w,Draw tree) {
        draw=tree; waiting=0;
        var ring=Ground!;
        for(int i=0;i<tree.Gallery.Length;i++) {
            var id=FindGuest(w,tree.Gallery[i]);
            if(id.IsNone) continue;
            var p=ring.Centre+new Vector3(i==0?0:i*16-40,0,i==0?34:-36);
            Travel(w,id,p);
        }
        w.Announce("Eight entrants / "+CallPair(w,tree));
    }
    internal bool TryNpcDraw(World w,TournamentGround ring) {
        if(completedMeet==ring.Meet) return true;
        if(match!=null || CircuitRunning(w)) return false;
        foreach(var (id,r) in residents) {
            if(InEncounter(id) || !MayCompete(w,r.D,InternalHost(w,ring.Meet)) || r.D.Rank<1 || !IdleAt(w,id,ring.Centre,25) || !Fit(w,id) ||
               r.D.Event==ring.Meet && r.D.Round!=0) continue;
            if(SeedDraw(w,id,ring) is not {} tree) return false;
            Convene(w,tree);
            return true;
        }
        return false;
    }
    string EnterCircuit(World w,CharacterId id,Disciple d) {
        if(InternalHost(w,Meet(w).number) is {} host && !MayCompete(w,d,host))
            return host.Name+" competition. Members in good standing only.";
        if(!TournamentSite(w,out var p) || Vector3.DistanceSquared(At(w,id),p)>625 ||
           d.Event==Ground!.Meet && d.Round is <0 or 3) return BeginMatch(w,id,d,3,CharacterId.None);
        if(completedMeet==Ground!.Meet) return "This city has crowned its champion. Return for the next meet.";
        bool existing=CircuitRunning(w);
        var tree=existing?draw:SeedDraw(w,id,Ground!);
        if(tree==null) return BeginMatch(w,id,d,3,Nearby(w,id,3));
        if(id!=FindGuest(w,tree.Left) || match!=null) return CallPair(w,tree);
        var rival=FindGuest(w,tree.Right);
        string message=BeginMatch(w,id,d,3,rival);
        if(match!=null && !existing) Convene(w,tree);
        return message;
    }
    void CloseDraw(World w) {
        draw=null; waiting=0;
        w.Announce("Draw suspended. Keep completed rounds and use Ctrl+T for open pairings.");
    }
    void RecordWin(World w,CharacterId winner,CharacterId loser) {
        var meet=Meet(w);
        if(meet.site<0 || Places(w) is not {} map || Trained(w,winner) is not {} d) return;
        ulong key=w.Characters.Cold(winner.Slot)!.LastingId.Value;
        string city=(InternalHost(w,meet.number)==null?"":"Sect / ")+map.Sites[meet.site].Town.Name;
        var defending=results.LastOrDefault(r=>r.Gold && HostName(r.City)==HostName(city));
        if(defending.Winner!=0 && defending.Winner==w.Characters.Cold(loser.Slot)!.LastingId.Value) {
            d.EarnFame(3);
            w.Announce($"{w.Characters.NameOf(winner)} defeated reigning champion {defending.Name}.");
        }
        if(results.Count==128) results.Dequeue();
        results.Enqueue(new(city,key,w.Characters.NameOf(winner),d.Round==3));
        // Small open fields have no bracket to close the meet after a third win.
        if(d.Round==3) completedMeet=meet.number;
        if(d.Round==3) {
            bool retained=defending.Winner==key;
            if(retained) d.EarnFame(5);
            w.Announce($"{city} "+(retained?"title defended by ":"crowns ")+w.Characters.NameOf(winner)+(d.Sect==""?".":" of "+d.Sect+"."));
        }
        if(draw is not {} tree || tree.Meet!=meet.number || key!=tree.Left && key!=tree.Right) return;
        if(Ground is {} ring) {
            // Leave the centre open for the next pair, never move the player.
            float z=tree.Index*11-33;
            Travel(w,loser,ring.Centre+new Vector3(-39,0,z));
            Travel(w,winner,ring.Centre+new Vector3(39,0,z));
        }
        waiting=0;
        tree.Slots[8+tree.Index++]=key;
        if(tree.Index==7) { completedMeet=tree.Meet; draw=null; }
        else w.Announce(CallPair(w,tree));
    }
    const string GuestPrefix="fourgates-circuit-";
    internal static void CircuitData(ModDataContext context) {
        if(context.Data.Find("51760-rebirth.mod") is not {} source || source.GetBool("unique")) return;
        string[] names={"Reed","Tung","Flint","Three Knots","Red Willow","Yao","Ash"};
        for(int i=0;i<names.Length;i++) {
            var fighter=source.ToFcsRecord();
            fighter.StringId=GuestPrefix+"fighter-"+i;
            fighter.Name=names[i];
            fighter.References.Remove("bounties");
            context.Apply(fighter);
            var group=context.Add(GuestPrefix+i,FcsRecordType.SquadTemplate,"Visiting martial artist");
            group.Bools["dont multiply"]=true;
            group.References["leader"]=new(){new(fighter.StringId,1,100,0)};
        }
    }
    // Use native saved one-person platoons. Their persisted tags also prevent a
    // second wave on reload while the original visitors are still loading.
    internal void FestivalGuests(World w,int number,int site,bool open) {
        if(Places(w) is not {} map || w.SystemOf<PopulationSystem>() is not {} pop ||
            map.Db.Find(GuestPrefix+"0")==null) return;
        string tag=GuestPrefix+number;
        int invited=0;
        foreach(var p in w.Platoons.All) {
            if(!p.ModSpawned || !p.TemplateId.StartsWith(GuestPrefix,StringComparison.Ordinal) ||
               !p.ModTag.StartsWith(GuestPrefix,StringComparison.Ordinal)) continue;
            if(open && p.ModTag==tag) { invited++; continue; }
            if(p.Imprisoned || p.Pinned || p.Dead || p.HoldOwner!="fourgates") continue;
            bool Free(CharacterCold c)=>!c.IsPlayer && !c.InCombat && !c.IsImprisoned && c.SlaveState==0 &&
                c.CarriedBy.IsNone && c.Carrying.IsNone && c.Faction==p.Faction &&
                c.Medical is {Incapacitated:false,Bleeding:<=0} m && m.Parts.All(part=>part.Fraction>=.999f) &&
                !students.Values.Any(d=>!c.LastingId.IsNone && (d.Teacher==c.LastingId.Value || d.Oath==c.LastingId.Value));
            if(w.Squads.Find(p.SquadId) is {} squad) {
                if(squad.Members.Count!=1) continue;
                var id=squad.Members[0];
                if(!w.Characters.IsAlive(id) || InEncounter(id) || !Free(w.Characters.Cold(id.Slot)!)) continue;
            } else if(p.Stored is not {} stored || stored.Members.Count!=1 || !Free(stored.Members[0].Cold)) continue;
            pop.DespawnPlatoon(w,p.Id);
        }
        if(!open || invited!=0 || completedMeet==number || draw!=null || match!=null ||
           Ground is not {} ring || ring.Meet!=number) return;
        int host=map.FactionOfSite(site);
        if(host<0 || w.Players.Of(host)!=null) return;
        foreach(var player in SelectedFighters(w)) {
            if(!Player(w,player) || Vector3.DistanceSquared(At(w,player),ring.Centre)>800*800) continue;
            int visiting=w.Characters.Cold(player.Slot)!.Faction;
            if(host==visiting || map.Relations.IsHostile(host,visiting) || map.Relations.IsHostile(visiting,host)) continue;
            int local=residents.Count(pair=>IdleAt(w,pair.Key,ring.Centre,375) &&
                Eligible(w,player,pair.Key,3) && w.Characters.Cold(pair.Key.Slot)!.Faction==host);
            for(int i=0;i<7-local;i++) {
                float angle=i*MathF.Tau/7;
                var centre=new Vector2(ring.Centre.X,ring.Centre.Z);
                var at=centre+new Vector2(MathF.Cos(angle),MathF.Sin(angle))*36;
                int key=pop.SpawnPlatoon(w,host,GuestPrefix+i,site,at,0,6,maxMembers:1);
                if(key<0) key=pop.SpawnPlatoon(w,host,GuestPrefix+i,site,centre,26,40,maxMembers:1);
                if(key<0) continue;
                w.Platoons.Find(key)!.ModTag=tag;
                PopulationSystem.HoldPlatoon(w,key,"fourgates",true);
                invited++;
            }
            if(invited>0) w.Announce($"{invited} visiting martial artists are gathering at the banners.");
            break;
        }
    }
    void CircuitTick(World w) {
        var meet=Meet(w);
        if(w.Tick%150==0 || meet.open && Ground!=null && w.Tick%60==0)
            FestivalGuests(w,meet.number,meet.site,meet.open);
        if(!meet.open || draw?.Meet!=meet.number) { draw=null; waiting=0; }
        if(match==null && draw==null && w.Tick%450==0 && w.GameHours>=nextVisit)
            Visitors(w);
        if(draw is not {} tree || !TournamentSite(w,out var centre)) return;
        foreach(var key in tree.Gallery) {
            var watcher=FindGuest(w,key);
            if(!IdleAt(w,watcher,centre,55) || !Fit(w,watcher) || InEncounter(watcher)) continue;
            var delta=centre-At(w,watcher);
            w.Characters.Next[watcher.Slot].Yaw=MathF.Atan2(delta.X,delta.Z);
        }
        if(match!=null) return;
        var a=FindGuest(w,tree.Left);
        var b=FindGuest(w,tree.Right);
        if(waiting==0) waiting=w.Tick+1;
        if(!w.Characters.IsAlive(a) || !w.Characters.IsAlive(b) || Trained(w,a) is not {} d ||
           Trained(w,b) is not {} other || d.Event==tree.Meet && d.Round is <0 or 3 ||
           other.Event==tree.Meet && other.Round is <0 or 3) { CloseDraw(w); return; }
        if(Player(w,b) || Player(w,a) && tree.Left!=tree.Slots[0] && tree.Left!=tree.Slots[1]) { CloseDraw(w); return; }
        if(Player(w,a)) return;
        if((w.Tick-waiting)*w.TickSeconds>50) { CloseDraw(w); return; }
        if(!IdleAt(w,a,centre,400) || !IdleAt(w,b,centre,400) || !Fit(w,a) || !Fit(w,b)) return;
        if(Vector3.DistanceSquared(At(w,a),centre)>144) { Travel(w,a,centre); return; }
        BeginMatch(w,a,d,3,b);
        if(match!=null) { waiting=0; w.Announce(CallPair(w,tree)); }
    }
    // One visit per day across the player's party, only from local idle residents.
    void Visitors(World w) {
        if(Places(w) is not {} map) return;
        foreach(var id in SelectedFighters(w)) {
            if(!Player(w,id) || !Fit(w,id) || Trained(w,id) is not {} d || d.Wanted) continue;
            var self=w.Characters.Cold(id.Slot)!;
            var p=At(w,id);
            if(Ground!=null && Vector3.DistanceSquared(Ground.Centre,p)<450*450) continue;
            foreach(var (other,r) in residents) {
                if(!IdleAt(w,other,p,360) || !Fit(w,other) || r.D.Rank==0 || r.D.Wanted ||
                   r.D.Teacher==self.LastingId.Value || !w.Walkability.LineOfSight(p,At(w,other))) continue;
                var c=w.Characters.Cold(other.Slot)!;
                if(c.Name.Length==0 || Hunter(c) || map.Relations.IsHostile(c.Faction,self.Faction) ||
                   map.Relations.IsHostile(self.Faction,c.Faction)) continue;
                var delta=At(w,other)-p;
                if(delta.LengthSquared()<120*120) continue;
                int priority=ChallengePriority(d,self.LastingId.Value,r.D,r.Key.Value);
                bool tutor=priority!=3 && d.Teacher==0 && r.D.Rank>=d.Rank && Coach(self,d,c,r.D).Guidance>0 && d.Welcome(r.D.SectId);
                if(!tutor && (priority==0 || d.Challenger!=0 || d.NextOffer>w.GameHours || r.D.NextOffer>w.GameHours)) continue;
                if(!Travel(w,other,p+Vector3.Normalize(delta)*(tutor?38:6))) continue;
                nextVisit=w.GameHours+24;
                w.Notify(id,c.Name+" approaches "+self.Name+(tutor?" to teach. Right-click and ask for instruction.":priority==3?" for a rematch.":" for a friendly challenge."));
                return;
            }
        }
    }
}

