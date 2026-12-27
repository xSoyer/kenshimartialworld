using System;
using System.Collections.Generic;
using System.Numerics;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Combat;

namespace FourGates;

enum ArtMotion { Strike, Guard, Step, Kick, Brace, Fist, Polearm, Blunt }

// Short-lived presentation data only. Positions come from the rendered rig on each client.
readonly record struct ArtFlash(CharacterId Who,long Start,ArtMotion Motion,int Dye,float Strength,bool Finish,float Age=0,int Limb=-1,bool ShortTrail=false)
{
    internal const float WindupStrength=.62f;
    internal static int DyeFor(Design? design,int fallback) {
        var school=Depth.School(design)?.Code??Disciplines.Find(design)?.Sect;
        var order=Array.Find(Order.All,x=>x.Code==school);
        return order?.Code switch {
            // Keep art light distinct from native blood without changing clothing dyes.
            "sun"=>0xFFDB52, "shadow"=>0x9464E8, "chain"=>0xDEA15C, "mist"=>0xDD9CEC,
            "reed" or "iron" or "eclipse"=>order.Trim,
            _=>order?.Main??fallback
        };
    }
    // Robe dyes are sRGB. Preserve hue in linear light and keep bright channels below clipping.
    internal static Vector4 Ink(int dye,float opacity) {
        float r=(dye>>16)&255,g=(dye>>8)&255,b=dye&255;
        float peak=MathF.Max(1,MathF.Max(r,MathF.Max(g,b)));
        float Channel(float c)=>.92f*MathF.Pow(c/peak,2.4f);
        return new(Channel(r),Channel(g),Channel(b),Math.Clamp(opacity,0,1));
    }
    internal bool Preparing=>Strength==WindupStrength;
    internal float Envelope=>Preparing ? .55f+.45f*Math.Clamp(Age*3,0,1) : 1-Age*Age*Age;
    internal float LightPower=>Strength*(Preparing?Envelope:1)*(Motion switch {
        ArtMotion.Blunt=>.42f, ArtMotion.Guard or ArtMotion.Brace=>.32f,
        ArtMotion.Polearm=>.56f, _=>Finish?1.28f:1f
    });
    internal float Duration=>Motion==ArtMotion.Fist?.88f:Finish?.96f:Motion switch {
        ArtMotion.Guard or ArtMotion.Brace=>.38f, ArtMotion.Polearm=>.82f, ArtMotion.Step=>.6f, _=>.7f
    };
    // Spinning animations can plant the nominal attack leg and swing the other.
    // Defer to the combat record for level sweeps and jumps with both feet even.
    internal static int KickingSide(int limb,float leftY,float rightY)=>
        MathF.Abs(leftY-rightY)>1.8f ? (leftY>rightY?2:3) : limb;
    internal static void Draw(ModContext context,ModFrame frame) {
        if(frame.TitleOpen || frame.Snapshot.MurimRealm()?.Flashes is not {Length:>0} events) return;
        int remaining=14;
        Span<CharacterId> lit=stackalloc CharacterId[14];
        int count=0;
        foreach(var fx in events) {
            var who=fx.Who;
            var chest=context.DrawnAt(EffectAnchor.Bone(who,EffectAnchor.ChestBone));
            if(chest is not {} centre || Vector3.DistanceSquared(frame.CameraEye,centre)>360*360) continue;
            float t=fx.Age;
            float opacity=fx.Envelope*fx.Strength;
            var colour=Ink(fx.Dye,opacity);
            string key=$"art-{who.Slot}-{who.Generation}-{fx.Start}-";
            bool guard=fx.Motion is ArtMotion.Guard or ArtMotion.Brace;
            void Ribbon(int i,Vector3 pos,float width) {
                context.KeepTrail(EffectAnchor.Tracked(key+i,pos),new TrailStyle {
                    Colour=colour with {W=colour.W*(fx.ShortTrail?.34f:.68f)},
                    Width=width*fx.Strength,EndWidth=.035f,Seconds=fx.ShortTrail?.075f:guard?.085f:.2f
                },.115f);
            }
            var view=frame.CameraEye-centre;
            if(view.LengthSquared()<.01f) continue;
            view=Vector3.Normalize(view);
            bool coated=false;
            float scale=fx.Finish?1.35f:1;
            if((guard || fx.Motion is ArtMotion.Strike or ArtMotion.Polearm or ArtMotion.Blunt) &&
                context.DrawnAt(EffectAnchor.Weapon(who,new Vector3(0,8.5f,0))) is {} tip &&
                context.DrawnAt(EffectAnchor.Weapon(who,new Vector3(0,1,0))) is {} grip) {
                coated=true;
                // Snapshots are newest first. Only the newest cue controls the material.
                bool alreadyLit=false;
                for(int j=0;j<count;j++) if(lit[j]==who) alreadyLit=true;
                if(!alreadyLit) {
                    lit[count++]=who;
                    var dye=new Vector3(colour.X,colour.Y,colour.Z);
                    context.Glow(GlowTarget.Weapon(who),dye,fx.Preparing?.26f:MathF.Max(.01f,fx.Duration*(1-t)),fx.LightPower);
                    if(fx.Motion==ArtMotion.Polearm) {
                        // The stock mask leaves the butt of a staff bare. Trace both moving ends.
                        var butt=Vector3.Lerp(tip,grip,8.5f/7.5f);
                        var axis=tip-butt;
                        var surface=view*.52f;
                        context.AddTracer(butt-axis*.07f+surface,butt+axis*.43f+surface,1.65f*scale,colour);
                        context.AddTracer(tip+axis*.07f+surface,tip-axis*.43f+surface,1.65f*scale,colour);
                        // Part the Current keeps both ends lit but leaves only a short tip trace.
                        Ribbon(0,tip,(fx.ShortTrail?.52f:1.04f)*scale);
                        if(!fx.ShortTrail) Ribbon(1,butt,1.04f*scale);
                    } else if(!guard && fx.Motion!=ArtMotion.Blunt) {
                        Ribbon(0,tip,1.1f*scale);
                        Ribbon(1,Vector3.Lerp(grip,tip,.76f),.62f*scale);
                        context.AddTracer(Vector3.Lerp(grip,tip,.62f)+view*.54f,tip+view*.54f,
                            .94f*scale,colour with {W=colour.W*(1-t)});
                    }
                }
            }
            void Flecks(Vector3 origin) {
                if(t>.28f || fx.Strength==WindupStrength) return;
                float travel=t/.28f;
                for(int j=0;j<4;j++) {
                    float angle=2.4f*j+who.Slot;
                    var direction=new Vector3(MathF.Cos(angle),.3f+.24f*j,MathF.Sin(angle));
                    var head=origin+direction*(.6f+travel*2.7f)-Vector3.UnitY*(travel*travel);
                    context.AddTracer(head,head-direction*.54f,.24f,colour with {W=colour.W*(1-travel)});
                }
            }
            if(guard) {
                // Bind the guard to the actual parrying surface. Never draw a chest halo.
                if(!coated) for(int i=0;i<2;i++) {
                    if(context.DrawnAt(EffectAnchor.Bone(who,i==0?"Bip01 R Forearm":"Bip01 L Forearm")) is not {} elbow ||
                       context.DrawnAt(EffectAnchor.Bone(who,i==0?"Bip01 R Hand":"Bip01 L Hand")) is not {} wrist) continue;
                    var arm=wrist-elbow;
                    if(arm.LengthSquared()<.01f) continue;
                    var surface=view*.85f;
                    var end=wrist+Vector3.Normalize(arm)*1.1f;
                    context.AddTracer(elbow+surface,end+surface,2.15f*scale,colour);
                    context.AddTracer(wrist-arm*.45f+surface,end+surface,1.3f*scale,colour);
                }
            } else if(!coated) {
                int limb=fx.Limb;
                if(fx.Motion==ArtMotion.Kick &&
                   context.DrawnAt(EffectAnchor.Bone(who,"Bip01 L Foot")) is {} left &&
                   context.DrawnAt(EffectAnchor.Bone(who,"Bip01 R Foot")) is {} right)
                    limb=KickingSide(limb,left.Y,right.Y);
                for(int i=0;i<2;i++) {
                    bool foot=fx.Motion is ArtMotion.Step or ArtMotion.Kick;
                    bool punch=fx.Motion==ArtMotion.Fist;
                    if((punch || fx.Motion==ArtMotion.Kick) && limb>=0 && (limb&1)!=1-i) continue;
                    var bone=foot?(i==0?"Bip01 R Foot":"Bip01 L Foot"):(i==0?"Bip01 R Hand":"Bip01 L Hand");
                    var joint=context.DrawnAt(EffectAnchor.Bone(who,bone));
                    if(joint==null) continue;
                    float a=5*t+i*MathF.PI;
                    float r=1.16f-.4f*t;
                    var origin=joint.Value;
                    if(punch || fx.Motion==ArtMotion.Kick) {
                        string jointName=foot?(i==0?"Bip01 R Calf":"Bip01 L Calf"):(i==0?"Bip01 R Forearm":"Bip01 L Forearm");
                        if(context.DrawnAt(EffectAnchor.Bone(who,jointName)) is not {} elbow) continue;
                        var axis=origin-elbow;
                        if(axis.LengthSquared()<.01f) continue;
                        var end=origin+Vector3.Normalize(axis)*(foot?.45f:1.05f);
                        var surface=view*(foot?1.05f:1.34f);
                        if(punch) {
                            // Follow the sleeve edges so contact does not hide the entire cue.
                            var across=Vector3.Cross(axis,view);
                            if(across.LengthSquared()>.01f) {
                                across=Vector3.Normalize(across);
                                for(int sign=-1;sign<=1;sign+=2)
                                    context.AddTracer(elbow+surface+across*(sign*1.44f),end+surface+across*(sign*.8f),1.58f*scale,colour);
                            }
                            Ribbon(5+i,origin+surface,2.1f*scale);
                        }
                        context.AddTracer(elbow+surface,end+axis*.2f+surface,3.05f*scale,colour);
                        context.AddTracer(origin-axis*.37f+surface,end+surface,1.92f*scale,colour);
                        var side=Vector3.Cross(axis,view);
                        if(side.LengthSquared()>.01f) {
                            side=Vector3.Normalize(side);
                            context.AddTracer(end+surface-side*1.55f,end+surface+side*1.55f,1.8f*scale,colour);
                        }
                        Ribbon(3+i,end,1.8f*scale);
                        Flecks(end+surface);
                        continue;
                    }
                    Vector3 Arc(float angle)=>origin+new Vector3(r*MathF.Cos(angle),r*.68f*MathF.Sin(angle),r*MathF.Sin(angle));
                    Ribbon(i,Arc(a),1.35f);
                    for(int j=0;j<5;j++)
                        context.AddTracer(Arc(a-j*.52f),Arc(a-(j+1)*.52f),(1.52f-.15f*j)*scale,colour);
                }
            }
            if(fx.Finish && fx.Motion==ArtMotion.Step) {
                float angle=t*4;
                Ribbon(2,centre+new Vector3(3*MathF.Cos(angle),t*4-2,3*MathF.Sin(angle)),1.45f);
            }
            if(--remaining==0) break;
        }
    }
}

sealed partial class Path
{
    readonly List<ArtFlash> flashes=new();
    internal void InterruptPreview(CharacterId who) {
        lock(flashes) {
            for(int i=flashes.Count-1;i>=0;i--)
                if(flashes[i].Who==who && flashes[i].Strength==ArtFlash.WindupStrength) flashes.RemoveAt(i);
        }
    }
    internal void Flash(World w,CharacterId id,Disciple d,ArtMotion motion,int limb=-1,EquippedArt? windup=null) {
        if(d.Concealed || !w.Characters.IsAlive(id)) return;
        var art=windup??d.CueArt;
        bool finish=windup==null && d.CueFinish;
        var design=art.Design;
        if(motion==ArtMotion.Strike && (limb is 2 or 3 || (limb<0 && Disciplines.Find(design)?.Style=="Leg"))) motion=ArtMotion.Kick;
        if(motion==ArtMotion.Strike && w.Characters.Cold(id.Slot)?.Fighter?.Unarmed==true) motion=ArtMotion.Fist;
        if(motion==ArtMotion.Strike) motion=d.HeldSkill switch {
            Meitou.Data.Gameplay.Bodies.StatsEnumerated.Polearms=>ArtMotion.Polearm,
            Meitou.Data.Gameplay.Bodies.StatsEnumerated.Blunt=>ArtMotion.Blunt,
            _=>motion
        };
        if(motion==ArtMotion.Guard && art.Form==4) motion=ArtMotion.Brace;
        int fallback=d.HomeSchool && design!=null && d.Signature==design?Palette(d).Cloth:0x88C9BB;
        float strength=Math.Clamp(.83f+.045f*art.Level+.021f*d.Rank+(finish?.18f:0),.8f,1.35f);
        var cue=new ArtFlash(id,w.Tick,motion,ArtFlash.DyeFor(design,fallback),
            windup!=null?ArtFlash.WindupStrength:strength,finish,Limb:limb,
            ShortTrail:motion==ArtMotion.Polearm && Disciplines.Find(design)?.Key=="pole");
        // Meitou can commit attacks on several partitions concurrently. Snapshots
        // read the list after the parallel phase has joined.
        lock(flashes) {
            flashes.RemoveAll(f=>f.Who==id && f.Preparing);
            if(flashes.Count>=64) flashes.RemoveAt(0);
            flashes.Add(cue);
        }
    }
    internal ArtFlash[] VisibleFlashes(World w) {
        if(flashes.Count==0) return [];
        var result=new List<ArtFlash>();
        for(int i=flashes.Count-1;i>=0;i--) {
            var fx=flashes[i];
            float age=(w.Tick-fx.Start)*w.TickSeconds/fx.Duration;
            if(fx.Preparing && w.SystemOf<CombatSystem>() is {} combat && w.Characters.IsAlive(fx.Who)) {
                var swing=combat.StateOf(fx.Who);
                // Track the actual swing, including a slow windup. A cancelled swing ends its cue.
                if(swing.AttackStart==fx.Start && swing.AttackTech>=0)
                    age=(w.Tick-fx.Start)/(float)Math.Max(1,swing.AttackEnd-swing.AttackStart);
                else if(w.Tick>fx.Start) age=1;
            }
            if(age<0 || age>=1 || !w.Characters.IsAlive(fx.Who) || Trained(w,fx.Who) is not {Concealed:false}) {
                flashes.RemoveAt(i);
                continue;
            }
            result.Add(fx with {Age=age});
        }
        return result.ToArray();
    }
}
