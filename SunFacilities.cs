using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Meitou.Data;
using Meitou.Data.World;

namespace FourGates;

static class SunFacilities {
    // Keep anchors tied to the exact native interior, never the building model alone.
    // A relaid or purchased house with another layout gets no chapter equipment.
    internal static IEnumerable<LayoutItem> Furnish(IEnumerable<LayoutItem> items,GameDatabase db,string chapter) {
        var layout=items.ToList();
        string? anchor=chapter switch {
            "murim-sun-quarters"=>"8328-Newwworld-INGAME",
            "murim-sun-inner"=>"154810-base-INGAME",
            "murim-sun-core" or "murim-sun-elders" or "murim-sun-leader"=>"150582-base-INGAME",
            "murim-sun-library"=>"137686-base-INGAME",
            "murim-sun-training"=>"136782-base-INGAME",
            "murim-sun-medicine"=>"51117-Dialogue-INGAME",
            "murim-sun-workshop"=>"145200-base-INGAME",
            "murim-sun-northwatch" or "murim-sun-southwatch"=>"137594-base-INGAME",
            _=>null
        };
        if(anchor==null || layout.FirstOrDefault(p=>p.InstanceId==anchor) is not {} origin) return layout;
        // Barracks preserve all native beds. Remove the cells so they are never
        // classified as detention buildings or used by the police for prisoners.
        if(chapter=="murim-sun-quarters") {
            // Earlier campaigns have stable item indices in this room. Replace
            // cage slots in place and append all new furniture after existing IDs.
            for(int i=0;i<layout.Count;i++)
                if(layout[i].Building.StringId=="1783-gamedata.base")
                    layout[i]=layout[i] with {Building=db.Find("5357-furniture_otto.mod")!};
        } else layout.RemoveAll(p=>p.Building.StringId is "1783-gamedata.base" or "18913-small_changes_otto.mod");
        void Add(string label,string record,float x,float z,float yaw=0) {
            if(db.Find(record) is {} b)
                layout.Add(new LayoutItem(chapter+"-"+label,b,new Vector3(x,origin.Position.Y,z),
                    Quaternion.CreateFromAxisAngle(Vector3.UnitY,yaw*MathF.PI/180)));
        }
        void Clear(params string[] keys)=>layout.RemoveAll(p=>keys.Contains(p.InstanceId.Split('-')[0]));
        switch(chapter) {
            case "murim-sun-quarters":
                Add("mat-1",Workshop.Cushion,24,64);
                Add("mat-2",Workshop.Cushion,49,60);
                Add("mat-3",Workshop.Cushion,20,92);
                Add("mat-4",Workshop.Cushion,46,89);
                break;
            case "murim-sun-inner":
                Add("seat-1","murim-platform",-59,-39);
                Add("seat-2","murim-platform",-37,-22);
                break;
            case "murim-sun-core":
            case "murim-sun-leader":
            case "murim-sun-elders":
                string seat=chapter=="murim-sun-elders"?Workshop.ElderSeat:
                    chapter=="murim-sun-leader"?Workshop.LeaderSeat:"murim-refined-platform";
                Add("dais-1",seat,-67,-61);
                if(seat!=Workshop.LeaderSeat) Add("dais-2",seat,-67,-97);
                break;
            case "murim-sun-library":
                Add("writing","murim-hall-scribe",-45,5,90);
                Add("archive","murim-archive",20,-67,180);
                Add("desk","murim-study-desk",22,-34,-90);
                break;
            case "murim-sun-training":
                Clear("136782","136784","136788");
                Add("target-1","898-gamedata.base",118,-58);
                Add("target-2","898-gamedata.base",129,-32);
                Add("target-3","1893-gamedata.base",140,-6);
                Add("target-4","1896-gamedata.base",163,-60);
                Add("platform-1","murim-platform",14,65);
                Add("platform-2","murim-platform",-18,59);
                Add("platform-3","murim-platform",14,38);
                Add("platform-4","murim-platform",-18,32);
                break;
            case "murim-sun-medicine":
                // The old research corner becomes the pharmacy. Keep the beds
                // and the central lane from street to the upstairs terrace clear.
                Clear("51111","51117","51133","51135","51137","51151","51213","51215","51217");
                Add("bath","murim-bath",46,-43,-90);
                Add("nursery","murim-hall-nursery",-56,48,90);
                Add("alchemy","murim-hall-alchemy",-56,7,90);
                Add("furnace","murim-hall-furnace",-56,-35,90);
                break;
            case "murim-sun-workshop":
                Clear("145200","145226","145231","145234","145244","145247","145255","145267","145321");
                Add("tailor","murim-hall-tailor",-55,46,90);
                Add("smith","2033-gamedata.base",-40,6,90);
                Add("leather","2262-gamedata.base",-46,-39,90);
                break;
        }
        return layout;
    }
}
