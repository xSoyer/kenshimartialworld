using System;
using System.Numerics;
using Meitou.Game.Host.Input;
using Meitou.Modding;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;


namespace FourGates;

enum Move { Release, Toggle, Strike, Guard, Inspect, Breakthrough, Channel, Draw, Lower, Arts, NextArt, Study, Equip, PracticeStrike, Read, Meditate, Seek, Join, Leave, Mission, Found, Home, Enter, Answer, Diagnose, Policy, Open, Transfer, Job, Step, Write, Lesson, Light, Hard, Collect, Replace, Locate, ReleaseMaster, Task, Library, HallJob, SelectArt, Observe, Directory, Commission, Headquarters, Appoint, Heir, Retire, SectMaster, Visit, SetColours, WearRobes, TeachSignature, EquipSignature, ClaimPages, StudyPage, CopyPage, ForgetArt, ForgetSignature, Medicine, Encounter, Jianghu, WithdrawExam, Living, Circuit, Heritage, Depth, Speak, Frontier, Afterfall, Birth, FieldDuty, Bout, HallBatch, Face, Footwork, Social, Exercise, Tactics, Govern }
enum Gate { None, Overhead, Left, Right, Thrust }
sealed record Intent(CharacterId Who, Move Action, Gate Side) : SimCommand { public string? ExamId {get;init;} public string? Bench {get;init;} public Vector3? Field {get;init;} public ulong Nature {get;init;} public CharacterId Speaker {get;init;} public int Page {get;init;} public int Destination {get;init;}=-1; public int MeritQuote {get;init;} public Design? Design {get;init;} public int Cloth {get;init;}=-1; public int Trim {get;init;}=-1; }

sealed class Gesture
{
    Vector2 sum;
    double last;
    public Gate Side { get; private set; } = Gate.Overhead;
    public void Track(Vector2 delta, double time)
    {
        if (time < last || time-last > .08) sum = default;
        if (delta == default) return;
        last = time;
        if (delta.X * sum.X < 0) sum.X = 0;
        if (delta.Y * sum.Y < 0) sum.Y = 0;
        sum += delta;
        if (Math.Max(Math.Abs(sum.X), Math.Abs(sum.Y)) < 2) return;
        Side = Math.Abs(sum.X) > Math.Abs(sum.Y)
            ? sum.X < 0 ? Gate.Left : Gate.Right
            : sum.Y < 0 ? Gate.Overhead : Gate.Thrust;
        sum = default;
    }
}

public sealed class Mod : IMod, IModDataPhase
{
    static readonly TrailStyle BreathStyle=new() {
        Width=.62f,EndWidth=.04f,Seconds=.86f,Colour=new(.58f,.87f,.81f,.65f)
    };
    internal static Vector3 BreathPoint(Vector3 chest,float phase,int side) {
        float angle=phase+side*MathF.PI;
        float radius=6.6f+1.1f*MathF.Cos(phase);
        return chest+new Vector3(radius*MathF.Cos(angle),1.7f*MathF.Sin(phase)+1.25f*MathF.Cos(angle),radius*MathF.Sin(angle));
    }

    public void EditData(ModDataContext context)
    {

        Compatibility.Verify(context.Log);
        HallFurnishing.Install();
        RobeColours.Register(context);
        foreach (var page in Folios.Create(context.Data)) context.Apply(page);
        foreach (var manual in Manuals.Create(context.Data)) context.Apply(manual);
        foreach(var (key,row,title) in new[]{(Path.PracticeId,MeditationJob.Type,"Meditate"),
            ("fourgates-study-goal",WorkOrder.Study,"Study manual"),("fourgates-drill-goal",Path.DrillRow,"Practice forms"),
            ("fourgates-petition-goal",Path.PetitionRow,"Seek instruction"),
            ("fourgates-yard-goal",Path.YardRow,"Visit sect grounds"),
            ("fourgates-supply-goal",Path.SupplyRow,"Practise at a sect bench")}) {
            var practice=context.Add(key,FcsRecordType.AiTask,title);
            practice.Ints["enum"]=(int)row;
            practice.Ints["classification"]=(int)(row==Path.PetitionRow?TaskPriority.Fluff:TaskPriority.NonUrgent);
            foreach(var faction in context.Data.OfType(FcsRecordType.Faction))
                context.Edit(faction.StringId).References["AI Goals"]=new(){new(key,0,100,0)};
        }
        Path.EconomyData(context);
        Path.CircuitData(context);
        Path.CaravanData(context);
        Path.RegistrarData(context);
        foreach (var strike in Techniques.Build(context.Data)) context.Apply(strike);

    }

    // The world pass reads items, dialogue and fixtures merged from EditData.
    public void EditLateData(ModDataContext context) => WorldModule.EditData(context);

    public void Initialize(ModContext c)
    {
        NetworkCommands.Register(c);
        Multiplayer.Register(c);
        Pharmacy.Register(c);
        Path.RegistrarHandlers(c);
        Path.RegisterConditions(c);
        c.AddGoalType(WorkOrder.Study,"Study manual");
        c.AddGoalType(Path.DrillRow,"Practice forms");
        c.AddGoalType(Path.PetitionRow,"Seek instruction");
        c.AddGoalType(Path.YardRow,"Visit sect grounds");
        c.AddGoalType(Path.SupplyRow,"Practise at a sect bench");
        c.AddJobType(Path.DrillRow,"Martial practice");
        c.AddGoalType(MeditationJob.Type,"Meditate");
        c.AddJobType(MeditationJob.Type,"Meditate");
        c.AddJobType(WorkOrder.Copy,"Copy manual");
        c.AddJobType(WorkOrder.Bath,"Medicinal bath");
        c.AddJobType(WorkOrder.Study,"Study manual");
        c.AddJobType(WorkOrder.Gather,"Gather herbs");
        c.AddJobType(WorkOrder.Batch,"Prepare medicine");
        c.AddSystem("meditation",_=>new MeditationJob(),SystemAnchor.End);
        c.AddSystem("path", _ => new Path{ChooserEnabled=true}, SystemAnchor.End);
        c.AddSystem("realmHud",_=>new RealmSource(),SystemAnchor.End);
        var controls=new Controls(c);

        RealmHud.SubmitBirth=c.Enqueue;
        Compatibility.Install(c.Harmony,c.Log);

        var meditation=new Meditation();
        c.AddPoseModifier(meditation);

        c.AddCombatMove((w,id,tick)=>w.SystemOf<Path>()?.Pose(w,id,tick));
        c.AddFrame(controls.Frame);
        c.AddFrame(Compatibility.Cosmetic<ModFrame>("tournament markings",f=>TournamentGround.Draw(c,f),c.Log));
        c.AddFrame(Compatibility.Cosmetic<ModFrame>("Battle Art effects",f=>ArtFlash.Draw(c,f),c.Log));
        double breathTime=0;
        c.AddFrame(f=>{
            if(!f.Paused) breathTime+=f.Seconds;
            var sit=f.TitleOpen ? null : f.Snapshot.MurimRealm()?.Breathing;
            meditation.Update(sit ?? []);
            if(sit is not {Length:>0}) return;
            int budget=12;
            var lead=f.Selected.Count>0?f.Selected[0]:CharacterId.None;
            // Draw the selected practitioner first, even in a busy training hall.
            for(int pass=0;pass<2 && budget>0;pass++)
            foreach(var (who,feet,hidden,_) in sit) {
                if(hidden) continue;
                if((who==lead)!=(pass==0) || Vector3.DistanceSquared(f.CameraEye,feet)>420*420) continue;
                var chest=c.DrawnAt(EffectAnchor.Bone(who,EffectAnchor.ChestBone));
                if(!chest.HasValue && who!=lead) continue;
                // Do not connect the seated trail to a standing chest on rapid toggles.
                var centre=feet+Vector3.UnitY*5.5f;
                var key=$"breath-{who.Slot}-{who.Generation}";
                float phase=(float)(breathTime%4)*MathF.PI/2+who.Slot;
                for(int i=0;i<2;i++) {
                    var at=EffectAnchor.Tracked(key+"-"+i,BreathPoint(centre,phase,i));
                    c.KeepTrail(at,BreathStyle,.12f);
                }
                if(--budget==0) break;
            }
        });

        var journal=new Journal(c,controls);
        Dock.Live=journal;
        Fieldwork.Register(c,journal);
        c.AddUi(journal);
        c.AddFrame(journal.Frame);
        c.AddKeyAction("journal","Four Gates journal",_=>journal.Toggle(),Binding.Of(Key.K).With(KeyModifiers.Ctrl));
        void Bind(string name,string label,Move action,Key key)
        {
            c.AddKeyAction(name,label,ctx=>{
                if(ctx.Frame is not {} frame || frame.TextInputFocused || frame.ModalOpen) return;
                if(ctx.Selected.Count!=1) { frame.Notify("Select one fighter."); return; }
                ctx.Enqueue(new Intent(ctx.Selected[0],action,0){Tick=ctx.Tick});
            },Binding.Of(key).With(KeyModifiers.Ctrl));
        }
        Bind("tournament","Find or enter tournament",Move.Enter,Key.T);
        c.AddKeyAction("endMatch","Leave practice or concede",ctx=>{
            if(ctx.Frame is not {} f || f.TextInputFocused || f.ModalOpen || ctx.Selected.Count!=1) return;
            ctx.Enqueue(new Intent(ctx.Selected[0],Move.Encounter,0){Tick=ctx.Tick,Page=4});
        },Binding.Of(Key.T).With(KeyModifiers.Ctrl|KeyModifiers.Shift));
        Bind("step","Swallow Step",Move.Step,Key.L);
        Bind("path","Cultivation status",Move.Inspect,Key.I);
        Bind("advance","Cultivation breakthrough",Move.Breakthrough,Key.B);
        Bind("channel","Iron Shirt breath",Move.Channel,Key.Q);
        Bind("arts","Current Battle Art page",Move.Arts,Key.F);
        Bind("next","Next Battle Art",Move.NextArt,Key.G);
        Bind("study","Study Battle Art",Move.Study,Key.H);
        Bind("equip","Equip or remove Battle Art",Move.Equip,Key.J);
    }
}
