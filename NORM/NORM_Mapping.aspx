<%@ Page Language="C#" AutoEventWireup="true" CodeFile="NORM_Mapping.aspx.cs" Inherits="CPlatform.NORM.NORM_Mapping" %>
<!doctype html>
<html lang="en-AU">
<head runat="server">
    <meta charset="utf-8" /><meta name="viewport" content="width=device-width,initial-scale=1" />
    <title>NORM - Edit mapping workbook</title>
    <link rel="stylesheet" href="../css/norm.css?v=20261218-1" /><link rel="stylesheet" href="../css/norm-mapping.css" /><link rel="stylesheet" href="../css/norm-mapping-simplified.css" />
</head>
<body class="norm-page">
<form id="form1" runat="server" enctype="multipart/form-data">
    <header class="norm-topbar">
        <a class="norm-brand" href="NORM_Workspace.aspx<%= ReturnQuery %>"><span class="norm-brand-mark">N</span><span><strong>NORM</strong><small>Mapping control</small></span></a>
        <nav class="norm-top-actions"><a href="NORM_Workspace.aspx<%= ReturnQuery %>">Control Centre</a><a href="NORM_Import.aspx">Import TB</a><a href="<%= ReturnQuery.Length == 0 ? "NORM_Workspace.aspx#configuration" : "NORM_Statements.aspx" + ReturnQuery %>">Statements</a><a href="NORM_Help.aspx">Help</a><span class="norm-chip norm-env"><%= Server.HtmlEncode(CurrentEnvironment) %></span><span class="norm-user"><%= Server.HtmlEncode(CurrentUser) %></span></nav>
    </header>
    <%= NORMWorkflow.StepBar(NORMWorkflow.Mapping, CurrentReleaseId, 0) %>
    <main class="norm-mapping-shell">
        <section class="norm-mapping-hero">
            <div><span class="norm-kicker">Account mapping</span><h1>Edit mapping workbook</h1><p>Select the agency and financial year, then edit the mappings on screen, or download the workbook and make your changes in Excel.</p></div>
            <aside class="norm-unmapped-callout"><strong><%= UnmappedAccountCount %></strong><span><%= UnmappedAccountLabel %></span><small>Each G/L account is counted once across the applicable trial balances.</small></aside>
        </section>
        <asp:Panel ID="MessagePanel" runat="server" Visible="false" CssClass="norm-alert"><strong><asp:Literal ID="MessageTitle" runat="server" /></strong><asp:Literal ID="MessageText" runat="server" /></asp:Panel>
        <section class="norm-mapping-card">
            <asp:Label runat="server" AssociatedControlID="MappingContextList" Text="Agency and financial year" />
            <asp:DropDownList ID="MappingContextList" runat="server" CssClass="norm-input" AutoPostBack="true" OnSelectedIndexChanged="MappingContextList_Changed" />
            <asp:Panel ID="BlankWorkbookPanel" runat="server" Visible="false">
                <p>Download a blank workbook, or open a mapping draft for the selected agency and year.</p>
                <a class="norm-button" href="NORM_MappingWorkbook.ashx?blank=1">Download blank workbook</a>
                <asp:Button ID="CreateInitialDraftButton" runat="server" Text="Create initial mapping draft" CssClass="norm-button" Visible="false" OnClick="CreateInitialDraftButton_Click" />
            </asp:Panel>
        </section>

        <asp:Panel ID="WorkflowPanel" runat="server" Visible="false">
            <section class="norm-mapping-card norm-mapping-workbook">
                <header><div><span class="norm-kicker">Working workbook</span><h2>Edit mapping workbook</h2><p>The workbook starts with the saved mapping. Add retained trial-balance accounts as needed.</p></div><asp:HyperLink ID="DownloadWorkbookLink" runat="server" CssClass="norm-button norm-button-dark">Download editable workbook</asp:HyperLink></header>
                <div class="norm-release-summary norm-release-summary-compact"><%= ReleaseSummaryHtml %></div>
                <% if (NarrativeEditorUrl.Length > 0) { %><a href="<%= Server.HtmlEncode(NarrativeEditorUrl) %>">Disclosures and accounting policies</a><% } %>
                <div class="norm-mapping-guidance"><strong>Keep existing G/L accounts and enter a reason for each mapping change</strong><span>Account type</span><span>Face statement line code</span><span>Note sub-line</span><span>Cash-flow class</span><span>Change reason</span></div>
                <asp:Panel ID="UploadPanel" runat="server">
                    <div class="norm-upload-row"><div><label for="MappingFile">Upload completed mapping workbook</label><asp:FileUpload ID="MappingFile" runat="server" CssClass="norm-file-input" accept=".xlsx" /><small>The full workbook is checked before any account is changed. Proposed face codes in an initial draft require a statement template before approval.</small></div><asp:Button ID="ApplyWorkbookButton" runat="server" Text="Upload and validate workbook" CssClass="norm-button" OnClick="ApplyWorkbookButton_Click" /></div>
                </asp:Panel>
            </section>

            <asp:Panel ID="EditorPanel" runat="server" Visible="false" CssClass="norm-mapping-card norm-mapping-editor">
                <header><div><span class="norm-kicker">On-screen editor</span><h2>Edit mappings on screen</h2><p>Accounts in the uploaded trial balance that have no mapping are listed first, with their code, description and balance filled in. Choose the reporting and cash-flow classifications, give a reason for each changed row, then save. The same checks and audit trail apply as for the Excel workbook.</p></div><span class="norm-chip"><%= EditorUnmappedLabel %></span></header>
                <div class="norm-editor-tools"><input type="search" id="normEditorFilter" class="norm-input" placeholder="Filter by G/L code, description or classification" aria-label="Filter mapping rows" /><label><input type="checkbox" id="normEditorChangedOnly" /> Show unmapped and changed rows only</label></div>
                <div class="norm-impact-table norm-editor-table"><%= EditorHtml %></div>
                <div class="norm-form-actions"><asp:Button ID="SaveEditorButton" runat="server" Text="Save mapping changes" CssClass="norm-button norm-button-dark" OnClick="SaveEditorButton_Click" /><small class="norm-muted">Only changed rows are saved. Each changed row needs a reason of at least 5 characters.</small></div>
            </asp:Panel>

            <asp:Panel ID="EmployeeCategoriesPanel" runat="server" Visible="false" CssClass="norm-mapping-card">
                <h2><%= CategoryHeading %></h2>
                <p>Use a stable key from the list to edit a detail classification. Mapping descriptions help Preparers choose a classification. Reporting statement labels appear in the financial statements. Cash-flow reference labels are fixed to the source wording.</p>
                <asp:Label runat="server" AssociatedControlID="EmployeeCategoryKey" Text="Stable key" />
                <asp:TextBox ID="EmployeeCategoryKey" runat="server" CssClass="norm-input" MaxLength="120" />
                <asp:Label runat="server" AssociatedControlID="EmployeeMappingDescription" Text="Mapping Description" />
                <asp:TextBox ID="EmployeeMappingDescription" runat="server" CssClass="norm-input" MaxLength="240" />
                <asp:Label runat="server" AssociatedControlID="EmployeeCategoryLabel" Text="Statement Label" />
                <asp:TextBox ID="EmployeeCategoryLabel" runat="server" CssClass="norm-input" MaxLength="240" />
                <div class="norm-form-actions">
                    <asp:Button ID="SaveMappingDescriptionButton" runat="server" Text="Save Mapping Description" CssClass="norm-button" OnClick="ClassificationTextButton_Click" />
                    <asp:Button ID="SaveStatementLabelButton" runat="server" Text="Save Statement Label" CssClass="norm-button" OnClick="ClassificationTextButton_Click" />
                </div>
                <asp:Panel ID="CategoryStructurePanel" runat="server" Visible="false">
                    <asp:Label runat="server" AssociatedControlID="EmployeeParent" Text="Parent" />
                    <asp:DropDownList ID="EmployeeParent" runat="server" CssClass="norm-input" />
                    <div class="norm-form-actions">
                        <asp:Button ID="SaveEmployeeCategoryButton" runat="server" Text="Save category" CssClass="norm-button" OnClick="EmployeeCategoryButton_Click" />
                        <asp:Button ID="DeactivateEmployeeCategoryButton" runat="server" Text="Deactivate category" CssClass="norm-button" OnClick="EmployeeCategoryButton_Click" />
                    </div>
                </asp:Panel>
                <div class="norm-impact-table"><%= EmployeeCategoriesHtml %></div>
            </asp:Panel>

            <section class="norm-mapping-card">
                <header><div><span class="norm-kicker">Validation</span><h2>Validation and financial impact</h2></div><span class="norm-chip"><%= ValidationStatus %></span></header>
                <%= ValidationHtml %>
                <div class="norm-impact-table"><%= ImpactHtml %></div>
            </section>

            <section class="norm-mapping-grid">
                <article class="norm-mapping-card">
                    <span class="norm-kicker">Controlled approval</span><h2>Review and approve</h2><p>Approval locks the mapping content and records the reviewer, approver, timestamp and content fingerprint.</p>
                    <asp:Panel ID="ApprovalPanel" runat="server"><asp:CheckBox ID="WarningsAcknowledged" runat="server" Text=" I have reviewed and acknowledge the listed warnings" /><div class="norm-form-actions"><asp:Button ID="ApproveButton" runat="server" Text="Approve immutable release" CssClass="norm-button" OnClick="ApproveButton_Click" /></div></asp:Panel>
                    <asp:Literal ID="ApprovalNote" runat="server" />
                </article>
                <article class="norm-mapping-card">
                    <span id="norm-calculate"></span><asp:Panel ID="DraftReviewPanel" runat="server" Visible="false">
                        <span class="norm-kicker">Draft review</span><h2>Calculate with draft mappings</h2>
                        <p>Review both years and their unmapped source amounts using this draft and the retained trial balances.</p>
                        <asp:Button ID="DraftReviewButton" runat="server" Text="Calculate draft for review" CssClass="norm-button norm-button-dark" OnClick="DraftReviewButton_Click" />
                    </asp:Panel>
                    <asp:Panel ID="RecalculatePanel" runat="server">
                        <span class="norm-kicker">Apply approved mapping</span><h2>Recalculate the retained TB</h2>
                        <p>Calculate statements under the approved mapping version using the retained source.</p>
                        <asp:Button ID="RecalculateButton" runat="server" Text="Recalculate latest trial balance" CssClass="norm-button norm-button-dark" OnClick="RecalculateButton_Click" />
                    </asp:Panel>
                    <asp:Literal ID="RecalculateNote" runat="server" />
                </article>
            </section>

            <section class="norm-mapping-card"><header><div><span class="norm-kicker">Audit evidence</span><h2>Who changed what, when and why</h2></div></header><%= AuditHtml %></section>
        </asp:Panel>
    </main>
</form>
<script src="../js/norm-mapping-editor.js"></script>
</body></html>
