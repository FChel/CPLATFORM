using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;

// One roll-forward for the draft face, financial position, validation and annual approval.
public static class NORMEquity
{
    public static readonly Dictionary<string,string> Accounts = new Dictionary<string,string> {
        {"EQU_CON_AOB_OPB","Contributed equity opening"},
        {"EQU_RET_AOB_OPB","Retained earnings opening"},
        {"EQU_RES_AOB_OPB","Earliest opening reserve"},
        {"EQU_RES","Reserve balance (movement needs classification)"},
        {"EQU_RES_OCI","Revaluation reserve balance (change to OCI)"},
        {"EQU_CON_TWO_CAP","Capital contributions"},{"EQU_CON_DIST","Distributions to owners"},
        {"EQU_CON_RESTRUCT","Restructures"},{"EQU_RET_OCI","Other comprehensive income in retained earnings"},
        {"EQU_CON_TRANSFER","Transfer to or from contributed equity"},
        {"EQU_RET_TRANSFER","Transfer to or from retained earnings"},
        {"EQU_RES_TRANSFER","Transfer to or from reserves"},
        {"EQU_CON_OTHER","Other contributed equity movement"},
        {"EQU_RET_OTHER","Other retained earnings movement"},{"EQU_RES_OTHER","Other reserve movement"}
    };
    public static readonly Dictionary<string,string> Movements = new Dictionary<string,string> {
        {"EQU_CON_ADJ","Opening adjustment to contributed equity"},
        {"EQU_RET_ADJ","Opening adjustment to retained earnings"},
        {"EQU_RES_ADJ","Opening adjustment to reserves"},
        {"EQU_RES_MVT","Asset revaluation to comprehensive income"},
        {"EQU_RES_CLEAR","Reclassify unassigned reserve change"},
        {"EQU_CON_ALIGN","Reconcile TB to carried contributed equity (source only)"},
        {"EQU_RET_ALIGN","Reconcile TB to carried retained earnings (source only)"}
    };
    static NORMEquity()
    {
        foreach(var item in Accounts.Where(x=>IsActivity(x.Key))) Movements.Add(item.Key,item.Value);
    }
    static bool IsActivity(string code)
    {
        return !code.EndsWith("_OPB") && code!="EQU_RES" && code!="EQU_RES_OCI";
    }
    public static bool CanRound(string code,bool prior)
    {
        return code!=null && ((Movements.ContainsKey(code) && !code.EndsWith("_ALIGN") && !code.EndsWith("_TRANSFER") && code!="EQU_RES_CLEAR") ||
            (prior && Accounts.ContainsKey(code) && code.EndsWith("_OPB")));
    }

    public sealed class Value
    {
        public decimal? Amount, Reported;
        // Signed offsets from the working amount, in A$000. Exact sources have zero offsets.
        public decimal Low, High;
        public bool Limited { get { return Low!=High; } }
        public bool CanBeZero { get { return Amount.HasValue && Amount+Low<=0 && Amount+High>=0; } }
        public void PublishedPrecision(int published)
        {
            // Nearest thousand, midpoint away from zero. Exclude the open endpoint to the cent.
            decimal centre=published-Amount.Value;
            Low=centre-0.5m+(published<=0 ? 0.00001m : 0m);
            High=centre+0.5m-(published>=0 ? 0.00001m : 0m);
        }
        public List<Dictionary<string,object>> Sources=new List<Dictionary<string,object>>();
        public Value(decimal? amount) { Amount=amount; Reported=Round(amount); }
        static decimal? Round(decimal? n) { return n.HasValue ? (decimal?)Math.Round(n.Value,MidpointRounding.AwayFromZero) : null; }
        public void Post(decimal aud,Dictionary<string,object> source)
        {
            Amount-=aud/1000m;
            Reported=Round(Amount);
            source["sourceAmount"]=aud;
            source["amount"]=-aud/1000m;
            Sources.Add(source);
        }
        public static Value operator +(Value a,Value b)
        {
            return new Value(a.Amount+b.Amount) { Low=a.Low+b.Low, High=a.High+b.High, Reported=a.Reported+b.Reported, Sources=a.Sources.Concat(b.Sources).ToList() };
        }
        public static Value operator -(Value a,Value b)
        {
            var negative=new Value(-b.Amount){Low=-b.High,High=-b.Low,Reported=-b.Reported};
            foreach(var row in b.Sources)
            {
                var copy=new Dictionary<string,object>(row);
                copy["amount"]=-Convert.ToDecimal(row["amount"]);
                negative.Sources.Add(copy);
            }
            return a+negative;
        }
    }

    public sealed class Period
    {
        public int Run,Year,Release,Import;
        public Dictionary<string,Value> Lines=new Dictionary<string,Value>();
        public Dictionary<string,int> Manual=new Dictionary<string,int>();
        public List<string> Issues=new List<string>();
        public List<string> Notes=new List<string>();
        public Dictionary<string,int> Adoption;
        public Dictionary<string,decimal> OpeningBridge=new Dictionary<string,decimal>();
        public List<decimal> ReviewAmounts=new List<decimal>();
        public bool Reviewable(decimal limit)
        {
            return Difference.HasValue && DisplayDifference==0 && !Balanced &&
                Issues.Count==ReviewAmounts.Count && Math.Abs(Difference.Value)<limit &&
                ReviewAmounts.All(x=>Math.Abs(x)<limit);
        }
        public Value Assets;
        public decimal? Difference { get { return Assets.Amount-Lines["EQU_TOT"].Amount; } }
        public decimal? DisplayDifference { get { return Assets.Reported-Lines["EQU_TOT"].Reported; } }
        public bool Limited { get { return Lines["EQU_TOT"].Limited; } }
        bool WithinSource { get {
            var total=Lines["EQU_TOT"];
            if(!Limited) return Difference.HasValue && Math.Abs(Difference.Value)<=0.001m;
            return Difference.HasValue && Difference>=total.Low && Difference<=total.High;
        }}
        string Assessment { get {
            if(!Limited) return WithinSource ? " (within $1 tolerance)" : " (unresolved)";
            var total=Lines["EQU_TOT"];
            return " (full precision unavailable. Adopted A$000 balances allow "+Money(total.Low)+" to "+Money(total.High)+
                (WithinSource ? " · consistent with source rounding)" : " · source rounding alone cannot explain this difference)");
        }}
        public string Accounting { get {
            return "FY"+Year+" accounting "+(Difference.HasValue ? "net assets less closing equity "+Money(Difference.Value)+
                Assessment : "incomplete")+
                (Issues.Count==0?"":". "+String.Join(". ",Issues));
        }}
        public string Presentation { get {
            return "FY"+Year+" presentation "+(DisplayDifference==0 ? "reconciled · " : "")+(DisplayDifference.HasValue ? "net assets less closing equity "+DisplayDifference.Value.ToString("+#,0;-#,0;0")+" A$000" : "incomplete");
        }}
        public bool Balanced { get { return Issues.Count==0 && WithinSource; } }
        public IEnumerable<string> Blockers()
        {
            if(!Balanced) yield return Accounting;
            if(DisplayDifference!=0) yield return Presentation;
        }
    }
    static string Money(decimal n) { return (n*1000m).ToString("+0.00;-0.00;0.00",CultureInfo.InvariantCulture)+" AUD"; }

    public static Period[] Calculate(int run,int comparative)
    {
        // Rolled sets retain the approved comparative's own opening chain.
        var prior=ReadComparative(comparative,new HashSet<int>());
        var current=Read(run,prior);
        return new[]{current,prior};
    }
    static Period ReadComparative(int run,HashSet<int> visited)
    {
        if(!visited.Add(run)) throw new InvalidOperationException("Circular annual comparative link.");
        int prior=Convert.ToInt32(NORMHelper.Scalar("SELECT PriorRunId FROM dbo.tblNORM_AnnualApproval WHERE CalculationRunId=@id",NORMHelper.P("@id",run)));
        return Read(run,prior>0 ? ReadComparative(prior,visited) : null);
    }
    // The TB remainder is a working estimate, not evidence of the exact published close.
    static void LoadOpening(Period p)
    {
        var rows=NORMHelper.Query("SELECT v.ReferenceId,v.SourceLocation,v.Actor,a.LineCode,a.Amount FROM dbo.tblNORM_ReferenceVersion v "+
            "JOIN dbo.tblNORM_ReferenceAmount a ON a.ReferenceId=v.ReferenceId WHERE v.ReferenceId=(SELECT MAX(ReferenceId) FROM dbo.tblNORM_ReferenceVersion "+
            "WHERE ConfigurationReleaseId=@r AND FinancialYear=@y AND VersionLabel LIKE 'Equity close %')",
            NORMHelper.P("@r",p.Release),NORMHelper.P("@y",p.Year-1));
        if(rows.Rows.Count==0) return;
        p.Adoption=rows.AsEnumerable().ToDictionary(r=>NORMHelper.Str(r,"LineCode"),r=>NORMHelper.Int(r,"Amount"));
        var row=rows.Rows[0];
        p.Notes.Add("FY"+(p.Year-1)+" published close #"+row["ReferenceId"]+" · "+row["SourceLocation"]+" · "+row["Actor"]);
    }

    static Value Opening(Period p,string key,Value tb)
    {
        if(p.Adoption==null) return tb;
        int published;
        string label=Accounts[key+"_AOB_OPB"];
        if(!p.Adoption.TryGetValue(key,out published))
        {
            p.Issues.Add("Missing published "+label);
            return new Value(null);
        }
        decimal change=published-(tb.Reported??0);
        p.Notes.Add(label+" "+published+" A$000 · "+(tb.Amount.HasValue ?
            "adopted less rounded TB "+Money(change) : "no independent opening TB"));
        if(tb.Amount.HasValue) p.OpeningBridge[key]=change;
        var bridge=new Value(change);
        bridge.Sources.Add(new Dictionary<string,object>{
            {"year",p.Year-1},{"gl",key+" published close"},{"text",p.Notes[0]},{"statementLine",label},{"amount",change},{"sourceAmount",-1000m*change}});
        var estimate=tb.Amount.HasValue ? tb+bridge : bridge;
        estimate.PublishedPrecision(published);
        return estimate;
    }

    static Period Read(int run,Period previous)
    {
        var p=new Period{Run=run};
        var v=p.Lines;
        var context=NORMHelper.Query("SELECT r.ConfigurationReleaseId,r.ImportId,i.FinancialYear FROM dbo.tblNORM_CalculationRun r JOIN dbo.tblNORM_Import i ON i.ImportId=r.ImportId WHERE r.CalculationRunId=@run",NORMHelper.P("@run",run));
        if(context.Rows.Count==1)
        {
            var r=context.Rows[0];
            p.Release=NORMHelper.Int(r,"ConfigurationReleaseId");
            p.Import=NORMHelper.Int(r,"ImportId");
            p.Year=NORMHelper.Int(r,"FinancialYear");
        }
        else p.Issues.Add("Missing retained calculation");
        if(previous==null) LoadOpening(p);
        var results=NORMHelper.Query("SELECT LineCode,ComputedAmount,ReportedAmount FROM dbo.tblNORM_LineResult WHERE CalculationRunId=@run AND IsDeactivated=0 AND LineCode IN ('Operating result','Net assets')",NORMHelper.P("@run",run));
        Func<string,Value> result=code=>{
            var r=results.AsEnumerable().FirstOrDefault(x=>NORMHelper.Str(x,"LineCode")==code);
            if(r==null || r.IsNull("ComputedAmount") || r.IsNull("ReportedAmount")) {p.Issues.Add("Missing "+code);return new Value(null);}
            return new Value(NORMHelper.Dec(r,"ComputedAmount")){Reported=NORMHelper.Dec(r,"ReportedAmount")};
        };
        p.Assets=result("Net assets");
        v["EQU_RET_TCI_DEF"]=result("Operating result");
        int opening=0;
        if(previous==null)
            opening=Convert.ToInt32(NORMHelper.Scalar("SELECT ISNULL(MAX(b.ImportId),0) FROM dbo.tblNORM_Lineage l JOIN dbo.tblNORM_LineResult r ON r.LineResultId=l.LineResultId JOIN dbo.tblNORM_TrialBalanceRow b ON b.TbRowId=l.TbRowId JOIN dbo.tblNORM_Import i ON i.ImportId=b.ImportId WHERE l.CalculationRunId=@r AND r.LineCode='CF_CSH_OPEN' AND i.FinancialYear=@y",NORMHelper.P("@r",run),NORMHelper.P("@y",p.Year-1)));
        var rules=NORMHelper.Query("SELECT q.GlCode,q.Component,q.Mandatory,b.ImportId,b.GlText,b.SourceRowNo,b.AccumBalance,m.StatementLine FROM dbo.tblNORM_EquityAccount q "+
            "LEFT JOIN dbo.tblNORM_TrialBalanceRow b ON b.GlAccount=q.GlCode AND b.ImportId IN (@a,@b) AND b.IsDeactivated=0 "+
            "LEFT JOIN dbo.tblNORM_AccountMap m ON m.ConfigurationReleaseId=q.ConfigurationReleaseId AND m.GlCode=q.GlCode AND m.IsDeactivated=0 "+
            "WHERE q.ConfigurationReleaseId=@r ORDER BY q.GlCode,b.SourceRowNo",NORMHelper.P("@a",p.Import),NORMHelper.P("@b",opening),NORMHelper.P("@r",p.Release)).AsEnumerable().ToList();
        foreach(var gl in rules.Where(r=>!String.IsNullOrWhiteSpace(NORMHelper.Str(r,"StatementLine"))).Select(r=>r["GlCode"]).Distinct())
            p.Issues.Add("Conflicting financial and equity mapping "+gl);
        Func<string,int,bool,Value> balance=(code,id,required)=>{
            var group=rules.Where(r=>NORMHelper.Str(r,"Component")==code).ToList();
            if(group.Count==0 && !required) return new Value(0);
            var value=new Value(0);
            foreach(var row in group.Where(r=>!r.IsNull("ImportId") && NORMHelper.Int(r,"ImportId")==id && !r.IsNull("AccumBalance")))
                value.Post(NORMHelper.Dec(row,"AccumBalance"),new Dictionary<string,object>{
                    {"gl",row["GlCode"]},{"text",row["GlText"]},{"year",id==p.Import?p.Year:p.Year-1},{"importId",id},
                    {"row",row["SourceRowNo"]},{"statementLine",Accounts[code]}});
            var missing=group.Where(r=>Convert.ToBoolean(r["Mandatory"]) && !value.Sources.Any(x=>Equals(x["gl"],r["GlCode"]))).Select(r=>r["GlCode"].ToString()).Distinct().ToArray();
            if((value.Sources.Count==0 && required) || missing.Length>0)
            {
                p.Issues.Add(("Missing "+Accounts[code]+" "+String.Join(", ",missing)).Trim());
                return new Value(null);
            }
            return value;
        };
        Func<string,bool> mapped=code=>rules.Any(r=>NORMHelper.Str(r,"Component")==code);
        foreach(string code in Movements.Keys) v[code]=Accounts.ContainsKey(code)?balance(code,p.Import,false):new Value(0);
        // A configured optional movement may have no row in one period. balance() checks mandatory rows.
        if(!new[]{"EQU_CON_TWO_CAP","EQU_CON_DIST","EQU_CON_RESTRUCT"}.Any(mapped))
        {
            p.Issues.Add("Missing owner transaction mapping");
            v["EQU_CON_TWO_CAP"]=new Value(null);
        }
        foreach(var component in new[]{"EQU_CON","EQU_RET"})
        {
            string code=component+"_AOB_OPB";
            var tb=balance(code,p.Import,previous==null && p.Adoption==null);
            if(p.Adoption!=null && tb.Sources.Count==0) tb=new Value(null);
            v[code]=previous==null?Opening(p,component,tb):previous.Lines[component];
            if(previous!=null && tb.Sources.Count>0) v[component+"_TB"]=tb;
            if(previous!=null && !v[code].Amount.HasValue) p.Issues.Add("Incomplete prior close for "+Accounts[code]);
        }
        bool classified=mapped("EQU_RES_OCI");
        bool reserve=mapped("EQU_RES") || classified;
        Func<int,Value> reserveBalance=id=>balance("EQU_RES",id,mapped("EQU_RES"))+balance("EQU_RES_OCI",id,classified);
        var closing=reserve?reserveBalance(p.Import):new Value(null);
        if(!reserve) p.Issues.Add("Missing reserve balance mapping");
        var start=previous!=null?previous.Lines["EQU_RES"]:
            mapped("EQU_RES_AOB_OPB")?balance("EQU_RES_AOB_OPB",p.Import,true):
            opening>0 && reserve?reserveBalance(opening):new Value(null);
        start=Opening(p,"EQU_RES",start);
        if(!start.Amount.HasValue) p.Issues.Add("Missing opening reserve. Map the earliest opening or retain the preceding TB");
        v["EQU_RES_AOB_OPB"]=start;
        var delta=closing-start;
        bool revaluation=classified && !mapped("EQU_RES") && delta.Amount.HasValue && !(delta.Limited && delta.CanBeZero);
        if(revaluation) v["EQU_RES_MVT"]=delta;
        var journals=NORMHelper.Query("SELECT j.JournalId,j.Description,l.GlCode,l.SignedAud,l.EquityMovement FROM dbo.tblNORM_AccountingJournal j JOIN dbo.tblNORM_AccountingJournalLine l ON j.JournalId=l.JournalId "+
            "WHERE j.ConfigurationReleaseId=@r AND j.FinancialYear=@y AND j.IsDeactivated=0 ORDER BY j.JournalId,l.Sequence",NORMHelper.P("@r",p.Release),NORMHelper.P("@y",p.Year));
        foreach(var journal in journals.AsEnumerable().GroupBy(r=>r["JournalId"]))
        {
            if(journal.Count()<2 || journal.Sum(r=>NORMHelper.Dec(r,"SignedAud"))!=0) p.Issues.Add("Unbalanced journal "+journal.Key);
            foreach(var row in journal.Where(r=>!r.IsNull("EquityMovement")))
            {
                string code=NORMHelper.Str(row,"EquityMovement");
                if(!Movements.ContainsKey(code) || !rules.Any(r=>Equals(r["GlCode"],row["GlCode"]) &&
                    code.StartsWith(NORMHelper.Str(r,"Component").Substring(0,7)+"_",StringComparison.Ordinal)))
                {p.Issues.Add("Check equity journal "+journal.Key);continue;}
                v[code].Post(NORMHelper.Dec(row,"SignedAud"),new Dictionary<string,object>{
                    {"gl",row["GlCode"]},{"year",p.Year},{"journal",journal.Key},{"journalDescription",row["Description"]},
                    {"statementLine",Movements[code]},{"text",Movements[code]}});
            }
        }
        foreach(DataRow row in NORMHelper.Query("SELECT s.LineCode,a.AmountThousands FROM dbo.tblNORM_PresentationAdjustment a JOIN dbo.tblNORM_StatementLine s ON s.StatementLineId=a.StatementLineId WHERE s.StatementCode='SOCE' AND s.LineType='equity-detail' AND a.ConfigurationReleaseId=@r AND a.FinancialYear=@y",NORMHelper.P("@r",p.Release),NORMHelper.P("@y",p.Year)).Rows)
        {
            string code=NORMHelper.Str(row,"LineCode");
            int n=NORMHelper.Int(row,"AmountThousands");
            p.Manual[code]=n;
            if((p.Adoption!=null && code.EndsWith("_OPB")) || !CanRound(code,previous==null) || Math.Abs(n)>1 || v[code].Sources.Count==0) p.Issues.Add("Review unsupported rounding "+code);
            else v[code].Reported+=n;
        }
        foreach(string component in new[]{"EQU_CON","EQU_RET"})
        {
            string align=component+"_ALIGN";
            if(v.ContainsKey(component+"_TB"))
            {
                var gap=v[component+"_TB"]+v[align]-v[component+"_AOB_OPB"];
                if(gap.Amount.HasValue && Math.Abs(gap.Amount.Value)>0.001m)
                {
                    string detail=(component=="EQU_CON"?"Contributed equity":"Retained earnings")+" TB opening less carried close "+Money(gap.Amount.Value);
                    if(gap.Limited && gap.CanBeZero) p.Notes.Add(detail+" · consistent with adopted A$000 precision");
                    else
                    {
                        // Separate the documented, balanced change of opening classification
                        // from the remaining difference. Keep both original GL gaps visible.
                        decimal bridge=0;
                        if(previous!=null && previous.OpeningBridge.ContainsKey("EQU_CON") && previous.OpeningBridge.ContainsKey("EQU_RET") &&
                            previous.OpeningBridge["EQU_CON"]+previous.OpeningBridge["EQU_RET"]==0 &&
                            v.ContainsKey("EQU_CON_TB") && v.ContainsKey("EQU_RET_TB"))
                            bridge=previous.OpeningBridge[component];
                        p.Issues.Add(detail+(bridge==0?"":" · after adopted reclassification "+Money(gap.Amount.Value+bridge)));
                        p.ReviewAmounts.Add(gap.Amount.Value+bridge);
                    }
                }
                if(v[align].Sources.Count>0) p.Notes.Add(Movements[align]+" "+Money(v[align].Amount.Value));
            }
            else if(v[align].Sources.Count>0) p.Issues.Add("No current opening source for "+align);
        }
        foreach(string c in new[]{"EQU_CON","EQU_RET","EQU_RES"})
        {
            v[c+"_AOB"]=v[c+"_AOB_OPB"]+v[c+"_ADJ"];
            v[c+"_NET"]=v[c+"_TRANSFER"]+v[c+"_OTHER"];
        }
        v["EQU_CON_TWO"]=v["EQU_CON_TWO_CAP"]+v["EQU_CON_DIST"]+v["EQU_CON_RESTRUCT"];
        v["EQU_CON"]=v["EQU_CON_AOB"]+v["EQU_CON_TWO"]+v["EQU_CON_NET"];
        v["EQU_RET_TCI"]=v["EQU_RET_TCI_DEF"]+v["EQU_RET_OCI"];
        v["EQU_RET"]=v["EQU_RET_AOB"]+v["EQU_RET_TCI"]+v["EQU_RET_NET"];
        // The reserve balance already includes the imported change. Add only separately posted movements.
        var residual=(revaluation?new Value(0):delta)+v["EQU_RES_CLEAR"];
        if(residual.Amount.HasValue && residual.Amount!=0)
        {
            if(residual.Limited && residual.CanBeZero)
            {
                v["EQU_RES_PRECISION"]=residual;
                p.Notes.Add("Reserve difference "+Money(residual.Amount.Value)+" fits the rounded historical opening. No movement established or classification required.");
            }
            else
            {
                v["EQU_RES_UNCLASSIFIED"]=residual;
                p.Issues.Add("Unclassified reserve change "+Money(residual.Amount.Value)+" excluded from OCI pending classification");
            }
        }
        if(!delta.Amount.HasValue && v["EQU_RES_CLEAR"].Sources.Count>0)
            p.Issues.Add("Missing reserve change to reclassify");
        var baseReserve=revaluation ? v["EQU_RES_AOB"] : closing+v["EQU_RES_ADJ"];
        v["EQU_RES"]=baseReserve+v["EQU_RES_MVT"]+v["EQU_RES_NET"]+v["EQU_RES_CLEAR"];
        // In a revaluation the same opening is added and subtracted. The closing TB
        // establishes the reserve directly, so its opening uncertainty cancels.
        if(revaluation) v["EQU_RES"].Low=v["EQU_RES"].High=0;
        if(!delta.Amount.HasValue) v["EQU_RES_MVT"]=new Value(null);
        v["EQU_TOT_ADJ_OPB"]=v["EQU_CON_AOB_OPB"]+v["EQU_RET_AOB_OPB"]+start;
        v["EQU_TOT_ADJ"]=v["EQU_CON_AOB"]+v["EQU_RET_AOB"]+v["EQU_RES_AOB"];
        v["EQU_TOT_TCL_DFP"]=v["EQU_RET_TCI_DEF"];
        v["EQU_TOT_TCL_COI"]=v["EQU_RES_MVT"]+v["EQU_RET_OCI"];
        v["EQU_TOT_TCL"]=v["EQU_TOT_TCL_DFP"]+v["EQU_TOT_TCL_COI"];
        v["EQU_TOT_TWO_RES"]=v["EQU_CON_RESTRUCT"];
        v["EQU_TOT_TWO"]=v["EQU_CON_TWO"];
        v["EQU_TOT_TRANSFER"]=v["EQU_CON_TRANSFER"]+v["EQU_RET_TRANSFER"]+v["EQU_RES_TRANSFER"];
        if(v["EQU_TOT_TRANSFER"].Amount!=0 || v["EQU_TOT_TRANSFER"].Reported!=0) p.Issues.Add("Transfers between components must net to zero");
        v["EQU_TOT_OTHER"]=v["EQU_CON_OTHER"]+v["EQU_RET_OTHER"]+v["EQU_RES_OTHER"];
        v["EQU_TOT"]=v["EQU_CON"]+v["EQU_RET"]+v["EQU_RES"];
        if(previous!=null && previous.Limited && p.Limited && previous.Difference.HasValue && p.Difference.HasValue)
        {
            // Both periods carry the same contributed and retained opening. No new rounding allowance arises.
            decimal drift=p.Difference.Value-previous.Difference.Value;
            if(Math.Abs(drift)>0.001m)
            {
                p.Issues.Add("Change in net assets less change in equity "+Money(drift)+" · independent of historical opening precision");
                p.ReviewAmounts.Add(drift);
            }
        }
        return p;
    }
}
