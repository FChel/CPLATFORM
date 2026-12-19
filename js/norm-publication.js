// Shared presentation calculations use reported amounts, never change a ledger result.
var NORMBook=(function(){
  "use strict";
  function sum(values){
    return values.every(Number.isFinite)?values.reduce(function(a,b){return a+b;},0):null;
  }
  function movement(rows,payments,adopted){
    var r=Object.assign({},rows);
    function add(name,keys){
      r[name]=[0,1,2].map(function(i){return sum(keys.split(" ").map(function(k){
        var v=r[k.replace(/^-/,"")][i];return v==null?null:k[0]==="-"?-v:v;
      }));});
    }
    add("closing","closegross closewip closeaccumulated");
    add("positionGap","closing -face");
    if(!adopted){
      add("opening","gross wip accumulated");
      add("depreciation","charge depreciationSplit");
      add("impairment","loss impairmentSplit");
      add("movement","purchases construction acquisition transfers disposal impairment depreciation revaluation restructure other");
      add("expected","opening movement");
      add("gap","expected -closing");
      add("acquired","purchases construction acquisition");
      add("cash","acquired noncash timing");
      r.payments=[null,null,null,payments];
      r.cashGap=[null,null,null,sum([sum(r.cash),payments==null?null:-payments])];
    }
    return r;
  }
  return {sum:sum,movement:movement};
}());
if(typeof module!=="undefined")module.exports=NORMBook;
