<%@ Page Language="C#" AutoEventWireup="true" CodeFile="NORM_Help.aspx.cs" Inherits="CPlatform.NORM.NORM_Help" %>
<!doctype html>
<html lang="en-AU">
<head runat="server">
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1" />
    <title>NORM - Help and control guide</title>
    <link rel="stylesheet" href="../css/norm.css?v=20261218-4" />
</head>
<body class="norm-page">
<form id="form1" runat="server">
    <header class="norm-topbar">
        <a class="norm-brand" href="NORM_Statements.aspx"><span class="norm-brand-mark">N</span><span><strong>NORM</strong><small>Help and control guide</small></span></a>
        <nav class="norm-top-actions" aria-label="NORM actions">
            <a href="../Default.aspx">FinHub</a>
            <a href="NORM_Statements.aspx">Statements</a>
            <% if (CanPrepare) { %><a href="NORM_Workspace.aspx">Workspace</a><a href="NORM_Reporting.aspx">Reporting framework</a><% } %>
            <span class="norm-chip norm-env"><%= Server.HtmlEncode(CurrentEnvironment) %></span>
        </nav>
    </header>
    <main class="norm-help-shell">
        <section class="norm-help-hero">
            <article class="norm-help-intro">
                <span class="norm-kicker">How NORM works</span>
                <h1>Fast preparation. Visible evidence. Accounting stays in control.</h1>
                <p>NORM replaces the repetitive spreadsheet assembly process with a controlled reporting cycle. It retains the original source, applies an approved mapping release and entity reporting profile, generates the PRIMA statement and note set, runs assurance checks and lets reviewers open every current-year figure back to its contributing G/L rows.</p>
                <div class="norm-help-path"><span>Profile</span><i>→</i><span>Import</span><i>→</i><span>Generate</span><i>→</i><span>Validate</span><i>→</i><span>Review</span><i>→</i><span>Publish</span></div>
            </article>
            <aside class="norm-help-proof">
                <span class="norm-kicker">The evidence contract</span>
                <strong>Nothing important is hidden in a workbook formula.</strong>
                <p>Each completed run binds source-file hashes, approved configuration, calculated figures, assurance results and source-row lineage with one fingerprint. A review pack replays that frozen evidence without recalculating it.</p>
            </aside>
        </section>

        <section class="norm-help-grid">
            <article class="norm-help-card">
                <span class="norm-kicker">Preparer workflow</span>
                <h2>The seven steps</h2>
                <p>The step bar at the top of every page follows these steps. A tick means the step is done; the orange <strong>Next</strong> button takes you to the following one.</p>
                <ol>
                    <li><strong>Set up year.</strong> Choose the entity and year, and load the Portfolio Budget Statements and, if available, last year's published statements.</li>
                    <li><strong>Import trial balance.</strong> NORM checks the file's structure and that it balances before accepting it.</li>
                    <li><strong>Map and fix.</strong> Every account must sit on a statement line. Fix new or wrongly mapped accounts on screen, or download and upload the Excel workbook.</li>
                    <li><strong>Calculate draft.</strong> Produce the draft statements and notes from the mapped trial balance.</li>
                    <li><strong>Notes and inputs.</strong> Review note and policy wording, budget figures and manual entries. Blocks marked draft are counted on the step.</li>
                    <li><strong>Review and approve.</strong> A reviewer checks the statements, disclosures and evidence and signs off.</li>
                    <li><strong>Publish and export.</strong> Print the statements or download the Word set and Excel workpapers.</li>
                </ol>
                <p>Everything else, such as source history, users and reconciliations, is under <strong>Advanced</strong> on the home page.</p>
                <div class="norm-help-callout"><strong>Accounting judgement is not automated.</strong><p>NORM does the assembly, arithmetic and evidence work. The entity's accounting staff approve mappings, investigate variances and sign off the result.</p></div>
            </article>

            <article class="norm-help-card">
                <span class="norm-kicker">Optional: system migration year</span>
                <h2>Two trial balances in a migration year</h2>
                <p>Most entities load one trial balance a year. Where an entity changes finance system part-way through a year, NORM accepts a controlled two-file transition: the prior system for periods 01–10 and the new system for periods 11–12. Both originals are required, independently fingerprinted and checked for the expected period ranges with no overlap or gap.</p>
                <p>The new system&rsquo;s ending balances drive the statements because its opening position already carries the year-to-date balance migrated from the prior system. Adding the prior-system file again would double count periods 01–10. In every other year the normal process is one trial-balance file.</p>
                <h3>What reviewers can retrieve</h3>
                <p>Preparer-authorised users can download each exact retained original from the statement header. Every retrieval is logged against the source-file record.</p>
            </article>

            <article class="norm-help-card">
                <span class="norm-kicker">PRIMA reporting set</span>
                <h2>Statements, notes and policy wording</h2>
                <p>The statement reader includes the Statement of Comprehensive Income, Statement of Financial Position, Statement of Changes in Equity, Cash Flow Statement and the conditional notes set. Administered schedules and specialist disclosures are activated by the entity profile.</p>
                <h3>Editable working content</h3>
                <p>Accounting-policy templates are saved against the calculation run so the reporting team can replace them with entity wording without changing approved mappings. The Word export carries figures, notes, policies and the disclosure register into an editable preparation copy.</p>
                <div class="norm-help-callout"><strong>PRIMA is a starting point, not a substitute for judgement.</strong><p>Remove immaterial or inapplicable disclosures only after the profile assessment is documented; add entity-specific information required by legislation, transactions and materiality.</p></div>
            </article>

            <article class="norm-help-card">
                <span class="norm-kicker">Figure drill-through</span>
                <h2>From statement to source</h2>
                <p>Select any current-year statement amount to open its frozen derivation. The drawer shows the mapping snapshot, note and cash-flow classification, original source amount and the contribution presented in $'000.</p>
                <h3>SAP G/L account jump</h3>
                <p>Where the row is backed by an SAP trial balance and SAP is configured, the G/L account opens SAP Fiori “Display Line Items in General Ledger” for the company code, account and fiscal year. This is the closest useful live jump for a trial-balance aggregate.</p>
                <div class="norm-help-callout"><strong>Live investigation versus frozen proof</strong><p>SAP line items may change with permissions or later postings. The retained upload, SHA-256 fingerprint and persisted NORM lineage are the evidence for the calculation run.</p></div>
            </article>

            <article class="norm-help-card">
                <span class="norm-kicker">Mapping control</span>
                <h2>Change an account mapping safely</h2>
                <ol>
                    <li>Open <strong>Account mapping</strong> from the Control Centre and create a draft from the current approved release.</li>
                    <li>Download the editable workbook and use its controlled account-type and face-line lists.</li>
                    <li>Enter a reason for every changed account, then upload the complete workbook.</li>
                    <li>Review blocking validation, unmapped-account warnings and the financial impact against the retained TB.</li>
                    <li>A NORM administrator approves and locks the release.</li>
                    <li>Recalculate the retained TB to create a new run; the earlier run and its mapping snapshot do not change.</li>
                </ol>
                <div class="norm-help-callout"><strong>The mapping export from a completed run remains read-only evidence.</strong><p>Use the mapping-management workbook for changes. Completed-run exports always show exactly what that historical calculation used.</p></div>
            </article>

            <article class="norm-help-card">
                <span class="norm-kicker">Assurance</span>
                <h2>What the control panel means</h2>
                <ul>
                    <li><strong>Blocking:</strong> the run is not ready for accounting sign-off.</li>
                    <li><strong>Warning:</strong> the result can be reviewed, but an item needs explicit attention.</li>
                    <li><strong>Mapping coverage:</strong> shows how much source value is classified by the approved release.</li>
                    <li><strong>Audited comparison:</strong> highlights FY2025 differences; audited values never replace calculated results.</li>
                    <li><strong>Break test:</strong> creates a separate child import with a deliberate imbalance so the control response can be demonstrated safely.</li>
                </ul>
            </article>
        </section>

        <section class="norm-help-footer">
            <p>Configuration owners: keep SAP host settings, preparer access and the approved mapping release current before each reporting cycle.</p>
            <a href="NORM_Statements.aspx">Return to statements →</a>
        </section>
    </main>
</form>
</body>
</html>
