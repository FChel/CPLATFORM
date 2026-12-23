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
    if(!key&&!line)return "";
    var matches=items.filter(function(d){return d.include&&d.kind!=="asset"&&((key&&d.original===key)||(d.face&&d.face===line));});
    var match=matches.find(function(d){return d.face===line;})||matches[0];
    if(match)return match.note;
    var hidden=items.find(function(d){return d.kind==="note"&&!d.include&&((line&&d.face===line)||(key&&d.original===key));});
    var replacement=hidden&&items.find(function(d){return d.include&&d.key===hidden.replacement;});
    return replacement?replacement.number||"":"";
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
  function hierarchy(data){
    var items=[],saved=data.publication.layout.items;
    function add(key,kind,title,number,parent,order,contents,extra){
      var d=Object.assign({key:key,kind:kind,title:title,number:number,parent:parent,order:order,contents:contents,include:true,suppress:false,page:false},extra);
      var settings=saved.find(function(x){return x.key===key&&x.kind===kind;});
      if(settings)Object.assign(d,settings);
      if((d.required&&kind!=="asset"&&kind!=="note")||kind==="face"||kind==="section"||kind==="sub")d.include=true;
      items.push(d);return d;
    }
    data.statements.filter(function(s){return s.layout==="standard";}).forEach(function(s,i){
      add("face:"+s.code,"face",s.title,"","",i+1,true,{source:s});
    });
    add("overview","overview","Overview","","",8,true);
    var titles=["Financial performance","Financial position","People and relationships","Managing uncertainties","Other information"];
    titles.forEach(function(label,i){add("section:"+(i+1),"section",label,String(i+1),"",(i+1)*100,true);});
    var groups={"1.1":"Expenses","1.2":"Revenue and gains","2.1":"Financial assets","2.2":"Non-financial assets","2.3":"Payables","2.4":"Interest bearing liabilities"};
    Object.keys(groups).forEach(function(k){add("sub:"+k,"sub",groups[k],k,"section:"+k[0],Number(k.slice(2))*100,true);});
    notes(data).forEach(function(d){
      var number=d.note||d.source.note||"",base=number.slice(0,3);
      var parent=groups[base]?"sub:"+base:"section:"+(/^[1-5]/.test(number)?number[0]:"1");
      var item=add(d.key,"note",d.title,d.note,parent,d.order,false,d);
      item.number=item.number||"";
      item.note=item.number;
      if(!item.include&&item.source.note==="2.2A"&&item.replacement==null)item.replacement="assets";
      if(!d.required&&!d.source.required&&!d.source.manualSchedule)item.include=false;
    });
    add("assets","asset","Property, plant and equipment movements","2.2A","sub:2.2",265,false,{required:true});
    data.scope.forEach(function(x,i){
      if(x.selected)add("PROFILE_"+x.code,"topic",x.label,"","section:5",500+i,false,{required:true});
    });
    saved.filter(function(x){return ["extra","sub","section"].includes(x.kind)&&!items.some(function(y){return x.key===y.key;});}).forEach(function(x){items.push(Object.assign({},x));});
    // Keep orphaned tables available for reassignment when a topic has been deselected.
    items.forEach(function(d){if(d.parent&&!items.some(x=>x.key===d.parent))d.parent="";});
    return items;
  }
  function ordered(items,all){
    var out=[];
    function visit(parent,depth){
      items.filter(function(d){return d.parent===parent&&(all||d.include);}).sort(function(a,b){return a.order-b.order;}).forEach(function(d){
        var start=out.length;out.push({item:d,depth:depth});
        if(d.kind==="section"||d.kind==="sub"||d.kind==="topic"){
          visit(d.key,depth+1);
          if(!all&&out.length===start+1&&!d.hasText)out.pop();
        }
      });
    }
    visit("",0);return out;
  }
  function destinationKey(value){
    var parts=value.split("|"),k=parts[1];
    if(parts[0]==="Statement")return "face:"+(k==="CASH"?"SCF":k);
    if(parts[0]==="Overview")return "overview";
    if(parts[0]==="Section"&&!k.startsWith("sub:"))return "section:"+k;
    return k;
  }
  function blockOrder(data,blocks){
    var items=hierarchy(data),result=[],used=new Set();
    items.forEach(function(x){x.hasText=true;});
    function append(item,side){
      var targets=[item].concat(items.filter(function(x){return !x.include&&x.replacement===item.key;}));
      targets.forEach(function(d){
        var matches=blocks.filter(function(x){return x.Placement===side&&destinationKey(x.Kind+"|"+x.Key)===d.key;});
        function rank(x){return (x.Kind==="Schedule")===(side==="After")?0:1;}
        matches.sort(function(a,b){return rank(a)-rank(b)||a.Sequence-b.Sequence;}).forEach(function(x){
          result.push({block:x,label:item===d?"":" → "+heading(item)});used.add(x);
        });
      });
    }
    var stack=[];
    ordered(items).forEach(function(entry){
      while(stack.length>entry.depth)append(stack.pop(),"After");
      append(entry.item,"Before");stack.push(entry.item);
    });
    while(stack.length)append(stack.pop(),"After");
    blocks.forEach(function(x){if(!used.has(x))result.push({block:x,label:" · Unpublished"});});
    return result;
  }
  function settings(items){
    return items.map(function(x){
      var out={};["key","kind","title","number","parent","order","contents","page","include","suppress","fairValue","rows","optionalDetails","hideHeading","replacement","comparativeMovements"].forEach(function(k){out[k]=x[k];});
      return out;
    });
  }
  function heading(d){return [d.number,d.title].filter(Boolean).join(" ");}
  function sources(data,items){
    var out=[],seen=new Set();
    function add(key,label){
      if(!seen.has(key)&&data.amounts&&data.amounts[key]){
        out.push({key:key,label:label,values:data.amounts[key]});seen.add(key);
      }
    }
    items.forEach(function(d){
      if(!d.include&&d.kind!=="note")return;
      if(d.kind==="face")d.source.rows.forEach(function(r){
        if(r.code&&!["CF_CSH_RECON","CF_CSH_CHANGE","EQU_RES_PRECISION"].includes(r.code))add(d.key+":"+r.code,d.title+" · "+r.label);
      });
      if(d.kind==="note"){
        var prefix=heading(d)+" · ",id="note:"+d.key;
        add(id,prefix+"Total");
        (d.source.lines||[]).forEach(function(l){if(l.key)add(id+":"+l.key,prefix+l.label);});
        if(d.source.manualSchedule)d.source.manualSchedule.rows.forEach(function(l){add("manual:"+d.key.slice(7)+":"+l.key,prefix+l.label);});
      }
    });
    var names={opening:"Opening",purchases:"Additions",construction:"Work in progress additions",acquisition:"Other acquisitions",disposal:"Disposals",depreciation:"Depreciation",impairment:"Impairment",movement:"Movements",closing:"Closing",cash:"Cash purchases"};
    Object.keys(names).forEach(function(k){
      ["Land","Buildings","Plant and equipment","Total"].forEach(function(label,i){add("asset:"+k+":"+i,"Assets · "+names[k]+" · "+label);});
    });
    return out;
  }
  function supplement(d,sourceList){
    var values=new Map(sourceList.map(function(s){return [s.key,s.values];})),group=[],all=[];
    return (d.rows||[]).map(function(r){
      if(r.kind==="group"){group=[];return {row:r};}
      var pair=[0,1].map(function(i){
        if(r.kind==="manual")return i===0?r.current:r.prior;
        if(r.kind==="linked")return r.links.length?sum(r.links.map(function(k){var v=values.get(k);return v?v[i]:null;})):null;
        var rows=r.kind==="total"?all:group;
        return rows.length?sum(rows.map(function(v){return v[i];})):null;
      });
      if(r.kind==="manual"||r.kind==="linked"){group.push(pair);all.push(pair);}
      if(r.kind==="subtotal"||r.kind==="total")group=[];
      if(r.kind==="total")all=[];
      return {row:r,pair:pair};
    });
  }
  function references(data){
    var items=hierarchy(data),choices=sources(data,items).map(function(s){return Object.assign({type:"amount",raw:data.underlying?(data.underlying[s.key]||[]):s.values},s);});
    items.filter(function(d){return d.include;}).forEach(function(d){choices.push({key:"heading:"+d.key,type:"heading",label:heading(d),item:d});});
    items.filter(function(d){return !d.include&&d.replacement;}).forEach(function(d){
      var target=items.find(function(x){return x.include&&x.key===d.replacement;});
      if(target)choices.push({key:"heading:"+d.key,type:"heading",item:target,label:heading(d)+" → "+heading(target)});
    });
    ["year","open","close"].forEach(function(k,i){choices.push({type:"date",key:"date:"+k,label:["Financial year","Opening date","Closing date"][i],year:data.meta.yearCurrent});});
    return choices;
  }
  function token(key,format,period,precision){
    return "[[NORM|"+encodeURIComponent(key).replace(/'/g,"%27")+"|"+format+"|"+period+"|"+precision+"]]";
  }
  function resolve(text,choices,emit){
    return text.replace(/\[\[NORM\|([^|\]]+)\|(\w+)\|([01])\|([0-3])\]\]/g,function(raw,key,format,period,precision,offset){
      var source;
      try{var id=decodeURIComponent(key);source=choices.find(function(x){return x.key===id;});}catch(ignore){}
      var value=null;
      if(source&&source.type==="date"){
        var year=source.year-Number(period),opening=id==="date:open",y=opening?year-1:year;
        if(id==="date:year")value=format==="year"?String(year):format==="range"?(year-1)+"–"+String(year).slice(-2):null;
        else value=format==="short"?(opening?"01/07/":"30/06/")+y:["long","month"].includes(format)?(format==="month"?"":opening?"1 ":"30 ")+(opening?"July ":"June ")+y:null;
      }else if(source&&source.type==="heading"){
        var d=source.item;
        value=format==="number"?d.number:format==="title"?d.title:format==="both"?heading(d):null;
      }else if(source&&["dollars","thousands","millions","reported"].includes(format)){
        var displayed=format==="reported";
        if(displayed)format="thousands";
        var n=displayed||!source.raw?source.values[period]:source.raw[period];
        var rounded=n==null&&!!source.raw&&(format!=="thousands"||precision!=="0");
        if(n==null)n=source.values[period];
        if(rounded)precision=format==="millions"?"3":"0";
        if(Number.isFinite(n)){
          var scaled=n*({dollars:1000,thousands:1,millions:0.001})[format];
          value=scaled===0?"–":(scaled<0?"(":"")+(text[offset-1]==="$"?"":"$")+amount(Math.abs(scaled),Number(precision))+(scaled<0?")":"");
          if(rounded)value+=" (rounded to thousands)";
        }
      }
      return emit(value||null,raw);
    });
  }
  return {blockOrder:blockOrder,destinationKey:destinationKey,references:references,resolve:resolve,token:token,sources:sources,supplement:supplement,hierarchy:hierarchy,ordered:ordered,settings:settings,heading:heading,sum:sum,movement:movement,amount:amount,zero:zero,notes:notes,publishedNote:publishedNote};
}());
if(typeof module!=="undefined")module.exports=NORMBook;
