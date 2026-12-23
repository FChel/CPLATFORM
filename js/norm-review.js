(function(){
 "use strict";
 const get=id=>document.getElementById(id);
 if(!get("annualReview"))return;
 const cache=new Map(),requests=new Map();
 let mode,origin,active,waiting=false,loading=0;
 function message(text){
   const line=get("feedback");line.textContent=text;
   if(get("packActions")?.open)get("packActions").querySelector('[role=status]').textContent=text;
 }
 function setMode(next){
   const root=get("annualReview"),versions=get("packVersion");
   mode=next;root.classList.toggle("reviewing",mode==="review");
   root.querySelectorAll("button[data-mode]").forEach(b=>b.setAttribute("aria-pressed",b.dataset.mode===mode));
   const old=versions&&versions.selectedIndex>0;
   root.classList.toggle("historical",!!old);
   get("context").textContent=mode==="prepare"?"Preparing · working draft"+(versions?" · latest submission #"+versions.options[0].value:""):
     "Reviewing · submission #"+versions.value+(old?" · read-only · choose latest to review":" · latest");
   const url=new URL(location.href);
   if(next==="review")url.searchParams.set("activity","review");else url.searchParams.delete("activity");
   history.replaceState(null,"",url);
   if(versions&&mode==="review"&&active!==versions.value)draw();
 }
 function highlight(el){
    document.querySelectorAll(".markedItem").forEach(x=>x.classList.remove("markedItem"));
    el.classList.add("markedItem");
 }
 function canRaise(){return get("packActions")&&get("packVersion").selectedIndex===0&&active===get("packVersion").value}
 function choose(el){
   if(waiting)return;
   if(!canRaise()){
     highlight(el);
     message(get("packVersion").selectedIndex?"Read-only copy. Choose the latest version.":get("annualReview").dataset.stage==="draft"?"Working draft has changed. Choose Prepare statements and resubmit before raising findings.":"Read-only. Check the pack status and your reviewer access.");
     return;
   }
   highlight(el);
   const dialog=get("packActions");
   dialog.querySelector("[name=target]").value=el.dataset.item;
   dialog.querySelector("[name=reference]").value=el.dataset.caption;
   dialog.querySelector("[role=status]").textContent="";
   dialog.showModal();dialog.querySelector("textarea").focus();
 }
 function bindItems(){
   const book=get("reviewBook");
   book.querySelectorAll("section[data-key]").forEach(section=>{
     const heading=section.querySelector(":scope > h1,:scope > h2,:scope > h3")?.textContent||NORMBook.heading(NORMBook.hierarchy(window.NORM_DATA).find(x=>x.key===section.dataset.key));
     const count={};
     section.querySelectorAll("h1,h2,h3,h4,tr,p,li,.norm-narrative-block").forEach(el=>{
       const block=el.closest("[data-block]"),line=el.cells?el.cells[0]?.textContent:"";
       const identity=[section.dataset.key,block?.dataset.block||"",el.tagName,line||""].join("|");
       count[identity]=(count[identity]||0)+1;
       el.dataset.item=identity+"|"+count[identity];
       const snippet=(el.cells?line:el.textContent).trim().replace(/\s+/g," ");
       el.dataset.caption=(heading+(snippet&&snippet!==heading?" · "+snippet:"")).slice(0,490);
     });
   });
   for(const b of document.querySelectorAll("[data-jump]")){
     const el=find(b.dataset.jump);
     if(el)b.closest(".issue").querySelector("[data-location]").textContent=el.dataset.caption;
   }
   book.classList.toggle("selectable",!!canRaise());
   book.querySelectorAll("[data-item]").forEach(el=>{el.tabIndex=canRaise()?0:-1;el.title=canRaise()?"Raise finding":""});
   book.onclick=e=>{const item=e.target.closest("[data-item]");if(item)choose(item)};
   book.onkeydown=e=>{if(e.key==="Enter"&&e.target.dataset.item)choose(e.target)};
 }
 function find(key){return Array.from(get("reviewBook").querySelectorAll("[data-item]")).find(x=>x.dataset.item===key)}
 async function draw(){
   const id=get("packVersion").value,num=++loading;
   const status=get("bookStatus");
   active=null;get("reviewBook").replaceChildren();
   status.textContent="Loading submitted statements #"+id+"…";
   try{
     if(!cache.has(id)){
       const url=new URL(location.href);url.searchParams.set("book",id);
       if(!requests.has(id))requests.set(id,fetch(url).then(r=>{if(!r.ok)throw Error();return r.json()}).finally(()=>requests.delete(id)));
       cache.set(id,await requests.get(id));
     }
     if(num!==loading)return;
     window.NORM_DATA=structuredClone(cache.get(id));
     window.drawReview();active=id;bindItems();
     status.textContent=canRaise()?"Select any row, heading or paragraph to raise a finding.":"Read-only submission. See Actions for the next step.";
   }catch(e){if(num===loading){active=null;status.textContent="Unable to open submission #"+id+". Refresh to retry or sign in again.";console.error(e)}}
 }
 function jump(el){el.scrollIntoView({block:"center"});el.focus({preventScroll:true})}
 function init(next){
   const root=get("annualReview"),versions=get("packVersion");
   const back=get("backFinding");
   if(versions)versions.onchange=()=>setMode("review");
   if(get("dismiss"))get("dismiss").onclick=()=>get("packActions").close();
   root.querySelectorAll("button[data-mode]").forEach(b=>b.onclick=()=>{
      setMode(b.dataset.mode);
      get(mode==="review"?"submitted":"nextStep").scrollIntoView();
   });
   const read=root.querySelector("[data-read]");if(read)read.onclick=()=>setMode("review");
   if(back){back.hidden=!origin;back.onclick=()=>{setMode(origin.mode);const el=get(origin.id);el.open=true;jump(el)}}
   root.querySelectorAll("[data-jump]").forEach(b=>b.onclick=async()=>{
     origin={mode,id:b.closest(".issue").id};back.hidden=false;
     if(active!==versions.value){await draw();if(!active)return}
     setMode("review");
     const el=find(b.dataset.jump);
     if(!el){message("Item missing from this submission. Choose the original version.");return}
     highlight(el);jump(el);
   });
   root.querySelectorAll("form").forEach(form=>{
     if(!["Approve","Rollover"].includes(form.elements.namedItem("action").value))form.onsubmit=save;
   });
   setMode(next||root.dataset.mode);
   if(versions&&active===versions.value){
      bindItems();
      get("bookStatus").textContent=canRaise()?"Select a heading, row or paragraph to raise a finding.":"Read-only submission.";
   }
 }
 async function save(e){
   e.preventDefault();if(waiting)return;
   const form=e.currentTarget,body=new FormData(form),action=body.get("action"),y=scrollY;
   const beforeY=action==="Raise"?find(body.get("target"))?.getBoundingClientRect().top:0;
   const drafts=[];
   for(const other of get("annualReview").querySelectorAll("form")){
     if(other===form)continue;
     const text=other.querySelector("textarea");
     if(text?.value)drafts.push([other.elements.namedItem("action").value,other.elements.namedItem("finding").value,text.value]);
   }
   waiting=true;message(action==="Submit"?"Checking and submitting the current draft…":"Saving your review decision…");
   form.querySelector("button").disabled=true;
   try{
     const r=await fetch(form.getAttribute("action"),{method:"POST",body,headers:{"X-Norm-Panel":"1"}});
     const doc=new DOMParser().parseFromString(await r.text(),"text/html");
     const root=doc.getElementById("annualReview"),notice=doc.querySelector('[role=status]')?.textContent;
     if(!r.ok||!root||notice!=="Decision recorded.")throw Error(notice||"Refresh and check the latest version before retrying.");
     const book=get("reviewBook");
     if(book&&active&&root.querySelector("#packVersion")?.value===active)root.querySelector("#reviewBook").replaceWith(book);
     else active=null;
     get("packActions")?.close();get("annualReview").replaceWith(root);
     init(action==="Submit"?"review":mode);
     for(const [a,id,text] of drafts){
       const other=Array.from(root.querySelectorAll("form")).find(f=>f.elements.namedItem("action").value===a&&f.elements.namedItem("finding").value===id);
       if(other)other.querySelector("textarea").value=text;
     }
     message(({Raise:"Finding saved. Continue reviewing.",Respond:"Response saved. Resubmit for review.",Close:"Finding resolved.",Submit:"Submitted for review.",Accept:"Review accepted."})[action]||"Decision saved.");
     if(action==="Raise"){const el=find(body.get("target"));if(el)scrollBy(0,el.getBoundingClientRect().top-beforeY);else scrollTo(0,y)}
     else if(+body.get("finding"))get("finding-"+body.get("finding"))?.scrollIntoView();
     else get("nextStep").scrollIntoView();
   }catch(err){message("Check the decision before retrying. "+err.message);form.querySelector("button").disabled=false}
   finally{waiting=false}
 }
 init(get("packVersion")&&new URLSearchParams(location.search).get("activity")==="review"?"review":null);
 if(mode==="prepare"&&get("packVersion"))draw();
})();