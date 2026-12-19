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
    // Source: Department of Finance, Flipchart of PGPA Act Commonwealth entities and companies,
    // 1 December 2026 (196: 105 NCE, 74 CCE, 17 companies). Tier 1 and administered are blank
    // until checked against FRR section 18 and each entity's Portfolio Budget Statements.
    private const string RegisterData =
        "Agriculture, Fisheries and Forestry|Department of Agriculture, Fisheries and Forestry|NCE|||Y\n" +
        "Agriculture, Fisheries and Forestry|Australian Fisheries Management Authority|NCE|||Y\n" +
        "Agriculture, Fisheries and Forestry|Australian Pesticides and Veterinary Medicines Authority (APVMA)|CCE|||N\n" +
        "Agriculture, Fisheries and Forestry|Cotton Research and Development Corporation|CCE|||N\n" +
        "Agriculture, Fisheries and Forestry|Fisheries Research and Development Corporation|CCE|||N\n" +
        "Agriculture, Fisheries and Forestry|Grains Research and Development Corporation|CCE|||N\n" +
        "Agriculture, Fisheries and Forestry|Regional Investment Corporation|CCE|||N\n" +
        "Agriculture, Fisheries and Forestry|Rural Industries Research and Development Corporation|CCE|||N\n" +
        "Agriculture, Fisheries and Forestry|Wine Australia|CCE|||N\n" +
        "Attorney-General's|Attorney-General's Department|NCE|||Y\n" +
        "Attorney-General's|Administrative Review Tribunal|NCE|||Y\n" +
        "Attorney-General's|Australian Law Reform Commission|NCE|||N\n" +
        "Attorney-General's|Federal Court of Australia|NCE|||Y\n" +
        "Attorney-General's|National Anti-Corruption Commission|NCE|||N\n" +
        "Attorney-General's|Office of the Australian Information Commissioner|NCE|||N\n" +
        "Attorney-General's|Office of the Commonwealth Ombudsman|NCE|||N\n" +
        "Attorney-General's|Office of the Director of Public Prosecutions (CDPP)|NCE|||Y\n" +
        "Attorney-General's|Office of the Inspector-General of Intelligence and Security|NCE|||N\n" +
        "Attorney-General's|Office of Parliamentary Counsel|NCE|||N\n" +
        "Attorney-General's|Office of the Special Investigator|NCE|||N\n" +
        "Attorney-General's|Australian Human Rights Commission|CCE|||N\n" +
        "Climate Change, Energy, the Environment and Water|Department of Climate Change, Energy, the Environment and Water|NCE|||Y\n" +
        "Climate Change, Energy, the Environment and Water|Australian Energy Regulator (AER)|NCE|||\n" +
        "Climate Change, Energy, the Environment and Water|Bureau of Meteorology|NCE|||N\n" +
        "Climate Change, Energy, the Environment and Water|Clean Energy Regulator|NCE|||Y\n" +
        "Climate Change, Energy, the Environment and Water|Climate Change Authority|NCE|||N\n" +
        "Climate Change, Energy, the Environment and Water|Great Barrier Reef Marine Park Authority|NCE|||N\n" +
        "Climate Change, Energy, the Environment and Water|National Environmental Protection Agency (NEPA)|NCE|||\n" +
        "Climate Change, Energy, the Environment and Water|Australian Institute of Marine Science|CCE|||N\n" +
        "Climate Change, Energy, the Environment and Water|Australian Renewable Energy Agency|CCE|||N\n" +
        "Climate Change, Energy, the Environment and Water|Clean Energy Finance Corporation|CCE|||N\n" +
        "Climate Change, Energy, the Environment and Water|Director of National Parks|CCE|||N\n" +
        "Climate Change, Energy, the Environment and Water|Murray-Darling Basin Authority|CCE|||N\n" +
        "Climate Change, Energy, the Environment and Water|Sydney Harbour Federation Trust|CCE|||N\n" +
        "Climate Change, Energy, the Environment and Water|Snowy Hydro Limited|COMPANY|||\n" +
        "Defence|Department of Defence|NCE|||Y\n" +
        "Defence|Australian Naval Nuclear Power Safety Regulator|NCE|||\n" +
        "Defence|Australian Signals Directorate|NCE|||N\n" +
        "Defence|Australian Submarine Agency|NCE|||N\n" +
        "Defence|Defence and Veterans' Service Commission|NCE|||\n" +
        "Defence|Army and Air Force Canteen Service (Frontline Defence Services)|CCE|||\n" +
        "Defence|Australian Military Forces Relief Trust Fund|CCE|||\n" +
        "Defence|Defence Housing Australia|CCE||Y|N\n" +
        "Defence|Royal Australian Air Force Veterans' Residences Trust Fund|CCE|||\n" +
        "Defence|Royal Australian Air Force Welfare Trust Fund|CCE|||\n" +
        "Defence|Royal Australian Navy Central Canteens Board|CCE|||\n" +
        "Defence|Royal Australian Navy Relief Trust Fund|CCE|||\n" +
        "Defence|AAF Company|COMPANY|||\n" +
        "Defence|Australian Strategic Policy Institute Ltd|COMPANY|||\n" +
        "Defence|RAAF Welfare Recreational Company|COMPANY|||\n" +
        "Education|Department of Education|NCE|||Y\n" +
        "Education|Australian Research Council|NCE|||Y\n" +
        "Education|Tertiary Education Quality and Standards Agency|NCE|||N\n" +
        "Education|Australian Curriculum, Assessment and Reporting Authority|CCE|||N\n" +
        "Education|Australian National University|CCE||Y|\n" +
        "Education|Australian Institute for Teaching and School Leadership Limited|COMPANY|||N\n" +
        "Employment and Workplace Relations|Department of Employment and Workplace Relations|NCE|||Y\n" +
        "Employment and Workplace Relations|Asbestos and Silica Safety and Eradication Agency|NCE|||N\n" +
        "Employment and Workplace Relations|Australian Skills Quality Authority (National Vocational Education and Training Regulator)|NCE|||N\n" +
        "Employment and Workplace Relations|Fair Work Commission|NCE|||N\n" +
        "Employment and Workplace Relations|Office of the Fair Work Ombudsman|NCE|||Y\n" +
        "Employment and Workplace Relations|Safe Work Australia|NCE|||N\n" +
        "Employment and Workplace Relations|Seafarers Safety, Rehabilitation and Compensation Authority (Seacare Authority)|NCE|||\n" +
        "Employment and Workplace Relations|Coal Mining Industry (Long Service Leave Funding) Corporation|CCE|||\n" +
        "Employment and Workplace Relations|Comcare|CCE||Y|N\n" +
        "Finance|Department of Finance|NCE|||Y\n" +
        "Finance|Australian Electoral Commission|NCE|||N\n" +
        "Finance|Digital Transformation Agency|NCE|||N\n" +
        "Finance|Future Fund Management Agency|NCE||Y|N\n" +
        "Finance|Independent Parliamentary Expenses Authority|NCE|||Y\n" +
        "Finance|Parliamentary Workplace Support Service|NCE|||Y\n" +
        "Finance|Services Australia|NCE|||Y\n" +
        "Finance|Commonwealth Superannuation Corporation (CSC)|CCE||Y|N\n" +
        "Finance|ASC Pty Ltd|COMPANY|||\n" +
        "Finance|Australian Naval Infrastructure Pty Ltd|COMPANY|||\n" +
        "Finance|CEA Technologies Pty Limited|COMPANY|||\n" +
        "Foreign Affairs and Trade|Department of Foreign Affairs and Trade|NCE|||Y\n" +
        "Foreign Affairs and Trade|Australian Centre for International Agricultural Research (ACIAR)|NCE|||Y\n" +
        "Foreign Affairs and Trade|Australian Secret Intelligence Service|NCE|||N\n" +
        "Foreign Affairs and Trade|Australian Trade and Investment Commission (Austrade)|NCE|||Y\n" +
        "Foreign Affairs and Trade|Export Finance and Insurance Corporation (EFIC, Export Finance Australia)|CCE||Y|\n" +
        "Foreign Affairs and Trade|Tourism Australia|CCE|||N\n" +
        "Health, Disability and Ageing|Department of Health, Disability and Ageing|NCE|||Y\n" +
        "Health, Disability and Ageing|Aged Care Quality and Safety Commission|NCE|||N\n" +
        "Health, Disability and Ageing|Australian Centre for Disease Control|NCE|||\n" +
        "Health, Disability and Ageing|Australian Radiation Protection and Nuclear Safety Agency (ARPANSA)|NCE|||N\n" +
        "Health, Disability and Ageing|Cancer Australia|NCE|||Y\n" +
        "Health, Disability and Ageing|National Blood Authority|NCE|||Y\n" +
        "Health, Disability and Ageing|National Health Funding Body (NHFB)|NCE|||N\n" +
        "Health, Disability and Ageing|National Health and Medical Research Council (NHMRC)|NCE|||Y\n" +
        "Health, Disability and Ageing|NDIS Quality and Safeguards Commission|NCE|||Y\n" +
        "Health, Disability and Ageing|Office of the Inspector-General of Aged Care|NCE|||N\n" +
        "Health, Disability and Ageing|Organ and Tissue Authority|NCE|||Y\n" +
        "Health, Disability and Ageing|Professional Services Review|NCE|||N\n" +
        "Health, Disability and Ageing|Australian Commission on Safety and Quality in Health Care|CCE|||N\n" +
        "Health, Disability and Ageing|Australian Digital Health Agency|CCE|||N\n" +
        "Health, Disability and Ageing|Australian Hearing Services (Hearing Australia)|CCE|||\n" +
        "Health, Disability and Ageing|Australian Institute of Health and Welfare|CCE|||N\n" +
        "Health, Disability and Ageing|Food Standards Australia New Zealand|CCE|||N\n" +
        "Health, Disability and Ageing|Independent Health and Aged Care Pricing Authority|CCE|||N\n" +
        "Health, Disability and Ageing|National Disability Insurance Agency|CCE|||N\n" +
        "Home Affairs|Department of Home Affairs|NCE|||Y\n" +
        "Home Affairs|Australian Crime Commission (Australian Criminal Intelligence Commission)|NCE|||N\n" +
        "Home Affairs|Australian Federal Police|NCE|||Y\n" +
        "Home Affairs|Australian Institute of Criminology|NCE|||N\n" +
        "Home Affairs|Australian Security Intelligence Organisation|NCE|||N\n" +
        "Home Affairs|Australian Transaction Reports and Analysis Centre (AUSTRAC)|NCE|||N\n" +
        "Home Affairs|National Emergency Management Agency|NCE|||Y\n" +
        "Industry, Science and Resources|Department of Industry, Science and Resources|NCE|||Y\n" +
        "Industry, Science and Resources|Geoscience Australia|NCE|||Y\n" +
        "Industry, Science and Resources|IP Australia|NCE|||N\n" +
        "Industry, Science and Resources|Net Zero Economy Authority|NCE|||Y\n" +
        "Industry, Science and Resources|Australian Nuclear Science and Technology Organisation|CCE|||N\n" +
        "Industry, Science and Resources|Commonwealth Scientific and Industrial Research Organisation|CCE|||N\n" +
        "Industry, Science and Resources|National Offshore Petroleum Safety and Environmental Management Authority (NOPSEMA)|CCE|||N\n" +
        "Industry, Science and Resources|National Reconstruction Fund Corporation|CCE|||N\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|Department of Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|NCE|||Y\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|Australian Communications and Media Authority (ACMA)|NCE|||Y\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|Australian Transport Safety Bureau (ATSB)|NCE|||N\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|National Archives of Australia|NCE|||N\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|National Capital Authority|NCE|||Y\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|Sport Integrity Australia|NCE|||Y\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|Airservices Australia|CCE|||\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|Australian Broadcasting Corporation|CCE|||N\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|Australian Film, Television and Radio School|CCE|||N\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|Australian Maritime Safety Authority|CCE|||N\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|Australian National Maritime Museum|CCE|||N\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|Australian Postal Corporation|CCE||Y|\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|Australian Sports Commission (Australian Institute of Sport)|CCE|||N\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|Civil Aviation Safety Authority|CCE|||N\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|Creative Australia|CCE|||Y\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|High Speed Rail Authority|CCE|HSRA||N\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|Infrastructure Australia|CCE|||N\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|National Film and Sound Archive of Australia|CCE|||N\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|National Gallery of Australia|CCE|||N\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|National Library of Australia|CCE|||N\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|National Museum of Australia|CCE|||N\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|National Portrait Gallery of Australia|CCE|||N\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|National Transport Commission|CCE|||N\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|Northern Australia Infrastructure Facility|CCE|||N\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|Old Parliament House|CCE|||N\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|Screen Australia|CCE|||N\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|Special Broadcasting Service Corporation|CCE|||N\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|Australian Rail Track Corporation Limited|COMPANY|||\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|Australian Sports Foundation Limited|COMPANY|||\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|Bundanon Trust|COMPANY|||\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|National Intermodal Corporation Limited|COMPANY|||\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|NBN Co Limited|COMPANY|||\n" +
        "Infrastructure, Transport, Regional Development, Communications, Sport and the Arts|WSA Co Ltd|COMPANY|||\n" +
        "Prime Minister and Cabinet|Department of the Prime Minister and Cabinet|NCE|||Y\n" +
        "Prime Minister and Cabinet|Australian National Audit Office|NCE|||N\n" +
        "Prime Minister and Cabinet|Australian Public Service Commission|NCE|||Y\n" +
        "Prime Minister and Cabinet|National Indigenous Australians Agency|NCE|||Y\n" +
        "Prime Minister and Cabinet|Office of National Intelligence|NCE|||Y\n" +
        "Prime Minister and Cabinet|Office of the Official Secretary to the Governor-General|NCE|||Y\n" +
        "Prime Minister and Cabinet|Workplace Gender Equality Agency|NCE|||N\n" +
        "Prime Minister and Cabinet|Anindilyakwa Land Council|CCE|||\n" +
        "Prime Minister and Cabinet|Australian Institute of Aboriginal and Torres Strait Islander Studies|CCE|||N\n" +
        "Prime Minister and Cabinet|Central Land Council|CCE|||\n" +
        "Prime Minister and Cabinet|Indigenous Business Australia|CCE|||N\n" +
        "Prime Minister and Cabinet|Indigenous Land and Sea Corporation|CCE|||N\n" +
        "Prime Minister and Cabinet|Northern Land Council|CCE|||\n" +
        "Prime Minister and Cabinet|Northern Territory Aboriginal Investment Corporation (Aboriginal Investment NT)|CCE|||\n" +
        "Prime Minister and Cabinet|Tiwi Land Council|CCE|||\n" +
        "Prime Minister and Cabinet|Torres Strait Regional Authority|CCE|||N\n" +
        "Prime Minister and Cabinet|Wreck Bay Aboriginal Community Council|CCE|||\n" +
        "Prime Minister and Cabinet|Aboriginal Hostels Limited|COMPANY|||N\n" +
        "Prime Minister and Cabinet|National Australia Day Council Limited|COMPANY|||\n" +
        "Prime Minister and Cabinet|Outback Stores Pty Ltd|COMPANY|||\n" +
        "Social Services|Department of Social Services|NCE|||Y\n" +
        "Social Services|Australian Institute of Family Studies (AIFS)|NCE|||N\n" +
        "Social Services|Domestic, Family and Sexual Violence Commission|NCE|||N\n" +
        "Social Services|National Commission for Aboriginal and Torres Strait Islander Children and Young People|NCE|||N\n" +
        "Treasury|Department of the Treasury|NCE|||Y\n" +
        "Treasury|Australian Bureau of Statistics|NCE|||N\n" +
        "Treasury|Australian Competition and Consumer Commission (ACCC)|NCE|||N\n" +
        "Treasury|Australian Financial Security Authority|NCE|||Y\n" +
        "Treasury|Australian Office of Financial Management (AOFM)|NCE||Y|Y\n" +
        "Treasury|Australian Prudential Regulation Authority (APRA)|NCE|||Y\n" +
        "Treasury|Australian Securities and Investments Commission (ASIC)|NCE|||Y\n" +
        "Treasury|Australian Taxation Office|NCE|||Y\n" +
        "Treasury|Commonwealth Grants Commission|NCE|||N\n" +
        "Treasury|External Reporting Australia|NCE|||\n" +
        "Treasury|Inspector-General of Taxation|NCE|||N\n" +
        "Treasury|National Competition Council|NCE|||N\n" +
        "Treasury|Productivity Commission|NCE|||N\n" +
        "Treasury|Royal Australian Mint|NCE|||Y\n" +
        "Treasury|Australian Reinsurance Pool Corporation|CCE|||\n" +
        "Treasury|Housing Australia|CCE||Y|N\n" +
        "Treasury|Reserve Bank of Australia|CCE||Y|\n" +
        "Veterans' Affairs|Department of Veterans' Affairs|NCE|||Y\n" +
        "Veterans' Affairs|Australian War Memorial|CCE|||N\n" +
        "Parliamentary Departments|Department of the House of Representatives|NCE|||Y\n" +
        "Parliamentary Departments|Department of Parliamentary Services|NCE|||Y\n" +
        "Parliamentary Departments|Department of the Senate|NCE|||N\n" +
        "Parliamentary Departments|Parliamentary Budget Office|NCE|||N\n";

    // FRR section 18(4): entity-specific matters that need Tier 1 disclosures (compilation 15 December 2026).
    private static readonly Dictionary<string, string> PartialTier1 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        { "Airservices Australia", "defined benefit superannuation, financial instruments and fair value (AASB 7, 13, 119)" },
        { "Clean Energy Finance Corporation", "financial instruments and fair value (AASB 7, 13)" },
        { "Department of Climate Change, Energy, the Environment and Water", "administered financial assets, financial instruments and fair value (AASB 7, 13)" },
        { "Department of Defence", "administered defined benefit superannuation (AASB 119)" },
        { "Department of Education", "administered financial assets, financial instruments and fair value (AASB 7, 13)" },
        { "Department of Employment and Workplace Relations", "administered financial assets, financial instruments and fair value (AASB 7, 13)" },
        { "Department of Finance", "administered defined benefit superannuation, investments, financial instruments and fair value (AASB 7, 13, 119)" },
        { "Department of Foreign Affairs and Trade", "administered financial assets, financial instruments and fair value, plus non-financial assets and fair value (AASB 7, 12, 13, 116)" },
        { "Department of Infrastructure, Transport, Regional Development, Communications, Sport and the Arts", "administered financial assets, financial instruments and fair value (AASB 7, 13)" },
        { "Department of the Treasury", "administered financial instruments, investments and fair value (AASB 7, 12, 13)" }
    };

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
            : "Tier 2 (Simplified Disclosures): not one of the ten entities that section 18(3) of the Financial Reporting Rule puts on Tier 1 (compilation of 15 December 2026). It may choose Tier 1.");
        string partial;
        if (PartialTier1.TryGetValue(r.Name, out partial))
            p.Why.Add("Section 18(4) also requires Tier 1 disclosures for: " + partial + ".");
        p.Why.Add("All entities apply Tier 1 for AASB 16 Leases (section 18(2)).");
        p.Administered = r.Administered.HasValue ? r.Administered.Value : r.Type == "NCE";
        p.Why.Add(r.Administered.HasValue
            ? (p.Administered ? "Has administered items: its 2025\u201326 Portfolio Budget Statements show administered expenses." : "No administered items: its 2025\u201326 Portfolio Budget Statements show departmental expenses only.")
            : "Not in the 2025\u201326 Portfolio Budget Statements data, so administered is " + (r.Type == "NCE" ? "assumed for a non-corporate entity" : "assumed not to apply") + ". Check its latest annual report.");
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
            NORMHelper.P("@event", EntityAddedEvent), NORMHelper.P("@entity", code), NORMHelper.P("@detail", "FY" + year + " \u00b7 " + name), NORMHelper.P("@user", user));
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
        return String.Join(" \u00b7 ", parts);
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
        string partialTier;
        if (p.Tier == 2 && PartialTier1.TryGetValue(p.Name ?? "", out partialTier))
            html.Append("<p class=\"norm-pack-forms\">Tier 1 disclosures still apply to: ").Append(Enc(partialTier)).Append(" (section 18(4)).</p>");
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
        var html = new StringBuilder("<ul class=\"norm-ep-why\">");
        foreach (string line in p.Why) html.Append("<li>").Append(Enc(line)).Append("</li>");
        return html.Append("</ul>").ToString();
    }

    // Where to find each source document, and the trap to avoid.
    public static string FindHtml(string documentType, Profile p, int year)
    {
        string name = p == null ? "" : p.Name;
        bool budget = documentType == NORMStartOfYearSetup.BudgetDocumentType;
        string fy = year > 0 ? (year - 1).ToString(CultureInfo.InvariantCulture) + "\u2013" + (year % 100).ToString("00", CultureInfo.InvariantCulture) : "the year";
        string priorFy = year > 1 ? (year - 2).ToString(CultureInfo.InvariantCulture) + "\u2013" + ((year - 1) % 100).ToString("00", CultureInfo.InvariantCulture) : "last year";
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
        return NORMHelper.Str(rows.Rows[0], "DetailText") + " \u00b7 " + NORMHelper.Str(rows.Rows[0], "PerformedBy") + " \u00b7 " +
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
