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
