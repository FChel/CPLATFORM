<%@ Page Language="C#" AutoEventWireup="true" EnableSessionState="false" CodeFile="NORM_SourceHistory.aspx.cs" Inherits="CPlatform.NORM.NORM_SourceHistoryPage" %>
<!doctype html>
<html lang="en-AU">
<head runat="server"><meta charset="utf-8" /><meta name="viewport" content="width=device-width,initial-scale=1" /><title>NORM - Source history</title><link rel="stylesheet" href="../css/norm.css?v=20261218-3" /></head>
<body class="norm-page">
    <header class="norm-topbar"><a class="norm-brand" href="NORM_Workspace.aspx"><span class="norm-brand-mark">N</span><span><strong>NORM</strong><small>Source history</small></span></a><nav class="norm-top-actions"><a href="<%= Server.HtmlEncode(ReturnUrl) %>">Back to import</a><a href="NORM_Workspace.aspx">Home</a><span class="norm-chip norm-env"><%= Server.HtmlEncode(CurrentEnvironment) %></span></nav></header>
    <%= NORMWorkflow.StepBar(0, 0, 0) %>
    <main class="norm-workspace">
        <section class="norm-panel"><h1>Source history</h1><p>Every trial balance file loaded for an entity and year: what is current, earlier versions, what changed between them, and the original files to download.</p><%= ErrorHtml %>
            <form method="get" action="NORM_SourceHistory.aspx" class="norm-history-filters"><%= FiltersHtml %><button type="submit" class="norm-button">Show sources</button></form><%= ContextHtml %>
        </section>
        <section class="norm-panel"><h2>Current files</h2><%= PopulationHtml %></section>
        <section class="norm-panel"><h2>Earlier versions</h2><%= HistoryHtml %></section>
        <section class="norm-panel"><h2>What changed from the previous version</h2><%= ComparisonHtml %></section>
        <section class="norm-panel"><h2>Files still expected</h2><%= MissingHtml %></section>
    </main>
</body></html>
