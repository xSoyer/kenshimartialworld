using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Collections.Generic;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Items;
using Meitou.Simulation.Bodies;
using Meitou.Data.Gameplay.Bodies;

namespace FourGates;

sealed partial class Disciple
{
    public static readonly string[] Ranks={"Uninitiated","Third-rate","Second-rate","First-rate","Peak",
        "Transcendent","Unrestrained","Profound","Life and Death"};
    static readonly string[] Phases={"Early","Middle","Late","Peak"};
    static readonly string[] Levels={"Entry","Minor Accomplishment","Major Accomplishment","Perfection","Transcendence"};
    internal static readonly string[] Channels={"Lung","Large Intestine","Stomach","Spleen","Heart","Small Intestine",
        "Bladder","Kidney","Pericardium","Triple Burner","Gallbladder","Liver","Governing","Conception",
        "Penetrating","Girdling","Yin Heel","Yang Heel","Yin Linking","Yang Linking"};
    public int Rank,Stage,Qi,Learned,Page,Equipped=-1;
    public int Experience,Injury,Attempts,Opened,Purity,Policy=1,Deeds,PracticeCount;
    public ulong Nature;
    public bool Diagnosed;
    public readonly int[] Uses=new int[Art.All.Length];
    public int Trait(int index)=>Math.Min(5,(int)((Nature>>(index*8))%5)+1+(index==2 && Fortified?1:0));
    public string Constitution=>Special switch {1=>"Jade Bones",2=>"Deep Well",3=>"Clear Heart",4=>"Herbal Affinity",5=>"Reed Pulse",6=>"Stone Marrow",_=>Trait(2)<2?"Frail":Trait(2)>4?"Sturdy":"Ordinary"};
    public int Capacity=>DantianDamage>=3?0:(30+Rank*10+Stage*2+SoundChannels*2+Refinements+(Trait(5)-1)*2+(Special==2?8:0))*(4-DantianDamage)/4;
    public bool Complete=>Rank==8 && Stage==3;
    public static string RealmName(int rank,int stage)=>rank==0?Ranks[0]:Ranks[rank]+" / "+Phases[stage];
    public string Realm=>RealmName(Rank,Stage);
    public string Status=>$"{Realm}   Qi {Qi}/{Capacity}   Combat XP {ProgressText}/{Required}";
    // Keep the introductory six points for every starting character. The
    // target depends only on stable traits and stage, never on who is nearby.
    public int Required {
        get {
            if(Rank==0)return 6;
            int standard=10+Rank*Rank*2+Stage*3;
            int aptitude=94+10*(3-Trait(0))+9*(3-Trait(3));
            int senior=Rank<4?100:230+10*(Rank-4);
            return (standard*aptitude*senior+5000)/10000;
        }
    }
    internal void ScoredExperience() {
        if(DantianDamage<3 && Experience<Required) Experience++;
    }
    // Fractions belong to the fighter. Opponent limits use lasting IDs, not transient spawn slots.
    // A window starts at the first paid challenge. A dry rematch cannot extend it.
    readonly SortedDictionary<ulong,(double Until,int Count)> rematches=new();
    // Twentieths represent both 0.25 rematches and 0.10 real contacts exactly.
    int twentieths;
    internal bool FineProgress=>twentieths%5!=0;
    internal float CombatProgress=>Experience+twentieths/20f;
    internal static string FormatProgress(float value)=>value.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture);
    internal string ProgressText=>FormatProgress(CombatProgress);
    internal bool HasRematches=>twentieths!=0 || rematches.Count!=0;
    internal int ChallengeQuarters(ulong key,double hour) {
        if(key==0 || !NeedsPracticePoints)return 0;
        if(!rematches.TryGetValue(key,out var old) || old.Until<=hour)return 4;
        return old.Count switch {1=>2,2 or 3=>1,_=>0};
    }
    // Combat XP is stored in twentieths. Winning still depends on clean hits.
    internal static int ChallengeCredit(int scored,int conceded,int defences,int advantage) {
        if(advantage<0 || scored+conceded==0) return 0;
        if(scored>conceded) return advantage>=16?30:advantage>=8?25:20;
        if(scored+defences==0) return 2;
        // Two defended attacks count like one touch toward a loss, never toward winning.
        return Math.Min(18,2+(16*scored+8*defences)/Math.Max(1,conceded));
    }
    internal string BoutTip(int kind,bool worthy,ulong opponent,double hour,int advantage=0) {
        if(kind<2 && (!worthy || !NeedsPracticePoints || Experience>=DrillLimit))return "skills only";
        if(!worthy)return "0 XP (weaker)";
        if(!NeedsPracticePoints)return "0 XP (capped)";
        if(kind<2)return $"+{Math.Min(DrillLimit-Experience,kind+1)} XP";
        // A player with no martial record will get a fresh lasting ID on first interaction.
        int gain=opponent==0?4:ChallengeQuarters(opponent,hour);
        if(gain==0)return "0 XP (rematch)";
        string extra=gain<4?" rematch":"";
        float ceiling=ChallengeCredit(1,0,0,advantage)*gain/4/20f;
        return "up to "+FormatProgress(Math.Min(Required-CombatProgress,ceiling))+" XP"+extra;
    }
    internal int LearnFromBout(ulong opponent,double hour,bool worthy,bool tournament,int credit=20) {
        if(!worthy || !NeedsPracticePoints || credit<=0) return 0;
        int gain=tournament?4:ChallengeQuarters(opponent,hour);
        if(gain==0)return 0;
        if(!tournament) {
            if(gain==4) {
                foreach(var prior in rematches.Where(p=>p.Value.Until<=hour).Select(p=>p.Key).ToArray())
                    rematches.Remove(prior);
                rematches[opponent]=(hour+24,1);
            } else {
                var prior=rematches[opponent];
                rematches[opponent]=(prior.Until,prior.Count+1);
            }
        }
        int units=Math.Min(Math.Max(1,gain*credit/4),(Required-Experience)*20-twentieths);
        AddFraction(units);
        return (units+4)/5;
    }
    void AddFraction(int units) {
        twentieths+=units;
        while(twentieths>=20) { Experience++; twentieths-=20; }
    }
    internal void WriteRematches(BinaryWriter w,int version=36) {
        w.Write(version>=36?twentieths:twentieths/5); w.Write(rematches.Count);
        foreach(var (id,entry) in rematches){ w.Write(id); w.Write(entry.Until); w.Write(entry.Count); }
    }
    internal void ReadRematches(BinaryReader r,int version=36) {
        twentieths=r.ReadInt32();
        int n=r.ReadInt32();
        if((uint)twentieths>(version>=36?19u:3u) || (uint)n>100000)throw new InvalidDataException("Invalid challenge history");
        if(version<36)twentieths*=5;
        for(int i=0;i<n;i++){
            ulong id=r.ReadUInt64(); double until=r.ReadDouble(); int count=r.ReadInt32();
            if(id==0 || !double.IsFinite(until) || until<0 || count is <1 or >4 || !rematches.TryAdd(id,(until,count)))
                throw new InvalidDataException("Invalid challenge opponent");
        }
    }
    public int DrillLimit=>Required/2;
    public bool NeedsPracticePoints=>!Complete && DantianDamage<3 && Experience<Required;
    public string PracticeTip=>!NeedsPracticePoints?"":Experience<DrillLimit?
        $"Drills and spars give up to {DrillLimit}/{Required} combat XP.":$"Earn {FormatProgress(Required-CombatProgress)} more combat XP. Real melee gives 0.1 against weaker foes, 1 against peers and up to 1.5 against stronger foes.";
    public const string ChallengeTip="Challenge an equal or stronger fighter. Rematches give less XP for 24 hours.";
    // Optional NPC development goals. Neither gates advancement.
    internal static readonly int[] OpenLimits={0,3,5,8,11,15,18,19,20};
    internal static string OpeningRealm(int index)=>Ranks[Array.FindIndex(OpenLimits,n=>n>index)];
    public int ChannelGoal=>Math.Min(OpenLimits[Rank],Rank*2+Stage/2);
    internal int Circulation=>SoundChannels+Math.Max(0,FocusLevel(0)-1);
    public int ArtGoal=>Math.Min(6,Rank);
    public int Knowledge=>BitOperations.PopCount((uint)Learned)+(Signature==null?0:1)+Archive.Count;
    public bool Room=>Knowledge<Rank;
    public bool CanLearn(Design art)=>Room || Progress(art).pages>0;
    // Prefer the current curriculum. Other carried manuscripts compete on page
    // depth, with stable inventory order breaking ties between different arts.
    internal (Design? art,int page) NextManuscript(Inventory? bag) {
        (Design? art,int page) choice=default;
        if(bag==null || Rank==0 || DantianDamage>=3) return choice;
        foreach(var item in bag.All()) {
            var (art,page)=Folios.Read(item);
            if(art==null || !CanLearn(art) || Progress(art).pages>=page) continue;
            if(choice.art==null || (art==Lineage && choice.art!=Lineage) ||
               ((art==Lineage)==(choice.art==Lineage) && page>choice.page)) choice=(art,page);
        }
        return choice;
    }
    public string Full=>Rank==0?"Reach Third-rate to learn an art.":"Art slots full. Forget an art or advance a realm to learn another.";
    public int BaseRisk=>Rank==0 || Stage!=3 ? 0 : Math.Clamp(9*Rank+10-2*Trait(3)-Purity/5-(Experience-Required)/3-RiskRelief,0,65);
    public const string ShatteredNotice="Dantian shattered. Permanently Uninitiated.";
    public string Need=>DantianDamage>=3?"Dantian shattered":Complete?"Final stage":Injury>0?"Heal internal injury":Qi<Capacity?$"Qi {Qi}/{Capacity}":
        Experience<Required?$"Combat XP {ProgressText}/{Required}":"";
    public string NextStep=>DantianDamage>=3?"Dantian shattered|Cannot cultivate":Complete?"Final stage reached":
        Injury>0?"Meditate to heal|internal injury":
        Qi<Capacity?"Meditate when safe|Shift-click for a job":
        Experience<DrillLimit?"Practise forms or spar|Drills reach "+DrillLimit+"/"+Required:
        Experience<Required?"Challenge or fight|Peers give full XP":
        "Ready to advance|Check the odds first";
    public string Requirements=>RequirementsWith(0);
    internal string RequirementsWith(int guidance)=>DantianDamage>=3?"Dantian shattered   Permanently   Uninitiated":Complete?"Final stage reached":
        (Injury>0?"Heal internal injury   ":"")+
        (Qi<Capacity?$"Need {Capacity-Qi} Qi   ":"")+
        (Experience<Required?$"Need {FormatProgress(Required-CombatProgress)} combat XP   ":"")+
        $"Success {100-Math.Max(0,Risk-guidance)}%"+(guidance>0?$" (+{guidance})":"");
    public string Channel=>Opened==20?"All channels open":Opened>=OpenLimits[Rank]?$"{Opened} open / Next at {OpeningRealm(Opened)}":$"{Channels[order[Opened]]}   /   {Opened} of 20 open   /   15 qi";
    public string Flow=>new[]{"Conserve","Balanced","Force","Suppress"}[Policy];
    public string Profile=>Diagnosed?$"Talent {Trait(0)}   Affinity {Trait(1)}   Body {Trait(2)}   Comprehension {Trait(3)}   Channels {Trait(4)}   Core {Trait(5)}":"Examine to reveal aptitude";
    public int Level(int i)=>i==Design.Slot && Signature is {} a?
        Math.Min(Pages,Drills>=a.Goal(4)?4:Drills>=a.Goal(3)?3:Drills>=a.Goal(2)?2:Drills>=a.Goal(1)?1:0):Math.Min(CommonLimit(i),Uses[i] switch {>=300=>4,>=140=>3,>=55=>2,>=12=>1,_=>0});
    public string Mastery(int i)=>Levels[Level(i)];
    public int Favoured=>(int)(Nature%((ulong)Art.All.Length));
    public float Force=>DantianDamage>=3 || Policy==3 ? 0 : Math.Max(0,.04f*Rank+.0075f*Stage+(Sound(14)?.02f:0)-.015f*Injury);
    public void Train(int gain)
    {
        if(DantianDamage>=3) return;
        Qi=Math.Min(Capacity,Qi+gain*2);
    }
    // Fractions belong to this character, independent of who starts the next job.
    double breath,qiPart,healing;
    internal float BreathProgress=>(float)(Injury>0?healing:breath);
    internal bool NeedsPractice=>DantianDamage<3 && (Injury>0 || Qi<Capacity ||
        (Mission && Sessions<(Standing==1?2:6)) || NeedsExamBreaths);
    public double VisibleQi=>Math.Min(Capacity,Qi+qiPart);
    // Keep the retired fractional counter as zero padding for legacy saves.
    internal void SaveBreath(BinaryWriter b) { b.Write(breath); b.Write(qiPart); b.Write(0d); b.Write(healing); }
    internal void ReadBreath(BinaryReader b) {
        static double Read(BinaryReader reader) {
            double x=reader.ReadDouble();
            return x>=0 && x<1?x:throw new InvalidDataException("Invalid meditation progress");
        }
        breath=Read(b); qiPart=Read(b); _ = Read(b); healing=Read(b);
    }
    internal void HashBreath(ref StateHasher h) { h.Add(breath); h.Add(qiPart); h.Add(0d); h.Add(healing); }
    static int Credit(int current,int cap,ref double fraction,double earned) {
        fraction+=earned;
        int whole=(int)(fraction+1e-9);
        fraction=current+whole>=cap?0:Math.Max(0,fraction-whole);
        return Math.Min(cap,current+whole);
    }
    public void Meditate(bool guided,bool impaired)=>Breathe(.5,guided,impaired);
    internal void Breathe(double hours,bool guided,bool impaired,double rate=1) {
        if(DantianDamage>=3 || hours<=0 || !double.IsFinite(hours)) return;
        double time=hours*2;
        if(Injury>0) {
            Injury-=Credit(0,Injury,ref healing,time*RecoveryGain);
            return;
        }
        while(time>1e-10) {
            double part=Math.Min(time,1-breath);
            time-=part;
            breath+=part;
            int energy=Gains(guided,impaired);
            Qi=Credit(Qi,Capacity,ref qiPart,energy*part*rate*(1+Circulation/100.0));
            if(breath<1-1e-9) break;
            breath=0;
            ExamBreath();
            if(!impaired && Method==2) Purity=Math.Min(100,Purity+1);
            if(++PracticeCount%4==0) Purity=Math.Min(100,Purity+Trait(1)+(Sound(9)?1:0));
            if(impaired && Sound(2)) Purity=Math.Min(100,Purity+1);
            if(Mission) Sessions=Math.Min(Standing==1?2:6,Sessions+1);
        }
    }
    int Gains(bool guided,bool impaired) {
        int gain=guided?6:3;
        if(impaired) gain=1;
        int energy=gain*2;
        if(!impaired) {
            if(Sound(0)) energy+=1+Refinements/10;
            if(Sound(13)) energy+=2;
            if(Method==1) energy+=3;
            if(Method==2) energy=Math.Max(1,energy-3);
            if(Special==2) energy+=2;
        }
        if((PracticeCount+1)%3==0) energy+=Trait(1)+(Sound(7)?2:0);
        return energy;
    }
    // Additional levels only. Legacy openings therefore start at level one.
    readonly byte[] refinements=new byte[20];
    internal static readonly int[] ChannelCosts={15,35,50,70,95,125,160,200,250};
    // The first Opened entries are the actual opening history. Severing disables its tail.
    readonly byte[] order=Enumerable.Range(0,20).Select(i=>(byte)i).ToArray();
    internal int ChannelAt(int ordinal)=>order[ordinal];
    internal bool HasOrder { get { for(int i=0;i<Opened;i++) if(order[i]!=i)return true; return false; } }
    internal bool HasChannel(int i)=>(uint)i<20 && Array.IndexOf(order,(byte)i,0,Opened)>=0;
    internal bool Sound(int i)=>(uint)i<20 && Array.IndexOf(order,(byte)i,0,SoundChannels)>=0;
    internal bool MeetsChannel(int number)=>number==0 || Sound(number-1);
    internal int ChannelLevel(int i)=>HasChannel(i)?1+refinements[i]:0;
    internal int Refinements {
        get { int total=0; for(int i=0;i<SoundChannels;i++) total+=refinements[order[i]]; return total; }
    }
    internal void SaveLevels(BinaryWriter b,bool ordered=false) {
        if(ordered)b.Write(order);
        b.Write(refinements);
    }
    internal void LoadLevels(BinaryReader b,bool ordered=false) {
        if(ordered) {
            for(int i=0;i<20;i++) {
                byte id=b.ReadByte();
                if(id>=20 || (id<12)!=(i<12) || Array.IndexOf(order,id,0,i)>=0)
                    throw new InvalidDataException("Invalid channel order");
                order[i]=id;
            }
        }
        for(int i=0;i<20;i++) {
            byte n=b.ReadByte();
            if(n>8 || (!HasChannel(i) && n!=0) || (DantianDamage<3 && n>Rank))
                throw new InvalidDataException("Invalid meridian level");
            refinements[i]=n;
        }
    }
    internal string Refine(int i,int expected) {
        if(DantianDamage>=3) return ShatteredNotice;
        if(Severed>0) return "Repair severed channels with a scar bath first.";
        if(Injury>0) return "Recover through meditation first.";
        if(!HasChannel(i) || ChannelLevel(i)!=expected) return "Select the channel again.";
        if(expected>=ChannelCosts.Length) return "Fully refined.";
        if(expected>Rank) return "Requires "+Ranks[expected]+".";
        int cost=ChannelCosts[expected];
        if(Qi<cost) return $"Need {cost} qi.";
        Qi-=cost;
        refinements[i]++;
        return $"{Channels[i]} level {expected+1}. Qi capacity {Capacity}.";
    }
    internal void RefineAtRest() {
        if(Rank==0 || SoundChannels==0 || Severed>0 || Injury>0 || Qi<Capacity) return;
        int best=order[0];
        // Break ties by fighting style without neglecting other channels.
        int focus=Styles78.Benefit(this,"Medical")>0?3:Form switch {2=>6,3 or 4=>1,-1=>0,_=>5};
        for(int k=1;k<SoundChannels;k++) {
            int i=order[k];
            if(refinements[i]<refinements[best] || (i==focus && refinements[i]==refinements[best])) best=i;
        }
        int level=ChannelLevel(best);
        if(level<=Rank && Qi>=ChannelCosts[level]) Refine(best,level);
    }
    public string Open(int index=-1)
    {
        if(DantianDamage>=3) return ShatteredNotice;
        if(Severed>0) return "Repair severed channels with a scar bath first.";
        if(Opened>=OpenLimits[Rank] || Qi<15) return Channel;
        if(Injury>0) return "Recover through meditation first.";
        if(index==-1) index=order[Opened];
        if((uint)index>=20 || HasChannel(index)) return "Select a sealed channel.";
        if(index>=12 && Opened<12) return "Open the twelve primary channels first.";
        int slot=Array.IndexOf(order,(byte)index);
        (order[slot],order[Opened])=(order[Opened],order[slot]);
        Qi-=15;
        Opened++;
        string name=Channels[index];
        Purity=Math.Min(100,Purity+Trait(4));
        return name+" opened. +2 capacity / "+Meridian.Benefits[index];
    }
    public string Advance(int guidance=0)
    {
        if(DantianDamage>=3) return ShatteredNotice;
        if(Complete) return Realm;
        if(Injury>0) return "Meditate to recover from internal injury.";
        if(Need.Length>0) {
            if(!NeedsPracticePoints || Qi<Capacity || Experience<DrillLimit)
                return Need+". "+NextStep.Replace("|",". ")+".";
            return Need+". "+PracticeTip+"  Challenge gives +1 against a fresh rival. Rematches give less for 24 hours.";
        }
        // Saved attempts and a stable roll prevent a reload rerolling the same attempt.
        var roll=Rng.Mix(Nature+(ulong)++Attempts)%100;
        Qi=0; qiPart=0;
        int risk=Math.Max(0,Risk-Math.Clamp(guidance,0,18)); Clarity=Elixir=false;
        if((int)roll<risk) {
            Injury=Math.Max(1,8-Trait(2)); Purity=Math.Max(0,Purity-5);
            var scar=RiskScars();
            return DantianDamage>=3?ShatteredNotice:"Qi deviation. Rest and meditate before trying again."+scar;
        }
        if(Rank==0 || Stage==3) { Rank++; Stage=0; } else Stage++;
        Experience=PracticeCount=twentieths=0;
        breath=0;
        return "Breakthrough! "+Realm;
    }
    public bool Spend(int amount)
    {
        if(!CanSpend(amount)) return false;
#if ART_AUDIT
        AuditTrace.Active?.Spend(this,QiCost(amount));
#endif
        Qi-=QiCost(amount);
        return true;
    }
    public void ExperienceOf(bool defence,bool unarmed,int? opponentAdvantage=0)
    {
        if(DantianDamage>=3) return;
        ExamContact();
        if(MasterGoal>1) MasterGoal--;
        Contact();
        // Only real contacts reach this path. One full XP plus at most ten twentieths.
        if(opponentAdvantage is int gap) {
            if(gap<0)AddFraction(2);
            else {
                Experience++;
                if(gap>=8)AddFraction(gap>=16?10:5);
            }
        }
        PracticeCount=0;
        foreach(var art in Loadout()) {
            bool specialised=Depth.School(art.Design)?.Guard==defence;
            bool relevant=art.Form switch {0=>!defence&&!unarmed,1=>!defence&&unarmed,3 or 4=>defence,_=>true};
            if(specialised || relevant)
                PracticeOne(art,(Favoured==art.Form?2:1)+(Trait(0)==5?1:0)+(specialised?1:0));
        }
    }
    public void SaveMartial(BinaryWriter b)
    {
        b.Write(Nature); b.Write(Diagnosed);
        foreach(var value in new[]{Stage,Experience,Injury,Attempts,Opened,Purity,Policy,Deeds,PracticeCount}) b.Write(value);
        foreach(int value in Uses) b.Write(value);
    }
    public void ReadMartial(BinaryReader b)
    {
        Nature=b.ReadUInt64(); Diagnosed=b.ReadBoolean();
        Stage=b.ReadInt32(); Experience=b.ReadInt32(); Injury=b.ReadInt32(); Attempts=b.ReadInt32();
        Opened=b.ReadInt32(); Purity=b.ReadInt32(); Policy=b.ReadInt32(); Deeds=b.ReadInt32(); PracticeCount=b.ReadInt32();
        for(int i=0;i<Uses.Length;i++) Uses[i]=b.ReadInt32();
        if(Stage is <0 or >3 || (Rank==0 && Stage!=0) || Experience<0 || Injury is <0 or >20 || Attempts<0 ||
            Opened is <0 or >20 || Purity is <0 or >100 || Policy is <0 or >3 || Uses.Any(n=>n is <0 or >300) ||
            Deeds<0 || PracticeCount<0) throw new InvalidDataException("Invalid martial profile");
    }
    public void HashMartial(ref StateHasher h)
    {
        h.Add(NextTechnique); h.Add(MirrorUntil); h.Add(Nature); h.Add(Diagnosed); h.Add(Stage); h.Add(Experience); h.Add(Injury); h.Add(Attempts);
        h.Add(Opened); if(HasOrder)foreach(byte n in order) h.Add((int)n); foreach(byte n in refinements) h.Add((int)n); h.Add(Purity); h.Add(Policy); h.Add(Deeds); h.Add(PracticeCount);
        foreach(var value in Uses) h.Add(value);
        h.Add(twentieths); h.Add(rematches.Count);
        foreach(var (id,entry) in rematches){ h.Add(id); h.Add(entry.Until); h.Add(entry.Count); }
    }
}

sealed partial class Path
{
    // Never allocate persistent ids in a combat callback. Active combatants are attached in SlowWorld.
    readonly Dictionary<CharacterId,Disciple> pending=new();
    static Disciple Create(World w,CharacterId id)
    {
        var c=w.Characters.Cold(id.Slot)!;
        var d=new Disciple{Nature=Rng.Mix(w.Seed^((ulong)(uint)id.Generation<<32)^(uint)id.Slot)};
        if(c.IsPlayer) Afterfall.OriginOf(c.RecordId)?.Begin(d);
        else if(c.Stats!=null) {
            d.Rank=InitialRank(c);
            if(d.Rank>0) {
                d.Opened=d.Rank*2;
                d.Qi=d.Capacity;
                d.Equipped=c.Fighter?.Unarmed==true?1:new[]{0,2,3,4,5}[Math.Abs(c.Faction%5)];
                // Leave a slot for the school's text when assigned to teach it or carrying its weapon.
                var order=Places(w) is {} map && (uint)c.Faction<map.Factions.Count ?
                    Order.Find(map.Db,map.Factions[c.Faction].Id):null;
                bool reserve=order!=null && (order.Signature.Target==c.Fighter?.WeaponSkill || SectDress.Grade(order,c)>=2);
                // A wandering carrier gets the same chance to actually study
                // a physical manual instead of filling every slot on spawn.
                reserve|=d.NextManuscript(c.Inventory).art!=null;
                int initial=d.Rank-(reserve?1:0);
                // Skilled native disciples can study a second physical teaching.
                // Keep at least one free combat art when their weapon differs.
                if(order!=null && d.Rank>=2 && SectDress.Grade(order,c)>=2 &&
                   Disciplines.All.Any(a=>a.Sect==order.Code && a.Standing==2 &&
                       (a.Art.Focus is <5 or 6 or >12 || a.Art.Target==c.Fighter?.WeaponSkill))) initial--;
                if(initial>0) d.Learned|=1<<d.Equipped; else d.Equipped=-1;
                for(int i=1;i<initial;i++) d.Learned|=1<<((d.Equipped+i)%Art.All.Length);
            }
        }
        return d;
    }
    Disciple? Combatant(World w,CharacterId id)
    {
        if(!w.Characters.IsAlive(id) || w.Characters.Cold(id.Slot) is not {} c) return null;
        if(!c.LastingId.IsNone && students.TryGetValue(c.LastingId.Value,out var known)) return known;
        if(c.Stats==null || c.Animal!=null || c.Fighter?.IsAnimal==true) return null;
        if(!pending.TryGetValue(id,out var d)) pending.Add(id,d=Create(w,id));
        return d;
    }
    void Attach(World w)
    {
        if(pending.Count==0) return;
        foreach(var (id,d) in pending) {
            if(!w.Characters.IsAlive(id)) continue;
            var key=w.LastingIds.GetOrGive(id);
            if(key.IsNone) continue;
            students[key.Value]=d;
            Track(w,id,w.Characters.Cold(id.Slot)!,d);
            RestoreFighter(w,id,d);
        }
        pending.Clear();
    }
    string Circulate(World w,CharacterId id,Disciple d,Move action,int page=0,int seat=0)
    {
        if(action==Move.Job) {
            if(page==2 && !w.Characters.Cold(id.Slot)!.Jobs.Exists(j=>j.Type==MeditationJob.Type))
                return "No meditation job assigned.";
            return ToggleJob(w,id,page==1);
        }
        if(d.DantianDamage>=3 && action!=Move.Diagnose) return Disciple.ShatteredNotice;
        if(action==Move.Step) return Step(w,id,d);
        if(action==Move.Policy) { string change=d.SetPolicy(page); Realm.Apply(w,id,d); return change; }
        if(action==Move.Diagnose) { d.Diagnosed=true; return d.Constitution+" / favours "+Art.All[d.Favoured].Name; }
        if(!Quiet(w,id)) return "Stand still outside combat.";
        // Page encodes the selected channel and its expected level to reject stale clicks.
        if(action==Move.Open && page>20) {
            var result=d.Refine((page-1)%20,(page-1)/20);
            Realm.Apply(w,id,d);
            return result;
        }
        if(action==Move.Open) return d.Open(page-1);
        if(d.Qi<10 || d.Injury>0) return "Need 10 qi and healthy meridians.";
        var best=CharacterId.None;
        float distance=50*50;
        for(int i=0;i<w.Characters.HighWater;i++) {
            if(!w.Characters.Previous[i].Alive || i==id.Slot || w.Characters.Cold(i) is not {IsPlayer:true,Stats:not null} other) continue;
            var target=w.Characters.IdOf(i);
            float gap=Vector3.DistanceSquared(At(w,id),At(w,target));
            if(Multiplayer.On(w) && !NetworkCommands.Controls(w,seat,target)) continue;
            if(gap>distance || !Quiet(w,target) ||
                (students.TryGetValue(other.LastingId.Value,out var existing)&&existing.Qi==existing.Capacity)) continue;
            best=target; distance=gap;
        }
        if(best.IsNone) return "No resting companion within 50 units needs qi.";
        var key=w.LastingIds.GetOrGive(best);
        if(!students.TryGetValue(key.Value,out var receiver)) students[key.Value]=receiver=Create(w,best);
        int amount=Math.Min(receiver.Capacity-receiver.Qi,8);
        receiver.Qi+=amount; d.Qi-=10;
        return $"Shared {amount} qi with {w.Characters.NameOf(best)}.";
    }
}

