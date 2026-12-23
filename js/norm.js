(function () {
  "use strict";

  var data = window.NORM_DATA || {};
  var statements = data.statements || [];
  var reconciliation = data.reconciliation || null;
  var reconciliationNotes = data.reconciliationNotes || [];
  var accounting = data.accounting;
  var activeCode = statements.length ? statements[0].code : null;
  var lastFocus = null;
  var viewMode = "preparation";

  function byId(id) { return document.getElementById(id); }
  function esc(value) {
    return String(value === null || value === undefined ? "" : value)
      .replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;").replace(/'/g, "&#39;");
  }
  function number(value) {
    if (value === null || value === undefined || value === "") { return "–"; }
    var n = Number(value);
    if (n === 0) { return data.baseline ? "0" : "–"; }
    var text = Math.round(Math.abs(n)).toLocaleString("en-AU");
    return n < 0 ? "(" + text + ")" : text;
  }
  function reportedNumber(item, exact) { return number(item.reported == null ? exact : item.reported); }
  function decimal(value, places) {
    if (value === null || value === undefined) { return "–"; }
    var text = Math.abs(Number(value)).toLocaleString("en-AU", { minimumFractionDigits: places, maximumFractionDigits: places });
    return value < 0 ? "(" + text + ")" : text;
  }
  function pad2(value) { return Number(value) < 10 ? "0" + Number(value) : String(value); }
  function statusClass(value) { return String(value || "Mapped").toLowerCase(); }
  function noteId(value) { return "note-" + String(value || "").toLowerCase().replace(/[^a-z0-9]+/g, "-").replace(/^-|-$/g, ""); }
  function resolvedText(item){
    if(!data.publication||!item.Html.includes("[[NORM|"))return item.Html;
    return NORMBook.resolve(item.Html,NORMBook.references(data),function(value){return value?esc(value):"[… ]";});
  }
  function checkReferences(){
    var warning=byId("referenceWarning");if(!warning)return;
    var problems=[],choices=NORMBook.references(data),items=NORMBook.hierarchy(data);
    var sources=NORMBook.sources(data,items);
    items.filter(function(d){return d.include&&d.kind==="extra";}).forEach(function(d){
      if(NORMBook.supplement(d,sources).some(function(r){return r.pair&&r.pair.some(function(v){return v==null;});}))problems.push(d.title);
    });
    (data.narrativeBlocks||[]).forEach(function(b){
      var dest=items.find(function(x){return x.key===b.Key;});
      if(dest&&!dest.include&&!dest.replacement)return;
      NORMBook.resolve(b.Html||"",choices,function(value){
        if(!value)problems.push(dest?dest.title:b.Kind);
        return "";
      });
    });
    warning.textContent=problems.length?"Missing or excluded references in "+Array.from(new Set(problems)).join(", ")+". Check Reporting structure and contents for tables or Edit text and policies for narrative. Replace missing references and save.":"";
    ["pdfBook","docBook","xlsBook","printStatements"].forEach(function(id){byId(id).disabled=problems.length>0;});
  }
  function narrativeBlocks(kind, key, placement) {
    if (viewMode !== "preparation") return "";
    var labels = { Disclosure: "Narrative disclosure", AccountingPolicy: "Accounting policy",
      EntityOverview: "Entity overview", SectionIntroduction: "Section introduction" };
    return (data.narrativeBlocks || []).filter(function (item) {
      return item.Kind === kind && item.Key === key && item.Placement === placement && item.Html;
    }).map(function (item) {
      // Only the server allowlisted fragment is rendered as markup.
      if(data.publication&&!reconciliation)return '<div class="norm-narrative-block">'+(item.Type==="AccountingPolicy"?"<h3>Accounting policy</h3>":"")+resolvedText(item)+"</div>";
      return '<section class="norm-narrative-block"><header><strong>' + esc(labels[item.Type]) + '</strong>' +
        (item.RolledForward ? '<small>Carried forward · annual review required</small>' : '') + '</header>' + resolvedText(item) + '</section>';
    }).join("");
  }
  function noteLines(lines) {
    var values = (lines || []).slice();
    if (values.some(function (line) { return Number(line.order || 0) > 0; })) {
      return values.sort(function (a, b) { return Number(a.order || 0) - Number(b.order || 0); });
    }
    return values.sort(function (a, b) {
      function other(value) { return /^other\b/i.test(String(value || "").trim()) || /^unclassified$/i.test(String(value || "").trim()); }
      return Number(other(a.label)) - Number(other(b.label));
    });
  }
  function noteTotalLabel(item) { return item.code === "N1_1B" ? "Total suppliers expenses" : "Total " + String(item.title || "").toLowerCase(); }
  function noteRow(line, printMode) {
    var type = String(line.type || "detail").toLowerCase();
    if (type === "section") { return '<tr class="norm-note-group"><th colspan="3">' + esc(line.label) + '</th></tr>'; }
    var rowClass = type === "subtotal" ? ' class="norm-note-subtotal"' : "";
    var numberClass = printMode ? ' class="norm-print-number"' : "";
    return '<tr' + rowClass + '><th>' + esc(line.label) + '</th><td' + numberClass + '>' + reportedNumber(line, line.amount) + '</td><td' + numberClass + '>' + number(line.prior) + '</td></tr>';
  }

  function assetTable(p,edit,adopted,suppress){
    var labels={gross:"Gross carrying amount",wip:"Work in progress",accumulated:"Accumulated depreciation and impairment",opening:"Opening net carrying amount",
      purchases:"Additions",construction:"Work in progress additions",acquisition:"Other acquisitions",transfers:"Transfers",disposal:"Disposals",charge:"Mapped charge including software",depreciationSplit:"Charge allocation",depreciation:"Depreciation and amortisation",loss:"Mapped write-down",impairmentSplit:"Impairment allocation",impairment:"Impairment",revaluation:"Revaluation",restructure:"Restructures",other:"Other movements",movement:"Total movements",
      expected:"Calculated closing amount",closegross:"Gross carrying amount",closewip:"Work in progress",closeaccumulated:"Accumulated depreciation and impairment",closing:"Closing net carrying amount",gap:"Calculated less closing",face:"Financial position",positionGap:"Closing less financial position",acquired:"Acquisitions",noncash:"Non-cash amounts",timing:"Payment timing and other",cash:"Calculated cash purchases",payments:"Cash-flow purchases",cashGap:"Difference"};
    var fields=adopted?"closegross closewip closeaccumulated":"purchases construction acquisition transfers disposal depreciationSplit impairmentSplit revaluation restructure other noncash timing"+(p.year===data.meta.yearPrior?" gross wip accumulated":"");
    var sections={gross:"Opening balances at 1 July "+(p.year-1),purchases:"Movements during the year",expected:"Closing reconciliation",closegross:"Balances at 30 June "+p.year,acquired:"Cash purchase reconciliation"};
    var rows=NORMBook.movement(p.rows,p.payments,adopted);
    return '<h3>Property, plant and equipment · year ended 30 June '+p.year+'</h3><table class="ppe"><thead><tr><th>A$’000</th><th>Land</th><th>Buildings</th><th>Plant and equipment</th><th>Total</th></tr></thead><tbody>'+
      Object.keys(labels).map(function(k){
        if(adopted&&!"closegross closewip closeaccumulated closing face positionGap".split(" ").includes(k))return "";
        if(!edit&&"charge depreciationSplit loss impairmentSplit expected gap face positionGap acquired noncash timing cash payments cashGap".split(" ").includes(k))return "";
        var values=rows[k],input=edit&&fields.split(" ").includes(k),total=values.length===4?values[3]:NORMBook.sum(values);
        var heading=sections[k]?'<tr class="ppeSection"><th colspan="5">'+sections[k]+'</th></tr>':"";
        if(!edit&&suppress&&"purchases construction acquisition transfers disposal revaluation restructure other".split(" ").includes(k)&&values.every(function(x){return x===0;}))return heading;
        var style=input?"manual":/^(opening|movement|expected|closing|cash|gap|positionGap|cashGap)$/.test(k)?"subtotal":"derived";
        return heading+'<tr class="'+style+'" data-asset="'+k+'"><th>'+labels[k]+'</th>'+values.slice(0,3).map(function(x,i){
          return '<td>'+(input?'<input type="number" step="1" min="-10000000" max="10000000" required data-item="'+k+'" aria-label="'+labels[k]+' · '+["Land","Buildings","Plant and equipment"][i]+'" value="'+(x==null?"":x)+'">':values.length===4?"":edit?number(x):NORMBook.amount(x))+'</td>';
        }).join("")+'<td>'+(edit?number(total):NORMBook.amount(total))+'</td></tr>';
      }).join("")+'</tbody></table>';
  }
  function assetRegister(){
    var panel=document.createElement("details");
    panel.id="assetRegister";
    panel.innerHTML='<summary>Asset movements · '+(data.assets.some(function(p){return p.issues.length;})?'Preparation required':'Reconciled')+'</summary><p>Enter signed whole thousands in shaded cells. Other amounts are calculated. Check <a href="#note-2-2a-assets">asset classifications</a>, <a href="#note-2-2a">depreciation</a> and <a href="#scf">cash payments including journals</a>. Explain software and impairment allocations. Remove non-cash acquisitions once.</p>';
    document.querySelector(".ar-nav").after(panel);
    data.assets.slice().reverse().forEach(function(p){
      var part=document.createElement("details"),prior=p.year===data.meta.yearPrior,adopted=!!p.adopted;
      part.id="ppe"+p.year;
      panel.appendChild(part);
      var retry=null;
      if(rejected&&rejected.register&&Boolean(Number(rejected.accountingPrior))===prior&&!byId("accountingMessage").textContent.includes("Asset register saved.")){
        var previous=JSON.parse(rejected.register);
        if(previous.version===p.version){retry=previous;adopted=retry.adopted;}
      }
      function draw(){
        var model=Object.assign({},p,{rows:Object.assign({},p.rows)});
        if(p.adopted&&!adopted)["closegross","closewip","closeaccumulated"].forEach(function(k){model.rows[k]=p.rows["mapped"+k];});
        part.innerHTML='<summary>FY'+p.year+' · '+(p.adopted?'Adopted closing · ':'')+esc(p.issues.join(" · ")||"Reconciled")+'</summary>'+
          (prior&&!data.meta.approvedPrior?'<label><input type="checkbox" class="adoption" '+(adopted?"checked":"")+'> Adopt historical closing balances only</label>':"")+
          (adopted?'<p>Verify every amount against the historical statements. Save only if comparative movements are unavailable and disclosure is not required.</p><label>Limitation and basis for exclusion <textarea class="basis" required maxlength="500">'+esc(p.limitation||"")+'</textarea></label><label><input type="checkbox" required> Comparative movement disclosure is not required</label>':prior?"":"<p>Opening balances from FY"+data.meta.yearPrior+(data.assets[1].adopted?" adopted closing amounts":" calculated closing amounts")+"</p>")+
          assetTable(model,true,adopted)+'<label>Source, page and explanation <textarea class="source" required maxlength="900">'+esc(p.source||"")+'</textarea></label> '+
          (adopted?"":'<button type="button" class="zero">Fill remaining movements with zero</button> ')+
          '<button type="button" class="saveAssets">Save FY'+p.year+(adopted?' adopted closing':' register')+'</button> <output></output>';
        var changed=false,mode=part.querySelector(".adoption");
        if(mode)mode.onchange=function(){if(changed&&!confirm("Discard unsaved register amounts and change the preparation basis?")){mode.checked=adopted;return;}adopted=mode.checked;draw();};
        function live(){
          var rows=Object.assign({},model.rows),entries={};
          part.querySelectorAll("[data-item]").forEach(function(e){
            var k=e.dataset.item;(entries[k]=entries[k]||[]).push(e.validity.valid?e.valueAsNumber:null);rows[k]=entries[k];
          });
          var r=NORMBook.movement(rows,p.payments,adopted);
          part.querySelectorAll("[data-asset]").forEach(function(tr){
            var values=r[tr.dataset.asset];
            values.forEach(function(x,i){if(!tr.cells[i+1].firstChild||!tr.cells[i+1].querySelector("input"))tr.cells[i+1].textContent=values.length===4&&i<3?"":x==null?"Missing":number(x);});
            if(values.length===3)tr.cells[4].textContent=NORMBook.sum(values)==null?"Missing":number(NORMBook.sum(values));
          });
          return entries;
        }
        part.oninput=function(e){if(e&&e.target===mode)return;changed=true;live();part.querySelector("output").textContent="Unsaved";};
        if(retry){
          var counters={};
          part.querySelectorAll("[data-item]").forEach(function(el){
            var k=el.dataset.item,i=counters[k]||0;counters[k]=i+1;el.value=retry.entries[k][i];
          });
          part.querySelector(".source").value=retry.source;
          if(adopted)part.querySelector(".basis").value=retry.limitation;
          retry=null;part.oninput();
        }
        live();
        if(!adopted)part.querySelector(".zero").onclick=function(){part.querySelectorAll("[data-item]").forEach(function(e){if(!e.value&&!["gross","wip","accumulated"].includes(e.dataset.item))e.value=0;});part.oninput();};
        part.querySelector(".saveAssets").onclick=function(){
          if(Array.from(part.querySelectorAll("input,textarea")).some(function(e){return !e.reportValidity();}))return;
          if(Array.from(panel.querySelectorAll("output")).some(function(o){return !part.contains(o)&&o.textContent;})&&!confirm("Saving this period will discard unsaved changes in the other period. Continue?"))return;
          postAccounting("assets",{accountingPrior:prior?1:0,register:JSON.stringify({version:p.version,adopted:adopted,comparativeNotRequired:adopted,limitation:adopted?part.querySelector(".basis").value:"",source:part.querySelector(".source").value,entries:live()})});
        };
      }
      draw();
    });
    var restore=JSON.parse(sessionStorage.getItem("normRestore")||"null");
    if(restore&&restore.action==="assets"){panel.open=true;byId("ppe"+data.assets[restore.fields.accountingPrior].year).open=true;}
  }
  function initialise() {
    if (!data.meta || !statements.length) {
      if (byId("reconciliationUnavailable")) { byId("statementDocument").hidden = true; return; }
      byId("statementDocument").innerHTML = '<div class="norm-empty-state"><span class="norm-kicker">No completed run</span><h1>Import a trial balance to generate statements.</h1><p>The read-only statement view appears after the first successful calculation.</p></div>';
      byId("unmappedButton").hidden = true;
      return;
    }
    byId("metaRelease").textContent = "FY" + data.meta.yearCurrent + " · " + data.meta.release;
    byId("metaRun").textContent = "#" + data.meta.runId;
    byId("metaFingerprint").textContent = "Fingerprint " + String(data.meta.fingerprint || "").slice(0, 12);
    byId("testBanner").hidden = !data.meta.isTestBreak;
    if (data.adopted) data.validations.forEach(function(v){
      if(v.year===data.meta.yearPrior && v.code==="CASH_FLOW_SOURCE"){
        v.rawResult=v.result;
        v.result="Warning";
        v.detail=data.adopted+" · "+v.detail;
        v.label="FY"+v.year+" · Published cash comparative adopted";
      }
    });
    if(reconciliation){
      var returnKey="normReviewReturn."+data.meta.runId;
      document.addEventListener("click",function(e){
        if(e.target.closest('a[href*="NORM_ReportingReview.aspx"],a[href*="NORM_Reporting.aspx"]'))
          sessionStorage.setItem(returnKey,JSON.stringify({hash:location.hash,y:window.scrollY}));
      });
      var last=JSON.parse(sessionStorage.getItem(returnKey)||"null");
      sessionStorage.removeItem(returnKey);
      if(last && !location.hash && (new URLSearchParams(location.search).has("fromReview") || /NORM_Reporting(Review)?\.aspx/i.test(document.referrer)) && !new URLSearchParams(location.search).has("assurance")){
        if(/^#(soce|sofp|scf|soci|note-[a-z0-9-]+)$/.test(last.hash))window.history.replaceState(null,"",location.pathname+"?reconcile=soci&run="+data.meta.runId+last.hash);
        window.addEventListener("load",function(){window.scrollTo(0,last.y);});
      }
      document.querySelector(".ar-nav").insertAdjacentHTML("beforeend",'<select aria-label="Go to supporting note" id="noteJump"><option value="">Supporting notes</option>'+
        reconciliationNotes.map(function(n){return '<option value="'+noteId(n.note)+'">'+esc(n.note+' · '+n.title)+'</option>';}).join("")+'</select>');
      if(data.assets && accounting) assetRegister();
      byId("noteJump").onchange=function(){if(this.value)location.hash=this.value;};
    }
    if (data.baseline) prepareComparisons();
    configureRunActions();
    if(data.assets)prepareBook();
    applyRoute();
    byId("printStatements").addEventListener("click", requestPrint);
    byId("cancelPrint").addEventListener("click", closePrintReview);
    byId("confirmPrint").addEventListener("click", function () { closePrintReview(); buildPrintBook(); window.print(); });
    byId("preparationView").addEventListener("click", function () { setView("preparation"); });
    byId("publicationView").addEventListener("click", function () { setView("publication"); });
    setView("preparation");
    renderProfile();
    renderNavigation();
    renderStatement();
    renderValidations();
    renderReadiness();
    renderUnmapped();
    bindDrawer();
    window.addEventListener("hashchange", function () { applyRoute(); renderNavigation(); renderStatement(); scrollToRoutedNote(); });
    scrollToRoutedNote();
  }

  function configureRunActions() {
    if (!data.meta.draftReview) {
      byId("reviewPackLink").href = "NORM_ReviewPack.ashx?run=" + encodeURIComponent(data.meta.runId);
      byId("reviewPackLink").hidden = false;
      byId("wordExportLink").href = "NORM_WordExport.ashx?run=" + encodeURIComponent(data.meta.runId);
      byId("wordExportLink").hidden = false;
      byId("excelExportLink").href = "NORM_ExcelExport.ashx?run=" + encodeURIComponent(data.meta.runId);
      byId("excelExportLink").hidden = false;
      byId("mappingExportLink").href = "NORM_MappingExport.ashx?run=" + encodeURIComponent(data.meta.runId);
      byId("mappingExportLink").hidden = false;
    } else {
      byId("publicationView").hidden = true;
      byId("publicationView").disabled = true;
    }
  }

  function setView(mode) {
    viewMode = mode === "publication" && !data.meta.draftReview ? "publication" : "preparation";
    document.body.classList.toggle("norm-publication-view", viewMode === "publication");
    byId("preparationView").classList.toggle("active", viewMode === "preparation");
    byId("publicationView").classList.toggle("active", viewMode === "publication");
    renderStatement();
  }

  function applyRoute() {
    if (reconciliation) {
      var target = window.location.hash.slice(1).toUpperCase();
      var detail = activeReconciliationNote();
      byId("noteJump").value=detail?noteId(detail.note):"";
      if (detail && detail.balanceSheet) target = "SOFP";
      var editor = byId("referenceEditor");
      if (editor) editor.hidden = true;
      activeCode = /^(SOFP|SOCE|SCF)$/.test(target) ? target : "SOCI";
      return;
    }
    var hash = String(window.location.hash || "").replace(/^#/, "");
    if (hash.indexOf("note-") === 0) { activeCode = "NOTES"; return; }
    if (hash === "asset-movement") { activeCode = "NOTES"; window.location.hash = noteId("3.2A"); return; }
    for (var i = 0; i < statements.length; i++) {
      if (String(statements[i].code).toLowerCase() === hash.toLowerCase()) { activeCode = statements[i].code; return; }
    }
  }

  function renderProfile() {
    var profile = data.profile || {};
    var labels = { NCE: "Non-corporate entity", CCE: "Corporate entity", COMMONWEALTH_COMPANY: "Commonwealth company", GPFS: "General purpose", SPFS: "Special purpose", FULL: "Full disclosure", REDUCED: "Reduced disclosure" };
    var requirements = profile.requirements || [];
    byId("profileSummary").innerHTML = '<div><strong>' + esc(labels[profile.entityType] || profile.entityType || "Not configured") + '</strong>' +
      '<small>' + esc(labels[profile.reportingBasis] || profile.reportingBasis || "Reporting basis") + ' · ' + esc(labels[profile.disclosureTier] || profile.disclosureTier || "Disclosure set") + '</small></div>' +
      '<div class="norm-profile-tags">' + requirements.slice(0, 5).map(function (item) { return '<span>' + esc(item.label) + '</span>'; }).join("") +
      (requirements.length > 5 ? '<span>+' + (requirements.length - 5) + ' more</span>' : '') + '</div>' +
      (data.meta.canPrepare ? '<a href="' + esc(data.meta.reportingUrl) + '">Edit reporting profile →</a>' : '') +
      (data.meta.narrativeUrl ? '<a href="' + esc(data.meta.narrativeUrl) + '">Disclosures and accounting policies →</a>' : '');
  }

  function renderNavigation() {
    byId("statementNav").innerHTML = statements.map(function (statement, index) {
      var selected = statement.code === activeCode;
      return '<button type="button" data-code="' + esc(statement.code) + '" class="' + (selected ? "active" : "") + '" aria-pressed="' + selected + '">' +
        '<span>' + (index + 1) + '</span><strong>' + esc(statement.title) + '</strong></button>';
    }).join("");
    Array.prototype.forEach.call(byId("statementNav").querySelectorAll("button"), function (button) {
      button.addEventListener("click", function () {
        activeCode = button.getAttribute("data-code");
        window.history.replaceState(null, "", "#" + String(activeCode).toLowerCase());
        renderNavigation();
        renderStatement();
      });
    });
  }

  function currentStatement() {
    for (var i = 0; i < statements.length; i++) { if (statements[i].code === activeCode) { return statements[i]; } }
    return statements[0];
  }

  function renderSourceEvidence() {
    var files = data.sourceFiles || [];
    if (!files.length) { return ""; }
    return '<section class="norm-source-evidence" aria-label="Retained source evidence"><div><span>Retained source evidence</span><small>Retained import records</small></div><div>' +
      files.map(function (file) {
        var periods = file.periodStart === null || file.periodStart === undefined ? "" :
          " · P" + pad2(file.periodStart) + "–" + pad2(file.periodEnd);
        var label = esc(data.baseline ? "Annual trial balance · " + file.file : file.type) + periods;
        if (file.downloadUrl) {
          return '<a class="norm-evidence-chip" href="' + esc(file.downloadUrl) + '" title="' + esc(file.file) + ' · ' + esc(file.hash) + '">' +
            '<strong>' + label + '</strong><small>Download original ↗</small></a>';
        }
        return '<span class="norm-evidence-chip norm-evidence-readonly" title="' + esc(file.file) + ' · ' + esc(file.hash) + '">' +
          '<strong>' + label + '</strong><small>Fingerprint retained</small></span>';
      }).join("") + '</div></section>';
  }

  function reconciliationAmount(amount) {
    return amount == null ? null : Math.sign(Number(amount)) * Math.round(Math.abs(Number(amount)));
  }

  function mark(dot,adjustment){
    return '<span class="tieMark">'+dot+'<sup title="Presentation adjustment">'+(adjustment?(adjustment>0?"+":"−")+Math.abs(adjustment):"")+'</sup></span>';
  }
  function indicator(value, expected, incomplete) {
    if (viewMode !== "preparation") return "";
    var unknown = value == null || expected == null || incomplete;
    var state = unknown ? "unknown" : value === expected ? "tied" : "variance";
    var title = (incomplete || value==null) && unknown ? "Incomplete calculation" : unknown ? "No published reference" :
      state === "tied" ? "Tied to published baseline" : "Difference " + number(value - expected);
    return '<span role="img" class="norm-status ' + state + '" title="' + title + '" aria-label="' + title + '"></span>';
  }

  function prepareComparisons() {
    var issues = [];
    (data.validations||[]).filter(function(v){return /^UNMAPPED_/.test(v.code) && v.result!=="Pass";}).forEach(function(v){
      issues.push('<li>FY'+v.year+' · Unmapped accounts '+go("soci","Check mappings","configuredMappings")+'<details><summary>Source rows</summary>'+esc(v.detail)+'</details></li>');
    });
    if (accounting) {
      accounting.exceptions.forEach(function(x){issues.push("<li>Review rounding · "+esc(x)+go("","Inspect source lines","statementDocument")+"</li>");});
      var missing = candidates(true).filter(function(a){return a.movement!==0;});
      if(missing.length) issues.push('<li>Cash flows · FY'+data.meta.yearCurrent+' / FY'+data.meta.yearPrior+' · '+missing.length+' classifications to check '+go("scf","Check mappings","configuredMappings")+'</li>');

    }
    var incomplete=[new Set(),new Set()],manualByCode=new Map();
    reconciliationNotes.forEach(function(n){n.rows.forEach(function(r){
      manualByCode.set(r.code,[r.current,r.prior].map(function(v){return v&&v.manual;}));
      [r.current,r.prior].forEach(function(v,i){
        if(v && v.reported!=null) return;
        var k=r.code;
        while(k && !incomplete[i].has(k)){incomplete[i].add(k);k=accounting && accounting.tree[k];}
      });
    });});
    (data.validations || []).forEach(function (item) {
      var exact=String(item.detail||"").match(/AUD: (-?\d+\.\d+)/);
      if(exact)item.exact=Number(exact[1]);
      item.detail = String(item.detail || "").replace(/AUD: (-?\d+\.\d{2,})/g, function (_, amount) {
        var digits = amount.split(".")[1].replace(/0+$/, "").length;
        return "AUD $" + decimal(amount, Math.max(2, digits));
      });
    });
    cashFlowIssues().forEach(function (item) {
      if(item.decision && item.decision.Accepted)return;
      issues.push('<li>'+esc(item.label)+(item.exact!=null?' · A$ '+decimal(item.exact,2)+' · Cause unconfirmed':'')+
        actionFor(item)+(item.decision?go("","Review judgement",decisionId(item)):"")+'<details><summary>Evidence</summary>'+esc(item.detail)+'</details></li>');
    });
    function check(target,label,pair,current,prior,partial,code) {
      [current,prior].forEach(function(value,i){
        var year=i?data.meta.yearPrior:data.meta.yearCurrent;
        var missing=(partial && partial[i]) || value==null;
        if(!missing && (!pair || pair[i]==null || value===pair[i]))return;
        issues.push('<li>FY'+year+' · '+esc(label)+' · '+(missing?'Required source missing':'Difference '+number(value-pair[i])+' A$000 · Cause unconfirmed')+
          go(target,"Inspect line","statementDocument",code)+'</li>');
      });
    }
    statements.forEach(function (statement) {
      if (!/^(SOCI|SOFP|SCF|SOCE)$/.test(statement.code)) return;
      statement.rows.forEach(function (row) {
        if (!row.code) {row.partial=[false,false];return;}
        if(!row.manual&&manualByCode.has(row.code))row.manual=manualByCode.get(row.code);
        row.reference = data.baseline[row.code] || [];
        row.partial = [data.meta.yearCurrent, data.meta.yearPrior].map(function (year) {
          if(incomplete[year===data.meta.yearPrior?1:0].has(row.code)) return true;
          return statement.code === "SCF" && row.code!=="CF_CSH_CLOSE" && cashFlowIssues().some(function (issue) {
            return issue.year === year && /_(CLASSIFICATION|CONFIGURATION|SOURCE)$/.test(issue.code);
          });
        });
        if (statement.code === "SCF" && /_USE(_|$)/.test(row.code)) {
          // The engine stores signed outflows. The published face shows payment magnitudes.
          ["reported","prior","computed","priorComputed"].forEach(function (key) {
            if (row[key] != null) row[key] = -row[key];
          });
          ["sources","priorSources"].forEach(function (key) {
            row[key] = (row[key] || []).map(function (source) { return Object.assign({},source,{amount:-source.amount}); });
          });
        }
        row.presented = row.computed == null ? null : reconciliationAmount(row.reported);
        if (row.priorComputed == null) row.prior = null;
        if(statement.code==="SCF" && data.adopted){
          row.calculatedPrior=row.prior;
          row.prior=row.code==="CF_CSH_CHANGE"?data.baseline.CF_CSH_NET[1]:row.code==="CF_CSH_RECON"?0:row.reference[1];
          row.partial[1]=false;
        }
        if ((row.reference.length || row.partial.some(Boolean)) && !(statement.code==="SCF" && !row.reference.length && row.code!=="CF_CSH_NET")) check(statement.code.toLowerCase(), statement.code + " · " + row.label, row.reference, row.presented, row.prior, row.partial,row.code);
      });
    });
    (data.equityChecks || []).forEach(function(check){
      var v=data.validations.find(function(x){return x.code==="NET_ASSETS_EQUAL_EQUITY_"+check.year;});
      var choice=v&&v.decision;
      if(!check.ok && !(choice&&choice.Accepted)){
        var amounts=[check.difference==null?"Missing required source":"Net assets less equity A$ "+decimal(check.difference*1000,2)].concat(check.issues);
        amounts.forEach(function(text){issues.push('<li>Equity FY'+check.year+' · '+esc(text)+go("soce","Inspect equity","equityEvidence")+
          (choice?go("","Review judgement",decisionId(v)):"")+'</li>');});
      }
      if(!check.displayOk)issues.push('<li>'+esc(check.presentation)+go("soce","Inspect closing equity","","EQU_TOT")+'</li>');
    });
    reconciliationNotes.forEach(function (note) {
      note.rows.forEach(function (line) {
        line.partial = incomplete.map(function(set){return set.has(line.code);});
        if (line.reference || line.partial.some(Boolean)) check(noteId(note.note), note.note + " · " + line.label, line.reference,
          line.current && line.current.reported, line.prior && line.prior.reported, line.partial,line.code);
      });
    });
    if (!byId("reviewLinks")) return;
    byId("reviewLinks").innerHTML = (data.meta.approvedPrior ? '<p>Comparative from approved run #'+esc(data.meta.approvedPrior)+'.</p>' : '') + '<details><summary>Outstanding reconciliation items (' + issues.length +
      ')</summary><ol>' + issues.join("") + '</ol></details>' +
      '<details><summary>External references and history</summary><p>Optional. Each version replaces only the listed lines. Payments are positive. A$000.</p>' +
      (data.canReference ? '<label>Year <select id="refYear"><option>'+data.meta.yearCurrent+'</option><option>'+data.meta.yearPrior+'</option></select></label> '+
        '<label>New version <input id="refVersion" required maxlength="100"></label> <label>Source and page <input id="refSource" required minlength="5" maxlength="500"></label>'+
        '<p>Paste two columns from Excel, line code and signed whole thousands. Use the same code to correct a figure.</p><textarea rows="6" cols="55" id="refLines"></textarea> <button type="button" id="saveReference">Save version</button>'+
        '<details><summary>Line codes</summary>'+statements.concat(reconciliationNotes).map(function(s){return (s.rows||[]).filter(function(r){return !!r.code;}).map(function(r){return esc(r.code)+" · "+esc(r.label);}).join("<br>");}).join("<br>")+'</details>' : '')+
      referenceHistory()+'</details>';
    referenceTools();
    if(byId("saveReference")) byId("saveReference").onclick=function(){
      postAccounting("reference",{referenceYear:byId("refYear").value,version:byId("refVersion").value,reason:byId("refSource").value,figures:byId("refLines").value});
    };
  }

  function referenceHistory(){
    var groups=new Map(),labels=new Map();
    statements.concat(reconciliationNotes).forEach(function(s){(s.rows||[]).forEach(function(r){if(r.code)labels.set(r.code,r.label);});});
    (data.referenceHistory||[]).forEach(function(h){
      var key=h.year+" · "+h.version;
      if(!groups.has(key))groups.set(key,[]);
      groups.get(key).push(h);
    });
    var order=Array.from(labels.keys());
    return Array.from(groups.values()).reverse().map(function(group){
      var h=group[0];
      return '<details><summary>'+esc("FY"+h.year+" · "+h.version+" · "+h.source+" · "+group.length+" figures")+'</summary><small>'+esc(h.actor+" · "+h.recorded)+'</small><table>'+
        group.sort(function(a,b){return order.indexOf(a.code)-order.indexOf(b.code);}).map(function(x){
          return '<tr><td>'+esc(labels.get(x.code)||x.code)+'</td><td class="norm-amount">'+number(x.value)+'</td></tr>';
        }).join("")+'</table></details>';
    }).join("");
  }

  function referenceTools(){
    if(!byId("refYear"))return;
    var host=byId("refYear").closest("details");
    if(location.hash==="#references")host.open=true;
    host.querySelector("summary").insertAdjacentHTML("afterend",'<p><button type="button" id="template">Download reference workbook</button> Fill either or both years with whole A$000. Leave unused answers blank.</p><input type="file" accept=".xlsx" name="book" id="referenceFile"><button type="button" id="preview">Preview workbook</button><div id="matches"></div>');
    byId("template").onclick=function(){postAccounting("template",{});};
    byId("preview").onclick=function(){if(byId("referenceFile").files.length)postAccounting("preview",{});};
    if(data.preview){
      host.open=true;
      byId("matches").innerHTML='<p>Check the matches below. Edit the figures in the text area before saving each year separately. Unmatched rows are excluded.</p><details open><summary>Matches ('+data.preview.length+')</summary><div style="max-height:16rem;overflow:auto">'+data.preview.map(function(r){
        return '<div>'+esc("FY"+r.year+" · "+(r.matched?r.label:"UNMATCHED "+r.code)+" · "+r.value)+'</div>';
      }).join("")+'</div></details>';
      byId("refYear").onchange=function(){
        byId("refLines").value=data.preview.filter(function(r){return r.matched && String(r.year)===byId("refYear").value;}).map(function(r){return r.code+"\t"+r.value;}).join("\n");
      };
      if(data.preview.length)byId("refYear").value=data.preview[0].year;
      byId("refYear").onchange();
    }
    document.addEventListener("click",function(e){
      var b=e.target.closest("[data-correct]");
      if(!b)return;
      var i=Number(b.dataset.period),code=b.dataset.code,old=(data.baseline[code]||[])[i];
      host.open=true;
      byId("refYear").value=i?data.meta.yearPrior:data.meta.yearCurrent;
      byId("refLines").value=code+"\t"+(old==null?"":old);
      byId("refLines").focus();
    });
  }

  function candidates(cash){
    var groups=new Map();
    accounting.accounts.forEach(function(a){
      if(a.equity)return;
      if(cash ? a.cash || accounting.tree[a.line]==="Cash and cash equivalents" : a.line) return;
      if(!groups.has(a.gl))groups.set(a.gl,{gl:a.gl,label:a.label,kind:a.kind,current:0,previous:0,prior:true});
      var g=groups.get(a.gl);
      if(a.prior)g.previous=a.balance;else{g.current=a.balance;g.prior=false;}
      g.previousMovement=/^(Income|Expense)$/.test(g.kind)?g.previous:accounting.balances?g.previous-(accounting.balances[a.gl]||0):null;
      g.movement=Math.round((g.current-(/^(Income|Expense)$/.test(g.kind)?0:g.previous))*100)/100;
    });
    return Array.from(groups.values());
  }

  function allocationTable(row){
    if(!accounting)return "";
    var cash=/^CF_/.test(row.code);
    var direct=(cash?accounting.cashOptions:accounting.options).some(function(o){return o.code===row.code;});
    var all=candidates(cash);
    function table(zero){
      return '<table class="norm-source-table"><thead><tr><th>Account</th><th>FY'+data.meta.yearCurrent+' A$</th><th>FY'+data.meta.yearPrior+' A$</th><th>Current activity / change A$</th><th>Prior activity / change A$</th><th></th></tr></thead><tbody>'+
        all.filter(function(a){return zero===(cash?a.movement===0&&!a.previousMovement:!a.current&&!a.previous);}).map(function(a){
          return '<tr><td>'+esc(a.gl+" "+a.label)+'</td><td class="norm-amount">'+decimal(a.current,2)+'</td><td class="norm-amount">'+decimal(a.previous,2)+'</td><td class="norm-amount">'+decimal(a.movement,2)+'</td><td class="norm-amount">'+(a.previousMovement==null?'<span title="Opening balance or financial type missing">—</span>':decimal(a.previousMovement,2))+'</td><td>'+
            (direct && !(a.prior&&data.meta.approvedPrior)?'<button type="button" data-allocate="'+esc(a.gl)+'" data-prior="'+(a.prior?1:0)+'">Allocate to this line</button>':'')+'</td></tr>';
        }).join("")+'</tbody></table>';
    }
    var missing=cash && row.comparative && (data.adopted || cashFlowIssues().some(function(i){return i.year===data.meta.yearPrior && i.code==="CASH_FLOW_SOURCE";}));
    return (missing?'<p>Partial calculation · income and expenses use annual activity. Opening balances missing for these movements</p>'+accounting.accounts.filter(function(a){
      return a.prior && a.cash && a.cash!=="N/A" && !/^(Income|Expense)$/.test(a.kind);
    }).map(function(a){return '<p>'+esc(a.cash+" · "+a.gl+" "+a.label+" · closing A$ "+decimal(a.balance,2))+'</p>';}).join(""):"")+
      '<details class="norm-accounting-controls" open><summary>Missing '+(cash?"cash flow":"financial")+' classifications ('+all.length+')</summary>'+
      (cash?'<p>Debit balances positive. Income and expenses show annual activity. Balance sheet movement is closing less opening. Use Map or remap for N/A.</p>':'')+
      table(false)+'<details><summary>Zero balances or movements</summary>'+table(true)+'</details></details>';
  }

  function cashPanel(){
    var priorMissing=cashFlowIssues().some(function(i){return i.code==="CASH_FLOW_SOURCE" && i.year===data.meta.yearPrior;});
    return (priorMissing?'<p>Comparative activity is partial. Income and expense contributions alone do not establish receipts and payments.</p>'+
      (data.canReference?'<button type="button" id="adopt">Adopt published comparative cash figures</button>':''):'')+
      '<details class="norm-accounting-controls" id="cashBook"><summary>Draft cash flow journals · '+accounting.cashBooks.length+'</summary>'+
      '<p>Enter signed A$ including cents. Positive increases net cash, negative decreases it. Payments appear as positive magnitudes on the face.</p>'+
      '<label>Financial year<select id="cashYear"><option>'+data.meta.yearCurrent+'</option>'+(data.meta.approvedPrior?'':'<option>'+data.meta.yearPrior+'</option>')+'</select></label><label>Journal<select id="cashPick"></select></label><p id="cashResult" role="status"></p><div id="cashFields"></div></details>';
  }

  function bindCash(){
    if(byId("adopt")) byId("adopt").onclick=function(){
      var source=prompt("Identify the independently published source and page for FY"+data.meta.yearPrior);
      if(source && confirm("As baseline Owner I confirm these published comparative figures for the reporting set.")) postAccounting("adopt",{reason:source});
    };
    var year=byId("cashYear"),pick=byId("cashPick");
    function list(){
      pick.innerHTML='<option value="0">New cash journal</option>'+accounting.cashBooks.filter(function(j){return String(j.year)===year.value;}).map(function(j){
        return '<option value="'+j.id+'">'+esc("#"+j.id+" "+j.description)+'</option>';
      }).join("");
      edit();
    }
    function edit(){
      byId("cashResult").textContent="";
      var j=accounting.cashBooks.find(function(x){return x.id===Number(pick.value);});
      if(rejected && rejected.accountingEntries && byId("accountingMessage").dataset.action==="cash" && pick.value===rejected.accountingJournalId &&
          Number(year.value)===(rejected.accountingPrior?data.meta.yearPrior:data.meta.yearCurrent)){
        j={id:Number(pick.value),description:rejected.reason,entries:rejected.accountingEntries,nonCash:rejected.nonCash};
      }
      byId("cashFields").innerHTML='<label class="journal-description">Reason and non-cash explanation<textarea id="cashReason" rows="4" maxlength="500">'+esc(j?j.description:"")+'</textarea></label><label class="cash-explanation"><input type="checkbox" id="nonCash" '+(j&&j.nonCash?'checked':'')+'>Explained non-cash adjustment (otherwise balance to zero)</label><div id="effects"></div><output id="cashTotals" aria-live="polite"></output><p id="cashError" role="alert"></p><button type="button" id="moreCash">Add line</button><button type="button" id="saveCash">Save and recalculate</button>'+(j&&j.id?'<button type="button" id="removeCash">Remove journal</button>':'');
      function add(entry){
        byId("effects").insertAdjacentHTML("beforeend",'<div class="norm-journal-line"><label>Cash flow category<select aria-label="Cash flow category">'+accounting.cashOptions.filter(function(o){return /^CF_/.test(o.code);}).map(function(o){
          return '<option value="'+esc(o.code)+'" '+(o.code===entry.Category?'selected':'')+'>'+esc(o.label)+'</option>';
        }).join("")+'</select></label><label>Effect A$<input type="text" inputmode="decimal" autocomplete="off" value="'+(entry.Effect==null?"":Number(entry.Effect).toFixed(2))+'"></label> <button type="button">Delete line</button></div>');
        var line=byId("effects").lastElementChild;
        line.querySelector("button").onclick=function(){line.remove();byId("cashResult").textContent="";readLines();};
        readLines();
      }
      function readLines(){
        var entries=[],net=0,error="",categories=new Set(),explained=byId("nonCash").checked;
        Array.from(byId("effects").children).forEach(function(line,index){
          var raw=line.querySelector("input").value.trim(),category=line.querySelector("select").value;
          if(!raw)return;
          var amount=raw.replace(/,/g,""),cents=Math.round(Number(amount)*100);
          if(!/^[+-]?(?:\d+|\d{1,3}(?:,\d{3})+)(?:\.\d{1,2})?$/.test(raw) || !Number.isSafeInteger(cents) || !cents || !Number.isSafeInteger(net+cents)){
            error=error || "Line "+(index+1)+" needs a non-zero amount in dollars with up to two decimal places.";
            return;
          }
          net+=cents;
          categories.add(category);
          entries.push({Category:category,Effect:amount});
        });
        var status=!entries.length?"No amounts":explained?"Explained non-cash adjustment":net?"Out of balance":categories.size<2?"Choose two different categories":"Balanced";
        byId("cashTotals").textContent=error?"Check amounts":"Net cash effect "+(net/100).toLocaleString("en-AU",{style:"currency",currency:"AUD"})+" · "+status;
        byId("cashError").textContent=error;
        if(!error && (!entries.length || entries.length>100)) error="Enter between 1 and 100 cash flow effects.";
        if(!error && !explained && (net || categories.size<2)) error="Reclassifications must total zero across at least two different cash flow categories.";
        if(!error && byId("cashReason").value.trim().length<5) error="Enter a reason of at least five characters.";
        return {entries:entries,error:error};
      }
      byId("cashFields").oninput=function(){byId("cashResult").textContent="";readLines();};
      (j?JSON.parse(j.entries):[{},{}]).forEach(add);
      byId("moreCash").onclick=function(){add({});};
      function save(remove){
        var lines=readLines();
        if(!remove && lines.error){byId("cashError").textContent=lines.error;return;}
        var entries=remove?[]:lines.entries;
        byId("saveCash").disabled=true;
        if(j&&j.id)byId("removeCash").disabled=true;
        byId("cashResult").textContent="Recalculating cash flows…";
        postAccounting(remove?"removeCash":"cash",{accountingPrior:Number(year.value)===data.meta.yearPrior?1:0,accountingJournalId:pick.value,
          nonCash:byId("nonCash").checked?1:0,reason:byId("cashReason").value,accountingEntries:JSON.stringify(entries)});
      }
      byId("saveCash").onclick=function(){save(false);};
      if(j&&j.id)byId("removeCash").onclick=function(){if(confirm("Remove this cash journal?"))save(true);};
    }
    var query=new URLSearchParams(location.search),saved=query.get("cashJournal");
    if(saved!==null && query.get("cashPrior")==="1" && year.options.length>1)year.selectedIndex=1;
    year.onchange=list;pick.onchange=edit;list();
    var message=byId("accountingMessage");
    if(message && /^(cash|removeCash)$/.test(message.dataset.action)){
      if(rejected){
        year.selectedIndex=Number(rejected.accountingPrior);
        list();
        pick.value=rejected.accountingJournalId;
        edit();
      }
      byId("cashBook").open=true;
      byId("cashError").textContent=message.textContent;
    }else if(saved!==null && Array.from(pick.options).some(function(o){return o.value===saved;})){
      byId("cashBook").open=true;
      pick.value=saved;
      edit();
      byId("cashResult").textContent=saved==="0"?"Journal removed and cash flows recalculated.":"Journal #"+saved+" saved and cash flows recalculated.";
    }
  }

  document.addEventListener("dblclick",function(e){
    var b=e.target.closest("[data-round]");
    if(!b)return;
    var i=Number(b.dataset.period),r=activeReconciliationNote().rows.find(function(r){return r.code===b.dataset.code;});
    var v=i?r.prior:r.current,proposed=v.manual+r.reference[i]-v.reported;
    if(Math.abs(proposed)<=1 && confirm(r.label+" FY"+(i?data.meta.yearPrior:data.meta.yearCurrent)+" (A$000)\nCurrent "+number(v.reported)+" · reference "+number(r.reference[i])+"\nReplace adjustment "+number(v.manual)+" with "+number(proposed)+"?"))
      postAccounting("rounding",{accountingPrior:i,accountingLine:r.code,accountingAmount:proposed});
  });

  function reconciliationCells(shown, reference, code, column) {
    var note=activeReconciliationNote();
    var row=note && note.rows.find(function(r){return r.code===code;});
    var value=row && row[column?"prior":"current"];
    var attrs=' data-code="'+esc(code)+'" data-period="'+column+'"';
    var proposed=value && value.manual+reference-shown;
    var shortcut=value && value.canRound && !row.partial[column] && reference!=null && shown!=null &&
      Math.abs(reference-shown)===1 && Math.abs(proposed)<=1 && !(column && data.meta.approvedPrior);
    var edit=data.canReference ? '<button type="button" class="norm-figure" data-correct'+attrs+' title="Correct reference">'+(reference==null?'—':number(reference))+'</button>' : (reference==null?'—':number(reference));
    var difference = shown == null || reference == null ? null : shown - reference;
    return '<td class="norm-amount">' + edit + '</td>' +
      '<td class="norm-amount' + (difference ? ' norm-difference' : '') + '"' + (shortcut?' data-round'+attrs+' title="Double-click to confirm rounding" style="cursor:pointer"':'')+'>' +
      (difference == null ? 'N/A' : number(difference)) + '</td>';
  }

  function reconciliationColumns(label, includeNotes) {
    return '<tr><th rowspan="2" scope="col">' + esc(label) + '</th>' +
      (includeNotes ? '<th rowspan="2" scope="col">Notes</th>' : '') +
      '<th colspan="3" scope="colgroup">FY' + esc(data.meta.yearCurrent) + ' current</th>' +
      '<th colspan="3" scope="colgroup">FY' + esc(data.meta.yearPrior) + ' comparative</th></tr>' +
      '<tr><th scope="col">NORM</th><th scope="col">Reference</th><th scope="col">Difference</th>' +
      '<th scope="col">NORM</th><th scope="col">Reference</th><th scope="col">Difference</th></tr>';
  }

  function activeReconciliationNote() {
    return reconciliationNotes.filter(function (note) {
      return window.location.hash === "#" + noteId(note.note);
    })[0];
  }

  var rejected=byId("accountingMessage") && JSON.parse(sessionStorage.getItem("normRestore")||"null");
  rejected=rejected && rejected.run===data.meta.runId && rejected.action===byId("accountingMessage").dataset.action?rejected.fields:null;
  var pendingChanges=[],busy=false;
  function batchControls(tools){
    tools.insertAdjacentHTML("afterbegin",'<div id="batch"><label><input id="defer" type="checkbox"> Automatically recalculate after each financial change</label> <button type="button" id="applyBatch" hidden>Recalculate saved changes</button><span role="status" id="batchStatus"></span></div>');
    byId("applyBatch").onclick=function(){postAccounting("calculate",{});};
    function labels(){
      document.querySelectorAll("#saveCash,#saveJournal,#configuredSave,#saveEquity,#directMapSave,#saveRounding").forEach(function(b){
        if(!b.dataset.immediate)b.dataset.immediate=b.textContent;
        var text=!byId("defer").checked?"Save for recalculation":b.dataset.immediate;
        if(text!==b.textContent)b.textContent=text;
      });
    }
    byId("defer").onchange=labels;labels();
    new MutationObserver(labels).observe(document.body,{childList:true,subtree:true});
    window.addEventListener("beforeunload",function(e){if(busy){e.preventDefault();e.returnValue="";}});
  }
  async function saveBatch(form,action,values){
    if(busy)return;
    busy=true;
    var status=byId("batchStatus"),apply=byId("applyBatch");
    var fields=new FormData(form);
    fields.set("stage","1");
    form.remove();
    sessionStorage.removeItem("normRestore");
    status.textContent=action==="calculate"?"Recalculating…":"Saving…";
    try{
      var response=await fetch(form.action,{method:"POST",body:fields});
      var result=await response.json();
      if(!response.ok||result.message)throw Error(result.message||"Check the draft and retry.");
      if(result.run){
        pendingChanges=[];busy=false;
        location.assign("NORM_Statements.aspx?reconcile=soci&run="+result.run+location.hash);
        return;
      }
      pendingChanges.push((values.accountingPrior?"Comparative ":"")+({journal:"Journal",removeJournal:"Journal removal",map:"Mapping",rounding:"Rounding",cash:"Cash journal",removeCash:"Cash journal removal",equityMap:"Equity mapping"}[action])+" "+(values.accountingGl||values.accountingLine||values.accountingDescription||values.reason||values.accountingJournalId||""));
      byId("defer").disabled=true;
      document.body.classList.add("stale08");
      apply.hidden=false;
      byId("showBook").disabled=byId("printStatements").disabled=true;
      status.textContent="Awaiting recalculation · "+(result.pending||pendingChanges.length)+" saved. Figures and lists still show the previous calculation. "+pendingChanges.join(" · ");
      if(byId("closeTrace"))byId("closeTrace").click();
      if(action==="journal"||action==="cash")renderStatement();
    }catch(err){
      status.textContent="Check saved changes in Mapping if interrupted. "+err.message;
      alert(status.textContent);
    }finally{busy=false;}
  }
  function postAccounting(action, values) {
    var stage=byId("defer")&&!byId("defer").checked&&["map","equityMap","cash","removeCash","journal","removeJournal","rounding","calculate"].includes(action);
    if(busy)return;
    if(!stage&&pendingChanges.length)return alert("Recalculate saved changes first.");
    var form = document.createElement("form");
    form.method = "post";
    form.action = "NORM_Statements.aspx?reconcile=soci&run=" + encodeURIComponent(data.meta.runId);
    form.action += window.location.hash;
    if(action==="preview"){
      form.enctype="multipart/form-data";
      var upload=byId("referenceFile");
      upload.name="book";
      form.appendChild(upload);
    }
    if(action!=="template") sessionStorage.setItem("normRestore",JSON.stringify({hash:location.hash,y:window.scrollY,code:values.accountingLine||values.accountingTarget,
      action:action,run:data.meta.runId,release:data.meta.release,fields:values}));
    values.accountingAction = action;
    values.accountingToken = accounting.token;
    values.accountingReturn = window.location.hash.slice(1);
    Object.keys(values).forEach(function (name) {
      var field = document.createElement("input");
      field.type = "hidden";
      field.name = name;
      field.value = values[name];
      form.appendChild(field);
    });
    if(stage)return saveBatch(form,action,values);
    document.body.appendChild(form);
    form.submit();
  }

  function accountOptions(accounts, selected) {
    return '<option value="">Choose GL account</option>' + accounts.map(function (entry) {
      return '<option value="' + esc(entry.gl) + '"' + (entry.gl === selected ? ' selected' : '') +
        '>' + esc(entry.gl + ' · ' + (entry.label || '') + ' · ' + (entry.equity?accounting.equityOptions[entry.equity.code]:(entry.line || 'Unmapped'))) + '</option>';
    }).join('');
  }

  function mappingOptions(options) {
    return options.map(function (option) {
      return '<option value="' + esc(option.code) + '">' + esc(option.label + ' · ' + option.code) + '</option>';
    }).join('');
  }

  function configuredPanel(){
    if(!accounting || !accounting.configured) return "";
    return '<details class="norm-accounting-controls" id="configuredMappings"><summary>Configured account mappings</summary>'+
      '<p>These rules apply across both years, including accounts absent from the trial balances. Select an account to edit one mapping at a time.</p>'+
      '<label>GL number or description<input type="search" id="mappingSearch"></label>'+
      '<label>Conflicts only<input type="checkbox" id="mappingConflicts"></label><span id="mappingCount"></span>'+
      '<select id="mappingList" aria-label="Configured accounts" size="7" style="display:block;width:100%"></select>'+
      '<div id="mappingEdit" hidden><p id="mappingDetail"></p>'+
      '<label>Financial classification<select id="configuredLine"><option value="~">Keep financial mapping</option>'+
      '<option value="clear">Remove financial mapping and note</option>'+mappingOptions(accounting.options)+'</select></label>'+
      '<label>Cash-flow classification<select id="configuredCash"><option value="~">Keep cash-flow mapping</option>'+
      '<option value="">Remove cash-flow mapping</option>'+mappingOptions(accounting.cashOptions)+'</select></label>'+
      '<label>Equity role<select id="configuredRole"><option value="">Unassigned</option>'+
      Object.keys(accounting.equityOptions).map(function(k){return '<option value="'+esc(k)+'">'+esc(accounting.equityOptions[k])+'</option>';}).join('')+
      '</select></label><label>Required equity account<input type="checkbox" id="configuredRequired"></label>'+
      '<label>Reason for mapping change<input id="configuredReason" maxlength="500"></label>'+
      '<button type="button" id="configuredSave">Save mapping and recalculate</button><p role="alert" id="configuredError"></p></div></details>';
  }

  function bindConfigured(){
    var list=byId("mappingList"), current, imported=new Map();
    accounting.accounts.forEach(function(a){if(a.label) imported.set(a.gl,a.label);});
    function conflict(a){return a.line && a.equity;}
    function describe(a){
      return (conflict(a)?"Conflict · ":"")+a.gl+" · "+(a.label || imported.get(a.gl) || "No description")+
        " · "+[a.kind,a.line,a.note,a.cash,a.equity && accounting.equityOptions[a.equity.code]].filter(Boolean).join(" · ");
    }
    function select(){
      current=list.value===""?null:accounting.configured[Number(list.value)];
      byId("mappingEdit").hidden=!current;
      if(!current)return;
      byId("mappingDetail").textContent=describe(current)+(conflict(current)?" — Remove the financial mapping or set the equity role to Unassigned.":"");
      byId("configuredLine").value=byId("configuredCash").value="~";
      byId("configuredRole").value=current.equity?current.equity.code:"";
      byId("configuredRequired").checked=!!(current.equity && current.equity.mandatory);
      byId("configuredReason").value=byId("configuredError").textContent="";
    }
    function filter(){
      var term=byId("mappingSearch").value.trim().toLowerCase(),only=byId("mappingConflicts").checked;
      list.innerHTML=accounting.configured.map(function(a,i){
        var label=describe(a);
        if((only && !conflict(a)) || (label+" "+(imported.get(a.gl)||"")).toLowerCase().indexOf(term)<0)return "";
        return '<option value="'+i+'">'+esc(label)+'</option>';
      }).join("");
      byId("mappingCount").textContent=list.length+" of "+accounting.configured.length+" accounts";
      list.selectedIndex=list.length===1?0:-1;
      select();
    }
    byId("mappingSearch").oninput=byId("mappingConflicts").onchange=filter;
    list.onchange=select;
    byId("mappingEdit").oninput=function(){byId("configuredError").textContent="";};
    byId("configuredSave").onclick=function(){
      var role=byId("configuredRole").value, mandatory=byId("configuredRequired").checked;
      var equity=role!==(current.equity?current.equity.code:"") || (role && current.equity.mandatory!==mandatory);
      var line=byId("configuredLine").value,cash=byId("configuredCash").value,financial=line!=="~" || cash!=="~";
      var reason=byId("configuredReason").value.trim(),error=byId("configuredError");
      if(equity && financial){error.textContent="Save equity changes separately from financial and cash-flow changes.";return;}
      if((!equity && !financial) || reason.length<5){error.textContent="Change a mapping and enter a reason of at least five characters.";return;}
      if(equity) postAccounting("equityMap",{accountingReason:reason,accountingEntries:JSON.stringify([{Gl:current.gl,Component:role,Mandatory:mandatory}])});
      else postAccounting("map",{accountingGl:current.gl,accountingTarget:line,accountingCash:cash,accountingReason:reason});
    };
    filter();
    if(rejected && rejected.accountingGl){
      byId("mappingSearch").value=rejected.accountingGl;
      filter();
      if(current && current.gl===rejected.accountingGl){
        byId("configuredLine").value=rejected.accountingTarget;
        byId("configuredCash").value=rejected.accountingCash;
        byId("configuredReason").value=rejected.accountingReason;
        byId("configuredError").textContent=byId("accountingMessage").textContent;
        byId("configuredMappings").open=true;
      }
    }
  }

  function equityPanel() {
    var checks='<details id="equityEvidence"><summary>Equity · '+data.equityChecks.map(function(c){
      var v=data.validations.find(function(x){return x.code==="NET_ASSETS_EQUAL_EQUITY_"+c.year;});
      return 'FY'+c.year+(c.displayOk?' presentation reconciled':' check presentation')+
        (c.ok?(v && v.result==="Warning"?" · limited precision":""):v && v.decision && v.decision.Accepted?" · acknowledged":" · review accounting");
    }).join(' / ')+'</summary>'+data.equityChecks.map(function(item){
      return '<p>'+esc(item.accounting)+'<br>'+esc(item.presentation)+item.notes.map(function(note){return '<br>'+esc(note);}).join("")+'</p>';
    }).join("")+'</details>';
    if(!accounting || !accounting.equityOptions) return checks;
    var rows=new Map();
    accounting.accounts.forEach(function(a){
      if(a.line && !a.equity) return;
      if(!rows.has(a.gl))rows.set(a.gl,{gl:a.gl,label:a.label,rule:a.equity});
      rows.get(a.gl)[a.prior?'prior':'current']=a.balance;
    });
    function amount(n){return n==null?'Absent':decimal(n,2);}
    var history="";
    if(data.canReference && accounting.hasPrior && !data.meta.approvedPrior){
      var previous=data.openingEquity || {};
      function field(key,label){
        var value=previous[key];
        if(value==null) value=(reconciliation[key+"_AOB_OPB"]||[])[1];
        return '<label>'+label+'<input type="number" step="1" id="'+key+'Close" value="'+esc(value)+'"></label>';
      }
      history='<details class="norm-accounting-controls"><summary>Adopt FY'+(data.meta.yearPrior-1)+' closing equity</summary>'+
        '<p>Check the published close in whole A$ thousands. Values default to the last adoption or the published comparative opening. Enter zero explicitly. The TB remainder is a working estimate. Exact historical dollars are unknown.</p>'+
        '<p>Remove duplicate opening journals first. Use opening adjustments only for separate reportable restatements.</p>'+
        field("EQU_CON","Contributed equity")+field("EQU_RET","Retained earnings")+field("EQU_RES","Reserves")+
        '<label>Source document and page<input id="closeSource" maxlength="500"></label>'+
        '<button type="button" id="adoptEquity">Adopt and recalculate</button></details>';
    }
    return checks+history+'<details class="norm-accounting-controls" id="equityRules"><summary>Equity account mappings</summary>'+
      '<p>Choose a role for each equity GL. Rules apply to both years. Required accounts must have a source row. Balances below are signed TB dollars.</p>'+
      '<p>The current opening is the previous close. Correct the source or adopt historical balances. Use opening adjustments for reportable restatements. A source-only journal leg reconciles a TB opening to the carried balance without posting it twice. Select revaluation only when the entire reserve change represents OCI. For a mixed change, use reserve balance and a balanced journal to reclassify the unassigned amount.</p>'+
      '<div class="norm-table-scroll"><table class="norm-source-table"><thead><tr><th>Account</th><th>Current</th><th>Comparative</th><th>Equity role</th><th>Required</th></tr></thead><tbody>'+
      Array.from(rows.values()).map(function(a){
        var code=a.rule?a.rule.code:"";
        return '<tr data-equity-gl="'+esc(a.gl)+'"><td>'+esc(a.gl+' · '+a.label)+'</td><td>'+amount(a.current)+'</td><td>'+amount(a.prior)+
          '</td><td><select aria-label="Role for '+esc(a.gl)+'"><option value="">Unassigned</option>'+
          Object.keys(accounting.equityOptions).map(function(key){
            return '<option value="'+esc(key)+'"'+(code===key?' selected':'')+'>'+esc(accounting.equityOptions[key])+'</option>';
          }).join('')+'</select></td><td><input type="checkbox" aria-label="Required '+esc(a.gl)+'"'+(a.rule && a.rule.mandatory?' checked':'')+'></td></tr>';
      }).join('')+'</tbody></table></div><label>Reason<input id="equityReason" maxlength="500"></label>'+
      '<button type="button" id="saveEquity">Save equity mappings and recalculate</button><p id="equityError" role="alert"></p></details>';
  }

  function confirmRestatement(){
    return confirm("Opening adjustments will be added to adopted balances. Cancel if they cover the same correction. Confirm only for a separate formal restatement.");
  }

  function bindEquity(){
    if(byId("adoptEquity")) byId("adoptEquity").onclick=function(){
      var formal=accounting.journals.some(function(j){
        return j.prior && j.entries.some(function(e){return /_ADJ$/.test(e.movement);});
      });
      if(formal && !confirmRestatement()) return;
      postAccounting("adoptEquity",{con:byId("EQU_CONClose").value,ret:byId("EQU_RETClose").value,
        res:byId("EQU_RESClose").value,reason:byId("closeSource").value,formal:formal?1:0});
    };
    byId("saveEquity").onclick=function(){
      var changes=[],reason=byId("equityReason").value.trim();
      byId("equityRules").querySelectorAll("[data-equity-gl]").forEach(function(row){
        var select=row.querySelector("select"), required=row.querySelector("input");
        var original=select.querySelector("[selected]");
        if(select.value===(original?original.value:"") && (!select.value || required.checked===required.defaultChecked))return;
        changes.push({Gl:row.dataset.equityGl,Component:select.value,Mandatory:required.checked});
      });
      if(!changes.length || reason.length<5){
        byId("equityError").textContent="Change a mapping and enter a reason of at least five characters.";
        return;
      }
      postAccounting("equityMap",{accountingReason:reason,accountingEntries:JSON.stringify(changes)});
    };
  }

  function journalPanel() {
    if (!accounting || !accounting.installed) return '';
    return '<details class="norm-accounting-controls" id="draftJournals"><summary>Draft accounting journals</summary>' +
      '<p>Enter non-cash journal lines in dollars and cents. Debit and credit totals must match.</p>' +
      '<label>Financial year<select id="journalYear"><option value="0">FY' + esc(data.meta.yearCurrent) + '</option>' +
      (accounting.hasPrior && !data.meta.approvedPrior ? '<option value="1">FY' + esc(data.meta.yearPrior) + '</option>' : '') + '</select></label>' +
      '<label>Journal<select id="journalSelect"></select></label><div id="journalFields"></div></details>';
  }

  function bindJournals() {
    if (!accounting || !accounting.installed) return;
    var year = byId("journalYear");
    if (!year) return;
    var picker = byId("journalSelect");
    var fields = byId("journalFields");
    function selectedJournals() {
      return (accounting.journals || []).filter(function (item) { return item.prior === (year.value === "1"); });
    }
    function fill() {
      picker.innerHTML = '<option value="0">New journal</option>' + selectedJournals().map(function (item) {
        return '<option value="' + esc(item.id) + '">' + esc(item.description) + '</option>';
      }).join('');
      edit();
    }
    function edit(attempt) {
      var chosen = selectedJournals().filter(function (item) { return String(item.id) === picker.value; })[0];
      if(attempt && attempt.accountingEntries)chosen={id:Number(picker.value),description:attempt.accountingDescription,
        entries:JSON.parse(attempt.accountingEntries).map(function(l){return {gl:l.Gl,signed:l.Debit-l.Credit,movement:l.Movement};})};
      var options = accounting.accounts.filter(function (account) {
        if(account.equity)return account.prior === (year.value === "1");
        return account.prior === (year.value === "1") && account.line && account.line !== "CSH_COH" &&
          accounting.options.some(function (option) { return option.code === account.line; });
      });
      fields.innerHTML = '<label class="journal-description">Description<textarea id="journalDescription" rows="3" maxlength="240">' +
        esc(chosen && chosen.description) + '</textarea></label><div id="journalLines"></div><output id="journalTotals" aria-live="polite"></output>' +
        '<button type="button" id="addJournalLine">Add line</button><button type="button" id="saveJournal">Save journal and recalculate</button>' +
        (chosen && chosen.id ? '<button type="button" id="removeJournal">Remove journal</button>' : '') + '<p id="journalError" role="alert"></p>';
      function totals(){
        var debit=0, credit=0, valid=true;
        byId("journalLines").querySelectorAll("input").forEach(function(input){
          if(!input.validity.valid) valid=false;
          var cents=Math.round(Number(input.value)*100);
          if(input.dataset.side==="debit") debit+=cents; else credit+=cents;
        });
        function dollars(n){return (n/100).toLocaleString("en-AU",{style:"currency",currency:"AUD"});}
        byId("journalTotals").textContent="Debits "+dollars(debit)+" · Credits "+dollars(credit)+" · "+
          (!valid?"Check amounts":debit!==credit?"Out of balance by "+dollars(Math.abs(debit-credit)):debit?"Balanced":"No amounts");
      }
      fields.oninput = function () { var status=fields.querySelector("[role=status]");if(status)status.remove(); byId("journalError").textContent = ""; totals(); };
      function append(entry) {
        var group = document.createElement("div");
        group.className = "norm-journal-line";
        group.innerHTML = '<label>Account<select>' + accountOptions(options, entry.gl) +
          '</select></label><label>Debit ($)<input type="number" step="0.01" min="0" data-side="debit" value="' +
          esc(entry.signed > 0 ? entry.signed.toFixed(2) : '') + '"></label><label>Credit ($)<input type="number" step="0.01" min="0" data-side="credit" value="' +
          esc(entry.signed < 0 ? (-entry.signed).toFixed(2) : '') + '"></label><button type="button">Remove line</button>';
        var account=group.querySelector("select");
        var movement=document.createElement("label");
        group.insertBefore(movement,account.parentElement.nextSibling);
        function classify(selected){
          var a=options.find(function(item){return item.gl===account.value;});
          movement.innerHTML="";
          if(!a || !a.equity){
            movement.innerHTML='Equity movement<select disabled><option>Not applicable</option></select>';
            return;
          }
          var role=a.equity.code;
          movement.innerHTML='Equity movement<select class="equityMovement"><option value="">Choose movement</option>'+
            Object.keys(accounting.movements).filter(function(code){
              return code.slice(0,7)===role.slice(0,7) && (!code.endsWith("_ALIGN") || (year.value==="0" && role.endsWith("_OPB")));
            }).map(function(code){
              return '<option value="'+esc(code)+'"'+(selected===code?' selected':'')+'>'+esc(accounting.movements[code])+'</option>';
            }).join('')+'</select>';
        }
        account.onchange=function(){classify("");};
        classify(entry.movement);
        group.querySelector("button").onclick = function () { group.remove(); totals(); };
        byId("journalLines").appendChild(group);
        totals();
      }
      (chosen ? chosen.entries : [{}, {}]).forEach(append);
      byId("addJournalLine").onclick = function () { append({}); };
      if (chosen && chosen.id) byId("removeJournal").onclick = function () {
        if (window.confirm("Remove this draft journal and recalculate?"))
          postAccounting("removeJournal", { accountingPrior: year.value, accountingJournalId: picker.value });
      };
      byId("saveJournal").onclick = function () {
        var lines = Array.prototype.map.call(byId("journalLines").children, function (line) {
          var movement=line.querySelector(".equityMovement");
          return { Movement:movement?movement.value:null, Gl: line.querySelector("select").value, Debit: line.querySelector("[data-side=debit]").value || "0",
            Credit: line.querySelector("[data-side=credit]").value || "0" };
        });
        var debit = 0, credit = 0;
        var valid = lines.every(function (line) {
          if (line.Movement==="" || !line.Gl || !/^\d+(\.\d{1,2})?$/.test(line.Debit) || !/^\d+(\.\d{1,2})?$/.test(line.Credit)) return false;
          var d = Math.round(Number(line.Debit) * 100), c = Math.round(Number(line.Credit) * 100);
          debit += d; credit += c;
          return (d > 0) !== (c > 0);
        });
        var description = byId("journalDescription").value.trim();
        if (!valid || debit <= 0 || debit !== credit || !Number.isSafeInteger(debit) || !description) {
          byId("journalError").textContent = "Enter a description and balanced debit and credit lines in dollars and cents.";
          return;
        }
        var formal=data.openingEquity && year.value==="1" && lines.some(function(l){return /_ADJ$/.test(l.Movement);});
        if(formal && !confirmRestatement()) return;
        postAccounting("journal", { formal:formal?1:0, accountingPrior: year.value, accountingJournalId: picker.value,
          accountingDescription: description, accountingEntries: JSON.stringify(lines) });
      };
    }
    year.onchange = fill;
    picker.onchange = edit;
    var query=new URLSearchParams(location.search),saved=query.get("journal");
    var attempt=rejected && byId("accountingMessage").dataset.action==="journal"?rejected:null;
    if(attempt||saved!==null)year.value=attempt?attempt.accountingPrior:query.get("journalPrior");
    fill();
    if(attempt||saved!==null){
      var selected=attempt?attempt.accountingJournalId:saved;
      if(!Array.from(picker.options).some(function(o){return o.value===selected;}))return;
      picker.value=selected;
      byId("draftJournals").open=true;
      edit(attempt);
      if(attempt)byId("journalError").textContent=byId("accountingMessage").textContent;
      else fields.insertAdjacentHTML("afterbegin",'<p role="status">'+(saved==="0"?"Journal removed":"Journal #"+esc(saved)+" saved")+' and statements recalculated.</p>');
    }
  }

  function renderReconciliationNote(note) {
    var group = null;
    var rows = note.rows.map(function (line, index) {
      var section = '';
      if (line.group && line.group !== group) {
        group = line.group;
        section = '<tr class="norm-section-row"><th colspan="7">' + esc(group) + '</th></tr>';
      }
      var cells = ["current", "prior"].map(function (period, column) {
        var value = line[period];
        var year = column ? data.meta.yearPrior : data.meta.yearCurrent;
        return '<td class="norm-amount">' + (value ?
          '<button type="button" class="norm-figure" data-note-row="' + index + '" data-period="' + period +
          '" aria-label="' + esc(line.label + ', FY' + year + ', trace NORM amount ' + number(value.reported)) + '">' +
          number(value.reported) + '</button>' + mark(indicator(line.partial[column] ? null : value.reported, line.reference && line.reference[column], line.partial[column]),value.manual) : '0'+mark(indicator(null,null,true),0)) + '</td>' +
          reconciliationCells(value && !line.partial[column] ? value.reported : null, line.reference && line.reference[column], line.code, column);
      }).join('');
      return section + '<tr class="norm-financial-row ' + esc(line.type) + '" data-line-code="' +
        esc(line.code) + '"><th scope="row">' + esc(line.label) + '</th>' + cells + '</tr>';
    }).join('');
    var documentBody = byId("statementDocument");
    documentBody.innerHTML = '<header class="norm-document-head"><span class="norm-kicker">' +
      esc(data.meta.entity) + ' · Departmental · Draft</span>' +
      '<h1 id="' + noteId(note.note) + '">Note ' + esc(note.note.replace("-assets","")) + ' · ' + esc(note.title) + '</h1>' +
      '<p>For the year ended 30 June ' + esc(data.meta.yearCurrent) + '</p>' +
      '<div class="norm-document-meta"><span>Configuration: ' + esc(data.meta.release) +
      '</span><span>Run #' + esc(data.meta.runId) + '</span>' +
      (note.comparativeRun ? '<span>Comparative run #' + esc(note.comparativeRun) + '</span>' : '') + '</div>' +
      '<p><a href="' + (note.balanceSheet ? '#sofp">Back to Financial Position' :
        '#soci">Back to Statement of Comprehensive Income') + '</a>' +
      (note.note === "2.3B" ? ' · <a href="#note-1-2c">Revenue from Government</a>' : '') +
      (note.note === "1.2C" && reconciliationNotes.some(function (item) { return item.balanceSheet; }) ?
        ' · <a href="#note-2-3b">Contract liabilities and financial position</a>' : '') + '</p>' +
      '<details><summary>Amounts and rounding</summary>Amounts in A$ thousands. Select a NORM amount for sources. Double-click an eligible difference of one to review rounding.</details></header>' +
      associated(note).map(function(d){return blockPair(d,"Before");}).join("")+
      '<div class="norm-table-scroll"><table class="norm-financial-table norm-reconcile-table norm-note-reconcile">' +
      '<thead>' + reconciliationColumns("Note line", false) + '</thead><tbody>' + rows + '</tbody></table></div>' +
      associated(note).map(function(d){return (d.narrative?"<p>"+esc(d.narrative)+"</p>":"")+blockPair(d,"After")+editText("Note|"+d.code,d.title);}).join("")+
      journalPanel() + '<footer class="norm-document-foot">' + (note.note === "2.3B" ?
        'Presentation adjustments carry into displayed liabilities and net assets.' :
        'Review individual lines even where the total agrees.') +
      (note.currentGap || note.priorGap ? '<p>Manual presentation effect on operating result less effect on net assets (A$000). FY' +
        esc(data.meta.yearCurrent) + ' ' + number(note.currentGap) + ' · FY' + esc(data.meta.yearPrior) + ' ' + number(note.priorGap) + '.</p>' : '') + '</footer>';
    bindJournals();
    Array.prototype.forEach.call(documentBody.querySelectorAll("button[data-note-row]"), function (button) {
      button.addEventListener("click", function () {
        var row = note.rows[Number(button.getAttribute("data-note-row"))];
        var period = button.getAttribute("data-period");
        var prior = period === "prior";
        var value = row[period];
        openTrace({ label: row.label, code: row.code, note: note.note, runId: value.runId, comparative: prior,
          reported: value.reported, computed: value.underlying, sources: value.sources,
          noteRounding: { effect: value.rounding, manual: value.manual, canRound: value.canRound,
            reference: row.reference && row.reference[prior ? 1 : 0] } }, button);
      });
    });
  }

  function renderStatement() {
    var statement = currentStatement();
    if (reconciliation) document.querySelectorAll(".ar-nav a").forEach(function (link) {
      if (link.hash === "#" + activeCode.toLowerCase()) link.setAttribute("aria-current","page");
      else link.removeAttribute("aria-current");
    });
    byId("statementDocument").classList.toggle("norm-administered-document", !!statement.administered);
    byId("statementDocument").classList.toggle("norm-notes-document", statement.layout === "notes");
    var reconciliationNote = activeReconciliationNote();
    if (reconciliationNote) {
      renderReconciliationNote(reconciliationNote);
      return;
    }
    if (statement.layout === "notes") { renderNotes(statement); return; }
    if (statement.layout === "adminNotes") { renderAdministeredNotes(statement); return; }
    if (statement.layout === "assetMovement") { renderAssetMovement(statement); return; }
    var publicationItems=!reconciliation&&data.publication?NORMBook.hierarchy(data):null;
    var currentYear = data.meta.yearCurrent;
    var priorYear = data.meta.yearPrior;
    var rows = (statement.rows || []).map(function (row, index) {
      if (row.type === "section" || row.type === "subsection" || row.type === "major" || row.type === "lead") {
        return '<tr class="norm-section-row ' + esc(row.type) + (statement.administered ? ' administered' : '') +
          '"><th colspan="' + (reconciliation ? 8 : 5) + '">' + esc(row.label) + '</th></tr>';
      }
      if (data.baseline && /^CF_/.test(row.code) && row.code !== "CF_CSH_CHANGE") row.clickable = true;
      var clickable = viewMode === "preparation" && row.clickable && row.resultId;
      var current = row.resultId ? reconciliationAmount(row.reported == null ? row.computed : row.reported) : null;
      var comparative = reconciliationAmount(row.prior);
      if (data.baseline && row.reference) current = row.presented;
      var currentText = data.baseline && row.reference ? (current == null ? "0" : number(current)) : reportedNumber(row, row.computed);
      var priorText = number(reconciliation ? comparative : row.prior);
      if (row.reference && comparative == null) priorText = "0";
      if(row.equity && current==null)currentText="Incomplete";
      if(row.equity && comparative==null)priorText="Incomplete";
      var expected = row.reference || [row.published == null ? null : reconciliationAmount(row.published)];
      var marker = indicator(row.partial && row.partial[0] && current === 0 ? null : current, expected[0], row.partial && row.partial[0]);
      var priorMarker = row.reference ? indicator(row.partial[1] && comparative === 0 ? null : comparative, expected[1], row.partial[1]) : "";
      if(data.adopted && statement.code==="SCF") priorMarker='<span class="norm-status unknown" role="img" title="Adopted published comparative · no independent calculated tie"></span>';
      var amount = clickable
        ? '<button type="button" class="norm-figure" data-row="' + index + '"><span>' + currentText + '</span></button>'
        : '<span class="norm-figure-static">' + currentText + '</span>';
      var priorAmount = (row.priorSources || (reconciliation && /^CF_/.test(row.code) && row.code !== "CF_CSH_CHANGE")) && viewMode === "preparation"
        ? '<button type="button" class="norm-figure" data-prior-row="' + index + '">' + priorText + '</button>'
        : priorText;
      var publicNumber=publicationItems?NORMBook.publishedNote(row.note,publicationItems,row.code):row.note;
      var note = publicNumber ? '<button type="button" class="norm-note-jump" data-note="' + esc(publicNumber) + '" aria-label="Open note ' + esc(publicNumber) + '">' + esc(publicNumber) + '</button>' : '';
      var cashWorking = statement.code === "CASH" && (row.original !== undefined || row.adjustment !== undefined)
        ? '<small class="norm-cash-working">Original ' + number(row.original || 0) + ' · adjustments ' + number(row.adjustment || 0) + '</small>' : '';
      if (reconciliation) {
        var reference = Object.prototype.hasOwnProperty.call(reconciliation, row.code) ? reconciliation[row.code] : [];
        var noteTarget = reconciliationNotes.some(function (note) { return note.note === row.note; }) ? "#" + noteId(row.note) : null;
        var noteLink = noteTarget ? '<a class="norm-note-jump" href="' + noteTarget +
          '" aria-label="Open note ' + esc(row.note) + '">' + esc(row.note.replace("-assets","")) + '</a>' : esc(row.note || '');
        if (noteTarget) {
          amount = '<a class="norm-figure" href="' + noteTarget + '">' + currentText + '</a>';
          priorAmount = '<a class="norm-figure" href="' + noteTarget + '">' + priorText + '</a>';
        }
        return '<tr class="norm-financial-row ' + esc(row.type) + '" data-line-code="'+esc(row.code)+'"><th scope="row">' + esc(row.label) +
          '</th><td class="norm-note">' + noteLink + '</td><td class="norm-amount">' +
          (amount + mark(marker,row.manual&&row.manual[0])) + '</td>' + reconciliationCells(row.partial[0] ? null : current, reference[0], row.code, 0) +
          '<td class="norm-amount norm-prior">' + (priorAmount + mark(priorMarker,row.manual&&row.manual[1])) + '</td>' +
          reconciliationCells(row.partial[1] || (data.adopted && statement.code==="SCF") ? null : comparative, reference[1], row.code, 1) + '</tr>';
      }
      return '<tr class="norm-financial-row ' + esc(row.type) + (statement.administered ? ' administered' : '') + '"><th scope="row">' + esc(row.label) + cashWorking +
        '</th><td class="norm-note">' + note + '</td><td class="norm-amount">' + amount + marker +
        '</td><td class="norm-amount norm-prior">' + priorAmount + priorMarker + '</td><td class="norm-amount norm-budget">' + number(row.budget) + '</td></tr>';
    }).join("");

    var tableHead = viewMode === "publication"
      ? '<tr><th></th><th>Notes</th><th><b>' + currentYear + '</b>$\'000</th><th><b>' + priorYear + '</b>$\'000</th><th><b>Original<br>Budget</b>$\'000</th></tr>'
      : '<tr><th></th><th>Notes</th><th><b>' + currentYear + '</b><small>Current</small>$\'000</th><th><b>' + priorYear + '</b><small>Comparative</small>$\'000</th><th><b>Original Budget</b><small>' + currentYear + '</small>$\'000</th></tr>';

    if (reconciliation) {
      tableHead = reconciliationColumns("Statement line", true);
    }
    byId("statementDocument").innerHTML = '<header class="norm-document-head"><span class="norm-kicker">' +
      esc(data.meta.entity) + (reconciliation ? ' · Departmental · Draft' : '') + '</span>' +
      '<h1>' + esc(statement.title) + '</h1><p>' + (statement.atDate || statement.code === "SOFP" ? 'As at' : 'For the year ended') + ' 30 June ' + currentYear + '</p>' +
      '<div class="norm-document-meta">' + (reconciliation ? '' : '<span>Source set: ' + esc(data.meta.file) + '</span>' +
      (data.meta.priorImportId ? '<span>FY' + esc(priorYear) + ' source: Import #' + esc(data.meta.priorImportId) + ' · ' + esc(data.meta.priorFile) + '</span>' : '')) +
      '<span>Configuration: ' + esc(data.meta.release) + '</span><span>Run #' + esc(data.meta.runId) + '</span></div>' +
      (statement.administered && data.meta.administeredCurrentFallback && viewMode === "preparation" ? '<div class="norm-admin-source-warning"><strong>Current-year source control</strong><span>Published administered figures are shown until administered trial-balance mappings are activated.</span></div>' : '') +
      '<details><summary>Sources and calculation help</summary>'+
      (reconciliation?'<p>A$ thousands. Select an amount for its sources. Difference equals NORM less reference. A missing reference leaves the comparison blank. Incomplete means a required source is missing. Double-click an eligible note difference of one to review rounding.</p>':'')+
      renderSourceEvidence()+'</details></header>'+
      (statement.code==="SCF"?cashFlowIssues().map(function(v){
        return '<div>'+esc(v.label)+(v.exact!=null?' · A$ '+decimal(v.exact,2):'')+
          (v.decision&&v.decision.Accepted?' · Acknowledged':'')+
          (reconciliation && v.code==="CASH_FLOW_RECONCILIATION"?' <button type="button" data-cash-year="'+v.year+'">Trace difference</button>':'')+
          (v.decision?go("","Review evidence",decisionId(v)):"")+'</div>';
      }).join(""):"")+
      narrativeBlocks("Statement", statement.code === "SCF" ? "CASH" : statement.code, "Before") +
      (statement.code==="SCF" && data.adopted ? '<details><summary>FY'+priorYear+' published comparative adopted</summary>'+esc(data.adopted)+'</details>' : '') +
      (statement.code==="SOCE" && data.equityChecks ? equityPanel() : "") +
      '<div class="norm-table-scroll"><table class="norm-financial-table' + (reconciliation ? ' norm-reconcile-table' : '') +
      '"><thead>' + tableHead + '</thead><tbody>' + rows + '</tbody></table></div>' +
      (reconciliation ? configuredPanel()+(statement.code==="SCF"?cashPanel():"")+journalPanel() : '') +
      narrativeBlocks("Statement", statement.code === "SCF" ? "CASH" : statement.code, "After") +
      '<footer class="norm-document-foot">The above statement should be read in conjunction with the accompanying notes.' +
      (viewMode === "preparation" ? ' Select an amount to inspect its frozen derivation.' : '') + '</footer>';

    Array.prototype.forEach.call(byId("statementDocument").querySelectorAll("button[data-row]"), function (button) {
      button.addEventListener("click", function () {
        var rowIndex = Number(button.getAttribute("data-row"));
        inspectFace(statement.rows[rowIndex], false, button);
      });
    });
    Array.prototype.forEach.call(byId("statementDocument").querySelectorAll("button[data-prior-row]"), function (button) {
      button.addEventListener("click", function () {
        var row = statement.rows[Number(button.getAttribute("data-prior-row"))];
        inspectFace(row, true, button);
      });
    });
    byId("statementDocument").querySelectorAll("[data-cash-year]").forEach(function (button) {
      button.onclick = function () {
        var row = statement.rows.find(function (r) { return r.code === "CF_CSH_RECON"; });
        if (row) inspectFace(row, Number(button.dataset.cashYear) === data.meta.yearPrior, button);
      };
    });
    bindNoteJumps();
    bindJournals();
    if(byId("cashBook")) bindCash();
    if(byId("mappingList"))bindConfigured();
    if(byId("saveEquity"))bindEquity();
  }

  function inspectFace(row, prior, button) {
    var sources = (prior ? row.priorSources : row.sources) || [];
    var reported = prior ? row.prior : row.reported;
    var computed = prior ? row.priorComputed : row.computed;
    if (!reconciliation) {
      openTrace(prior ? { label: row.label, note: row.note, reported: reported, computed: computed,
        sources: sources, comparative: true } : row, button);
      return;
    }
    var bridge = "";
    if(/^CF_/.test(row.code) && prior && data.adopted){
      bridge="<p>Published comparative · "+esc(data.adopted)+". Underlying calculation only (partial A$000) "+number(row.calculatedPrior)+".</p>";
    }
    if(/^CF_/.test(row.code) && accounting){
      accounting.cashBooks.filter(function(j){return j.year===(prior?data.meta.yearPrior:data.meta.yearCurrent);}).forEach(function(j){
        JSON.parse(j.entries).forEach(function(e){
          var key=e.Category;
          while(key && key!==row.code) key=accounting.tree[key];
          if(key)bridge+='<p>'+esc("Cash journal #"+j.id+" · "+j.description+" · "+e.Category+" · signed cash effect A$ "+decimal(e.Effect,2))+'</p>';
        });
      });
    }
    if (/^EQU_/.test(row.code)) {
      bridge = '<p>Equity uses the configured equity classifications and the retained operating result. ' +
        'Check opening balances and capital against the source and review the deficit in Income.</p>';
      if(row.code==="EQU_RES_PRECISION") bridge="<p>The closing reserve is consistent with the opening published in whole thousands. This difference does not establish a movement.</p>";
    }
    if (row.code === "CF_CSH_RECON") {
      var detail = cashFlowIssues().find(function (v) {
        return v.code === "CASH_FLOW_RECONCILIATION" && v.year === (prior ? data.meta.yearPrior : data.meta.yearCurrent);
      });
      if(detail && detail.exact!=null)computed=detail.exact/1000;
      var cash = statements.find(function (s) { return s.code === "SCF"; });
      sources = [];
      ["CF_CSH_NET","CF_CSH_OPEN","CF_CSH_CLOSE"].forEach(function (code) {
        var entry = cash.rows.find(function (r) { return r.code === code; });
        if (!entry) return;
        var factor = code === "CF_CSH_CLOSE" ? -1 : 1;
        var value = prior ? entry.priorComputed : entry.computed;
        bridge += '<p>' + esc(entry.label) + ' ' + (value == null ? "Unavailable" : decimal(factor * value * 1000, 2)) + '</p>';
        ((prior ? entry.priorSources : entry.sources) || []).forEach(function (source) {
          sources.push(Object.assign({},source,{amount:factor * source.amount, text:entry.label + " · " + source.text}));
        });
      });
      bridge = '<h3>Classified activity + opening − closing ($)</h3>' + bridge +
        '<p>Check excluded accounts and cash-flow mappings. Select a cash-flow line to review its contributing accounts.</p>';
    }
    openTrace({code:row.code, label:row.label, note:row.note, comparative:prior, sources:sources, limited:row.limited && row.limited[prior?1:0],
      reported:reported, computed:computed, bridge:bridge, runId:prior ? data.meta.comparativeRun : data.meta.runId,
      noteRounding:{reference:row.reference[prior ? 1 : 0], effect:null,
        canRound:row.equity && row.canRound[prior?1:0],manual:row.equity?row.manual[prior?1:0]:0}}, button);
  }

  function renderAdministeredNotes(statement) {
    byId("statementDocument").classList.add("norm-administered-document");
    var sections = (statement.sections || []).map(function (section) {
      var rows = (section.rows || []).map(function (row) {
        if (row.type === "section" || row.type === "subsection" || row.type === "major" || row.type === "lead") {
          return '<tr class="norm-section-row ' + esc(row.type) + ' administered"><th colspan="3">' + esc(row.label) + '</th></tr>';
        }
        return '<tr class="norm-financial-row ' + esc(row.type) + ' administered"><th>' + esc(row.label) + '</th><td class="norm-amount">' + number(row.computed) + '</td><td class="norm-amount norm-prior">' + number(row.prior) + '</td></tr>';
      }).join("");
      return '<article class="norm-admin-note-card"><h2>' + esc(section.title) + '</h2><table class="norm-note-table"><thead><tr><th></th><th>' + esc(data.meta.yearCurrent) + '<small>$\'000</small></th><th>' + esc(data.meta.yearPrior) + '<small>$\'000</small></th></tr></thead><tbody>' + rows + '</tbody></table></article>';
    }).join("");
    byId("statementDocument").innerHTML = '<header class="norm-document-head norm-notes-head"><span class="norm-kicker">' + esc(data.meta.entity) + '</span><h1>' + esc(statement.title) + '</h1><p>For the year ended 30 June ' + esc(data.meta.yearCurrent) + '</p></header>' + sections + '<footer class="norm-document-foot">Administered note tables are presented separately from departmental balances and shaded in line with the published Defence statements.</footer>';
  }

  function bindNoteJumps() {
    Array.prototype.forEach.call(byId("statementDocument").querySelectorAll("button[data-note]"), function (button) {
      button.addEventListener("click", function () { navigateToNote(button.getAttribute("data-note")); });
    });
  }

  function navigateToNote(note) {
    activeCode = "NOTES";
    window.history.replaceState(null, "", "#" + noteId(note));
    renderNavigation();
    renderStatement();
    scrollToRoutedNote();
  }

  function scrollToRoutedNote() {
    var hash = String(window.location.hash || "").replace(/^#/, "");
    if (hash.indexOf("note-") !== 0) { return; }
    var target = Array.from(document.querySelectorAll("#draftNotes [data-published]")).find(function(x){return noteId(x.dataset.published)===hash;})||byId(hash);
    if(target&&target.closest("#sourceNotes"))byId("sourceNotes").open=true;
    if (target) { window.setTimeout(function () { target.scrollIntoView({ behavior: "smooth", block: "start" }); target.focus({ preventScroll: true }); }, 30); }
  }

  function renderAssetMovement(statement) {
    var rows = (statement.rows || []).map(function (row, index) {
      var closeSources = row.closingSources || [];
      var depSources = row.depreciationSources || [];
      var closing = closeSources.length ? '<button type="button" class="norm-figure" data-asset-row="' + index + '" data-kind="closing"><span class="norm-status mapped"></span><span>' + number(row.closing) + '</span></button>' : number(row.closing);
      var depreciation = depSources.length ? '<button type="button" class="norm-figure" data-asset-row="' + index + '" data-kind="depreciation"><span class="norm-status mapped"></span><span>' + number(row.depreciation) + '</span></button>' : number(row.depreciation);
      return '<tr class="' + (row.total ? 'total' : '') + '"><th>' + esc(row.label) + '</th><td><button type="button" class="norm-note-jump" data-note="' + esc(row.note) + '">' + esc(row.note) + '</button></td>' +
        '<td>' + number(row.opening) + '</td><td>' + number(row.additions) + '</td><td>' + depreciation + '</td><td>' + number(row.revaluations) + '</td><td>' + closing + '</td></tr>';
    }).join("");
    byId("statementDocument").innerHTML = '<header class="norm-document-head"><span class="norm-kicker">' + esc(data.meta.entity) + '</span><h1>' + esc(statement.title) + '</h1>' +
      '<p>Note 3.2A working schedule · for the year ended 30 June ' + esc(data.meta.yearCurrent) + '</p><div class="norm-document-meta"><span>Closing balances and depreciation derive from frozen lineage</span><span>Run #' + esc(data.meta.runId) + '</span></div></header>' +
      '<div class="norm-input-callout"><strong>Movement schedule control</strong><p>Opening balances, additions, disposals and revaluations are controlled schedule inputs. Dashes are intentional until those inputs are loaded and validated; derived closing balances remain drillable.</p></div>' +
      '<div class="norm-table-scroll"><table class="norm-asset-table"><thead><tr><th>Asset class</th><th>Note</th><th>Opening</th><th>Additions / disposals</th><th>Depreciation / amortisation</th><th>Revaluations / other</th><th>Closing</th></tr></thead><tbody>' + rows + '</tbody></table></div>' +
      '<footer class="norm-document-foot">Presented in $\'000. The final movement table must reconcile to the asset register and Statement of Financial Position before publication.</footer>';
    Array.prototype.forEach.call(byId("statementDocument").querySelectorAll("button[data-asset-row]"), function (button) {
      button.addEventListener("click", function () {
        var row = statement.rows[Number(button.getAttribute("data-asset-row"))];
        var isClosing = button.getAttribute("data-kind") === "closing";
        openTrace({ label: row.label + (isClosing ? " closing balance" : " depreciation and amortisation"), note: row.note,
          computed: isClosing ? row.closing : row.depreciation, published: null, variance: null, status: "Mapped",
          sources: isClosing ? row.closingSources : row.depreciationSources }, button);
      });
    });
    bindNoteJumps();
  }

  function assetMovementSubtotal(rows, key) {
    var values = rows.filter(function (row) { return row[key] !== null && row[key] !== undefined && row[key] !== ""; });
    return values.length ? values.reduce(function (sum, row) { return sum + Number(row[key] || 0); }, 0) : null;
  }

  function assetMovementTable(rows, total, movements, interactive, title, indexOffset, totalLabel) {
    var head = '<tr><th>Movement</th>' + rows.map(function (row) { return '<th>' + esc(row.label) + '<small>$\'000</small></th>'; }).join("") + '<th>' + esc(totalLabel) + '<small>$\'000</small></th></tr>';
    var body = movements.map(function (movement) {
      if (movement.section) return '<tr class="norm-asset-section"><th colspan="' + (rows.length + 2) + '">' + esc(movement.label) + '</th></tr>';
      var values = rows.map(function (row, index) {
        var value = row[movement.key];
        var sources = movement.key === "closingGross" ? (row.closingGrossSources || []) :
          (movement.key === "closingAccumulated" ? (row.closingAccumulatedSources || []) :
            (movement.key === "closing" ? (row.closingSources || []) :
              (movement.key === "depreciation" ? (row.depreciationSources || []) : [])));
        var drillable = interactive && sources.length;
        return '<td class="norm-amount">' + (drillable ? '<button type="button" class="norm-figure" data-note-asset-row="' + (indexOffset + index) + '" data-kind="' + movement.key + '"><span class="norm-status mapped"></span><span>' + number(value) + '</span></button>' : number(value)) + '</td>';
      }).join("");
      var totalValue = total ? total[movement.key] : assetMovementSubtotal(rows, movement.key);
      return '<tr class="' + (movement.total ? 'total ' : '') + (movement.pending ? 'norm-asset-pending' : '') + '"><th>' + esc(movement.label) + '</th>' + values + '<td class="norm-amount">' + number(totalValue) + '</td></tr>';
    }).join("");
    var table = '<table class="norm-asset-table norm-asset-note-table"><thead>' + head + '</thead><tbody>' + body + '</tbody></table>';
    return interactive
      ? '<section class="norm-asset-web-panel"><h4>' + esc(title) + '</h4><div class="norm-table-scroll">' + table + '</div></section>'
      : '<div class="norm-table-scroll">' + table + '</div>';
  }

  function assetMovementNoteTable(interactive) {
    var rows = ((data.assetMovement || {}).rows || []).filter(function (row) { return !row.total; });
    var total = ((data.assetMovement || {}).rows || []).filter(function (row) { return row.total; })[0] || {};
    if (!rows.length) { return '<div class="norm-note-empty"><span>Asset movement schedule awaiting mapping</span><p>Complete the asset-class mapping and controlled movement inputs before sign-off.</p></div>'; }
    var movements = [
      { label: "As at 1 July " + data.meta.yearPrior, section: true },
      { label: "Gross book value", key: "openingGross" },
      { label: "Accumulated depreciation, amortisation and impairment", key: "openingAccumulated" },
      { label: "Total as at 1 July " + data.meta.yearPrior, key: "opening", total: true },
      { label: "Additions", section: true },
      { label: "By purchase or internally developed", key: "additions" },
      { label: "Right-of-use assets", key: "rightOfUseAdditions" },
      { label: "Revaluations and impairments recognised in other comprehensive income", key: "revaluations" },
      { label: "Reclassification", key: "reclassification" },
      { label: "Depreciation / amortisation", key: "depreciation" },
      { label: "Depreciation of right-of-use assets", key: "rightOfUseDepreciation" },
      { label: "Revaluations / write-downs recognised in net cost of services", key: "writeDowns" },
      { label: "Other movements", section: true },
      { label: "Reversal of previous asset write-downs and impairment", key: "reversals" },
      { label: "Transfers in / (out)", key: "transfers" },
      { label: "Transfers (to) / from assets held for sale", key: "heldForSale" },
      { label: "Remeasurement of right-of-use assets", key: "remeasurement" },
      { label: "Other movements pending asset-register classification", key: "otherMovements", pending: true },
      { label: "Disposals", section: true },
      { label: "Other disposals", key: "disposals" },
      { label: "Total movements", key: "totalMovements", total: true },
      { label: "Total as at 30 June " + data.meta.yearCurrent, key: "closing", total: true },
      { label: "Total as at 30 June " + data.meta.yearCurrent + " represented by", section: true },
      { label: "Gross book value", key: "closingGross" },
      { label: "Accumulated depreciation, amortisation and impairment", key: "closingAccumulated" },
      { label: "Total as at 30 June " + data.meta.yearCurrent, key: "closing", total: true },
      { label: "Carrying amount of right-of-use assets", key: "rightOfUseCarrying" }
    ];
    var table = interactive
      ? '<div class="norm-asset-web-grid">' +
        assetMovementTable(rows.slice(0, 5), null, movements, true, "Property, plant and equipment", 0, "Subtotal") +
        assetMovementTable(rows.slice(5), null, movements, true, "Other non-financial assets and intangibles", 5, "Subtotal") +
        '</div>'
      : assetMovementTable(rows, total, movements, false, "", 0, "Total");
    return table +
      '<p class="norm-print-control">Opening balances are sourced from the closing balances in the retained prior-year financial statements. Current closing balances and depreciation are derived from frozen trial-balance lineage; the residual other-movements line remains visible until the detailed asset-register movements are loaded.</p>';
  }

  function assetMovementTrace(row, kind) {
    if (kind === "closingGross") return { suffix: " gross book value", value: row.closingGross, sources: row.closingGrossSources || [] };
    if (kind === "closingAccumulated") return { suffix: " accumulated depreciation and amortisation", value: row.closingAccumulated, sources: row.closingAccumulatedSources || [] };
    if (kind === "depreciation") return { suffix: " depreciation and amortisation", value: row.depreciation, sources: row.depreciationSources || [] };
    return { suffix: " closing carrying amount", value: row.closing, sources: row.closingSources || [] };
  }

  function manualScheduleTable(schedule, interactive) {
    function cell(value, issue) {
      return '<td>' + esc(value == null ? "—" : decimal(value, schedule.precision)) +
        (interactive && issue ? '<small>' + esc(issue) + '</small>' : '') + '</td>';
    }
    var rows = schedule.rows.map(function (row) {
      return '<tr' + (row.total ? ' class="total"' : '') + '><th scope="row">' + esc(row.label) + '</th>' +
        cell(row.current, row.currentIssue) + cell(row.prior, row.priorIssue) + '</tr>';
    }).join("");
    return '<table class="norm-note-table"><thead><tr><th>' + esc(schedule.title) + '</th><th>' +
      esc(data.meta.yearCurrent) + '<small>' + esc(schedule.unit) + '</small></th><th>' + esc(data.meta.yearPrior) +
      '<small>' + esc(schedule.unit) + '</small></th></tr></thead><tbody>' + rows + '</tbody></table>' +
      (interactive && viewMode === "preparation" ? '<p><a href="' + esc(schedule.editUrl) + '">Prepare schedule in Manual Entry</a></p>' : '');
  }

  function renderNotes(statement) {
    var disclosures = statement.disclosures || data.disclosures || [];
    var required = disclosures.filter(function (item) { return item.required && item.note; });
    var sections = [];
    var bySection = Object.create(null);
    var sectionTitles = Object.create(null);
    disclosures.forEach(function (item) {
      var key = item.sectionCode || item.section;
      var hasNote = item.note && (item.required || item.manualSchedule || ["Before", "After"].some(function (position) {
        return narrativeBlocks("Note", item.code, position) || narrativeBlocks("Schedule", item.code, position);
      }));
      var hasSection = narrativeBlocks("Section", key, "Before") || narrativeBlocks("Section", key, "After");
      if (!hasNote && !hasSection) return;
      if (!bySection[key]) { bySection[key] = []; sectionTitles[key] = item.section; sections.push(key); }
      if (hasNote) bySection[key].push(item);
    });
    var notes = sections.map(function (section) {
      return '<section class="norm-note-section"><header><span>' + esc(section) +
        '</span><h2>' + esc(sectionTitles[section]) + '</h2></header>' +
        narrativeBlocks("Section", section, "Before") +
        bySection[section].map(function (item) {
          var lines = noteLines(item.lines);
          var rows = lines.map(function (line) {
            return noteRow(line, false);
          }).join("");
          var priors = lines.filter(function (line) { return line.contributesToTotal !== false && line.prior !== null && line.prior !== undefined; });
          var priorTotal = item.priorAmount !== null && item.priorAmount !== undefined ? Number(item.priorAmount) :
            (priors.length ? priors.reduce(function (total, line) { return total + Number(line.prior || 0); }, 0) : null);
          var table = item.code === "N3_2A" ? assetMovementNoteTable(true) : (rows ? '<table class="norm-note-table"><thead><tr><th>' + esc(item.note || "") + ': ' + esc(item.title) + '</th><th>' + esc(data.meta.yearCurrent) + '<small>$\'000</small></th><th>' + esc(data.meta.yearPrior) + '<small>$\'000</small></th></tr></thead><tbody>' + rows +
            '<tr class="total"><th>' + esc(noteTotalLabel(item)) + '</th><td>' + reportedNumber(item, item.amount) + '</td><td>' + number(priorTotal) + '</td></tr></tbody></table>' :
            '<div class="norm-note-empty"><span>No mapped balance</span><p>The disclosure remains in the set because the entity profile requires it. Add entity narrative or mapping before sign-off.</p></div>');
          if (item.manualSchedule) table = (rows ? table : '') + manualScheduleTable(item.manualSchedule, true);
          var source = item.demoSeeded ? '<p class="norm-note-source"><strong>Demo reconstruction source</strong>' + esc(item.currentSourceReference || "Published current-year financial statements") + '</p>' : '';
          var narrative = item.narrative ? '<div class="norm-accounting-policy"><span>Written disclosures and accounting policy</span><p>' + esc(item.narrative).replace(/\n/g, "<br>") + '</p></div>' : '';
          return '<article id="' + noteId(item.note || item.code) + '" class="norm-note-card" tabindex="-1"><div class="norm-note-card-head"><div><span>Note ' + esc(item.note || "") + '</span><h3>' + esc(item.title) + '</h3></div><em class="' + statusClass(item.status) + '">' + esc(item.status) + '</em></div>' +
            (item.completenessDetail ? '<details class="norm-note-source"><summary>Outstanding disclosure checks</summary><p>' +
              esc(item.completenessDetail) + '</p></details>' : '') +
            narrativeBlocks("Note", item.code, "Before") + narrativeBlocks("Schedule", item.code, "Before") + table +
            narrativeBlocks("Schedule", item.code, "After") + source + narrative + narrativeBlocks("Note", item.code, "After") + (data.assets?editText((item.manualSchedule?"Schedule|":"Note|")+item.code,item.title):"") + '</article>';
        }).join("") + narrativeBlocks("Section", section, "After") + '</section>';
    }).join("");
    var notApplicable = disclosures.filter(function (item) { return !item.required && !item.manualSchedule; });
    var na = notApplicable.length ? '<details class="norm-na-register"><summary>' + notApplicable.length + ' disclosures assessed as not applicable</summary><div>' +
      notApplicable.map(function (item) { return '<span><b>' + esc(item.note || item.sectionCode) + '</b>' + esc(item.title) + '<small>Trigger: ' + esc(item.trigger) + '</small></span>'; }).join("") + '</div></details>' : '';
    byId("statementDocument").innerHTML = '<header class="norm-document-head norm-notes-head"><span class="norm-kicker">' + esc(data.meta.entity) + '</span><h1>' + esc(statement.title) + '</h1>' +
      '<p>For the year ended 30 June ' + esc(data.meta.yearCurrent) + '</p><div class="norm-document-meta"><span>PRIMA-aligned conditional set</span><span>' + required.length + ' required note disclosures</span><span>Run #' + esc(data.meta.runId) + '</span></div>' +
      (data.meta.canPrepare ? '<a class="norm-button norm-button-small" href="' + esc(data.meta.reportingUrl) + '#policies">Edit policy wording and workflow</a>' : '') + '</header>' +
      (data.publication?'<div id="draftNotes" class="annual">'+annualBook(true)+'</div><details id="sourceNotes"><summary>All supporting tables and text for preparation, including excluded tables</summary>'+notes+'</details>':narrativeBlocks("Overview", "OVERVIEW", "Before")+narrativeBlocks("Overview", "OVERVIEW", "After")+notes)+na +
      '<footer class="norm-document-foot">Note tables are generated from frozen trial-balance lineage. Policy wording is run-specific working content and must be reviewed for the entity before approval.</footer>';
    Array.prototype.forEach.call(byId("statementDocument").querySelectorAll("button[data-note-asset-row]"), function (button) {
      button.addEventListener("click", function () {
        var row = ((data.assetMovement || {}).rows || [])[Number(button.getAttribute("data-note-asset-row"))];
        var trace = assetMovementTrace(row, button.getAttribute("data-kind"));
        openTrace({ label: row.label + trace.suffix, note: "3.2A", computed: trace.value,
          published: null, variance: null, status: "Mapped", sources: trace.sources }, button);
      });
    });
    scrollToRoutedNote();
  }

  function publicationIssues() {
    return (data.validations || []).filter(function (item) { return item.result !== "Pass"; });
  }

  function requestPrint() {
    var issues = publicationIssues();
    if (!issues.length) { buildPrintBook(); window.print(); return; }
    var blocking = issues.filter(function(item){return item.result==="Fail" && item.severity==="Blocking";});
    byId("printReviewSummary").textContent = blocking.length
      ? blocking.length + " blocking or failed control(s) and " + (issues.length - blocking.length) + " review item(s) remain."
      : issues.length + " review item(s) remain. You may print a clearly marked controlled draft for review.";
    byId("printReviewIssues").innerHTML = issues.slice(0, 8).map(function (item) {
      return '<article class="' + statusClass(item.result) + '"><strong>' + esc(item.label) + '</strong><p>' + esc(item.detail) + '</p></article>';
    }).join("") + (issues.length > 8 ? '<p>+' + (issues.length - 8) + ' further items remain in the assurance panel.</p>' : '');
    byId("confirmPrint").textContent = blocking.length ? "Print controlled draft with exceptions" : "Print controlled draft";
    byId("printReview").hidden = false;
    document.body.classList.add("norm-modal-open");
    byId("cancelPrint").focus();
  }

  function closePrintReview() {
    byId("printReview").hidden = true;
    document.body.classList.remove("norm-modal-open");
    byId("printStatements").focus();
  }

  function cashFlowIssues() {
    return publicationIssues().filter(function (item) { return item.code.indexOf("CASH_FLOW_") === 0 && !(data.adopted && item.year===data.meta.yearPrior && item.code==="CASH_FLOW_SOURCE"); });
  }

  function printHeader(statement) {
    var issues = publicationIssues();
    var draft = issues.length ? '<div class="norm-print-draft">CONTROLLED DRAFT · OUTSTANDING ASSURANCE ITEMS</div>' : '';
    if (data.meta.draftReview) {
      var mappingIssues = issues.filter(function (item) {
        return item.code === "UNMAPPED_DISPOSITION" || item.code === "UNMAPPED_OFFSETTING_ACTIVITY";
      });
      if (statement.code === "SCF") mappingIssues = mappingIssues.concat(cashFlowIssues());
      draft = '<div class="norm-print-draft">INCOMPLETE · DRAFT MAPPING REVIEW' +
        mappingIssues.map(function (item) { return '<br>' + esc(item.detail); }).join("") + '</div>';
    }
    return draft + '<header class="norm-print-head"><span>' + esc(data.meta.entity) + '</span><h1>' + esc(statement.title) + '</h1><p>' +
      (statement.atDate || statement.code === "SOFP" ? 'As at' : 'For the year ended') + ' 30 June ' + esc(data.meta.yearCurrent) + '</p></header>';
  }

  function printStandard(statement) {
    var rows = (statement.rows || []).map(function (row) {
      if (row.type === "section" || row.type === "subsection" || row.type === "major" || row.type === "lead")
        return '<tr class="norm-section-row ' + esc(row.type) + (statement.administered ? ' administered' : '') + '"><th colspan="5">' + esc(row.label) + '</th></tr>';
      return '<tr class="norm-financial-row ' + esc(row.type) + (statement.administered ? ' administered' : '') + '"><th>' + esc(row.label) + '</th><td class="norm-note">' + esc(row.note || '') + '</td><td class="norm-print-number">' + reportedNumber(row, row.computed) + '</td><td class="norm-print-number">' + number(row.prior) + '</td><td class="norm-print-number">' + number(row.budget) + '</td></tr>';
    }).join("");
    return '<section class="norm-print-page norm-print-' + esc(String(statement.code || '').toLowerCase()) + (statement.administered ? ' norm-administered-print' : '') + '">' + printHeader(statement) + '<table class="norm-financial-table"><thead><tr><th></th><th>Notes</th><th><b>' + esc(data.meta.yearCurrent) + '</b><small>$\'000</small></th><th><b>' + esc(data.meta.yearPrior) + '</b><small>$\'000</small></th><th><b>Original<br>Budget</b><small>$\'000</small></th></tr></thead><tbody>' + rows + '</tbody></table><p class="norm-document-foot">The above statement should be read in conjunction with the accompanying notes.</p></section>';
  }

  function printAdministeredNotes(statement) {
    return (statement.sections || []).map(function (section) {
      var rows = (section.rows || []).map(function (row) {
        if (row.type === "section" || row.type === "subsection" || row.type === "major" || row.type === "lead") return '<tr class="norm-section-row ' + esc(row.type) + ' administered"><th colspan="3">' + esc(row.label) + '</th></tr>';
        return '<tr class="norm-financial-row ' + esc(row.type) + ' administered"><th>' + esc(row.label) + '</th><td class="norm-print-number">' + number(row.computed) + '</td><td class="norm-print-number">' + number(row.prior) + '</td></tr>';
      }).join("");
      return '<section class="norm-print-page norm-print-note norm-administered-print">' + printHeader(statement) + '<h2>' + esc(section.title) + '</h2><table class="norm-note-table"><thead><tr><th></th><th>' + esc(data.meta.yearCurrent) + '<small>$\'000</small></th><th>' + esc(data.meta.yearPrior) + '<small>$\'000</small></th></tr></thead><tbody>' + rows + '</tbody></table></section>';
    }).join("");
  }

  function printAsset(statement) {
    var rows = (statement.rows || []).map(function (row) {
      return '<tr class="' + (row.total ? 'total' : '') + '"><th>' + esc(row.label) + '</th><td class="norm-note">' + esc(row.note) + '</td><td class="norm-print-number">' + number(row.opening) + '</td><td class="norm-print-number">' + number(row.additions) + '</td><td class="norm-print-number">' + number(row.depreciation) + '</td><td class="norm-print-number">' + number(row.revaluations) + '</td><td class="norm-print-number">' + number(row.closing) + '</td></tr>';
    }).join("");
    return '<section class="norm-print-page norm-print-landscape">' + printHeader(statement) + '<p class="norm-print-control">Derived closing and depreciation columns are shown; controlled movement inputs remain blank until validated.</p><table class="norm-asset-table"><thead><tr><th>Asset class</th><th>Note</th><th>Opening</th><th>Additions / disposals</th><th>Depreciation / amortisation</th><th>Revaluations / other</th><th>Closing</th></tr></thead><tbody>' + rows + '</tbody></table></section>';
  }

  function printNotes(statement) {
    var disclosures = (statement.disclosures || []).filter(function (item) { return item.note && (item.required || item.manualSchedule); });
    return disclosures.map(function (item) {
      var lines = noteLines(item.lines);
      var rows = lines.map(function (line) { return noteRow(line, true); }).join("");
      var priors = lines.filter(function (line) { return line.contributesToTotal !== false && line.prior !== null && line.prior !== undefined; });
      var priorTotal = item.priorAmount !== null && item.priorAmount !== undefined ? Number(item.priorAmount) :
        (priors.length ? priors.reduce(function (total, line) { return total + Number(line.prior || 0); }, 0) : null);
      if (item.code === "N3_2A") {
        var policyPage = item.narrative ? '<section class="norm-print-page norm-print-note">' + (data.meta.draftReview ? printHeader(statement) : '') +
          '<h2>Note ' + esc(item.note) + ': Accounting policy</h2>' +
          '<div class="norm-accounting-policy"><strong>Written disclosures and accounting policy</strong><p>' + esc(item.narrative).replace(/\n/g, '<br>') + '</p></div></section>' : '';
        return '<section class="norm-print-page norm-print-note norm-print-asset-reconciliation">' + printHeader(statement) +
          '<h2>Note ' + esc(item.note) + ': ' + esc(item.title) + '</h2>' + assetMovementNoteTable(false) + '</section>' + policyPage;
      }
      return '<section class="norm-print-page norm-print-note">' + printHeader(statement) + '<h2>Note ' + esc(item.note) + ': ' + esc(item.title) + '</h2>' +
        (rows ? '<table class="norm-note-table"><thead><tr><th>' + esc(item.title) + '</th><th>' + esc(data.meta.yearCurrent) + '<small>$\'000</small></th><th>' + esc(data.meta.yearPrior) + '<small>$\'000</small></th></tr></thead><tbody>' + rows + '<tr class="total"><th>' + esc(noteTotalLabel(item)) + '</th><td class="norm-print-number">' + reportedNumber(item, item.amount) + '</td><td class="norm-print-number">' + number(priorTotal) + '</td></tr></tbody></table>' : item.manualSchedule ? '' : '<p class="norm-print-control">Required disclosure — controlled input or narrative is outstanding.</p>') +
        (item.manualSchedule ? manualScheduleTable(item.manualSchedule, false) : '') +
        (item.narrative ? '<div class="norm-accounting-policy"><strong>Written disclosures and accounting policy</strong><p>' + esc(item.narrative).replace(/\n/g, '<br>') + '</p></div>' : '') + '</section>';
    }).join("");
  }

  function blockPair(item,side){
    var first=side==="Before"?"Note":"Schedule",second=side==="Before"?"Schedule":"Note";
    return narrativeBlocks(first,item.code,side)+narrativeBlocks(second,item.code,side);
  }
  function editText(key,label){
    if(!data.meta.narrativeUrl)return "";
    return '<button type="button" class="editText" data-url="'+esc(data.meta.narrativeUrl+"&focus="+encodeURIComponent(key))+'">Edit text and policies · '+esc(label)+'</button>';
  }
  function associated(note){
    return data.disclosures.filter(function(d){
      if(note.note==="Interest")return d.code==="NI_IS_REV_INT";
      if(note.note==="Finance")return d.code==="NI_IS_EXP_FIN";
      if(d.note==="2.2A")return note.note===(d.code==="NI_IS_EXP_DAA"?"2.2A":"2.2A-assets");
      return d.note===note.note;
    });
  }
  function supplementTable(d,items,live){
    var sources=NORMBook.sources(data,items),headers=[data.meta.yearCurrent,data.meta.yearPrior];
    var classified=d.fairValue||d.rows.some(function(r){return r.classification||r.priorClass;});
    if(classified)headers=["Class "+headers[0],headers[0],"Class "+headers[1],headers[1]];
    var html=NORMBook.supplement(d,sources).map(function(result){
      var row=result.row,p=result.pair;
      if(!p)return '<tr class="group"><th colspan="'+(headers.length+1)+'">'+esc(row.label)+'</th></tr>';
      var total=["total","subtotal"].includes(row.kind);
      if(!live&&d.suppress&&NORMBook.zero(p,total||!row.optional))return "";
      return '<tr class="'+(total?row.kind:"detail")+'"><th>'+esc(row.label)+'</th>'+p.map(function(v,i){
        return (classified?'<td class="norm-note">'+esc(total?"":(i?row.priorClass:row.classification)||(d.fairValue?"Missing":""))+'</td>':"")+'<td>'+NORMBook.amount(v,Number.isInteger(v)?0:3)+'</td>';
      }).join("")+'</tr>';
    }).join("");
    return financialTable(headers,html).replace('class="accounts"','class="accounts supplement"');
  }
  function tableEditor(host,d,items,touch){
    var choices=NORMBook.sources(data,items);
    function draw(){
      host.innerHTML='<p>Choose one or more reported amounts per row. All values are A$’000. Enter a manual amount only when no suitable source exists. Subtotal sums details since the last group, subtotal or total. Total sums details since the last total or the start of the table.</p>'+
        '<label><input type="checkbox" class="fair" '+(d.fairValue?"checked":"")+'> Fair value measurement · require separate classifications for both years</label>'+
        d.rows.map(function(row,index){
          function input(k,label,type){
            return '<label>'+label+' <input data-field="'+k+'" type="'+(type||"text")+'" '+(type==="number"?'step="0.001" required':'maxlength="180"')+' value="'+esc(row[k])+'"></label>';
          }
          var linked=row.kind==="linked",detail=linked||row.kind==="manual";
          return '<fieldset data-row-index="'+index+'"><legend>'+esc(row.kind)+'</legend>'+input("label","Description")+
            (linked?'<div>'+row.links.map(function(key,i){
              return '<select aria-label="Linked amount" data-link="'+i+'"><option value="">Select amount</option>'+choices.map(function(o){return '<option value="'+esc(o.key)+'" '+(key===o.key?"selected":"")+'>'+esc(o.label)+'</option>';}).join("")+'</select><button type="button" data-remove="'+i+'">Remove source</button>';
            }).join("")+'<button type="button" data-act="link">Add source</button></div>':row.kind==="manual"?input("current","Current","number")+input("prior","Comparative","number")+input("source","Source and reason"):"")+
            (detail?input("classification","Current classification")+input("priorClass","Comparative classification")+'<label><input type="checkbox" data-field="optional" '+(row.optional?"checked":"")+'> Optional detail</label>':"")+
            '<button type="button" data-act="up">Up</button><button type="button" data-act="down">Down</button><button type="button" data-act="remove">Remove row</button></fieldset>';
        }).join("")+'<div>'+["group","linked","manual","subtotal","total"].map(function(k){return '<button type="button" data-new="'+k+'">Add '+k+'</button>';}).join("")+'</div><div class="working"></div>';
      update();
    }
    function update(){host.querySelector(".working").innerHTML=supplementTable(d,items,true);}
    host.oninput=function(e){
      var el=e.target;
      if(el.classList.contains("fair"))d.fairValue=el.checked;
      else{
        var row=d.rows[el.closest("fieldset").dataset.rowIndex];
        if(el.dataset.link!=null)row.links[el.dataset.link]=el.value;
        else row[el.dataset.field]=el.type==="number"?el.value===""?null:el.valueAsNumber:el.type==="checkbox"?el.checked:el.value;
      }
      touch();update();
    };
    host.onclick=function(e){
      var b=e.target.closest("button");if(!b)return;
      var kind=b.dataset.new;
      if(kind){
        var label="";
        if(kind==="subtotal"){
          var group=d.rows.slice().reverse().find(function(x){return ["group","subtotal","total"].includes(x.kind);});
          var title=group&&group.kind==="group"?group.label.trim():"";
          label=title?"Total "+(title===title.toUpperCase()?title.toLowerCase():title[0].toLowerCase()+title.slice(1)):"Subtotal";
        }
        d.rows.push({kind:kind,label:label,links:kind==="linked"?[""]:[]});
      }
      else{
        var i=Number(b.closest("fieldset").dataset.rowIndex),action=b.dataset.act;
        if(action==="link")d.rows[i].links.push("");
        else if(b.dataset.remove!=null)d.rows[i].links.splice(Number(b.dataset.remove),1);
        else if(action==="remove")d.rows.splice(i,1);
        else {var next=i+(action==="up"?-1:1);if(d.rows[next])d.rows.splice(next,0,d.rows.splice(i,1)[0]);}
      }
      touch();draw();
    };
    draw();
  }
  function structureEditor(tools){
    var items=JSON.parse(JSON.stringify(NORMBook.hierarchy(data)));
    var box=document.createElement("details");
    box.id="structure";
    box.innerHTML='<summary>Reporting structure and contents</summary><p>Set the order within each heading. Excluded tables retain their calculations. Review required disclosures before approval. Use Disclosure applicability for additional topics. Suppress only optional details confirmed as nil across both periods. Review the applicable reporting requirements before selecting this option.</p><div class="layoutRows"></div><button type="button" data-add="section">Add section</button> <button type="button" data-add="sub">Add subheading</button> <button type="button" data-add="extra">Add supplementary table</button> <button type="button" id="saveLayout">Save publication settings</button><p role="status" id="layoutStatus"></p>';
    tools.appendChild(box);
    var list=box.querySelector(".layoutRows"),dirty=false;
    var save=byId("saveLayout"),status=byId("layoutStatus");
    var cache="normLayout:"+data.meta.release+":"+data.meta.runId;
    var template=data.publication.layout.wordTemplate,wordName=data.publication.layout.wordName;
    box.querySelector("summary").insertAdjacentHTML("afterend",'<fieldset id="wordTemplate"><legend>Word publication template</legend><output></output> <label>Replace template <input type="file" accept=".docx,.docm"></label> <button type="button">Use master template</button></fieldset>');
    var panel=byId("wordTemplate"),file=panel.querySelector("input");
    function describe(){panel.querySelector("output").textContent=wordName||"Annual Statements - Master Template";}
    describe();
    panel.querySelector("button").onclick=function(){template=wordName=null;file.value="";describe();touch();};
    file.onchange=async function(){
      if(!file.files.length)return;
      save.disabled=true;panel.disabled=true;
      try{var f=file.files[0];template=await NormWord.importTemplate(f);wordName=f.name;describe();touch();}
      catch(e){file.value="";panel.querySelector("output").textContent="Template unchanged. "+e.message;}
      finally{save.disabled=false;panel.disabled=false;}
    };
    function snapshot(){return JSON.stringify({items:NORMBook.settings(items),wordTemplate:template,wordName:wordName});}
    var initial=snapshot();
    var attempt=JSON.parse(sessionStorage.getItem(cache)||sessionStorage.getItem("normRestore")||"null");
    function message(text,state){
      status.textContent=text;status.className=state;
    }
    function remember(){
      sessionStorage.setItem(cache,JSON.stringify({run:data.meta.runId,release:data.meta.release,action:"layout",
        fields:{version:data.publication.version,layout:snapshot()}}));
    }
    function touch(){
      dirty=snapshot()!==initial;
      if(!dirty)sessionStorage.removeItem(cache);
      message(dirty?"Changes awaiting save.":"No changes awaiting save.",dirty?"pending":"");
      box.querySelectorAll(".layoutError").forEach(function(el){el.remove();});
      box.querySelectorAll("[aria-invalid]").forEach(function(el){el.removeAttribute("aria-invalid");});
    }
    function problem(text,d,selector){
      if(dirty){try{remember();}catch(storageError){text+=" Keep this page open. Browser recovery is unavailable.";}}
      message("Not saved. "+text,"error");
      status.scrollIntoView({block:"center"});
      if(!d)return;
      var part=entryPanel(d);
      part.open=true;
      if(d.kind==="extra"&&!part.querySelector(".working"))tableEditor(part.querySelector(".extraEditor"),d,items,touch);
      var el=part.querySelector(selector)||part.querySelector("input");
      el.setAttribute("aria-invalid","true");
      el.focus({preventScroll:true});
      var detail=document.createElement("p");detail.className="layoutError";detail.textContent=status.textContent;
      el.before(detail);el.scrollIntoView({block:"center"});
    }
    function warn(part,d){
      var note=part.querySelector(".omission");
      if(!note){note=document.createElement("p");note.className="omission";part.querySelector("summary").after(note);}
      var blocks=data.narrativeBlocks.filter(function(x){return x.Key===d.key;});
      note.textContent=d.include||d.replacement?"":(d.required?"Check this required disclosure before approval. ":"")+
        (blocks.length||d.source&&d.source.narrative?"Associated text omitted. Change Destination in Content blocks to publish it elsewhere.":"");
    }
    if(attempt&&attempt.action==="layout"&&attempt.run===data.meta.runId&&attempt.release===data.meta.release){
      if(attempt.saved){
        sessionStorage.removeItem(cache);box.open=true;
        message("Publication settings saved. Check Publication preview.","success");
        window.addEventListener("load",function(){save.scrollIntoView({block:"center"});});
      }else if(attempt.fields.version===data.publication.version){
        var restored=JSON.parse(attempt.fields.layout);template=restored.wordTemplate;wordName=restored.wordName;describe();
        items=NORMBook.hierarchy(Object.assign({},data,{publication:{layout:JSON.parse(attempt.fields.layout)}}));
        box.open=dirty=true;remember();
        message("Unsaved settings restored. Review and save again.","pending");
      }else{
        box.open=true;message("A different revision is saved. Earlier edits were not applied. Review the saved settings before continuing.","error");
      }
    }
    function entryPanel(d){return list.querySelector('[data-index="'+items.indexOf(d)+'"]');}
    function display(){
      var expanded=Array.from(list.querySelectorAll("details[open]"),function(e){return e.dataset.identity;});
      list.innerHTML=NORMBook.ordered(items,true).map(function(entry){
        var d=entry.item,i=items.indexOf(d);
        var group=["section","sub"].includes(d.kind);
        var parents=NORMBook.ordered(items,true).map(e=>e.item).filter(x=>x.kind==="section"||(!group&&d.kind!=="topic"&&["sub","topic"].includes(x.kind)));
        function field(k,label,type,max){
          return '<label>'+label+' <input data-prop="'+k+'" type="'+type+'" '+(type==="checkbox"?(d[k]?"checked":""):'value="'+esc(d[k])+'" '+(type==="number"?'min="0" max="99999" required':'maxlength="'+max+'" '+(k==="title"?"required":"")))+'></label>';
        }
        return '<details data-identity="'+esc(d.key)+'" style="margin-left:'+entry.depth*1.6+'rem" data-index="'+i+'"><summary>'+esc(NORMBook.heading(d))+(d.include?"":" · Excluded")+'</summary><div class="layoutFields">'+
          field("title","Title","text",180)+field("number","Published number","text",24)+field("order","Sequence","number")+
          (["face","section"].includes(d.kind)?"":'<label>Under <select data-prop="parent"><option value="">Top level</option>'+parents.map(function(x){return '<option value="'+esc(x.key)+'" '+(x.key===d.parent?"selected":"")+'>'+(x.kind==='section'?'':'&nbsp;&nbsp;↳ ')+esc(NORMBook.heading(x))+'</option>';}).join("")+'</select></label>')+
          field("contents","In contents","checkbox")+field("page","New page","checkbox")+
          (["extra","overview","note","asset"].includes(d.kind)?field("include","Include in publication","checkbox"):"")+
          (["extra","note","asset"].includes(d.kind)?field("hideHeading","Hide published table heading","checkbox"):"")+
          (d.kind==="asset"?field("comparativeMovements","Include comparative asset movements","checkbox"):"")+
          (d.kind==="extra"?'<button type="button" data-remove-table>Remove table</button>':"")+
          (d.kind==="note"||d.kind==="asset"?'<label>When excluded, publish text and references with <select data-prop="replacement"><option value="">No replacement</option>'+items.filter(function(x){return x!==d&&["asset","note","extra"].includes(x.kind);}).map(function(x){return '<option value="'+esc(x.key)+'" '+(x.key===(d.replacement==null&&d.source&&d.source.note==="2.2A"?"assets":d.replacement)?"selected":"")+'>'+esc(NORMBook.heading(x))+'</option>';}).join("")+'</select></label>':"")+
          (["note","asset","extra"].includes(d.kind)?field("suppress","Omit eligible zero details","checkbox"):"")+
          (d.kind==="note"?(d.source.lines||[]).filter(function(l){return l.type==="detail"&&l.key&&!l.required&&(data.zeroDetails||[]).includes(l.key);}).map(function(l){
            return '<label><input type="checkbox" data-optional="'+esc(l.key)+'" '+((d.optionalDetails||[]).includes(l.key)?"checked":"")+'> Confirm optional nil detail · '+esc(l.label)+'</label>';
          }).join(""):"")+
          '</div>'+(data.publication.layout.items.some(function(x){return x.key===d.key;})&&(group||d.kind==="extra")?editText(group?"Section|"+d.key.replace(/^section:/,""):"Note|"+d.key,d.title):"")+'<div class="extraEditor"></div></details>';
      }).join("");
      list.querySelectorAll("details").forEach(function(el){if(expanded.includes(el.dataset.identity))el.open=true;});
    }
    list.addEventListener("toggle",function(e){
      var part=e.target;
      if(!part.open||!part.hasAttribute("data-index"))return;
      var d=items[part.dataset.index],host=part.querySelector(".extraEditor");warn(part,d);
      if(d.kind==="extra"&&!host.hasChildNodes())tableEditor(host,d,items,touch);
    },true);
    list.addEventListener("click",function(e){
      if(!e.target.matches("[data-remove-table]"))return;
      var i=Number(e.target.closest("details").dataset.index),d=items[i],used=[];
      items.forEach(function(x){
        if(x.replacement===d.key||(x.rows||[]).some(function(row){return (row.links||[]).some(function(k){return k.includes(d.key);});}))used.push(x.title);
      });
      data.narrativeBlocks.forEach(function(x){
        if(x.Key===d.key||x.Html.includes(encodeURIComponent(d.key))||x.Html.includes(d.key))
          used.push(x.Type+" at "+x.Key+" "+x.Placement+" "+x.Sequence);
      });
      if(used.length)return problem("Move text or clear links first in "+used.join(", "),d,"[data-remove-table]");
      if(!d.rows.length||confirm("Remove "+d.title+" on the next save?")){
        items.splice(i,1);touch();display();save.scrollIntoView({block:"center"});
      }
    });
    display();
    box.addEventListener("input",function(e){
      var el=e.target,k=el.dataset.prop;
      if(el.dataset.optional){
        var panel=el.closest("[data-index]");
        items[panel.dataset.index].optionalDetails=Array.from(panel.querySelectorAll("[data-optional]:checked")).map(function(x){return x.dataset.optional;});
        touch();return;
      }
      if(!k)return;
      var part=el.closest("[data-index]"),d=items[part.dataset.index];
      d[k]=el.type==="checkbox"?el.checked:el.type==="number"?el.valueAsNumber:el.value;
      part.querySelector("summary").textContent=NORMBook.heading(d)+(d.include?"":" · Excluded");
      if(k==="title"||k==="number")list.querySelectorAll("option").forEach(function(o){if(o.value===d.key)o.textContent=NORMBook.heading(d);});
      touch();warn(part,d);
    });
    box.querySelectorAll("[data-add]").forEach(function(b){b.onclick=function(){
      var kind=b.dataset.add;
      items.push({kind:kind,key:kind+":"+crypto.randomUUID(),title:"New "+(kind==="extra"?"disclosure table":kind==="sub"?"subheading":"section"),number:"",parent:kind==="section"?"":"section:5",order:800,include:true,contents:kind!=="extra",rows:kind==="extra"?[]:undefined});
      touch();display();var added=entryPanel(items[items.length-1]);added.open=true;added.querySelector("input").focus();
    };});
    save.onclick=async function(){
      box.querySelectorAll(".layoutError").forEach(function(el){el.remove();});
      if(busy||pendingChanges.length)return problem("Recalculate saved financial changes first.");
      for(var d of items){
        if(!d.title.trim())return problem("Enter a title.",d,"[data-prop=title]");
        if(!Number.isInteger(d.order)||d.order<0||d.order>99999)return problem("Enter a sequence from 0 to 99999 for "+d.title,d,"[data-prop=order]");
        if(!d.include&&["note","asset"].includes(d.kind)){
          d.replacement=entryPanel(d).querySelector("[data-prop=replacement]").value;
          if(d.replacement&&!items.some(function(x){return x.include&&x.key===d.replacement;}))
            return problem("Choose an included replacement or No replacement for "+d.title,d,"[data-prop=replacement]");
        }
        if(d.kind!=="extra")continue;
        if(d.include&&!d.rows.some(function(r){return ["linked","manual"].includes(r.kind);}))
          return problem("Add a linked or manual detail to "+d.title+", exclude it or remove the table.",d,"[data-new=linked]");
        var results=NORMBook.supplement(d,NORMBook.sources(data,items));
        for(var i=0;i<d.rows.length;i++){
          var row=d.rows[i],prefix="[data-row-index='"+i+"'] ",name=d.title+" · row "+(i+1);
          if(!row.label.trim())return problem(name+" needs a description.",d,prefix+"[data-field=label]");
          if(row.kind==="linked"&&(!row.links.length||row.links.includes("")||new Set(row.links).size!==row.links.length))
            return problem(name+" needs distinct linked sources.",d,prefix+(row.links.length?"select":"[data-act=link]"));
          var fields=row.kind==="manual"?["current","prior","source"]:[];
          if(d.fairValue&&["manual","linked"].includes(row.kind))fields.push("classification","priorClass");
          for(var field of fields)if(row[field]==null||!String(row[field]).trim())
            return problem(name+" needs "+field+".",d,prefix+"[data-field="+field+"]");
          if(d.include&&results[i].pair&&results[i].pair.some(function(x){return x==null;}))
            return problem(name+" needs complete detail for both years.",d,prefix+(row.kind==="linked"?"select":"input"));
        }
      }
      save.disabled=true;list.inert=true;box.querySelectorAll("[data-add]").forEach(function(b){b.disabled=true;});
      message("Saving publication settings…","pending");
      try{
        remember();
        var json=JSON.parse(sessionStorage.getItem(cache)).fields.layout;
        var encoded=btoa(Array.from(new TextEncoder().encode(json),function(x){return String.fromCharCode(x);}).join(""));
        var url="NORM_Statements.aspx?reconcile=soci&run="+encodeURIComponent(data.meta.runId);
        var response=await fetch(url,{method:"POST",body:new URLSearchParams({inline:"1",accountingAction:"layout",
          accountingToken:accounting.token,version:data.publication.version,layout64:encoded})});
        var result=await response.json();
        if(result.expired){
          return problem("Your editing session expired. Sign in again if needed and reload this calculation to recover the settings, then save again.");
        }
        if(!response.ok||!result.saved){
          var affected=items.find(function(x){return result.message&&result.message.includes(x.title);});
          return problem(result.message||"Reopen the current authorised calculation.",affected,"input");
        }
        sessionStorage.setItem(cache,JSON.stringify({action:"layout",saved:true,release:data.meta.release,run:data.meta.runId}));
        dirty=false;message(result.message,"success");
        location.replace(url+"&saved=layout"+Date.now()+location.hash);
      }catch(error){
        problem("Save could not be confirmed. Check your sign-in and current calculation. Your entries remain here.");
      }finally{
        if(status.className!=="success"){save.disabled=false;list.inert=false;box.querySelectorAll("[data-add]").forEach(function(b){b.disabled=false;});}
      }
    };
    window.addEventListener("beforeunload",function(e){if(dirty){e.preventDefault();e.returnValue="";}});
  }
  function prepareBook(){
    document.addEventListener("click",async function(e){
      var button=e.target.closest("button.editText");
      if(!button)return;
      var url=button.dataset.url, dialog=document.createElement("dialog");
      dialog.id="writing";
      dialog.innerHTML='<button type="button" id="closeWriting">Close editor</button><div role="status">Opening editor…</div>';
      document.body.appendChild(dialog);
      dialog.showModal();
      dialog.addEventListener("close",function(){dialog.remove();});
      byId("closeWriting").onclick=function(){dialog.close();};
      var message=dialog.querySelector("[role=status]");
      async function read(options){
        var response=await fetch(url,options);
        var doc=new DOMParser().parseFromString(await response.text(),"text/html");
        if(!doc.querySelector("#narrativeEditorData"))throw Error("Reopen the reporting set.");
        return doc;
      }
      try{
        var doc=await read();
        if(!dialog.open)return;
        var form=doc.querySelector("form");
        form.id="writingForm";
        form.querySelectorAll(".norm-topbar,#narrativeRollover,script[src]").forEach(function(n){n.remove();});
        dialog.appendChild(form);
        var editorState=window.normNarrativeEditor(new URL(url,location.href).searchParams.get("focus"));
        message.textContent="";
        var submit=byId("SaveNarrativeBlock");
        if(!submit)return;
        submit.removeAttribute("onclick");
        function closeEditor(){
          if(submit.disabled)return;
          if(!editorState.changed()){dialog.close();return;}
          message.innerHTML='<strong>Unsaved changes</strong> <button type="button">Save and close</button> <button type="button">Discard changes</button> <button type="button">Continue editing</button>';
          var actions=message.querySelectorAll("button");
          actions[0].onclick=function(){message.textContent="";submit.click();};
          actions[1].onclick=function(){dialog.close();};
          actions[2].onclick=function(){message.textContent="";byId("blockEditor").focus();};
          actions[0].focus();
        }
        byId("closeWriting").onclick=closeEditor;
        dialog.oncancel=function(e){e.preventDefault();closeEditor();};
        form.onsubmit=async function(event){
          event.preventDefault();
          if(!window.normSubmitNarrative()||submit.disabled)return;
          var fields=new FormData(form);
          fields.set(submit.name,submit.value);
          submit.disabled=true;
          form.inert=true;
          var notice=byId("narrativeNotice");
          try{
            var result;
            try {result=await read({method:"POST",body:fields});}
            catch(failure){result=await read({cache:"no-store"});}
            var status=result.querySelector("#narrativeNotice").textContent.trim();
            var records=JSON.parse(result.querySelector("#narrativeEditorData").textContent).blocks;
            var saved=records.find(function(b){
              return b.Kind+"|"+b.Key===fields.get("blockDestination") && b.Placement===fields.get("blockPlacement") &&
                String(b.Sequence)===fields.get("blockSequence") && b.Type===fields.get("blockType") && b.Status===fields.get("blockStatus") &&
                (fields.get("blockId")==="0"||String(b.Id)===fields.get("blockId")) &&
                editorState.clean(b.Html)===editorState.clean(byId("blockEditor").innerHTML);
            });
            if(!saved){notice.textContent=status&&status!=="Narrative saved."?status:"Saved content does not match this edit. Your text is retained. Check the position and reopen the saved version before replacing it.";notice.scrollIntoView();return;}
            data.narrativeBlocks=records;
            checkReferences();
            dialog.close();
            if(button.closest("#statementDocument"))renderStatement();
            else {
              var extra=button.previousElementSibling;
              if(extra&&extra.classList.contains("savedText"))extra.remove();
              var target=new URL(url,location.href).searchParams.get("focus").split("|");
              button.insertAdjacentHTML("beforebegin",'<div class="savedText">'+narrativeBlocks(target[0],target[1],"Before")+narrativeBlocks(target[0],target[1],"After")+'</div>');
            }
            var current=Array.from(document.querySelectorAll("button.editText")).find(function(b){return b.dataset.url===url;});
            if(current){
              current.insertAdjacentHTML("beforebegin","<p role='status'>Narrative saved. Check the combined disclosure. Refresh assurance before review.</p>");
              current.scrollIntoView({block:"center"});
            }
          }catch(err){
            if(!dialog.open){alert("Narrative saved. Refresh to display the latest wording.");return;}
            notice.textContent="Unable to retrieve the saved version. Your text is retained. Check your connection and sign-in, then retry this block at the same position.";notice.scrollIntoView();
          }finally{form.inert=false;submit.disabled=false;}
        };
      }catch(err){if(form)form.remove();message.textContent="Editor unavailable. Reopen the current calculation and check the disclosure is included.";}
    });
    var tools=document.createElement("div");
    tools.id="publicationTools";
    tools.innerHTML='<button type="button" id="showBook">Publication preview</button> <span hidden id="bookActions"><button type="button" id="pdfBook">Print / Save as PDF</button> <button type="button" id="docBook">Editable Word</button> <button type="button" id="xlsBook">Excel workbook (XML)</button></span>';
    byId("normApp").before(tools);
    document.querySelector(".norm-top-actions").appendChild(byId("showBook"));
    if(data.packState&&!reconciliation){
      var path="NORM_ReportingReview.aspx?run="+data.meta.runId+"&check=PACK";
      tools.insertAdjacentHTML("afterbegin",'<strong>Preparing · working draft · '+esc(data.meta.entity)+' FY'+data.meta.yearCurrent+(data.submissionId?' · '+(data.packState==="Draft"?'changes since ':'latest submission ')+'#'+data.submissionId:'')+'</strong> <a class="norm-button norm-button-dark" href="'+path+'">'+(data.packState==="Draft"?"Submit for review":"Review pack and findings")+'</a>');
    }
    if(data.submissionId&&!reconciliation){
      tools.insertAdjacentHTML("beforeend",' <a href="NORM_ReportingReview.aspx?run='+data.meta.runId+'&amp;check=PACK&amp;activity=review">Review submitted statements</a>');
    }
    var nav=document.querySelector(".norm-topbar");
    new ResizeObserver(function(){document.documentElement.style.setProperty("--norm-nav-height",nav.offsetHeight+"px");}).observe(nav);
    tools.insertAdjacentHTML("beforeend",'<p id="referenceWarning" role="alert"></p>');
    checkReferences();
    if(accounting&&reconciliation){
      batchControls(tools);
      structureEditor(tools);
      tools.insertAdjacentHTML("beforeend",'<details id="scope"><summary>Disclosure applicability and additional text</summary><p>Review any omitted required schedules in Reporting structure and contents. Review additional topics against the reporting basis and both years. A zero alone does not justify exclusion. Record the circumstances and basis for your decision. Saved text is retained on exclusion.</p>'+
        editText("Overview|OVERVIEW","Overview")+
        statements.find(function(s){return s.layout==="notes";}).disclosures.filter(function(d){return d.manualSchedule;}).map(function(d){return '<p><a href="'+esc(d.manualSchedule.editUrl)+'">'+esc(d.title)+'</a></p>'+editText("Schedule|"+d.code,d.title);}).join("")+
        data.scope.map(function(d){return '<details id="scope-'+d.code+'"><summary>'+esc(d.label)+' · '+(!d.reason?"Review":d.selected?"Included":"Excluded")+'</summary><p>'+esc(d.detail)+'</p><select aria-label="Applicability"><option value="1">Include</option><option value="0" '+(d.selected===false?"selected":"")+'>Exclude</option></select> <textarea aria-label="Basis for decision" maxlength="1000" placeholder="Reason and source">'+esc(d.reason||"")+'</textarea> <button type="button" data-topic="'+d.code+'">Save decision</button>'+(d.selected?'<div class="savedText">'+blockPair({code:"PROFILE_"+d.code},"Before")+blockPair({code:"PROFILE_"+d.code},"After")+"</div>"+editText("Note|PROFILE_"+d.code,d.label):"")+'</details>';}).join("")+'</details>');
      tools.querySelectorAll("[data-topic]").forEach(function(b){b.onclick=function(){
        var reason=b.parentNode.querySelector("textarea").value.trim();
        if(reason.length<8)return alert("Explain the entity circumstances and basis for this decision.");
        postAccounting("scope",{topic:b.dataset.topic,include:b.parentNode.querySelector("select").value,reason:reason});
      };});
    }
    var book=byId("printBook");
    byId("showBook").onclick=function(){
      var show=document.body.classList.toggle("preview08");
      if(show)buildPrintBook();
      book.setAttribute("aria-hidden",String(!show));
      byId("bookActions").hidden=!show;
      this.textContent=show?"Return to preparation":"Publication preview";
      tools.scrollIntoView();
    };
    byId("pdfBook").onclick=requestPrint;
    byId("docBook").onclick=async function(){
      try{
        var doc=await NormWord.build(book,data.meta,data.publication.layout.wordTemplate);
        downloadBook("docx",doc.type,doc);
      }catch(error){alert("Word export unavailable. "+error.message);}
    };
    byId("xlsBook").onclick=function(){
      var xml='<?xml version="1.0"?><?mso-application progid="Excel.Sheet"?><Workbook xmlns="urn:schemas-microsoft-com:office:spreadsheet" xmlns:ss="urn:schemas-microsoft-com:office:spreadsheet"><Styles><Style ss:ID="Default"><Alignment ss:Vertical="Top" ss:WrapText="1"/><Font ss:FontName="Arial" ss:Size="10"/></Style><Style ss:ID="Money"><Alignment ss:Horizontal="Right"/><NumberFormat ss:Format="#,##0.###;(#,##0.###);–"/></Style><Style ss:ID="Sum" ss:Parent="Money"><Font ss:Bold="1"/><Borders><Border ss:Position="Top" ss:LineStyle="Continuous" ss:Weight="1"/></Borders></Style><Style ss:ID="Final" ss:Parent="Sum"><Borders><Border ss:Position="Top" ss:LineStyle="Continuous" ss:Weight="1"/><Border ss:Position="Bottom" ss:LineStyle="Double" ss:Weight="3"/></Borders></Style><Style ss:ID="Detail"><Alignment ss:Horizontal="Left" ss:Indent="1"/></Style><Style ss:ID="Year"><Alignment ss:Horizontal="Right"/><Font ss:Bold="1"/></Style><Style ss:ID="Head"><Font ss:Bold="1"/></Style></Styles>';
      book.querySelectorAll(".norm-print-page").forEach(function(page,i){
        xml+='<Worksheet ss:Name="'+("Draft "+(i+1))+'"><Table><Column ss:Width="340"/><Column ss:Span="3" ss:Width="100"/>';
        function visit(node){
          if(node.nodeType===3){if(node.textContent.trim())xml+='<Row><Cell><Data ss:Type="String">'+esc(node.textContent)+'</Data></Cell></Row>';return;}
          if(node.tagName==="TR"){
            xml+="<Row>";
            Array.from(node.cells).forEach(function(cell){
              var v=cell.innerText.trim().replace(/\n/g," "),numeric=cell.tagName==="TD"&&!cell.classList.contains("norm-note")&&/^\(?[\d,]+(\.\d+)?\)?$/.test(v);
              if(v==="–"&&cell.tagName==="TD"&&!cell.classList.contains("norm-note")){numeric=true;v="0";}
              var style=cell.tagName==="TD"&&!cell.classList.contains("norm-note")?(node.matches(".total,.subtotal")?"Sum":"Money"):node.closest("thead")||node.matches(".total,.subtotal,.group,.ppeSection")?"Head":"Default";
              if(node.closest(".supplement")){
                if(node.matches(".detail")&&cell.cellIndex===0)style="Detail";
                if(node.closest("thead")&&cell.cellIndex)style="Year";
                if(node.matches(".total")&&style==="Sum")style="Final";
              }
              if(node.closest(".norm-narrative-block")){numeric=false;style=cell.tagName==="TH"?"Head":"Default";v=cell.innerText.trim();}
              xml+='<Cell ss:StyleID="'+style+'"><Data ss:Type="'+(numeric?"Number":"String")+'">'+(numeric?v.replace(/,/g,"").replace("(","-").replace(")",""):esc(v))+'</Data></Cell>';
            });
            xml+="</Row>";
          }else if(node.matches("h1,h2,h3,p,li,.norm-print-draft,.norm-narrative-block header")){
            var clone=node.cloneNode(true);clone.querySelectorAll("br").forEach(function(br){br.replaceWith("\n");});visit(document.createTextNode(clone.textContent));
          }else node.childNodes.forEach(visit);
        }
        visit(page);xml+="</Table></Worksheet>";
      });
      downloadBook("xml","application/vnd.ms-excel",xml+"</Workbook>");
    };
    var originalTitle=document.title;
    window.addEventListener("afterprint",function(){document.title=originalTitle;});
    window.addEventListener("beforeprint",function(){document.title=data.meta.statementFile;if(pendingChanges.length)byId("printBook").textContent="Awaiting recalculation";else buildPrintBook();});
  }
  function downloadBook(ext,type,content){
    var link=document.createElement("a");
    link.download=data.meta.statementFile+"."+ext;
    link.href=URL.createObjectURL(content instanceof Blob?content:new Blob(["\ufeff",content],{type:type}));
    link.click();setTimeout(function(){URL.revokeObjectURL(link.href);},30000);
  }
  function financialTable(headings,rows,unit){
    return '<table class="accounts"><thead><tr><th>'+esc(unit||"A$’000")+'</th>'+headings.map(function(h){return "<th>"+esc(h)+"</th>";}).join("")+"</tr></thead><tbody>"+rows+"</tbody></table>";
  }
  function financialRow(label,values,kind,note,precision){
    if(kind==="section")return '<tr class="group"><th colspan="'+(values.length+1+(note!=null?1:0))+'">'+esc(label)+'</th></tr>';
    return '<tr class="'+esc(kind||"detail")+'"><th>'+esc(label)+'</th>'+(note==null?"":'<td class="norm-note">'+esc(note)+'</td>')+values.map(function(v){return "<td>"+NORMBook.amount(v,precision)+"</td>";}).join("")+"</tr>";
  }
  function noteTable(d){
    var item=d.source,manual=item.manualSchedule,rows="";
    if(manual){
      manual.rows.forEach(function(line){rows+=financialRow(line.label,[line.current,line.prior],line.total?"total":"detail",null,manual.precision);});
    }else{
      noteLines(item.lines).forEach(function(l){
        var pair=[l.reported==null?l.amount:l.reported,l.prior];
        if(d.suppress&&l.type==="detail"&&NORMBook.zero(pair.concat([l.amount]),!(data.zeroDetails||[]).includes(l.key)||!(d.optionalDetails||[]).includes(l.key)||l.required===true))return;
        rows+=financialRow(l.label,pair,l.type);
      });
      rows+=financialRow(noteTotalLabel(item),[item.reported==null?item.amount:item.reported,item.priorAmount],"total");
    }
    return financialTable([data.meta.yearCurrent,data.meta.yearPrior],rows,manual?manual.unit:null);
  }
  function annualBook(draftNotes){
    function narrativeBlocks(kind,key,placement){
      return (data.narrativeBlocks||[]).filter(function(b){
        return b.Kind===kind&&b.Key===key&&b.Placement===placement&&b.Html;
      }).map(function(b){return '<div data-block="'+esc(b.Id)+'" class="norm-narrative-block">'+(b.Type==="AccountingPolicy"?'<h3>Accounting policy</h3>':"")+resolvedText(b)+'</div>';}).join("");
    }
    function blockPair(item,side){
      var kinds=side==="Before"?["Note","Schedule"]:["Schedule","Note"];
      return kinds.map(function(k){return narrativeBlocks(k,item.code,side);}).join("");
    }
    var items=NORMBook.hierarchy(data),toc=[],pages=[];
    function blocks(d,side){
      var moved=items.filter(function(x){return !x.include&&x.replacement===d.key&&x.kind==="note";}).map(function(x){
        return blockPair(x.source,side)+(side==="After"&&x.source.narrative?"<p>"+esc(x.source.narrative)+"</p>":"");
      }).join("");
      return ownBlocks(d,side)+moved;
    }
    function ownBlocks(d,side){
      if(d.kind==="section"||d.kind==="sub")return narrativeBlocks("Section",d.key.replace(/^section:/,""),side);
      if(d.kind==="overview")return narrativeBlocks("Overview","OVERVIEW",side);
      if(d.kind==="topic"||d.kind==="extra")return blockPair({code:d.key},side);
      return d.kind==="note"?blockPair(d.source,side):"";
    }
    items.forEach(function(d){d.hasText=!!(blocks(d,"Before")+blocks(d,"After"));});
    var list=NORMBook.ordered(items).filter(function(x){return (!draftNotes||x.item.kind!=="face")&&(x.item.hasText||x.item.kind!=="overview");});
    var open=[];
    function close(depth){
      while(open.length&&open[open.length-1].depth>=depth){
        var closing=open.pop().item,text=blocks(closing,"After");
        if(text)pages.push('<section data-key="'+esc(closing.key)+'" class="norm-print-page disclosure">'+text+'</section>');
      }
    }
    list.forEach(function(entry,index){
      var d=entry.item,depth=entry.depth,anchor="part"+index,title=NORMBook.heading(d),html=blocks(d,"Before");
      close(depth);
      var group=["section","sub","topic"].includes(d.kind),face=d.kind==="face";
      if(group)open.push(entry);
      if(face){
        var s=d.source,lines=s.rows.filter(function(r){return !["CF_CSH_RECON","CF_CSH_CHANGE","EQU_RES_PRECISION"].includes(r.code);});
        if(s.code==="SOCI"&&!lines.some(function(r){return r.code==="OCI_TOTAL";})){
          var equity=statements.find(function(t){return t.code==="SOCE";});
          if(equity)lines=lines.concat(equity.rows.filter(function(r){return ["EQU_TOT_TCL_COI","EQU_TOT_TCL"].includes(r.code);}));
        }
        var k=s.code==="SCF"?"CASH":s.code,years=[data.meta.yearCurrent,data.meta.yearPrior];
        var budget=lines.some(function(r){return r.budget!=null;});
        if(budget)years.push("Original budget");
        var body=lines.map(function(r){
          var pair=[r.reported==null?r.computed:r.reported,r.prior];
          if(budget)pair.push(r.budget);
          var kind=["section","subsection","major","lead"].includes(r.type)?"section":/^total|^net /i.test(r.label)?"total":r.type;
          return financialRow(r.label,pair,kind,NORMBook.publishedNote(r.note,items,r.code));
        }).join("");
        html='<p>'+(s.code==="SOFP"?"As at":"For the year ended")+' 30 June '+data.meta.yearCurrent+'</p>'+narrativeBlocks("Statement",k,"Before")+financialTable(["Notes"].concat(years),body)+narrativeBlocks("Statement",k,"After");
      }
      if(d.kind==="note")html+=noteTable(d)+(d.source.narrative?'<p>'+esc(d.source.narrative).replace(/\n/g,"<br>")+'</p>':"");
      if(d.kind==="extra")html+=supplementTable(d,items,false);
      if(d.kind==="asset")html+=data.assets.filter(function(p,i){return !p.adopted&&(!i||d.comparativeMovements);}).map(function(p){return assetTable(p,false,false,d.suppress);}).join("");
      if(!group)html+=blocks(d,"After");
      if(d.contents&&!d.hideHeading)toc.push('<li style="padding-left:'+depth*1.3+'em"><a href="#'+anchor+'">'+esc(title)+'</a></li>');
      var tag="h"+(depth+1);
      pages.push('<section data-key="'+esc(d.key)+'" data-kind="'+d.kind+'" class="norm-print-page '+(face?"face":"disclosure")+(group?" groupHeading":"")+(d.page?" breakBefore":"")+'"'+(draftNotes&&d.number?' data-published="'+esc(d.number)+'" tabindex="-1"':'')+'>'+(d.hideHeading?"":'<'+tag+' id="'+anchor+'"><a name="'+anchor+'"></a>'+esc(title)+'</'+tag+'>')+html+(draftNotes&&["note","extra"].includes(d.kind)?editText((d.source&&d.source.manualSchedule?"Schedule|":"Note|")+d.key,d.title):"")+'</section>');
    });
    close(0);
    if(draftNotes)return pages.join("");
    return '<section class="norm-print-page contents"><div class="norm-print-draft">DRAFT · '+esc(data.meta.entity)+'</div><h1>Financial statements for the year ended 30 June '+data.meta.yearCurrent+'</h1><h2>Contents</h2><ol>'+toc.join("")+'</ol></section>'+pages.join("");
  }
  function buildPrintBook() {
    byId("printBook").innerHTML = data.assets ? annualBook() : statements.map(function (statement) {
      if (statement.layout === "notes") { return printNotes(statement); }
      if (statement.layout === "adminNotes") { return printAdministeredNotes(statement); }
      if (statement.layout === "assetMovement") { return printAsset(statement); }
      return printStandard(statement);
    }).join("");
    if(data.assets)byId("printBook").classList.add("annual");
    if(data.assets)byId("printBook").querySelectorAll(".norm-narrative-block small").forEach(function(el){el.remove();});
    Array.prototype.forEach.call(byId("printBook").querySelectorAll(".norm-print-number, td.norm-amount, .norm-financial-table thead th:nth-child(n+3), .norm-note-table thead th:not(:first-child), .norm-asset-table thead th:nth-child(n+3)"), function (cell) {
      cell.style.setProperty("text-align", "right", "important");
      cell.setAttribute("align", "right");
    });
  }

  function go(route,text,target,line){
    return '<button type="button" data-go="'+esc(route)+'" data-jump="'+esc(target)+'" data-line="'+esc(line)+'">'+esc(text)+'</button>';
  }
  function jumpTo(node){
    if(!node)return;
    for(var parent=node;parent;parent=parent.parentElement) if(parent.tagName==="DETAILS")parent.open=true;
    node.tabIndex=-1;
    node.focus({preventScroll:true});
    node.scrollIntoView({block:"center"});
  }
  document.addEventListener("click",function(e){
    var b=e.target.closest("[data-go]");
    if(!b)return;
    function follow(){
      var line=Array.from(document.querySelectorAll("[data-line-code]")).find(function(r){return r.dataset.lineCode===b.dataset.line;});
      jumpTo(line||byId(b.dataset.jump)||byId("statementDocument"));
    }
    if(b.dataset.go && location.hash!=="#"+b.dataset.go){
      window.addEventListener("hashchange",follow,{once:true});
      location.hash=b.dataset.go;
    }else follow();
  });

  function blocking(v){return v.result==="Fail" && (v.severity==="Blocking" || v.severity==="Disclosure review");}
  function decisionId(v){return "decision-"+v.code+"-"+v.year;}
  function actionFor(v){
    var code=v.code,run=data.meta.runId;
    if(code==="PACK_REVIEW"||code==="REVIEW_FINDINGS")return '<p>'+esc(v.detail)+'</p><a href="NORM_ReportingReview.aspx?run='+run+'&amp;check=PACK#findings">Open pack and findings</a>';
    if(v.decision&&!v.decision.Accepted)return '<p>Review the underlying amount below. Explain your judgement or correct the source and recalculate.</p>';
    if(v.tasks)return '<details><summary>Complete evidence or review</summary>'+v.tasks.map(function(t){
      return '<p>'+esc(t.label)+" · "+esc(t.status)+' · <a href="'+(t.evidence?'NORM_Reporting.aspx?evidence=1&amp;':'NORM_ReportingReview.aspx?')+
        'run='+run+'&amp;check='+encodeURIComponent(t.code)+(t.evidence?'':'#disclosure')+'">'+(t.evidence?'Record evidence':'Review disclosure')+'</a></p>';
    }).join("")+'</details>';
    if(/^PPE_\d+$/.test(code))return '<p>Agree opening plus movements to closing and check cash purchases. Both differences must be zero.</p>'+go("","Open asset movements","ppe"+code.slice(4));
    if(code==="CASH_OWNER")return ' <a href="NORM_ReportingReview.aspx?run='+run+'&amp;check=CASH-SUPPORT#disclosure">Review cash disclosure</a>';
    if(code==="CASH_EVIDENCE")return ' <a href="NORM_Reporting.aspx?run='+run+'&amp;evidence=1&amp;check=CASH-SUPPORT">Check cash evidence</a>';
    if(/^DISCLOSURE_(KMP|MATURITY)$/.test(code))return '<p>Complete both years and save the supporting references. Check for a reconciled outcome, then record your finding.</p><a href="NORM_ManualEntry.aspx?run='+run+'&amp;schedule='+code.slice(11)+'">Open manual schedule</a> · <a href="NORM_Reporting.aspx?run='+run+'&amp;evidence=1&amp;check='+code.slice(11)+'">Record evidence</a>';
    if(code==="DISCLOSURE_CASH-SUPPORT")return '<p>'+esc(v.detail)+'</p><a href="NORM_Reporting.aspx?run='+run+'&amp;evidence=1&amp;check=CASH-SUPPORT">Record cash evidence</a>';
    if(/^DISCLOSURE_/.test(code))return ' <a href="NORM_Reporting.aspx?run='+run+'&amp;evidence=1&amp;check='+encodeURIComponent(code.slice(11))+'">Check disclosure</a>';
    if(/^(DRAFT_MAPPING_REVIEW|REVIEW_|CASH_JOURNAL_APPROVAL)/.test(code))return ' <a href="NORM_ReportingReview.aspx?run='+run+'">Submit and review</a>';
    if(/TRIAL_BALANCE|^TB_/.test(code))return ' <a href="NORM_SourceHistory.aspx">Check source imports</a>';
    var cash=/^CASH_FLOW/.test(code),equity=/EQUITY/.test(code);
    if(!accounting && !data.baseline)return go(code.indexOf("CASH")>=0?"scf":equity?"soce":"soci","Inspect statement","statementDocument");
    if(!accounting)return ' <a href="NORM_Statements.aspx?run='+run+'&amp;reconcile=soci#'+(cash?'scf':equity?'soce':'soci')+'">Investigate</a>';
    if(/MAPPING|UNMAPPED|CLASSIFICATION/.test(code))return go(cash?"scf":"soci","Check mappings","configuredMappings");
    if(code==="CASH_FLOW_SOURCE")return go("scf","Inspect cash sources","adopt","CF_CSH_OPEN");
    if(cash)return go("scf","Inspect cash flows","statementDocument","CF_CSH_RECON");
    if(equity)return go("soce","Inspect equity","equityEvidence");
    return ' <a href="NORM_Reporting.aspx?run='+run+'&amp;evidence=1">Check reporting inputs</a>';
  }
  function decisionForm(d){
    if(d.Accepted)return '<p>'+esc(d.Evidence)+'</p>';
    if(!accounting)return "";
    return '<p>Published total agrees. Consider all differences together and any qualitative impact. Recalculation or new references require fresh judgement.</p>'+
      '<label>Why are these differences immaterial?<textarea rows="2" maxlength="500"></textarea></label>'+
      '<button type="button" class="norm-button" data-ack="'+esc(d.Key)+'">Acknowledge as immaterial</button><span role="alert"></span>';
  }
  function renderValidations() {
    var validations=data.validations||[],groups=[[],[],[]];
    validations.forEach(function(v){groups[v.result==="Pass"?2:blocking(v)?0:1].push(v);});
    byId("validationScore").textContent = groups[2].length+" / "+validations.length+" resolved";
    byId("validationList").innerHTML=["Action required","Review or acknowledge","Resolved"].map(function(title,i){
      return '<details class="assurance-group" id="assurance'+i+'" style="--accent:'+["#952d25","#785500","#176444"][i]+';--wash:'+["#fcebe8","#fff4ce","#e5f6ee"][i]+'"'+(!i?' open':'')+'><summary>'+title+' ('+groups[i].length+')</summary>'+
        groups[i].map(function(v){
          var d=v.decision;
          return '<article class="norm-validation '+["fail","warning","pass"][i]+'" id="'+esc(decisionId(v))+'"><div><strong>'+esc(v.label)+'</strong> '+
            (d?(d.Accepted?"Acknowledged":"Judgement required"):i===2?"Passed":"")+
            (i===2?"":actionFor(v))+(d?(d.Accepted?"":'<p>'+esc(d.Summary).split(". ").join("</p><p>")+'</p>')+decisionForm(d):'')+
            '<details><summary>Check evidence</summary>'+esc(v.detail)+'<br><small>'+esc(v.code+" · "+v.severity+" · "+(v.rawResult||v.result))+'</small></details></div></article>';
        }).join("")+'</details>';
    }).join("");
    byId("validationList").oninput=function(e){
      if(e.target.tagName==="TEXTAREA")e.target.closest("article").querySelector("[role=alert]").textContent="";
    };
    byId("validationList").onclick=function(e){
      var b=e.target.closest("[data-ack]");
      if(!b)return;
      var reason=b.parentElement.querySelector("textarea").value.trim();
      if(reason.length<10){b.nextElementSibling.textContent=" Explain your judgement in at least 10 characters.";return;}
      b.disabled=true;
      postAccounting("acknowledge",{decisionKey:b.dataset.ack,reason:reason});
    };

    var coverage = 0;
    validations.forEach(function (item) { if (item.code === "MAPPING_VALUE_COVERAGE") { coverage = Number(item.actual || 0); } });
    byId("coverageValue").textContent = decimal(coverage, 1) + "%";
    byId("coverageBar").style.width = Math.max(0, Math.min(100, coverage)) + "%";

    var comparison = { tied: 0, close: 0, variance: 0, total: 0 };
    statements.forEach(function (statement) {
      (statement.rows || []).forEach(function (row) {
        if (row.published === null || row.published === undefined) { return; }
        comparison.total++;
        var state = reconciliationAmount(row.reported == null ? row.computed : row.reported) === reconciliationAmount(row.published) ? "tied" : "variance";
        if (state === "tied") { comparison.tied++; }
        else if (state === "close") { comparison.close++; }
        else if (state === "variance") { comparison.variance++; }
      });
    });
    byId("comparisonSummary").hidden = comparison.total === 0;
    byId("comparisonSummary").innerHTML = '<span class="norm-kicker">FY' + esc(data.meta.yearCurrent) + ' audited comparison</span><div>' +
      '<article class="tied"><strong>' + comparison.tied + '</strong><small>Tied</small></article>' +
      '<article class="close"><strong>' + comparison.close + '</strong><small>Within 1%</small></article>' +
      '<article class="variance"><strong>' + comparison.variance + '</strong><small>Review</small></article></div>';

    var disclosures = data.disclosures || [];
    if(data.packState){
      byId("disclosureProgress").innerHTML='<strong>Reporting pack · '+esc(data.packState==="Reviewed"?"Review accepted":data.packState==="Prepared"?"Awaiting review":"Draft")+'</strong><p>Check disclosure applicability and policies with the complete pack.</p>';
      return;
    }
    var requiredDisclosures = disclosures.filter(function (item) { return item.required; });
    var completedDisclosures = requiredDisclosures.filter(function (item) { return item.status === "Complete (checks)"; });
    byId("disclosureProgress").innerHTML = requiredDisclosures.length ? '<span class="norm-kicker">Disclosure completeness</span><div><strong>' + completedDisclosures.length + ' / ' + requiredDisclosures.length + '</strong><span>passed all checks</span></div>' +
      '<div class="norm-meter"><i style="width:' + Math.round(100 * completedDisclosures.length / requiredDisclosures.length) + '%"></i></div>' +
      (data.meta.canPrepare ? '<a href="' + esc(data.meta.reportingUrl) + '#disclosure-register">Open disclosure register →</a>' : '') : '';
  }

  function renderReadiness() {
    var validations = data.validations || [];
    var red=validations.filter(blocking).length;
    var review=validations.filter(function(v){return !blocking(v)&&v.result!=="Pass";}).length;
    var pending=validations.filter(function(v){return v.decision&&!v.decision.Accepted;}).length;
    var box=byId("runReadiness");
    box.className="norm-readiness "+(red?"fail":review?"warning":"ready");
    box.innerHTML='<div><strong>Assurance</strong> '+go("",red+" action required","assurance0")+
      go("",review+" to review"+(pending?" · "+pending+" awaiting judgement":""),"assurance1")+
      go("",(validations.length-red-review)+" resolved","assurance2")+'</div>';
    if(data.approvalBlockers)box.insertAdjacentHTML("beforeend",'<details><summary>'+red+' action groups · '+data.approvalBlockers.length+' submission blockers</summary><p>Review findings and approval are separate steps. Open Action required for links.</p><ol>'+data.approvalBlockers.map(function(t){return "<li>"+esc(t)+"</li>";}).join("")+'</ol><a href="NORM_ReportingReview.aspx?run='+data.meta.runId+'">Submit and review</a></details>');
    box.hidden = false;
  }

  function renderUnmapped() {
    renderUnmappedPeriod(byId("unmappedButton"), data.unmapped, false);
    if (data.priorUnmapped) renderUnmappedPeriod(byId("priorUnmappedButton"), data.priorUnmapped, true);
  }

  function renderUnmappedPeriod(button, unmapped, comparative) {
    var sources = (unmapped && unmapped.sources) || [];
    var period = data.priorUnmapped ? "FY" + (comparative ? data.meta.yearPrior : data.meta.yearCurrent) + " " : "";
    button.hidden = false;
    button.innerHTML = '<span class="norm-status ' + (sources.length ? 'warning' : 'pass') + '"></span><span><strong>' +
      period + sources.length.toLocaleString("en-AU") + ' unmapped rows</strong><small>Net $\'000 ' + number(unmapped ? unmapped.amount : 0) + '</small></span>';
    button.addEventListener("click", function () {
      openTrace({ label: "Unmapped source rows", note: "–", computed: unmapped.amount,
        published: null, variance: null, status: "Unmapped", sources: sources, comparative: comparative }, button);
    });
  }

  function noteGroups(sources) {
    var groups = {};
    sources.forEach(function (source) {
      var key = source.note || "Unclassified";
      if (!groups[key]) { groups[key] = { label: key, amount: 0, count: 0 }; }
      groups[key].amount += Number(source.amount || 0);
      groups[key].count++;
    });
    return Object.keys(groups).map(function (key) { return groups[key]; })
      .sort(function (a, b) { return Math.abs(b.amount) - Math.abs(a.amount); });
  }

  function openTrace(row, trigger) {
    lastFocus = trigger || null;
    if (row.noteRounding) { openAccountingTrace(row); return; }
    var sources = row.sources || [];
    var notes = noteGroups(sources);
    var reported = row.reported == null ? "" :
      '<article><span>Reported</span><strong>' + number(row.reported) + '</strong></article>';
    var published = row.published == null ? "" :
      '<article><span>Audited FY' + esc(data.meta.yearCurrent) + '</span><strong>' + number(row.published) + '</strong></article>' +
      '<article class="' + statusClass(row.status) + '"><span>Variance</span><strong>' + number(row.variance || 0) + '</strong></article>';
    var computed = row.reported == null ? '<article><span>Computed</span><strong>' + number(row.computed) :
      '<article><span>Underlying ($\'000)</span><strong>' + decimal(row.computed, 3);
    var comparison = reported || published
      ? '<div class="norm-trace-comparison">' + reported + computed + '</strong></article>' + published + '</div>' : "";
    var noteTable = notes.length > 1 ? '<section class="norm-trace-section"><div class="norm-trace-section-head"><h3>Note classifications</h3><span>' + notes.length + ' groups</span></div><table><tbody>' +
      notes.map(function (note) { return '<tr><td>' + esc(note.label) + '<small>' + note.count + ' source rows</small></td><td>' + number(note.amount) + '</td></tr>'; }).join("") +
      '</tbody></table></section>' : "";
    var sourceRows = sources.length ? sources.map(function (source) {
      var search = [source.gl, source.company, source.ledger, source.text, source.note, source.cash, source.mapping].join(" ").toLowerCase();
      var account = source.sapUrl
        ? '<a class="norm-sap-link" href="' + esc(source.sapUrl) + '" target="_blank" rel="noopener" title="Open G/L line items in SAP Fiori"><strong>' + esc(source.gl) + '</strong><span>Open in SAP ↗</span></a>'
        : '<strong>' + esc(source.gl) + '</strong>';
      return '<tr data-source-row data-search="' + esc(search) + '" class="' + (source.synthetic ? 'synthetic' : '') + '"><td>' + account + '<small>' + (source.company ? 'Company ' + esc(source.company) + ' · ' : '') + esc(source.ledger) +
        (source.derivation === "CASH_FLOW" ? ' · FY' + esc(source.year) + ' import #' + esc(source.importId) : '') + ' · source row ' + esc(source.row) + '</small></td>' +
        '<td>' + esc(source.text) + (source.cash ? '<span class="norm-tag">' + esc(source.cash) + '</span>' : '') +
        (source.mapping ? '<small class="norm-mapping-rule">' + esc(source.mapping) + '</small>' : '') +
        (source.journal ? '<small>Journal #' + esc(source.journal) + ' · ' + esc(source.journalDescription) + '</small>' : '') +
        '</td><td>' + (source.journal || source.derivation === "CASH_FLOW" ? decimal(source.sourceAmount, 2) : number(source.sourceAmount)) +
        '</td><td>' + (source.journal || source.derivation === "CASH_FLOW" ? decimal(source.amount, 3) : number(source.amount)) + '</td></tr>';
    }).join("") : '<tr><td colspan="4">No contributing source rows were recorded for this line.</td></tr>';

    var searchBox = sources.length > 8 ? '<label class="norm-trace-search"><span>Find a source account</span><input id="traceSearch" type="search" placeholder="G/L, description, note or cash-flow class" autocomplete="off"><small id="traceSearchCount">' + sources.length + ' rows</small></label>' : '';

    byId("traceDrawer").innerHTML = '<header class="norm-trace-head"><button type="button" id="closeTrace" aria-label="Close derivation">×</button>' +
      '<span class="norm-kicker">Frozen figure derivation · FY' + esc(row.comparative ? data.meta.yearPrior : data.meta.yearCurrent) + ' · Run #' + esc(row.runId || data.meta.runId) + '</span><h2>' + esc(row.label) + '</h2><p>Note ' + esc(row.note || '–') + ' · ' + sources.length + ' contributing row' + (sources.length === 1 ? '' : 's') + '</p>' + comparison + '</header>' +
      '<div class="norm-trace-body">' + noteTable + '<section class="norm-trace-section"><div class="norm-trace-section-head"><h3>Trial-balance lineage</h3><span>Presented in $\'000</span></div>' +
      searchBox + '<table class="norm-source-table"><thead><tr><th>Account</th><th>Description and classification</th><th>Source $</th><th>Contribution $\'000</th></tr></thead><tbody>' + sourceRows + '</tbody></table></section>' +
      '<p class="norm-trace-proof">Source-set SHA-256: ' + esc(row.comparative ? data.meta.priorFileHash : data.meta.fileHash) + '<br>Input/configuration fingerprint: ' + esc(data.meta.fingerprint) +
      '<br>SAP links open live G/L line-item investigation. The frozen NORM lineage and retained originals remain the run evidence.</p></div>';
    showTrace();
  }

  function showTrace() {
    byId("traceScrim").hidden = false;
    byId("traceDrawer").classList.add("open");
    byId("traceDrawer").setAttribute("aria-hidden", "false");
    byId("closeTrace").addEventListener("click", closeTrace);
    bindTraceSearch();
    byId("closeTrace").focus();
  }

  function openAccountingTrace(row) {
    var rounded = row.noteRounding;
    if(row.comparative && data.meta.approvedPrior) rounded.canRound=false;
    var sources = row.sources || [];
    var working = (accounting ? accounting.accounts : []).filter(function (entry) { return entry.prior === row.comparative; });
    function aud(value) { return value == null ? 'Unavailable' : decimal(value * 1000, 2); }
    function tile(label, value) { return '<article><span>' + esc(label) + '</span><strong>' + value + '</strong></article>'; }
    function displayed(value) { return value == null ? 'N/A' : (value === 0 ? '0' : number(value)); }
    var net = Object.create(null);
    sources.forEach(function (source) {
      net[source.gl] = (net[source.gl] || 0) + Math.round(Number(source.amount || 0) * 100000);
    });
    function accountRow(source) {
      var gl = '<strong>' + esc(source.gl) + '</strong>';
      return '<tr><td>' + (source.sapUrl ? '<a class="norm-sap-link" href="' + esc(source.sapUrl) +
        '" target="_blank" rel="noopener" title="Open G/L line items in SAP Fiori">' + gl + '</a>' : gl) + '</td><td>' + esc(source.text || '') + (source.year && !row.note ? '<small>FY' + esc(source.year) + '</small>' : '') +
        (source.journal ? '<small>Journal #' + esc(source.journal) + ' · ' + esc(source.journalDescription) + '</small>' :
          (source.synthetic ? '<small>Synthetic source row</small>' : '')) +
        '</td><td>' + esc(source.statementLine || '–') + '</td><td>' + esc(source.cash || '–') +
        '</td><td>' + decimal(source.sourceAmount, 2) + '</td><td>' + aud(source.amount) + '</td></tr>';
    }
    function table(rows) {
      return '<table class="norm-source-table"><thead><tr><th>GL</th><th>Account</th><th>Financial mapping</th><th>Cash-flow mapping</th>' +
        '<th>Source ($)</th><th>Contribution ($)</th></tr></thead><tbody>' +
        (rows.length ? rows.map(accountRow).join('') : '<tr><td colspan="6">None for this period.</td></tr>') + '</tbody></table>';
    }
    var zero = sources.filter(function (source) { return net[source.gl] === 0; });
    working.filter(function (account) { return account.line === row.code && !(account.gl in net); }).forEach(function (account) {
      zero.push({ gl: account.gl, text: (account.label || '') + ' · working mapping', statementLine: account.line,
        cash: account.cash, sourceAmount: null, amount: 0 });
    });
    var unmapped = (row.comparative ? data.priorUnmapped : data.unmapped) || {};
    var gls = Object.create(null);
    sources.concat(zero, unmapped.sources || []).forEach(function (source) { gls[source.gl] = source; });
    var editable = working.filter(function (account) { if(account.equity || /^EQU_/.test(row.code))return false; return /^CF_/.test(row.code) || account.gl in gls; });
    var editors = accounting && editable.length && !(row.comparative && data.meta.approvedPrior) ?
      '<details class="norm-accounting-controls"><summary>Map or remap an account</summary>' +
      '<label>Account<select id="directMapGl">' + accountOptions(editable) + '</select></label><p id="directMappingState"></p>' +
      '<label>Financial classification<select id="directMapTarget"><option value="">Choose classification</option><option value="~">Keep financial mapping</option>' +
      mappingOptions(accounting.options) + '</select></label><label>Cash-flow classification<select id="directMapCash">' +
      '<option value="~">Keep existing</option><option value="">Clear classification</option>' +
      mappingOptions(accounting.cashOptions) + '</select></label><label>Reason for mapping change<input id="directMapReason" maxlength="500"></label>' +
      '<button type="button" id="directMapSave">Save mapping and recalculate</button><p role="alert" id="directMapError"></p></details>' : '';
    var roundingEdit = accounting && accounting.installed && rounded.canRound ?
      '<details class="norm-accounting-controls"><summary>Presentation rounding adjustment</summary>' +
      '<p>A positive adjustment increases the displayed amount. Underlying accounts and journals retain their original amounts.</p>' +
      '<label>Adjustment (A$000, zero removes)<input id="manualRounding" min="-1" max="1" type="number" step="1" value="' + esc(rounded.manual || 0) + '"></label>' +
      '<button type="button" id="saveRounding">Save adjustment and recalculate</button>' +
      '<button type="button" id="removeRounding">Remove adjustment</button><p role="alert" id="roundingError"></p></details>' : '';
    byId("traceDrawer").innerHTML = '<header class="norm-trace-head"><button type="button" id="closeTrace" aria-label="Close derivation">×</button>' +
      '<span class="norm-kicker">FY' + esc(row.comparative ? data.meta.yearPrior : data.meta.yearCurrent) + (row.note ? ' · Note ' + esc(row.note) : '') +
      '</span><h2>' + esc(row.label) + '</h2><div class="norm-trace-comparison">' +
      tile("Reported (A$000)", displayed(row.reported)) + tile("Reference (A$000)", displayed(rounded.reference)) +
      tile(row.limited?"Estimate from rounded opening ($)":"Underlying amount ($)", aud(row.computed)) + (rounded.effect == null ? "" : tile("Natural rounding ($)", aud(rounded.effect))) +
      (rounded.manual ? tile("Manual rounding (A$000)", number(rounded.manual)) : '') + '</div></header>' +
      '<div class="norm-trace-body">' + (row.bridge || '') + '<section class="norm-trace-section"><h3>Contributing accounts</h3>' +
      table(sources.filter(function (source) { return net[source.gl] !== 0; })) + '</section>' +
      '<details class="norm-accounting-controls"><summary>Zero contributions</summary>' + table(zero) + '</details>' +
      allocationTable(row) + roundingEdit + editors +
      '<details class="norm-accounting-controls"><summary>Technical details</summary><p>Run #' + esc(row.runId) +
      ' · Configuration ' + esc(data.meta.release) + '</p><p>Source fingerprint: ' + esc(row.comparative ? data.meta.priorFileHash : data.meta.fileHash) +
      '<br>Input fingerprint: ' + esc(row.comparative ? data.meta.priorFingerprint : data.meta.fingerprint) + '</p><ul>' + sources.map(function (source) {
        return '<li>' + esc(source.gl) + ' · ' + (source.journal ? 'Journal #' + esc(source.journal) :
          'Company ' + esc(source.company || '–') + ', ledger ' + esc(source.ledger || '–') + ', import #' + esc(source.importId) +
          ', source row ' + esc(source.row)) + ' · mapping #' + esc(source.mappingId || '–') + ' ' + esc(source.mapping) + '</li>';
      }).join('') + '</ul></details></div>';
    byId("traceDrawer").querySelectorAll("[data-allocate]").forEach(function(button){
      button.onclick=function(){
        var reason=prompt("Allocate "+button.dataset.allocate+" to "+row.label+" · enter the reason to confirm");
        if(!reason) return;
        var cash=/^CF_/.test(row.code);
        postAccounting("map",{accountingPrior:button.dataset.prior,accountingGl:button.dataset.allocate,accountingTarget:cash?"~":row.code,accountingCash:cash?row.code:"~",accountingReason:reason});
      };
    });
    function saveRounding(value) {
      if (!/^-?[01]$/.test(value)) { byId("roundingError").textContent = "Enter +1, -1 or 0 to remove."; return; }
      postAccounting("rounding", { accountingPrior: row.comparative ? 1 : 0, accountingLine: row.code, accountingAmount: value });
    }
    if (roundingEdit) {
      byId("saveRounding").onclick = function () { saveRounding(byId("manualRounding").value); };
      byId("removeRounding").onclick = function () { saveRounding("0"); };
    }
    if (editors) {
      byId("directMapReason").closest("details").oninput=function(){byId("directMapError").textContent="";};
      byId("directMapGl").onchange = function () {
        var selected = this.value;
        var current = editable.filter(function (account) { return account.gl === selected; })[0];
        var frozen = gls[selected];
        byId("directMappingState").textContent = current ?
          "Frozen calculation: " + ((frozen && frozen.statementLine) || "Unmapped") +
          " / " + ((frozen && frozen.cash) || "No cash-flow mapping") +
          ". Working mapping: " + (current.line || "Unmapped") + " / " + (current.cash || "No cash-flow mapping") + "." : "";
        byId("directMapTarget").value = /^CF_/.test(row.code) ? "~" : current ? (current.line || "") : "";
        byId("directMapCash").value = "~";
      };
      byId("directMapSave").onclick = function () {
        var gl = byId("directMapGl").value, target = byId("directMapTarget").value, reason = byId("directMapReason").value.trim();
        if (!gl || !target || (target === "~" && byId("directMapCash").value === "~") || reason.length < 5) {
          byId("directMapError").textContent = "Choose an account and classification and enter a change reason."; return;
        }
        postAccounting("map", { accountingPrior: row.comparative ? 1 : 0, accountingGl: gl,
          accountingTarget: target, accountingCash: byId("directMapCash").value, accountingReason: reason });
      };
    }
    showTrace();
  }

  function bindTraceSearch() {
    var input = byId("traceSearch");
    if (!input) { return; }
    input.addEventListener("input", function () {
      var query = input.value.trim().toLowerCase();
      var visible = 0;
      Array.prototype.forEach.call(byId("traceDrawer").querySelectorAll("[data-source-row]"), function (row) {
        var match = !query || String(row.getAttribute("data-search") || "").indexOf(query) >= 0;
        row.hidden = !match;
        if (match) { visible++; }
      });
      byId("traceSearchCount").textContent = visible + " row" + (visible === 1 ? "" : "s");
    });
  }

  function closeTrace() {
    byId("traceDrawer").classList.remove("open");
    byId("traceDrawer").setAttribute("aria-hidden", "true");
    byId("traceScrim").hidden = true;
    if (lastFocus) { lastFocus.focus(); }
  }
  function bindDrawer() {
    byId("traceScrim").addEventListener("click", closeTrace);
    document.addEventListener("keydown", function (event) { if (event.key === "Escape") { closeTrace(); } });
  }

  if(byId("annualReview")){
    window.drawReview=function(){data=window.NORM_DATA;statements=data.statements;if(data.baseline)prepareComparisons();byId("reviewBook").innerHTML=annualBook(false);};
    return;
  }
  initialise();
  var requestedItem=new URLSearchParams(location.search).get("focusItem");
  if(requestedItem&&accounting&&data.publication){
    var key=requestedItem.split("|")[0],all=NORMBook.hierarchy(data),item=all.find(function(x){return x.key===key;});
    if(item){
      if(item.kind==="face")location.hash=item.source.code.toLowerCase();
      else if(item.kind==="note"&&item.source.note)location.hash=noteId(item.source.note);
      else{
        byId("structure").open=true;
        var detail=byId("structure").querySelector('[data-index="'+all.indexOf(item)+'"]');
        if(detail){detail.open=true;setTimeout(function(){detail.scrollIntoView({block:"center"});},100);}
      }
    }
  }
  if(accounting){
    if(new URLSearchParams(location.search).has("assurance"))jumpTo(byId("assurance0"));
    var restore=JSON.parse(sessionStorage.getItem("normRestore")||"null");
    sessionStorage.removeItem("normRestore");
    if(restore && restore.release===data.meta.release && !data.preview) window.addEventListener("load",function(){
      if(restore.action==="layout")return;
      if(restore.action==="acknowledge"){
        var check=data.validations.find(function(v){return v.decision && v.decision.Key===restore.fields.decisionKey;});
        if(check){
          var card=byId(decisionId(check));
          if(!check.decision.Accepted){
            card.querySelector("textarea").value=restore.fields.reason;
            card.querySelector("[role=alert]").textContent=byId("accountingMessage")?byId("accountingMessage").textContent:"Refresh the draft.";
          }
          jumpTo(card);
        }
        return;
      }
      if(restore.hash!==location.hash)return;
      if(restore.run!==data.meta.runId && /^(map|equityMap)$/.test(restore.action) && byId("mappingSearch") && restore.fields.accountingGl){
        byId("configuredMappings").open=true;
        byId("mappingSearch").value=restore.fields.accountingGl;
        byId("mappingSearch").oninput();
        byId("mappingCount").textContent+=" · Mapping saved and recalculated.";
      }
      if(restore.action==="reference" && rejected && byId("refYear") && !/saved/i.test(byId("accountingMessage").textContent)){
        byId("refYear").value=rejected.referenceYear;
        byId("refVersion").value=rejected.version;
        byId("refSource").value=rejected.reason;
        byId("refLines").value=rejected.figures;
        byId("refYear").closest("details").open=true;
      }
      if(restore.run!==data.meta.runId && /^(map|equityMap|rounding|opening|adoptEquity)$/.test(restore.action)){
        byId("runReadiness").insertAdjacentHTML("afterend",'<p role="status">Change saved and statements recalculated.</p>');
      }
      window.scrollTo(0,restore.y);
      document.querySelectorAll("[data-line-code]").forEach(function(r){if(r.dataset.lineCode===restore.code) r.style.outline="2px solid #408466";});
    });
  }
}());
