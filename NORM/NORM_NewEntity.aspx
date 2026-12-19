<%@ Page Language="C#" AutoEventWireup="true" CodeFile="NORM_NewEntity.aspx.cs" Inherits="CPlatform.NORM.NORM_NewEntity" %>
<!doctype html>
<html lang="en-AU">
<head runat="server">
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1" />
    <title>NORM - Set up a new entity</title>
    <link rel="stylesheet" href="../css/norm.css?v=20261219-3" />
</head>
<body class="norm-page">
<form id="form1" runat="server">
    <header class="norm-topbar">
        <a class="norm-brand" href="NORM_Workspace.aspx"><span class="norm-brand-mark">N</span><span><strong>NORM</strong><small>New entity</small></span></a>
        <nav class="norm-top-actions"><a href="NORM_Workspace.aspx">Home</a><a href="../Default.aspx">FinHub</a><a href="NORM_YearSetup.aspx">Set up year</a><a href="NORM_Help.aspx">Help</a><span class="norm-chip norm-env"><%= Server.HtmlEncode(CurrentEnvironment) %></span><span class="norm-user"><%= Server.HtmlEncode(CurrentUser) %></span></nav>
    </header>
    <main class="norm-year-setup-shell">
        <section class="norm-year-setup-hero">
            <div><span class="norm-kicker">Start here</span><h1>Set up a new entity</h1><p>Choose the entity from the Commonwealth register. NORM proposes what it must prepare from the Financial Reporting Rule and the Portfolio Budget Statements. Check it, then create the entity and go straight to its year set-up.</p></div>
            <aside><span>Register</span><strong><%= RegisterCount %></strong><small>Commonwealth entities and companies<br />Finance flipchart, 1 Dec 2026</small></aside>
        </section>

        <asp:Panel ID="ErrorPanel" runat="server" CssClass="norm-alert norm-alert-error" Visible="false"><strong>The entity was not created</strong><asp:Literal ID="ErrorText" runat="server" /></asp:Panel>

        <section class="norm-year-setup-panel">
            <header><div><span class="norm-step">1</span><div><span class="norm-kicker">Entity</span><h2>Find the entity</h2></div></div><p>Pick the portfolio, then the entity. Entities already in NORM are marked.</p></header>
            <div class="norm-ne-grid">
                <label><span>Portfolio</span><select id="nePortfolio" class="norm-input"></select></label>
                <label><span>Entity</span><select id="neEntity" name="neEntity" class="norm-input" disabled="disabled"><option value="">Choose a portfolio first</option></select></label>
            </div>
            <p id="neExisting" class="norm-ep-check norm-ep-check-warn" hidden></p>
        </section>

        <section class="norm-year-setup-panel" id="neProfilePanel" hidden>
            <header><div><span class="norm-step">2</span><div><span class="norm-kicker">Reporting profile</span><h2>What it must prepare</h2></div></div><p>Proposed from the rules. Change a setting only if you know better, and say why.</p></header>
            <div class="norm-ep-grid">
                <div class="norm-ep-card">
                    <div class="norm-ep-status">Proposed</div>
                    <strong class="norm-passport" id="nePassport"></strong>
                    <p class="norm-ep-name" id="neName"></p>
                    <span class="norm-kicker">Why</span>
                    <ul class="norm-ep-why" id="neWhy"></ul>
                </div>
                <div class="norm-ep-form">
                    <label><span>Entity type</span><select id="neType" name="neType" class="norm-input"><option value="NCE">Non-corporate Commonwealth entity (NCE)</option><option value="CCE">Corporate Commonwealth entity (CCE)</option><option value="COMPANY">Commonwealth company</option></select></label>
                    <label><span>Reporting tier</span><select id="neTier" name="neTier" class="norm-input"><option value="2">Tier 2: Simplified Disclosures</option><option value="1">Tier 1: full disclosures</option></select></label>
                    <label><span>Administered items</span><select id="neAdmin" name="neAdmin" class="norm-input"><option value="0">No administered items</option><option value="1">Has administered items</option></select></label>
                    <label id="neReasonWrap" hidden><span>Reason for the change</span><input id="neReason" name="neReason" class="norm-input" maxlength="400" placeholder="Required when you change a proposed setting" /></label>
                </div>
            </div>
            <div class="norm-pack-details"><strong>What this entity will prepare</strong><div class="norm-pack" id="nePack"></div></div>
        </section>

        <section class="norm-year-setup-panel" id="neCreatePanel" hidden>
            <header><div><span class="norm-step">3</span><div><span class="norm-kicker">Create</span><h2>Code and first year</h2></div></div><p>The short code appears on every screen and file. The first year is the year you will prepare first.</p></header>
            <div class="norm-ne-grid norm-ne-grid-3">
                <label><span>Short code</span><input id="neCode" name="neCode" class="norm-input" maxlength="20" autocomplete="off" /></label>
                <label><span>First financial year</span><input id="neYear" name="neYear" class="norm-input" maxlength="4" inputmode="numeric" value="<%= DefaultYear %>" /></label>
                <asp:Button ID="CreateButton" runat="server" Text="Create entity and continue" CssClass="norm-button norm-button-dark" OnClick="CreateButton_Click" />
            </div>
            <input type="hidden" id="neName2" name="neName" />
        </section>
    </main>
    <script>
    (function () {
        var register = <%= RegisterJson %>;
        var existing = <%= ExistingJson %>;
        var portfolio = document.getElementById('nePortfolio'), entity = document.getElementById('neEntity');
        var current = null;
        function el(id) { return document.getElementById(id); }
        function opt(sel, value, text) { var o = document.createElement('option'); o.value = value; o.textContent = text; sel.appendChild(o); return o; }
        var names = []; register.forEach(function (r) { if (names.indexOf(r.p) < 0) names.push(r.p); }); names.sort();
        opt(portfolio, '', 'Choose a portfolio');
        names.forEach(function (n) { opt(portfolio, n, n); });
        portfolio.addEventListener('change', function () {
            entity.innerHTML = ''; opt(entity, '', 'Choose an entity');
            register.forEach(function (r, i) { if (r.p === portfolio.value) { var o = opt(entity, i, r.n + ' (' + r.t + ')' + (existing[r.n.toLowerCase()] ? ' - already in NORM' : '')); } });
            entity.disabled = !portfolio.value; show(null);
        });
        entity.addEventListener('change', function () { show(entity.value === '' ? null : register[+entity.value]); });
        ['neType', 'neTier', 'neAdmin'].forEach(function (id) { el(id).addEventListener('change', refresh); });
        function show(r) {
            current = r;
            el('neProfilePanel').hidden = el('neCreatePanel').hidden = !r;
            var code = r ? existing[r.n.toLowerCase()] : null;
            el('neExisting').hidden = !code;
            if (code) el('neExisting').textContent = r.n + ' is already in NORM as ' + code + '. Open it from Home or Set up year instead.';
            el('neCreatePanel').hidden = !r || !!code;
            if (!r) return;
            el('neType').value = r.t; el('neTier').value = r.tier; el('neAdmin').value = r.a;
            el('neName').textContent = r.n; el('neName2').value = r.n;
            el('neWhy').innerHTML = ''; r.why.forEach(function (w) { var li = document.createElement('li'); li.textContent = w; el('neWhy').appendChild(li); });
            el('neCode').value = r.c; el('neReason').value = '';
            refresh();
            el('neProfilePanel').scrollIntoView({ behavior: 'smooth', block: 'start' });
        }
        function refresh() {
            if (!current) return;
            var t = el('neType').value, tier = el('neTier').value, a = el('neAdmin').value === '1';
            var changed = t !== current.t || tier !== current.tier || el('neAdmin').value !== current.a;
            el('neReasonWrap').hidden = !changed;
            var parts = [t === 'COMPANY' ? 'Company' : t];
            var p = current.p.split(',')[0]; parts.push(p + ' portfolio');
            if (t !== 'COMPANY') parts.push('Tier ' + tier);
            parts.push(a ? 'Administered' : 'No administered');
            el('nePassport').textContent = parts.join(' \u00b7 ');
            var groups = [['Primary statements', ['Statement of Comprehensive Income', 'Statement of Financial Position', 'Statement of Changes in Equity', 'Cash Flow Statement', 'Budgetary reports (Original Budget)']]];
            if (a) groups.push(['Administered schedules', ['Administered Schedule of Comprehensive Income', 'Administered Schedule of Assets and Liabilities', 'Administered Reconciliation Schedule', 'Administered Cash Flow Statement', 'Administered budgetary reports']]);
            var notes = ['Overview and basis of preparation', 'Financial performance', 'Financial position, with asset movement schedules', 'People and relationships', 'Managing uncertainties', 'Other information'];
            if (t === 'NCE') notes.splice(3, 0, 'Funding: appropriations and special accounts');
            if (a) notes.push('Administered notes');
            groups.push(['Notes (' + (t === 'COMPANY' ? 'Corporations Act' : tier === '1' ? 'Tier 1, full disclosures' : 'Tier 2, Simplified Disclosures') + ')', notes]);
            var pack = el('nePack'); pack.innerHTML = '';
            groups.forEach(function (g) { var s = document.createElement('section'), h = document.createElement('h4'), ul = document.createElement('ul'); h.textContent = g[0]; s.appendChild(h); g[1].forEach(function (x) { var li = document.createElement('li'); li.textContent = x; ul.appendChild(li); }); s.appendChild(ul); pack.appendChild(s); });
        }
    })();
    </script>
</form>
</body>
</html>
