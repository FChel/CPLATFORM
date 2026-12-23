<%@ Page Language="C#" AutoEventWireup="true" ValidateRequest="false" CodeFile="NORM_ReportingReview.aspx.cs" Inherits="CPlatform.NORM.NORM_ReportingReview" %>
<!doctype html>
<html lang="en-AU">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1" />
    <title>NORM &middot; Reporting review</title>
    <link rel="stylesheet" href="../css/norm.css?v=AR091b" />
</head>
<body class="norm-page norm-reporting-page">
    <header class="norm-topbar">
        <a class="norm-brand" href="NORM_ReportingReview.aspx"><span class="norm-brand-mark">N</span><span><strong>NORM</strong><small>Reporting review</small></span></a>
        <nav class="norm-top-actions"><% if (!String.Equals(Request.Url.Host,"steve.localhost",StringComparison.OrdinalIgnoreCase)) { %><a href="../Default.aspx">FinHub</a><% } %><a href="NORM_Workspace.aspx#configuration">Choose calculation</a></nav>
    </header>
    <main class="norm-reporting-shell">
        <section class="norm-reporting-panel">
            <header><div><h1>Reporting review</h1><p>Annual reporting set</p></div></header>
            <% if (!String.IsNullOrEmpty(Notice)) { %><p role="status"><%= Server.HtmlEncode(Notice) %></p><% } %>
            <%= ReviewHtml %>
        </section>
    </main>
    <script src="../js/norm-publication.js?v=AR091b"></script>
    <% if (ReviewHtml.Contains("id='annualReview'")) { %><script src="../js/norm.js?v=AR091b"></script><% } %>
    <script src="../js/norm-review.js?v=AR091b"></script>
</body>
</html>
