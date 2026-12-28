using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Meitou.Data.Ui;
using Meitou.Game.Host;
using Meitou.Game.Ui;
using Meitou.Game.Ui.Kit;
using Meitou.Simulation;
using Meitou.Localisation;

namespace FourGates;

// Snapshot the actual ranks, independent of the player-only journal reader.
// A snapshot already handed to the display thread is never modified.
sealed record RealmBook
{
    readonly Dictionary<ulong,byte> levels;
    internal RealmBook(Dictionary<ulong,byte> known)=>levels=known;
    internal byte LevelFor(ulong key)=>levels.GetValueOrDefault(key);
    internal RealmBook(SortedDictionary<ulong,Disciple> students) =>
        levels=students.ToDictionary(p=>p.Key,p=>Level(p.Value));
    static byte Level(Disciple d)=>d.Concealed?(byte)255:(byte)(d.Rank*4+d.Stage);
    internal int Count=>levels.Count;
    internal ArtFlash[] Flashes {get;init;}=[];
    internal CharacterId SwingOwner {get;init;}=CharacterId.None;
    internal Territory[] Seats {get;init;}=Array.Empty<Territory>();
    internal (CharacterId Who,Vector3 Feet,bool Concealed,Vector2 Slope)[] Breathing {get;init;}=[];
    internal TournamentGround? Ground {get;init;}
    internal MartialRecord? Record {get;init;}
    internal SectTag Selected {get;init;}
    internal SectTag Inspected {get;init;}
    internal SectTag Role(CharacterId id)=>(Inspected.Office!=null || Inspected.Form!=null || Inspected.Condition!=null) && Inspected.Who==id?Inspected:
        (Selected.Office!=null || Selected.Form!=null || Selected.Condition!=null) && Selected.Who==id?Selected:default;
    internal string? Label(LastingId id,bool animal) {
        if(animal) return null;
        int level=levels.GetValueOrDefault(id.Value);
        if(level==255) return "Concealed";
        return Disciple.RealmName(level/4,level%4);
    }
}

readonly record struct SectTag(CharacterId Who,string? School,string? Office,string? Form=null,
    string? Condition=null,string? Care=null);

sealed partial class Path
{
    RealmBook? book;
    internal (CharacterId,Vector3,bool,Vector2)[] BreathingAt(World w) {
        if(practice.Count+sitting.Count==0) return [];
        var points=new List<(CharacterId,Vector3,bool,Vector2)>();
        void Add(CharacterId id) {
            if(w.Characters.IsAlive(id) && Quiet(w,id) && Trained(w,id) is {} disciple)
            {
                var p=At(w,id);
                var nav=w.Walkability;
                float dx=(nav.TerrainHeight(p.X+4,p.Z)-nav.TerrainHeight(p.X-4,p.Z))/8;
                float dz=(nav.TerrainHeight(p.X,p.Z+4)-nav.TerrainHeight(p.X,p.Z-4))/8;
                var slope=dx*dx+dz*dz<1 && Math.Abs(nav.TerrainHeight(p.X,p.Z)-p.Y)<3 ? new Vector2(dx,dz) : default;
                points.Add((id,p,disciple.Concealed,slope));
            }
        }
        foreach(var id in practice.Keys) Add(id);
        foreach(var id in sitting) Add(id);
        return points.ToArray();
    }
    // Evaluate only the two subjects the inspector can display. A promotion or
    // expulsion changes the next snapshot even when the martial realm is unchanged.
    internal SectTag Tag(World w,CharacterId id) {
        var role=OfficeTag(w,id);
        if(id.IsNone || !w.Characters.IsAlive(id) || w.Characters.Cold(id.Slot) is not {Animal:null,Departed:false} c ||
            Trained(w,id) is not {} d) return role;
        var move=c.Medical is {Incapacitated:true}?null:d.RecentForm(w.Tick);
        var (condition,care)=d.HealthNotice(c.Race?.IsRobot==true);
        return move==null && condition==null?role:role with {Who=id,Form=move,Condition=condition,Care=care};
    }
    SectTag OfficeTag(World w,CharacterId id) {
        if(id.IsNone || !w.Characters.IsAlive(id) || w.Characters.Cold(id.Slot) is not {} c ||
            c.Animal!=null || c.Fighter?.IsAnimal==true || c.Departed) return default;
        var d=Trained(w,id);
        if(d is {Standing:>0} && d.Appointment!="")return new(id,d.Sect,d.Office);
        if(d?.Captain(w)==true)return new(id,d.Sect,"Watch Captain / "+d.Office);
        if(c.IsPlayer) return d is {Standing:>0}?new(id,d.Sect,d.Office):default;
        if(Places(w) is not {} data || (uint)c.Faction>=data.Factions.Count ||
            c.Faction==data.PlayerFaction || c.SlaveState==1 ||
            Order.Find(data.Db,data.Factions[c.Faction].Id) is not {} sect) return default;
        int grade=d is {Npc:true}?d.NpcGrade:Math.Min(5,SectDress.Grade(sect,c));
        bool registrar=c.RecordId==sect.Registrar;
        if(grade==0 || (grade!=6 && (d?.Rank??0)==0 && d?.Standing is not >0)) return registrar?new(id,sect.Name,"Registrar"):default;
        string title=d?.NpcOffice==7?Disciple.OfficeName(7):grade==3 && d?.Personal==true?d.Title:Order.Ranks[grade]+(grade<=3?" Disciple":"");
        return new(id,sect.Name,registrar?title+" / Registrar":title);
    }
    internal RealmBook RanksForHud() {
        if(book==null || book.Count!=students.Count) book=new(students);
        return book;
    }
}

sealed class RealmSource : ISnapshotSource
{
    public object? Publish(World world) {
        if(world.SystemOf<Path>() is not {} path) return null;
        if(Multiplayer.On(world)) return Multiplayer.Project(world,path);
        var player=world.Player;
        var selected=player.Selection.Count>0?player.Selection[0]:CharacterId.None;
        return path.RanksForHud() with {
            Flashes=path.VisibleFlashes(world), SwingOwner=path.SwingOwner(world), Ground=path.Ground, Breathing=path.BreathingAt(world),
            Seats=path.Territories(world),
            Record=path.RecordFor(world,selected),
            Selected=path.Tag(world,selected),
            Inspected=path.Tag(world,player.Inspected)
        };
    }
}

// Only the character call site uses this layout. Buildings share DrawHeaderCard.
[HarmonyPatch]
static partial class RealmHud
{
    static readonly Type dock=typeof(UiRegistration).Assembly.GetType("Meitou.Game.Ui.Hud.InspectorDock",true)!;
    static readonly MethodInfo header=AccessTools.Method(dock,"DrawHeaderCard");
    static readonly Type canvasType=header.GetParameters()[0].ParameterType;
    static readonly MethodInfo movePlate=AccessTools.Method(canvasType,"Plate",new[]{typeof(UiRect),typeof(float),typeof(Vector2),typeof(float?),typeof(bool)});
    static readonly MethodInfo renderer=AccessTools.PropertyGetter(canvasType,"Renderer");
    static readonly MethodInfo tokens=AccessTools.PropertyGetter(canvasType,"Tokens");
    static readonly MethodInfo measure=AccessTools.Method(renderer.ReturnType,"MeasureText");
    static readonly MethodInfo fit=AccessTools.Method(renderer.ReturnType,"FitText");
    static readonly MethodInfo line=AccessTools.Method(renderer.ReturnType,"LineHeight");
    // Reflection requires even optional arguments. Fall back to the stock card
    // if a future renderer changes the drawing signature.
    static readonly MethodInfo? draw=AccessTools.Method(renderer.ReturnType,"DrawText",
        [typeof(string),typeof(float),typeof(float),typeof(float),typeof(Vector4),typeof(float),typeof(bool),typeof(bool)]);
    internal static bool CanDrawLabels=>draw!=null;
    static void DrawLabel(object pen,string value,float x,float y,float size,Vector4 colour)=>
        draw?.Invoke(pen,new object[]{value,x,y,size,colour,0f,false,false});
    static MethodBase TargetMethod()=>AccessTools.Method(dock,"DrawCharacterInspector");
    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) {
        var code=instructions.ToList();
        int i=code.FindIndex(c=>c.Calls(header));
        if(i<0) throw new InvalidOperationException("Meitou character header changed");
        var player=TargetMethod().GetParameters()[1].ParameterType;
        code[i]=CodeInstruction.Call(typeof(RealmHud),nameof(Card));
        code.InsertRange(i,new[]{
            new CodeInstruction(OpCodes.Ldarg_2),
            new CodeInstruction(OpCodes.Callvirt,AccessTools.PropertyGetter(player,"Session")),
            new CodeInstruction(OpCodes.Ldarg_3)
        });
        return code;
    }

    internal static (UiRect title,UiRect faction,UiRect realm,UiRect office) Layout(UiRect r,float s,float healthWidth,float realmWidth,float officeWidth) {
        float x=r.X+14*s, w=Math.Max(0,r.Width-38*s-healthWidth);
        float realm=Math.Min(w,realmWidth);
        float office=Math.Min(Math.Max(0,w-80*s),officeWidth);
        return (new(x,r.Y+s,Math.Max(0,w-office-(office>0?10*s:0)),18*s),
            new(x,r.Y+19*s,Math.Max(0,w-realm-10*s),16*s),
            new(x+w-realm,r.Y+19*s,realm,16*s),new(x+w-office,r.Y+s,office,18*s));
    }

    internal static string? Inspect(WorldSnapshot snapshot,CharacterSnapshot lead)=>
        snapshot.MurimRealm()?.Label(lead.LastingId,lead.Animal);

    internal static bool Replaceable(string health)=>health==Loc.Tr("Normal") || health==Loc.Tr("Slightly Injured") || health==Loc.Tr("Wounded");

    static UiRect Card(object canvas,UiRect bounds,float s,string name,string? faction,string health,bool bad,
        string? tip,bool decor,ClientSession session,CharacterSnapshot lead) {
        string? realm=CanDrawLabels?Inspect(session.CurrentSnapshot,lead):null;
        var tag=realm==null?default:session.CurrentSnapshot.MurimRealm()!.Role(lead.Id);
        if(tag.Condition!=null) {
            tip=health==Loc.Tr("Normal")?tag.Care:tag.Care+"\n"+health+"  "+tip;
            if(Replaceable(health)) { health=tag.Condition; bad=true; }
        }
        // Native parchment, ornaments, wound colour, right alignment and tooltip.
        var status=(UiRect)header.Invoke(null,new object?[]{canvas,bounds,s,realm==null?name:"",realm==null?faction:null,health,bad,tip,decor})!;
        if(realm==null) return status;
        var pen=renderer.Invoke(canvas,null)!;
        var ink=((UiTokens)tokens.Invoke(canvas,null)!).Secondary;
        float Width(string text,float px)=>string.IsNullOrEmpty(text)?0:(float)measure.Invoke(pen,new object[]{text,px*s,0f,false})!;

        var office=tag.Office??"";
        if(lead.IsPlayer && !string.IsNullOrEmpty(tag.School) && tag.School!=faction)
            faction=string.IsNullOrEmpty(faction)?tag.School:tag.School+"  /  "+faction;
        float officeWidth=Width(office,12);
        var slots=Layout(bounds,s,Width(health,13),Width(realm,12),officeWidth);
        float officeSize=officeWidth>slots.office.Width?Math.Max(10,12*slots.office.Width/officeWidth):12;
        void Text(string? text,UiRect r,float size,Vector4 colour) {
            if(string.IsNullOrEmpty(text) || r.Width<5*s) return;
            float px=size*s;
            var value=(string)fit.Invoke(pen,new object[]{text,r.Width+0.01f,px,0f,false})!;
            float y=r.Y+(r.Height-(float)line.Invoke(pen,new object[]{px})!)*.5f;
            DrawLabel(pen,value,r.X,y,px,colour);
        }
        Text(name,slots.title,15,ink);
        Text(office,slots.office,officeSize,ink);
        Text(faction,slots.faction,12,ink with {W=.76f});
        Text(realm,slots.realm,12,ink);
        if(tag.Form is {} move && bounds.Y>26*s) {
            // Keep wounds, identity, faction, office and realm visible throughout.
            var r=new UiRect(bounds.X,bounds.Y-25*s,Math.Min(bounds.Width,Width(move,13)+28*s),23*s);
            movePlate.Invoke(canvas,new object?[]{r,-1f,default(Vector2),null,false});
            Text(move,new UiRect(r.X+12*s,r.Y,r.Width-24*s,r.Height),13,new Vector4(.94f,.86f,.68f,1));
        }
        return status;
    }
}
