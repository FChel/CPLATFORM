using System;
using System.Data;
using System.Text.RegularExpressions;
using CPlatform.NORM;

public static class NORMDownloads
{
    public static string Name(string agency,int year,string document,string status,string version,string extension)
    {
        string stem=Regex.Replace(agency+"_FY"+year+"_"+document+"_"+status+"_"+version,@"[^a-zA-Z0-9.-]+","_").Trim('_','.');
        return stem+extension;
    }

    public static string Release(int id,bool references)
    {
        DataRow c=NORMHelper.Query("SELECT EntityCode,FinancialYear,StatusCode,VersionCode FROM dbo.tblNORM_ConfigurationRelease WHERE ConfigurationReleaseId=@r",NORMHelper.P("@r",id)).Rows[0];
        string version=NORMHelper.Str(c,"VersionCode");
        if(references){
            int[] last=new int[2];
            foreach(DataRow row in NORMReconciliationReference.History(id).Rows)
                last[NORMHelper.Int(row,"PeriodIndex")]=NORMHelper.Int(row,"ReferenceId");
            if(last[0]+last[1]>0)version=(last[0]>0?"Ref"+last[0]:"")+(last[1]>0?"_PriorRef"+last[1]:"");
        }
        return Name(NORMHelper.Str(c,"EntityCode"),NORMHelper.Int(c,"FinancialYear"),references?"References":"GL_Mapping",references?"":NORMHelper.Str(c,"StatusCode"),version,".xlsx");
    }

    public static string Run(int id,string document,string extension)
    {
        DataRow row=NORMHelper.Query("SELECT c.ConfigurationReleaseId,c.EntityCode,c.FinancialYear,c.VersionCode,a.CalculationRunId AS ApprovedRun FROM dbo.tblNORM_CalculationRun r JOIN dbo.tblNORM_ConfigurationRelease c ON c.ConfigurationReleaseId=r.ConfigurationReleaseId LEFT JOIN dbo.tblNORM_AnnualApproval a ON a.CalculationRunId=r.CalculationRunId WHERE r.CalculationRunId=@r",NORMHelper.P("@r",id)).Rows[0];
        if(document=="GL_Mapping")return Release(NORMHelper.Int(row,"ConfigurationReleaseId"),false);
        bool approved=!row.IsNull("ApprovedRun");
        return Name(NORMHelper.Str(row,"EntityCode"),NORMHelper.Int(row,"FinancialYear"),document,approved?"Approved":"Draft",approved?NORMHelper.Str(row,"VersionCode"):"Run"+id,extension);
    }
}
