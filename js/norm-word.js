// Rebuild a clean OPC document. Only Word styles, list definitions and theme
// cross the template boundary. No template body, code or relationships.
window.NormWord=(function(){
"use strict";
const master={"styles": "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", "theme/theme1": "zVdbj9sqEP4ryO+u77fVZiXHjtWHUx2pOdJ5Jr7SxRcZ0t1Vtf+9BJwYx06TtqnUvASGj+GbGTwzPMIHWuV1Dl5r3JAHuFIqSrsHTSMpE0Pyoe3yhq0VbV9DyqZ9qWU9fEFNWWPN1HVXqyFqFNDAOl8pCWpgkyKIwZZCyvQ2lIBPkNC8V54eh7M2WCwcBCnutykncJuC7Nk4/JG+3EW4B18hXimmbdm2rWhPj9oJgOkcl4TJOokG3ADIns0Zzg5c3bNO+kyhb47bbBIrcU/6OACmKaN8haMEEsMrHCSQGFozfBDF6ziY4K0Rb8/wcbxZJ94Eb4945xb+zoh3b+HPQRVGzfMMrTuuFRkD+gQpWvzxOnxEadJ1Evsb+lOXq4Zf2j5hu3jEIUUNoG9dXsCUbY4gRrseHU6FDzmUVoQoJWci7UxhjZo7ax8VarK13PZ6avq/RYHSnFtZIIy39A3n/xBOhbQYZQkT8gnfdPJ0V7HhcNwEV/aQj0Hf0v8RrbYV7NgxBj+hJIPqkoCuJSxgykXd3Bn7+lObCalh6OwnjCaQjnLdOcmZ66iQut4g1CT1fFYSmYDDld5OQjpsSsJaIOFZt5Hglt2FRbDAwjd+xEKTosK+FgCbknnFFowASSHOs0OcxP5jdO8e6UvOnJptLpgX2HeL9ISEdN2mJKRrWMEsPxffOdZBsBxqc5GG5/+JWGvz3ICb6Qy8sG/OcpiaFHYrpWBpjA3rjukjTakAiMtmpaR0cPSvZJauJzSGpBIwviTsrxHL0wCjmt11OQy4GbkZpqf/veQC/e/znHYe5Lwo8pRekIxTtiaULK7+JvgwafeM9LbKXsAO7/vPkDnK8YyDAzNE6MmbGeqlyz168SxdDZ/ipIsYP1GIuwoOFUVO5gLOxyc6kh2c6blV2pILd2Vyj6p7fdNZ0rxQQLyLWezPFXmJlbXMylnMdYF/pUr8fkGQqPnL1Kxlapdqxx0bAuk417pSI+5dDc5vrSb1lXw2e861uy/s5sesT91jSkQz+0p7GB37cpEJuPSYXV4p2PdopXzTndCOTCdSdd/ZqOzBoau+E1pq6DiWsXEMPV6b78wptKoNR5ydwBrht+HxyuWzB2yN0r4lbUE/pG2ttbwP1vhm/oA1zMkDVvTJ4L/DugIQ88w310wCK1i7amCFiWrHa18NInetxm7kxUkcOX6QvCvgKwfboRXZ7sZXXSOKVNvVD/T9QPVs0wxtL/Q3dvg++JpZfvw/upfzevoO", "numbering": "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"};
const W="http://schemas.openxmlformats.org/wordprocessingml/2006/main",R="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
const enc=new TextEncoder(),decode=x=>new TextDecoder().decode(x);
const xml='<?xml version="1.0" encoding="UTF-8" standalone="yes"?>';
const esc=s=>String(s).replace(/[&<>"]/g,c=>({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;"})[c]);
const u16=n=>[n&255,n>>>8&255],u32=n=>[...u16(n),...u16(n>>>16)];
function zip(files){
 const chunks=[],directory=[];let offset=0,size=0;
 for(const [key,value] of Object.entries(files)){
  const bytes=enc.encode(value),name=enc.encode(key);
  let crc=-1;for(let n of bytes){crc^=n;for(let i=0;i<8;i++)crc=(crc>>>1)^((crc&1)?0xedb88320:0);}
  const common=[20,0,0,0,0,0,0,0,33,0,...u32(~crc),...u32(bytes.length),...u32(bytes.length),...u16(name.length),0,0];
  const head=new Uint8Array([80,75,3,4,...common,...name]);
  const dir=new Uint8Array([80,75,1,2,20,0,...common,...new Array(10).fill(0),...u32(offset),...name]);
  chunks.push(head,bytes);directory.push(dir);offset+=head.length+bytes.length;size+=dir.length;
 }
 return new Blob([...chunks,...directory,new Uint8Array([80,75,5,6,0,0,0,0,...u16(directory.length),...u16(directory.length),...u32(size),...u32(offset),0,0])],{type:"application/vnd.openxmlformats-officedocument.wordprocessingml.document"});
}
function check(ok,message="Choose a valid Word template with FS styles."){if(!ok)throw Error(message);}
async function stream(input,compress){
 const pipe=new Blob([input]).stream().pipeThrough(compress?new CompressionStream("deflate-raw"):new DecompressionStream("deflate-raw"));
 const chunks=[];let length=0;
 for await(const chunk of pipe){length+=chunk.length;check(length<1500000);chunks.push(chunk);}
 return new Uint8Array(await new Blob(chunks).arrayBuffer());
}
async function importTemplate(file){
 check(file.size<25000000);
 const data=new Uint8Array(await file.arrayBuffer()),v=new DataView(data.buffer),int=i=>v.getUint32(i,true),short=i=>v.getUint16(i,true);
 let pos=data.length-22;
 while(pos>0&&int(pos)!==0x06054b50)pos--;
 check(pos>0);let off=int(pos+16),out={};
 for(let i=0;i<short(pos+10);i++){
  check(int(off)===0x02014b50);
  let name=decode(data.slice(off+46,off+46+short(off+28)));
  for(let key of Object.keys(master))if(name==="word/"+key+".xml"){
    let h=int(off+42),start=h+30+short(h+26)+short(h+28),bytes=data.slice(start,start+int(off+20));
    if(short(off+10)===0)bytes=await stream(bytes,true);else check(short(off+10)===8);
    out[key]=btoa(Array.from(bytes,x=>String.fromCharCode(x)).join(""));
  }
  off+=46+short(off+28)+short(off+30)+short(off+32);
 }
 await parts(out);check(JSON.stringify(out).length<95000,"The template contains too many styles. Simplify the style library.");
 return JSON.stringify(out);
}
async function parts(source){
 const result={};
 for(const k of Object.keys(master)){
  check(typeof source[k]==="string"&&source[k].length<95000);
  const content=decode(await stream(Uint8Array.from(atob(source[k]),x=>x.charCodeAt(0)),false));
  check(!/<!DOCTYPE|<!ENTITY|<\?xml-stylesheet/i.test(content));
  const doc=new DOMParser().parseFromString(content,"application/xml");
  check(doc.documentElement.localName===k.split("/")[0]&&!doc.querySelector("parsererror"));
  for(const e of doc.getElementsByTagName("*")){
    check(!/^(object|pict|numPicBullet|drawing|altChunk|instrText|fldSimple|blip|script|OLEObject)$/i.test(e.localName));
    for(const a of e.attributes)check(a.namespaceURI!==R);
  }
  if(k==="styles"){
    const names=new Set(Array.from(doc.getElementsByTagNameNS(W,"style"),e=>e.getAttributeNS(W,"styleId")));
    const required="CoverTitle CoverSubtitle Header Footer TOCHeading BodyText BodyBullet FaceStatementHeading FaceStatementSubheading OverviewHeading OverviewSubheading Section Subsection NoteHeading PolicyHeading PolicySubheading PolicyBody PolicyBullet Table TableItem TableGroupItem TableGroupHeading TableTotal TableFigureCYR TableFigurePYR TableFigureTotalCYR TableFigureTotalPYR".split(" ");
    const missing=required.filter(n=>!names.has("FS"+n));
    check(!missing.length,"Required master styles missing: "+missing.map(n=>"FS"+n).join(", "));
  }
  result["word/"+k+".xml"]=content;
 }
 return result;
}
function run(text,format=""){
 return '<w:r>'+(format?'<w:rPr>'+format+'</w:rPr>':'')+String(text).split(/\r?\n/).map(x=>'<w:t xml:space="preserve">'+esc(x)+'</w:t>').join("<w:br/>")+'</w:r>';
}
function para(style,body,props=""){
 return '<w:p><w:pPr><w:pStyle w:val="FS'+style+'"/>'+props+'<w:widowControl/></w:pPr>'+body+'</w:p>';
}
function rich(el,fmt=""){
 if(el.nodeType===3)return run(el.nodeValue,fmt);
 if(el.tagName==="BR")return "<w:r><w:br/></w:r>";
 if(el.tagName==="TABLE")return "";
 const extra={STRONG:"<w:b/>",B:"<w:b/>",EM:"<w:i/>",I:"<w:i/>",U:'<w:u w:val="single"/>',SUP:'<w:vertAlign w:val="superscript"/>',SUB:'<w:vertAlign w:val="subscript"/>'};
 return Array.from(el.childNodes,n=>rich(n,fmt+(extra[el.tagName]||""))).join("");
}
const keep="<w:keepNext/>",page="<w:pageBreakBefore/>",plain='<w:numPr><w:numId w:val="0"/></w:numPr>';
function table(el,narrative,breakBefore=false){
 const rows=Array.from(el.rows),n=Math.max(...rows.map(r=>Array.from(r.cells).reduce((a,c)=>a+c.colSpan,0)));
 const short=(rows.length<=7&&el.textContent.length<850)||el.matches(".ppe");
 const widths=narrative?Array(n).fill(Math.floor(9026/n)):n===3?[5950,1538,1538]:n===4&&el.querySelector("td.norm-note")?[5200,750,1538,1538]:[n>4?3360:5400,...Array(n-1).fill(Math.floor((9026-(n>4?3360:5400))/(n-1)))];
 let out='<w:tbl><w:tblPr><w:tblStyle w:val="FSTable"/><w:tblW w:w="9026" w:type="dxa"/><w:tblLayout w:type="fixed"/><w:tblCellMar><w:top w:w="12" w:type="dxa"/><w:left w:w="54" w:type="dxa"/><w:bottom w:w="12" w:type="dxa"/><w:right w:w="54" w:type="dxa"/></w:tblCellMar></w:tblPr><w:tblGrid>'+widths.map(w=>'<w:gridCol w:w="'+w+'"/>').join("")+'</w:tblGrid>';
 rows.forEach((r,i)=>{
  const group=r.matches(".group,.ppeSection"),total=r.matches(".total,.subtotal"),head=r.closest("thead")||narrative&&!i&&r.querySelector("th");
  out+="<w:tr><w:trPr><w:cantSplit/>"+(head?"<w:tblHeader/>":"")+"</w:trPr>";
  const together=i<rows.length-1&&(short||head||group||rows[i+1].matches(".total,.subtotal")||rows[i+1].matches(".ppeSection")&&i===0);
  const separate=i>1&&(group||rows[i-1].matches(".subtotal,.total")&&!total);
  let col=0;
  for(const cell of r.cells){
   const span=cell.colSpan,w=widths.slice(col,col+span).reduce((a,b)=>a+b,0);
   const number=col&&!narrative&&!cell.matches(".norm-note")&&!group;
   const prior=rows[0].cells[col]?.textContent.trim()===String(window.NORM_DATA.meta.yearPrior);
   const kind=cell.matches(".norm-note")?"TableNote":number?"TableFigure"+(total||head?"Total":"")+(prior?"PYR":"CYR"):group||head?"TableGroupHeading":total&&!col?"TableTotal":r.matches(".detail")&&!col?"TableGroupItem":"TableItem";
   const line=side=>'<w:'+side+' w:val="single" w:sz="4" w:themeColor="text2"/>';
   const borders=(total?line("top"):"")+(head||r.matches(".total")?line("bottom"):"");
   out+='<w:tc><w:tcPr><w:tcW w:w="'+w+'" w:type="dxa"/>'+(span>1?'<w:gridSpan w:val="'+span+'"/>':'')+(borders?'<w:tcBorders>'+borders+'</w:tcBorders>':'')+'<w:vAlign w:val="bottom"/></w:tcPr>';
   const content=rich(cell,head?"<w:b/>":"").replace(/(<w:r><w:br\/><\/w:r>)+$/,"");
   out+=para(kind,content,(together?keep:"")+(breakBefore&&!i?page:"")+
    (separate?'<w:spacing w:before="100"/>':"")+
    (number?'<w:jc w:val="right"/>':narrative&&col||cell.matches(".norm-note")?'<w:jc w:val="center"/>':""))+"</w:tc>";col+=span;
  }
  out+="</w:tr>";
 });
 return out+"</w:tbl>";
}

async function build(book,meta,source){
 const files=await parts(source?JSON.parse(source):master);
 const ns=' xmlns:w="'+W+'" xmlns:r="'+R+'"';
 const size='<w:pgSz w:w="11906" w:h="16838"/><w:pgMar w:top="1440" w:right="1440" w:bottom="1440" w:left="1440" w:header="708" w:footer="708" w:gutter="0"/>';
 let body=para("CoverTitle",run(meta.entity))+para("CoverTitle",run("Financial statements"))+para("CoverSubtitle",run("For the year ended 30 June "+meta.yearCurrent))+para("CoverSubtitle",run("DRAFT"));
 body+='<w:p><w:pPr><w:sectPr>'+size+'<w:vAlign w:val="center"/></w:sectPr></w:pPr></w:p>';
 body+=para("TOCHeading",run("Contents"),keep+'<w:outlineLvl w:val="9"/>');
 const field=(code,result)=>'<w:r><w:fldChar w:fldCharType="begin" w:dirty="true"/></w:r><w:r><w:instrText xml:space="preserve"> '+code+' </w:instrText></w:r><w:r><w:fldChar w:fldCharType="separate"/></w:r>'+run(result)+'<w:r><w:fldChar w:fldCharType="end"/></w:r>';
 body+=para("BodyText",field('TOC \\u \\h \\z',"Update this table of contents in Word."));
 const toc=new Set(Array.from(book.querySelectorAll(".contents a"),a=>a.hash.slice(1)));
 for(const section of book.querySelectorAll("section:not(.contents)")){
  const face=section.matches(".face"),first=section.querySelector(":scope > h1,:scope > h2,:scope > h3"),overview=section.dataset.kind==="overview";
  let policy=false,newPage=face||section.matches(".breakBefore"),afterTable=false;
  function start(){const rule=newPage?page:"";newPage=false;return rule}
  function content(parent){
   // Inline fragments belong to one paragraph, including text around emphasis.
   let inline=document.createElement("p");
   function flush(){if(inline.textContent.trim())visit(inline);inline=document.createElement("p")}
   for(const node of parent.childNodes){
    if(node.nodeType===1&&node.matches("h1,h2,h3,h4,p,ul,ol,li,div,table")){flush();visit(node)}
    else inline.appendChild(node.cloneNode(true));
   }
   flush();
  }
  function visit(el){
   if(el.nodeType===3){if(el.nodeValue.trim())body+=para(policy?"PolicyBody":"BodyText",rich(el));return;}
   if(el.matches("table")){body+=table(el,!!el.closest(".norm-narrative-block"),!!start());afterTable=true;return;}
   if(el===first&&el.id){
    let style=face?"FaceStatementHeading":overview?"OverviewHeading":section.matches(".groupHeading")?(el.tagName==="H1"?"Section":"Subsection"):"NoteHeading";
    let depth=Number(el.tagName.slice(1))-1;
    body+=para(style,run(el.textContent),keep+start()+plain+'<w:outlineLvl w:val="'+(toc.has(el.id)?depth:9)+'"/>');return;
   }
   if(el.matches("div,ul,ol")){
    if(el.matches(".norm-print-draft"))return;
    if(el.matches(".norm-narrative-block"))policy=el.firstElementChild?.textContent==="Accounting policy";
    content(el);if(el.matches(".norm-narrative-block"))policy=false;return;
   }
   if(!el.textContent.trim())return;
   const heading=el.matches("h1,h2,h3,h4")||!!(el.children.length===1&&el.firstElementChild.matches("em,strong,b,u")&&el.textContent===el.firstElementChild.textContent&&el.textContent.length<95),bullet=el.matches("li");
   let style=face&&el===first?.nextElementSibling?"FaceStatementSubheading":heading?(policy?(el.textContent==="Accounting policy"?"PolicyHeading":"PolicySubheading"):"OverviewSubheading"):(policy?"Policy":"Body")+(bullet?"Bullet":policy?"Body":"Text");
   const next=el.nextElementSibling||el.parentElement?.nextElementSibling;
   const intro=next?.matches("table")||el.textContent.trim().endsWith(":");
   body+=para(style,rich(el),(heading||intro||style==="FaceStatementSubheading"?keep:"")+start()+(afterTable&&!heading?'<w:spacing w:before="120"/>':"")+'<w:outlineLvl w:val="9"/>');
   afterTable=false;
  }
  // Keep compact closing subsections together if the next major section starts a new page.
  let pair=false,end=section,rows=0,chars=0,subsections=0;
  while(end&&!end.matches(".breakBefore,.face")){
    if(end.matches(".groupHeading"))subsections++;
    rows+=end.querySelectorAll("tr").length;chars+=end.textContent.length;
    end=end.nextElementSibling;
  }
  pair=!!end && subsections>0 && rows<=18 && chars<2000;
  const startOfNote=body.length;
  Array.from(section.childNodes).forEach(visit);
  // Let Word position the final small related notes together before a mandatory break.
  const next=section.nextElementSibling;
  if(pair||(!face&&next&&!next.matches(".breakBefore,.groupHeading")&&next.nextElementSibling?.matches(".breakBefore")&&
     section.textContent.length+next.textContent.length<1800&&section.querySelectorAll("tr").length+next.querySelectorAll("tr").length<=14)){
    body=body.slice(0,startOfNote)+body.slice(startOfNote).replace(/<w:pStyle [^>]+\/>(?!<w:keepNext)/g,"$&"+keep);
  }
 }
 body+='<w:sectPr><w:headerReference w:type="default" r:id="header"/><w:footerReference w:type="default" r:id="footer"/>'+size+'</w:sectPr>';
 files["word/document.xml"]=xml+"<w:document"+ns+"><w:body>"+body+"</w:body></w:document>";
 files["word/header1.xml"]=xml+"<w:hdr"+ns+">"+para("Header",run(meta.entity+"   ·   DRAFT"))+"</w:hdr>";
 files["word/footer1.xml"]=xml+"<w:ftr"+ns+">"+para("Footer",run("Financial statements   ·   "+meta.fy+"     |     ")+field("PAGE","1"),'<w:jc w:val="right"/>')+"</w:ftr>";
 files["word/settings.xml"]=xml+"<w:settings"+ns+'><w:updateFields w:val="true"/></w:settings>';
 const rels=entries=>xml+'<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">'+Object.entries(entries).map(([id,target])=>'<Relationship Id="'+id+'" Type="'+R+'/'+id+'" Target="'+target+'"/>').join("")+'</Relationships>';
 files["_rels/.rels"]=rels({officeDocument:"word/document.xml"});
 let links={styles:"styles.xml",numbering:"numbering.xml",theme:"theme/theme1.xml",header:"header1.xml",footer:"footer1.xml",settings:"settings.xml"};
 files["word/_rels/document.xml.rels"]=rels(links);
 files["[Content_Types].xml"]=xml+'<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'+Object.entries({...links,"document.main":"document.xml"}).map(([k,path])=>'<Override PartName="/word/'+path+'" ContentType="application/vnd.openxmlformats-officedocument.'+(k==="theme"?"":"wordprocessingml.")+k+'+xml"/>').join("")+'</Types>';
 return zip(files);
}
return {build,importTemplate};
})();
