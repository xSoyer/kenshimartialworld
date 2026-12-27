using System;
using System.Linq;
using System.IO;
using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Crime;
using Meitou.Simulation.Dialogue;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation.Bodies;

namespace FourGates;

sealed partial class Disciple {
    // Bit zero is the player school. Other bits follow the saved Order.All index.
    internal int TheftWarnings,Expulsions;
    internal string LastDiscipline="";
    internal long DisciplineTick=-1;
    internal int Reported;
    internal static int SchoolBit(string sect) {
        if(IsHome(sect)) return 1;
        int i=Array.FindIndex(Order.All,o=>o.Id==sect);
        return i<0?0:2<<i;
    }
    internal string StandingStatus(World w)=>Censured(w)?
        $"Suspended for {Math.Ceiling(CensureUntil-w.GameHours)} more hours":
        Standing==0?"No membership":(TheftWarnings&SchoolBit(SectId))!=0?"Active / Theft warning on record":"Active";
    internal void WriteDiscipline(BinaryWriter b) {
        b.Write(TheftWarnings); b.Write(Expulsions); b.Write(LastDiscipline); b.Write(DisciplineTick); b.Write(Reported);
    }
    internal void ReadDiscipline(BinaryReader b) {
        TheftWarnings=b.ReadInt32(); Expulsions=b.ReadInt32(); LastDiscipline=b.ReadString(); DisciplineTick=b.ReadInt64(); Reported=b.ReadInt32();
        if(TheftWarnings<0 || Expulsions<0 || LastDiscipline.Length>512 || Reported is <0 or >7)
            throw new InvalidDataException("Invalid discipline record");
    }
    internal double CensureUntil,NextCourtesy;
    internal bool Censured(World w)=>CensureUntil>w.GameHours;
    internal void WriteCustoms(BinaryWriter b) { b.Write(CensureUntil); b.Write(NextCourtesy); }
    internal void ReadCustoms(BinaryReader b) {
        CensureUntil=b.ReadDouble(); NextCourtesy=b.ReadDouble();
        if(!double.IsFinite(CensureUntil+NextCourtesy) || CensureUntil<0 || NextCourtesy<0)
            throw new InvalidDataException("Invalid school conduct");
    }
    internal void HashCustoms(ref StateHasher hash) { hash.Add(CensureUntil); hash.Add(NextCourtesy);
        hash.Add(TheftWarnings); hash.Add(Expulsions); hash.Add(DisciplineTick); hash.Add(Reported);
        hash.Add(LastDiscipline.Length); foreach(char c in LastDiscipline) hash.Add((int)c);
    }
}

sealed partial class Path {
    static readonly string[] Family={"Han","Qi","Gu","Bo","Cao","Huo","Lin","Zheng","Mo","Ye","Qiao","Shi","Tang","Yun","Wen","Meng"};
    static readonly string[] Personal={"Heng","Lan","Cheng","Yu","Xiao","Jing","Shan","Ke","Rui","Yan","Lian","Feng","Yue","Zhi","Hai","Fei"};
    static readonly string[] RoadNames={"Bell","Ash","River","Spear","Reed","Iron","Dust","Salt","Glass","Jade","Lamp","Smoke","Stone","Ink","Storm","Tin"};
    internal static string RoadName(ulong seed,string race,bool machine) {
        int first=(int)(seed%16),last=(int)((seed>>8)%16);
        if(machine) return RoadNames[first]+"-"+(seed%997+1).ToString("D3");
        if(race.Contains("Hive",StringComparison.OrdinalIgnoreCase)) return RoadNames[first]+"-"+Personal[last];
        if(race.Contains("Shek",StringComparison.OrdinalIgnoreCase)) return Personal[last]+" of the "+RoadNames[first]+" Horn";
        return Family[first]+" "+Personal[last];
    }
    internal static void ChapterName(World w,CharacterCold c,Disciple d) {
        if(c.IsPlayer || d.Standing==0 || Places(w) is not {} data || Order.Find(data.Db,d.SectId) is not {} s) return;
        if(c.RecordId==s.Registrar) c.Name=s.Way.Keeper+" / "+s.Way.Post;
        else if(c.RecordId=="murim-"+s.Code+"-courier") c.Name=s.Name+" Courier";
        else if(c.Name.Length>0 && c.Race is {} race && !c.FormerUnique && c.FactionImportance==0 &&
                data.Db.Find(c.RecordId) is {} person && !person.GetBool("unique") && c.Name==person.Name && !Hunter(c)) {
            // Only anonymous fighters take road names. Keep generated names, renamed recruits and story figures.
            c.Name=RoadName(d.Nature,race.Name,race.IsRobot)+" / "+person.Name;
        }
    }
    internal static bool Forbidden(string code,CrimeCode crime)=>code switch {
        "scroll" or "court"=>crime==CrimeCode.Burglary,
        "wheel" or "sun"=>crime==CrimeCode.Theft,
        "iron"=>crime==CrimeCode.Kidnapping,
        "chain" or "reed"=>crime is CrimeCode.Enslaving or CrimeCode.Kidnapping,
        "shadow" or "mist"=>crime==CrimeCode.Murder,
        "eclipse"=>crime==CrimeCode.Enslaving,
        _=>false
    };
    void EnforceCode(World w,in CrimeEvent e) {
        if(e.Kind!=CrimeEventKind.Witnessed || !w.Characters.IsAlive(e.Culprit) ||
           Trained(w,e.Culprit) is not {Standing:>0} d || School(w,d) is not {} s ||
           !Forbidden(s.Code,e.Code) || d.Censured(w)) return;
        Suspend(w,e.Culprit,d,e.Code.ToString().ToLowerInvariant()+" against sect law");
    }
    // Share lessons with autonomous members through the same SchoolDrill call.
    internal static void ApplyLesson(World w,CharacterId id,Disciple d) {
        if(School(w,d) is not {} s || d.DantianDamage==3 || d.Censured(w)) return;
        int qi=0,art=0;
        switch(s.Code) {
            case "court": if(d.Form is 3 or 4) art=2; break;
            case "sun": d.Purity=Math.Min(100,d.Purity+2); break;
            case "iron": qi=3; break;
            case "scroll": art=3; break;
            case "shadow": art=2; break;
            case "reed": qi=2; art=1; break;
            case "chain": if(w.Characters.Cold(id.Slot)?.Fighter?.Unarmed==true) art=2; break;
            case "wheel": d.Purity=Math.Min(100,d.Purity+1); break;
            case "mist": qi=4; break;
            case "eclipse": art=1; qi=2; break;
        }
        d.Qi=Math.Min(d.Capacity,d.Qi+qi);
        if(art>0 && d.Equipped>=0) {
            int before=d.Level(d.Equipped);
            d.PracticeEquipped(art,true);
            if(before!=d.Level(d.Equipped)) Art.Apply(w,id,d);
        }
    }
    static bool Brigand(string? faction)=>faction is "1305-gamedata.base" or "200-gamedata.base" or "16860-gamedata.base";
    internal static bool GiveWay(Disciple weak,Disciple strong)=>
        weak.Standing==0 && !strong.Concealed && strong.Rank>=3 && strong.Rank-weak.Rank>=2;
    internal static string? CourtyardLine(Disciple d,Disciple peer,ulong key,string name) {
        if(key==0 || d.Concealed || peer.Concealed || d.Standing==0 || peer.Standing==0 || d.SectId!=peer.SectId) return null;
        if(d.Rival==key && d.Grudge>0) {
            if(d.Vengeance) return null;
            if(d.Branch!=peer.Branch)
                return d.Branch=="Frontier" ? $"{name}, take a turn on the road before you tell us how to guard it."
                    : $"{name}, the hall still needs teachers while you're out chasing glory.";
            return $"{name}, I'll meet you in the ring again. Leave the elders out of it.";
        }
        if(d.Oath==key) return $"{name}, if you take the next watch, I'll stand with you. I gave my word.";
        if(d.Teacher==key) return d.Mission
            ? $"Master {name}, will you watch my footwork before the trial ends?"
            : $"Master {name}, I can hold the stance now. How do I move out of it?";
        return null;
    }
    // A short overhead remark only. No orders, encounter reservations or changes to either character.
    void CourtyardTalk(World w) {
        if(w.Tick%5400!=180 || w.SystemOf<DialogueSystem>() is not {} voice) return;
        bool Free(CharacterId id,Resident r)=>r.D.Npc && !r.Reserved && r.Active==TaskType.None &&
            w.Characters.IsAlive(id) && !w.Characters.Previous[id.Slot].Dormant &&
            w.Characters.Cold(id.Slot) is {IsPlayer:false} c && c.LastingId==r.Key && !c.LastingId.IsNone &&
            !r.D.Censured(w) && InstructorFree(w,id,c) && !voice.IsInConversation(id) && !voice.IsSpeaking(id);
        ulong turn=(ulong)(w.Tick/5400);
        CharacterId speaker=CharacterId.None;
        string? line=null;
        ulong best=ulong.MaxValue;
        foreach(var (id,r) in residents) {
            var d=r.D;
            if((d.Rival|d.Teacher|d.Oath)==0 || !Free(id,r)) continue;
            foreach(ulong key in new[]{d.Rival,d.Teacher,d.Oath}) {
                if(key==0 || key==r.Key.Value || Rng.Mix(r.Key.Value^key)%6!=turn%6) continue;
                var who=w.LastingIds.Find(new LastingId(key));
                if(!residents.TryGetValue(who,out var peer) || peer.Key.Value!=key || !Free(who,peer) ||
                    r.Faction!=peer.Faction || w.Sight.BuildingOf(id.Slot)!=w.Sight.BuildingOf(who.Slot) ||
                    Vector3.DistanceSquared(At(w,id),At(w,who))>45*45 || !w.Walkability.LineOfSight(At(w,id),At(w,who))) continue;
                string name=w.Characters.NameOf(who).Split(" / ")[0];
                if(string.IsNullOrWhiteSpace(name) || CourtyardLine(d,peer.D,key,name) is not {} text) continue;
                ulong score=Rng.Mix(r.Key.Value^turn);
                if(score>=best) continue;
                speaker=id;
                line=text;
                best=score;
            }
        }
        if(line!=null) voice.Say(w,speaker,line,new SpeechOptions{Holds=false,Seconds=4f,OnlyWhenFree=true});
    }
    internal void CustomsTick(World w) {
        if(w.Tick==0 || w.Tick%180!=0 || Places(w) is not {} data || !Campaign(data)) return;
        CourtyardTalk(w);
        foreach(var (id,r) in residents) {
            var d=r.D;
            if(!w.Characters.IsAlive(id) || w.Characters.Previous[id.Slot].Dormant ||
               w.GameHours<d.NextCourtesy || w.Characters.Cold(id.Slot) is not {Guarding:false} c ||
               !AvailableMember(w,id,c) || c.Medical?.Prone==true || c.OperateSite!=null) continue;
            bool bandit=Brigand(data.FactionId(c.Faction));
            if(!bandit && d.Standing==0) continue;
            nearby.Clear();
            var pos=At(w,id);
            var list=nearby;
            w.Grid.Query(pos.X,pos.Z,45,ref list,static(int slot,ref System.Collections.Generic.List<int> ids)=>ids.Add(slot));
            foreach(int slot in nearby) {
                if(slot==id.Slot || !w.Characters.Previous[slot].Alive || w.Characters.Previous[slot].Dormant) continue;
                var who=w.Characters.IdOf(slot);
                if(Trained(w,who) is not {} other || w.Characters.Cold(slot) is not {Departed:false} peer ||
                   peer.Medical?.Incapacitated==true || peer.IsImprisoned || peer.SlaveState==1 || InEncounter(who)) continue;
                Vector3 delta=pos-At(w,who);
                if(delta.LengthSquared()>45*45 || !w.Walkability.LineOfSight(pos,At(w,who))) continue;
                if(bandit) {
                    if(!GiveWay(d,other) || !data.Relations.IsHostile(c.Faction,peer.Faction) ||
                       delta.LengthSquared()<1 || data.TownAt(pos)>=0) continue;
                    var target=pos+Vector3.Normalize(delta)*40;
                    if(!w.Walkability.TryStand(target.X,target.Z,target.Y,out float y) || Math.Abs(y-pos.Y)>6) continue;
                    target.Y=y;
                    if(!w.Walkability.LineOfSight(pos,target)) continue;
                    Approach(w,id,target);
                    d.NextCourtesy=w.GameHours+2;
                    break;
                }
                if(other.SectId!=d.SectId || other.Standing==0 || peer.InCombat || other.Censured(w) || d.Censured(w)) continue;
                int senior=other.Npc?other.NpcGrade:other.Standing==4?6:other.Instructor?4:other.Standing;
                if(senior<=d.NpcGrade) continue;
                // A senior can correct a junior's breathing but cannot supply live combat experience.
                if(d.ServiceHours>=1 && senior>=4 && other.Rank>=d.Rank && d.Injury==0) d.Train(1);
                if(Player(w,who) && (Multiplayer.On(w)?w.Players.Seats.Any(s=>!s.Away && s.Selection.Contains(who)):who==reader) && other.NextCourtesy<=w.GameHours) {
                    if(Order.Find(data.Db,d.SectId) is {} order)
                        w.SystemOf<Meitou.Simulation.Dialogue.DialogueSystem>()?.Say(w,id,order.Custom.Salute,4f);
                    else w.Post(c.Name+" salutes "+other.Office+" "+peer.Name+".");
                    other.NextCourtesy=w.GameHours+12;
                }
                d.NextCourtesy=w.GameHours+12;
                break;
            }
        }
    }
}

