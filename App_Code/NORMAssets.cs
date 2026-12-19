using System;
using System.Data;
using System.Linq;
using System.Collections.Generic;
using System.Data.OleDb;
using System.Web.Script.Serialization;
using CPlatform.NORM;

// Annual register supplements. Calculated amounts always come from the selected run.
public static class NORMAssets
{
    public class Input {
        public int version;
        public bool adopted,comparativeNotRequired;
        public string limitation;
        public string source;
        public Dictionary<string,int[]> entries;
    }
    public class Period {
        public int year,version;
        public bool adopted;
        public string limitation;
        public string source;
        public Dictionary<string,int[]> entries;
        public Dictionary<string,int?[]> rows=new Dictionary<string,int?[]>();
        public int? payments,difference;
        public List<string> issues=new List<string>();
    }
    public const string Fields="gross wip accumulated purchases construction acquisition transfers disposal impairmentSplit depreciationSplit revaluation restructure other noncash timing";
    const string Latest="SELECT TOP 1 AuditEventId,DetailText FROM dbo.tblNORM_AuditEvent WHERE EntityType='AssetSchedule' AND EntityId=@id AND EventCode=@code ORDER BY AuditEventId DESC";
    static OleDbParameter[] Key(int release,int year){
        return new[]{NORMHelper.P("@id",release.ToString()),NORMHelper.P("@code","PPE_"+year)};
    }
    public static void Save(OleDbConnection c,OleDbTransaction t,int release,int year,bool prior,string json){
        var js=new JavaScriptSerializer();
        var a=js.Deserialize<Input>(json);
        if(a==null || String.IsNullOrWhiteSpace(a.source) || a.source.Trim().Length<5 || a.entries==null)
            throw new NORMMappingManagement.DraftAccountingException("Identify the asset register and explain allocations and cash differences.");
        if(a.adopted){
            NORMReconciliationReference.RequireReferenceAccess(c,t,release);
            if(!prior || !a.comparativeNotRequired || String.IsNullOrWhiteSpace(a.limitation) || a.limitation.Trim().Length<12)
                throw new NORMMappingManagement.DraftAccountingException("Confirm that comparative movements are not required and explain the supporting basis and historical limitation.");
        }
        var keys=a.adopted?new[]{"closegross","closewip","closeaccumulated"}:Fields.Split(' ').Skip(prior?0:3).ToArray();
        if(a.entries.Count!=keys.Length || keys.Any(k=>!a.entries.ContainsKey(k)||a.entries[k]==null||a.entries[k].Length!=3||a.entries[k].Any(x=>Math.Abs((long)x)>10000000)))
            throw new NORMMappingManagement.DraftAccountingException("Enter each movement in whole thousands, including confirmed zeros.");
        var old=NORMHelper.Query(c,t,Latest,Key(release,year));
        if(a.version!=(old.Rows.Count==0?0:NORMHelper.Int(old.Rows[0],"AuditEventId")))
            throw new NORMMappingManagement.DraftAccountingException("The register changed. Refresh and check the saved figures.");
        string text=js.Serialize(a);
        if(text.Length>2000) throw new NORMMappingManagement.DraftAccountingException("Shorten the register reference.");
        NORMHelper.Exec(c,t,"INSERT dbo.tblNORM_AuditEvent(EntityId,EventCode,EntityType,DetailText,PerformedBy) VALUES(@id,@code,'AssetSchedule',@detail,@user)",
            Key(release,year).Concat(new[]{NORMHelper.P("@detail",text),NORMHelper.P("@user",NORMHelper.CurrentUserId())}).ToArray());
    }
    internal static void AdoptClosing(Period p,string[] classes){
        var r=p.rows;
        foreach(string k in new[]{"closegross","closewip","closeaccumulated"}){
            r["mapped"+k]=r[k];
            r[k]=p.entries[k].Select(x=>(int?)x).ToArray();
        }
        r["closing"]=Enumerable.Range(0,3).Select(i=>r["closegross"][i]+r["closewip"][i]+r["closeaccumulated"][i]).ToArray();
        for(int i=0;i<3;i++){
            if(!r["face"][i].HasValue || r["closing"][i]!=r["face"][i])p.issues.Add(classes[i]+" adopted net does not agree to financial position");
            foreach(string k in new[]{"closegross","closewip","closeaccumulated"})
                if(r["mapped"+k][i].HasValue && r["mapped"+k][i]!=r[k][i])p.issues.Add(classes[i]+" adopted component differs from the asset note");
        }
    }
    public static Period[] Load(int release,int year,int run,int prior){
        var results=NORMHelper.Query("SELECT CalculationRunId,LineCode,ReportedAmount FROM dbo.tblNORM_LineResult WHERE CalculationRunId IN (@r,@p) AND IsDeactivated=0 AND ReportedAmount IS NOT NULL",
            NORMHelper.P("@r",run),NORMHelper.P("@p",prior)).AsEnumerable().ToLookup(r=>NORMHelper.Int(r,"CalculationRunId"));
        var periods=new List<Period>();
        foreach(int id in new[]{prior,run}){
            bool previous=periods.Count==0;
            var p=new Period{year=year-(previous?1:0)};
            var saved=NORMHelper.Query(Latest,Key(release,p.year));
            if(saved.Rows.Count>0){
                var a=new JavaScriptSerializer().Deserialize<Input>(NORMHelper.Str(saved.Rows[0],"DetailText"));
                p.version=NORMHelper.Int(saved.Rows[0],"AuditEventId");
                p.adopted=previous && a.adopted && a.comparativeNotRequired;
                p.limitation=a.limitation;
                p.source=a.source;
                p.entries=a.entries;
            } else p.issues.Add("Confirm movements and register source");
            var r=p.rows;
            foreach(string k in Fields.Split(' ')){
                if(!previous && new[]{"gross","wip","accumulated"}.Contains(k)) r[k]=periods[0].rows["close"+k];
                else r[k]=p.entries==null||p.adopted?new int?[3]:p.entries[k].Select(x=>(int?)x).ToArray();
            }
            Func<string,int?> line=k=>results[id].Where(x=>NORMHelper.Str(x,"LineCode")==k).Select(x=>(int?)NORMHelper.Int(x,"ReportedAmount")).FirstOrDefault();
            var classes=new[]{"LND","BLD","PPE"};
            r["closegross"]=classes.Select(x=>line(x+"_GBV")).ToArray();
            r["closewip"]=classes.Select(x=>line(x+"_WIP")).ToArray();
            r["closeaccumulated"]=classes.Select(x=>line(x+"_DAA")).ToArray();
            r["face"]=new[]{line("BS_ASS_NFA_LND"),line("BS_ASS_NFA_BLD"),line("Property plant and equipment")};
            r["charge"]=new[]{-line("DAA_OLB_LND")-line("DAA_RLB_LND"),-line("DAA_OLB_BLD")-line("DAA_RLB_BLD"),-line("DAA_PPE")-line("DAA_SOF")};
            r["loss"]=new int?[]{0,0,-line("IFA_IFA")};
            if(p.adopted){
                AdoptClosing(p,classes);
                periods.Insert(0,p);
                continue;
            }
            Func<string,int?[]> sum=keys=>Enumerable.Range(0,3).Select(i=>keys.Split(' ').Aggregate((int?)0,(s,k)=>s+r[k][i])).ToArray();
            r["opening"]=sum("gross wip accumulated");
            r["depreciation"]=sum("charge depreciationSplit");
            r["impairment"]=sum("loss impairmentSplit");
            r["movement"]=sum("purchases construction acquisition transfers disposal impairment depreciation revaluation restructure other");
            r["closing"]=sum("closegross closewip closeaccumulated");
            r["expected"]=sum("opening movement");
            r["cash"]=sum("purchases construction acquisition noncash timing");
            p.payments=-line("CF_INV_USE_PPE");
            if(previous && NORMReconciliationReference.Adoption(release,id).Rows.Count>0){
                int?[] reference;
                p.payments=NORMReconciliationReference.Load(release).TryGetValue("CF_INV_USE_PPE",out reference)?reference[1]:null;
            }
            if(r.Values.Any(row=>row.Any(x=>!x.HasValue))||!p.payments.HasValue) p.issues.Add("Missing calculation or register amount");
            for(int i=0;i<3;i++){
                if(r["closing"][i]!=r["face"][i]) p.issues.Add(classes[i]+" closing components differ from financial position");
                if(r["closing"][i].HasValue && r["expected"][i].HasValue && r["closing"][i]!=r["expected"][i]) p.issues.Add(classes[i]+" opening plus movements differs from closing by "+(r["expected"][i]-r["closing"][i]));
            }
            if(r["cash"].All(x=>x.HasValue)) p.difference=r["cash"].Sum()-p.payments;
            if(p.difference.HasValue && p.difference!=0) p.issues.Add("Purchases less cash payments "+p.difference);
            periods.Insert(0,p);
        }
        return periods.ToArray();
    }
}
