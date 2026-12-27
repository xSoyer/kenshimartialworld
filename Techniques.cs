using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Combat;
using Meitou.Simulation;
using Meitou.Simulation.Combat;

namespace FourGates;

// IDs are stable so art order in older saves stays meaningful. Native techniques stay
// disabled in the general catalogue. Only the eligible attacker's chooser sees one.
static class Techniques
{
    internal static readonly string[] Names={"Twin Reeds","Sealing Palm","Passing Swallow","Mirror Riposte","Stone Gate","Split the Mountain"};
    internal static readonly string[] Hints={
        "Right cut / double strike + bleed / 8 qi",
        "Unarmed thrust / disrupt enemy qi / 7 qi",
        "Defend / speed burst / 12 qi",
        "Defend / return force within 3s / 6 qi",
        "Heavy hit / brace against impact / 9 qi",
        "High / pierce armour / 10 qi"
    };
    internal static readonly int[] Costs={8,7,12,6,9,10};
    static readonly Gate[] Sides={Gate.Left,Gate.Thrust,0,0,0,Gate.Overhead};
    internal static string Id(int art)=>"murim-strike-"+art;
    internal static IEnumerable<FcsRecord> Build(GameDatabase db)
    {
        foreach(var row in db.OfType(FcsRecordType.CombatTechnique)) {
            int art=row.BaseName switch {"Downward combo"=>0,"ma shotei L"=>1,"heavy downcut v2"=>5,_=>-1};
            if(art<0 || row.GetBool("disabled")) continue;
            var record=row.ToFcsRecord();
            record.StringId=Id(art);
            record.Name=Names[art];
            record.Bools["disabled"]=true;
            record.Floats["chance"]=1;
            if(art==0) {
                record.Bools["sabre"]=true;
                record.Bools["polearm"]=true;
                record.Floats["anim speed mult"]=1.16f;
            }
            if(art==1) record.Floats["min skill"]=-100;
            if(art==5) record.Ints["max simultaneous hits"]=1;
            yield return record;
        }
    }

    static readonly ConditionalWeakTable<IReadOnlyList<CombatTechnique>,CombatTechnique[][]> special=new();
    static CombatTechnique[][] Options(IReadOnlyList<CombatTechnique> all)
    {
        var sets=new CombatTechnique[6][];
        var off=all.Select(t=>t.Disabled?t:t with{Disabled=true}).ToArray();
        foreach(int art in new[]{0,1,5}) {
            var set=sets[art]=(CombatTechnique[])off.Clone();
            int i=Array.FindIndex(set,t=>t.StringId==Id(art));
            if(i>=0) set[i]=set[i] with{Disabled=false};
        }
        return sets;
    }

    // Called from parallel Act. Read only state committed before the phase.
    internal static int Candidate(Disciple? d,Gate requested,bool unarmed,long now)=>
        Candidate(d,requested,unarmed,now,out _);
    internal static int Candidate(Disciple? d,Gate requested,bool unarmed,long now,out int fallback)
    {
        fallback=-1;
        if(d==null || !d.Favour(true) || d.Equipped<0 || now<d.NextTechnique) return -1;
        int first=-1,best=int.MinValue;
        foreach(var entry in d.Loadout()) {
            int art=entry.Form;
            // Leave an ordinary attack for contact-based follow-ups. Otherwise a
            // second primary could monopolize recovery after every swing.
            if(d.FollowUp && d.CanSecond(entry,now) && (art==4 || (art==1 && unarmed) ||
                (art==0 && !unarmed && d.HeldSkill!=Meitou.Data.Gameplay.Bodies.StatsEnumerated.Blunt))) return -1;
            if(art is not (0 or 1 or 5) || (art==1)!=unarmed ||
                (requested!=0 && requested!=Sides[art]) || !d.CanTrigger(entry,now)) continue;
            int priority=entry.Level*2-(art==d.LastAttackForm?1:0);
            if(d.Qi*3<d.Capacity) priority-=Costs[art];
            if(priority>best) {
                if(first!=art) fallback=first;
                first=art; best=priority;
            } else if(first!=art) fallback=art;
        }
        return first;
    }
    internal static int Pick(IReadOnlyList<CombatTechnique> all,int art,in AttackQuery query,float roll)
    {
        var set=special.GetValue(all,Options)[art];
        return TechniqueChooser.ChooseAttack(set,query,roll,out _);
    }
}

sealed partial class Disciple
{
    // Short-lived combat state is discarded at save/load, as with the manual guard.
    internal long NextTechnique,MirrorUntil;
    internal string LastMove="";
    // Presentation only. The inspector reads this on its existing snapshot.
    // No notification queue, saved timer, simulation hook or extra network command.
    long cueUntil;
    internal long CueSerial;
    internal EquippedArt CueArt;
    internal bool CueFinish;
    internal void MarkArt(int form,bool second=false,Motion? motion=null) {
        CueArt=default;
        foreach(var entry in Loadout()) {
            if(motion is {} m && !MotionPreference.Fits(entry.Design,m)) continue;
            if(entry.Form!=form || entry.Pages<2 || (second ? Rule(entry) is not (1 or 3) || entry.Level<2 : !AllowsPrimary(entry))) continue;
            if(entry.Level>CueArt.Level || CueArt.Pages==0) CueArt=entry;
        }
    }
    string? cue;
    internal void ShowForm(long tick,float dt,string move,string result) {
        CueSerial++; CueFinish=false;
        LastMove=move;
#if ART_AUDIT
        AuditTrace.Active?.Trigger(this,move,result);
#endif
        cue=move+"   /   "+result;
        cueUntil=tick+(long)Math.Ceiling(2.25/dt);
    }
    internal string? RecentForm(long tick)=>tick<cueUntil && !Concealed?cue:null;
    internal int LastAttackForm=-1,LastDefenceForm=-1,LastOffensiveSecond=-1,LastDefensiveSecond=-1;
    internal bool CanTrigger(EquippedArt art,long tick)=>art.Pages>=2 && AllowsPrimary(art) &&
        tick>=NextTechnique && CanSpend(Techniques.Costs[art.Form]);
    internal bool CanSecond(EquippedArt art,long tick)=>Rule(art) is 1 or 3 && art.Pages>=2 && art.Level>=2 &&
        tick>=NextTechnique && CanSpend(Depth.Costs[art.Form]);
    internal bool CanTrigger(long tick)=>Loadout().Any(art=>CanTrigger(art,tick));
    internal bool CanSecond(long tick)=>Loadout().Any(art=>CanSecond(art,tick));
    internal bool PrimaryReady(int form,long tick) {
        if(Equipped<0 || tick<NextTechnique) return false;
        foreach(var entry in Loadout())
            if(entry.Form==form && CanTrigger(entry,tick)) return true;
        return false;
    }
    internal int FormLevel(int form) {
        int level=-1;
        foreach(var art in Loadout())
            if(art.Form==form && art.Pages>=2 && (AllowsPrimary(art) || form==2 && AllowsSpecial(art))) level=Math.Max(level,art.Level);
        return level;
    }
    internal bool CanSpend(int amount)=>DantianDamage<3 && Policy is 1 or 2 && Injury==0 && Qi>=QiCost(amount)+(Policy==1?Capacity/3:0);
    internal void Trigger(long tick,float dt,int seconds,int form)
    {
        FollowUp=true;
        NextTechnique=tick+(long)Math.Ceiling(Recovery(seconds)/dt);
        MarkArt(form);
        ShowForm(tick,dt,Techniques.Names[form],form switch {
            0=>"Bleeding cut",1=>"Palm strike",2=>"Footwork",3=>"Counter ready",4=>"Braced",_=>"Armour piercing"});
    }
}

sealed partial class Path : ICombatSpeedFilter
{
    public float Rate(World world,in CombatSpeedAsk ask)
    {
        if(ask.Kind is not (CombatSpeedKind.Attack or CombatSpeedKind.Block)) return ask.Rate;
        if(Trained(world,ask.Character) is not {} d) return ask.Rate;
        int speed=d.SpeedChange(ask.Kind==CombatSpeedKind.Attack);
        int total=0,best=0;
        foreach(var entry in d.Loadout()) {
            int value=ask.Kind==CombatSpeedKind.Attack?entry.Art.AttackSpeed(entry.Level):entry.Art.BlockSpeed(entry.Level);
            total+=value;
            best=Math.Max(best,value);
        }
        float bonus=Art.Combined(total,best);
        return ask.Rate*(1+(bonus+speed)/100f)*d.ImpairmentRate(world.Tick,ask.Kind==CombatSpeedKind.Attack);
    }

    readonly HashSet<CharacterId> quickSteps=new();
    void DefenceArt(World w,in CombatDefence e,Disciple d)
    {
        if(d.Equipped<0 || e.Tick<d.NextTechnique || !d.Favour(false)) return;
        int chosen=-1,best=int.MinValue;
        var situation=Exchange.Read(w,e.Defender,e.Attacker,null);
        foreach(var entry in d.Loadout()) {
            if(entry.Form is not (2 or 3) || !d.CanTrigger(entry,e.Tick)) continue;
            if(entry.Form==2 && (d.FootworkMode!=0 || swift.ContainsKey(e.Defender) ||
                w.Characters.Cold(e.Defender.Slot)?.Medical is {LegsMessedUp:true} or {Incapacitated:true})) continue;
            bool evade=situation.Pressed || situation.Hurt || e.Kind==CombatDefenceKind.Dodged;
            int score=entry.Level+(entry.Form==(evade?2:3)?5:0)-(entry.Form==d.LastDefenceForm?1:0);
            if(score>best) { chosen=entry.Form; best=score; }
        }
        if(chosen==2) quickSteps.Add(e.Defender);
        if(chosen==3 && d.Spend(6)) {
            d.LastDefenceForm=3;
            d.Trigger(e.Tick,w.TickSeconds,5,3);
            d.MirrorUntil=e.Tick+(long)Math.Ceiling(3/w.TickSeconds);
        }
    }
    void ResolveSteps(World w)
    {
        foreach(var id in quickSteps)
            if(w.Characters.IsAlive(id) && Trained(w,id) is {} d && d.CanTrigger(w.Tick)) Step(w,id,d);
        quickSteps.Clear();
    }

    // The fourth teaching has first refusal on a primary's opening. An
    // unsuitable contact or insufficient qi still allows a regular finisher.
    static bool SchoolFinish(Disciple d,Disciple? foe,ref DamagePacket p,long tick,float dt,bool attack,bool fists,bool mobile,int mask,Exchange situation) {
        float force=p.Blunt+p.Cut+p.Pierce;
        EquippedArt art=default;
        int best=int.MinValue;
        foreach(var candidate in d.Loadout()) {
            if(d.Rule(candidate)!=1 || candidate.Pages<4 || candidate.Level<4 ||
               Depth.School(candidate.Design) is not {} school || school.Guard==attack) continue;
            bool ready=school.Code switch {
                "court"=>p.Cut>0,
                "sun"=>!fists && force>=25,
                "iron"=>force>=30,
                "scroll"=>p.Pierce>0,
                "shadow"=>!fists && p.Cut>0,
                "reed"=>mobile && p.Cut>0,
                "chain"=>fists && p.Blunt>0,
                "wheel"=>!fists && p.Blunt>0,
                "mist"=>mobile && p.Blunt>0,
                "eclipse"=>!fists && p.Cut>0 && (foe==null || foe.Qi*2<=foe.Capacity),
                _=>false
            };
            if(!ready) continue;
            int cost=d.FinisherCost(candidate.Form,school.Cost(candidate.Form,mask));
            if(!d.CanSpend(cost)) continue;
            int priority=(situation.Opening(school.Code,attack,mobile,force)?10:0)-cost;
            if(priority>best) { art=candidate; best=priority; }
        }
        if(best!=int.MinValue && Depth.School(art.Design) is {} s && d.SpendFinish(art.Form,s.Cost(art.Form,mask))) {
            switch(s.Code) {
                case "court":
                    p=p with{Cut=.5f*p.Cut};
                    d.MirrorUntil=tick+(long)Math.Ceiling(3/dt);
                    break;
                case "sun":
                    p=p with{ArmourPenetration=Math.Min(.95f,p.ArmourPenetration+.32f),Blunt=p.Blunt+.16f*force};
                    break;
                case "iron":
                    p=p with{Cut=.65f*p.Cut,Blunt=.55f*p.Blunt,Pierce=.75f*p.Pierce};
                    break;
                case "scroll":
                    p=p with{Pierce=.35f*p.Pierce};
                    d.Qi=Math.Min(d.Capacity,d.Qi+4);
                    break;
                case "shadow":
                    p=p with{Pierce=p.Pierce+.28f*p.Cut,BleedMultiplier=p.BleedMultiplier*1.4f};
                    break;
                case "reed":
                    p=p with{Cut=.4f*p.Cut,Pierce=.8f*p.Pierce};
                    break;
                case "chain":
                    if(foe is {Qi:>0}) { foe.Qi=Math.Max(0,foe.Qi-14); p=p with{Blunt=p.Blunt*1.2f}; }
                    else p=p with{Blunt=p.Blunt*1.45f};
                    break;
                case "wheel":
                    p=p with{Blunt=p.Blunt*1.35f,ArmourPenetration=Math.Min(.95f,p.ArmourPenetration+.15f)};
                    break;
                case "mist":
                    p=p with{Blunt=.4f*p.Blunt,Cut=.85f*p.Cut};
                    break;
                case "eclipse":
                    p=p with{Cut=p.Cut*1.4f,BleedMultiplier=p.BleedMultiplier*1.25f};
                    break;
            }
            d.CueArt=art;
            d.ShowForm(tick,dt,s.Move+(d.Injury>0?" / Qi deviation":""),s.Code switch {
                "court"=>"Counter ready","sun"=>"Armour piercing","iron"=>"Braced","scroll"=>"Qi restored",
                "shadow"=>"Bleeding cut","reed"=>"Deflected","chain"=>"Breaking strike","wheel"=>"Crushing blow",
                "mist"=>"Evaded force",_=>"Finishing cut"});
            d.CueFinish=true;
            d.NextTechnique=tick+(long)Math.Ceiling(d.Recovery(situation.Opening(s.Code,attack,mobile,force)?5:6)/dt);
            d.FollowUp=false;
            return true;
        }
        return false;
    }

    // A primary leaves an opening. Once its recovery ends, spend that opening
    // on a situational finisher or let the ordinary second form resolve.
    internal static void FinishForm(Disciple d,Disciple? opponent,ref DamagePacket p,long tick,float dt,bool attack,bool fists,bool mobile,Motion motion=FourGates.Motion.Native,Exchange situation=default) {
        if(!d.FollowUp || tick<d.NextTechnique || d.Equipped<0) return;
        float force=p.Blunt+p.Cut+p.Pierce;
        if(force<=0) return;
        int mask=0;
        foreach(var art in d.Loadout()) if(art.Pages>=2 && d.Rule(art)!=5) mask|=1<<art.Form;
        if(SchoolFinish(d,opponent,ref p,tick,dt,attack,fists,mobile,mask,situation)) return;
        foreach(var art in d.Loadout()) {
            if(attack && !MotionPreference.Fits(art.Design,motion)) continue;
            if(d.Rule(art)!=1 || art.Pages<3 || art.Level<3) continue;
            int i=art.Form;
            bool ready=i switch {
                0=>attack && !fists && p.Cut>=15,
                1=>attack && fists && p.Blunt>0 && opponent!=null && opponent.Qi*2<=opponent.Capacity,
                2=>!attack && mobile && p.Pierce>0,
                3=>!attack && p.Cut>=10,
                4=>attack && force>=30,
                5=>!attack && p.Blunt>=15,
                _=>false
            };
            if(!ready || !d.SpendFinish(i,Depth.FinishCost(i,mask))) continue;
            p=i switch {
                0=>p with{Pierce=p.Pierce+.24f*p.Cut,ArmourPenetration=Math.Min(.95f,p.ArmourPenetration+.12f)},
                1=>p with{Blunt=p.Blunt*1.35f},
                2=>p with{Pierce=p.Pierce*.45f,Cut=p.Cut*.85f},
                3=>p with{Cut=p.Cut*.5f,Blunt=p.Blunt+.2f*p.Cut},
                4=>p with{Blunt=p.Blunt+.3f*force,ArmourPenetration=Math.Min(.95f,p.ArmourPenetration+.08f)},
                _=>p with{Blunt=p.Blunt*.55f}
            };
            d.NextTechnique=tick+(long)Math.Ceiling(d.Recovery(6)/dt);
            d.ShowForm(tick,dt,Depth.Finish[i]+(d.Injury>0?" / Qi deviation":""),attack?"Finishing blow":"Guard");
            d.CueArt=art; d.CueFinish=true;
            d.FollowUp=false;
            return;
        }
    }
    // Second techniques resolve at intended contact.
    // They share the primary's cooldown, so a single blow cannot spend twice.
    static void ApplySecond(World w,ref DamagePacket p,in PendingHit hit,Disciple? a,Disciple? v,Motion motion) {
        if(p.Cut+p.Blunt+p.Pierce<=0) return;
        static int Choose(Disciple d,long tick,float dt,int eligible,bool outgoing,DamagePacket packet,Motion? contact=null) {
            if(tick<d.NextTechnique || !d.Favour(outgoing)) return -1;
            int last=outgoing?d.LastOffensiveSecond:d.LastDefensiveSecond;
            int best=int.MinValue,form=-1;
            float force=packet.Blunt+packet.Cut+packet.Pierce;
            foreach(var entry in d.Loadout()) {
                if(contact is {} m && !MotionPreference.Fits(entry.Design,m)) continue;
                int bit=1<<entry.Form;
                if((eligible&bit)==0 || !d.CanSecond(entry,tick)) continue;
                // Compare the actual portion of the hit that each guard would
                // prevent. On offence preserve the cheaper drain at low Qi.
                int fit=entry.Form switch {
                    2=>(int)(25*(packet.Cut+packet.Pierce)/force),
                    3=>(int)(35*packet.Blunt/force),
                    5=>18,
                    0=>packet.Cut>=force*.75f?5:0,
                    1=>d.Qi*2<d.Capacity?7:0,
                    4=>force>=30?4:0,
                    _=>0
                };
                int score=fit+entry.Level-(entry.Form==last?1:0);
                if(score>best) { best=score; form=entry.Form; }
            }
            if(form<0 || !d.Spend(Depth.Costs[form])) return -1;
            if(outgoing) d.LastOffensiveSecond=form; else d.LastDefensiveSecond=form;
            d.FollowUp=false;
            d.NextTechnique=tick+(long)Math.Ceiling(d.Recovery(5)/dt);
            d.MarkArt(form,true,contact);
            d.ShowForm(tick,dt,Depth.Second[form],form switch {
                0=>"Armour piercing",1=>"Qi drained",2=>"Deflected",3=>"Impact softened",4=>"Heavy blow",_=>"Braced"});
            return form;
        }
        if(a!=null) {
            bool fists=w.Characters.Cold(hit.Attacker.Slot)?.Fighter?.Unarmed==true;
#if ART_AUDIT
            var auditBefore=p;
#endif
            int eligible=(1<<4) | (!fists && p.Cut>0?1:0) | (fists && v is {Qi:>0}?1<<1:0);
            int form=Choose(a,hit.Tick,w.TickSeconds,eligible,true,p,motion);
            if(form==0) p=p with{Cut=p.Cut*1.18f,ArmourPenetration=Math.Min(.95f,p.ArmourPenetration+.1f)};
            if(form==1 && v!=null) {
                int drain=Math.Min(8,v.Qi);
                v.Qi-=drain; a.Qi=Math.Min(a.Capacity,a.Qi+drain/2);
            }
            if(form==4) p=p with{Blunt=p.Blunt+.25f*(p.Cut+p.Blunt+p.Pierce)};
#if ART_AUDIT
            AuditTrace.Active?.Delta(a,auditBefore,p);
#endif
        }
        if(v!=null) {
            int eligible=(1<<5) | (p.Blunt>0?1<<3:0);
#if ART_AUDIT
            var auditBefore=p;
#endif
            if(p.Cut+p.Pierce>0 && w.Characters.Cold(hit.Victim.Slot)?.Medical?.LegsMessedUp!=true) eligible|=1<<2;
            p=Choose(v,hit.Tick,w.TickSeconds,eligible,false,p) switch {
                2=>p with{Cut=.75f*p.Cut,Pierce=.75f*p.Pierce},
                3=>p with{Blunt=.65f*p.Blunt},
                5=>p with{Cut=.82f*p.Cut,Blunt=.82f*p.Blunt,Pierce=.82f*p.Pierce},
                _=>p
            };
#if ART_AUDIT
            AuditTrace.Active?.Delta(v,auditBefore,p);
#endif
        }
    }
    static bool PreferSecondGuard(World w,in PendingHit hit,Disciple d,DamagePacket p) {
        if(!hit.Intended || !d.FollowUp) return false;
        foreach(var entry in d.Loadout()) {
            if(!d.CanSecond(entry,hit.Tick)) continue;
            if(entry.Form==5 || (entry.Form==3 && p.Blunt>0) || (entry.Form==2 &&
                p.Cut+p.Pierce>0 && w.Characters.Cold(hit.Victim.Slot)?.Medical?.LegsMessedUp!=true)) return true;
        }
        return false;
    }
    // Major Accomplishment, Perfection, Transcendence. Preserve damage
    // type and armour interaction. Never change negative native rolls.
    static DamagePacket Mastered(DamagePacket packet,Disciple actor,int form,int degree,bool offensive,bool finisher) {
        if(degree<2) return packet;
        float depth=degree==2?.20f:degree==3?.55f:1f;
        // Partner forms use the established finish-cost pairing. Partner
        // mastery gives one additional benefit, never one per partner.
        int partner=form switch {0=>2,1=>3,2=>0,3=>1,4=>5,_=>4};
        bool linked=form>=0 && actor.Worn>1 && actor.Loadout().Any(other=>other.Form==partner &&
            other.Level>=3 && other.Pages>=3 && actor.Rule(other)==1);
        float force=offensive ? (finisher ? .88f : .62f) : (finisher ? -.52f : -.42f);
        if(linked && !offensive) force-=.11f;
        // Preserve ordinary hits. Taper only the extra mastery damage with
        // the whole packet, including native damage and any earlier counter.
        if(offensive) {
            float raw=Math.Max(0,packet.Blunt)+Math.Max(0,packet.Cut)+Math.Max(0,packet.Pierce);
            // Additional damage falls by at most 0.8 per extra point of
            // base damage. Stronger unmodified hits always stay stronger.
            if(raw>0) force=Math.Min(force,.8f*Math.Max(0,72-raw)/raw);
        }
        float factor=1f+depth*force;
        float Scale(float amount)=>amount>0?amount*factor:amount;
        return packet with{Cut=Scale(packet.Cut),Blunt=Scale(packet.Blunt),Pierce=Scale(packet.Pierce)};
    }
    int ApplyTechniques(World w,ref PendingHit hit,Disciple? a,Disciple? v)
    {
        var p=hit.Packet;
        long attackCue=a?.CueSerial??0,guardCue=v?.CueSerial??0;
        bool riposte=false,stepStrike=false;
#if ART_AUDIT
        var checkpoint=p;
        void Record(Disciple? d,bool passive=false,bool mirror=false) {
            AuditTrace.Active?.Delta(d,checkpoint,p,passive,mirror);
            checkpoint=p;
        }
#endif
        // A master's paid guard can redirect a stronger opponent's momentum
        // on the next contact. Reuse the existing single-use counter window.
        int counter=hit.Intended && a!=null && a.MirrorUntil>hit.Tick ? a.FormLevel(3) : -1;
        bool redirect=hit.Intended && a!=null && v!=null && a.MirrorUntil>hit.Tick && v.Force>a.Force &&
            a.Loadout().Any(e=>e.Level>=4 && e.Pages>=4 && a.Rule(e)==1);
        if(hit.Intended && a!=null && a.MirrorUntil>hit.Tick && (counter>=0 || redirect) && a.Policy is 1 or 2 && a.Injury==0) {
            a.MirrorUntil=0; riposte=true;
            p=p with{Blunt=p.Blunt+(p.Cut+p.Blunt+p.Pierce)*(redirect ? .48f : .35f+.05f*counter)};
        }
        // A paid defensive step opens one counter during its actual movement window.
        else if(hit.Intended && a is {FollowUp:true,LastDefenceForm:2,FreeStep:false,Injury:0} &&
            a.Policy is 1 or 2 && swift.TryGetValue(hit.Attacker,out long until) && until>hit.Tick &&
            a.FormLevel(2)>=3 && w.Characters.Cold(hit.Attacker.Slot)?.Medical?.LegsMessedUp==false) {
            a.FollowUp=false;
            stepStrike=true;
        }
        int limb=-1;
#if ART_AUDIT
        Record(a,mirror:true);
#endif
        var motion=FourGates.Motion.Native;
        if(hit.Intended && a!=null && a.Equipped>=0 &&
            w.SystemOf<CombatSystem>() is {} combat) {
            var slot=combat.StateOf(hit.Attacker);
            int index=slot.AttackTech;
            if(slot.AttackSeq==hit.Sequence && (uint)index<combat.Techniques.Count) {
                var technique=combat.Techniques[index];
                if(w.Characters.Cold(hit.Attacker.Slot)?.Fighter?.Unarmed==true)
                    motion=MotionPreference.Contact(technique,hit.Blow);
                if(motion!=FourGates.Motion.Native) {
                    limb=technique.LimbOf(hit.Blow);
                    // Both hands participate in the active combo. Damage still uses only the current blow.
                    if(motion==FourGates.Motion.Hand && technique.Blows==2 &&
                        technique.Limb1 is 0 or 1 && technique.Limb2 is 0 or 1 && technique.Limb1!=technique.Limb2)
                        limb=-1;
                }
                var name=technique.StringId;
                int art=name switch {"murim-strike-0"=>0,"murim-strike-1"=>1,"murim-strike-5"=>5,_=>-1};
                long tick=hit.Tick;
                if(art>=0 && a.Favour(true) && a.PrimaryReady(art,tick) && a.Spend(Techniques.Costs[art])) {
                    float power=1+.1f*a.FormLevel(art)+.001f*a.Purity;
                    a.LastAttackForm=art;
                    a.Trigger(hit.Tick,w.TickSeconds,4,art);
                    if(art==0) p=p with{BleedMultiplier=p.BleedMultiplier*(1+.5f*power)};
                    if(art==1) {
                        if(v!=null) v.Qi=Math.Max(0,v.Qi-(int)(12*power));
                        p=p with{Blunt=p.Blunt+(.20f*power)*(p.Cut+p.Blunt)};
                    }
                    if(art==5) p=p with{ArmourPenetration=Math.Min(.95f,p.ArmourPenetration+.40f*power),
                        Blunt=p.Blunt+p.Cut*.25f*power};
                }
            }
        }
        long now=hit.Tick;
#if ART_AUDIT
        Record(a);
#endif
        var outgoing=hit.Intended && a is {Equipped:>=0} && now>=a.NextTechnique ?
            Exchange.Read(w,hit.Attacker,hit.Victim,v):default;
        var incoming=hit.Intended && v is {Equipped:>=0} && now>=v.NextTechnique ?
            Exchange.Read(w,hit.Victim,hit.Attacker,a):default;
        if(hit.Intended) {
            if(a is {FollowUp:true} && a.Favour(true)) FinishForm(a,v,ref p,now,w.TickSeconds,true,
                w.Characters.Cold(hit.Attacker.Slot)?.Fighter?.Unarmed==true,
                w.Characters.Cold(hit.Attacker.Slot)?.Medical?.LegsMessedUp!=true,motion,outgoing);
#if ART_AUDIT
        Record(a);
#endif
            if(v is {FollowUp:true} && v.Favour(false)) FinishForm(v,a,ref p,now,w.TickSeconds,false,false,
                w.Characters.Cold(hit.Victim.Slot)?.Medical?.LegsMessedUp!=true,situation:incoming);
#if ART_AUDIT
        Record(v);
#endif
        }
        if(v!=null && v.Favour(false) && p.Cut+p.Blunt+p.Pierce>=20 && now>=v.NextTechnique &&
            !PreferSecondGuard(w,hit,v,p) &&
            v.PrimaryReady(4,now) && v.Spend(9)) {
            v.Trigger(hit.Tick,w.TickSeconds,6,4);
            float remaining=.60f-.05f*v.FormLevel(4);
            p=p with{Cut=p.Cut*remaining,Blunt=p.Blunt*remaining,Pierce=p.Pierce*remaining};
#if ART_AUDIT
            Record(v);
#endif
        }
        if(hit.Intended) {
            if(a is {Equipped:>=0} && now>=a.NextTechnique)
                Styles78.Special(a,v,ref p,true,w.Characters.Cold(hit.Attacker.Slot)?.Fighter?.Unarmed==true,
                    w.Characters.Cold(hit.Attacker.Slot)?.Medical?.LegsMessedUp!=true,now,w.TickSeconds,motion,outgoing);
#if ART_AUDIT
            Record(a);
#endif
            if(v is {Equipped:>=0} && now>=v.NextTechnique)
                Styles78.Special(v,a,ref p,false,w.Characters.Cold(hit.Victim.Slot)?.Fighter?.Unarmed==true,
                    w.Characters.Cold(hit.Victim.Slot)?.Medical?.LegsMessedUp!=true,now,w.TickSeconds,situation:incoming);
#if ART_AUDIT
            Record(v);
#endif
            ApplySecond(w,ref p,hit,a,v,motion);
#if ART_AUDIT
            checkpoint=p;
#endif
            // Resolve at most one paid technique per side. Ordinary contact,
            // passive styles and merely equipping another manual do not qualify.
            // Yield to superior internal force when no specialist guard answered.
            // Mastery only, shared Qi and recovery. No rank or actor-type lookup.
            if(a!=null && a.CueSerial==attackCue && !riposte && !stepStrike && v is {Equipped:>=0} && a.Force>v.Force && v.CueSerial==guardCue &&
                now>=v.NextTechnique && v.Favour(false) && p.Cut+p.Blunt+p.Pierce>0) {
                foreach(var form in v.Loadout()) {
                    if(form.Level<4 || form.Pages<4 || v.Rule(form)!=1) continue;
                    if(!v.Spend(7)) break;
                    v.CueArt=form;
                    v.ShowForm(now,w.TickSeconds,"Yielding Guard","Redirect force");
                    v.NextTechnique=now+(long)Math.Ceiling(v.Recovery(5)/w.TickSeconds);
                    break;
                }
            }
            if(a!=null && (a.CueSerial!=attackCue || riposte || stepStrike)) {
                bool delayed=a.CueSerial==attackCue;
                int form=delayed?(stepStrike?2:redirect ? -1 : 3):a.CueArt.Form;
                var degree=delayed?(redirect?4:a.FormLevel(form)):a.CueArt.Level;
                float before=p.Blunt+p.Cut+p.Pierce;
                p=Mastered(p,a,form,degree,true,!delayed && a.CueFinish);
                // Reward timing instead of multiplying a heavy blow again.
                // A successful guard negates this opening. Never refresh a hold.
                if(degree>=2 && before>0 && v!=null && v.CueSerial==guardCue && now>=v.ControlEnd) {
                    int other=form switch {0=>2,1=>3,2=>0,3=>1,4=>5,_=>4};
                    bool pair=form>=0 && a.Worn>1 && a.Loadout().Any(e=>e.Form==other &&
                        e.Level>=3 && e.Pages>=3 && a.Rule(e)==1);
                    if(before>30 || pair || riposte || stepStrike) {
                        float seconds=(degree==2?.20f:degree==3?.55f:1f)*(pair?3f:1.75f);
                        v.Impair("pressure",now,w.TickSeconds,seconds);
                    }
                }
#if ART_AUDIT
                Record(a,mirror:delayed && !stepStrike);
#endif
            }
            if(v!=null && v.CueSerial!=guardCue) {
                if(v.CueArt.Level>=4 && v.CueArt.Pages>=4 && a!=null && a.CueSerial==attackCue && !riposte && !stepStrike && a.Force>v.Force &&
                    v.Rule(v.CueArt)==1 && v.Injury==0)
                {
                    v.MirrorUntil=Math.Max(v.MirrorUntil,now+(long)Math.Ceiling(5/w.TickSeconds));
                    // Cancelling the swing bypasses the normal end-of-swing hit
                    // pause. Protect that time or decline the stagger entirely.
                    if(now>=a.ControlEnd && w.SystemOf<CombatSystem>() is {} fight) {
                        var swing=fight.StateOf(hit.Attacker);
                        int pause=(int)MathF.Ceiling(CombatTuning.HitPause/w.TickSeconds);
                        long recovery=Math.Max(swing.ReadyTick,Math.Max(swing.PauseUntil,swing.AttackEnd+pause));
                        float duration=Math.Max(.8f,(recovery-now+1)*w.TickSeconds);
                        if(swing.AttackTech>=0 && swing.AttackSeq==hit.Sequence && duration<=1.6f)
                            a.Impair("throw",now,w.TickSeconds,duration);
                    }
                    v.NextTechnique=Math.Min(v.NextTechnique,now+(long)Math.Ceiling(3.5f/w.TickSeconds));
                }
                p=Mastered(p,v,v.CueArt.Form,v.CueArt.Level,false,v.CueFinish);
#if ART_AUDIT
                Record(v);
#endif
            }
            if(a is {Equipped:>=0}) Styles78.Contact(a,v,ref p,true,w.Characters.Cold(hit.Attacker.Slot)?.Medical?.LegsMessedUp!=true,motion);
#if ART_AUDIT
            Record(a,passive:true);
#endif
            if(v is {Equipped:>=0}) Styles78.Contact(v,a,ref p,false,w.Characters.Cold(hit.Victim.Slot)?.Medical?.LegsMessedUp!=true);
#if ART_AUDIT
            Record(v,passive:true);
#endif
        }
        if(v!=null && v.Incoming!=1) p=p with{Cut=p.Cut*v.Incoming,Blunt=p.Blunt*v.Incoming,Pierce=p.Pierce*v.Incoming};
        hit.Packet=p;
        return limb;
    }
}
