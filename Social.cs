using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Meitou.Simulation;

namespace FourGates;

sealed partial class Path {
    // Players of one co-op faction share orders. Other clans must opt in per pair.
    static bool CrossClan(World w,CharacterId a,CharacterId b)=>Player(w,a) && Player(w,b) &&
        w.Characters.Cold(a.Slot)!.Faction!=w.Characters.Cold(b.Slot)!.Faction;
    static IEnumerable<CharacterId> SelectedFighters(World w)=>w.Players.Seats.Where(s=>!s.Away)
        .SelectMany(s=>s.Selection).Distinct();
    readonly record struct Invitation(CharacterId From,int Kind,int Token,long End,int Sender,int Receiver,int Seat);
    readonly Dictionary<CharacterId,Invitation> invitations=new();
    int serial;
    static readonly string[] requests=["light spar","hard spar","scored challenge","discipleship","","","tournament match"];
    // Pack the response token into the existing replicated menu verb. Stale clicks
    // must never silently accept a replacement, e.g. an invitation to a hard spar.
    internal static Intent SocialVerb(CharacterId actor,CharacterId other,int action,long tick)=>
        new(actor,Move.Social,0){Speaker=other,Page=action%10,Destination=action<20?-1:action/10,Tick=tick};
    void SocialMenu(World w,CharacterId id,CharacterId other,Disciple d,List<(int,string)> actions,bool worthy) {
        string Yield(int kind)=>d.BoutTip(kind,worthy,w.Characters.Cold(other.Slot)!.LastingId.Value,w.GameHours,CombatLevel(w.Characters.Cold(other.Slot),Trained(w,other))-CombatLevel(w.Characters.Cold(id.Slot),d));
        if(invitations.TryGetValue(id,out var offer) && offer.From==other && CurrentInvitation(w,id,offer)) {
            actions.Add((offer.Token*10+4,"Accept "+(offer.Kind==2?"challenge":requests[offer.Kind])+(offer.Kind<=2?" / "+Yield(offer.Kind):"")+(offer.Kind<2?$" / {SparCost(offer.Kind)} Qi each":"")));
            actions.Add((offer.Token*10+5,"Decline invitation"));
            return;
        }
        actions.Add((10,$"Light spar / {Yield(0)} / {LightCost} Qi"));
        actions.Add((11,$"Hard spar / {Yield(1)} / {HardCost} Qi"));
        actions.Add((12,"Challenge / "+Yield(2)));
        if(d.Teacher==0) actions.Add((13,"Request discipleship"));
        if(Ground!=null && Meet(w).open && Vector3.DistanceSquared(At(w,id),Ground.Centre)<=625)
            actions.Add((16,"Invite to tournament match"));
    }
    bool CurrentInvitation(World w,CharacterId target,Invitation offer)=>offer.End>w.Tick &&
        CrossClan(w,target,offer.From) && w.Characters.Cold(target.Slot)!.Faction==offer.Receiver &&
        w.Characters.Cold(offer.From.Slot)!.Faction==offer.Sender &&
        w.Players.Seat(offer.Seat) is {Away:false} && NetworkCommands.Controls(w,offer.Seat,offer.From) &&
        w.Players.Seats.Any(s=>!s.Away && s.Faction.Index==offer.Receiver);
    void InvitationTick(World w) {
        if(invitations.Count==0 || w.Tick%30!=0) return;
        foreach(var (id,p) in invitations) if(!CurrentInvitation(w,id,p)) invitations.Remove(id);
    }
    void InvitationHash(ref StateHasher h) {
        h.Add(serial); h.Add(invitations.Count);
        foreach(var (id,p) in invitations) {
            h.Add(id); h.Add(p.From); h.Add(p.Kind); h.Add(p.Token); h.Add(p.End); h.Add(p.Sender); h.Add(p.Receiver); h.Add(p.Seat);
        }
    }
    // Deliberately transient. No invitation resumes after a load.
    internal string Social(World w,CharacterId id,Disciple d,Intent cmd) {
        var peer=cmd.Speaker;
        if(!NetworkCommands.Controls(w,cmd.Seat,id) || cmd.Who!=id || cmd.Page is <0 or >6 || !CrossClan(w,id,peer)) return "Choose a nearby player from another clan.";
        var actor=w.Characters.Cold(id.Slot)!;
        var other=w.Characters.Cold(peer.Slot)!;
        bool responding=cmd.Page is 4 or 5;
        int kind=cmd.Page;
        if(responding) {
            if(!invitations.TryGetValue(id,out var p) || p.From!=peer || p.Token!=cmd.Destination || !CurrentInvitation(w,id,p))
                return "That invitation has expired.";
            invitations.Remove(id);
            if(cmd.Page==5) { w.Feedback(peer,actor.Name+" declined your invitation."); return "Invitation declined."; }
            kind=p.Kind;
        }
        if(!Fit(w,id) || !Fit(w,peer) || InEncounter(id) || InEncounter(peer) ||
           Vector3.DistanceSquared(At(w,id),At(w,peer))>(kind==6?BoutReach*BoutReach:InvitationRadius*InvitationRadius) || !w.Walkability.LineOfSight(At(w,id),At(w,peer)) ||
           Places(w) is not {} data || data.Relations.IsHostile(actor.Faction,other.Faction) ||
           data.Relations.IsHostile(other.Faction,actor.Faction)) return kind==6?"Meet inside the ring.":"Both fighters must be nearby, idle and in sight.";
        if(kind<2 && Trained(w,peer) is {} partner && SparBlocked(w,id,d,peer,partner,kind) is {} shortage) return shortage;
        if(!responding) {
            if(kind==3 && (d.Teacher!=0 || Coach(actor,d,other,Trained(w,peer)).Guidance==0)) return "Choose a teacher ahead in your style and release any current master.";
            if(invitations.ContainsKey(peer) || invitations.Values.Any(p=>p.From==id)) return "An invitation is still pending.";
            serial=serial>=200000000?2:Math.Max(2,serial+1);
            var offer=new Invitation(id,kind,serial,w.Tick+(long)Math.Ceiling(45/w.TickSeconds),actor.Faction,other.Faction,cmd.Seat);
            if(!CurrentInvitation(w,peer,offer)) return "That clan is offline.";
            invitations[peer]=offer;
            w.Feedback(peer,actor.Name+" requests "+requests[kind]+". Hold right-click on "+actor.Name+" to answer.");
            return "Invitation sent to "+other.Name+".";
        }
        if(Trained(w,peer) is not {} sender) return "The other fighter has left.";
        string result;
        if(kind==3) {
            result=Seek(w,peer,sender,false,[id.Slot],true,true);
            w.Feedback(peer,result);
            return sender.Teacher==actor.LastingId.Value && sender.Teacher!=0?other.Name+" became your disciple.":result;
        }
        Draw? bracket=null;
        if(kind==6) {
            if(!Meet(w).open || !TournamentSite(w,out var site) || Vector3.DistanceSquared(At(w,id),site)>625 ||
               Vector3.DistanceSquared(At(w,peer),site)>625 || CircuitRunning(w) ||
               (d.Event==Ground!.Meet?d.Round:0)!=(sender.Event==Ground.Meet?sender.Round:0))
                return "Enter the same open round in the ring.";
            bracket=SeedDraw(w,peer,Ground!,id);
            kind=3;
        }
        result=BeginMatch(w,peer,sender,kind,id,accepted:true);
        if(bracket!=null && match is {Kind:3} m && m.A==peer && m.B==id) Convene(w,bracket);
        w.Feedback(peer,result);
        return result;
    }
}
