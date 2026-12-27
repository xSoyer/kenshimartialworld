using System;
using System.Linq;
using System.Numerics;
using HarmonyLib;
using Meitou.Game.Host.Input;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using Keyboard=Silk.NET.Input.IKeyboard;
using Mouse=Silk.NET.Input.IMouse;
using K=Silk.NET.Input.Key;

namespace FourGates;

#if COMBAT_LAB
// Silk events and the frame callback live on the game thread. Only SimCommands cross into the world.
sealed class Controls : ICameraModifier
{
    public static Controls? Live;
    readonly ModContext context;
    public Controls(ModContext context) => this.context=context;
    CharacterId owner=CharacterId.None;
    Keyboard? keyboard;
    Gesture direction=new();
    Vector2? anchor;
    Vector3 centre;
    float yaw,pitch;
    bool eligible,toggle,draw,guard,lower,exit,moving,ready;
    Gate strike,lastGuard;
    int epoch=-1;
    long lastFrame;
    double clock,nextMove,nextGuard,bufferUntil;
    long strikeTick=-1;
    internal static bool WaitingOnSwing(long issued,long published,CharacterId owner,CharacterId swingOwner)=>
        issued>=0 && (published<=issued || swingOwner==owner);
    Vector3 previousMove,previousAim;
    internal bool HudEligible {get;private set;}
    public bool InControl=>!owner.IsNone;
    internal readonly Markers Indicators=new();
    bool Active => !owner.IsNone && !exit && Recent;
    bool Recent => Environment.TickCount64-lastFrame<500;
    static bool Plain(Keyboard k) => !k.IsKeyPressed(K.ControlLeft) && !k.IsKeyPressed(K.ControlRight) &&
        !k.IsKeyPressed(K.AltLeft) && !k.IsKeyPressed(K.AltRight);

    public bool KeyDown(Keyboard k,K key)
    {
        if(!Recent || !eligible || !Plain(k)) return true;
        if(key==K.V) { keyboard=k; toggle=true; return false; }
        if(key==K.R && toggle && owner.IsNone) { draw=true; return false; }
        if(!Active) return true;
        if(key==K.Escape) { exit=true; return false; }
        if(key==K.R) { draw=true; return false; }
        return key is not (K.W or K.A or K.S or K.D);
    }
    public bool Button(MouseButton? button,bool down)
    {
        if(!Active || button is not (MouseButton.Left or MouseButton.Right)) return true;
        if(button==MouseButton.Left) {
            if(down) { strike=direction.Side; bufferUntil=clock+.45; }
        } else {
            guard=down;
            lower=!down;
            if(down) { nextGuard=0; strike=0; }
        }
        return false;
    }
    public bool MouseMove(Mouse mouse,Vector2 position)
    {
        if(!Active) return true;
        anchor ??= position;
        var delta=position-anchor.Value;
        if(delta.LengthSquared()<.5f) return false;
        if(ready) direction.Track(delta,clock);
        yaw-=delta.X*.0025f;
        pitch=Math.Clamp(pitch+delta.Y*.0025f,-.65f,.9f);
        if(guard && direction.Side!=lastGuard) nextGuard=0;
        mouse.Position=anchor.Value;
        return false;
    }
    public void LostFocus() { exit=true; eligible=false; toggle=false; }
    public static Vector3 Forward(float yaw)=>new(-MathF.Sin(yaw),0,-MathF.Cos(yaw));
    public static Vector3 Right(float yaw)=>new(MathF.Cos(yaw),0,-MathF.Sin(yaw));
    public static Vector3 Direction(float yaw,int x,int z)=>
        x==0 && z==0 ? default : Vector3.Normalize(Forward(yaw)*z+Right(yaw)*x);
    public void ModifyCamera(ref CameraModifierContext ctx)
    {
        if(!Active || ctx.IsCinemaActive || ctx.IsFreeCamera || ctx.IsPhotoModeActive) return;
        Shoulder(ctx.Camera,centre,yaw,pitch);
        ctx.Exclusive=true;
    }
    internal static void Shoulder(Meitou.Game.Rendering.Frame.WorldCamera camera,Vector3 centre,float yaw,float pitch) {
        camera.Target=centre+Vector3.UnitY*18+Right(yaw)*5;
        camera.Yaw=yaw;
        camera.Pitch=pitch;
        camera.Distance=55;
    }
    void Reset()
    {
        owner=CharacterId.None;
        Indicators.Reset(); Clips.Update(CharacterId.None,null);
        ready=guard=lower=draw=exit=toggle=moving=false;
        strike=0; anchor=null; direction=new();
        strikeTick=-1; nextMove=nextGuard=0; previousAim=default;
    }
    internal readonly RC2Pose Clips=new();
    internal static void IssueSwing(WorldSnapshot snapshot,CharacterSnapshot player,Vector3 forward,Gate side,long tick,Action<SimCommand> send) {
        send(new Intent(player.Id,Move.Strike,side){Tick=tick,Field=forward});
    }
    public void Frame(ModFrame f)
    {
        lastFrame=Environment.TickCount64;
        clock+=f.Seconds;
        if(epoch!=f.WorldNumber) { epoch=f.WorldNumber; Reset(); }
        var lead=f.Selected.Count==1 ? f.Selected[0] : CharacterId.None;
        var player=lead.IsNone ? null : f.Snapshot.Characters.FirstOrDefault(x=>x.Id==lead);
        HudEligible=player is {IsPlayer:true} && player.Body is not ({Dead:true} or {Unconscious:true}) &&
            player.CarriedBy.IsNone && f.UiVisible && !f.TitleOpen && !f.ModalOpen &&
            !f.BuildModeActive && !f.DialogueOpen && !f.ContextMenuOpen && !f.PhotoModeActive;
        eligible=HudEligible && f.OpenScreens.Count==0 && !f.TextInputFocused;
        void Send(Move m,Gate g=0)=>context.Enqueue(new Intent(owner,m,g){Tick=f.Tick,Field=Forward(yaw)});
        void Stop() {
            if(moving && ready)
                context.Enqueue(new Intent(owner,Move.Footwork,0){Tick=f.Tick});
            else if(moving) context.Enqueue(new StopCommand(new[]{owner}){Tick=f.Tick});
            moving=false;
        }
        if(!owner.IsNone && (toggle || exit || !eligible || owner!=lead)) {
            Stop(); Send(Move.Release); Reset(); return;
        }
        if(exit || !eligible) { Reset(); return; }
        if(toggle) {
            toggle=false; owner=lead; yaw=player!.Yaw+MathF.PI; pitch=.15f;
            if(f.Snapshot.MurimJournal()?.Cues?.PointBout!=true)
                context.Enqueue(new StopCommand(new[]{owner}){Tick=f.Tick});
            Send(Move.Toggle);
        }
        if(owner.IsNone) return;
        centre=player!.Position;
        var before=f.PreviousSnapshot.Characters.FirstOrDefault(x=>x.Id==owner);
        if(before!=null) centre=Vector3.Lerp(before.Position,centre,Math.Clamp(f.Alpha,0,1));
        if(draw) {
            Stop();
            previousAim=default; direction=new();
            strike=0; Send(Move.Draw); ready=!ready; draw=false; strikeTick=-1; }
        if(!WaitingOnSwing(strikeTick,f.Snapshot.Tick,owner,f.Snapshot.MurimRealm()?.SwingOwner??CharacterId.None))
            strikeTick=-1;
        Clips.Update(owner,ready?f.Snapshot.MurimJournal()?.Cues:null);
        if(ready) Indicators.Update(f,owner,centre,Forward(yaw),direction.Side,guard,clock);
        else Indicators.Reset();
        if(ready && Vector3.Dot(previousAim,Forward(yaw))<.99995f) {
            Send(Move.Face); previousAim=Forward(yaw);
        }
        if(lower) { Send(Move.Lower); lower=false; }
        if(guard && ready && strike==0 && strikeTick<0 && !f.Paused && clock>=nextGuard) {
            lastGuard=direction.Side;
            Send(Move.Guard,lastGuard);
            nextGuard=clock+.08/Math.Max(1,f.Speed);
        }
        // Don't reissue a fight order through an existing attack or let held guard
        // replace the queued blow. Buffer one actual press near recovery.
        if(clock>bufferUntil) strike=0;
        if(strike!=0 && strikeTick<0) {
            if(ready) {
                strikeTick=f.Tick;
                IssueSwing(f.Snapshot,player,Forward(yaw),strike,strikeTick,context.Enqueue);
            } else Send(Move.Strike,strike);
            strike=0;
        }
        int Held(K k)=>keyboard?.IsKeyPressed(k)==true?1:0;
        var move=Direction(yaw,Held(K.D)-Held(K.A),Held(K.W)-Held(K.S));
        if(move==default || f.Paused) { Stop(); return; }
        if(!moving || clock>=nextMove || Vector3.Dot(previousMove,move)<(ready?.99995f:.98f)) {
            if(ready) context.Enqueue(new Intent(owner,Move.Footwork,0){Tick=f.Tick,Field=move});
            else context.Enqueue(new MoveOrder(new[]{owner},player.Position+move*28){Tick=f.Tick});
            moving=true; previousMove=move; nextMove=clock+(ready?.06:.13)/Math.Max(1,f.Speed);
        }
    }
}

[HarmonyPatch]
static class InputHooks
{
    static Type Loop=>typeof(ModFrame).Assembly.GetType("Meitou.Game.Host.GameLoop",true)!;
    [HarmonyPatch] static class Keys
    {
        static System.Reflection.MethodBase TargetMethod()=>AccessTools.Method(Loop,"OnKeyDown");
        static bool Prefix(Keyboard __0,K __1)=>Controls.Live?.KeyDown(__0,__1)??true;
    }
    [HarmonyPatch] static class Down
    {
        static System.Reflection.MethodBase TargetMethod()=>AccessTools.Method(Loop,"PointerDown");
        static bool Prefix(MouseButton? __0)=>Controls.Live?.Button(__0,true)??true;
    }
    [HarmonyPatch] static class Up
    {
        static System.Reflection.MethodBase TargetMethod()=>AccessTools.Method(Loop,"PointerUp");
        static bool Prefix(MouseButton? __0)=>Controls.Live?.Button(__0,false)??true;
    }
    [HarmonyPatch] static class Motion
    {
        static System.Reflection.MethodBase TargetMethod()=>AccessTools.Method(Loop,"OnMouseMove");
        static bool Prefix(Mouse __0,Vector2 __1)=>Controls.Live?.MouseMove(__0,__1)??true;
    }
    [HarmonyPatch(typeof(InputState),nameof(InputState.ReleaseAll))]
    static class Focus { static void Prefix()=>Controls.Live?.LostFocus(); }
}




#else
sealed class Controls {
    internal Controls(ModContext context) {}
    internal bool HudEligible {get;private set;}
    internal bool InControl=>false;
    internal void Frame(ModFrame f){
        var lead=f.Selected.Count==1 ? f.Selected[0] : CharacterId.None;
        var player=lead.IsNone ? null : f.Snapshot.Characters.FirstOrDefault(x=>x.Id==lead);
        HudEligible=player is {IsPlayer:true} && player.Body is not ({Dead:true} or {Unconscious:true}) &&
            player.CarriedBy.IsNone && f.UiVisible && !f.TitleOpen && !f.ModalOpen &&
            !f.BuildModeActive && !f.DialogueOpen && !f.ContextMenuOpen && !f.PhotoModeActive;
    }
}
#endif
