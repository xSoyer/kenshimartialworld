using System;
using System.IO;
using System.Numerics;
using System.Text;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Network;

namespace FourGates;

// Meitou stamps Seat from the connection. Never derive it from a character or payload.
internal static class NetworkCommands {
    internal const string Key="intent.v1";
    internal static void Register(ModContext c)=>c.RegisterCommand<Intent>(Key,new Codec(),Allows);

    internal static bool Controls(World w,int seatId,CharacterId id) {
        if(w.Players.Seat(seatId) is not {} seat || !w.Characters.IsAlive(id) ||
           w.Characters.Cold(id.Slot) is not { IsPlayer:true,Departed:false } actor ||
           w.Squads.IsIndependent(actor.SquadId)) return false;
        // Keep the engine's solo selection semantics, including worlds with no faction index yet.
        if(seatId==0 && w.Players.Seats.Count==1 && w.Players.Factions.Count==1) return true;
        return seat.Faction.Exists && seat.Faction.Index==actor.Faction &&
            (seat.Id==0 || seat.Faction.Roles.MayControl(actor.SquadId,seat.MemberKey));
    }

    // Checked on receipt and again at execution, since ownership and squads can change.
    internal static bool Allows(World w,Intent cmd) {
        if(!Controls(w,cmd.Seat,cmd.Who)) return false;
        if(cmd.Seat==0 && w.Players.Seats.Count==1 && w.Players.Factions.Count==1) return true;
        if(!Valid(cmd)) return false;
        if(cmd.Action==Move.Bout && cmd.Page==4) return true; // A fighter can withdraw without controlling or targeting the opponent.
        if(cmd.Action is Move.Speak or Move.Bout or Move.Social) {
            if(cmd.Speaker==cmd.Who || !w.Characters.IsAlive(cmd.Speaker) ||
               w.Characters.Cold(cmd.Speaker.Slot) is not {Departed:false} other) return false;
            if(cmd.Action==Move.Social) return other.IsPlayer && cmd.Page is >=0 and <=6 && (cmd.Page is not (4 or 5) || cmd.Destination>0);
            if(cmd.Action==Move.Bout && other.IsPlayer && !w.Squads.IsIndependent(other.SquadId))
                return Controls(w,cmd.Seat,cmd.Speaker);
        }
        return true;
    }

    static bool Valid(Intent cmd) {
        if(cmd.Action==Move.HallBatch && (string.IsNullOrEmpty(cmd.Bench) ||
           cmd.Page is >16 and <100 or >102 || cmd.Trim is 0 or >Meitou.Simulation.Production.ProductionSystem.MaxCraftQueue ||
           cmd.Page is 100 or 101 && (uint)cmd.Destination>=Meitou.Simulation.Production.ProductionSystem.MaxCraftQueue ||
           cmd.Page==101 && (uint)cmd.Cloth>=Meitou.Simulation.Production.ProductionSystem.MaxCraftQueue ||
           cmd.Page==102 && cmd.Destination is not (0 or 1))) return false;
        if(cmd.Action==Move.Govern && (cmd.Page is <0 or >10 || (cmd.Page is 3 or 5 && !ulong.TryParse(cmd.ExamId,out _)))) return false;
        if(cmd.Action is Move.StudyPage or Move.CopyPage or Move.EquipSignature && cmd.Destination!=-1 &&
           (cmd.Design!=null || (uint)cmd.Destination>=Art.All.Length || cmd.Page is <1 or >4)) return false;
        if(cmd.Action==Move.Policy && (uint)cmd.Page>7) return false;
        if(cmd.Action==Move.Library && (cmd.Design!=null || (uint)cmd.Destination>=Art.All.Length || cmd.Page is <1 or >4 || cmd.MeritQuote is <1 or >1200)) return false;
        if(cmd.Action==Move.Tactics && (!Tactics.Valid(cmd.Page,cmd.Design) || (uint)cmd.Destination>=Tactics.Names.Length)) return false;
        if(cmd.Action==Move.Exercise && cmd.Page is <0 or >3) return false;
        if(!Enum.IsDefined(cmd.Action) || cmd.Action is Move.Release or Move.Toggle or Move.Strike or Move.Guard or
              Move.Draw or Move.Lower or Move.PracticeStrike or Move.Face or Move.Footwork ||
           !Enum.IsDefined(cmd.Side) || cmd.Who.IsNone || cmd.Page is <-65535 or >65535 ||
           cmd.Destination< -1 || cmd.Destination>65535 && !(cmd.Action==Move.Social && cmd.Page is 4 or 5) || cmd.Design is {Valid:false} ||
           cmd.Cloth is <-1 or >0xffffff || cmd.Trim is <-1 or >0xffffff ||
           (cmd.Action!=Move.HallBatch && (cmd.Action==Move.Birth)!=(cmd.Nature!=0))) return false;
        if(cmd.Field is {} v && (cmd.Action!=Move.Medicine || !float.IsFinite(v.LengthSquared()) ||
           v.LengthSquared()>1e14f)) return false;
        return true;
    }

    internal sealed class Codec : ICommandCodec<Intent> {
        static readonly Encoding Utf8=new UTF8Encoding(false,true);
        static void Put(BinaryWriter b,string? value,int max) {
            if(value==null) { b.Write((short)-1); return; }
            if(value.Length>max || Utf8.GetByteCount(value)>max) throw new InvalidDataException();
            var bytes=Utf8.GetBytes(value);
            b.Write((short)bytes.Length); b.Write(bytes);
        }
        static string? Get(BinaryReader b,int max) {
            int size=b.ReadInt16();
            if(size==-1) return null;
            if(size<0 || size>max) throw new InvalidDataException();
            var bytes=b.ReadBytes(size);
            if(bytes.Length!=size) throw new EndOfStreamException();
            var value=Utf8.GetString(bytes);
            if(Array.Exists(value.ToCharArray(),char.IsControl)) throw new InvalidDataException();
            return value;
        }
        public void Write(BinaryWriter b,Intent cmd) {
            b.Write(cmd.Who.Slot); b.Write(cmd.Who.Generation);
            b.Write((int)cmd.Action); b.Write((int)cmd.Side);
            b.Write(cmd.Page); b.Write(cmd.Destination);
            if(cmd.Action==Move.Library) b.Write(cmd.MeritQuote);
            b.Write(cmd.Speaker.Slot); b.Write(cmd.Speaker.Generation);
            b.Write(cmd.Nature); b.Write(cmd.Cloth); b.Write(cmd.Trim);
            Put(b,cmd.ExamId,256); Put(b,cmd.Bench,1024);
            b.Write(cmd.Field.HasValue);
            if(cmd.Field is {} v) { b.Write(v.X); b.Write(v.Y); b.Write(v.Z); }
            b.Write(cmd.Design!=null);
            if(cmd.Design is {} d) {
                Put(b,d.Name,96); b.Write(d.Focus); b.Write(d.Power); b.Write(d.Form);
            }
        }
        public Intent Read(BinaryReader b,long tick) {
            var who=new Meitou.Simulation.CharacterId(b.ReadInt32(),b.ReadInt32());
            var action=(Move)b.ReadInt32();
            var cmd=new Intent(who,action,(Gate)b.ReadInt32()) {
                Tick=tick,Page=b.ReadInt32(),Destination=b.ReadInt32(),MeritQuote=action==Move.Library?b.ReadInt32():0,
                Speaker=new(b.ReadInt32(),b.ReadInt32()),Nature=b.ReadUInt64(),Cloth=b.ReadInt32(),Trim=b.ReadInt32(),
                ExamId=Get(b,256),Bench=Get(b,1024),
                Field=b.ReadBoolean()?new Vector3(b.ReadSingle(),b.ReadSingle(),b.ReadSingle()):null,
                Design=b.ReadBoolean()?new Design(Get(b,96)??"",b.ReadInt32(),b.ReadInt32(),b.ReadInt32()):null
            };
            if(!Valid(cmd) || b.BaseStream.Position!=b.BaseStream.Length) throw new InvalidDataException("Invalid martial command");
            return cmd;
        }
    }
}
