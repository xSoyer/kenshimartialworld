using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Player;
using Meitou.Simulation.Population;
using Meitou.Data.Gameplay;

namespace FourGates;

sealed partial class Disciple {
    // City indexes refer to Order.All seats, never to mutable simulation slots.
    internal int Focus,AssignmentKind,Origin,Destination,Observed;
    internal ulong Subject;
    internal bool Delivered;
    internal double DueBy,NextWork,ConfirmWar;
    internal void ClearWork() {
        AssignmentKind=Observed=Origin=Destination=0; Subject=0; Delivered=false; DueBy=0;
    }
    internal void WriteFrontiers(BinaryWriter b) {
        b.Write(Focus); b.Write(AssignmentKind); b.Write(Origin); b.Write(Destination);
        b.Write(Observed); b.Write(Subject); b.Write(Delivered);
        b.Write(DueBy); b.Write(NextWork); b.Write(ConfirmWar);
    }
    internal void ReadFrontiers(BinaryReader b) {
        Focus=b.ReadInt32(); AssignmentKind=b.ReadInt32(); Origin=b.ReadInt32(); Destination=b.ReadInt32();
        Observed=b.ReadInt32(); Subject=b.ReadUInt64(); Delivered=b.ReadBoolean();
        DueBy=b.ReadDouble(); NextWork=b.ReadDouble(); ConfirmWar=b.ReadDouble();
        if((uint)Focus>=Order.All.Length || (uint)Origin>=Order.All.Length || (uint)Destination>=Order.All.Length ||
           AssignmentKind is <0 or >3 || Observed is <0 or >5 || !double.IsFinite(DueBy+NextWork+ConfirmWar) ||
           DueBy<0 || NextWork<0 || ConfirmWar<0 || (AssignmentKind==1 && Subject==0) ||
           AssignmentKind!=0 && Origin==Destination || Delivered && AssignmentKind==0)
            throw new InvalidDataException("Invalid frontier contract.");
    }
    internal void HashFrontiers(ref StateHasher h) {
        h.Add(Focus); h.Add(AssignmentKind); h.Add(Origin); h.Add(Destination); h.Add(Observed);
        h.Add(Subject); h.Add(Delivered); h.Add(DueBy); h.Add(NextWork); h.Add(ConfirmWar);
    }
}

sealed partial class Path : ICombatEngageFilter {
    // Let old attack orders expire on surrender. A deliberate new attack still
    // starts a fight and ends the grace period for that council on first contact.
    public bool Allows(World w,in EngageAsk ask) {
        if(ask.Picked) return true;
        var a=w.Characters.Cold(ask.Attacker.Slot);
        var b=w.Characters.Cold(ask.Target.Slot);
        if(a==null || b==null) return true;
        foreach(var d in districts) if(d.Peace>w.GameHours &&
            (a.Faction==d.Council && b.Faction==d.Victor || b.Faction==d.Council && a.Faction==d.Victor)) return false;
        return true;
    }
    // A single challenger per jurisdiction. A third faction must displace the
    // incumbent claimant before building influence of its own.
    sealed class SeatState {
        public int Claim=-1,Pressure,Reigns;
        public string Leader="";
        public int Pending=-1,ClanOwner;
        public string From="";
        public ulong Fallen,Occupier;
        public string Previous="";
        public double Until,Peace;
        public int Council=-1,Victor=-1;
        public int Held;
        public int HoldSeconds=>Claim==Pending && Pressure>=60?5:10;
        public bool Killed;
        public void Cancel() { Pending=-1; From=""; Fallen=Occupier=0; Until=0; Held=0; Killed=false; }
    }
    readonly SeatState[] districts=Order.All.Select(_=>new SeatState()).ToArray();
    readonly SortedSet<ulong> commissions=new();
    bool rebuildWork;
    void ResetCampaign() {
        commissions.Clear(); rebuildWork=true;
        for(int i=0;i<districts.Length;i++) districts[i]=new SeatState();
    }
    void WriteCampaign(BinaryWriter b) {
        foreach(var s in districts) { b.Write(s.Claim); b.Write(s.Pressure); b.Write(s.Reigns); b.Write(s.Leader); }
        foreach(var s in districts) {
            b.Write(s.Pending); b.Write(s.From); b.Write(s.Fallen); b.Write(s.Occupier);
            b.Write(s.Until); b.Write(s.Held); b.Write(s.Killed); b.Write(s.Previous); b.Write(s.Peace);
        }
    }
    internal void ReadCampaign(BinaryReader b,int version) {
        ResetCampaign();
        foreach(var s in districts) {
            s.Claim=b.ReadInt32(); s.Pressure=b.ReadInt32(); s.Reigns=b.ReadInt32(); s.Leader=b.ReadString();
            if(s.Claim< -1 || s.Claim>Order.All.Length+(version>=25?100000:0) || s.Pressure is <0 or >100 || s.Reigns<0 ||
               (s.Claim<0)!=(s.Pressure==0)) throw new InvalidDataException("Invalid territorial influence.");
        }
        if(version<17) return;
        foreach(var s in districts) {
            s.Pending=b.ReadInt32(); s.From=b.ReadString(); s.Fallen=b.ReadUInt64();
            if(version==17) { s.Cancel(); continue; } // retire old click-to-claim requests
            s.Occupier=b.ReadUInt64(); s.Until=b.ReadDouble(); s.Held=b.ReadInt32();
            s.Killed=b.ReadBoolean(); s.Previous=b.ReadString(); s.Peace=b.ReadDouble();
            if(!double.IsFinite(s.Peace)) throw new InvalidDataException("Invalid ceasefire.");
            if(s.Pending< -1 || s.Pending>Order.All.Length+(version>=25?100000:0) || !double.IsFinite(s.Until) ||
               s.Held<0 || (s.Pending<0)!=(s.From=="")) throw new InvalidDataException("Invalid occupation.");
        }
    }
    void HashCampaign(ref StateHasher h) {
        foreach(var s in districts) {
            h.Add(s.Claim); h.Add(s.Pressure); h.Add(s.Reigns); h.Add(s.Leader.Length);
            foreach(char ch in s.Leader) h.Add((int)ch);
            h.Add(s.ClanOwner); h.Add(s.Pending); h.Add(s.Fallen); h.Add(s.Occupier); h.Add(s.Held); h.Add(s.Killed);
            h.Add(s.Peace); h.Add(s.Until); h.Add(s.Previous.Length); foreach(char c in s.Previous) h.Add((int)c);
            h.Add(s.From.Length);
            foreach(char ch in s.From) h.Add((int)ch);
        }
    }
    const string SeatPrefix="murim-seat-";
    static string SeatVersion(TownSite site)=>site.Replacement?.Id??site.Record.Id;
    static string VersionId(TownSite site,int city,int claimant) {
        var version=SeatVersion(site);
        string prefix=SeatPrefix+Order.All[city].Code+"-";
        if(version.StartsWith(prefix,StringComparison.Ordinal)) {
            int separator=version.IndexOf('-',prefix.Length);
            if(separator<0) return "";
            version=version[(separator+1)..];
        }
        return prefix+claimant+"-"+version;
    }
    internal void FrontierReady(World w) {
        if(Places(w) is not {} p || w.SystemOf<PopulationSystem>() is not {} pop) return;
        foreach(var seat in p.Sites) {
            if(seat.Replacement?.Id.StartsWith(SeatPrefix,StringComparison.Ordinal)!=true) continue;
            pop.HoldTown(seat.Index,true);
            int i=Array.FindIndex(Order.All,x=>x.Seat.town==seat.Record.Id);
            if(i<0) continue;
            // Native replacement records point at the original player faction.
            // Restore the runtime clan from the additional saved owner when present.
            if(districts[i].ClanOwner>0 && seat.Replacement.Faction==Meitou.Data.Gameplay.FactionData.PlayerId &&
               districts[i].ClanOwner<w.Players.Factions.Count) {
                var faction=w.Players.Factions[districts[i].ClanOwner].Index;
                if(p.Relations.Knows(faction))
                    p.SetReplacement(seat.Index,seat.Replacement with {Faction=p.FactionRecord(faction).Id});
            }
            // v17 wrote only the native replacement. Its suffix identifies
            // the government before conquest, even on a world-state variant.
            if(districts[i].Previous=="") {
                string key=seat.Replacement.Id;
                int split=key.IndexOf('-',SeatPrefix.Length+Order.All[i].Code.Length+1);
                string? old=split>0 && p.Db.Find(key[(split+1)..]) is {Type:Meitou.Data.Fcs.FcsRecordType.Town} original?
                    TownData.From(original).Faction:null;
                districts[i].Peace=w.GameHours+1;
                districts[i].Previous=old??seat.Record.Faction??Order.All[i].Id;
            }
            foreach(var group in w.Platoons.All) {
                if(group.Origin!=seat.Index || group.Guest || group.Campaign!=null || !group.Pinned) continue;
                var rec=group.Saved?.Source.Record;
                // The native save writer can retain a loaded squad's original base.
                // Only retag the matching pre-conquest version, never a displaced variant.
                var home=rec?.Strings.GetValueOrDefault("basetown")??group.BaseTown;
                if(string.IsNullOrEmpty(home)) home=seat.Record.Id;
                if(!seat.Replacement.Id.EndsWith("-"+home,StringComparison.Ordinal)) continue;
                if(group.BaseTown!=null) group.BaseTown=seat.Replacement.Id;
                if(rec!=null) rec.Strings["basetown"]=seat.Replacement.Id;
            }
            StandDown(w,p,seat,i);
        }
    }
    static bool Down(CharacterCold c)=>c.IsImprisoned || c.Medical is {Incapacitated:true} || c.Departed;
    bool Commander(World w,CharacterId id,CharacterCold c,int i,int owner)=>
        c.RecordId==Order.All[i].Registrar || ((c.Faction==owner || c.Faction==SeatFaction(Places(w)!,i)) &&
            Trained(w,id) is {Npc:true} officer && (officer.NpcGrade==6 || officer.Acting ||
            officer.BranchSeat>=0 && Branches[officer.BranchSeat].Town==Order.All[i].Seat.town));
    static bool Garrison(World w,CharacterCold c,TownSite site) {
        if(c.IsPlayer || c.NpcClass is not (FundamentalType.LawEnforcement or FundamentalType.Military)) return false;
        var squad=w.Squads.Find(c.SquadId);
        return squad==null || squad.Town==site.Index || squad.Town<0 && c.NpcClass==FundamentalType.LawEnforcement;
    }
    static bool InChapter(World w,TownSite seat,int i,CharacterId id) {
        if(!w.Characters.IsAlive(id)) return false;
        foreach(var b in seat.Buildings) {
            if(b.Destroyed || w.Fixtures.ResidentsTemplate(b)!=Order.All[i].Chapter) continue;
            string? inside=w.Sight.BuildingOf(id.Slot);
            if(!string.IsNullOrEmpty(inside)) return inside==b.Key;
            if(Range(b.Position,At(w,id))<=24*24 && w.Walkability.LineOfSight(At(w,id),b.Position)) return true;
        }
        return false;
    }
    internal bool CapturedHall(World w,PopulationData map,int district,CharacterId actor,CharacterId companion)=>
        (uint)district<districts.Length && SeatOf(map,district) is {} town &&
        town.Replacement?.Id.StartsWith(SeatPrefix,StringComparison.Ordinal)==true &&
        map.FactionOfSite(town.Index)==Clan(w,actor) && InChapter(w,town,district,actor) && InChapter(w,town,district,companion);

    internal void FrontierHit(World w,in CombatHit hit) {
        if(w.Characters.IsAlive(hit.Attacker) && w.Characters.IsAlive(hit.Victim) &&
           w.Characters.Cold(hit.Attacker.Slot) is {} striker && w.Characters.Cold(hit.Victim.Slot) is {} victim)
            foreach(var d in districts) if(striker.Faction==d.Victor && victim.Faction==d.Council) d.Peace=0;
        if(hit.VictimWasAlive && !hit.VictimWasIncapacitated && hit.Damage.Cut+hit.Damage.Blunt+hit.Damage.Pierce>0)
            LeadershipFell(w,hit.Attacker,hit.Victim,false);
    }
    void LeadershipFell(World w,CharacterId victor,CharacterId victim,bool killed) {
        if(w.NoTakeovers || !w.Characters.IsAlive(victor) || !w.Characters.IsAlive(victim) ||
           w.Characters.Cold(victim.Slot) is not {IsPlayer:false} c || (!killed && !Down(c)) ||
           w.Characters.Cold(victor.Slot) is not {} a || Places(w) is not {} map || !Campaign(map)) return;
        int city=DistrictAt(map,At(w,victim));
        if(city<0 || SeatOf(map,city) is not {} seat) return;
        int owner=map.FactionOfSite(seat.Index);
        if(owner<0 || map.IsPlayerFaction(w,owner) || owner==a.Faction || !Commander(w,victim,c,city,owner) ||
           !map.Relations.IsHostile(owner,a.Faction) && !map.Relations.IsHostile(a.Faction,owner)) return;
        int attacker=map.IsPlayerFaction(w,a.Faction)?Order.All.Length+ClanOrdinal(w,a.Faction):District(map.FactionId(a.Faction)??"");
        if(attacker<0 || c.LastingId.IsNone) return;
        var s=districts[city];
        bool same=s.Pending==attacker && s.Fallen==c.LastingId.Value;
        if(!same) s.Cancel();
        s.Pending=attacker; s.Fallen=c.LastingId.Value; s.From=SeatVersion(seat);
        s.Until=w.GameHours+24; s.Killed|=killed || c.Medical?.Dead==true;
    }
    (int guards,int commanders,ulong head) SurveyBattle(World w,PopulationData map,int i,TownSite seat) {
        int guards=0,commanders=0,owner=map.FactionOfSite(seat.Index);
        int claimant=districts[i].Pending;
        int faction=claimant<0?-1:ClaimFaction(w,map,claimant);
        ulong head=0;
        var radius=seat.Town.Radius;
        for(int slot=0;slot<w.Characters.HighWater;slot++) {
            ref readonly var pos=ref w.Characters.Previous[slot];
            if(!pos.Alive || Vector2.DistanceSquared(new(pos.Position.X,pos.Position.Z),new(seat.Position.X,seat.Position.Z))>radius*radius && !(i==1 && SunCompound.Within(pos.Position)) ||
               w.Characters.Cold(slot) is not {} c || Down(c)) continue;
            var id=w.Characters.IdOf(slot);
            if(c.Faction==faction && Trained(w,id) is {} d && (map.IsPlayerFaction(w,faction)?
                Player(w,id) && d.HomeSchool && d.SectId==SchoolKey(w,id) &&
                (d.Standing==4 || d.Standing==3 && d.Heir):d.Npc && d.NpcGrade>=5) &&
               !d.Censured(w) && Quiet(w,id) && c.CarriedBy.IsNone && c.Medical?.Prone!=true && InChapter(w,seat,i,id))
                head=c.LastingId.Value;
            if(c.IsPlayer || c.Faction==faction) continue;
            if(Commander(w,id,c,i,owner)) commanders++;
            else if((c.Faction==owner || c.Faction==SeatFaction(map,i)) && Garrison(w,c,seat)) guards++;
        }
        return (guards,commanders,head);
    }
    internal string ConquestStatus(World w,int city) {
        if((uint)city>=districts.Length || Places(w) is not {} map || SeatOf(map,city) is not {} site) return "";
        var s=districts[city];
        if(w.NoTakeovers) return "Occupation disabled";
        if(s.Pending<0) return site.Replacement?.Id.StartsWith(SeatPrefix,StringComparison.Ordinal)==true?
            "Occupied":"Defeat the registrar or local leader";
        var (guards,heads,who)=SurveyBattle(w,map,city,site);
        if(heads>0) return $"Commanders standing {heads} / Guards {guards}";
        if(guards>0) return $"Leader down / Guards standing {guards}";
        return who==0?"Garrison broken / Bring leader or Core heir to hall":$"Occupying hall {Math.Min(s.HoldSeconds,(int)(s.Held*w.TickSeconds))}/{s.HoldSeconds}s";
    }
    static class Surrender {
        internal static readonly Action<CombatSystem,World,CharacterId> Stop=
            HarmonyLib.AccessTools.Method(typeof(CombatSystem),"Disengage",new[]{typeof(World),typeof(CharacterId)})
                .CreateDelegate<Action<CombatSystem,World,CharacterId>>();
    }
    void StandDown(World w,PopulationData map,TownSite site,int i) {
        int former=map.Relations.IndexOf(districts[i].Previous);
        int owner=map.FactionOfSite(site.Index);
        int chapter=SeatFaction(map,i);
        if(former<0) former=chapter;
        if(former<0) return;
        int council=map.Relations.IndexOf("murim-council-"+Order.All[i].Code);
        districts[i].Council=council; districts[i].Victor=owner;
        if(council>=0 && council!=owner) {
            foreach(var unit in w.Squads.All) {
                if(unit.Dead || !unit.TownOwn || unit.Town!=site.Index || unit.Faction==owner ||
                   unit.Faction!=former && unit.Faction!=chapter) continue;
                Meitou.Simulation.Factions.Defection.DefectSquad(w,map,unit.Id,council);
            }
        }
        bool cease=council>=0 && districts[i].Peace>w.GameHours;
        if(cease && w.SystemOf<DialogueSystem>() is {} dialogue) {
            foreach(var unit in w.Squads.All) {
                if(unit.Dead || unit.Faction!=council && unit.Faction!=owner) continue;
                int formerEnemy=unit.Faction==council?owner:council;
                dialogue.Memory.ClearShortOfFaction(w,unit.Id,formerEnemy,MemoryTag.TempEnemy);
                dialogue.Memory.ClearShortOfFaction(w,unit.Id,formerEnemy,MemoryTag.Aggressor);
            }
        }
        var combat=cease?w.SystemOf<CombatSystem>():null;
        for(int slot=0;slot<w.Characters.HighWater;slot++) {
            ref readonly var pos=ref w.Characters.Previous[slot];
            if(!pos.Alive || w.Characters.Cold(slot) is not {} c) continue;
            if(combat!=null && c.InCombat && (c.Faction==owner || c.Faction==council)) {
                var actor=w.Characters.IdOf(slot);
                var target=combat.TargetOf(slot,actor.Generation);
                if(target.Slot>=0 && w.Characters.IsAlive(new CharacterId(target.Slot,target.Generation)) &&
                   w.Characters.Cold(target.Slot)?.Faction==(c.Faction==owner?council:owner))
                    Surrender.Stop(combat,w,actor);
            }
            if(
               c.Faction==owner || c.Faction!=former && c.Faction!=chapter && c.Faction!=council ||
               !Garrison(w,c,site) || Range(pos.Position,site.Position)>site.Town.Radius*site.Town.Radius && !(i==1 && SunCompound.Within(pos.Position)) ||
               DistrictAt(map,pos.Position)!=i) continue;
            c.NpcClass=FundamentalType.Civilian;
            c.Orders|=CharacterOrders.Passive;
        }
    }
    void OccupationTick(World w,PopulationData map) {
        if(w.SystemOf<PopulationSystem>() is not {} pop) return;
        for(int i=0;i<districts.Length;i++) {
            var s=districts[i];
            if(s.Pending<0 && s.Previous=="") continue;
            if(SeatOf(map,i) is not {} seat) continue;
            if(s.Previous!="" && seat.Replacement?.Id.StartsWith(SeatPrefix,StringComparison.Ordinal)==true)
                StandDown(w,map,seat,i);
            if(s.Pending<0) continue;
            int owner=map.FactionOfSite(seat.Index);
            int next=ClaimFaction(w,map,s.Pending);
            if(w.NoTakeovers || s.Until<=w.GameHours || owner<0 || next<0 || owner==next || map.IsPlayerFaction(w,owner) ||
               SeatVersion(seat)!=s.From || seat.UnknownReplacement!=null ||
               !map.Relations.IsHostile(owner,next) && !map.Relations.IsHostile(next,owner)) { s.Cancel(); continue; }
            var fallen=FindGuest(w,s.Fallen);
            if(!s.Killed && w.Characters.IsAlive(fallen) && !Down(w.Characters.Cold(fallen.Slot)!)) { s.Cancel(); continue; }
            var (guards,heads,head)=SurveyBattle(w,map,i,seat);
            if(guards!=0 || heads!=0 || head==0 || !s.Killed && !w.Characters.IsAlive(fallen) ||
                !map.IsPlayerFaction(w,next) && w.Fixtures.HumanOwnsPropertyIn(seat.Index,w.Players)) {
                s.Held=0; s.Occupier=0; continue;
            }
            if(s.Occupier!=head) { s.Held=0; s.Occupier=head; w.Announce(CityOf(i)+$" / Hold the sect hall for {s.HoldSeconds} seconds."); continue; }
            s.Held+=30;
            if(s.Held*w.TickSeconds<s.HoldSeconds || pop.OverridePending(seat.Index)) continue;
            var record=map.Db.Find(VersionId(seat,i,Math.Min(Order.All.Length,s.Pending)));
            if(record?.Type!=Meitou.Data.Fcs.FcsRecordType.Town || TownData.From(record) is not {} town ||
               town.Faction!=map.FactionId(s.Pending>Order.All.Length?map.PlayerFaction:next)) { s.Cancel(); continue; }
            s.ClanOwner=Math.Max(0,s.Pending-Order.All.Length);
            if(s.ClanOwner>0) town=town with {Faction=map.FactionRecord(next).Id};
            // ApplyTownVersion refuses loaded zones. Change the active town through the
            // native setter and preserve the basetown tags of resident platoons.
            s.Previous=map.FactionId(owner)??"";
            s.Peace=w.GameHours+1;
            map.SetReplacement(seat.Index,town);
            foreach(var p in w.Platoons.All) {
                if(p.Origin!=seat.Index || !p.Pinned || p.Guest || p.Campaign!=null) continue;
                if(p.BaseTown!=null) p.BaseTown=town.Id;
                if(p.Saved is {} saved) saved.Source.Record.Strings["basetown"]=town.Id;
            }
            pop.HoldTown(seat.Index,true);
            if(map.IsPlayerFaction(w,next)) pop.AllowGuestResidents(w,seat.Index,"fourgates",true);
            StandDown(w,map,seat,i);
            w.Announce(CityOf(i)+" now belongs to "+SectOf(s.Pending)+".");
            s.Cancel(); s.Claim=-1; s.Pressure=0;
        }
    }
    void EnsureWork() {
        if(!rebuildWork) return;
        commissions.Clear();
        foreach(var (key,d) in students) if(d.AssignmentKind!=0) commissions.Add(key);
        rebuildWork=false;
    }
    static int District(string sid)=>Array.FindIndex(Order.All,x=>x.Id==sid);
    static int DistrictAt(PopulationData p,Vector3 pos) {
        if(SunCompound.Within(pos) && SeatOf(p,1) is {} sun && sun.Buildings.Any(b=>b.InstanceId==SunCompound.Hall)) return 1;
        int i=p.TownAt(pos);
        return i<0?-1:Array.FindIndex(Order.All,x=>x.Seat.town==p.Sites[i].Record.Id);
    }
    static TownSite? SeatOf(PopulationData p,int i)=>p.Sites.FirstOrDefault(t=>t.Record.Id==Order.All[i].Seat.town);
    static int SeatFaction(PopulationData p,int i)=>p.Relations.IndexOf(Order.All[i].Id);
    static string CityOf(int i)=>Order.All[i].Seat.city;
    static int ClaimFaction(World w,PopulationData map,int claimant) {
        if(claimant<Order.All.Length) return SeatFaction(map,claimant);
        int index=claimant-Order.All.Length;
        if(index==0) return map.PlayerFaction;
        return index<w.Players.Factions.Count && !w.Players.Factions[index].Dissolved?w.Players.Factions[index].Index:-1;
    }
    string SectOf(int i)=>i<Order.All.Length?Order.All[i].Name:
        HeadFor(Disciple.HomeKey(i-Order.All.Length))?.Sect??"Home school";
    static string WorkLabel(Disciple d)=>d.AssignmentKind switch {1=>"Escort",2=>"Intelligence",3=>"Assassination",_=>"Available"};
    static int RateOf(Disciple d)=>d.AssignmentKind switch {1=>3500,2=>1800,3=>5500,_=>0};
    static int Beneficiary(Disciple d)=>d.HomeSchool?Order.All.Length+Disciple.HomeIndex(d.SectId):d.Standing>0 && District(d.SectId)>=0?District(d.SectId):d.Origin;
    internal void Influence(int city,int claimant,int points,int incumbent=-1) {
        if(city<0 || claimant<0) return;
        var state=districts[city];
        if(state.Claim>=0 && state.Claim!=claimant) {
            int reduction=Math.Min(points,state.Pressure);
            state.Pressure-=reduction; points-=reduction;
            if(state.Pressure==0) state.Claim=-1;
        }
        if((incumbent<0?city:incumbent)==claimant || points==0) return;
        state.Claim=claimant;
        state.Pressure=Math.Min(100,state.Pressure+points);
    }
    internal void FrontierSuccession(World w,string sect,CharacterId successor) {
        int i=District(sect);
        if(i<0) return;
        var s=districts[i];
        s.Leader=w.Characters.NameOf(successor); s.Reigns++;
        Influence(i,i,15);
        w.Announce(s.Leader+" now leads "+SectOf(i)+".");
    }
    internal void FrontierDeath(World w,in CharacterDeath death) {
        if(death.Victim.IsNone || death.OffScreen || w.Characters.Cold(death.Victim.Slot) is not {} victim) return;
        if(death.Blow) LeadershipFell(w,death.Killer,death.Victim,true);
        EnsureWork();
        foreach(var actor in commissions.ToArray()) {
            if(!students.TryGetValue(actor,out var d)) continue;
            if(actor==victim.LastingId.Value) { d.ClearWork(); commissions.Remove(actor); continue; }
            if(d.Delivered || d.Subject==0 || d.Subject!=victim.LastingId.Value) continue;
            if(d.AssignmentKind==3 && death.Blow && w.GameHours<d.DueBy && Player(w,death.Killer) &&
               !victim.IsPlayer && Places(w) is {} map && victim.Faction==SeatFaction(map,d.Destination) &&
               map.Relations.IsHostile(victim.Faction,death.KillerFaction) &&
               w.Characters.Cold(death.Killer.Slot)!.LastingId.Value==actor) d.Delivered=true;
            else d.DueBy=0;
        }
        var fallen=Trained(w,death.Victim);
        if(fallen==null || !fallen.Npc || fallen.Standing==0) return;
        int seat=District(fallen.SectId);
        if(seat<0) return;
        if(fallen.NpcGrade==6) districts[seat].Leader="Vacant";
        if(!death.Blow || !w.Characters.IsAlive(death.Killer) || Places(w) is not {} p ||
           !p.Relations.IsHostile(death.Faction,death.KillerFaction)) return;
        int attacker=p.IsPlayerFaction(w,death.KillerFaction) && Trained(w,death.Killer) is {HomeSchool:true} killer?
            Beneficiary(killer):District(p.FactionId(death.KillerFaction)??"");
        if(attacker<0) return;
        int local=DistrictAt(p,At(w,death.Victim));
        if(fallen.NpcGrade==6 && local!=seat) Influence(seat,attacker,45);
        if(local<0) return;
        int owner=p.FactionOfSite(p.TownAt(At(w,death.Victim)));
        if(local!=seat && local!=attacker && owner!=death.Faction) return;
        Influence(local,attacker,fallen.NpcGrade==6?45:fallen.NpcGrade>=5?20:8,District(p.FactionId(owner)??""));
    }
    bool Patron(Disciple d)=>districts[d.Destination].Claim==Beneficiary(d) &&
        districts[d.Destination].Pressure>=60;
    static string Guidance(World w,CharacterId who,Disciple d,PopulationData map) {
        if(d.Subject!=0 && !d.Delivered) {
            var mark=FindGuest(w,d.Subject);
            if(!w.Characters.IsAlive(mark)) return "You lost sight of your target. Return to the route or abandon the contract.";
            if(d.AssignmentKind==3 || Range(At(w,mark),At(w,who))>90*90)
                return w.Characters.NameOf(mark)+" / "+Bearing(At(w,mark)-At(w,who));
        }
        int place=d.Delivered && d.AssignmentKind!=1?d.Origin:d.Destination;
        if(SeatOf(map,place) is not {} town) return "Seat unavailable.";
        string goal=d.Delivered?"Report":d.AssignmentKind switch {
            1=>"Escort",2=>$"Scout {d.Observed}/5",_=>"Use Field intel to mark hostile"};
        return $"{goal} / {CityOf(place)} / {Bearing(town.Position-At(w,who))}";
    }
    internal string[] FrontierView(World w,CharacterId id,Disciple d) {
        var map=Places(w);
        int city=d.Focus;
        int src=map==null?-1:DistrictAt(map,At(w,id));
        int faction=map==null?-1:SeatFaction(map,city);
        string relation=map==null || faction<0?"Unavailable":map.Relations.AtWar(faction,Clan(w,id))?"War":
            map.Relations.IsHostile(faction,Clan(w,id))?"Hostile":map.Relations.IsAlly(faction,Clan(w,id))?"Allied":"Neutral";
        var s=districts[city];
        int owner=map!=null && SeatOf(map,city) is {} site?map.FactionOfSite(site.Index):-1;
        string claim=owner<0?"Unclaimed":owner==Clan(w,id)?"Home school":w.Players.Of(owner)?.FactionName??map!.FactionRecord(owner).Name;
        if(s.Pending>=0) claim=ConquestStatus(w,city);
        else if(s.Claim>=0) claim+=$" / {SectOf(s.Claim)} {s.Pressure}"+(s.Pressure>=60?" patron":"");
        string work=d.AssignmentKind==0?w.GameHours<d.NextWork?$"Next job in {d.NextWork-w.GameHours:0.0}h":"Choose another town for work.":
            $"{WorkLabel(d)} / {RateOf(d)*(Patron(d)?5:4)/4} cats / {Math.Max(0,d.DueBy-w.GameHours):0.0}h";
        return new[]{SectOf(city)+" / "+CityOf(city)+" / "+relation,
            claim,"Succession "+s.Reigns+" / "+(s.Leader==""?"Founding generation":s.Leader),
            src<0?"Board at any sect capital.":"Contract board / "+CityOf(src),work,
            d.AssignmentKind==0 || map==null?"Field intel gives directions.":Guidance(w,id,d,map)};
    }
    CharacterId LocalAgent(World w,CharacterId actor,int faction,bool courier) {
        var best=CharacterId.None;
        float distance=courier?150*150:350*350;
        foreach(var (who,r) in residents) {
            if(!w.Characters.IsAlive(who) || w.Characters.Cold(who.Slot) is not {IsPlayer:false,Departed:false} c ||
               c.Faction!=faction || c.LastingId!=r.Key || c.Medical?.Dead==true || c.IsImprisoned ||
               InEncounter(who) || c.Animal!=null || c.Name.Length==0) continue;
            float gap=Range(At(w,actor),At(w,who));
            if(gap>=distance || !w.Walkability.LineOfSight(At(w,actor),At(w,who))) continue;
            if(courier) {
                if(!Fit(w,who) || !IdleAt(w,who,At(w,actor),150) || r.D.NpcGrade>=5 ||
                   commissions.Any(k=>students.TryGetValue(k,out var job) && !job.Delivered && job.Subject==r.Key.Value)) continue;
                if(c.RecordId?.EndsWith("-courier",StringComparison.Ordinal)==true) return who;
            } else if(r.D.Rank<1) continue;
            distance=gap; best=who;
        }
        return best;
    }
    internal string FrontierAction(World w,CharacterId id,Disciple d,int action) {
        if(Places(w) is not {} map || !Player(w,id)) return "Select a fighter.";
        if(!Campaign(map)) return "Frontiers requires the Murim Sects world module.";
        EnsureWork();
        var actor=w.Characters.Cold(id.Slot)!;
        ulong key=actor.LastingId.Value;
        int city=DistrictAt(map,At(w,id)),focus=d.Focus;
        int target=SeatFaction(map,focus);
        var relations=map.Relations;
        if(action!=6) d.ConfirmWar=0;
        if(action==4) {
            if(d.AssignmentKind==0) return "No contract.";
            commissions.Remove(key); d.ClearWork(); return "Contract abandoned.";
        }
        if(action==5) {
            d.Focus=(focus+1)%districts.Length;
            return SectOf(d.Focus)+" / "+CityOf(d.Focus);
        }
        if(action==8) {
            if(d.AssignmentKind==0) return SeatOf(map,focus) is {} seat?
                CityOf(focus)+" / "+Bearing(seat.Position-At(w,id)):"No route.";
            if(d.AssignmentKind!=3 || d.Delivered || d.Subject!=0) return Guidance(w,id,d,map);
            int enemy=SeatFaction(map,d.Destination);
            if(city!=d.Destination || !relations.IsHostile(enemy,actor.Faction)) return "Travel to the enemy stronghold at "+CityOf(d.Destination);
            var victim=LocalAgent(w,id,enemy,false);
            if(victim.IsNone) return "Bring a hostile practitioner into view within 350.";
            d.Subject=w.Characters.Cold(victim.Slot)!.LastingId.Value;
            return "Marked / "+Guidance(w,id,d,map)+". Only your killing blow counts.";
        }
        if(action is 6 or 7) {
            if(!d.HomeSchool || d.Standing!=4 || target<0 || target==actor.Faction) return "Only a home sect leader can negotiate.";
            if(action==6) {
                if(relations.IsHostile(target,actor.Faction)) return "Already hostile.";
                if(d.ConfirmWar<=w.GameHours) {
                    d.ConfirmWar=w.GameHours+.25;
                    return "Confirm war with "+SectOf(focus)+" within 15 game minutes. All your squads risk attack.";
                }
                d.ConfirmWar=0;
                relations.DeclareWar(target,actor.Faction);
                return "War declared on "+SectOf(focus);
            }
            if(!relations.AtWar(target,actor.Faction)) return "No declared war to settle.";
            if(d.Deeds<20 || districts[focus].Pressure<30 || districts[focus].Claim!=Beneficiary(d))
                return "Truce needs 20 merit and 30 local influence.";
            d.SpendMerit(20); Influence(focus,focus,30);
            relations.EndWar(target,actor.Faction);
            return "Truce with "+SectOf(focus)+". Spent 20 merit and 30 influence.";
        }
        if(action==3) {
            if(!d.Delivered || d.AssignmentKind==0 || w.GameHours>=d.DueBy) return "No finished contract in time.";
            if(city!=(d.AssignmentKind==1?d.Destination:d.Origin)) return Guidance(w,id,d,map);
            int pay=RateOf(d)*(Patron(d)?5:4)/4;
            Influence(d.Destination,Beneficiary(d),d.AssignmentKind*10);
            if(w.Players.Of(actor.Faction) is {} clan) clan.Money+=pay; else if(w.Players.Factions.Count==1) w.Player.Money+=pay;
            d.EarnFame(2); if(d.Standing>0) d.Deeds+=5;
            d.NextWork=w.GameHours+12;
            commissions.Remove(key); d.ClearWork();
            return $"Contract complete / +{pay} cats / +2 fame.";
        }
        if(action is <0 or >2 || d.AssignmentKind!=0 || d.NextWork>w.GameHours) return "Finish current work or wait for the board.";
        if(city<0 || city==focus || target<0 || SeatOf(map,focus)==null) return "Start from a different sect capital.";
        int issuer=SeatFaction(map,city);
        if(issuer<0 || relations.IsHostile(issuer,actor.Faction)) return "Hostile boards refuse service.";
        if(action==2 && !relations.IsHostile(target,actor.Faction)) return "Assassinations require a hostile target faction.";
        if(action==0) {
            if(relations.IsHostile(target,issuer) || relations.IsHostile(issuer,target) ||
               relations.IsHostile(target,actor.Faction)) return "Choose a peaceful destination.";
            var courier=LocalAgent(w,id,issuer,true);
            if(courier.IsNone) return "Stand within 150 of an idle local courier or disciple.";
            d.Subject=w.Characters.Cold(courier.Slot)!.LastingId.Value;
        }
        d.AssignmentKind=action+1; d.Origin=city; d.Destination=focus;
        d.DueBy=w.GameHours+(action==0?120:240); commissions.Add(key);
        return (action==0?"Escort "+GuestName(w,d.Subject)+" to ":WorkLabel(d)+" / ")+CityOf(focus);
    }
    internal void FrontierTick(World w) {
        if(w.Tick%30!=0 || Places(w) is not {} map) return;
        OccupationTick(w,map);
        EnsureWork();
        if(commissions.Count==0) return;
        foreach(var key in commissions.ToArray()) {
            if(!students.TryGetValue(key,out var d) || d.AssignmentKind==0) { commissions.Remove(key); continue; }
            var id=FindGuest(w,key);
            if(!Player(w,id)) continue;
            if(w.GameHours>=d.DueBy) {
                d.ClearWork(); commissions.Remove(key); w.Notify(id,"Contract failed or expired."); continue;
            }
            if(d.Delivered || d.AssignmentKind==3) continue;
            bool atSite=DistrictAt(map,At(w,id))==d.Destination;
            if(d.AssignmentKind==1) {
                var guest=FindGuest(w,d.Subject);
                if(!w.Characters.IsAlive(guest) || w.Characters.Cold(guest.Slot) is not {} c) continue;
                if(c.IsPlayer || c.Medical?.Dead==true || c.Faction!=SeatFaction(map,d.Origin) ||
                    map.Relations.IsHostile(c.Faction,w.Characters.Cold(id.Slot)!.Faction)) { d.DueBy=0; continue; }
                float gap=Range(At(w,guest),At(w,id));
                if(atSite && gap<90*90 && DistrictAt(map,At(w,guest))==d.Destination && Fit(w,guest)) d.Delivered=true;
                else if(gap>25*25 && gap<=450*450) Travel(w,guest,At(w,id));
            } else {
                if(!atSite || !Quiet(w,id) || LocalAgent(w,id,SeatFaction(map,d.Destination),false).IsNone)
                    d.Observed=0;
                else if(++d.Observed==5) d.Delivered=true;
            }
            if(d.Delivered) w.Notify(id,WorkLabel(d)+" complete. Report at "+CityOf(d.AssignmentKind==1?d.Destination:d.Origin)+".");
        }
    }
}




