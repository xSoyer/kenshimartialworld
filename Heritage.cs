using System;
using System.Linq;
using System.IO;
using System.Numerics;
using System.Collections.Generic;
using Meitou.Data.World;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation.Bodies;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Items;

namespace FourGates;

sealed partial class Disciple {
    internal long Rubbings;
    internal double NextYard;
    internal void WriteHeritage(BinaryWriter b,bool wide=false) { if(wide)b.Write(Rubbings); else b.Write(checked((int)Rubbings)); b.Write(NextYard); WriteScars(b); }
    internal void ReadHeritage(BinaryReader b,bool wide=false) {
        Rubbings=wide?b.ReadInt64():b.ReadInt32(); NextYard=b.ReadDouble();
        if(Rubbings<0 || (Rubbings>>52)!=0 || !double.IsFinite(NextYard) || NextYard<0)
            throw new InvalidDataException("Invalid inheritance data");
        ReadScars(b);
    }
    internal void HashHeritage(ref StateHasher h) { h.Add(Rubbings); h.Add(NextYard); HashScars(ref h); }
}

sealed record SwordCuts(int Index,Vector3 Centre,Vector3 Normal,bool Studied) {
    internal Matrix4x4 Pose {
        get {
            var x=Vector3.Normalize(Vector3.Cross(Vector3.UnitY,Normal));
            var z=Vector3.Cross(x,Normal);
            return Matrix4x4.CreateScale(1.6f)*new Matrix4x4(x.X,x.Y,x.Z,0, Normal.X,Normal.Y,Normal.Z,0,
                z.X,z.Y,z.Z,0,Centre.X,Centre.Y,Centre.Z,1);
        }
    }
}
sealed record HeritageScene(int Site,Vector3 Centre);
sealed partial class Path {
    internal static bool Carries(CharacterCold? c,string key)=>c?.Inventory?.All().Any(x=>x.Record==key && x.Quantity>0 && !x.IsLocked)==true;
    internal static bool Hive(CharacterCold c)=>c.Race?.GroupId is "42901-rebirth.mod" or "1533856-rebirth.mod";
    internal static bool Shek(CharacterCold c)=>c.Race?.GroupId=="42902-rebirth.mod";
    internal static bool SixTracks(World w,CharacterId id) {
        if(!w.Characters.IsAlive(id) || w.Characters.Cold(id.Slot) is not {} c || !Hive(c))return false;
        if(c.Stats?.Stored(StatsEnumerated.Dodge)>=40)return true;
        if(c.SquadId<0)return false;
        // Only a successful step asks for companions. No resident polling or offscreen gains.
        var at=At(w,id);
        var near=new List<int>();
        w.Grid.Query(at.X,at.Z,30,ref near,static (int slot,ref List<int> list)=>list.Add(slot));
        foreach(int slot in near) {
            ref readonly var body=ref w.Characters.Previous[slot];
            if(slot==id.Slot || !body.Alive || body.Dormant || Vector3.DistanceSquared(at,body.Position)>900 ||
               w.Characters.Cold(slot) is not {} peer || peer.Faction!=c.Faction || peer.SquadId!=c.SquadId ||
               !Hive(peer) || peer.Departed || peer.IsImprisoned || peer.SlaveState==1 || !peer.CarriedBy.IsNone ||
               peer.Medical is {Dead:true} or {Incapacitated:true} or {LegsMessedUp:true} or {Prone:true})continue;
            return true;
        }
        return false;
    }
    // The fitted joint is the source of truth, including removal, damage and
    // native repairs. One lesson per interval even with paired replacements.
    internal static (string Name,bool Calibrate,int Percent) BodyPractice(CharacterCold c,int exercise) {
        var t=c.Race is {} race?BodyTradition.Of(race.StringId,race.GroupId):default;
        string name=exercise>0 && t.Exercise==exercise?t.Name:"";
        bool fitted=false;
        if(exercise is 1 or 2 && c.Medical is {} body) {
            var target=exercise==1?BodyPartType.Arm:BodyPartType.Leg;
            for(int i=0;i<body.Parts.Count;i++) {
                var limb=body.Parts[i];
                if(limb.Template.Type!=target || limb.Limb!=LimbState.Replaced || limb.Flesh<=limb.Stun)continue;
                fitted=true;
                break;
            }
        }
        int allowance=fitted && Carries(c,Heirlooms.Socket)?2:0;
        int workshop=fitted?Math.Clamp((int)(c.Stats?.Stored(StatsEnumerated.Robotics)??0)/10+allowance,0,10):0;
        return (name,fitted,(name.Length>0?10:0)+workshop);
    }
    internal static readonly (string town,string name,int order,int page)[] Inheritances=new (string town,string name,int order,int page)[]{
        ("50243-rebirth.mod","Empty Bell School",3,2),
        ("55394-Newwworld.mod","Abandoned Crane School",5,3),
        ("48702-rebirth.mod","Tomb of the Last Watchman",9,3),
        ("50992-rebirth.mod","Tomb of Three Shields",2,4),
        ("55396-Newwworld.mod","Ashen Library",4,3),
        ("55397-rebirth.mod","Silent Hand School",6,4)
    }.Concat(Afterfall.Remnants.Select(x=>(x.town,x.name,x.order,x.page))).ToArray();
    internal static Design Teaching(int index)=>index<6?Order.All[Inheritances[index].order].Signature:
        Disciplines.All.Single(x=>x.Key==Afterfall.Remnants[index-6].key).Art;
    sealed record Place(int Site,Vector3 Position,string Name,Order? Sect=null);
    sealed record Survey(Place? Hall,Place? Clinic);
    internal string NearbyRoadHint(World w,CharacterId id) {
        if(Places(w) is not {} data || Trained(w,id) is not {} d) return "";
        var from=At(w,id);
        float best=float.MaxValue;
        string lead="";
        foreach(var site in data.Sites) {
            float distance=Range(from,site.Position);
            if(distance>=best) continue;
            int i=Array.FindIndex(Inheritances,x=>x.town==site.Record.Id);
            int j=Array.FindIndex(Afterfall.Tales,x=>x.Town==site.Record.Id);
            if(i>=0 && (d.Rubbings&(1L<<i))==0)
                lead=$"Old archives hold the papers of {Inheritances[i].name} from {site.Town.Name}.";
            else if(j>=0 && (d.Transcripts&(1<<j))==0)
                lead=$"Archive papers mention {site.Town.Name}. {Afterfall.Tales[j].Clue}";
            else continue;
            best=distance;
            lead+=" Search ruins for martial papers.";
        }
        return lead;
    }
    Survey? localSurvey;
    PopulationData? surveyData;
    Vector3 surveyFrom;
    long surveyed;
    long surveyedMask;
    string surveyedSect="";
    CharacterId surveyedBy=CharacterId.None;
    static float Range(Vector3 a,Vector3 b)=>Vector3.DistanceSquared(a,b);
    static bool IsCounter(PopulationData data,TownBuilding house)=>
        !house.Destroyed && !string.IsNullOrEmpty(house.ResidentsTemplate) &&
        data.Db.Find(house.ResidentsTemplate)?.GetReferences("vendors").Any(v=>v.TargetStringId=="murim-apothecary")==true;
    Meitou.Simulation.Locks.Fixture? TrainingHall(World w,Disciple d,PopulationData data) {
        if(!d.HomeSchool) return null;
        var leader=d.Standing==4?d:HomeHead(d);
        return leader!=null && leader.Headquarters!="" && w.Fixtures.Find(leader.Headquarters) is {} h && OwnDummy(data,h,HomeFaction(w,d))?h:null;
    }
    Survey SurveyPlaces(World w,CharacterId id,Disciple d) {
        var from=At(w,id);
        var data=Places(w);
        if(data==null) return new(null,null);
        if(localSurvey!=null && surveyData==data && surveyed<=w.Tick && w.Tick-surveyed<90 &&
            surveyedBy==id && surveyedSect==d.SectId && surveyedMask==d.Rubbings && Range(from,surveyFrom)<10000) return localSurvey;
        surveyedBy=id;surveyFrom=from;surveyData=data;surveyed=w.Tick;surveyedMask=d.Rubbings;surveyedSect=d.SectId;
        Place? hall=null,clinic=null;
        var own=Order.All.FirstOrDefault(x=>x.Id==d.SectId);
        foreach(var t in data.Sites) {
            var town=t.Record.Id;
            var order=own==null?Order.All.FirstOrDefault(x=>x.Seat.town==town):own.Seat.town==town?own:null;
            foreach(var b in t.Buildings) {
                if(order!=null && !b.Destroyed && w.Fixtures.ResidentsTemplate(b)==order.Chapter &&
                   (hall==null || Range(b.Position,from)<Range(hall.Position,from)))
                    hall=new(t.Index,b.Position,order.Name,order);
                if((clinic==null || Range(b.Position,from)<Range(clinic.Position,from)) && IsCounter(data,b))
                    clinic=new(t.Index,b.Position,t.Town.Name+" / "+b.Name);
            }
        }
        if(d.HomeSchool) hall=LocalHall(w,id,d,data) is {} h?new(-1,h.Position,d.Sect+" headquarters"):null;
        return localSurvey=new(hall,clinic);
    }

    internal HeritageScene? SurveyYard(World w,CharacterId id,Disciple d) =>
        SurveyPlaces(w,id,d).Hall is {} hall && Range(hall.Position,At(w,id))<900*900?new(hall.Site,hall.Position):null;
    bool AtYard(World w,CharacterId id,Place? p) {
        if(p==null) return false;
        var here=At(w,id);
        return Range(p.Position,here)<22*22 && string.IsNullOrEmpty(w.Sight.BuildingOf(id.Slot));
    }
    internal bool AtRefinery(World w,CharacterId id) {
        if(Trained(w,id) is not {} d || Places(w) is not {} data) return false;
        var here=At(w,id);
        foreach(var m in w.Machines.All)
            if(m.Data.Id==Workshop.Dispensary && m.Active && !m.Broken && m.PowerOn && m.HasPower &&
                Range(here,m.Position)<=18*18 && w.Walkability.LineOfSight(here,m.Position)) return true;
        var room=w.Sight.BuildingOf(id.Slot);
        if(!string.IsNullOrEmpty(room)) {
            int t=data.TownAt(At(w,id));
            if(t>=0 && data.Sites[t].Buildings.Any(b=>b.Key==room && IsCounter(data,b))) return true;
            int faction=HallOwner(w,room);
            if(faction>=0 && Member(w,id,faction)) return true;
            return LocalHall(w,id,d,data)?.Building==room;
        }
        return AtYard(w,id,SurveyPlaces(w,id,d).Hall);
    }
    internal string[] HeritageView(World w,CharacterId id,Disciple d) {
        var s=SurveyPlaces(w,id,d);
        return new[]{
            "Courtyard   /   "+(s.Hall?.Name??"No chapter found")+"   /   Drill every 6h",
            "Library   /   One Book and 5 merit per authorized page",
            "Refine   /   2 Reedleaf per tonic. Use the Alchemy Bench or prepare by hand.",
            "Inheritance   /   "+System.Numerics.BitOperations.PopCount((ulong)d.Rubbings&((1UL<<50)-1))+" of "+Inheritances.Length+"   /   Study martial research papers",
            d.DantianDamage==3?"Shattered Dantian   /   Cultivation permanently lost":
            $"Dantian {d.DantianDamage}/3   Severed {d.Severed}   /   Bath: tonic + salve + pill or 2 roots"
        };
    }
    bool AtForms(World w,CharacterId id,Disciple d,Survey s) {
        if(Places(w) is not {} data) return false;
        if(d.HomeSchool) return LocalHall(w,id,d,data) is {} h &&
            (h.Building==w.Sight.BuildingOf(id.Slot) || AtYard(w,id,s.Hall));
        if(s.Hall?.Sect is not {} sect || !Member(w,id,data.Relations.IndexOf(sect.Id))) return false;
        var room=w.Sight.BuildingOf(id.Slot);
        return !string.IsNullOrEmpty(room)?Entry(w,id,room,HallOwner(w,room)):AtYard(w,id,s.Hall);
    }
    // Only these two Fallen Tower instances share the fallen watchtower shell.
    // Keep stable slots independent of the order towns stream in.
    internal SwordCuts? TowerCuts(World w,CharacterId id,Disciple d) {
        var here=At(w,id);
        if(Math.Abs(here.X+99651)>300 && Math.Abs(here.X+60481)>300) return null;
        if(Places(w) is not {} data) return null;
        foreach(var t in data.Sites) {
            if(t.Record.Id!="47958-rebirth.mod") continue;
            foreach(var b in t.Buildings) {
                if(b.BuildingId!="4104-D-TwoStorey.mod") continue;
                int index=b.Position.X < -80000?0:1;
                // Surface samples from the two differently tilted stock exterior wall panels.
                var normal=Vector3.Normalize(index==0?new Vector3(-.440f,.631f,.638f):new Vector3(.261f,.638f,.724f));
                var point=b.Position+(index==0?new Vector3(-57.743f,101.508f,46.483f):new Vector3(-47.514f,103.942f,91.296f))+normal*.22f;
                if(Range(point,here)>280*280) continue;
                return new(index,point,normal,(d.Rubbings&(1L<<(50+index)))!=0);
            }
        }
        return null;
    }
    internal string StudyCuts(World w,CharacterId id,Disciple d,int index) {
        if(TowerCuts(w,id,d) is not {} cuts || cuts.Index!=index || Range(At(w,id),cuts.Centre)>110*110 ||
           !string.IsNullOrEmpty(w.Sight.BuildingOf(id.Slot))) return "Approach the sword scars from outside the tower.";
        if(cuts.Studied) return "You already studied these cuts.";
        if(!Quiet(w,id) || lessons.ContainsKey(id) || w.Characters.Cold(id.Slot) is not {Stats:{} stats} c)
            return "Stand still and out of combat.";
        var skill=DisciplineOf(c);
        float before=stats[skill];
        if(before>=100) return "No room for further weapon or fist practice.";
        stats.Gain(skill,1.5f);
        if(stats[skill]<=before) return "No room for further weapon or fist practice.";
        d.Rubbings|=1L<<(50+index);
        return (index==0?"The shorter cut turned the blade.":"The returning cut began below the guard.")+
            $" {skill} +{stats[skill]-before:0.##}.";
    }
    internal string HeritageAction(World w,CharacterId id,Disciple d,int action) {
        if(action is 9 or 10) return StudyCuts(w,id,d,action-9);
        var s=SurveyPlaces(w,id,d);
        var here=At(w,id);
        var bag=w.Characters.Cold(id.Slot)?.Inventory;
        string Guide(Place? p,string missing) {
            if(p==null) return missing;
            return p.Name+"   /   "+Bearing(p.Position-here);
        }
        if(action==0) return Guide(s.Hall,"No housed chapter. Check the directory.");
        if(action==3) return Guide(s.Clinic,"No staffed apothecary located.");
        if(action==5) return "Search ancient libraries, workshops and laboratories for martial papers.";
        if(action==8 && Places(w) is {} inns) {
            Place? nearest=null;
            foreach(var town in inns.Sites) foreach(var house in town.Buildings) {
                if(house.Destroyed || string.IsNullOrEmpty(house.ResidentsTemplate) ||
                   nearest!=null && Range(house.Position,here)>=Range(nearest.Position,here)) continue;
                if(inns.Db.Find(house.ResidentsTemplate) is not {} resident ||
                   !resident.GetBool("public beds") || !resident.GetBool("is trader") ||
                   !resident.GetReferences("vendors").Any(v=>v.TargetStringId=="murim-inn-menu")) continue;
                nearest=new(town.Index,house.Position,town.Town.Name+" / "+resident.GetString("building name"));
            }
            return nearest==null?"No staffed inn on this map.":nearest.Name+"   /   "+Bearing(nearest.Position-here);
        }
        if(!Quiet(w,id) || id==Owner || lessons.ContainsKey(id)) return "Finish training and stand still.";
        if(bag==null || Places(w) is not {} data) return "Inventory or world unavailable.";
        if(action==7) return StartDesk(w,id,d,0,bath:true);
        if(action==4) return "Use the Alchemy Bench or prepare a tonic with two Reedleaf.";
        if(action==6) return "Study martial research papers from your inventory.";
        if(action==2) return d.Lineage==null?"No registered school text.":StartDesk(w,id,d,d.Entitled,d.Lineage,library:true);
        if(!AtForms(w,id,d,s))
            return "Stand in your sect hall or courtyard as a member in good standing.";
        if(action==1) {
            if(d.Censured(w)) return "Your sect has suspended training for the day.";
            if(d.NextYard>w.GameHours) return $"Drill available in {d.NextYard-w.GameHours:0.0}h.";
            if(d.Injury>0) return "Recover before practice.";
            if(!d.Loadout().Any()) return "Equip an art and its matching weapon, or choose an unarmed style.";
            if(instruction.ContainsKey(id) || gathering.ContainsKey(id) || desk.ContainsKey(id)) return "Finish your current work first.";
            var forms=new Instruction(CharacterId.None,d.SectId,false,false,w.GameHours,true);
            if(!CanInstruct(w,id,d,forms)) {
                var body=w.Characters.Cold(id.Slot)?.Medical;
                if(body is {Hunger:<1.5f}) return $"Eat and digest food before practising. Hunger {Math.Floor(100*body.Hunger)}/150 required.";
                if(body is {Bleeding:>0}) return "Stop the bleeding before practising.";
                if(body is {Prone:true}) return "Stand up before practising.";
                if(InEncounter(id)) return "Finish your bout before practising.";
                return "Stand free and still inside your hall or training yard.";
            }
            StopPractice(w,id);
            if(!WorkOrder.Begin(w,id,DrillRow)) return "Unable to begin practice.";
            instruction.Add(id,forms);
            ShowWork(w,id,"School forms",0);
            return "Practise for half an hour. Stay in the hall or courtyard.";
        }
        return "Unknown training choice.";
    }
}
