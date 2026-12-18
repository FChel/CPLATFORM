using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

// Only the existing annual draft checks may be qualified. Raw results never change.
public sealed class NORMReconciliationDecision
{
    public string Code, Key, Summary, Actor, Evidence;
    public int Year, Run;
    public bool Accepted { get { return !String.IsNullOrEmpty(Actor); } }

    public static List<NORMReconciliationDecision> Load(int run,int release,NORMEquity.Period[] periods)
    {
        var result=new List<NORMReconciliationDecision>();
        if(periods.Length!=2 || periods.Any(p=>p.Run<=0)) return result;
        var scope=NORMHelper.Query("SELECT r.CalculationRunId FROM dbo.tblNORM_AnnualSet s JOIN dbo.tblNORM_CalculationRun r ON r.ConfigurationReleaseId=s.ConfigurationReleaseId "+
            "WHERE s.ConfigurationReleaseId=@r AND r.CalculationRunId IN (@a,@b) AND r.StatusCode='Complete' AND r.IsDeactivated=0",
            NORMHelper.P("@r",release),NORMHelper.P("@a",run),NORMHelper.P("@b",periods[1].Run));
        if(!scope.AsEnumerable().Any(r=>NORMHelper.Int(r,"CalculationRunId")==run)) return result;
        var profile=NORMReportingFramework.LoadProfile(release);
        decimal limit=new decimal?[]{1m,profile.OverallMateriality,profile.PerformanceMateriality,profile.ClearlyTrivialThreshold}
            .Where(x=>x.HasValue).Min().Value;
        var refs=NORMReconciliationReference.Load(release);
        var version=NORMHelper.Scalar("SELECT MAX(ReferenceId) FROM dbo.tblNORM_ReferenceVersion WHERE ConfigurationReleaseId=@r",NORMHelper.P("@r",release));
        for(int i=0;i<2;i++)
        {
            var p=periods[i];
            if(!scope.AsEnumerable().Any(r=>NORMHelper.Int(r,"CalculationRunId")==p.Run)) continue;
            if(p.Reviewable(limit) && refs.ContainsKey("EQU_TOT") && refs["EQU_TOT"][i]==p.Lines["EQU_TOT"].Reported)
                result.Add(new NORMReconciliationDecision{Year=p.Year,Run=p.Run,Code="NET_ASSETS_EQUAL_EQUITY_"+p.Year,Summary=p.Accounting});
            if(!refs.ContainsKey("CF_CSH_NET") || !refs["CF_CSH_NET"][i].HasValue) continue;
            var checks=NORMHelper.Query("SELECT CheckCode,ResultCode,DetailText,ActualValue,ExpectedValue FROM dbo.tblNORM_ValidationResult WHERE CalculationRunId=@id AND CheckCode LIKE 'CASH_FLOW_%'",
                NORMHelper.P("@id",p.Run)).AsEnumerable().ToList();
            if(!checks.Any(r=>NORMHelper.Str(r,"CheckCode")=="CASH_FLOW_SOURCE" && NORMHelper.Str(r,"ResultCode")=="Pass")) continue;
            var failed=checks.Where(r=>NORMHelper.Str(r,"ResultCode")!="Pass").ToList();
            if(failed.Count!=1) continue;
            var row=failed[0];
            if(NORMHelper.Str(row,"CheckCode")!=NORMStatementEngine.CashFlowReconciliationCheckCode || NORMHelper.Str(row,"ResultCode")!="Fail" ||
                row.IsNull("ActualValue") || row.IsNull("ExpectedValue") || NORMHelper.Dec(row,"ActualValue")!=refs["CF_CSH_NET"][i] ||
                NORMHelper.Dec(row,"ActualValue")!=NORMHelper.Dec(row,"ExpectedValue")) continue;
            // LineResult is rounded to whole dollars. The engine retains cents in this check.
            var match=Regex.Match(NORMHelper.Str(row,"DetailText"),@"Exact difference in AUD: (-?\d+\.\d{2})\.$");
            decimal aud;
            if(!match.Success || !Decimal.TryParse(match.Groups[1].Value,NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out aud) ||
                aud==0 || Math.Abs(aud)>=limit*1000m) continue;
            result.Add(new NORMReconciliationDecision{Year=p.Year,Run=p.Run,Code=NORMStatementEngine.CashFlowReconciliationCheckCode,
                Summary="FY"+p.Year+" cash activity less movement "+match.Groups[1].Value+" AUD"});
        }
        if(result.Count==0) return result;
        var history=NORMHelper.Query("SELECT PerformedBy,DetailText FROM dbo.tblNORM_AuditEvent WHERE EntityType='CalculationRun' AND EntityId=@id AND EventCode='IMMATERIAL_DIFFERENCE' ORDER BY AuditEventId DESC",
            NORMHelper.P("@id",run.ToString(CultureInfo.InvariantCulture)));
        foreach(var d in result)
        {
            d.Key=NORMCrypto.Sha256(String.Join("|",release,run,periods[1].Run,version,limit,d.Code,d.Year,d.Summary));
            var record=history.AsEnumerable().FirstOrDefault(r=>NORMHelper.Str(r,"DetailText").StartsWith(d.Key+" ",StringComparison.Ordinal));
            if(record==null) continue;
            d.Actor=NORMHelper.Str(record,"PerformedBy");
            d.Evidence="Acknowledged by "+d.Actor+" · "+NORMHelper.Str(record,"DetailText").Substring(d.Key.Length+1);
        }
        return result;
    }
}
