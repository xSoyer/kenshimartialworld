using System;
using System.Linq;
using Meitou.Simulation;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Population;

namespace FourGates;

sealed partial class Path {
    internal const int RoadStory=63,RoadService=64,RoadRoute=65,RoadReport=66;
    static string Account(CharacterCold c) => c.IsPlayer ? "" : c.RecordId switch {
        "murim-road-lot" => "Nine Seals sells one recovered book here. Noon to sundown. The price falls hourly. After three, sect buyers can claim it on merit.",
        "murim-road-fence" => "Black Ledger trades after dark. The doctor who sold this book took the long road out of town.",
        "murim-road-bookseller" => "I bring field manuals along the old bridge road. My escort swears by the splints.",
        "murim-road-pilgrim" => "Nine Oars took me as a child. Look for our marks at the smugglers' bar. I still practise against the current.",
        "murim-road-carver" => "My grandmother taught the Grey Horn stance with a broken shield. Her daughters left the leather at New Kralia.",
        "murim-road-lin" => "At Heng we cut the traces to free the oxen. Qiao left my brother under that cart.",
        "murim-road-qiao" => "The Lin cut our traces at Heng. We carried their brother to the well. Ask who took the water.",
        "murim-road-lin-student" => "My aunt still sets a bowl for the carter. She turns it over when a Qiao walks in.",
        "murim-road-qiao-student" => "We haul water to Heng each year. The Lin pour it into the sand.",
        "murim-road-physician" => "I can settle internal injuries and draw out poison. A shattered Dantian is beyond my hands.",
        "murim-road-escort" => "Keep the courier in sight. If you lose each other, turn back before the trail goes cold.",
        "murim-road-elder" => "My teacher had no hall. We sat on a mat at the ferry and watched how the oarsmen turned their wrists.",
        "murim-road-beggar" => "Read the old stones while you can. The wind wears away a little more each year.",
        "murim-road-assassin" => "I only take names from houses already at war with yours. Choose your enemies carefully.",
        "murim-road-rogue" => "They threw me out with half a manual. Keep the scraps you find. A copyist can make them useful.",
        "murim-road-hunter" => "A scout who knows the roads earns more than a dead bounty hunter. I pay for intelligence.",
        _ => ""
    };
    static int RoadJob(CharacterCold c) => c.RecordId switch {
        "murim-road-escort"=>1, "murim-road-hunter" or "murim-road-rogue"=>2,
        "murim-road-assassin"=>3, _=>0
    };
    const int FirstSale=78,LastSale=93;
    static (string record,int price,int page) Offer(string role,double now) {
        int hour=(int)Math.Floor(now%24);
        return role switch {
            "murim-road-lot" when hour>=12 && hour<18=>("murim-folio-coin-3",18000-2000*(hour-12),FirstSale+hour-12),
            "murim-road-fence" when hour>=19 || hour<5=>("murim-folio-worm-2",4800,84),
            "murim-road-bookseller"=>("murim-folio-splint-1",1200,85),
            _=>("",0,0)
        };
    }
    static bool Backed(Disciple d,double now,int price)=>d.Standing>0 && d.CensureUntil<=now && d.Deeds>=price/500;
    static (string record,int price,int page) NightLot(int page)=>page switch {
        86=>("murim-remedy-poison",850,86),
        87=>("murim-folio-coin-3",12500,87),
        _=>("",0,0)
    };
    // Dutch auction. Disciple bids are paid by surrendering real merit.
    // Only examine the local crowd while the auctioneer is loaded.
    internal void CallLot(World w,PopulationData map,CharacterId seller,CharacterCold c) {
        if(c.RecordId!="murim-road-lot" || c.Departed || c.IsPlayer || !Fit(w,seller) || c.InCombat ||
            c.IsImprisoned || InEncounter(seller) || w.Characters.Previous[seller.Slot].Dormant) return;
        var bid=Offer(c.RecordId,w.GameHours);
        if(bid.page<81 || c.Inventory?.All().FirstOrDefault(x=>x.Record==bid.record && x.Quantity==1) is not {} item) return;
        var point=At(w,seller);
        CharacterId winner=CharacterId.None;
        ulong tie=ulong.MaxValue;
        int high=0;
        foreach(var (other,r) in residents) {
            if(other==seller || r.Reserved || r.Active!=TaskType.None || r.Key.IsNone ||
               !Backed(r.D,w.GameHours,bid.price) || !IdleAt(w,other,point,100) ||
               w.Characters.Previous[other.Slot].Dormant || !Fit(w,other) || InEncounter(other)) continue;
            var buyer=w.Characters.Cold(other.Slot)!;
            if(!OffDuty(buyer) || buyer.LastingId!=r.Key || buyer.Inventory is not {} pack || buyer.Departed || buyer.IsImprisoned ||
               buyer.InCombat || buyer.SlaveState==1 || !InSpeakingRange(w,other,seller) ||
               map.Relations.IsHostile(c.Faction,buyer.Faction) || map.Relations.IsHostile(buyer.Faction,c.Faction) ||
               pack.All().Any(x=>x.Record==bid.record) || !pack.HasRoomFor(item)) continue;
            // Keep at least half the bidder's merit for advancement.
            int limit=Math.Min(r.D.Deeds/2,16+2*r.D.Rank+Math.Min(4,r.D.Fame/10));
            if(limit<bid.price/500 || limit<high || limit==high && r.Key.Value>=tie) continue;
            winner=other; high=limit; tie=r.Key.Value;
        }
        if(winner.IsNone || !c.Inventory.Remove(item)) return;
        if(!w.Characters.Cold(winner.Slot)!.Inventory!.Add(item)) { c.Inventory.Add(item); return; }
        residents[winner].D.SpendMerit(bid.price/500);
        w.Announce($"Nine Seals sold {item.Name} to {w.Characters.NameOf(winner)} for {bid.price/500} merit.");
    }
    int PhysicianFee(World w,CharacterId id,Disciple d)=>d.Notoriety>=40?450:
        RegionalPlace(w,id) is >=1 and <=3?150:d.Fame>=40?225:300;
    void RoadOptions(World w,PopulationData map,CharacterId id,Disciple d,CharacterCold c,Action<int,string> add) {
        if(Account(c)=="") return;
        add(RoadStory,c.RecordId=="murim-road-physician"?"Check my pulse.":"What brought you here?");
        if(c.RecordId=="murim-road-physician") add(RoadService,$"Treat internal injury and poison ({PhysicianFee(w,id,d)} cats).");
        var offer=Offer(c.RecordId,w.GameHours);
        if(offer.price>0 && c.Inventory?.All().FirstOrDefault(i=>i.Record==offer.record && i.Quantity==1) is {} item)
        {
            add(offer.page,$"Buy {item.Name} / {offer.price} cats");
            if(offer.page<=83 && Backed(d,w.GameHours,offer.price)) add(offer.page+10,$"Claim {item.Name} / {offer.price/500} merit.");
        }
        if(offer.page==84) foreach(int page in new[]{86,87}) {
            var extra=NightLot(page);
            if(c.Inventory?.All().FirstOrDefault(i=>i.Record==extra.record && i.Quantity==1) is {} lot)
                add(page,$"Buy {lot.Name} / {extra.price} cats");
        }
        int job=RoadJob(c);
        if(job==0) return;
        int city=DistrictAt(map,At(w,id));
        if(city<0) return;
        if(d.AssignmentKind!=0) {
            if(d.AssignmentKind==job && d.Delivered) add(RoadReport,"Report completed work.");
            return;
        }
        if(d.NextWork>w.GameHours) return;
        int route=Route(map,city,d.Focus,false);
        if(route<0) return;
        string label=job==1?"Escort a courier to ":job==2?"Gather intelligence in ":"Take a contract against ";
        add(RoadService,label+CityOf(route)+".");
        if(Route(map,city,route,true)!=route) add(RoadRoute,"Show me another route.");
    }
    string RoadTalk(World w,PopulationData map,CharacterId id,Disciple d,CharacterCold c,Intent cmd) {
        string line=Account(c);
        if(line=="") return "That traveller has moved on.";
        if(cmd.Page is >=FirstSale and <=LastSale) {
            var offer=Offer(c.RecordId,w.GameHours);
            if(offer.page==84 && cmd.Page is 86 or 87) offer=NightLot(cmd.Page);
            bool sponsored=cmd.Page>=88;
            if(offer.page!=(sponsored?cmd.Page-10:cmd.Page) || c.Inventory?.All().FirstOrDefault(i=>i.Record==offer.record && i.Quantity==1) is not {} item)
                return "That offer is no longer available.";
            var buyer=w.Characters.Cold(id.Slot)!;
            if(sponsored && !Backed(d,w.GameHours,offer.price)) return "The sect will not back that bid.";
            if(w.Players.Of(buyer.Faction) is not {} wallet || (!sponsored && wallet.Money<offer.price)) return $"You need {offer.price} cats.";
            if(buyer.Inventory is not {} bag || !bag.HasRoomFor(item)) return "Make room for the manual.";
            if(!c.Inventory.Remove(item)) return "Already sold.";
            if(!bag.Add(item)) { c.Inventory.Add(item); return "Make room for the manual."; }
            if(sponsored) {
                d.SpendMerit(offer.price/500);
                return $"Claimed {item.Name} for {offer.price/500} merit.";
            }
            wallet.Money-=offer.price;
            return $"Bought {item.Name} for {offer.price} cats.";
        }
        bool sick=d.PoisonEnd>w.GameHours;
        if(cmd.Page==RoadStory) {
            if(c.RecordId=="murim-road-beggar" && NearbyRoadHint(w,id) is {Length:>0} clue) return clue;
            if(c.RecordId=="murim-road-physician")
                return $"Internal injury {d.Injury}. Poison {(sick?"present":"absent")}. Dantian damage {d.DantianDamage}/3. "+line;
            int standing=RegionalPlace(w,id);
            if(d.Notoriety>=40) return "Keep your hands where I can see them. "+line;
            if(standing>0) return $"Number {standing} on the local roll! "+line;
            return d.Fame>=40?$"I've heard of you, {d.Epithet}. "+line:line;
        }
        if(c.RecordId=="murim-road-physician" && cmd.Page==RoadService) {
            if(!sick && d.Injury<=0) return "Your pulse is steady. Keep your money.";
            int fee=PhysicianFee(w,id,d);
            if(w.Players.Of(w.Characters.Cold(id.Slot)!.Faction) is not {} payer || payer.Money<fee)
                return $"Treatment costs {fee} cats.";
            payer.Money-=fee;
            if(sick) ClearPoison(id,d);
            d.Injury=Math.Max(0,d.Injury-4);
            return $"Treated for {fee} cats. Internal injury {d.Injury}. No poison remains.";
        }
        int kind=RoadJob(c),city=DistrictAt(map,At(w,id));
        if(kind==0 || city<0 || DistrictAt(map,At(w,cmd.Speaker))!=city) return "Ask at a sect capital.";
        if(cmd.Page==RoadReport) return d.AssignmentKind==kind?FrontierAction(w,id,d,3):"That is someone else's commission.";
        if(d.AssignmentKind!=0 || d.NextWork>w.GameHours || cmd.Destination!=d.Focus) return "Check your current work first.";
        int route=Route(map,city,d.Focus,false);
        if(route<0) return "No routes today.";
        if(cmd.Page==RoadRoute) route=Route(map,city,route,true);
        d.Focus=route; d.ConfirmWar=0;
        return cmd.Page==RoadRoute?"Next route / "+CityOf(route):FrontierAction(w,id,d,kind-1);
    }
}
