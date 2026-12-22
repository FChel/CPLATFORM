(function(){
 "use strict";
 const versions=document.getElementById("packVersion"),book=document.getElementById("reviewBook");
 if(!versions||!book)return;
 const actions=document.getElementById("packActions"),target=actions?.querySelector("[name=target]");
 function draw(){
  const prior=versions.selectedIndex!==0;
  if(actions)actions.hidden=prior;
  window.NORM_DATA=JSON.parse(document.getElementById("submission"+versions.value).textContent);
  window.drawReview();
  book.querySelectorAll("section[data-key]").forEach(section=>{
   const heading=section.querySelector(":scope > h1,:scope > h2,:scope > h3")?.textContent||section.dataset.key;
   let count={};
   section.querySelectorAll("h1,h2,h3,h4,tr,p,li,.norm-narrative-block").forEach(el=>{
    const block=el.closest("[data-block]");
    const line=el.cells?el.cells[0]?.textContent:"";
    const identity=[section.dataset.key,block?.dataset.block||"",el.tagName,line||""].join("|");
    count[identity]=(count[identity]||0)+1;
    el.dataset.item=identity+"|"+count[identity];
    if(!target||prior)return;
    el.tabIndex=0;el.title="Raise a finding";
    function choose(event){
     event.stopPropagation();
     target.value=el.dataset.item;
     actions.querySelector("[name=reference]").value=(heading+" · "+el.textContent.trim()).slice(0,490);
     actions.scrollIntoView({block:"center"});target.form.querySelector("textarea").focus();
    }
    el.onclick=choose;el.onkeydown=e=>{if(e.key==="Enter")choose(e);};
   });
  });
 }
 if(target)target.form.onsubmit=e=>{if(!target.value){e.preventDefault();alert("Select the relevant financial line or text first.");}};
 document.querySelectorAll("[data-jump]").forEach(b=>b.onclick=()=>{
  const key=b.dataset.jump;
  const el=Array.from(book.querySelectorAll("[data-item]")).find(x=>x.dataset.item===key)||
    Array.from(book.querySelectorAll("section[data-key]")).find(x=>x.dataset.key===key.split("|")[0]);
  if(!el){alert("This item is absent from this version. Choose the original submission.");return;}
  el.scrollIntoView({block:"center"});el.focus({preventScroll:true});el.style.outline="2px solid #12677b";
 });
 versions.onchange=draw;
 window.NORM_DATA=JSON.parse(document.getElementById("submission"+versions.value).textContent);
 const script=document.createElement("script");script.src="../js/norm.js?v=AR09b";script.onload=draw;document.body.appendChild(script);
})();
