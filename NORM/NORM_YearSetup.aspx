<%@ Page Language="C#" AutoEventWireup="true" CodeFile="NORM_YearSetup.aspx.cs" Inherits="CPlatform.NORM.NORM_YearSetup" %>
<!doctype html>
<html lang="en-AU">
<head runat="server">
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1" />
    <title>NORM - Start of Financial Year Setup</title>
    <link rel="stylesheet" href="../css/norm.css?v=20261219-1" />
</head>
<body class="norm-page">
<form id="form1" runat="server" enctype="multipart/form-data">
    <header class="norm-topbar">
        <a class="norm-brand" href="NORM_Workspace.aspx"><span class="norm-brand-mark">N</span><span><strong>NORM</strong><small>Set up year</small></span></a>
        <nav class="norm-top-actions"><a href="NORM_Workspace.aspx">Home</a><a href="../Default.aspx">FinHub</a><a href="NORM_Statements.aspx">Financial statements</a><a href="NORM_Help.aspx">Help</a><span class="norm-chip norm-env"><%= Server.HtmlEncode(CurrentEnvironment) %></span><span class="norm-user"><%= Server.HtmlEncode(CurrentUser) %></span></nav>
    </header>
    <%= NORMWorkflow.StepBarForEntity(NORMWorkflow.Setup, EntitySelection.SelectedValue, SetupYear) %>

    <main class="norm-year-setup-shell">
        <section class="norm-year-setup-hero">
            <div><span class="norm-kicker">Step 1</span><h1>Start of Financial Year Setup</h1><p>Set the reporting year once, then load the authoritative comparative and Original Budget documents. NORM scans the complete document for financial-statement headings and maps high-confidence figures into the controlled reporting set.</p></div>
            <aside><span>Reporting period</span><strong>FY<%= Server.HtmlEncode(CurrentYearDisplay) %></strong><small>Comparative year: <%= Server.HtmlEncode(PriorYearDisplay) %></small></aside>
        </section>

        <asp:Panel ID="MessagePanel" runat="server" CssClass="norm-alert norm-alert-success" Visible="false"><asp:Literal ID="MessageText" runat="server" /></asp:Panel>
        <asp:Panel ID="ErrorPanel" runat="server" CssClass="norm-alert norm-alert-error" Visible="false"><strong>Setup could not be saved</strong><asp:Literal ID="ErrorText" runat="server" /></asp:Panel>
        <asp:Panel ID="InstallPanel" runat="server" CssClass="norm-reporting-install" Visible="false"><strong>Start-of-year database objects are not installed.</strong><p>Run <code>sql/NORM_08_StartOfFinancialYearSetup.sql</code>, then reload this page.</p></asp:Panel>

        <section class="norm-year-setup-panel norm-profile-panel">
            <header><div><span class="norm-step">00</span><div><span class="norm-kicker">Entity</span><h2>Entity and reporting profile</h2></div></div><p>Pick the entity. NORM proposes what it must prepare from the entity register and the Financial Reporting Rule. Confirm it, or change a setting and say why.</p></header>
            <label><span>Entity</span><asp:DropDownList ID="EntitySelection" runat="server" CssClass="norm-input" AutoPostBack="true" OnSelectedIndexChanged="EntitySelection_Changed" /></label>
            <div class="norm-profile-grid">
                <div class="norm-profile-card"><%= ProfileHtml %></div>
                <div class="norm-profile-form">
                    <label><span>Entity type</span><asp:DropDownList ID="ProfileType" runat="server" CssClass="norm-input"><asp:ListItem Value="">Choose</asp:ListItem><asp:ListItem Value="NCE">Non-corporate Commonwealth entity (NCE)</asp:ListItem><asp:ListItem Value="CCE">Corporate Commonwealth entity (CCE)</asp:ListItem><asp:ListItem Value="COMPANY">Commonwealth company</asp:ListItem></asp:DropDownList></label>
                    <label><span>Reporting tier</span><asp:DropDownList ID="ProfileTier" runat="server" CssClass="norm-input"><asp:ListItem Value="2">Tier 2: Simplified Disclosures</asp:ListItem><asp:ListItem Value="1">Tier 1: full disclosures</asp:ListItem></asp:DropDownList></label>
                    <label><span>Administered items</span><asp:DropDownList ID="ProfileAdministered" runat="server" CssClass="norm-input"><asp:ListItem Value="0">No administered items</asp:ListItem><asp:ListItem Value="1">Has administered items</asp:ListItem></asp:DropDownList></label>
                    <label><span>Portfolio</span><asp:TextBox ID="ProfilePortfolio" runat="server" CssClass="norm-input" MaxLength="200" /></label>
                    <label><span>Reason for any change</span><asp:TextBox ID="ProfileReason" runat="server" CssClass="norm-input" MaxLength="400" placeholder="Only needed if you change a proposed setting" /></label>
                    <asp:Button ID="SaveProfileButton" runat="server" Text="Confirm reporting profile" CssClass="norm-button" OnClick="SaveProfileButton_Click" CausesValidation="false" />
                </div>
            </div>
            <details class="norm-pack-details" open><summary>What this entity will prepare</summary><%= PackHtml %></details>
            <asp:Panel ID="RegisterPanel" runat="server" Visible="false" CssClass="norm-register-add">
                <details><summary>Add a new entity from the register</summary>
                    <div class="norm-register-grid">
                        <label><span>Portfolio</span><asp:DropDownList ID="RegisterPortfolio" runat="server" CssClass="norm-input" AutoPostBack="true" OnSelectedIndexChanged="RegisterPortfolio_Changed" /></label>
                        <label><span>Entity</span><asp:DropDownList ID="RegisterEntity" runat="server" CssClass="norm-input" AutoPostBack="true" OnSelectedIndexChanged="RegisterEntity_Changed" /></label>
                        <label><span>Short code</span><asp:TextBox ID="RegisterCode" runat="server" CssClass="norm-input" MaxLength="20" /></label>
                        <label><span>First financial year</span><asp:TextBox ID="RegisterYear" runat="server" CssClass="norm-input" MaxLength="4" inputmode="numeric" placeholder="2026" /></label>
                        <asp:Button ID="RegisterAddButton" runat="server" Text="Add entity" CssClass="norm-button" OnClick="RegisterAddButton_Click" CausesValidation="false" />
                    </div>
                    <small><%= RegisterNote %></small>
                </details>
            </asp:Panel>
        </section>

        <section class="norm-year-setup-panel">
            <header><div><span class="norm-step">01</span><div><span class="norm-kicker">Reporting period</span><h2>Set the current financial year</h2></div></div><p>The saved designation controls current-year import eligibility. Historical runs retain their reporting context.</p></header>
            <div class="norm-year-field-row">
                <label for="CurrentFinancialYear"><span>Current financial year</span><asp:TextBox ID="CurrentFinancialYear" runat="server" CssClass="norm-input" MaxLength="4" inputmode="numeric" pattern="[0-9]{4}" title="Enter exactly four digits, for example 2025." placeholder="2025" /></label>
                <div class="norm-year-preview"><span>Previous financial year</span><strong id="priorYearPreview"><%= Server.HtmlEncode(PriorYearDisplay) %></strong><small>Calculated automatically</small></div>
                <asp:Button ID="SaveYearButton" runat="server" Text="Save financial year" CssClass="norm-button" OnClick="SaveYearButton_Click" />
            </div>
        </section>

        <section class="norm-year-setup-panel">
            <header><div><span class="norm-step">02</span><div><span class="norm-kicker">Controlled source documents</span><h2>Load comparatives and Original Budget</h2></div></div><p>NORM searches the full PDF, Word document or Excel workbook. A page or sheet is requested only if the document cannot be confidently located or read.</p></header>
            <label><span>Document and reporting-name year</span><asp:DropDownList ID="SetupSelection" runat="server" CssClass="norm-input" AutoPostBack="true" OnSelectedIndexChanged="SetupSelection_Changed" /></label>
            <p>Uploads apply to the selected saved year. They do not change the current-year designation. Retained earlier versions remain downloadable.</p>
            <label><span>Reporting name for the selected year</span><asp:TextBox ID="ReportingName" runat="server" CssClass="norm-input" MaxLength="200" /></label>
            <asp:Button ID="SaveNameButton" runat="server" Text="Save reporting name" CssClass="norm-button" OnClick="SaveNameButton_Click" CausesValidation="false" />
            <div class="norm-year-upload-grid">
                <article class="norm-year-upload-card">
                    <div class="norm-year-upload-icon">PY</div><span class="norm-kicker">Comparative figures</span><h3>Prior Year Financial Statements</h3><p>Loads the audited current-year column from the prior-year statements into this year's comparative column.</p><%= PriorFindHtml %>
                    <div class="norm-file-box"><asp:FileUpload ID="PriorYearFile" runat="server" CssClass="norm-file-input" accept=".pdf,.doc,.docx,.xls,.xlsx" /><small>PDF, Word or Excel · maximum 100 MB</small></div>
                    <label class="norm-pdf-page-field"><span>PDF page where the financial statements commence</span><asp:TextBox ID="PriorYearStartPage" runat="server" CssClass="norm-input" TextMode="Number" min="1" max="9999" step="1" inputmode="numeric" placeholder="e.g. 176" /><small>Required for PDF. Use the page number shown by your PDF viewer.</small></label>
                    <asp:Button ID="UploadPriorButton" runat="server" Text="Upload prior-year statements" CssClass="norm-button norm-button-dark" OnClick="UploadPriorButton_Click" CausesValidation="false" />
                    <%= PriorDocumentHtml %>
                    <asp:Panel ID="PriorConfirmPanel" runat="server" CssClass="norm-confirm" Visible="false"><%= PriorConfirmHtml %><label><span>Page checked in the published document</span><asp:TextBox ID="PriorConfirmPage" runat="server" CssClass="norm-input" TextMode="Number" min="1" max="9999" /></label><asp:Button ID="PriorConfirmButton" runat="server" Text="I have checked these figures" CssClass="norm-button" OnClick="PriorConfirmButton_Click" CausesValidation="false" /></asp:Panel>
                </article>
                <article class="norm-year-upload-card">
                    <div class="norm-year-upload-icon">OB</div><span class="norm-kicker">Original Budget</span><h3>Portfolio Budget Statements</h3><p>Loads the approved budget column into the Original Budget column used throughout the financial statements.</p><%= BudgetFindHtml %>
                    <div class="norm-file-box"><asp:FileUpload ID="BudgetFile" runat="server" CssClass="norm-file-input" accept=".pdf,.doc,.docx,.xls,.xlsx" /><small>PDF, Word or Excel · maximum 100 MB</small></div>
                    <label class="norm-pdf-page-field"><span>PDF page where the financial tables commence</span><asp:TextBox ID="BudgetStartPage" runat="server" CssClass="norm-input" TextMode="Number" min="1" max="9999" step="1" inputmode="numeric" placeholder="e.g. 84" /><small>Required for PDF. Use the page number shown by your PDF viewer.</small></label>
                    <asp:Button ID="UploadBudgetButton" runat="server" Text="Upload Portfolio Budget Statements" CssClass="norm-button norm-button-dark" OnClick="UploadBudgetButton_Click" CausesValidation="false" />
                    <%= BudgetDocumentHtml %>
                    <asp:Panel ID="BudgetConfirmPanel" runat="server" CssClass="norm-confirm" Visible="false"><%= BudgetConfirmHtml %><label><span>Page checked in the published document</span><asp:TextBox ID="BudgetConfirmPage" runat="server" CssClass="norm-input" TextMode="Number" min="1" max="9999" /></label><asp:Button ID="BudgetConfirmButton" runat="server" Text="I have checked these figures" CssClass="norm-button" OnClick="BudgetConfirmButton_Click" CausesValidation="false" /></asp:Panel>
                </article>
            </div>
        </section>

        <section class="norm-year-setup-panel">
            <header><div><span class="norm-step">03</span><div><span class="norm-kicker">Extraction assurance</span><h2>Detected statement figures</h2></div></div><p>Only high-confidence label and column matches are applied automatically. The source document, locator and confidence are retained for review.</p></header>
            <%= FigurePreviewHtml %>
        </section>
    </main>
    <div id="normUploadProgress" class="norm-upload-progress" role="dialog" aria-modal="true" aria-labelledby="normUploadProgressTitle" aria-describedby="normUploadProgressDetail" hidden>
        <div class="norm-upload-progress-card">
            <div class="norm-upload-progress-mark" aria-hidden="true"><span>N</span><i></i></div>
            <span class="norm-kicker">Document intake · overall progress (estimated)</span>
            <div class="norm-upload-progress-heading"><div><h2 id="normUploadProgressTitle">Loading source document</h2><p id="normUploadProgressPhase">Preparing secure upload</p></div><strong id="normUploadProgressPercent">0%</strong></div>
            <div id="normUploadProgressTrack" class="norm-upload-progress-track" role="progressbar" aria-valuemin="0" aria-valuemax="100" aria-valuenow="0"><i id="normUploadProgressBar"></i></div>
            <p id="normUploadProgressDetail" class="norm-upload-progress-detail">NORM is preparing the controlled source document.</p>
            <div class="norm-upload-progress-stages" aria-hidden="true"><span class="active">Upload</span><i></i><span>Scan document</span><i></i><span>Map figures</span></div>
            <small>Keep this window open. Large or image-heavy PDFs can take a few minutes to scan.</small>
            <button id="normUploadProgressClose" type="button" class="norm-button norm-button-dark" hidden>Close</button>
        </div>
    </div>
    <script>
    (function(){
        var yearInput=document.getElementById('<%= CurrentFinancialYear.ClientID %>'),preview=document.getElementById('priorYearPreview');
        if(yearInput&&preview){yearInput.addEventListener('input',function(){preview.textContent=/^[0-9]{4}$/.test(yearInput.value)?String(Number(yearInput.value)-1):'—';});}

        var form=document.getElementById('form1'),priorButton=document.getElementById('<%= UploadPriorButton.ClientID %>'),budgetButton=document.getElementById('<%= UploadBudgetButton.ClientID %>'),
            priorFile=document.getElementById('<%= PriorYearFile.ClientID %>'),budgetFile=document.getElementById('<%= BudgetFile.ClientID %>'),priorPage=document.getElementById('<%= PriorYearStartPage.ClientID %>'),budgetPage=document.getElementById('<%= BudgetStartPage.ClientID %>'),dialog=document.getElementById('normUploadProgress'),
            title=document.getElementById('normUploadProgressTitle'),phase=document.getElementById('normUploadProgressPhase'),percent=document.getElementById('normUploadProgressPercent'),
            detail=document.getElementById('normUploadProgressDetail'),track=document.getElementById('normUploadProgressTrack'),bar=document.getElementById('normUploadProgressBar'),
            stages=dialog?dialog.querySelectorAll('.norm-upload-progress-stages span'):[],closeButton=document.getElementById('normUploadProgressClose'),activeButton=null,processingTimer=null,currentProgress=0;
        if(!form||!priorButton||!budgetButton||!dialog||!window.FormData||!window.XMLHttpRequest){return;}

        priorButton.addEventListener('click',function(){activeButton=priorButton;});
        budgetButton.addEventListener('click',function(){activeButton=budgetButton;});
        closeButton.addEventListener('click',function(){dialog.hidden=true;document.body.classList.remove('norm-upload-busy');priorButton.disabled=false;budgetButton.disabled=false;});

        function setProgress(value,heading,status,message,stage){
            currentProgress=Math.max(currentProgress,Math.min(100,Math.round(value)));
            title.textContent=heading;phase.textContent=status;detail.textContent=message;percent.textContent=currentProgress+'%';bar.style.width=currentProgress+'%';track.setAttribute('aria-valuenow',String(currentProgress));
            for(var i=0;i<stages.length;i++){stages[i].className=i<stage?'complete':(i===stage?'active':'');}
        }
        function showFailure(message){
            if(processingTimer){window.clearInterval(processingTimer);}dialog.classList.add('failed');title.textContent='Upload could not be completed';phase.textContent='The request stopped before confirmation';detail.textContent=message;closeButton.hidden=false;priorButton.disabled=false;budgetButton.disabled=false;
        }
        function renderResponse(html){document.open();document.write(html);document.close();}

        form.addEventListener('submit',function(event){
            var submitter=event.submitter||activeButton;activeButton=null;
            if(submitter!==priorButton&&submitter!==budgetButton){return;}
            event.preventDefault();
            var fileInput=submitter===priorButton?priorFile:budgetFile,label=submitter===priorButton?'Prior Year Financial Statements':'Portfolio Budget Statements';
            if(!fileInput.files||!fileInput.files.length){dialog.hidden=false;document.body.classList.add('norm-upload-busy');showFailure('Choose the '+label+' document.');return;}
            var pageInput=submitter===priorButton?priorPage:budgetPage,isPdf=/\.pdf$/i.test(fileInput.files[0].name),pageValue=pageInput?pageInput.value.trim():'';
            if(isPdf&&!/^[1-9][0-9]{0,3}$/.test(pageValue)){dialog.hidden=false;document.body.classList.add('norm-upload-busy');showFailure('Enter the PDF page where the financial-statement tables commence.');return;}

            var data=new FormData(form);if(submitter.name){data.append(submitter.name,submitter.value||'Upload');}
            dialog.hidden=false;dialog.classList.remove('failed');closeButton.hidden=true;document.body.classList.add('norm-upload-busy');priorButton.disabled=true;budgetButton.disabled=true;
            currentProgress=0;setProgress(3,'Loading '+label,'Preparing secure upload','Checking the file and preparing the controlled upload.',0);

            var xhr=new XMLHttpRequest();xhr.open((form.method||'POST').toUpperCase(),form.action||window.location.href,true);xhr.withCredentials=true;
            xhr.upload.onprogress=function(progressEvent){if(!progressEvent.lengthComputable){return;}var filePercent=Math.round((progressEvent.loaded/progressEvent.total)*100);setProgress(5+(filePercent*.65),'Loading '+label,'Uploading document · '+filePercent+'% transferred','Sending the source document securely to NORM.',0);};
            xhr.upload.onload=function(){setProgress(72,'Reading '+label,'Upload complete · scanning the document','Searching the complete document for statement headings, tables and financial figures.',1);processingTimer=window.setInterval(function(){if(currentProgress<96){setProgress(currentProgress+(currentProgress<88?2:1),'Reading '+label,currentProgress<86?'Scanning statement pages':'Matching figures to the reporting set',currentProgress<86?'NORM is locating statement tables throughout the document.':'NORM is validating labels, columns and high-confidence matches.',currentProgress<86?1:2);}},1400);};
            xhr.onerror=function(){showFailure('The browser lost contact with NORM. Your selected file has not been confirmed as loaded.');};
            xhr.onabort=function(){showFailure('The upload was interrupted before NORM confirmed completion.');};
            xhr.onload=function(){if(processingTimer){window.clearInterval(processingTimer);}if(xhr.status>=200&&xhr.status<400){setProgress(100,label+' loaded','Processing complete','NORM has finished the request and is refreshing the extraction results.',2);window.setTimeout(function(){renderResponse(xhr.responseText);},500);}else{title.textContent='NORM returned an error';phase.textContent='Opening the error details';detail.textContent='The server response will open so the issue can be reviewed.';window.setTimeout(function(){renderResponse(xhr.responseText);},900);}};
            xhr.send(data);
        });
    })();
    </script>
</form>
</body>
</html>
