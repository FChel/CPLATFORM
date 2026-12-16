using System;
using System.Collections.Generic;
using System.Data;
using System.Data.OleDb;
using System.Linq;
using CPlatform.NORM;
using Error = CPlatform.NORM.NORMMappingManagement.DraftAccountingException;

public static class NORMReconciliationReference
{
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

    // A revision contains only the lines changed. Earlier entries remain visible.
    public static void Save(OleDbConnection c,OleDbTransaction t,int release,int fy,int year,string version,string source,string text)
    {
        string actor=NORMHelper.CurrentUserId();
        if (Convert.ToInt32(NORMHelper.Scalar(c,t,"SELECT COUNT(*) FROM dbo.tblNORM_AdminUser u CROSS JOIN dbo.tblNORM_AnnualSet s "+
            "WHERE u.UserId=@actor AND u.RoleCode='Administrator' AND u.IsDeactivated=0 AND s.ConfigurationReleaseId=@r AND s.AllowExternal=1 AND s.PreviousReleaseId IS NULL",
            NORMHelper.P("@actor",actor),NORMHelper.P("@r",release)))!=1) throw new Error("External references are restricted to an enabled baseline and its administrator.");
        if((year!=fy && year!=fy-1) || String.IsNullOrWhiteSpace(version) || version.Length>100 || String.IsNullOrWhiteSpace(source) || source.Trim().Length<5 || source.Length>500 || String.IsNullOrWhiteSpace(text) || text.Length>60000)
            throw new Error("Enter the reporting or prior year, a new version, source location and amounts.");
        var valid=new HashSet<string>(NORMHelper.Query(c,t,"SELECT LineCode FROM dbo.tblNORM_StatementLine WHERE ConfigurationReleaseId=@r AND IsDeactivated=0 AND LineCode IS NOT NULL",
            NORMHelper.P("@r",release)).AsEnumerable().Select(row=>NORMHelper.Str(row,"LineCode")),StringComparer.Ordinal);
        valid.UnionWith("CF_CSH_OPEN CF_CSH_CLOSE CF_CSH_CHANGE EQU_CON_AOB_OPB EQU_CON_AOB EQU_CON_TWO_CAP EQU_CON_TWO EQU_CON EQU_RET_AOB_OPB EQU_RET_AOB EQU_RET_TCI_DEF EQU_RET_TCI EQU_RET EQU_RES_AOB_OPB EQU_RES_MVT EQU_RES EQU_TOT_ADJ_OPB EQU_TOT_TCL_DFP EQU_TOT_TCL_COI EQU_TOT_TCL EQU_TOT_TWO_RES EQU_TOT_TWO EQU_TOT".Split(' '));
        var entries=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        foreach(string line in text.Trim().Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries))
        {
            var fields=line.Trim().Split('\t');
            int amount;
            if(fields.Length!=2 || !valid.Contains(fields[0]) || entries.ContainsKey(fields[0]) || !Int32.TryParse(fields[1],out amount))
                throw new Error("Use one unique listed code, a tab and whole A$ thousands per line. Check "+fields[0]+".");
            entries.Add(fields[0],amount);
        }
        if(Convert.ToInt32(NORMHelper.Scalar(c,t,"SELECT COUNT(*) FROM dbo.tblNORM_ReferenceVersion WHERE ConfigurationReleaseId=@r AND FinancialYear=@y AND VersionLabel=@v",
            NORMHelper.P("@r",release),NORMHelper.P("@y",year),NORMHelper.P("@v",version)))!=0) throw new Error("That version already exists. Use a new version.");
        int id=Convert.ToInt32(NORMHelper.Scalar(c,t,"INSERT dbo.tblNORM_ReferenceVersion(ConfigurationReleaseId,FinancialYear,VersionLabel,SourceLocation,Actor) OUTPUT inserted.ReferenceId VALUES(@r,@y,@v,@s,@a)",
            NORMHelper.P("@r",release),NORMHelper.P("@y",year),NORMHelper.P("@v",version),NORMHelper.P("@s",source),NORMHelper.P("@a",actor)));
        foreach(var pair in entries) NORMHelper.Exec(c,t,"INSERT dbo.tblNORM_ReferenceAmount VALUES(@id,@line,@value)",NORMHelper.P("@id",id),NORMHelper.P("@line",pair.Key),NORMHelper.P("@value",pair.Value));
    }
}
