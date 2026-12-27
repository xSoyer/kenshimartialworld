using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Meitou.Modding;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Movement;

namespace FourGates;

sealed partial class Path : ICombatHitObserver, ICombatDefenceObserver, ICombatHitFilter,
    ICombatDefenceFilter, IModSaveData, IStateHashed, IWorldReady
{
    readonly SortedDictionary<ulong,Disciple> students = new();
    public CharacterId Owner = CharacterId.None;
    public Gate Attack, Guard;
    public bool Drawn;
    long expires, channelUntil, counterUntil;
    Disciple? active;
    int drill=-1;
    // Written by the controlled slot only, drained after the combat workers join.
    internal bool MissedSwing;
    long drillStart;
    // Pose is queried on animation workers. Read the running native task only, never
    // advance a timer, consume simulation RNG, or turn travel and sparring into drills.
    int? DrillExercise(World w,CharacterId id) {
        if(w.Characters.Cold(id.Slot) is not {InCombat:false,Running:{Task:CharacterTask.Idle} run}) return null;
        if(run.Row!=DrillRow)return residents.TryGetValue(id,out var relief) && relief.StationRow==run.Row &&
            relief.PauseMode is >=2 and <=4 ? (relief.PauseMode==4?0:relief.PauseMode) : null;
        if(instruction.TryGetValue(id,out var lesson)) return lesson.Exercise;
        if(!residents.TryGetValue(id,out var r) || r.Active!=DrillRow) return null;
        return r.Drill switch { 1 or 2 or 3=>0, >=10 and <=12=>r.Drill-9, _=>(int?)null };
    }
    bool PracticeFooting(World w,int slot) {
        var id=w.Characters.IdOf(slot);
        return DrillExercise(w,id)!=null && w.SystemOf<CombatSystem>()?.ModMoveBlockOf(w,id)==ModMoveBlock.None;
    }
    // Called from the serial task lifecycle so snapshots show the weapon held
    // by the fighter. Native combat keeps control if the drill is interrupted.
    static void PracticeDraw(CharacterCold c,bool draw) {
        if(c.InCombat || c.Bashing!=null || c.Fighter is not {IsAnimal:false} f) return;
        if(draw && c.Running is not {Row:DrillRow,Task:CharacterTask.Idle}) return;
        if(!draw && c.Running is {} job && job.Row!=DrillRow) return;
        var weapon=draw && !f.Unarmed && f.Weapon is {} blade?
            HandHold.OfCategory(blade.Data.AnimationCategory).Weapon:WeaponKinds.None;
        if(weapon==WeaponKinds.OneHanded) weapon|=WeaponKinds.MeleeMark;
        c.DrawnWeapon=weapon;
        c.FistsDrawn=draw && f.Unarmed;
    }
    internal static CombatMove? FormMove(CombatSystem system,CharacterCold c,int exercise,double seconds,int slot) {
        if(c is not {InCombat:false,Fighter:{IsAnimal:false} actor,Stats:{} skill,Medical:{Incapacitated:false,Prone:false} health}) return null;
        // Pace a four-count sequence independently of simulation speed. Stable offsets
        // keep adjacent pupils out of lockstep. Footwork uses the native dodge pool.
        double period=exercise switch {1=>1.2,2=>1.35,3=>1.9,_=>1.55};
        double clock=seconds/period+slot*.381966;
        int count=(int)(clock%8);
        float phase=(float)(clock-Math.Floor(clock));
        float roll=(count%4) switch {0=>.12f,1=>.74f,2=>.38f,_=>.94f};
        int technique=-1;
        bool block=actor.CanBlock && exercise!=2;
        if(exercise==2 || exercise==3 && count%2==0 || exercise==0 && count%4==2) {
            technique=TechniqueChooser.ChooseReaction(system.Techniques,actor.TechniqueCategory,false,block,
                1+(count/2)%4,block?100:0,block?0:100,0,roll,false);
            if(technique<0 && !block)
                technique=TechniqueChooser.ChooseReaction(system.Techniques,(int)Meitou.Data.Gameplay.Combat.WeaponCategory.Unarmed,false,false,1,0,100,0,roll,false);
        }
        if(technique<0) {
            var q=new AttackQuery{Category=actor.TechniqueCategory,Skill=skill[actor.WeaponSkill],
                UnarmedSkill=skill[Meitou.Data.Gameplay.Bodies.StatsEnumerated.MartialArts],Previous=-1,
                LeftArm=health.ArmWorks(true),RightArm=health.ArmWorks(false),WeaponLength=actor.WeaponLength,
                Scale=health.ScaleK,Encumbrance=actor.EncumbranceFactor};
            technique=TechniqueChooser.ChooseAttack(system.Techniques,q,roll,out _);
        }
        if(technique<0) return null;
        // Hold the guard briefly in conditioning practice, then return to stance.
        if(exercise==3 && block && count%2==0)
            phase=phase<.4f?phase*1.25f:phase<.6f?.5f:.5f+(phase-.6f)*1.25f;
        return new CombatMove(system.Techniques[technique],Math.Clamp(phase,0,1));
    }
    public CombatMove? Pose(World w,CharacterId id,long tick)
    {
        if(EncounterPose(w,id,tick) is {} boutPose) return boutPose;
        if(gathering.TryGetValue(id,out var work) && work.Crop>=0)
            return CombatMove.Clip("medic",(float)((tick*w.TickSeconds/3)%1));
        if(DrillExercise(w,id) is int exercise && w.SystemOf<CombatSystem>() is {} system)
            return FormMove(system,w.Characters.Cold(id.Slot)!,exercise,tick*(double)w.TickSeconds,id.Slot);
        residents.TryGetValue(id,out var resident);
        if(sitting.Contains(id) || practice.ContainsKey(id) || lessons.ContainsKey(id) || desk.TryGetValue(id,out var session) && session.BedOrder==null || resident is {Active:WorkOrder.Study,Work:>0}) return CombatMove.Clip("sitting idle",(float)((tick*w.TickSeconds/4)%1));
        if(id!=Owner || !Drawn || w.SystemOf<CombatSystem>() is not {} combat) return null;
        if(Guard!=0 && w.Characters.Cold(id.Slot)?.Fighter is { CanBlock:true } f) {
            int block=TechniqueChooser.ChooseReaction(combat.Techniques,f.TechniqueCategory,false,true,(int)Guard,100,0,0,.5f,false);
            if(block>=0) return new CombatMove(combat.Techniques[block],.56f);
        }
        float progress=(tick-drillStart)*w.TickSeconds/.8f;
        return drill>=0 && progress>=0 && progress<1 ? new CombatMove(combat.Techniques[drill],progress) : null;
    }

    // Gate repeat swings independently of native movement.
    internal CharacterId SwingOwner(World w) {
        if(Owner.IsNone || !Drawn || !Player(w,Owner)) return CharacterId.None;
        return committed!=0 || Evading(w.Tick) || w.Tick<recover || Attack!=Gate.None || (drill>=0 && (w.Tick-drillStart)*w.TickSeconds<.8f) ||
            w.SystemOf<CombatSystem>()?.Playing(Owner,w.Tick) is {IsAttack:true,Progress:<1}
            ? Owner : CharacterId.None;
    }

    void PracticeStrike(World w,Gate gate)
    {
        if(!Drawn || gate==0 || w.SystemOf<CombatSystem>() is not {} combat ||
            w.Characters.Cold(Owner.Slot) is not {Fighter:{} f,Stats:{} stats,Medical:{} body} ||
            (drill>=0 && (w.Tick-drillStart)*w.TickSeconds<.8f)) return;
        var q=new AttackQuery{Category=f.TechniqueCategory,Skill=stats[f.WeaponSkill],
            UnarmedSkill=stats[Meitou.Data.Gameplay.Bodies.StatsEnumerated.MartialArts],Previous=-1,
            LeftArm=body.ArmWorks(true),RightArm=body.ArmWorks(false),WeaponLength=f.WeaponLength,
            Prone=body.Prone,Scale=body.ScaleK,Encumbrance=f.EncumbranceFactor};
        drill=TechniqueChooser.ChooseAttack(Selection.For(combat.Techniques,Strikes.Impact(gate)),q,.5f,out _);
        drillStart=w.Tick;
        if(drill<0) w.Post("No available swing for this stance.");
        Guard=Attack=0;
    }

    void Release()
    {
        ResetRC();
        MissedSwing=false;
        drill=-1; drillStart=0; lastBlock=0; contactUntil=0;
        Drawn = false;
        Owner = CharacterId.None;
        Attack = Guard = 0;
        expires = channelUntil = counterUntil = 0;
        active = null;
    }

    static bool Player(World w, CharacterId id) =>
        w.Characters.IsAlive(id) && w.Characters.Cold(id.Slot) is { IsPlayer:true, Departed:false } c && !w.Squads.IsIndependent(c.SquadId);

    public void Inputs(World w, IReadOnlyList<SimCommand> commands)
    {
        Admit(w);
        CheckTrainees(w);
        foreach(var wearer in uniforms) if(w.Characters.IsAlive(wearer)) Recognize(w,wearer);
        uniforms.Clear();
        if (!Owner.IsNone && !Player(w,Owner)) Release();
        if (w.Tick >= expires && (Attack != 0 || Guard != 0)) {
            if (Attack != 0) ShowContact(w,"NO OPENING");
            Attack = Guard = 0;
        }
        foreach (var command in commands) {
            if(gathering.Count+practice.Count+lessons.Count+instruction.Count+desk.Count>0) {
                if(command is StopCommand stop) foreach(var worker in stop.Characters) if(NetworkCommands.Controls(w,command.Seat,worker)) InterruptWork(w,worker);
                if(command is MoveOrder {Queued:false} move) foreach(var worker in move.Characters) if(NetworkCommands.Controls(w,command.Seat,worker)) InterruptWork(w,worker);
            }
            if (command is not Intent cmd) continue;
            if(!NetworkCommands.Allows(w,cmd)) continue;
            CheckClan(w,cmd.Who);
            var id = cmd.Who;
            if (cmd.Action == Move.Release) { if (Owner == id) Release(); continue; }
            if (!Player(w,id)) { w.Post("Select a player fighter."); continue; }
            if(cmd.Action==Move.Footwork) {
                if(Owner!=id || !Drawn) continue;
                stride=cmd.Field is {} dir && dir.Y==0 && dir.LengthSquared() is >.99f and <1.01f
                    ? new System.Numerics.Vector2(dir.X,dir.Z) : default;
                strideUntil=w.Tick+(long)Math.Ceiling(.45/w.TickSeconds);
                if(stride!=default) StopHarvest(w,id);
                continue;
            }
            if(cmd.Action==Move.Face) {
                if(Owner==id && Drawn && !Evading(w.Tick)) FaceCamera(cmd);
                continue;
            }
            if(cmd.Action==Move.Birth) {
                if(cmd.Nature==0 || w.Characters.Cold(id.Slot) is not {Animal:null} starter ||
                   starter.Fighter?.IsAnimal==true) continue;
                var born=w.LastingIds.GetOrGive(id);
                if(born.IsNone) continue;
                if(!students.TryGetValue(born.Value,out var first))
                    students[born.Value]=first=pending.GetValueOrDefault(id)??Create(w,id);
                var origin=Afterfall.OriginOf(starter.RecordId);
                if(first.Diagnosed || first.Rank!=(origin?.Rank??0) || first.Stage!=(origin?.Stage??0) ||
                   first.Experience!=(origin?.XP??0) || first.PracticeCount!=0) continue;
                bool full=first.Qi==first.Capacity;
                first.Nature=cmd.Nature;
                if(origin!=null && full) first.Qi=first.Capacity;
                first.Diagnosed=true;
                book=null;
                continue;
            }
            if(cmd.Action==Move.Observe) {
                var seen=w.LastingIds.GetOrGive(id);
                if(!seen.IsNone && !students.ContainsKey(seen.Value)) students[seen.Value]=Create(w,id);
                if(reader!=id) { reader=id; if(!Multiplayer.On(w)) { feedback=""; offers.Clear(); } }
                continue;
            }
            var key = w.LastingIds.GetOrGive(id);
            if (key.IsNone) continue;
            if (!students.TryGetValue(key.Value, out var d)) students[key.Value] = d = Create(w,id);
            reader=id;
            feedback="";
            bool squadOrder=cmd.Action==Move.Job && cmd.Page is 1 or 2 || cmd.Action==Move.Policy && cmd.Page is >=1 and <=7;
            if(cmd.Action!=Move.Join && cmd.Action!=Move.Speak) offers.Remove(id);
            if(cmd.Action==Move.Read) continue;
            if(cmd.Action==Move.Tactics) { w.Feedback(id,feedback=d.ConfigureArt(cmd.Page,cmd.Design,cmd.Destination)); continue; }
            if(cmd.Action==Move.Social) { w.Feedback(id,feedback=Social(w,id,d,cmd)); continue; }
            if(cmd.Action==Move.Open && cmd.Page<=20 && cmd.Page!=0 && (cmd.Page<0 || d.HasChannel(cmd.Page-1))) {
                w.Feedback(id,feedback="Select a sealed channel."); continue;
            }
            if(cmd.Action==Move.SelectArt) {
                if((uint)cmd.Page<Art.All.Length) d.Page=cmd.Page;
                continue;
            }
            if(InEncounter(id) && cmd.Action is Move.Meditate or Move.Light or Move.Hard or Move.Job or Move.Lesson or Move.StudyPage) {
                feedback="Finish the bout first.";
                if(squadOrder) SquadReply(w,cmd,feedback); else w.Feedback(id,feedback);
                continue;
            }
            if(cmd.Action is Move.Light or Move.Hard or Move.Enter) {
                if(w.SystemOf<CombatSystem>()==null) { w.Feedback(id,feedback="Combat is unavailable."); continue; }
                w.Feedback(id,feedback=EncounterAction(w,id,d,cmd.Action==Move.Light?0:cmd.Action==Move.Hard?1:3,seat:cmd.Seat)); continue;
            }
            if(cmd.Action>=Move.Meditate) {
                feedback=cmd.Action>=Move.Collect ? ActSchool(w,id,d,cmd) : cmd.Action>=Move.Write ? Training(w,id,d,cmd.Action) : cmd.Action>=Move.Diagnose ? Circulate(w,id,d,cmd.Action,cmd.Page,cmd.Seat) : ActSchool(w,id,d,cmd);
                if(squadOrder) SquadReply(w,cmd,feedback); else w.Feedback(id,feedback);
                continue;
            }
            switch (cmd.Action) {
                case Move.Inspect: w.Feedback(id,d.Status+" | "+Art.Equipped(d)); break;
                case Move.Study: w.Feedback(id,feedback=InEncounter(id)?"Finish the bout first.":Training(w,id,d,Move.Lesson)); break;
                case Move.Arts: case Move.NextArt: case Move.Equip:
                    w.Feedback(id,feedback=Art.Handle(w,id,d,cmd.Action)); break;
                case Move.Draw:
                    if(Owner!=id) break;
                    drill=-1;
                    ResetRC(); Drawn=!Drawn;
                    lastBlock=0;
                    Attack=Guard=0;
                    w.Post(Drawn?"Ready":"Sheathed");
                    break;
                case Move.PracticeStrike:
                    if(Owner==id) PracticeStrike(w,cmd.Side);
                    break;
                case Move.Lower:
                    if(Owner==id) { Guard=0; heldDodge=false; }
                    break;
                case Move.Breakthrough:
                    w.Feedback(id,feedback=d.Injury>0 && d.DantianDamage<3 && w.Characters.Cold(id.Slot)?.Race?.IsRobot==true?
                        "Meditate or repair mechanical wounds with Robotics 25+.":d.Advance(MasterRelief(w,id,d)));
                    Art.Apply(w,id,d);
                    book=null;
                    Realm.Apply(w,id,d);
                    break;
                case Move.Channel:
                    if(d.IronUntil>w.Tick) { w.Feedback(id,"Breath already focused."); break; }
                    if(d.Qi<20 || d.DantianDamage>=3) { w.Feedback(id,"Iron Shirt needs 20 qi."); break; }
                    d.Qi-=20;
                    d.IronUntil=w.Tick+(long)Math.Ceiling(6/w.TickSeconds);
                    w.Feedback(id,"Iron Shirt breath for six seconds.");
                    break;
#if COMBAT_LAB
                case Move.Toggle:
                    if (Owner == id) { Release(); w.Post("Automatic melee restored."); break; }
                    Release();
                    InterruptWork(w,id);
                    Owner = id;
                    active = d;
                    w.Post("Direct control - R to ready | " + d.Status);
                    break;
                default:
                    if (Owner != id) { w.Post("Enable manual melee first."); break; }
                    if (cmd.Action == Move.Channel) {
                        if (channelUntil > w.Tick) { w.Feedback(id,"Breath already focused."); break; }
                        if (d.Qi < 20) { w.Feedback(id,"Iron Shirt needs 20 qi."); break; }
                        d.Qi -= 20;
                        channelUntil = w.Tick + (long)Math.Ceiling(6 / w.TickSeconds);
                        w.Feedback(id,"Iron Shirt breath for six seconds.");
                        break;
                    }
                    if(!Drawn) { w.Post("Press R to ready your weapon or fists."); break; }
                    drill=-1;
                    ManualOrder(w,cmd);
                    break;
#endif
            }
        }
        ReportSquadOrders(w);
        ReportMeditation(w);
    }

    public void Ready(World w,bool fromSave)
    {
        careWatch.Clear(); labourWatch.Clear();
        squadReplies.Clear(); meditationResults.Clear();
        FrontierReady(w);
        RestoreBenches(w);
        ReviewOffices(w);
        if(fromSave) foreach(var p in w.Platoons.All)
            if(p.ModSpawned && p.TemplateId==Convoy && p.HoldOwner=="fourgates" &&
               !escorts.Any(key=>TagOf(key)==p.ModTag)) {
                p.ModTag="";
                Meitou.Simulation.Population.PopulationSystem.HoldPlatoon(w,p.Id,"fourgates",false);
            }
        for(int i=0;i<w.Characters.HighWater;i++)
            if(w.Characters.Previous[i].Alive && !Player(w,w.Characters.IdOf(i))) arrivals.Add(w.Characters.IdOf(i));
        Admit(w);
        foreach(var (key,d) in students) {
            var id=w.LastingIds.Find(new LastingId(key));
            if(!w.Characters.IsAlive(id)) continue;
            if(!Player(w,id)) continue;
            if(d.Drill!="") trainees.Add(id);
            if(d.Standing>0) uniforms.Add(id);
            if(d.HomeSchool) Redye(w,id,d);
            if(d.Equipped<0 && d.Rank==0) continue;
            if(w.Characters.IsAlive(id)) RestoreFighter(w,id,d);
        }
    }

    internal readonly Dictionary<CharacterId,List<(Art art,int band)>> Bands=new();
    readonly HashSet<CharacterId> improved=new();
    // Compare whole trained levels, independent of injuries, policy, equipment or current stance.
    // Animals contribute their native skill only. A skilled lower realm can still be a serious threat.
    internal static int CombatLevel(CharacterCold? c,Disciple? d) {
        int points=d!=null?d.Rank*8+d.Stage:c is {IsPlayer:false,Animal:null,Fighter:{IsAnimal:false}}?InitialRank(c)*8:0;
        if(c?.Stats is not {} s)return points;
        int defence=(int)Math.Max(s.Stored(StatsEnumerated.MeleeDefence),s.Stored(StatsEnumerated.Dodge));
        return points+(Skill(c)+defence+(int)s.Stored(StatsEnumerated.Toughness))/3;
    }
    void PracticeArt(World w,CharacterId opponent,CharacterId id,Disciple d,bool defence,bool unarmed)
    {
        int before=d.Equipped<0?-1:d.Level(d.Equipped);
        int purity=d.Purity;
        bool realOpponent=opponent!=id && w.Characters.IsAlive(opponent);
        int? gap=realOpponent ?
            CombatLevel(w.Characters.Cold(opponent.Slot),Trained(w,opponent)??pending.GetValueOrDefault(opponent))
            - CombatLevel(w.Characters.Cold(id.Slot),d) : null;
        d.ExperienceOf(defence,unarmed,gap);
        if(gap>=0 && !d.Enlightened && d.Experience>=d.Required && !InEncounter(id) && w.Characters.IsAlive(opponent) &&
           Trained(w,opponent) is {} rival && d.Realize(rival.Rank) && Player(w,id))
            w.Notify(id,$"Enlightenment / Combat XP +1, purity +{d.Purity-purity}. Peak risk -5.");
        if(before>=0 && d.Level(d.Equipped)!=before) improved.Add(id);
    }
    public void SlowWorld(World w)
    {
        if(MissedSwing) {
            MissedSwing=false;
            if(Attack!=Gate.None && Drawn && Player(w,Owner)) {
                PracticeStrike(w,Attack);
                Attack=Gate.None;
                ShowContact(w,"OUT OF REACH");
            }
        }
        ReplyAfterStagger(w);
        Attach(w);
        if(w.Tick%60==0) ReviewOffices(w);
        ImpairmentTick(w);
        ResolveSteps(w);
        foreach(var (id,state) in Bands) {
            if(!w.Characters.IsAlive(id) || w.Characters.Cold(id.Slot)?.Stats is not {} stats) Bands.Remove(id);
            else if(Trained(w,id)?.MasteryChanged==true) improved.Add(id);
            else foreach(var (art,band) in state)
                if(art.Band(stats,w.Characters.Cold(id.Slot)!.Fighter?.WeaponSkill)!=band){ improved.Add(id); break; }
        }
        foreach(var id in improved)
            if(w.Characters.IsAlive(id) && Trained(w,id) is {} student) Art.Apply(w,id,student);
        improved.Clear();
        foreach(var id in promoted)
            if(w.Characters.IsAlive(id) && Trained(w,id) is {} fighter) {
                if(fighter.Npc) Enroll(w,w.Characters.Cold(id.Slot)!,fighter);
                RestoreFighter(w,id,fighter);
            }
        promoted.Clear();
        VenueTick(w);
        EncounterTick(w);
        EconomyTick(w); EscortTick(w);
        InstructionTick(w); NpcTick(w); LivingTick(w); FrontierTick(w); CustomsTick(w);
        JianghuTick(w);
        SocietyReactions(w);
        SchoolTick(w);
        ConditionTick(w);
        ReportMeditation(w);
        ClearBenchBars(w);
        if(Owner.IsNone || !Player(w,Owner)) return;
        var c=w.Characters.Cold(Owner.Slot)!;
        if(c.Fighter is not {} f || c.Medical?.Incapacitated==true) return;
        var weapon=Drawn && !f.Unarmed && f.Weapon is {} blade ?
            HandHold.OfCategory(blade.Data.AnimationCategory).Weapon : WeaponKinds.None;
        if(weapon==WeaponKinds.OneHanded) weapon |= WeaponKinds.MeleeMark;
        c.DrawnWeapon=weapon;
        c.FistsDrawn=Drawn && weapon==WeaponKinds.None;
    }

    public int Defence(World w, in DefenceChoiceAsk ask)
    {
        if (Owner.IsNone || ask.Defender != Owner || ask.Stumbling) return ask.Technique;
        if (!Blocking(w.Tick) || (int)Guard != ask.Direction) return -1;
        var c = w.Characters.Cold(Owner.Slot);
        if (c?.Fighter is not {} f || c.Medical == null || w.SystemOf<CombatSystem>() is not {} combat)
            return ask.Technique;
        return TechniqueChooser.ChooseReaction(combat.Techniques, f.TechniqueCategory, c.Medical.Prone,
            f.CanBlock, ask.Direction, 100, 100, 0, .5f, false);
    }

    public void Defended(World w, in CombatDefence e)
    {
        if(!e.Intended) return;
        var defender=Combatant(w,e.Defender);
        if(defender!=null) PracticeArt(w,e.Attacker,e.Defender,defender,true,false);
        if(defender!=null) {
            long prior=defender.CueSerial;
            DefenceArt(w,e,defender);
            if(e.Kind==CombatDefenceKind.Blocked && defender.CueSerial!=prior) Flash(w,e.Defender,defender,ArtMotion.Guard);
            Watch(w,e.Defender,e.Attacker,defender);
        }
        if(e.Attacker==Owner && Drawn) ShowContact(w,e.Kind==CombatDefenceKind.Blocked?"BLOCKED":"EVADED");
        if(e.Defender!=Owner || (Guard==0 && !Avoids(e.Tick))) return;
        if(e.Kind==CombatDefenceKind.Dodged) ShowContact(w,"DODGE");
        if(e.Kind==CombatDefenceKind.Blocked && Drawn) lastBlock=e.Tick+1;
        counterUntil = e.Tick + (long)Math.Ceiling(2 / w.TickSeconds);
    }

    public void HitResolved(World w, in CombatHit h)
    {
#if ART_AUDIT
        AuditTrace.Active?.Resolve(h);
#endif
        if(h.Source==CombatHitSource.Melee && h.Attacker==Owner && Drawn && h.Intended) {
            float damage=h.Damage.Blunt+h.Damage.Cut+h.Damage.Pierce;
            if(damage>0) ShowContact(w,$"HIT  {damage:0.0}");
        }
        AlertContact(w,h);
        FrontierHit(w,h);
        if(h.Source!=CombatHitSource.Execution && h.Intended && h.VictimWasAlive && !h.VictimWasIncapacitated && !h.Victim.IsNone &&
            w.Characters.Cold(h.Victim.Slot)?.Medical is {Incapacitated:true} && h.Damage.Cut+h.Damage.Blunt+h.Damage.Pierce>0)
            HuntCredit(w,h.Attacker,h.Victim);
        if(h.Source!=CombatHitSource.Melee || !h.Intended || !h.VictimWasAlive || h.VictimWasIncapacitated) return;
        if(Player(w,h.Attacker) && Player(w,h.Victim)) return;
        var a=Combatant(w,h.Attacker);
        if(a!=null) {
            PracticeArt(w,h.Victim,h.Attacker,a,false,w.Characters.Cold(h.Attacker.Slot)?.Fighter?.Unarmed==true);
            Watch(w,h.Attacker,h.Victim,a);
            if(a==active) counterUntil=0;
            if(!Player(w,h.Attacker) && a.Need.Length==0) {
                a.Advance(MasterRelief(w,h.Attacker,a));
                book=null;
                promoted.Add(h.Attacker);
            }
        }
        var v=Combatant(w,h.Victim);
        if(a!=null && v!=null && h.Attacker!=h.Victim && w.Characters.Cold(h.Victim.Slot)?.Medical is {} body &&
           (body.Incapacitated || body.Dead) && h.Damage.Cut+h.Damage.Blunt+h.Damage.Pierce>0 &&
           w.Characters.Cold(h.Attacker.Slot) is {} victor && victor.Faction!=w.Characters.Cold(h.Victim.Slot)!.Faction)
            a.Victory(v,victor.Fighter?.Unarmed==true);
        JianghuHit(w,h,a,v);
        EconomyHit(w,h,a,v);
        if(v!=null && h.Damage.Cut+h.Damage.Blunt+h.Damage.Pierce>=40) {
            v.Qi=Math.Max(0,v.Qi-10);
            if(v.Rank>0) v.Injury=Math.Min(10,v.Injury+1);
        }
    }

    // Age already scales skill, but natural weapons also have a flat damage floor.
    internal static float GrowthFactor(float age)=>.25f+.75f*Math.Clamp(age,0f,1f);

    // Stable creature record IDs survive localization. Unknown species and large predators
    // get no realm-specific change. Bull strikes cause particularly frequent interruptions.
    internal static float WildlifeReinforcement(string record,Disciple? artist) {
        if(artist==null || artist.Rank==0 || artist.Force<=0) return 0;
        float weight=record switch {
            "47929-rebirth.mod" or "43949-rebirth.mod" or "3986-gamedata.base" => 1f, // bulls
            "3999-gamedata.base" or "42201-rebirth.mod" or "3993-gamedata.base" or
            "44911-rebirth.mod" or "3979-gamedata.base" => .75f, // pack beasts, garru, goats, river raptors, bonedogs
            "16859-gamedata.base" or "43326-rebirth.mod" or "56087-rebirth.mod" => .4f, // mountain dogs, swamp raptors, skimmers
            _=>0f
        };
        return weight*(artist.Rank switch {1=>.60f,2=>.73f,3=>.78f,_=>.80f});
    }

    public void HitLanding(World w, ref PendingHit h)
    {
        if(h.Source!=CombatHitSource.Melee) return;
        var original=h.Packet;
        var a=Combatant(w,h.Attacker);
        var v=Combatant(w,h.Victim);
        float bonus=a?.Force??0, defence=(v?.Force??0)*.75f;
        if(v!=null && h.Tick<v.IronUntil) defence+=.25f;
        if(a!=null && a==active && h.Intended && h.Tick<counterUntil) bonus+=.20f;
        long strike=a?.CueSerial??0;
        int limb=ApplyTechniques(w,ref h,a,v);
        if(a!=null && a.CueSerial!=strike) Flash(w,h.Attacker,a,ArtMotion.Strike,limb);
        // Passive mitigation still resolves, but being struck is not a parry.
        if(v!=null) InterruptPreview(h.Victim);
        TrackImpairment(h.Attacker,a); TrackImpairment(h.Victim,v);
        float factor=Math.Clamp(1+bonus-defence,.5f,1.65f);
        if(h.Intended && a!=null && v!=null && v.Rank>a.Rank && v.Force>0 &&
           w.Characters.Cold(h.Attacker.Slot) is {Animal:null,Fighter:{IsAnimal:false} striker,Stats:{} raw} &&
           w.Characters.Cold(h.Victim.Slot) is {Animal:null,Fighter:{IsAnimal:false},Stats:{} guard}) {
            factor*=Realm.StrikeFactor(a,v,striker.Unarmed,raw,guard);
        }
        if(w.Characters.IsAlive(h.Attacker) && w.Characters.Cold(h.Attacker.Slot) is {Animal:{} animal,Fighter:{IsAnimal:true},Race:{IsRobot:false}} source)
            factor*=GrowthFactor(source.Age)*(1-WildlifeReinforcement(animal.StringId,v));
        else if(a!=null && v==null && w.Characters.IsAlive(h.Victim) &&
                w.Characters.Cold(h.Victim.Slot) is {Animal:{} prey,Fighter:{IsAnimal:true},Race:{IsRobot:false}})
            factor*=1+.8f*WildlifeReinforcement(prey.StringId,a);
        // Native rolls may be negative. Meitou only accepts them unchanged.
        var p = h.Packet;
        static float Valid(float next,float was)=>float.IsFinite(next) && next>=0?next:was;
        h.Packet = p with {
            Cut=Valid(p.Cut*factor,original.Cut), Blunt=Valid(p.Blunt*factor,original.Blunt),
            Pierce=Valid(p.Pierce*factor,original.Pierce), Stun=Valid(p.Stun,original.Stun),
            BleedMultiplier=Valid(p.BleedMultiplier,original.BleedMultiplier),
            ArmourPenetration=float.IsFinite(p.ArmourPenetration)?p.ArmourPenetration:original.ArmourPenetration
        };
#if ART_AUDIT
        AuditTrace.Active?.Packet(h);
#endif
    }

    public void Hash(ref StateHasher hash)
    {
        hash.Add(stockedLibraries); HashCare(ref hash); HashLabour(ref hash); HashImpairments(ref hash); HashEncounter(ref hash); HashCampaign(ref hash); HashNpcs(ref hash); hash.Add(colours.Cloth); hash.Add(colours.Trim); HashClans(ref hash); HashCharters(ref hash); hash.Add(establishedBranches);
        foreach(var (id,d) in pending) { hash.Add(id); hash.Add(d.Rank); hash.Add(d.Qi); hash.Add(d.BackgroundSlot); d.HashMartial(ref hash); }
        foreach(var (key,j) in desk) {
            hash.Add(key); hash.Add(j.Page); hash.Add(j.Until); foreach(char ch in j.Site) hash.Add((int)ch);
            hash.Add(j.Library); hash.Add(j.Bath); hash.Add(j.Applied); hash.Add(j.Scar); hash.Add(j.BedOrder!=null); Folios.Hash(ref hash,j.Art);
        }
        foreach(var (key,l) in lessons) { hash.Add(key); hash.Add(l.Page); hash.Add(l.Until); hash.Add(l.Teacher); Folios.Hash(ref hash,l.Art); }
        foreach(var (who,promise) in offers) { hash.Add(who); hash.Add(promise.End); foreach(char ch in promise.Sect) hash.Add((int)ch); }
        foreach(var id in trainees) hash.Add(id);
        foreach(var id in uniforms) hash.Add(id);
        foreach(var id in improved) hash.Add(id);
        foreach(var id in arrivals) hash.Add(id);
        foreach(var id in promoted) hash.Add(id);
        foreach(var id in quickSteps) hash.Add(id);
        foreach(var id in onJob) hash.Add(id);
        foreach(var (id,end) in swift) { hash.Add(id); hash.Add(end); }
        foreach(var (key,value) in practice) { hash.Add(key); hash.Add(value); }
        foreach(var (id,h) in gathering) { hash.Add(id); hash.Add(h.Point.X); hash.Add(h.Point.Y); hash.Add(h.Point.Z); hash.Add(h.Crop); hash.Add(h.Start); h.HashQueue(ref hash); }
        foreach(var (id,target) in replies) { hash.Add(id); hash.Add(target.Target); hash.Add(target.After); }
        hash.Add(stride.X); hash.Add(stride.Y); hash.Add(strideUntil);
        hash.Add(aim.X); hash.Add(aim.Z); hash.Add((int)committed); hash.Add((int)dodge);
        hash.Add(guardUp); hash.Add(recover); hash.Add(evadeStart); hash.Add(evadeTicks);
        hash.Add(heldDodge); hash.Add(wasFists); hash.Add(stoodThrust); hash.Add(armedSequence);
        hash.Add(drill); hash.Add(drillStart);
        hash.Add(Owner); hash.Add(Drawn); hash.Add((int)Attack); hash.Add((int)Guard);
        hash.Add(expires); hash.Add(channelUntil); hash.Add(counterUntil);
        foreach (var (id,d) in students) { hash.Add(id); hash.Add(d.Rank); hash.Add(d.BackgroundSlot); hash.Add(d.Qi); hash.Add(d.Page); hash.Add(d.Learned); hash.Add((int)d.CommonCaps); hash.Add(d.Equipped); hash.Add(d.ReceivedRobe); hash.Add(d.MealDay); d.HashDesign(ref hash); d.HashOthers(ref hash); hash.Add(d.IronUntil); d.HashMedicine(ref hash); d.HashJianghu(ref hash); d.HashLegends(ref hash); d.HashLiving(ref hash); d.HashFrontiers(ref hash); d.Field.Hash(ref hash); hash.Add(d.HerbalLevel); hash.Add(d.BrewLevel); hash.Add(d.ClearAt); hash.Add(d.Fortified); hash.Add(d.Formula); d.HashAudience(ref hash); d.HashBreath(ref hash); d.HashAfterfall(ref hash); d.HashCustoms(ref hash); d.HashDepth(ref hash); d.HashTactics(ref hash); hash.Add(d.Revelations); d.HashClinical(ref hash); d.HashHeritage(ref hash); d.HashExam(ref hash); d.HashNpc(ref hash); d.HashSchool(ref hash); d.HashMartial(ref hash); }
    }

    public void Write(Stream stream)
    {
        using var b = new BinaryWriter(stream,Encoding.UTF8,true);
        var benches=CaptureBenches();
        bool ordered=stockedLibraries!=0 || students.Values.Any(d=>d.HasOrder);
        bool progression=ordered || students.Values.Any(d=>d.HasRematches || d.Contribution!=d.Deeds || d.TechniqueMode>=3);
        bool partialBooks=progression || students.Values.Any(d=>d.CommonCaps!=0);
        bool offices=partialBooks || benches.Length>0 || establishedBranches!=0 || students.Values.Any(d=>d.HasAppointment);
        bool extended=offices || charters.Count>0 || students.Values.Any(d=>d.Rubbings>int.MaxValue || d.NpcOffice==7);
        bool history=extended || students.Values.Any(d=>d.Revelations!=0 || d.HasClinical);
        bool tactics=history || students.Values.Any(d=>d.HasTactics); bool meals=tactics || students.Values.Any(d=>d.MealDay>=0); bool routines=meals || students.Values.Any(d=>d.HasRoutine); bool roster=routines || students.Values.Any(d=>d.TermMerit>0 || d.WatchHours>0 || d.Shifts>0 || d.Classes>0 || d.Schools>0 || d.TermsWon>0); int version=stockedLibraries!=0?38:ordered?37:progression?(students.Values.Any(d=>d.FineProgress)?36:35):partialBooks?34:benches.Length>0?33:offices?32:extended?31:history?30:tactics?29:meals?28:routines?27:roster?26:HasClanData?25:24; b.Write(version); if(version>=38)b.Write(stockedLibraries); b.Write(colours.Cloth); b.Write(colours.Trim); b.Write(students.Count);
        foreach (var (id,d) in students) { b.Write(id); b.Write(d.Rank); b.Write(d.BackgroundSlot); b.Write(d.Qi); b.Write(d.Page); b.Write(d.Learned); if(partialBooks)b.Write(d.CommonCaps); b.Write(d.Equipped); d.SaveSchool(b); d.SaveMartial(b); b.Write(d.Issued); b.Write(d.MasterGoal); b.Write(d.Joined); b.Write(d.Drill); d.WriteChapter(b); d.WriteNpc(b); b.Write(d.ReceivedRobe); b.Write(d.Signature!=null); d.Signature?.Write(b); b.Write(d.Drills); b.Write(d.Personal); b.Write(d.Pages); b.Write(d.PersonalTask); d.WriteLibrary(b); d.WriteMedicine(b); d.WriteJianghu(b); d.WriteExam(b); b.Write(d.Silver); b.Write(d.Bronze); d.WriteLegends(b); d.WriteLiving(b); d.WriteDepth(b); d.WriteHeritage(b,extended); d.WriteFrontiers(b); d.WriteAfterfall(b); d.WriteCustoms(b); d.WriteAudience(b); d.SaveBreath(b); d.Field.Write(b); b.Write(d.HerbalLevel); b.Write(d.BrewLevel); b.Write(d.ClearAt); b.Write(d.Fortified); b.Write(d.Formula); d.WriteDiscipline(b); d.SaveLevels(b,ordered); d.WriteOthers(b); if(roster)d.WriteMuster(b,version); if(progression)d.WriteRematches(b,version); if(routines)d.WriteRoutine(b); if(meals)b.Write(d.MealDay); if(tactics)d.WriteTactics(b); if(history) { b.Write(d.Revelations); d.WriteClinical(b); } if(offices){b.Write(d.BranchSeat);b.Write(d.Captive);b.Write(d.Acting);} }
        b.Write(vacancies.Count); foreach(var sect in vacancies) b.Write(sect);
        WriteEncounter(b); WriteCircuit(b); WriteCampaign(b); if(roster || HasClanData) WriteClans(b); if(extended) WriteCharters(b); if(offices)b.Write(establishedBranches);
        if(partialBooks || benches.Length>0)b.Write(System.Text.Json.JsonSerializer.Serialize(benches));
    }

    public void Read(Stream stream)
    {
        ResetImpairments();
        using var b = new BinaryReader(stream,Encoding.UTF8,true);
        int version=b.ReadInt32();
        if (version is not (1 or 2 or 3 or 4 or 5 or 6 or 7 or 8 or 9 or 10 or 11 or 12 or 13 or 14 or 15 or 16 or 17 or 18 or 19 or 20 or 21 or 22 or 23 or 24 or 25 or 26 or 27 or 28 or 29 or 30 or 31 or 32 or 33 or 34 or 35 or 36 or 37 or 38)) throw new InvalidDataException("Unknown Four Gates save");
        int libraries=version>=38?b.ReadInt32():0;
        if((libraries>>Order.All.Length)!=0) throw new InvalidDataException("Invalid library history");
        var palette=version>=8?new RobeColours(b.ReadInt32(),b.ReadInt32()):RobeColours.Default;
        if(!RobeColours.Valid(palette.Cloth) || !RobeColours.Valid(palette.Trim)) throw new InvalidDataException("Invalid robe colours");
        int n = b.ReadInt32();
        if (n is < 0 or > 100000) throw new InvalidDataException();
        var loaded = new SortedDictionary<ulong,Disciple>();
        for (int i=0; i<n; i++) {
            ulong id = b.ReadUInt64();
            var d = new Disciple { Rank=b.ReadInt32() };
            int retired=b.ReadInt32(); // Legacy Insight slot. Never used for progression.
            d.BackgroundSet=retired==Disciple.BackgroundMarker;
            d.Qi=b.ReadInt32();
            if(version>=2) {
                d.Page=b.ReadInt32(); d.Learned=b.ReadInt32(); if(version>=34 && (d.CommonCaps=b.ReadUInt16())>=4096) throw new InvalidDataException("Invalid manual pages"); d.Equipped=b.ReadInt32();
                if(d.Page<0 || d.Page>=Art.All.Length || d.Learned<0 || d.Learned>=(1<<Art.All.Length) ||
                    d.Equipped < -1 || d.Equipped>(version>=9?Design.Slot:Art.All.Length-1) || (d.Equipped>=0 && d.Equipped!=Design.Slot && (d.Learned & (1<<d.Equipped))==0))
                    throw new InvalidDataException("Invalid Battle Arts");
            }
            if(version>=3) d.ReadSchool(b);
            if(d.Rank is <0 or >8) throw new InvalidDataException();
            if(version>=4) d.ReadMartial(b);
            else { d.Nature=Rng.Mix(id); d.Train(0); }
            if(version>=5) {
                d.Issued=b.ReadInt32(); d.MasterGoal=b.ReadInt32(); d.Joined=b.ReadDouble();d.Drill=b.ReadString();
                if(d.Issued is <0 or >31 || d.MasterGoal is <0 or >9 || !double.IsFinite(d.Joined)) throw new InvalidDataException("Invalid induction");
            }
            if(version>=6) d.ReadChapter(b);
            if(version>=7) d.ReadNpc(b);
            if(version>=8) d.ReceivedRobe=b.ReadBoolean();
            if(version>=9) {
                if(b.ReadBoolean()) d.Signature=Design.Read(b);
                d.Drills=b.ReadInt32();
                if(d.Drills<0 || d.Drills>(d.Signature?.Goal(4)??0) ||
                    ((d.Equipped==Design.Slot || (version<11 && d.HomeSchool)) && d.Signature==null)) throw new InvalidDataException("Invalid school training");
            } else if(d.HomeSchool) d.LearnSignature(Design.Default);
            if(version>=10) {
                d.Personal=b.ReadBoolean(); d.Pages=b.ReadInt32(); d.PersonalTask=b.ReadBoolean();
                if(d.Pages is <0 or >4 || (d.Pages==0 && d.Signature!=null) || (d.Personal && d.Standing!=3) || (d.PersonalTask && (d.MasterGoal==0 || d.Standing!=3)))
                    throw new InvalidDataException("Invalid lineage pages");
            } else if(d.HomeSchool) d.Pages=d.Standing;
            else if(d.Standing>0 && Order.All.FirstOrDefault(s=>s.Id==d.SectId) is {} sect)
                d.LearnPage(sect.Signature,d.NpcOffice>=5?4:d.Standing);
            if(version>=11) d.ReadLibrary(b);
            else if(d.Standing>0) d.Lineage=d.HomeSchool?d.Signature:Order.All.FirstOrDefault(s=>s.Id==d.SectId)?.Signature;
            if(version>=12) { d.ReadMedicine(b); d.ReadJianghu(b); d.ReadExam(b); }
            if(version>=13) {
                d.Silver=b.ReadInt32(); d.Bronze=b.ReadInt32();
                if(d.Silver<0 || d.Bronze<0) throw new InvalidDataException("Invalid podium totals");
            } else if(d.Round < -1) throw new InvalidDataException("Invalid tournament round");
            if(version>=14) d.ReadLegends(b);
            if(version>=15){d.ReadLiving(b); d.ReadDepth(b); d.ReadHeritage(b,version>=31);}
            if(version>=16){d.ReadFrontiers(b); d.ReadAfterfall(b); d.ReadCustoms(b);}
            if(version>=18) d.ReadAudience(b);
            if(version>=19) d.ReadBreath(b);
            if(version>=20) d.Field.Read(b);
            if(version>=21) d.ReadTrade(b);
            if(version>=22) d.ReadDiscipline(b);
            if(version>=23) d.LoadLevels(b,version>=37);
            if((d.Breath!=0 && !d.HasChannel(Depth.Needs[d.Breath]-1)) ||
                (d.FootworkMode!=0 && !d.HasChannel(Depth.StepNeeds[d.FootworkMode]-1)))
                throw new InvalidDataException("Missing technique channel");
            if(version>=24) d.ReadOthers(b);
            if(version>=26) d.ReadMuster(b,version);
            if(version>=35) d.ReadRematches(b,version);
            if(version>=27) d.ReadRoutine(b);
            if(version is >=26 and <35) d.RecoverContribution();
            if(version>=28 && (d.MealDay=b.ReadInt32()) < -1) throw new InvalidDataException("Invalid ration day");
            if(version>=29) d.ReadTactics(b);
            if(version>=30) {
                d.Revelations=b.ReadInt32();
                if((uint)d.Revelations>511) throw new InvalidDataException("Invalid revelation history");
                d.ReadClinical(b);
            }
            if (id == 0 || d.Rank is < 0 or > 8 || d.Qi < 0 || d.Qi > d.Capacity || retired is < 0 or > 900)
                throw new InvalidDataException();
            if(version>=32) {
                d.BranchSeat=b.ReadInt32(); d.Captive=b.ReadBoolean(); d.Acting=b.ReadBoolean();
                if(d.BranchSeat < -1 || d.BranchSeat>=Branches.Length ||
                    d.BranchSeat>=0 && !Order.All.Any(o=>o.Id==d.SectId && o.Code==Branches[d.BranchSeat].School))
                    throw new InvalidDataException("Invalid branch appointment");
            }
            loaded.Add(id,d);
        }
        lastMuster=-1; ResetNpcs(b,version);
        stockedLibraries=libraries; colours=palette;
        Release();
        ResetEncounter(); if(version>=12) ReadEncounter(b); if(version>=15) ReadCircuit(b);
        ResetCampaign(); if(version>=16) ReadCampaign(b,version); ReadClans(b,version); ReadCharters(b,version>=31);
        establishedBranches=version>=32?b.ReadInt32():0;
        ReadBenches(b,version);
        if((establishedBranches>>Branches.Length)!=0) throw new InvalidDataException("Invalid branch history");
        Ground=null; nextSurvey=0; welcomed.Clear(); cities=null; announced=-1;
        EconomyReset(); offers.Clear(); notes.Clear(); trainees.Clear(); uniforms.Clear(); Bands.Clear(); improved.Clear(); arrivals.Clear(); promoted.Clear(); quickSteps.Clear();
        ownBars.Clear(); benchBars.Clear(); desk.Clear(); lessons.Clear(); pending.Clear(); practice.Clear(); meditationLog.Clear(); swift.Clear(); onJob.Clear(); reader=CharacterId.None;
        book=null;
        flashes.Clear();
        students.Clear();
        escorts.Clear();
        foreach (var pair in loaded) {
            students.Add(pair.Key,pair.Value);
            if(pair.Value.Field is {Kind:FieldDuty.Escort,Delivered:false}) escorts.Add(pair.Key);
        }
        RepairOffices();
    }
}










