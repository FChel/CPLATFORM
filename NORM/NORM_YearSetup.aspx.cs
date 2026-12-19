using System;
using System.Data;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;
using System.Web.UI.WebControls;

namespace CPlatform.NORM
{
    public partial class NORM_YearSetup : NORMBasePage
    {
        protected string CurrentYearDisplay = "—";
        protected string PriorYearDisplay = "—";
        protected int SetupYear { get { int y; return Int32.TryParse((CurrentFinancialYear.Text ?? "").Trim(), out y) ? y : 0; } }
        protected string PriorDocumentHtml = "";
        protected string BudgetDocumentHtml = "";
        protected string FigurePreviewHtml = "";
        protected string ProfileHtml = "";
        protected string PackHtml = "";
        protected string RegisterNote = "";
        protected string PriorFindHtml = "";
        protected string BudgetFindHtml = "";
        protected string PriorConfirmHtml = "";
        protected string BudgetConfirmHtml = "";

        protected override void OnInit(EventArgs e)
        {
            // Persist the session before binding signed state; an unused session ID can change on the next request.
            Session["NORM.YearSetup.ViewStateInitialized"] = true;
            ViewStateUserKey = Session.SessionID + ":" + NORMHelper.CurrentUserId();
            base.OnInit(e);
        }

        protected void Page_Load(object sender, EventArgs e)
        {
            bool installed = NORMStartOfYearSetup.IsInstalled();
            InstallPanel.Visible = !installed;
            SaveYearButton.Enabled = UploadPriorButton.Enabled = UploadBudgetButton.Enabled = SaveNameButton.Enabled = installed;
            if (!installed || IsPostBack) return;
            try
            {
                EntitySelection.Items.Clear();
                foreach (DataRow row in NORMStartOfYearSetup.Entities().Rows)
                    EntitySelection.Items.Add(new ListItem(NORMHelper.Str(row, "EntityCode"), NORMHelper.Str(row, "EntityCode")));
                if (EntitySelection.Items.Count == 0) throw new UnauthorizedAccessException();
                string wanted = Request.QueryString["entity"];
                if (String.IsNullOrEmpty(wanted)) wanted = NORMWorkflow.CurrentEntity();
                if (!String.IsNullOrEmpty(wanted) && EntitySelection.Items.FindByValue(wanted) != null) EntitySelection.SelectedValue = wanted;
                LoadEntity();
                BindRegister();
            }
            catch (Exception error) { ShowError(error); }
        }

        private void BindRegister()
        {
            RegisterPanel.Visible = NORMHelper.HasAdminAccess();
            if (!RegisterPanel.Visible) return;
            RegisterPortfolio.Items.Clear();
            RegisterPortfolio.Items.Add(new ListItem("Choose a portfolio", ""));
            foreach (string portfolio in NORMEntityProfile.Portfolios()) RegisterPortfolio.Items.Add(new ListItem(portfolio, portfolio));
            RegisterEntity.Items.Clear();
            RegisterEntity.Items.Add(new ListItem("Choose a portfolio first", ""));
            ViewState["RegisterNote"] = "The register holds " + NORMEntityProfile.Register().Count + " entities from the Finance PGPA flipchart of 1 December 2026. Refresh it when Finance publishes a new one.";
        }

        protected void RegisterPortfolio_Changed(object sender, EventArgs e)
        {
            ClearMessages();
            RegisterEntity.Items.Clear();
            RegisterEntity.Items.Add(new ListItem("Choose an entity", ""));
            foreach (NORMEntityProfile.RegisterEntry entry in NORMEntityProfile.Register())
                if (entry.Portfolio == RegisterPortfolio.SelectedValue)
                    RegisterEntity.Items.Add(new ListItem(entry.Name + " (" + entry.Type + ")", entry.Name));
            RegisterCode.Text = "";
        }

        protected void RegisterEntity_Changed(object sender, EventArgs e)
        {
            ClearMessages();
            NORMEntityProfile.RegisterEntry entry = NORMEntityProfile.Find(null, RegisterEntity.SelectedValue);
            RegisterCode.Text = entry == null ? "" : (String.IsNullOrEmpty(entry.Code) ? NORMEntityProfile.SuggestCode(entry.Name) : entry.Code);
            if (RegisterYear.Text.Trim().Length == 0 && CurrentFinancialYear.Text.Trim().Length == 4) RegisterYear.Text = CurrentFinancialYear.Text.Trim();
        }

        protected void RegisterAddButton_Click(object sender, EventArgs e)
        {
            ClearMessages();
            try
            {
                int year; Int32.TryParse((RegisterYear.Text ?? "").Trim(), out year);
                string code = (RegisterCode.Text ?? "").Trim().ToUpperInvariant();
                NORMEntityProfile.AddEntity(code, RegisterEntity.SelectedValue, year, NORMHelper.CurrentUserId());
                EntitySelection.Items.Clear();
                foreach (DataRow row in NORMStartOfYearSetup.Entities().Rows)
                    EntitySelection.Items.Add(new ListItem(NORMHelper.Str(row, "EntityCode"), NORMHelper.Str(row, "EntityCode")));
                if (EntitySelection.Items.FindByValue(code) != null) EntitySelection.SelectedValue = code;
                ViewState["ProfileFor"] = null;
                LoadEntity();
                ShowMessage("<strong>Entity added.</strong><span>" + Enc(code) + " is set up for FY" + year + ". Confirm its reporting profile, then set the year and load its documents.</span>");
            }
            catch (Exception error) { ShowError(error); }
        }

        protected void SaveProfileButton_Click(object sender, EventArgs e)
        {
            ClearMessages();
            try
            {
                CheckEntityState();
                string entity = EntityCode();
                NORMEntityProfile.Save(entity, EntityName(entity), ProfileType.SelectedValue, ProfileTier.SelectedValue == "1" ? 1 : 2,
                    ProfileAdministered.SelectedValue == "1", ProfilePortfolio.Text, ProfileReason.Text, NORMHelper.CurrentUserId());
                ProfileReason.Text = "";
                ShowMessage("<strong>Reporting profile confirmed.</strong><span>The statement pack now follows this profile. Any year whose Disclosures page has not been saved yet starts from it too.</span>");
            }
            catch (Exception error) { ShowError(error); }
        }

        protected void PriorConfirmButton_Click(object sender, EventArgs e) { ConfirmDocument(NORMStartOfYearSetup.PriorDocumentType, PriorConfirmPage); }
        protected void BudgetConfirmButton_Click(object sender, EventArgs e) { ConfirmDocument(NORMStartOfYearSetup.BudgetDocumentType, BudgetConfirmPage); }

        private void ConfirmDocument(string documentType, TextBox pageInput)
        {
            ClearMessages();
            try
            {
                SelectedSetup();
                int page; Int32.TryParse((pageInput.Text ?? "").Trim(), out page);
                NORMEntityProfile.ConfirmDocument(Convert.ToInt64(ViewState[documentType] ?? 0L), EntityCode(), page, NORMHelper.CurrentUserId());
                pageInput.Text = "";
                ShowMessage("<strong>Figures confirmed.</strong><span>Your check is recorded with the source document.</span>");
            }
            catch (Exception error) { ShowError(error); }
        }

        private static string EntityName(string entity)
        {
            return Convert.ToString(NORMHelper.Scalar("SELECT TOP 1 EntityName FROM dbo.tblNORM_ReportingEntity WHERE EntityCode=@e AND IsDeactivated=0 ORDER BY FinancialYear DESC",
                NORMHelper.P("@e", entity)));
        }

        private int SelectedSetupYear()
        {
            if (SetupSelection.SelectedItem == null) return 0;
            Match m = Regex.Match(SetupSelection.SelectedItem.Text, "FY([0-9]{4})");
            return m.Success ? Int32.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
        }

        private void RenderProfile()
        {
            string entity = EntitySelection.SelectedValue;
            if (String.IsNullOrEmpty(entity)) return;
            NORMEntityProfile.Profile p = NORMEntityProfile.Load(entity, EntityName(entity));
            if (!String.Equals(Convert.ToString(ViewState["ProfileFor"]), entity, StringComparison.Ordinal))
            {
                ProfileType.SelectedValue = p.Type ?? "";
                ProfileTier.SelectedValue = p.Tier == 1 ? "1" : "2";
                ProfileAdministered.SelectedValue = p.Administered ? "1" : "0";
                ProfilePortfolio.Text = p.Portfolio ?? "";
                ViewState["ProfileFor"] = entity;
            }
            string passport = NORMEntityProfile.Passport(p);
            var card = new StringBuilder();
            card.Append(p.Saved
                ? "<div class=\"norm-ep-status norm-ep-saved\">&#10003; Confirmed by " + Enc(p.SavedBy) + " on " + Enc(p.SavedUtc) + "</div>"
                : "<div class=\"norm-ep-status\">Proposed. Not yet confirmed.</div>");
            card.Append("<strong class=\"norm-passport\">").Append(Enc(passport.Length == 0 ? "Profile not set" : passport)).Append("</strong>");
            card.Append("<p class=\"norm-ep-name\">").Append(Enc(p.Name)).Append("</p>");
            card.Append("<span class=\"norm-kicker\">Why</span>").Append(NORMEntityProfile.WhyHtml(p));
            if (p.Saved && !String.IsNullOrEmpty(p.Reason)) card.Append("<p class=\"norm-ep-reason\">Change reason: ").Append(Enc(p.Reason)).Append("</p>");
            card.Append(PublishedCheck(p));
            ProfileHtml = card.ToString();
            PackHtml = NORMEntityProfile.PackHtml(p);
            int year = SelectedSetupYear();
            PriorFindHtml = NORMEntityProfile.FindHtml(NORMStartOfYearSetup.PriorDocumentType, p, year);
            BudgetFindHtml = NORMEntityProfile.FindHtml(NORMStartOfYearSetup.BudgetDocumentType, p, year);
            PriorConfirmHtml = ConfirmState(NORMStartOfYearSetup.PriorDocumentType, PriorConfirmPanel, PriorConfirmPage, PriorConfirmButton);
            BudgetConfirmHtml = ConfirmState(NORMStartOfYearSetup.BudgetDocumentType, BudgetConfirmPanel, BudgetConfirmPage, BudgetConfirmButton);
        }

        // Compares the profile with what NORM found in the loaded prior-year published statements.
        private string PublishedCheck(NORMEntityProfile.Profile p)
        {
            int setupId;
            if (!Int32.TryParse(SetupSelection.SelectedValue, out setupId) || setupId <= 0) return "";
            if (Convert.ToInt64(ViewState[NORMStartOfYearSetup.PriorDocumentType] ?? 0L) <= 0)
                return "<p class=\"norm-ep-check\">Load last year's published statements at section 02 and NORM will check this profile against them.</p>";
            DataTable figures = NORMStartOfYearSetup.LoadFigures(setupId);
            int prior = 0, administered = 0;
            foreach (DataRow row in figures.Rows)
            {
                if (NORMHelper.Str(row, "FigureType") != "PriorActual") continue;
                prior++;
                if (NORMHelper.Str(row, "StatementCode").StartsWith("ADMIN", StringComparison.Ordinal)) administered++;
            }
            if (prior == 0)
                return "<p class=\"norm-ep-check norm-ep-check-warn\">No figures could be read from last year's published statements, so the profile could not be checked against them.</p>";
            if (administered > 0 && !p.Administered)
                return "<p class=\"norm-ep-check norm-ep-check-warn\">Mismatch: last year's published statements include administered schedules (" + administered +
                    " figures), but this profile says no administered items. Check and change the profile, with a reason.</p>";
            if (administered == 0 && p.Administered)
                return "<p class=\"norm-ep-check norm-ep-check-warn\">Mismatch: this profile expects administered schedules, but none were found in last year's published statements. Check the document, or change the profile with a reason.</p>";
            return "<p class=\"norm-ep-check norm-ep-check-ok\">&#10003; Matches last year's published statements (" + (p.Administered ? "administered schedules found" : "no administered schedules") + ").</p>";
        }

        private static string ConfirmState(string documentType, Panel panel, TextBox page, Button button, System.Web.UI.StateBag state)
        {
            long id = Convert.ToInt64(state[documentType] ?? 0L);
            panel.Visible = id > 0;
            if (id <= 0) return "";
            string done = NORMEntityProfile.Confirmation(id);
            page.Visible = button.Visible = done == null;
            return done == null
                ? "<p class=\"norm-confirm-todo\"><strong>Not yet checked.</strong> Compare the figures NORM read (table below) with the published document, then confirm.</p>"
                : "<p class=\"norm-confirm-done\">&#10003; " + Enc(done) + "</p>";
        }

        private string ConfirmState(string documentType, Panel panel, TextBox page, Button button)
        {
            return ConfirmState(documentType, panel, page, button, ViewState);
        }

        protected void EntitySelection_Changed(object sender, EventArgs e)
        {
            ClearMessages();
            try { LoadEntity(); } catch (Exception error) { ShowError(error); }
        }

        protected void SetupSelection_Changed(object sender, EventArgs e)
        {
            ClearMessages();
            try { BuildDisplay(); } catch (Exception error) { ShowError(error); }
        }

        private void LoadEntity()
        {
            string entity = EntityCode();
            DataTable current = NORMStartOfYearSetup.CurrentDesignation(entity);
            if (current.Rows.Count > 1) throw new InvalidOperationException("The current year designation is ambiguous.");
            ViewState["Entity"] = entity;
            ViewState["CurrentId"] = current.Rows.Count == 0 ? 0 : NORMHelper.Int(current.Rows[0], "YearSetupId");
            ViewState["CurrentUpdated"] = current.Rows.Count == 0 ? null : (object)Convert.ToDateTime(current.Rows[0]["UpdatedUtc"]);
            CurrentFinancialYear.Text = current.Rows.Count == 0 ? "" : Convert.ToString(current.Rows[0]["CurrentFinancialYear"]);
            CurrentYearDisplay = CurrentFinancialYear.Text.Length == 0 ? "—" : CurrentFinancialYear.Text;
            PriorYearDisplay = current.Rows.Count == 0 ? "—" : (NORMHelper.Int(current.Rows[0], "CurrentFinancialYear") - 1).ToString();
            ViewState["CurrentDisplay"] = CurrentYearDisplay;
            ViewState["PriorDisplay"] = PriorYearDisplay;
            SetupSelection.Items.Clear();
            foreach (DataRow row in NORMStartOfYearSetup.Setups(entity).Rows)
            {
                ListItem item = new ListItem("FY" + NORMHelper.Int(row, "CurrentFinancialYear") +
                    (Convert.ToBoolean(row["IsCurrent"]) ? " (current)" : " (historical)"), NORMHelper.Int(row, "YearSetupId").ToString());
                SetupSelection.Items.Add(item);
            }
            ListItem selected = SetupSelection.Items.FindByValue(Convert.ToString(ViewState["CurrentId"]));
            if (selected != null) { SetupSelection.ClearSelection(); selected.Selected = true; }
            BuildDisplay();
        }

        protected void SaveYearButton_Click(object sender, EventArgs e)
        {
            ClearMessages();
            try
            {
                CheckEntityState();
                int year = ReadYear();
                NORMStartOfYearSetup.SaveYear(EntityCode(), year, Convert.ToInt32(ViewState["CurrentId"]),
                    ViewState["CurrentUpdated"] == null ? (DateTime?)null : (DateTime)ViewState["CurrentUpdated"], NORMHelper.CurrentUserId());
                LoadEntity();
                ShowMessage("<strong>Financial year saved.</strong><span>FY" + year + " is the configured current year. Historical runs retain their reporting year.</span>");
            }
            catch (Exception error) { ShowError(error); }
        }

        protected void SaveNameButton_Click(object sender, EventArgs e)
        {
            ClearMessages();
            try
            {
                int id = SelectedSetup();
                NORMStartOfYearSetup.SaveReportingName(id, ReportingName.Text, (string)ViewState["Name"], NORMHelper.CurrentUserId());
                BuildDisplay();
                ShowMessage("<strong>Reporting name saved.</strong><span>New calculation runs use this name. Existing runs retain their recorded name.</span>");
            }
            catch (Exception error) { ShowError(error); }
        }

        protected void UploadPriorButton_Click(object sender, EventArgs e) { Upload(PriorYearFile, PriorYearStartPage, NORMStartOfYearSetup.PriorDocumentType); }
        protected void UploadBudgetButton_Click(object sender, EventArgs e) { Upload(BudgetFile, BudgetStartPage, NORMStartOfYearSetup.BudgetDocumentType); }

        private void Upload(FileUpload upload, TextBox startPageInput, string documentType)
        {
            ClearMessages();
            try
            {
                int setupId = SelectedSetup();
                if (!upload.HasFile) throw new InvalidDataException("Choose a source document.");
                NORMStartOfYearSetup.UploadOutcome outcome = NORMStartOfYearSetup.Upload(setupId, documentType,
                    upload.FileBytes, upload.FileName, ReadStartPage(upload, startPageInput), Convert.ToInt64(ViewState[documentType]),
                    (DateTime)ViewState["SetupUpdated"], NORMHelper.CurrentUserId());
                BuildDisplay();
                ShowMessage("<strong>Source document retained and scanned.</strong><span>" + Enc(outcome.Detail) + "</span>");
            }
            catch (Exception error) { ShowError(error); }
        }

        private void CheckEntityState()
        {
            if (!String.Equals((string)ViewState["Entity"], EntityCode(), StringComparison.Ordinal))
                throw new InvalidOperationException("Reload the selected entity before saving.");
        }

        private int SelectedSetup()
        {
            CheckEntityState();
            int id;
            if (!Int32.TryParse(SetupSelection.SelectedValue, out id) || id <= 0 || Convert.ToInt32(ViewState["SetupId"]) != id)
                throw new InvalidOperationException("Select and load a saved year setup first.");
            DataRow setup = NORMStartOfYearSetup.Setup(id);
            if (NORMHelper.Str(setup, "EntityCode") != EntityCode()) throw new UnauthorizedAccessException();
            return id;
        }

        private static int? ReadStartPage(FileUpload upload, TextBox input)
        {
            string value = (input.Text ?? "").Trim();
            bool isPdf = String.Equals(Path.GetExtension(upload.FileName), ".pdf", StringComparison.OrdinalIgnoreCase);
            if (value.Length == 0)
            {
                if (isPdf) throw new InvalidDataException("Enter the PDF page where the financial-statement tables commence.");
                return null;
            }
            int page;
            if (!Int32.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out page) || page < 1 || page > 9999)
                throw new InvalidDataException("Enter a valid PDF start page between 1 and 9999.");
            return page;
        }

        private int ReadYear()
        {
            string text = (CurrentFinancialYear.Text ?? "").Trim();
            int year;
            if (!Regex.IsMatch(text, "^[0-9]{4}$") || !Int32.TryParse(text, out year) || year < 1900 || year > 2999)
                throw new InvalidDataException("Enter the financial year as exactly four digits, for example 2025.");
            return year;
        }

        protected override void OnPreRender(EventArgs e)
        {
            if (InstallPanel.Visible) { base.OnPreRender(e); return; }
            try
            {
                EntityCode();
                PriorDocumentHtml = Convert.ToString(ViewState["PriorHtml"]);
                BudgetDocumentHtml = Convert.ToString(ViewState["BudgetHtml"]);
                FigurePreviewHtml = Convert.ToString(ViewState["FiguresHtml"]);
            }
            catch (Exception error)
            {
                PriorDocumentHtml = BudgetDocumentHtml = FigurePreviewHtml = "";
                ReportingName.Text = ""; CurrentFinancialYear.Text = "";
                SetupSelection.Items.Clear(); EntitySelection.Items.Clear(); ViewState.Clear();
                SaveYearButton.Enabled = SaveNameButton.Enabled = UploadPriorButton.Enabled = UploadBudgetButton.Enabled = false;
                ShowError(error);
            }
            try { RenderProfile(); } catch (Exception error) { ShowError(error); }
            RegisterNote = Convert.ToString(ViewState["RegisterNote"] ?? "");
            CurrentYearDisplay = Convert.ToString(ViewState["CurrentDisplay"] ?? "—");
            PriorYearDisplay = Convert.ToString(ViewState["PriorDisplay"] ?? "—");
            base.OnPreRender(e);
        }

        private void BuildDisplay()
        {
            CheckEntityState();
            PriorDocumentHtml = BudgetDocumentHtml = FigurePreviewHtml = "";
            int setupId;
            bool selected = Int32.TryParse(SetupSelection.SelectedValue, out setupId) && setupId > 0;
            UploadPriorButton.Enabled = UploadBudgetButton.Enabled = SaveNameButton.Enabled = selected;
            if (!selected) { ReportingName.Text = ""; ViewState["PriorHtml"] = ViewState["BudgetHtml"] = ViewState["FiguresHtml"] = ""; return; }
            DataRow setup = NORMStartOfYearSetup.Setup(setupId);
            if (NORMHelper.Str(setup, "EntityCode") != EntityCode()) throw new UnauthorizedAccessException();
            ViewState["SetupId"] = setupId;
            ViewState["SetupUpdated"] = Convert.ToDateTime(setup["UpdatedUtc"]);
            ReportingName.Text = NORMStartOfYearSetup.ReportingName(setupId);
            ViewState["Name"] = ReportingName.Text;
            DataTable documents = NORMStartOfYearSetup.LoadDocuments(setupId);
            PriorDocumentHtml = BuildDocumentStatus(documents, NORMStartOfYearSetup.PriorDocumentType);
            BudgetDocumentHtml = BuildDocumentStatus(documents, NORMStartOfYearSetup.BudgetDocumentType);
            FigurePreviewHtml = BuildFigurePreview(NORMStartOfYearSetup.LoadFigures(setupId));
            ViewState["PriorHtml"] = PriorDocumentHtml; ViewState["BudgetHtml"] = BudgetDocumentHtml; ViewState["FiguresHtml"] = FigurePreviewHtml;
        }

        private string BuildDocumentStatus(DataTable documents, string type)
        {
            StringBuilder html = new StringBuilder();
            ViewState[type] = 0L;
            foreach (DataRow row in documents.Rows)
            {
                if (!String.Equals(NORMHelper.Str(row, "DocumentTypeCode"), type, StringComparison.Ordinal)) continue;
                bool superseded = Convert.ToBoolean(row["IsDeactivated"]);
                long id = NORMHelper.Long(row, "YearSetupDocumentId");
                if (!superseded) ViewState[type] = id;
                html.Append("<div class=\"norm-year-document-status\"><strong>").Append(Enc(NORMHelper.Str(row, "SourceFileName")))
                    .Append("</strong><small>Document #").Append(id).Append(superseded ? " · Superseded · " : " · Current · ")
                    .Append(Enc(NORMHelper.Str(row, "ExtractionStatus"))).Append(" · ")
                    .Append(NORMHelper.Long(row, "SourceFileBytes")).Append(" bytes</small><p>")
                    .Append(Enc(NORMHelper.Str(row, "ExtractionDetail"))).Append("</p><small>SHA-256 ")
                    .Append(Enc(NORMHelper.Str(row, "SourceFileHash"))).Append("</small><p><a href=\"NORM_YearSetupDocument.ashx?document=")
                    .Append(id).Append("\">Download original</a></p></div>");
            }
            return html.Length == 0 ? "<p>No source document retained for this selected year.</p>" : html.ToString();
        }

        private string BuildFigurePreview(DataTable figures)
        {
            if (figures.Rows.Count == 0)
                return "<div class=\"norm-year-figure-empty\"><strong>No figures extracted yet</strong><p>Load one or both source documents. NORM will scan the entire file and show every automatically mapped figure here.</p></div>";
            StringBuilder html = new StringBuilder("<div class=\"norm-year-figure-summary\"><strong>");
            html.Append(figures.Rows.Count.ToString("N0")).Append("</strong><span>high-confidence figures linked to retained source locations</span></div>");
            html.Append("<div class=\"norm-workflow-table norm-year-figure-table\"><table><thead><tr><th>Source</th><th>Statement</th><th>Mapped line</th><th>Figure</th><th>Locator</th><th>Confidence</th></tr></thead><tbody>");
            for (int i = 0; i < figures.Rows.Count; i++)
            {
                DataRow row = figures.Rows[i];
                html.Append("<tr><td><small>").Append(Enc(NORMHelper.Str(row, "FigureType") == "PriorActual" ? "Comparative" : "Original Budget"))
                    .Append("</small><strong>").Append(Enc(NORMHelper.Str(row, "SourceFileName"))).Append("</strong></td><td>")
                    .Append(Enc(StatementName(NORMHelper.Str(row, "StatementCode")))).Append("</td><td><small>")
                    .Append(Enc(NORMHelper.Str(row, "LineCode"))).Append("</small><strong>").Append(Enc(NORMHelper.Str(row, "LineLabel")))
                    .Append("</strong></td><td class=\"norm-amount\">").Append(NORMHelper.Dec(row, "Amount").ToString("N0"))
                    .Append("</td><td>").Append(Enc(NORMHelper.Str(row, "SourceLocator"))).Append("</td><td><span class=\"norm-chip\">")
                    .Append(NORMHelper.Dec(row, "MatchConfidence").ToString("N0")).Append("%</span></td></tr>");
            }
            html.Append("</tbody></table></div>");
            return html.ToString();
        }

        private string EntityCode()
        {
            string entity = EntitySelection.SelectedValue;
            NORMHelper.RequireEntityAccess(entity);
            return entity;
        }

        private static string StatementName(string code)
        {
            switch (code) { case "SOCI": return "Comprehensive income"; case "SOFP": return "Financial position"; case "SOCE": return "Changes in equity"; case "CASH": return "Cash flow"; default: return code; }
        }

        private void ShowMessage(string html) { MessagePanel.Visible = true; MessageText.Text = html; }
        private void ShowError(Exception error)
        {
            string message = NORMErrorHandling.UserMessage(error, HttpContext.Current, "YearSetup");
            if (error is UnauthorizedAccessException) { message = "You do not have access to this entity's Year Setup."; }
            ErrorPanel.Visible = true; ErrorText.Text = "<span>" + Enc(message) + "</span>";
        }
        private void ClearMessages() { MessagePanel.Visible = false; ErrorPanel.Visible = false; }
        private static string Enc(string value) { return HttpUtility.HtmlEncode(value ?? ""); }
    }
}
