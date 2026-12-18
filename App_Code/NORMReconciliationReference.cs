using System;
using System.Collections.Generic;
using System.Data;
using System.Data.OleDb;
using System.Linq;
using CPlatform.NORM;
using Error = CPlatform.NORM.NORMMappingManagement.DraftAccountingException;

public static class NORMReconciliationReference
{
    public static readonly string[] EquityCodes="EQU_CON_AOB_OPB EQU_CON_AOB EQU_CON_TWO_CAP EQU_CON_TWO EQU_CON EQU_RET_AOB_OPB EQU_RET_AOB EQU_RET_TCI_DEF EQU_RET_TCI EQU_RET EQU_RES_AOB_OPB EQU_RES_MVT EQU_RES EQU_TOT_ADJ_OPB EQU_TOT_TCL_DFP EQU_TOT_TCL_COI EQU_TOT_TCL EQU_TOT_TWO_RES EQU_TOT_TWO EQU_TOT EQU_CON_ADJ EQU_RET_ADJ EQU_RES_ADJ EQU_CON_DIST EQU_CON_RESTRUCT EQU_RET_OCI EQU_CON_OTHER EQU_RET_OTHER EQU_RES_OTHER EQU_CON_TRANSFER EQU_RET_TRANSFER EQU_RES_TRANSFER EQU_RES_AOB EQU_TOT_ADJ EQU_TOT_TRANSFER EQU_TOT_OTHER".Split(' ');
    public static void RequireOpen(OleDbConnection c, OleDbTransaction t, int release)
    {
        if (Convert.ToInt32(NORMHelper.Scalar(c,t,"SELECT COUNT(*) FROM dbo.tblNORM_AnnualApproval WITH(HOLDLOCK) WHERE ConfigurationReleaseId=@id",NORMHelper.P("@id",release))) != 0)
            throw new Error("This reporting set has already been approved.");
    }

    public static bool RetainedImport(string entity,int year,string stream,int sourceYear,int import)
    {
        if (import <= 0 || sourceYear < year-2 || sourceYear >= year) return false;
        return Convert.ToInt32(NORMHelper.Scalar("SELECT COUNT(*) FROM dbo.tblNORM_AnnualSet s JOIN dbo.tblNORM_ConfigurationRelease c ON c.ConfigurationReleaseId=s.ConfigurationReleaseId "+
            "JOIN dbo.tblNORM_AnnualApproval a ON a.ConfigurationReleaseId=s.PreviousReleaseId JOIN dbo.tblNORM_CalculationRun r ON r.CalculationRunId="+
            (sourceYear==year-1 ? "a.CalculationRunId" : "a.PriorRunId")+" JOIN dbo.tblNORM_Import i ON i.ImportId=r.ImportId "+
            "WHERE c.EntityCode=@e AND c.FinancialYear=@y AND s.ReportingStream=@s AND i.ImportId=@i AND i.FinancialYear=@p AND i.EntityCode=c.EntityCode AND c.IsDeactivated=0 AND i.IsDeactivated=0",
            NORMHelper.P("@e",entity),NORMHelper.P("@y",year),NORMHelper.P("@s",stream),NORMHelper.P("@i",import),NORMHelper.P("@p",sourceYear)))==1;
    }

    public static DataTable CashJournals(int release)
    {
        return NORMHelper.Query("SELECT JournalId,FinancialYear,Description,NonCash,Entries,Actor FROM dbo.tblNORM_DraftCash WHERE ConfigurationReleaseId=@r AND Active=1 ORDER BY JournalId",NORMHelper.P("@r",release));
    }

    public static DataTable Adoption(int release,int prior)
    {
        return NORMHelper.Query("SELECT TOP 1 a.ReferenceId,a.Actor,a.SourceLocation,a.RecordedUtc FROM dbo.tblNORM_CashAdoption a "+
            "JOIN dbo.tblNORM_ConfigurationRelease c ON c.ConfigurationReleaseId=a.ConfigurationReleaseId WHERE a.ConfigurationReleaseId=@r "+
            "AND a.ReferenceId=(SELECT MAX(v.ReferenceId) FROM dbo.tblNORM_ReferenceVersion v WHERE v.ConfigurationReleaseId=a.ConfigurationReleaseId AND v.FinancialYear=c.FinancialYear-1) "+
            "AND EXISTS(SELECT 1 FROM dbo.tblNORM_ValidationResult WHERE CalculationRunId=@p AND CheckCode='CASH_FLOW_SOURCE' AND ResultCode='Fail' AND DetailText LIKE 'No accepted %') "+
            "AND (SELECT TOP 1 Amount FROM dbo.tblNORM_ReferenceAmount x JOIN dbo.tblNORM_ReferenceVersion v ON v.ReferenceId=x.ReferenceId WHERE v.ConfigurationReleaseId=a.ConfigurationReleaseId AND v.FinancialYear=c.FinancialYear-1 AND x.LineCode='CF_CSH_CLOSE' ORDER BY v.ReferenceId DESC) "+
            "=(SELECT ReportedAmount FROM dbo.tblNORM_LineResult WHERE CalculationRunId=@id AND LineCode='CF_CSH_CLOSE' AND IsDeactivated=0) ORDER BY AdoptionId DESC",
            NORMHelper.P("@r",release),NORMHelper.P("@p",prior),NORMHelper.P("@id",prior));
    }

    public static void Adopt(OleDbConnection c,OleDbTransaction t,int release,int prior,int year,string source)
    {
        string actor=NORMHelper.CurrentUserId();
        if(String.IsNullOrWhiteSpace(source)||source.Trim().Length<5||source.Length>500 ||
            Convert.ToInt32(NORMHelper.Scalar(c,t,"SELECT COUNT(*) FROM dbo.tblNORM_AnnualSet s JOIN dbo.tblNORM_ValidationResult v ON v.CalculationRunId=@p "+
            "WHERE s.ConfigurationReleaseId=@r AND s.PreviousReleaseId IS NULL AND s.AllowExternal=1 AND s.BaselineOwner=@a AND v.CheckCode='CASH_FLOW_SOURCE' AND v.ResultCode='Fail' AND v.DetailText LIKE 'No accepted %'",
            NORMHelper.P("@p",prior),NORMHelper.P("@r",release),NORMHelper.P("@a",actor)))!=1)
            throw new Error("Only the named baseline Owner can confirm a published source when opening balances are missing.");
        var amounts=new Dictionary<string,decimal>();
        int version=0;
        foreach(DataRow row in NORMHelper.Query(c,t,"SELECT v.ReferenceId,x.LineCode,x.Amount FROM dbo.tblNORM_ReferenceVersion v WITH(HOLDLOCK) JOIN dbo.tblNORM_ReferenceAmount x ON x.ReferenceId=v.ReferenceId WHERE v.ConfigurationReleaseId=@r AND v.FinancialYear=@y ORDER BY v.ReferenceId",
            NORMHelper.P("@r",release),NORMHelper.P("@y",year)).Rows)
        {
            version=NORMHelper.Int(row,"ReferenceId");
            amounts[NORMHelper.Str(row,"LineCode")]=NORMHelper.Dec(row,"Amount");
        }
        var tree=NORMHelper.Query(c,t,"SELECT LineCode,ParentLineCode,LineType FROM dbo.tblNORM_StatementLine WHERE ConfigurationReleaseId=@r AND StatementCode='SCFREF' AND IsDeactivated=0 AND LineType IN ('cashflow-detail','cashflow-total')",NORMHelper.P("@r",release)).AsEnumerable().ToList();
        foreach(string key in tree.Select(r=>NORMHelper.Str(r,"LineCode")).Concat(new[]{"CF_CSH_NET","CF_CSH_OPEN","CF_CSH_CLOSE"}))
            if(!amounts.ContainsKey(key)) throw new Error("Supply the published comparative for "+key+".");
        Func<string,decimal> signed=k=>System.Text.RegularExpressions.Regex.IsMatch(k,"_USE(_|$)")?-amounts[k]:amounts[k];
        foreach(var total in tree.Where(r=>NORMHelper.Str(r,"LineType")=="cashflow-total"))
        {
            string key=NORMHelper.Str(total,"LineCode");
            if(signed(key)!=tree.Where(r=>NORMHelper.Str(r,"ParentLineCode")==key).Sum(r=>signed(NORMHelper.Str(r,"LineCode"))))
                throw new Error("Check published components of "+key+". Enter payments as positive magnitudes.");
        }
        object close=NORMHelper.Scalar(c,t,"SELECT ReportedAmount FROM dbo.tblNORM_LineResult WHERE CalculationRunId=@p AND LineCode='CF_CSH_CLOSE' AND IsDeactivated=0",NORMHelper.P("@p",prior));
        if(close==null || close==DBNull.Value || Convert.ToDecimal(close)!=amounts["CF_CSH_CLOSE"] ||
            amounts["CF_CSH_OPEN"]+amounts["CF_CSH_NET"]!=amounts["CF_CSH_CLOSE"] ||
            (amounts.ContainsKey("CF_CSH_CHANGE") && amounts["CF_CSH_CHANGE"]!=amounts["CF_CSH_NET"]))
            throw new Error("Check published opening, net movement and closing cash against the comparative trial balance.");
        NORMHelper.Exec(c,t,"INSERT dbo.tblNORM_CashAdoption(ConfigurationReleaseId,ReferenceId,SourceLocation,Actor) VALUES(@r,@v,@s,@a)",
            NORMHelper.P("@r",release),NORMHelper.P("@v",version),NORMHelper.P("@s",source),NORMHelper.P("@a",actor));
    }

    public static DataTable History(int release)
    {
        return NORMHelper.Query("SELECT v.ReferenceId,c.FinancialYear-v.FinancialYear AS PeriodIndex,v.FinancialYear,v.VersionLabel,v.SourceLocation,v.Actor,v.RecordedUtc,a.LineCode,a.Amount "+
            "FROM dbo.tblNORM_ReferenceVersion v JOIN dbo.tblNORM_ReferenceAmount a ON a.ReferenceId=v.ReferenceId JOIN dbo.tblNORM_ConfigurationRelease c ON c.ConfigurationReleaseId=v.ConfigurationReleaseId "+
            "WHERE v.ConfigurationReleaseId=@r AND v.FinancialYear BETWEEN c.FinancialYear-1 AND c.FinancialYear ORDER BY v.ReferenceId,a.LineCode",NORMHelper.P("@r",release));
    }

    public static Dictionary<string,int?[]> Load(int release)
    {
        var result = new Dictionary<string,int?[]>(StringComparer.OrdinalIgnoreCase);
        foreach(DataRow row in History(release).Rows)
        {
            string key=NORMHelper.Str(row,"LineCode");
            if(!result.ContainsKey(key)) result.Add(key,new int?[2]);
            result[key][NORMHelper.Int(row,"PeriodIndex")]=NORMHelper.Int(row,"Amount");
        }
        return result;
    }

    public static void RequireReferenceAccess(OleDbConnection c,OleDbTransaction t,int release)
    {
        string actor=NORMHelper.CurrentUserId();
        if (Convert.ToInt32(NORMHelper.Scalar(c,t,"SELECT COUNT(*) FROM dbo.tblNORM_AdminUser u CROSS JOIN dbo.tblNORM_AnnualSet s "+
            "WHERE u.UserId=@actor AND u.RoleCode='Administrator' AND u.IsDeactivated=0 AND s.ConfigurationReleaseId=@r AND s.AllowExternal=1 AND s.PreviousReleaseId IS NULL",
            NORMHelper.P("@actor",actor),NORMHelper.P("@r",release)))!=1) throw new Error("External references are restricted to an enabled baseline and its administrator.");
    }

    // A revision contains only the lines changed. Earlier entries remain visible.
    public static void Save(OleDbConnection c,OleDbTransaction t,int release,int fy,int year,string version,string source,string text)
    {
        RequireReferenceAccess(c,t,release);
        if((year!=fy && year!=fy-1) || String.IsNullOrWhiteSpace(version) || version.Length>100 || String.IsNullOrWhiteSpace(source) || source.Trim().Length<5 || source.Length>500 || String.IsNullOrWhiteSpace(text) || text.Length>60000)
            throw new Error("Enter the reporting or prior year, a new version, source location and amounts.");
        var valid=new HashSet<string>(NORMHelper.Query(c,t,"SELECT LineCode FROM dbo.tblNORM_StatementLine WHERE ConfigurationReleaseId=@r AND IsDeactivated=0 AND LineCode IS NOT NULL",
            NORMHelper.P("@r",release)).AsEnumerable().Select(row=>NORMHelper.Str(row,"LineCode")),StringComparer.Ordinal);
        valid.UnionWith("CF_CSH_OPEN CF_CSH_CLOSE CF_CSH_CHANGE ".Split(' '));
        valid.UnionWith(EquityCodes);
        var entries=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        foreach(string line in text.Trim().Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries))
        {
            var fields=line.Trim().Split('\t');
            int amount;
            if(fields.Length!=2 || !valid.Contains(fields[0]) || entries.ContainsKey(fields[0]) || !Int32.TryParse(fields[1],out amount))
                throw new Error("Use one unique listed code, a tab and whole A$ thousands per line. Check "+fields[0]+".");
            entries.Add(fields[0],amount);
        }
        Store(c,t,release,year,version,source,entries);
    }

    public static void Store(OleDbConnection c,OleDbTransaction t,int release,int year,string version,string source,Dictionary<string,int> entries)
    {
        string actor=NORMHelper.CurrentUserId();
        if(Convert.ToInt32(NORMHelper.Scalar(c,t,"SELECT COUNT(*) FROM dbo.tblNORM_ReferenceVersion WHERE ConfigurationReleaseId=@r AND FinancialYear=@y AND VersionLabel=@v",
            NORMHelper.P("@r",release),NORMHelper.P("@y",year),NORMHelper.P("@v",version)))!=0) throw new Error("That version already exists. Use a new version.");
        int id=Convert.ToInt32(NORMHelper.Scalar(c,t,"INSERT dbo.tblNORM_ReferenceVersion(ConfigurationReleaseId,FinancialYear,VersionLabel,SourceLocation,Actor) OUTPUT inserted.ReferenceId VALUES(@r,@y,@v,@s,@a)",
            NORMHelper.P("@r",release),NORMHelper.P("@y",year),NORMHelper.P("@v",version),NORMHelper.P("@s",source),NORMHelper.P("@a",actor)));
        foreach(var pair in entries) NORMHelper.Exec(c,t,"INSERT dbo.tblNORM_ReferenceAmount VALUES(@id,@line,@value)",NORMHelper.P("@id",id),NORMHelper.P("@line",pair.Key),NORMHelper.P("@value",pair.Value));
    }
}
