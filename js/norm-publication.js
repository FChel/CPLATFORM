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
  function amount(x,places){
    if(!Number.isFinite(x))return "Missing";
    if(x===0)return "–";
    var s=Math.abs(x).toLocaleString("en-AU",{minimumFractionDigits:places||0,maximumFractionDigits:places||0});
    return x<0?"("+s+")":s;
  }
  function zero(values,required){return !required&&values.length>0&&values.every(function(x){return x===0;});}
  function publishedNote(key,items,line){
    if(!key)return "";
    var matches=items.filter(function(d){return d.include&&d.original===key;});
    var match=matches.find(function(d){return d.face===line;})||matches[0];
    return match?match.note:"";
  }
  function notes(data){
    return data.statements.find(function(s){return s.layout==="notes";}).disclosures.map(function(d,i){
      var original=d.note||"";
      if(d.code==="NI_IS_REV_INT")original="Interest";
      if(d.code==="NI_IS_EXP_FIN")original="Finance";
      if(original==="2.2A"&&d.code!=="NI_IS_EXP_DAA")original+="-assets";
      var published=!["Interest","Finance"].includes(original);
      return {key:d.code,face:d.face,original:original,note:published?original.replace(/-assets$/,""):"",title:d.title,section:d.section,
        order:100+i*10,include:!!(d.required||d.manualSchedule)&&published,required:published&&!!(d.required||d.manualSchedule),source:d};
    });
  }
  return {sum:sum,movement:movement,amount:amount,zero:zero,notes:notes,publishedNote:publishedNote};
}());
if(typeof module!=="undefined")module.exports=NORMBook;
