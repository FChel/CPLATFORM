const assert=require('node:assert/strict'),book=require('../../../js/norm-publication.js');
const rows={gross:[440,142,2349],wip:[0,0,347],accumulated:[0,-3,-1067],purchases:[0,0,264],construction:[0,0,89],disposal:[0,0,-23],charge:[0,-35,-377],loss:[0,0,-35],closegross:[440,142,2590],closewip:[0,0,401],closeaccumulated:[0,-38,-1444],face:[440,104,1547]};
for(const k of 'depreciationSplit impairmentSplit acquisition transfers revaluation restructure other noncash timing'.split(' '))rows[k]=[0,0,0];
let v=book.movement(rows,353,false);
assert.equal(book.sum(v.opening),2208);assert.equal(book.sum(v.closing),2091);
assert.deepEqual(v.gap,[0,0,0]);assert.equal(v.cashGap[3],0);
assert.equal(book.movement(rows,352,false).cashGap[3],1);
assert.equal(book.movement({...rows,purchases:[0,0,null]},353,false).cashGap[3],null);
assert.equal(book.movement(rows,null,true).movement,undefined);
console.log("Live register checks passed");

assert.deepEqual([12345,-12345,0,null].map(x=>book.amount(x)),["12,345","(12,345)","–","Missing"]);
assert(book.zero([0,0],false));for(const x of [null,1,0.01])assert(!book.zero([0,x],false));assert(!book.zero([0,0],true));
let sample={statements:[{layout:"notes",disclosures:[{code:"NI_IS_REV_INT",note:"4.1",required:true},{code:"NI_BS_ASS_NFA_LND",note:"2.2A",required:true}]}]};
assert.equal(book.publishedNote("2.2A-assets",book.notes(sample)),"2.2A");
for(let n of ["Finance","Interest","absent"])assert.equal(book.publishedNote(n,book.notes(sample)),"");

sample.publication={layout:{items:[{kind:"note",key:"NI_BS_ASS_NFA_LND",number:"7.1",title:"Sites",parent:"sub:2.2",order:1,contents:true}]}};
sample.scope=[];
let structure=book.hierarchy(sample);
assert.equal(book.publishedNote("2.2A-assets",structure),"7.1");
assert(book.ordered(structure).some(x=>x.depth===2&&x.item.title==="Sites"));
assert(!book.ordered(structure).some(x=>x.item.key==="NI_IS_REV_INT"));
assert(!JSON.stringify(book.settings(structure)).includes('"source"'));

const links=[{key:"land",values:[440,440]},{key:"building",values:[104,139]}];
const extra={rows:[{kind:"group"},{kind:"linked",links:["land","building"]},{kind:"subtotal"},{kind:"manual",current:1547,prior:1629},{kind:"total"}]};
let calculated=()=>book.supplement(extra,links).map(x=>x.pair);
assert.deepEqual(calculated()[2],[544,579]);assert.deepEqual(calculated()[4],[2091,2208]);
links[0].values[0]=500;assert.equal(calculated()[4][0],2151);
links.pop();assert.deepEqual(calculated()[4],[null,null]);

const refs=[{key:"asset:closing:3",type:"amount",values:[2091,2208]},{key:"heading:L",type:"heading",item:{number:"2.2A",title:"Property"}}];
const resolve=x=>book.resolve(x,refs,v=>v||"unavailable");
let cf=book.token(refs[0].key,"dollars",0,0),pf=book.token(refs[0].key,"millions",1,3),hf=book.token("heading:L","both",0,0);
assert.equal(resolve(cf+" and "+pf+" "+hf),"$2,091,000 and $2.208 2.2A Property");
refs[0].values=[1000,2091];refs[1].item.number="4.2";assert.equal(resolve(cf+" "+pf+" "+hf),"$1,000,000 $2.091 4.2 Property");
refs.pop();assert.equal(resolve(hf),"unavailable");

// Run the production document builder without a browser or a database.
const source=require("node:fs").readFileSync("js/norm.js","utf8");
function part(start,end){
  const i=source.indexOf("  function "+start+"("),k=source.indexOf("  function "+end+"(",i);
  assert(i>=0&&k>i);return source.slice(i,k);
}
const statements=[{layout:"standard",title:"Statement of Financial Position",code:"SOFP",rows:[
  {code:"land",label:"Land",note:"2.2A-assets",reported:440,prior:440},
  {code:"interest",label:"Interest",note:"Interest",reported:0,prior:0}
]},{layout:"notes",disclosures:[
  {code:"NI_BS_ASS_NFA_LND",title:"Land",note:"2.2A",face:"land",required:true,amount:440,priorAmount:440},
  {code:"NI_IS_REV_INT",title:"Interest",note:"Interest",required:true},
  {code:"NI_IS_EXP_SUP",title:"Suppliers",note:"1.1B",required:true,amount:100,priorAmount:90}
]}];
const data={statements,scope:[],meta:{yearCurrent:2025,yearPrior:2024,entity:"Example"},
 assets:[{year:2025,rows,payments:353},{year:2024,adopted:true}],
 publication:{layout:{items:[{key:"extra:test",kind:"extra",title:"Fair value",number:"4.2",include:true,contents:true,parent:"section:4",order:1,
 rows:[{label:"Sites",kind:"linked",classification:"Level 2",priorClass:"Level 3",links:["face:SOFP:land"]}]}]}},
 amounts:{"face:SOFP:land":[440,440]},narrativeBlocks:[{Kind:"Note",Key:"NI_IS_EXP_SUP",Type:"AccountingPolicy",RolledForward:true,Placement:"After",Html:"<p>See "+book.token("heading:NI_BS_ASS_NFA_LND","both",0,0)+"</p>"}]};
const build=part("esc","assetRegister")+part("editText","supplementTable")+part("noteLines","noteRow")+part("supplementTable","tableEditor")+part("financialTable","buildPrintBook")+"annualBook()";
data.zeroDetails=["zero","required"];
data.publication.layout.items.push({key:"NI_IS_EXP_SUP",kind:"note",number:"1.1B",include:true,title:"Suppliers",suppress:true,optionalDetails:["zero"]});
statements[1].disclosures[2].lines=["zero","required","rounded"].map(key=>({key,label:key+" supplier line",amount:0,reported:0,prior:0,type:"detail"}));
for(const viewMode of ["preparation","publication"]){
 const html=require("node:vm").runInNewContext(build,{data,statements,viewMode,NORMBook:book});
 for(const phrase of ["required supplier line","rounded supplier line","<td class=\"norm-note\">2.2A</td>","<p>See 2.2A Land</p>","Level 3","2,091","4.2 Fair value"])assert(html.includes(phrase),phrase);
 for(const phrase of ["zero supplier line","-assets","annual review required","Cash purchase reconciliation","year ended 30 June 2024","[[NORM","Missing","undefined"])assert(!html.includes(phrase),phrase);
 for(const [,target] of html.matchAll(/href="#(part\d+)"/g))assert(html.includes('id="'+target+'"'));
}
console.log("Annual preview, references, adoption and contents passed");

const inventory="note:NI_IS_EXP_SUP:SUP_GAS_GDS_INC";
const money=[{type:"amount",key:inventory,values:[388,608],raw:[388.486,608.054]}];
function readToken(src,key,fmt,period,digits){return book.resolve(book.token(key,fmt,period,digits),src,x=>x||"missing")}
for(let [format,places,a,b] of [["dollars",0,"$388,486","$608,054"],["thousands",0,"$388","$608"],["thousands",3,"$388.486","$608.054"],["millions",3,"$0.388","$0.608"]]){
 assert.equal(readToken(money,inventory,format,0,places),a);
 assert.equal(readToken(money,inventory,format,1,places),b);
}
money[0].raw=[-388.486,null];
assert.equal(readToken(money,inventory,"dollars",0,0),"($388,486)");
assert.equal(readToken(money,inventory,"dollars",1,0),"$608,000 (rounded to thousands)");
assert.equal(readToken(money,inventory,"reported",1,0),"$608");
for(let year of [2025,2026]){
 let choices=book.references({...data,meta:{yearCurrent:year}});
 for(let i of [0,1]){
 let y=year-i;
 assert.equal(readToken(choices,"date:year","year",i,0),String(y));
 assert.equal(readToken(choices,"date:year","range",i,0),(y-1)+"–"+String(y).slice(-2));
 assert.equal(readToken(choices,"date:open","long",i,0),"1 July "+(y-1));
 assert.equal(readToken(choices,"date:close","short",i,0),"30/06/"+y);
 assert.equal(readToken(choices,"date:close","month",i,0),"June "+y);
 }
}
data.publication.layout.items.push({kind:"note",key:"NI_BS_ASS_NFA_LND",title:"Land",include:false,replacement:"assets"});
data.publication.layout.items[0].hideHeading=true;
data.narrativeBlocks.push({Kind:"Note",Key:"NI_BS_ASS_NFA_LND",Placement:"Before",Html:"<p>Retained wording</p>"});
const pub=require("node:vm").runInNewContext(build,{data,statements,viewMode:"preparation",NORMBook:book});
assert(pub.includes("Retained wording"));assert(!pub.includes("4.2 Fair value"));assert(pub.includes("Level 3"));
assert(pub.includes("Accounting policy"));assert(pub.includes('class="norm-note">2.2A</td>'));
console.log("Reporting dates, underlying amounts and replacement checks passed");

{
 const group={kind:"group"},subtotal={kind:"subtotal"},total={kind:"total"},linked={kind:"linked",links:["key"]};
 const manual={kind:"manual",current:-2,prior:0};
 const rows=[group,linked,subtotal,group,manual,total,linked,subtotal,total];
 const calc=(v)=>book.supplement({rows},[{key:"key",values:v}]).map(x=>x.pair);
 assert.deepEqual(calc([9,4]).slice(5),[[7,4],[9,4],[9,4],[9,4]]);
 assert.deepEqual(calc([3,null])[8],[3,null]);
 rows.splice(6,0,...rows.splice(4,1));
 assert.deepEqual(calc([3,2]).at(-1),[1,2]);
 const a={Kind:"Note",Key:"NI_BS_ASS_NFA_LND",Placement:"Before",Sequence:3};
 const blocks=[{...a,Placement:"After"},a,{...a,Sequence:1},{...a,Key:"unpublished"}];
 const sorted=book.blockOrder(data,blocks);
 assert.deepEqual(sorted.map(x=>x.block),[blocks[2],a,blocks[0],blocks[3]]);
 assert(sorted[0].label.includes("2.2A")&&sorted[3].label.includes("Unpublished"));
 console.log("Independent totals, mixed amounts, missing periods, reorder and replacement ordering passed");
}

{
 const source={code:"NI_IS_EXP_LAS",title:"Loss on disposal of assets",note:"1.1E",face:"loss",required:true};
 const copy=JSON.parse(JSON.stringify(data));
 copy.statements[1].disclosures.push(source);
 const hidden={kind:"note",key:source.code,include:false,replacement:"",contents:true};
 copy.publication.layout.items.push(hidden);
 copy.narrativeBlocks.push({Kind:"Note",Key:source.code,Placement:"After",Sequence:2,Html:"<p>Retained disposal policy</p>"});
 function render(){return require("node:vm").runInNewContext(build,{data:copy,statements:copy.statements,viewMode:"preparation",NORMBook:book});}
 assert(!render().includes("Retained disposal policy"));
 assert(!render().includes("1.1E Loss"));
 assert.equal(book.publishedNote(source.note,book.hierarchy(copy),source.face),"");
 assert(book.blockOrder(copy,copy.narrativeBlocks).at(-1).label.includes("Unpublished"));
 hidden.replacement="extra:test";
 assert(render().includes("Retained disposal policy"));
 assert.equal(book.publishedNote(source.note,book.hierarchy(copy),source.face),"4.2");
 hidden.replacement="";hidden.include=true;
 assert(render().includes("Retained disposal policy"));
 assert.equal(book.publishedNote(source.note,book.hierarchy(copy),source.face),"1.1E");
 console.log("Optional replacement, retained text, contents, face note and reinstatement passed");
}

// AR09. The independent heading remains even when all its tables are hidden.
{
 const copy=JSON.parse(JSON.stringify(data));
 const items=copy.publication.layout.items;
 const heading={kind:"sub",key:"sub:test",parent:"section:3",title:"Related parties",number:"3.3",order:400,include:true,contents:true};
 items.push(heading);
 copy.narrativeBlocks.push({Kind:"Section",Key:"sub:test",Placement:"After",Html:"<p>Standalone disclosure.</p>"});
 copy.assets[1]=Object.assign({},copy.assets[0],{year:2024});
 const ppe={kind:"asset",key:"assets",title:"Asset movement",include:true,comparativeMovements:false};
 items.push(ppe);
 function render(){return require("node:vm").runInNewContext(build,{data:copy,statements:copy.statements,viewMode:"preparation",NORMBook:book});}
 assert(render().includes("Standalone disclosure."));
 assert.equal((render().match(/3.3 Related parties/g)||[]).length,2);
 assert.equal((render().match(/class="ppe"/g)||[]).length,1);
 ppe.comparativeMovements=true;
 assert.equal((render().match(/class="ppe"/g)||[]).length,2);
 assert(book.ordered(book.hierarchy(copy),true).some(x=>!x.item.include&&x.depth>0));
 assert.equal(copy.assets[1].year,2024);
 console.log("Independent note, configured contents and comparative presentation passed");
}

{
 const topic={key:"PROFILE_INSTRUMENTS",kind:"topic",number:"4.1",title:"Financial instruments",include:true,parent:"",order:1};
 const children=["extra","note"].map((kind,i)=>({key:"item"+i,kind,parent:topic.key,order:i,include:true}));
 const ordered=book.ordered([children[1],topic,children[0]]);
 assert.deepStrictEqual(Array.from(ordered,x=>x.item.key),[topic.key,"item0","item1"]);
 assert.equal(ordered[2].depth,1);
}
