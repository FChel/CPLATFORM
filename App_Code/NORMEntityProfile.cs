using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Web;

// Entity reporting profile: what an entity must prepare, proposed from a register of
// Commonwealth entities and the PGPA Financial Reporting Rule, then confirmed by a person.
// No schema change: profiles and document confirmations are kept as audit events.
public static class NORMEntityProfile
{
    public const string ProfileEvent = "ENTITY_REPORTING_PROFILE";
    public const string ConfirmEvent = "SOURCE_DOCUMENT_CONFIRMED";
    public const string EntityAddedEvent = "ENTITY_ADDED_FROM_REGISTER";

    public sealed class RegisterEntry
    {
        public string Portfolio, Name, Type, Code;
        public bool? Tier1;
        public bool? Administered;
    }

    public sealed class Profile
    {
        public string Entity, Name, Portfolio, Type;
        public int Tier;
        public bool Administered;
        public bool Saved, InRegister;
        public string SavedBy, SavedUtc, Reason;
        public List<string> Why = new List<string>();
    }

    // Portfolio|Entity name|Type (NCE, CCE or Company)|NORM code|Tier 1 (Y, N, or blank if not yet checked)|Administered (Y, N or blank)
    // Refresh from the Department of Finance PGPA Act Flipchart and List (Excel), and the
    // Tier 1 list in section 18 of the PGPA (Financial Reporting) Rule 2015.
    private const string RegisterData =
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|High Speed Rail Authority|CCE|HSRA||\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|Department of Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|NCE|||\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|Australian Broadcasting Corporation|CCE|||\n" +
        "Defence|Department of Defence|NCE|||\n" +
        "Finance|Department of Finance|NCE|||\n" +
        "Treasury|Australian Taxation Office|NCE|||\n" +
        "Industry, Science and Resources|Commonwealth Scientific and Industrial Research Organisation|CCE|||\n";
    // Starter set only. Load the full list from the Finance Excel file before roll-out.

    private static List<RegisterEntry> cache;

    public static IList<RegisterEntry> Register()
    {
        if (cache != null) return cache;
        var list = new List<RegisterEntry>();
        foreach (string raw in RegisterData.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            string[] p = line.Split('|');
            if (p.Length < 6) continue;
            list.Add(new RegisterEntry
            {
                Portfolio = p[0].Trim(), Name = p[1].Trim(), Type = p[2].Trim().ToUpperInvariant(), Code = p[3].Trim().ToUpperInvariant(),
                Tier1 = p[4].Trim().Length == 0 ? (bool?)null : p[4].Trim().Equals("Y", StringComparison.OrdinalIgnoreCase),
                Administered = p[5].Trim().Length == 0 ? (bool?)null : p[5].Trim().Equals("Y", StringComparison.OrdinalIgnoreCase)
            });
        }
        cache = list.OrderBy(e => e.Portfolio).ThenBy(e => e.Name).ToList();
        return cache;
    }

    public static IList<string> Portfolios()
    {
        return Register().Select(e => e.Portfolio).Distinct().OrderBy(p => p).ToList();
    }

    public static RegisterEntry Find(string code, string name)
    {
        foreach (RegisterEntry e in Register())
            if (!String.IsNullOrEmpty(code) && String.Equals(e.Code, code, StringComparison.OrdinalIgnoreCase)) return e;
        foreach (RegisterEntry e in Register())
            if (!String.IsNullOrEmpty(name) && String.Equals(e.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)) return e;
        return null;
    }

    public static string TypeLabel(string type)
    {
        switch (type)
        {
            case "NCE": return "Non-corporate Commonwealth entity";
            case "CCE": return "Corporate Commonwealth entity";
            case "COMPANY": return "Commonwealth company";
            default: return "Not yet set";
        }
    }

    public static Profile Proposed(string entity, string entityName)
    {
        var p = new Profile { Entity = entity, Name = entityName ?? entity };
        RegisterEntry r = Find(entity, entityName);
        if (r == null)
        {
            p.Type = ""; p.Tier = 2; p.Administered = false; p.Portfolio = "";
            p.Why.Add("This entity is not in the entity register yet, so nothing could be looked up. Set each item below.");
            p.Why.Add("Tier 2 (Simplified Disclosures) is the default under section 18 of the Financial Reporting Rule.");
            return p;
        }
        p.InRegister = true;
        p.Name = r.Name; p.Portfolio = r.Portfolio; p.Type = r.Type;
        p.Why.Add(TypeLabel(r.Type) + ", " + r.Portfolio + " portfolio: from the Finance PGPA Act Flipchart and List.");
        if (r.Type == "COMPANY")
        {
            p.Tier = 2; p.Administered = false;
            p.Why.Add("Commonwealth companies report under the Corporations Act, not the Financial Reporting Rule. NORM prepares a basic set only.");
            return p;
        }
        p.Tier = r.Tier1 == true ? 1 : 2;
        p.Why.Add(r.Tier1 == true
            ? "Tier 1: listed in section 18 of the Financial Reporting Rule."
            : r.Tier1 == false
                ? "Tier 2 (Simplified Disclosures): not on the Tier 1 list in section 18 of the Financial Reporting Rule. It may opt up to Tier 1."
                : "Tier 2 (Simplified Disclosures) is the default under section 18 of the Financial Reporting Rule. Check the Tier 1 list there before confirming.");
        p.Administered = r.Administered.HasValue ? r.Administered.Value : r.Type == "NCE";
        p.Why.Add(r.Administered.HasValue
            ? (p.Administered ? "Has administered items: administered programs in its Portfolio Budget Statements." : "No administered items in its Portfolio Budget Statements.")
            : (r.Type == "NCE" ? "Administered items assumed for a non-corporate entity. Check its Portfolio Budget Statements." : "Corporate entities usually have no administered items."));
        return p;
    }

    public static Profile Load(string entity, string entityName)
    {
        NORMHelper.RequireEntityAccess(entity);
        Profile proposed = Proposed(entity, entityName);
        DataTable rows = NORMHelper.Query("SELECT TOP 1 DetailText,PerformedBy,PerformedUtc FROM dbo.tblNORM_AuditEvent " +
            "WHERE EventCode=@event AND EntityType='ReportingEntity' AND EntityId=@entity ORDER BY AuditEventId DESC",
            NORMHelper.P("@event", ProfileEvent), NORMHelper.P("@entity", entity));
        if (rows.Rows.Count == 0) return proposed;
        Dictionary<string, string> v = Parse(NORMHelper.Str(rows.Rows[0], "DetailText"));
        var saved = new Profile
        {
            Entity = entity, Name = proposed.Name, InRegister = proposed.InRegister, Saved = true,
            Type = Get(v, "type", proposed.Type), Portfolio = Get(v, "portfolio", proposed.Portfolio),
            Tier = Get(v, "tier", "2") == "1" ? 1 : 2, Administered = Get(v, "administered", "0") == "1",
            Reason = Get(v, "reason", ""), SavedBy = NORMHelper.Str(rows.Rows[0], "PerformedBy"),
            SavedUtc = Convert.ToDateTime(rows.Rows[0]["PerformedUtc"]).ToString("d MMM yyyy", CultureInfo.InvariantCulture)
        };
        saved.Why.AddRange(proposed.Why);
        return saved;
    }

    public static void Save(string entity, string entityName, string type, int tier, bool administered, string portfolio, string reason, string user)
    {
        NORMHelper.RequireEntityAccess(entity);
        type = (type ?? "").Trim().ToUpperInvariant();
        if (type != "NCE" && type != "CCE" && type != "COMPANY") throw new InvalidOperationException("Choose the entity type.");
        if (tier != 1 && tier != 2) throw new InvalidOperationException("Choose the reporting tier.");
        Profile proposed = Proposed(entity, entityName);
        var changed = new List<string>();
        if (proposed.InRegister)
        {
            if (proposed.Type != type) changed.Add("entity type");
            if (proposed.Tier != tier) changed.Add("tier");
            if (proposed.Administered != administered) changed.Add("administered");
        }
        reason = (reason ?? "").Trim();
        if (changed.Count > 0 && reason.Length < 5)
            throw new InvalidOperationException("Give a reason for changing the proposed " + String.Join(", ", changed) + ".");
        if (reason.Length > 400) reason = reason.Substring(0, 400);
        portfolio = (portfolio ?? "").Trim();
        if (portfolio.Length > 200) portfolio = portfolio.Substring(0, 200);
        string detail = "type=" + Esc(type) + ";tier=" + tier + ";administered=" + (administered ? "1" : "0") +
            ";portfolio=" + Esc(portfolio) + ";overrides=" + Esc(String.Join(", ", changed)) + ";reason=" + Esc(reason);
        NORMHelper.Exec("INSERT dbo.tblNORM_AuditEvent(EventCode,EntityType,EntityId,DetailText,PerformedBy) VALUES(@event,'ReportingEntity',@entity,@detail,@user)",
            NORMHelper.P("@event", ProfileEvent), NORMHelper.P("@entity", entity), NORMHelper.P("@detail", detail), NORMHelper.P("@user", user));
    }

    // Adds a register entity to NORM for one financial year. Administrators only.
    public static void AddEntity(string code, string name, int year, string user)
    {
        if (!NORMHelper.HasAdminAccess()) throw new UnauthorizedAccessException();
        code = (code ?? "").Trim().ToUpperInvariant();
        if (!System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-Z][A-Z0-9_]{1,19}$"))
            throw new InvalidOperationException("Enter a short entity code: 2 to 20 letters or digits, starting with a letter.");
        if (year < 2000 || year > 2100) throw new InvalidOperationException("Enter the first financial year, for example 2026.");
        name = (name ?? "").Trim();
        if (name.Length == 0 || name.Length > 200) throw new InvalidOperationException("Choose the entity from the register.");
        object exists = NORMHelper.Scalar("SELECT COUNT(*) FROM dbo.tblNORM_ReportingEntity WHERE EntityCode=@e AND FinancialYear=@y",
            NORMHelper.P("@e", code), NORMHelper.P("@y", year));
        if (Convert.ToInt32(exists) > 0) throw new InvalidOperationException(code + " is already set up for FY" + year + ".");
        NORMHelper.Exec("INSERT dbo.tblNORM_ReportingEntity(FinancialYear,EntityCode,EntityName,BasisNote) VALUES(@y,@e,@n,@b)",
            NORMHelper.P("@y", year), NORMHelper.P("@e", code), NORMHelper.P("@n", name), NORMHelper.P("@b", "Added from the entity register"));
        NORMHelper.Exec("INSERT dbo.tblNORM_AuditEvent(EventCode,EntityType,EntityId,DetailText,PerformedBy) VALUES(@event,'ReportingEntity',@entity,@detail,@user)",
            NORMHelper.P("@event", EntityAddedEvent), NORMHelper.P("@entity", code), NORMHelper.P("@detail", "FY" + year + " · " + name), NORMHelper.P("@user", user));
    }

    public static string SuggestCode(string name)
    {
        var sb = new StringBuilder();
        foreach (string word in (name ?? "").Split(new[] { ' ', '-', ',' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string w = word.Trim();
            if (w.Length == 0) continue;
            string lower = w.ToLowerInvariant();
            if (lower == "of" || lower == "the" || lower == "and" || lower == "for" || lower == "&") continue;
            if (Char.IsLetter(w[0])) sb.Append(Char.ToUpperInvariant(w[0]));
        }
        string code = sb.ToString();
        return code.Length < 2 ? "NEW" + code : (code.Length > 20 ? code.Substring(0, 20) : code);
    }

    public static string Passport(Profile p)
    {
        if (p == null || String.IsNullOrEmpty(p.Type)) return "";
        string type = p.Type == "COMPANY" ? "Company" : p.Type;
        var parts = new List<string> { type };
        if (!String.IsNullOrEmpty(p.Portfolio)) parts.Add(ShortPortfolio(p.Portfolio) + " portfolio");
        if (p.Type != "COMPANY") parts.Add("Tier " + p.Tier);
        parts.Add(p.Administered ? "Administered" : "No administered");
        return String.Join(" · ", parts);
    }

    private static string ShortPortfolio(string portfolio)
    {
        int comma = portfolio.IndexOf(',');
        return comma > 0 ? portfolio.Substring(0, comma) : portfolio;
    }

    // The statements, schedules and notes the profile asks for, grouped as a reader would scan them.
    public static string PackHtml(Profile p)
    {
        var html = new StringBuilder("<div class=\"norm-pack\">");
        Group(html, "Primary statements", new[]
        {
            "Statement of Comprehensive Income", "Statement of Financial Position", "Statement of Changes in Equity",
            "Cash Flow Statement", "Budgetary reports and explanations of major variances (Original Budget column)"
        }, null);
        if (p.Administered)
            Group(html, "Administered schedules", new[]
            {
                "Administered Schedule of Comprehensive Income", "Administered Schedule of Assets and Liabilities",
                "Administered Reconciliation Schedule", "Administered Cash Flow Statement", "Administered budgetary reports"
            }, null);
        var notes = new List<string>
        {
            "Overview: basis of preparation, new standards, events after the reporting period",
            "Financial performance: expenses and own-source income",
            "Financial position: financial assets, non-financial assets (with movement schedules), payables, interest-bearing liabilities, provisions",
            "People and relationships: employee provisions, key management personnel, related parties",
            "Managing uncertainties: contingent assets and liabilities, financial instruments, fair value",
            "Other information: current and non-current split of assets and liabilities"
        };
        if (p.Type == "NCE") notes.Insert(3, "Funding: appropriations, special accounts, regulatory charging summary, net cash appropriation arrangements");
        if (p.Administered) notes.Add("Administered notes matching the administered schedules");
        Group(html, "Notes", notes.ToArray(),
            p.Tier == 2 ? "Tier 2: Simplified Disclosures under AASB 1060 apply, so several notes carry fewer disclosures. Notes judged not material can be switched off with a reason at step 5."
                        : "Tier 1: full disclosures. Notes judged not material can be switched off with a reason at step 5.");
        html.Append("<p class=\"norm-pack-forms\">Finance PRIMA forms: <strong>").Append(p.Type == "COMPANY" ? "not applicable (Corporations Act)" : "Tier " + p.Tier)
            .Append("</strong>. The structure follows RMG 125 and the PRIMA forms; check against the current year's release.</p>");
        return html.Append("</div>").ToString();
    }

    private static void Group(StringBuilder html, string title, string[] items, string note)
    {
        html.Append("<section><h4>").Append(Enc(title)).Append("</h4><ul>");
        foreach (string item in items) html.Append("<li>").Append(Enc(item)).Append("</li>");
        html.Append("</ul>");
        if (note != null) html.Append("<p>").Append(Enc(note)).Append("</p>");
        html.Append("</section>");
    }

    public static string WhyHtml(Profile p)
    {
        var html = new StringBuilder("<ul class=\"norm-profile-why\">");
        foreach (string line in p.Why) html.Append("<li>").Append(Enc(line)).Append("</li>");
        return html.Append("</ul>").ToString();
    }

    // Where to find each source document, and the trap to avoid.
    public static string FindHtml(string documentType, Profile p, int year)
    {
        string name = p == null ? "" : p.Name;
        bool budget = documentType == NORMStartOfYearSetup.BudgetDocumentType;
        string fy = year > 0 ? (year - 1).ToString(CultureInfo.InvariantCulture) + "–" + (year % 100).ToString("00", CultureInfo.InvariantCulture) : "the year";
        string priorFy = year > 1 ? (year - 2).ToString(CultureInfo.InvariantCulture) + "–" + ((year - 1) % 100).ToString("00", CultureInfo.InvariantCulture) : "last year";
        var html = new StringBuilder("<div class=\"norm-find\"><strong>Find it</strong>");
        if (budget)
        {
            html.Append("<p>Use the <b>original</b> Portfolio Budget Statements for ").Append(Enc(fy))
                .Append(" (May budget)").Append(String.IsNullOrEmpty(p == null ? null : p.Portfolio) ? "" : ", " + Enc(ShortPortfolio(p.Portfolio)) + " portfolio")
                .Append(". Not the Additional Estimates (PAES): the statements' budget column must show the original budget.</p>")
                .Append("<a href=\"https://budget.gov.au/\" target=\"_blank\" rel=\"noopener\">Open budget.gov.au</a>");
        }
        else
        {
            html.Append("<p>Use the audited financial statements in ").Append(Enc(String.IsNullOrEmpty(name) ? "the entity" : name))
                .Append("'s ").Append(Enc(priorFy)).Append(" annual report. The current-year column there becomes this year's comparative.</p>")
                .Append("<a href=\"https://www.transparency.gov.au/\" target=\"_blank\" rel=\"noopener\">Open the Transparency Portal</a>");
        }
        return html.Append("</div>").ToString();
    }

    public static void ConfirmDocument(long documentId, string entity, int page, string user)
    {
        NORMHelper.RequireEntityAccess(entity);
        if (page < 1 || page > 9999) throw new InvalidOperationException("Enter the page of the published document you checked against.");
        object owner = NORMHelper.Scalar("SELECT s.EntityCode FROM dbo.tblNORM_YearSetupDocument d JOIN dbo.tblNORM_YearSetup s ON s.YearSetupId=d.YearSetupId " +
            "WHERE d.YearSetupDocumentId=@d AND d.IsDeactivated=0", NORMHelper.P("@d", documentId));
        if (owner == null || !String.Equals(Convert.ToString(owner), entity, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Load the current source document before confirming it.");
        NORMHelper.Exec("INSERT dbo.tblNORM_AuditEvent(EventCode,EntityType,EntityId,DetailText,PerformedBy) VALUES(@event,'YearSetupDocument',@id,@detail,@user)",
            NORMHelper.P("@event", ConfirmEvent), NORMHelper.P("@id", documentId.ToString(CultureInfo.InvariantCulture)),
            NORMHelper.P("@detail", "Extracted figures checked against page " + page.ToString(CultureInfo.InvariantCulture) + " of the published document"), NORMHelper.P("@user", user));
    }

    public static string Confirmation(long documentId)
    {
        if (documentId <= 0) return null;
        DataTable rows = NORMHelper.Query("SELECT TOP 1 DetailText,PerformedBy,PerformedUtc FROM dbo.tblNORM_AuditEvent WHERE EventCode=@event " +
            "AND EntityType='YearSetupDocument' AND EntityId=@id ORDER BY AuditEventId DESC",
            NORMHelper.P("@event", ConfirmEvent), NORMHelper.P("@id", documentId.ToString(CultureInfo.InvariantCulture)));
        if (rows.Rows.Count == 0) return null;
        return NORMHelper.Str(rows.Rows[0], "DetailText") + " · " + NORMHelper.Str(rows.Rows[0], "PerformedBy") + " · " +
            Convert.ToDateTime(rows.Rows[0]["PerformedUtc"]).ToString("d MMM yyyy", CultureInfo.InvariantCulture);
    }

    private static Dictionary<string, string> Parse(string detail)
    {
        var v = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string pair in (detail ?? "").Split(';'))
        {
            int eq = pair.IndexOf('=');
            if (eq > 0) v[pair.Substring(0, eq)] = Unesc(pair.Substring(eq + 1));
        }
        return v;
    }
    private static string Get(Dictionary<string, string> v, string key, string fallback) { string s; return v.TryGetValue(key, out s) ? s : fallback; }
    private static string Esc(string s) { return (s ?? "").Replace("%", "%25").Replace(";", "%3B").Replace("=", "%3D"); }
    private static string Unesc(string s) { return (s ?? "").Replace("%3D", "=").Replace("%3B", ";").Replace("%25", "%"); }
    private static string Enc(string s) { return HttpUtility.HtmlEncode(s ?? ""); }
}
