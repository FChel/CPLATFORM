<%@ Page Language="C#" AutoEventWireup="true" CodeFile="NORM_Statements.aspx.cs" Inherits="CPlatform.NORM.NORM_Statements" %>
<!doctype html>
<html lang="en-AU">
<head runat="server">
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1" />
    <title>NORM - Financial statements</title>
    <link rel="stylesheet" href="../css/norm.css?v=20260915-2" />
    <% if (ReconciliationRequested) { %>
    <style>
        .norm-reconciliation .norm-statement-shell { grid-template-columns: minmax(0, 1fr); }
        .norm-reconciliation .norm-viewbar, .norm-reconciliation .norm-status-legend,
        .norm-reconciliation .norm-rail-heading:first-child, .norm-reconciliation .norm-statement-nav { display: none; }
        .norm-reconciliation .norm-document { max-width: 1120px; margin-inline: auto; }
        .norm-reconciliation .norm-document-wrap { grid-row: 1; }
        .norm-reconciliation .norm-rail, .norm-reconciliation .norm-assurance {
            position: static; height: auto; max-width: 1120px; width: 100%; margin-inline: auto;
        }
        .norm-reconciliation .norm-table-scroll { overflow-x: auto; }
        .norm-reconcile-table { min-width: 650px; }
        .norm-reconcile-table thead tr:first-child th:first-child { width: 30%; }
        .norm-reconcile-table thead tr:nth-child(2) th { width: 10%; text-align: right; }
        .norm-reconcile-table .norm-amount { white-space: nowrap; }
        .norm-reconcile-table .norm-difference { font-weight: 700; background: #fff0d7; color: #603500; }
        .norm-note-reconcile .subtotal > * { font-weight: 650; }
        .norm-accounting-controls { margin: 16px 0; padding: 14px; border: 1px solid #d4dce0; border-radius: 8px; }
        .norm-accounting-controls summary { cursor: pointer; font-weight: 700; }
        .norm-accounting-controls label { display: inline-flex; flex-direction: column; gap: 4px; margin: 6px 12px 6px 0; max-width: 100%; }
        .norm-accounting-controls input, .norm-accounting-controls select { max-width: 100%; padding: 6px; }
        .norm-accounting-controls #directMapTarget, .norm-accounting-controls #journalDescription { width: min(34rem, 100%); }
        .norm-accounting-controls button { margin: 6px 6px 6px 0; }
        .norm-accounting-controls .norm-journal-line { display: flex; flex-wrap: wrap; align-items: end; }
        .norm-accounting-controls .norm-journal-line input[type=number] { max-width: 125px; }
        .norm-accounting-controls [role=alert] { color: #8b211e; font-weight: 700; }
    </style>
    <% } %>
</head>
<body class="norm-page norm-statements-page<%= ReconciliationRequested ? " norm-reconciliation" : "" %>">
<form id="form1" runat="server">
    <header class="norm-topbar">
        <a class="norm-brand" href="NORM_Statements.aspx" aria-label="NORM statements home">
            <span class="norm-brand-mark">N</span>
            <span><strong>NORM</strong><small>Notes, Output, Reporting and Mapping</small></span>
        </a>
        <nav class="norm-top-actions" aria-label="NORM actions">
            <span class="norm-chip" id="metaRelease">Configuration</span>
            <span class="norm-chip norm-env"><%= Server.HtmlEncode(CurrentEnvironment) %></span>
            <a href="../Default.aspx">FinHub</a>
            <a href="NORM_Help.aspx">Help</a>
            <% if (CanPrepare) { %>
                <a href="NORM_Workspace.aspx">Preparer workspace</a>
                <% if (IsDraftReview) { %>
                    <a href="NORM_Mapping.aspx?release=<%= selectedReleaseId %><%= ReconciliationRequested ? "&amp;reconcile=soci" : "" %>">Return to mapping draft</a>
                    <% if (ReconciliationRequested) { %><a href="NORM_Statements.aspx?run=<%= selectedRunId %>">Full draft statements</a><% } %>
                <% } else { %>
                    <a href="NORM_Reporting.aspx?run=<%= selectedRunId %>">Reporting framework</a>
                <% } %>
                <% if (!ReconciliationRequested) { %>
                    <% if (selectedRunId > 0) { %>
                        <a href="NORM_Reporting.aspx?run=<%= selectedRunId %>&amp;evidence=1">Disclosure checks and evidence</a>
                    <% } %>
                    <a class="norm-button norm-button-small norm-button-statement-action" href="NORM_Import.aspx">Import trial balance</a>
                <% } %>
            <% } %>
            <button type="button" id="printStatements" class="norm-button norm-button-small norm-button-quiet norm-button-statement-action">Print</button>
            <a id="excelExportLink" class="norm-button norm-button-small norm-button-quiet norm-button-statement-action" href="#" hidden>Excel statements</a>
            <a id="mappingExportLink" class="norm-button norm-button-small norm-button-quiet norm-button-statement-action" href="#" hidden>Excel mapping</a>
            <a id="wordExportLink" class="norm-button norm-button-small norm-button-quiet norm-button-statement-action" href="#" hidden>Editable Word</a>
            <a id="reviewPackLink" class="norm-button norm-button-small norm-button-statement-action norm-review-pack-button" href="#" hidden>Download review pack</a>
        </nav>
    </header>

    <main id="normApp" class="norm-statement-shell" aria-live="polite">
        <aside class="norm-rail" aria-label="Statement set">
            <div class="norm-rail-heading">Statement set</div>
            <div id="statementNav" class="norm-statement-nav"></div>
            <div class="norm-rail-heading norm-rail-heading-spaced">Reporting profile</div>
            <div id="profileSummary" class="norm-profile-summary"></div>
            <div class="norm-rail-heading norm-rail-heading-spaced">Evidence</div>
            <button type="button" id="unmappedButton" class="norm-unmapped-button"></button>
            <button type="button" id="priorUnmappedButton" class="norm-unmapped-button" hidden></button>
            <div class="norm-run-stamp">
                <span>Calculation run</span>
                <strong id="metaRun">-</strong>
                <small id="metaFingerprint">-</small>
            </div>
        </aside>

        <section class="norm-document-wrap">
            <div class="norm-viewbar" role="group" aria-label="Statement view">
                <div><strong>Statement view</strong><span><%= IsDraftReview ? "Draft figures and assurance checks" : "Preparation evidence or clean publication presentation" %></span></div>
                <div><button type="button" id="preparationView" class="active">Preparation</button><button type="button" id="publicationView">Publication</button></div>
            </div>
            <div class="norm-status-legend"><span><i class="tied"></i>Tied to published baseline</span><span><i class="close"></i>Within tolerance</span><span><i class="variance"></i>Review variance</span><span><i class="mapped"></i>Mapped TB result</span></div>
            <div id="testBanner" class="norm-test-banner" hidden>
                <strong>Deliberate test break</strong>
                <span>This is a child copy created to prove that NORM catches an out-of-balance trial balance.</span>
            </div>
            <% if (IsDraftReview) { %>
                <div class="norm-test-banner">
                    <strong>Incomplete statements · draft mapping review</strong>
                    <span>Check the unmapped source rows and assurance results before preparing the approved calculation.</span>
                </div>
            <% } %>
            <div id="runReadiness" class="norm-readiness" hidden></div>
            <% if (ReconciliationRequested && selectedRunId == 0) { %>
                <div id="reconciliationUnavailable" class="norm-readiness"><% if (Response.StatusCode == 403) { %>The NIHRACS FY2026 Departmental draft is unavailable.
                <% } else { %>No current NIHRACS FY2026 Departmental calculation is available. <a href="NORM_Mapping.aspx?reconcile=soci">Open Mapping and calculate a draft for review.</a><% } %></div>
            <% } %>
            <% if (AccountingMessage.Length > 0) { %><div class="norm-readiness" role="alert"><%= Server.HtmlEncode(AccountingMessage) %></div><% } %>
            <article id="statementDocument" class="norm-document"></article>
        </section>

        <aside class="norm-assurance" aria-label="Assurance checks">
            <div class="norm-assurance-head">
                <span>Assurance</span>
                <strong id="validationScore">-</strong>
            </div>
            <div id="validationList" class="norm-validation-list"></div>
            <div id="comparisonSummary" class="norm-comparison-summary"></div>
            <div id="disclosureProgress" class="norm-disclosure-progress"></div>
            <div class="norm-coverage">
                <div><span>Mapped by value</span><strong id="coverageValue">-</strong></div>
                <div class="norm-meter"><i id="coverageBar"></i></div>
            </div>
        </aside>
    </main>

    <div id="traceScrim" class="norm-scrim" hidden></div>
    <aside id="traceDrawer" class="norm-trace" aria-hidden="true" aria-label="Figure derivation"></aside>
    <section id="printReview" class="norm-print-review" role="dialog" aria-modal="true" aria-labelledby="printReviewTitle" hidden>
        <div>
            <span class="norm-kicker">Controlled publication check</span>
            <h2 id="printReviewTitle">Review before printing</h2>
            <p id="printReviewSummary"></p>
            <div id="printReviewIssues" class="norm-print-review-issues"></div>
            <div class="norm-print-review-actions">
                <button type="button" id="cancelPrint" class="norm-button norm-button-quiet">Return to assurance</button>
                <button type="button" id="confirmPrint" class="norm-button">Print controlled draft</button>
            </div>
        </div>
    </section>
    <div id="printBook" class="norm-print-book" aria-hidden="true"></div>

    <script>window.NORM_DATA = <%= NormDataJson %>;</script>
    <script src="../js/norm.js?v=20261209-3"></script>
</form>
</body>
</html>
