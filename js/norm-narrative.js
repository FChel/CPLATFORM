window.normNarrativeEditor=function(focusKey){
  "use strict";

  function byId(id) { return document.getElementById(id); }
  var data = JSON.parse(byId("narrativeEditorData").textContent);
  var editor = byId("blockEditor"), destination = byId("blockDestination"), notice = byId("narrativeNotice");
  var type = byId("blockType"), placement = byId("blockPlacement"), sequence = byId("blockSequence"), status = byId("blockStatus");
  // Rebuild only supported markup. Never attach pasted Office markup to the page.
  function clean(html){
    var template=document.createElement("template");template.innerHTML=html;
    function walk(node){
      if(node.nodeType===3)return node.data.replace(/&/g,"&amp;").replace(/</g,"&lt;").replace(/>/g,"&gt;");
      if(node.nodeType!==1)return "";
      if(node.localName==="span"&&/^\[\[NORM\|[a-zA-Z0-9_.!~*%()-]+\|[a-z]+\|[01]\|[0-3]\]\]$/.test(node.dataset.reference||""))return node.dataset.reference;
      var tag=node.localName;
      if(/^(script|style|iframe|svg|math|object|template|embed|head|xml)$/.test(tag))return "";
      if(tag==="br")return "<br>";
      var text=Array.from(node.childNodes,walk).join("");
      if(/^h[1-6]$/.test(tag)||/^MsoHeading/.test(node.className))tag="h3";
      if(tag==="div")tag=node.querySelector("p,div,h3")?"":"p";
      if(tag==="b")tag="strong";
      if(tag==="i")tag="em";
      var style=node.style;
      if(tag!=="strong"&&/bold|[6-9]00/.test(style.fontWeight))text="<strong>"+text+"</strong>";
      if(tag!=="em"&&style.fontStyle==="italic")text="<em>"+text+"</em>";
      if(tag!=="u"&&style.textDecoration.includes("underline"))text="<u>"+text+"</u>";
      return /^(p|strong|em|u|h3|h4|ul|ol|li|sup|sub)$/.test(tag)?"<"+tag+">"+text+"</"+tag+">":text;
    }
    return Array.from(template.content.childNodes,walk).join("");
  }
  var current = null, dirty = false, selection = null;
  var names = { Disclosure: "Narrative disclosure", AccountingPolicy: "Accounting policy",
    EntityOverview: "Entity overview", SectionIntroduction: "Section introduction" };

  function option(select, value, text) {
    var item = document.createElement("option");
    item.value = value;
    item.textContent = text;
    select.appendChild(item);
  }
  (data.destinations || []).forEach(function (item) { option(destination, item.value, item.label); });


  if(focusKey&&!Array.from(destination.options).some(function(o){return o.value===focusKey;})){
    throw Error("This destination is unavailable.");
  }
  function relevant(b){return !focusKey||b.Kind+"|"+b.Key===focusKey;}
  var refs=focusKey&&window.NORM_DATA&&window.NORM_DATA.publication?NORMBook.references(window.NORM_DATA):null;
  function decorate(html){
    if(!refs)return html;
    return NORMBook.resolve(html,refs,function(value,raw){
      var span=document.createElement("span");span.dataset.reference=raw;
      span.contentEditable="false";span.className="insertedReference";
      span.textContent=value||"Missing reference — replace";return span.outerHTML;
    });
  }
  function referenceControls(){
    var tools=document.createElement("div");
    tools.className="insertReference";
    tools.innerHTML='<label>Reference source <select></select></label><label>Display <select></select></label><label>Period <select><option value="0">Current</option><option value="1">Comparative</option></select></label><label>Decimals <select><option>0</option><option>1</option><option>2</option><option>3</option></select></label><button type="button">Insert reference</button>';
    editor.before(tools);
    var inputs=tools.querySelectorAll("select");
    refs.forEach(function(r,i){option(inputs[0],i,(r.type==="amount"?"Amount · ":r.type==="date"?"Reporting period · ":"Heading · ")+r.label);});
    inputs[0].onchange=function(){
      var ref=refs[inputs[0].value],money=ref.type==="amount";inputs[1].innerHTML="";
      var formats=money?{dollars:"Dollars",thousands:"Thousands",millions:"Millions",reported:"As displayed in thousands"}:
        ref.type==="date"?(ref.key==="date:year"?{year:"Year",range:"Financial year range"}:{long:"Day month year",short:"DD/MM/YYYY",month:"Month and year"}):
        ref.item.number?{title:"Heading",number:"Note number",both:"Number and heading"}:{title:"Heading"};
      Object.keys(formats).forEach(function(k){option(inputs[1],k,formats[k]);});
      inputs[2].disabled=ref.type==="heading";inputs[3].disabled=!money;
      inputs[3].value="0";
      inputs[1].onchange=function(){inputs[3].disabled=!money||inputs[1].value==="reported";if(inputs[3].disabled)inputs[3].value="0";};
    };
    inputs[0].onchange();
    tools.querySelector("button").onclick=function(){
      var key=NORMBook.token(refs[inputs[0].value].key,inputs[1].value,inputs[2].value,inputs[3].value);
      if(!NORMBook.resolve(key,refs,function(v){return v||"";})){notice.textContent="This source lacks the requested amount or precision. For rounded sources choose As displayed in thousands.";notice.scrollIntoView();return;}
      var range=selection;
      editor.focus();
      if(!range||!editor.contains(range.startContainer)){range=document.createRange();range.selectNodeContents(editor);range.collapse(false);}
      range.deleteContents();var fragment=range.createContextualFragment(decorate(key)),last=fragment.lastChild;
      range.insertNode(fragment);range.setStartAfter(last);range.collapse(true);
      var active=window.getSelection();active.removeAllRanges();active.addRange(range);selection=range.cloneRange();dirty=true;
    };
  }
  if(refs&&data.editable)referenceControls();
  else if(data.referenceRun&&data.editable&&!focusKey){
    var load=document.createElement("button");load.type="button";load.textContent="Insert reference";editor.before(load);
    load.onclick=async function(){
      load.disabled=true;
      try{
        var response=await fetch("NORM_Statements.aspx?reconcile=soci&run="+encodeURIComponent(data.referenceRun));
        var doc=new DOMParser().parseFromString(await response.text(),"text/html");
        var script=Array.from(doc.scripts).find(function(s){return s.textContent.includes("window.NORM_DATA =");});
        var values=JSON.parse(script.textContent.replace(/^.*?window\.NORM_DATA\s*=\s*/,"").replace(/;\s*$/,""));
        if(!values.amounts||!values.publication)throw Error();
        refs=NORMBook.references(values);load.remove();referenceControls();
        if(!dirty)editor.innerHTML=decorate(editor.innerHTML);
      }catch(err){load.disabled=false;notice.textContent="Open a current annual calculation to insert a reference.";}
    };
  }
  function open(block) {
    current = block || null;
    selection = null;
    var value = block || {};
    byId("blockId").value = value.Id || "0";
    byId("blockEditToken").value = value.EditToken || "";
    destination.value = value.Kind ? value.Kind + "|" + value.Key : (focusKey||destination.options[0].value);
    type.value = value.Type || "Disclosure";
    placement.value = value.Placement || "Before";
    var next=1;
    if(!block&&focusKey){
      placement.value="After";
      var occupied=data.blocks.filter(relevant).filter(function(b){return b.Placement==="After";}).map(function(b){return b.Sequence;});
      while(occupied.includes(next)&&next<999)next++;
    }
    sequence.value = value.Sequence || next;
    status.value = value.Status || "Draft";
    // The server rebuilds each fragment from the permitted tags and strips every attribute.
    editor.innerHTML = decorate(value.Html || "");
    byId("blockReview").textContent = value.RolledForward ? "Carried forward · annual review required" : "Awaiting review";
    dirty = false;
  }

  function confirmDiscard() {
    return !dirty || window.confirm("Discard unsaved changes to this block?");
  }

  (data.blocks || []).forEach(function (block) {
    if(!relevant(block))return;
    var item = document.createElement("li");
    var button = document.createElement("button");
    var label = (data.destinations || []).filter(function (target) { return target.value === block.Kind + "|" + block.Key; })[0];
    button.type = "button";
    button.textContent = (label ? label.label : block.Kind + " " + block.Key) + " · " +
      (names[block.Type] || block.Type) + " · " + block.Placement.toLowerCase() + " " + block.Sequence +
      " · " + (block.RolledForward ? "Annual review" : block.Status);
    button.addEventListener("click", function () {
      if (confirmDiscard()) open(block);
    });
    item.appendChild(button);
    byId("narrativeList").appendChild(item);
  });
  open(data.pending || (data.blocks || []).filter(relevant)[0]);
  if(data.pending)dirty=true;
  [destination, type, placement, sequence, status].forEach(function (field) {
    field.disabled = !data.editable;
    field.addEventListener("change", function () { dirty = true; });
  });
  if (!data.editable) return;
  editor.addEventListener("input", function () { dirty = true; });
  editor.addEventListener("paste", function (event) {
    event.preventDefault();
    var text=event.clipboardData.getData("text/plain").replace(/\r\n?/g,"\n");
    if(text)document.execCommand("insertText",false,text);
    dirty=true;
  });
  editor.addEventListener("drop", function (event) { event.preventDefault(); });
  document.addEventListener("selectionchange", function track() {
    if(!editor.isConnected){document.removeEventListener("selectionchange",track);return;}
    var active = window.getSelection();
    if (active.rangeCount && editor.contains(active.anchorNode) && editor.contains(active.focusNode))
      selection = active.getRangeAt(0).cloneRange();
  });
  Array.prototype.forEach.call(document.querySelectorAll("[data-format]"), function (button) {
    button.addEventListener("mousedown", function (event) { event.preventDefault(); });
    button.addEventListener("click", function () {
      editor.focus();
      if (selection) {
        var active = window.getSelection();
        active.removeAllRanges();
        active.addRange(selection);
      }
      document.execCommand("styleWithCSS", false, false);
      if (document.execCommand(button.dataset.format, false, button.dataset.value || null)) dirty = true;
    });
  });
  byId("newNarrative").addEventListener("click", function () {
    if (confirmDiscard()) { open(null); editor.focus(); }
  });
  byId("cancelNarrative").addEventListener("click", function () {
    var original = (data.blocks || []).filter(function (block) { return current && block.Id === current.Id; })[0];
    open(original);
    notice.textContent = "Unsaved changes discarded.";
  });

  window.normSubmitNarrative = function () {
    if (!destination.value || !sequence.checkValidity() || !editor.textContent.trim()) {
      notice.textContent = "Select a destination, enter a sequence from 1 to 999, and enter narrative text.";notice.scrollIntoView();
      return false;
    }
    var html=clean(editor.innerHTML);
    if(html.length>20000){notice.textContent="This block exceeds 20,000 characters including formatting. Split it into smaller blocks.";notice.scrollIntoView();return false;}
    byId("blockUtf8").value=btoa(String.fromCharCode.apply(null,new TextEncoder().encode(html)));
    byId("blockHtml").value="";
    if(!focusKey)dirty=false;
    return true;
  };
  function protect(e){
    if(!editor.isConnected){window.removeEventListener("beforeunload",protect);return;}
    if(dirty){e.preventDefault();e.returnValue="";}
  }
  window.addEventListener("beforeunload",protect);
  window.normConfirmRollover = confirmDiscard;
  if(focusKey)return {changed:function(){return dirty;},clean:clean};
  var prior = data.previous || [];
  if (prior.length && byId("narrativeRollover")) {
    prior.forEach(function (item) { option(byId("narrativeSource"), item.id, item.label); });
    byId("narrativeRollover").hidden = false;
  }
};
if(document.getElementById("narrativeEditorData"))window.normNarrativeEditor(null);
