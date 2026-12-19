using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Text;
using System.Web;

namespace CPlatform.NORM
{
    // Primary set-up for a new reporting entity: register look-up, proposed reporting profile,
    // then create the entity, confirm its profile and open its year set-up.
    public partial class NORM_NewEntity : NORMBasePage
    {
        protected override bool RequiresAdministratorAccess { get { return true; } }

        protected string RegisterJson = "[]";
        protected string ExistingJson = "{}";
        protected int RegisterCount;
        protected int DefaultYear;

        protected void Page_Load(object sender, EventArgs e)
        {
            DateTime now = DateTime.Today;
            DefaultYear = now.Month >= 7 ? now.Year + 1 : now.Year;
            BuildData();
        }

        private void BuildData()
        {
            IList<NORMEntityProfile.RegisterEntry> register = NORMEntityProfile.Register();
            RegisterCount = register.Count;
            var json = new StringBuilder("[");
            for (int i = 0; i < register.Count; i++)
            {
                NORMEntityProfile.RegisterEntry r = register[i];
                NORMEntityProfile.Profile p = NORMEntityProfile.Proposed(r.Code, r.Name);
                if (i > 0) json.Append(',');
                json.Append("{\"p\":").Append(Js(r.Portfolio)).Append(",\"n\":").Append(Js(r.Name)).Append(",\"t\":").Append(Js(r.Type))
                    .Append(",\"c\":").Append(Js(String.IsNullOrEmpty(r.Code) ? NORMEntityProfile.SuggestCode(r.Name) : r.Code))
                    .Append(",\"tier\":").Append(Js(p.Tier == 1 ? "1" : "2")).Append(",\"a\":").Append(Js(p.Administered ? "1" : "0")).Append(",\"why\":[");
                for (int w = 0; w < p.Why.Count; w++) { if (w > 0) json.Append(','); json.Append(Js(p.Why[w])); }
                json.Append("]}");
            }
            RegisterJson = json.Append(']').ToString();

            var existing = new StringBuilder("{");
            DataTable rows = NORMHelper.Query("SELECT EntityCode,MAX(EntityName) EntityName FROM dbo.tblNORM_ReportingEntity WHERE IsDeactivated=0 GROUP BY EntityCode");
            bool first = true;
            foreach (DataRow row in rows.Rows)
            {
                string name = NORMHelper.Str(row, "EntityName"), code = NORMHelper.Str(row, "EntityCode");
                NORMEntityProfile.RegisterEntry match = NORMEntityProfile.Find(code, name);
                string key = (match != null ? match.Name : name ?? code ?? "").ToLowerInvariant();
                if (key.Length == 0) continue;
                if (!first) existing.Append(',');
                existing.Append(Js(key)).Append(':').Append(Js(code));
                first = false;
            }
            ExistingJson = existing.Append('}').ToString();
        }

        protected void CreateButton_Click(object sender, EventArgs e)
        {
            ErrorPanel.Visible = false;
            try
            {
                string name = (Request.Form["neName"] ?? "").Trim();
                NORMEntityProfile.RegisterEntry entry = NORMEntityProfile.Find(null, name);
                if (entry == null) throw new InvalidOperationException("Choose the entity from the register.");
                string code = (Request.Form["neCode"] ?? "").Trim().ToUpperInvariant();
                int year;
                if (!Int32.TryParse((Request.Form["neYear"] ?? "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out year))
                    throw new InvalidOperationException("Enter the first financial year as four digits, for example 2026.");
                string type = Request.Form["neType"];
                int tier = Request.Form["neTier"] == "1" ? 1 : 2;
                bool administered = Request.Form["neAdmin"] == "1";
                string reason = Request.Form["neReason"];

                // Check the profile before anything is created, so a missing reason creates nothing.
                NORMEntityProfile.Profile proposed = NORMEntityProfile.Proposed(code, entry.Name);
                bool changed = proposed.Type != (type ?? "").ToUpperInvariant() || proposed.Tier != tier || proposed.Administered != administered;
                if (changed && (reason ?? "").Trim().Length < 5)
                    throw new InvalidOperationException("Give a reason for changing the proposed reporting profile.");

                string user = NORMHelper.CurrentUserId();
                NORMEntityProfile.AddEntity(code, entry.Name, year, user);
                NORMEntityProfile.Save(code, entry.Name, type, tier, administered, entry.Portfolio, reason, user);
                if (NORMStartOfYearSetup.IsInstalled() && NORMStartOfYearSetup.CurrentDesignation(code).Rows.Count == 0)
                    NORMStartOfYearSetup.SaveYear(code, year, 0, null, user);
                Response.Redirect("NORM_YearSetup.aspx?entity=" + HttpUtility.UrlEncode(code) + "&created=1", false);
                Context.ApplicationInstance.CompleteRequest();
            }
            catch (Exception error)
            {
                string message = NORMErrorHandling.UserMessage(error, HttpContext.Current, "NewEntity");
                if (error is InvalidOperationException) message = error.Message;
                ErrorPanel.Visible = true;
                ErrorText.Text = "<span>" + HttpUtility.HtmlEncode(message) + "</span>";
            }
        }

        private static string Js(string value)
        {
            var sb = new StringBuilder("\"");
            foreach (char ch in value ?? "")
            {
                if (ch == '"' || ch == '\\') sb.Append('\\').Append(ch);
                else if (ch < 32 || ch > 126 || ch == '<' || ch == '>' || ch == '&') sb.Append("\\u").Append(((int)ch).ToString("x4"));
                else sb.Append(ch);
            }
            return sb.Append('"').ToString();
        }
    }
}
