using System;
using System.Linq;
using System.Numerics;
using System.Collections.Generic;
using Meitou.Game.Ui;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Combat;

namespace FourGates;

readonly record struct Threat(CharacterId Who,Gate Required);
readonly record struct Feedback(CharacterId Who,Gate Strike,long Block,Threat[] Incoming,bool PointBout=false,string Contact="",string? Clip=null,float Progress=0);

sealed partial class Path
{
    long lastBlock,contactUntil;
    string contact="";
    void ShowContact(World w,string text) {
        contact=text;
        contactUntil=w.Tick+(long)Math.Ceiling(.65/w.TickSeconds);
    }
    internal static Gate Incoming(CombatSystem combat,CombatSlot state,CharacterId owner,long tick,bool behind)
    {
        if(state.TargetSlot!=owner.Slot || state.TargetGeneration!=owner.Generation || state.Ranged || state.Down ||
           state.AttackTech<0 || state.NextBlow<1 || state.AttackTicks<=0 || tick<state.AttackStart) return Gate.None;
        var t=combat.Techniques[state.AttackTech];
        if(t.IsBlock || t.IsDodge || state.NextBlow>t.Blows ||
            tick>state.AttackStart+MathF.Ceiling(t.StrikeProgress(state.NextBlow)*state.AttackTicks)) return Gate.None;
        int side=HitOutcomes.Facing(t.DirectionOf(state.NextBlow),behind);
        return side is >=1 and <=4 ? (Gate)side : Gate.None;
    }

    // Publish only committed swings. Camera-facing and projection belong to the display thread.
    internal Feedback? Markers(World w)
    {
        if(Owner.IsNone || !Drawn || !Player(w,Owner) || w.SystemOf<CombatSystem>() is not {} combat) return null;
        if(EncounterMarkers(w) is {} points) return points;
        float progress=0;
        Gate swing=Gate.None;
        if(combat.Playing(Owner,w.Tick) is {IsAttack:true,Progress:<1} playing)
            { swing=committed!=0?committed:Strikes.Impact((Gate)playing.Technique.AttackDirection1); progress=playing.Progress; }
        else if(drill>=0 && (w.Tick-drillStart)*w.TickSeconds<.8f)
            swing=Strikes.Impact((Gate)combat.Techniques[drill].AttackDirection1);
        ref readonly var self=ref w.Characters.Previous[Owner.Slot];
        List<Threat>? incoming=null;
        for(int i=0;i<w.Characters.HighWater;i++) {
            ref readonly var other=ref w.Characters.Previous[i];
            if(!other.Alive || i==Owner.Slot) continue;
            var delta=other.Position-self.Position;
            if(Math.Abs(delta.Y)>12 || delta.X*delta.X+delta.Z*delta.Z>1600) continue;
            var id=w.Characters.IdOf(i);
            var state=combat.StateOf(id);
            if(state.TargetSlot!=Owner.Slot || state.NextBlow==0) continue;
            var c=w.Characters.Cold(i);
            if(c==null || c.IsPlayer || c.Departed || c.Medical?.Incapacitated==true) continue;
            var side=Incoming(combat,state,Owner,w.Tick,HitOutcomes.Behind(other.Position,self.Position,self.Yaw));
            if(side!=Gate.None && w.Walkability.LineOfSight(self.Position,other.Position))
                (incoming??=new()).Add(new(id,side));
        }
        return new Feedback(Owner,swing,lastBlock,incoming?.ToArray()??Array.Empty<Threat>(),false,w.Tick<contactUntil?contact:"",swing!=0?poseClip:null,progress);
    }
}

sealed class Markers
{
    internal static readonly Vector4 White=Vector4.One,Amber=new(1,.75f,.25f,1),Cyan=new(.35f,.85f,1,1),
        Orange=new(1,.4f,.2f,1),Green=new(.3f,1,.4f,1);
    internal static float Angle(Gate side)=>side switch {
        Gate.Right=>MathF.PI/2,Gate.Thrust=>MathF.PI,Gate.Left=>-MathF.PI/2,_=>0
    };
    internal static (Gate side,Vector4 tint) Player(Gate selected,Gate swing,bool guarding)=>
        swing!=Gate.None?(swing,Amber):guarding?(selected,Cyan):(selected,White);
    internal static bool Closer(Vector3 delta,Vector3 forward,ref float nearest)
    {
        if(Math.Abs(delta.Y)>12) return false;
        delta.Y=0;
        float d=delta.LengthSquared();
        if(d<.01f || d>nearest || Vector3.Dot(delta,forward)<.1f*MathF.Sqrt(d)) return false;
        nearest=d;
        return true;
    }
    Vector2? self,enemy;
    Gate selected,required;
    Vector4 colour;
    long seen;
    double until;
    bool blocked;
    string message="";
    public void Reset() { self=enemy=null; until=0; seen=0; blocked=false; }
    internal bool Flash(long sequence,double now)
    {
        if(sequence!=seen) { seen=sequence; until=sequence==0?0:now+.30; }
        return now<until;
    }
    public void Update(ModFrame f,CharacterId owner,Vector3 centre,Vector3 forward,Gate side,bool guarding,double now)
    {
        var cues=f.Snapshot.MurimJournal()?.Cues;
        var current=cues is {} data && data.Who==owner ? data : default;
        self=f.Project(centre+Vector3.UnitY*25);
        (selected,colour)=Player(side,current.Strike,guarding);
        blocked=Flash(current.Block,now);
        message=current.Contact??"";
        enemy=null;
        if(current.Incoming==null) return;
        float nearest=1600;
        foreach(var t in current.Incoming) {
            var target=f.Snapshot.Characters.FirstOrDefault(x=>x.Id==t.Who);
            if(target==null || target.Body is {Dead:true} or {Unconscious:true}) continue;
            var pos=target.Position;
            var prev=f.PreviousSnapshot.Characters.FirstOrDefault(x=>x.Id==t.Who);
            if(prev!=null) pos=Vector3.Lerp(prev.Position,pos,Math.Clamp(f.Alpha,0,1));
            if(f.Project(pos+Vector3.UnitY*27) is not {} projected ||
                !Closer(pos-centre,forward,ref nearest)) continue;
            enemy=projected; required=t.Required;
        }
    }
    internal static UiNode Arrow(string key,string atlas,Vector2 p,Gate gate,Vector4 tint)=>
        new(key,UiNodeKind.Image){Pickable=false,Image=atlas,ImageCrop=UiImageCrop.Pixels(592,235,32,27),
            Placement=new(32,27,p.X-16,p.Y-13),Tint=tint,ImageAngle=Angle(gate)};
    public UiNode Draw(UiRegistration r,UiFrameContext frame,string atlas,string blockStyle)
    {
        var root=new UiNode(r.Key("markers")){Pickable=false,Placement=new(frame.Viewport.Width,frame.Viewport.Height,0,0)};
        if(self is {} p) root.Children.Add(blocked?
            new UiNode(r.Key("block"),UiNodeKind.Label){Text="BLOCK",Style=blockStyle,Pickable=false,Placement=new(100,28,p.X-50,p.Y-14)}
            :Arrow(r.Key("direction"),atlas,p,selected,colour));
        if(self is {} at && message.Length>0 && !blocked)
            root.Children.Add(new UiNode(r.Key("contact"),UiNodeKind.Label){Text=message,Style=blockStyle,
                Pickable=false,Placement=new(160,26,at.X-80,at.Y-48)});
        if(enemy is {} q) root.Children.Add(Arrow(r.Key("incoming"),atlas,q,required,Orange));
        return root;
    }
}
