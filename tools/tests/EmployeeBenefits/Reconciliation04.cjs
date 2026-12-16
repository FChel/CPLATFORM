"use strict";
// AR04. Run with node tools/tests/EmployeeBenefits/Reconciliation04.cjs from the checkout.
const fs = require("node:fs");
const vm = require("node:vm");
const assert = require("node:assert/strict");
const examples = [
  ["CF_OPA_REC_RAG", 26301, 20875, 26301, 20623],
  ["CF_OPA_REC_OTH", 306, 128, 306, 503],
  ["CF_OPA_REC_GAS", 2362, 2209, 2373, 2199],
  ["CF_OPA_USE_EMP", -8966, -6958, 9975, 6742],
  ["CF_OPA_USE_SUP", -19530, -14447, 18986, 15135],
  ["CF_INV_USE_PPE", -440, -279, 454, 353],
  ["CF_CSH_NET", -98, 1494, -566, 1063]
];
const baseline=Object.fromEntries(examples.map(([code,,,a,b])=>[code,[a,b]]));
baseline.CF_INV_REC_PPE=[0,2]; baseline.CF_OPA_REC_INT=[0,null];
const rows = examples.map(([code,reported,prior]) => ({
  code,label:code,reported,prior,computed:reported,priorComputed:prior,type:"line",resultId:1,sources:[{}],priorSources:[{}]
}));
const validations = [467295.60,431911.95].map((amount,i)=>({code:"CASH_FLOW_RECONCILIATION",year:2026-i,
  result:"Fail",detail:"Exact difference in AUD: "+amount.toFixed(2)+"."}));
rows.push({code:"CF_INV_REC_PPE",label:"Sale",computed:0,reported:0,priorComputed:null,prior:null,type:"line",sources:[{amount:0}],resultId:1},
  {code:"CF_OPA_REC_INT",label:"Missing",computed:0,reported:0,prior:null,type:"line",sources:[],resultId:2});
const data = {meta:{yearCurrent:2026,yearPrior:2025},baseline,reconciliation:baseline,original:baseline,validations,
  statements:[{code:"SCF",rows,title:"Cash"}],reconciliationNotes:[{note:"Example",rows:[
    {label:"Offset A",reference:[10,10],current:{reported:9},prior:{reported:10}},
    {label:"Offset B",reference:[10,10],current:{reported:11},prior:{reported:10}},
    {label:"Matching total",type:"total",reference:[20,20],current:{reported:20},prior:{reported:20}}
  ]}]};
const elements = {};
const context={window:{NORM_DATA:data,location:{hash:"#scf"}},document:{querySelectorAll:()=>[],getElementById(id) {
  return elements[id] ||= {addEventListener(){},classList:{toggle(){}},querySelectorAll:()=>[]};
}}};
const source=fs.readFileSync("js/norm.js","utf8").replace("  initialise();","  prepareComparisons(); applyRoute(); renderStatement();");
vm.runInNewContext(source,context);
const html=elements.statementDocument.innerHTML;
const issues=elements.reviewLinks.innerHTML;
assert.match(issues,/Offset A/);
assert.match(issues,/Offset B/);
assert.doesNotMatch(issues,/Matching total/);
assert.match(html,/467,295\.60/);
assert.match(html,/431,911\.95/);
for (const [i,[code,current,prior,a,b]] of examples.entries()) {
  assert.deepEqual(baseline[code],[a,b]);
  const shown=rows[i];
  const factor=code.includes("_USE_")?-1:1;
  assert.equal(shown.presented,current*factor);
  assert.equal(shown.prior,prior*factor);
  const row=html.split("<tr ").find(r=>r.includes(">"+code+"<"));
  const markers=Array.from(row.matchAll(/class="norm-status (\w+)"/g),m=>m[1]);
  assert.deepEqual(markers,[i<2?"tied":"variance","variance"]);
  assert.match(row,/data-row="\d+"><span>[^<]+<\/span><\/button><span role="img"/);
  console.log(code,"NORM less reference",shown.presented-a,shown.prior-b,markers.join("/"));
}
assert.match(html,/Sale<\/th>.*?>0<\/span><\/button><span role="img" class="norm-status tied"/);
assert.match(html,/Missing<\/th>.*?Incomplete/);
assert.match(html,/Unavailable/);
console.log("PASS 14 Owner comparisons, signed payments, exact AUD, offsetting details, right-hand indicators, zero, incomplete and unavailable.");
