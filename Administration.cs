using System;
using System.Collections.Generic;
using Meitou.Simulation;

namespace FourGates;

sealed record SectCommand(string Label, Move Action, int Page, string Hint, bool On, bool Confirm);
sealed record SectSheet(string[] Lines, SectCommand[] Commands,ulong HeirKey);

sealed partial class Path {
    SectSheet SectRecord(World w,CharacterId id,Disciple d) {
        ulong heirKey=0;
        string[] lines=[
            d.Standing>0?d.Sect+" / "+d.Office+" / "+d.MeritSummary:"Wanderer",
            MealStatus(w,id,d),
            d.LastDiscipline==""?"No disciplinary record.":d.LastDiscipline,
            d.Standing==0?d.ApplicantSect==""?"Speak to a registrar at a Sect Hall.":d.ExamDetails(HouseholdName(d)):
                d.Standing==4?OfficeText(w,d,out heirKey):d.Job,
            d.Standing==0?"":d.Standing==4?(d.Closed?"Admissions closed":"Accepting disciples"):d.Standing==3 && !d.HomeSchool?CareerStatus(w,d):Promotion(w,d),
            d.Standing is >=1 and <=3?d.Field.Kind==0?"Field mission / Ask an officer for work.":FieldStatus(d)+" / "+d.Field.Merit+" merit":"",
            d.Standing is >=1 and <=3?d.Goal==0 && d.NextDuty>w.GameHours?
                $"Next commission in {Math.Ceiling(d.NextDuty-w.GameHours)} hours":d.Service:d.Standing==4?"Choose School policy to manage the sect.":"Choose Directory to locate a hall."
        ];
        return new(lines,SectCommands(d,Places(w) is {} map && Campaign(map)),heirKey);
    }
    internal static SectCommand[] SectCommands(Disciple row,bool chapters=true) {
        bool registrar=chapters && !row.HomeSchool && !Disciple.IsHome(row.ApplicantSect);
        var actions=new List<SectCommand>();
        void Add(string caption,Move command,string hint,int page=0,bool on=false,bool confirm=false)=>
            actions.Add(new(caption,command,page,hint,on,confirm));
        Add("Chapter",Move.Directory,"Locate your chapter or the nearest school.");
        if(row.HomeSchool && row.Standing==4) {
            Add("Admissions",Move.Living,"Toggle open admissions.",on:!row.Closed);
            if(!row.Closed) Add("Invite",Move.Living,"Invite an eligible practitioner within 100 units.",1);
            Add("Register hall",Move.Headquarters,"Register a nearby indoor training dummy.");
            Add("Envoy",Move.Living,"Make a diplomatic visit beside a friendly officer.",4);
            Add("Dye robes",Move.SetColours,"Copy the applied faction primary and secondary colours to school robes with rank trim.",1);
            Add("Retire",Move.Retire,"Transfer leadership to the designated heir.",confirm:true);
        } else if(row.Standing>0) {
            if(!registrar) Add("Commission",Move.Commission,"Request or report border work to an officer.");
            if(!row.HomeSchool) {
                Add("Collect kit",Move.Collect,"Collect your seal, robes, trousers and outstanding manuals.");
                Add("Sect Library",Move.Read,"Browse sect teachings and spend merit on manuals.",11);
                Add("Replace kit",Move.Replace,"Replace missing trousers first, otherwise robes. Costs 5 merit per piece.");
            }
        } else {
            Add("Join squad sect",Move.Home,"Join your squad's school near the leader.");
            if(!registrar && row.ApplicantSect!="") Add("Withdraw",Move.WithdrawExam,"Withdraw the current application.",confirm:true);
        }

        if(!registrar && (row.ApplicantSect!="" || row.Standing>0)) Add("Drill",Move.Living,"Train with an examiner or instructor.",2);
        if(row.Standing>0) {
            if(!registrar && row.Standing<3) Add("Promotion",Move.Mission,"Ask your registrar for a promotion mission or report your progress.");
            if(row.HomeSchool) {
                Add("Wear robes",Move.WearRobes,"Equip school robes and matching trousers.");
                if(row.Standing is 2 or 3) {
                    Add("Instructor",Move.Appoint,"Toggle instruction beside your leader.",on:row.Instructor);
                    Add("Heir",Move.Heir,"Designate or remove the successor beside your leader.",on:row.Heir);
                }
            } else {
                Add("Find dummy",Move.Locate,"Locate the nearest eligible training dummy.");
                Add("Dummy job",Move.HallJob,"Toggle training at a nearby dummy.",on:row.Drill!="");
            }
        }
        if(row.Standing is >=1 and <=3) Add("Leave sect",Move.Leave,"Resign from this character's sect.",confirm:true);
        // Local navigation, never a network command.
        if(row.Standing==4) Add("School policy",Move.Read,"Admissions, training and treasury.",23);
        if(actions.Count<10) Add(row.Standing>0?"Roster":"Directory",Move.Read,"Open the sect records.",row.Standing>0?21:8);
        return actions.ToArray();
    }
}
