namespace FourGates;

// Local axes of the two 250 x 400 plates. The origin is at the top centre.
// These are stylised game routes. The anchor is part of the path and doubles as the hit target.
sealed record Meridian(bool Back,int X,int Y,string Region,string Course,string Path)
{
    // In opening order. Every entry also raises capacity and purity.
    internal static readonly string[] Benefits={
        "Rested meditation +1 qi", "Block speed +1% per 2 levels", "Impaired meditation +1 purity",
        "Medicines +1, +1 more every 4 levels", "Breakthrough risk -2 points", "Attack speed +1% per 2 levels",
        "Hare Escape / +1s per 4 levels", "+2 Qi every third half-hour", "Block speed +3%",
        "+1 purity per 2h of meditation", "Unlocks Wolf Pursuit", "Heal 1 extra injury per 30 min",
        "Techniques cost 1 less qi", "Rested meditation +2 qi", "Reinforcement +2 points",
        "Reduce melee damage 3%", "Footwork lasts 1s longer", "Attack speed +3%",
        "Breakthrough risk -3 points", "Technique recovery 1s faster"
    };
    internal static readonly Meridian[] All={
        new(false,-26,92,"Upper chest","Chest to the thumb","-10,115 -26,92 -48,90 -59,120 -70,149 -80,170 -92,196 -103,209"),
        new(false,-84,181,"Outer forearm","Index finger to the face","-108,225 -96,203 -84,181 -76,153 -62,123 -54,88 -26,76 -11,52"),
        new(false,-37,277,"Front of the leg","Cheek to the second toe","-10,46 -16,67 -18,103 -20,149 -24,195 -31,240 -37,277 -41,307 -39,362 -51,383"),
        new(false,23,233,"Inner thigh","Big toe to the ribs","32,382 33,353 28,304 30,272 23,233 17,199 12,168 18,137 32,117"),
        new(false,24,118,"Chest and inner arm","Heart to the little finger","5,106 24,118 45,111 60,146 78,177 87,203 89,225"),
        new(true,-51,100,"Rear shoulder","Little finger to the ear","-90,224 -91,200 -70,156 -51,100 -26,102 -23,83 -13,51"),
        new(true,16,135,"Along the spine","Crown to the outer foot","7,26 15,62 16,100 16,135 15,179 24,210 31,251 37,284 40,346 52,383"),
        new(false,12,170,"Lower abdomen","Inner ankle to the chest","43,378 32,355 27,325 28,280 15,241 9,207 12,170 10,127 9,85"),
        new(false,95,209,"Inner wrist","Chest to the middle finger","17,107 48,103 67,149 82,171 95,209 101,232"),
        new(true,77,165,"Back of the arm","Ring finger to the temple","100,225 95,202 77,165 62,123 50,93 26,74 13,39"),
        new(true,-37,166,"Flank and hip","Temple to the outer leg","-12,37 -18,68 -38,104 -28,138 -37,166 -42,213 -46,257 -50,307 -45,364 -53,382"),
        new(false,-17,138,"Rib cage","Big toe to the ribs","-33,381 -32,345 -25,299 -24,241 -12,200 -17,138 -34,117"),
        new(true,0,41,"Crown and spine","Sacrum to the crown","0,188 0,142 0,88 0,41 0,22"),
        new(false,0,71,"Front midline","Pelvis to the chin","0,204 0,156 0,110 0,71 0,57"),
        new(false,-4,201,"Abdominal centre","Pelvis to the chest","-4,201 -7,173 -6,143 -11,107 -20,88"),
        new(true,0,180,"Waist","Encircles the waist","-34,168 -22,176 0,180 22,176 34,168"),
        new(false,31,344,"Inner ankle","Heel along the inner leg","42,378 31,344 28,310 28,267 16,221 9,174 9,107 8,43"),
        new(true,-49,316,"Outer calf","Heel along the outer leg","-44,374 -49,316 -44,273 -43,223 -37,182 -29,139 -43,99 -15,49"),
        new(false,41,265,"Leg and torso","Inner leg to the throat","34,361 34,310 41,265 25,210 17,172 25,117 7,66"),
        new(true,41,87,"Shoulder and nape","Outer leg to the head","46,354 48,306 44,258 38,209 31,161 34,123 41,87 18,68 12,31")
    };
}
