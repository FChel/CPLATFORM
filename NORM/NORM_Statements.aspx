<%@ Page Language="C#" AutoEventWireup="true" CodeFile="NORM_Statements.aspx.cs" Inherits="CPlatform.NORM.NORM_Statements" %>
<!doctype html>
<html lang="en-AU">
<head runat="server">
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1" />
    <title>NORM - Financial statements</title>
    <link rel="stylesheet" href="../css/norm.css?v=AR091c" />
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
        #journalLines, #effects { container-type:inline-size }
        #effects .norm-journal-line { display:grid; grid-template-columns:minmax(0,1fr) minmax(9rem,14rem) 8rem; align-items:end; gap:.6rem; margin:.7rem 0 }
        #cashFields label.cash-explanation { display:flex; flex-direction:row; align-items:center; gap:.5rem }
        #cashReason { width:100%; resize:vertical; font:inherit }
        @container (max-width:38rem) {
            #effects .norm-journal-line { grid-template-columns:minmax(0,1fr) 8rem; border-bottom:1px solid #d4dce0; padding-bottom:.6rem }
            #effects label:first-child { grid-column:1/-1 }
        }
        #journalLines .norm-journal-line { display:grid; grid-template-columns:minmax(0,3fr) minmax(0,2fr) repeat(2,minmax(8rem,1fr)) 8rem; align-items:end; gap:.6rem; margin:.7rem 0 }
        :is(#journalLines,#effects) label, :is(#journalLines,#effects) button { min-width:0; margin:0 }
        :is(#journalLines,#effects) select, :is(#journalLines,#effects) input { box-sizing:border-box; min-width:0; width:100%; height:2.5rem }
        :is(#journalLines,#effects) input { text-align:right; font-variant-numeric:tabular-nums }
        #journalTotals, #cashTotals { display:block; font-weight:700; margin:1rem 0; font-variant-numeric:tabular-nums }
        @container (max-width:52rem) {
            #journalLines .norm-journal-line { grid-template-columns:repeat(2,minmax(0,1fr)); border-bottom:1px solid #d4dce0; padding-bottom:.6rem }
            #journalLines button { grid-column:2 }
        }
        @container (max-width:28rem) {
            #journalLines label:nth-child(-n+2) { grid-column:1/-1 }
        }
        .norm-accounting-controls [role=alert] { color: #8b211e; font-weight: 700; }
        #reviewLinks ol {max-height:18rem;overflow:auto;line-height:1.7}
        #referenceEditor input {padding:6px}
        #referenceEditor {line-height:2.5}
        .ar-nav, #reviewLinks {max-width:1120px;margin:0 auto 12px;background:white;padding:12px}
        .ar-nav {display:flex;flex-wrap:wrap;gap:16px}
        .ar-nav a[aria-current] {font-weight:bold;color:#175c48;text-decoration-thickness:3px}
        #reviewLinks summary, .norm-reference {cursor:pointer;color:#175c48}
        .norm-reference {border:0;background:none;padding:0;text-decoration:underline dotted}
        .norm-amount .norm-status {margin-left:6px}
        .norm-amount .norm-status.unknown, .norm-status-legend i.mapped {background:#89939d}
        .norm-accounting-controls #journalDescription {width:min(50rem,100%);min-height:5em;resize:vertical;font:inherit}
        .norm-accounting-controls label.journal-description {width:100%;max-width:none}
        .norm-reconciliation .norm-document {padding:24px}
        .norm-reconciliation .norm-document-meta {margin-top:8px}
    #assetRegister {max-width:1100px;margin:auto;padding:12px;background:white}
        .ppe {border-collapse:collapse;width:100%;font-size:inherit}
        .ppe td,.ppe th {text-align:right;padding:.25em;border-bottom:1px solid #ccd6db}
        .ppe th:first-child {text-align:left}
        .ppe input {width:7em;text-align:right}
        .ppe .subtotal {font-weight:bold;background:#eef5f5}
        #assetRegister summary {cursor:pointer;font-weight:bold;padding:.6em}
    </style>
    <% } %>
    <style>
        #publicationTools {background:white;max-width:1120px;margin:0 auto;padding:10px}
        #publicationTools button {padding:8px;cursor:pointer}
        #publicationTools summary,.editText {cursor:pointer;color:#175c48;padding:.6em;font-weight:bold}
        #scope details {margin-left:1em}
        #writing {width:min(1000px,95vw);max-height:90vh;border:1px solid #becfcb} #writing::backdrop {background:#16314370} #closeWriting {float:right;position:sticky;top:0;z-index:2;padding:8px}
        .preview08 #normApp,.preview08 #scope {display:none!important}
        .preview08 #printBook {display:block!important;max-width:860px;margin:auto}
        .preview08 .norm-print-page {padding:3em;background:white;margin:1em 0}
        .preview08 .norm-print-draft {color:#812c25}
        @media print{
          body:has(#publicationTools) form> :not(#printBook),#publicationTools {display:none!important}
          body:has(#publicationTools) #printBook {display:block!important}
          #printBook .ppe {font:9pt Arial}
          #printBook tr {break-inside:avoid}
          #printBook h1 {font-size:15pt}
          #printBook h2,#printBook h3 {break-after:avoid}
        }
        #batch {padding:6px 12px}
        .stale08 #batch {position:fixed;top:var(--norm-nav-height,88px);left:0;width:100%;background:#fff0ce;z-index:9999;max-height:110px;overflow:auto}
        .stale08 {padding-top:110px}
        .stale08 .editText {display:none}
        </style>
<style>
        #validationList {display:block;max-height:none}
        .assurance-group {margin:8px 0;border-left:4px solid var(--accent);background:#fff}
        .assurance-group>summary {padding:10px;background:var(--wash);font-weight:bold;color:var(--accent)}
        .assurance-group summary, #statementDocument summary {cursor:pointer}
        #validationList .norm-validation {display:block;padding:8px 12px;overflow-wrap:anywhere}
        #validationList details details {margin:6px 0}
        .assurance-group textarea {width:100%;max-width:48rem;display:block}
        .assurance-group button, #reviewLinks button, #runReadiness button, .ar-nav button {cursor:pointer;margin:3px;padding:4px 8px}
        .assurance-group label {display:block;margin:6px 0}
        #reviewLinks li {margin-bottom:6px}
        .norm-reconciliation .norm-accounting-controls {margin:5px 0;padding:7px 10px}
        .norm-reconciliation .norm-document-head {padding-bottom:8px;margin-bottom:6px}
        .norm-reconciliation #runReadiness,.norm-reconciliation #reviewLinks,.norm-reconciliation .ar-nav {padding:6px 12px;margin-bottom:6px}
        .ar-nav {align-items:center}
        .ar-nav select {max-width:min(100%,20rem)}
        .norm-reconciliation .norm-assurance {grid-row:2;display:block}
        .norm-reconciliation .norm-document-wrap {padding:12px 14px}
        .norm-reconciliation #runReadiness {max-width:1120px}
        .norm-reconciliation .norm-document {min-height:0;padding:14px 20px}
        .norm-reconciliation .norm-document-head h1 {font-size:1.55rem;margin:5px 0}
        .norm-reconciliation .norm-document-head p {margin:3px 0}
        .norm-reconciliation .norm-document-meta {margin:4px auto}
        .norm-reconciliation .norm-document-head .norm-kicker {font-size:11px}
        .norm-reconciliation #reviewLinks:not(:has(details[open])) {display:flex;gap:4px 22px;flex-wrap:wrap}
        .norm-reconciliation .norm-table-scroll {margin-top:8px}
        .assurance-group [role=alert] {color:#922c20}
        [data-jump], [data-go] {color:#145443;background:white;border:1px solid #9cbab1;border-radius:5px}
        .norm-reconciliation .norm-document details>summary {font-size:14px}
        .norm-reconciliation #statementDocument tr:focus {outline:2px solid #408466}
    </style>
</head>
<body class="norm-page norm-statements-page<%= ReconciliationRequested ? " norm-reconciliation" : "" %>">
<form id="form1" runat="server">
    <header class="norm-topbar">
        <a class="norm-brand" href="NORM_Statements.aspx?run=<%= selectedRunId %><%= ReconciliationRequested ? "&amp;reconcile=soci" : "" %>" aria-label="NORM statements home">
            <span class="norm-brand-mark">N</span>
            <span><strong>NORM</strong><small>Notes, Output, Reporting and Mapping</small></span>
        </a>
        <nav class="norm-top-actions" aria-label="NORM actions">
            <span class="norm-chip" id="metaRelease">Configuration</span>
            <span class="norm-chip norm-env"><%= Server.HtmlEncode(CurrentEnvironment) %></span>
            <% if (!String.Equals(Request.Url.Host,"steve.localhost",StringComparison.OrdinalIgnoreCase)) { %><a href="../Default.aspx">FinHub</a><% } %>
            <a href="NORM_Help.aspx">Help</a>
            <% if (CanPrepare) { %>
                <a href="NORM_Workspace.aspx<%= selectedRunId > 0 ? "?run=" + selectedRunId : "" %>">Preparer workspace</a>
                <% if (IsDraftReview) { %>
                    <a href="NORM_Mapping.aspx?release=<%= selectedReleaseId %>&amp;run=<%= selectedRunId %><%= ReconciliationRequested ? "&amp;reconcile=soci" : "" %>">Mapping</a> <a href="NORM_Reporting.aspx?run=<%= selectedRunId %>&amp;evidence=1">Disclosures</a> <a href="NORM_ManualEntry.aspx?run=<%= selectedRunId %>">Manual Entry</a> <a href="NORM_ReportingReview.aspx?run=<%= selectedRunId %>">Submit and review</a>
                    <% if (ReconciliationRequested) { %><a href="NORM_Statements.aspx?run=<%= selectedRunId %>">Full draft statements</a><% } else if (EligibleDraft) { %><a href="NORM_Statements.aspx?run=<%= selectedRunId %>&amp;reconcile=soci">Reconcile statements</a><% } %>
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
            <div class="norm-status-legend"><span><i class="tied"></i>Tied to published baseline</span><span><i class="variance"></i>Review variance</span><span><i class="mapped"></i>No comparison</span></div>
            <div id="testBanner" class="norm-test-banner" hidden>
                <strong>Deliberate test break</strong>
                <span>This is a child copy created to prove that NORM catches an out-of-balance trial balance.</span>
            </div>
            <% if (IsDraftReview && !ReconciliationRequested) { %>
                <div class="norm-test-banner">
                    <strong>Draft statements · mapping review</strong>
                    <span>Check the unmapped source rows and assurance results before preparing the approved calculation.</span>
                </div>
            <% } %>
            <div id="runReadiness" class="norm-readiness" hidden></div>
            <% if (ReconciliationRequested && selectedRunId == 0) { %>
                <div id="reconciliationUnavailable" class="norm-readiness"><% if (Response.StatusCode == 403) { %>The draft is unavailable.
                <% } else { %>No current calculation is available. <a href="NORM_Mapping.aspx?reconcile=soci">Open Mapping and calculate a draft for review.</a><% } %></div>
            <% } %>
            <% if (AccountingMessage.Length > 0) { %><div id="accountingMessage" data-action="<%= Server.HtmlEncode(Request.Form["accountingAction"]) %>" class="norm-readiness" role="alert"><%= Server.HtmlEncode(AccountingMessage) %></div><% } %>
            <% if (ReconciliationRequested && EligibleDraft) { %>
            <nav class="ar-nav" aria-label="Compare statements">
                <a href="#soci">Income</a><a href="#sofp">Financial position</a><a href="#soce">Changes in equity</a><a href="#scf">Cash flows</a>
            </nav>
            <div id="reviewLinks"></div>
            <% } %>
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
    <script src="../js/norm-publication.js?v=AR091c"></script>
    <script src="../js/norm-narrative.js?v=AR091c"></script>
    <script src="../js/norm-word.js?v=AR091c"></script>
    <script src="../js/norm.js?v=AR091c"></script>
</form>
</body>
</html>
