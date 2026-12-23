using System;
using System.Data.OleDb;
using System.Linq;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using CPlatform.NORM;

// One release-scoped publication template, separate from calculation identifiers.
public static class NORMPublication
{
    public sealed class Item {
        public string key,title,number,parent,kind,replacement;
        public bool hideHeading,comparativeMovements;
        public int order;
        public bool contents,include,page,suppress,fairValue;
        public Row[] rows;
        public string[] optionalDetails;
    }
    public sealed class Row {
        public string kind,label,classification,priorClass,source;
        public string[] links;
        public decimal? current,prior;
        public bool optional;
    }
    public static Dictionary<string,decimal?[]> Sources(NORMReportingReview.View v,System.Data.DataTable lines,
        List<NORMReportingFramework.Disclosure> notes,NORMEquity.Period[] periods,NORMAssets.Period[] assets,bool external){
        var map=new Dictionary<string,decimal?[]>();
        var exact=v.Underlying=new Dictionary<string,decimal?[]>();
        var byCode=new Dictionary<string,decimal?[]>();
        // The statement engine keeps computed amounts in thousands before presentation adjustments.

        foreach(System.Data.DataRow line in lines.Rows){
            string code=NORMHelper.Str(line,"LineCode");
            int index=NORMHelper.Int(line,"CalculationRunId")==v.Run?0:1;
            string id="face:"+NORMHelper.Str(line,"StatementCode")+":"+code;
            if(!map.ContainsKey(id))map[id]=new decimal?[2];
            if(!exact.ContainsKey(id))exact[id]=new decimal?[2];
            if(!line.IsNull("ComputedAmount")){
                decimal raw=NORMHelper.Dec(line,"ComputedAmount");
                if(id.StartsWith("face:SCF:") && (index==0||!external) && (code.Contains("_USE_")||code.EndsWith("_USE")))raw=-raw;
                exact[id][index]=raw;
                byCode[code]=exact[id];
            }
            if(!line.IsNull("ReportedAmount")){
                decimal value=NORMHelper.Dec(line,"ReportedAmount");
                if(id.StartsWith("face:SCF:") && (index==0||!external) && (code.Contains("_USE_")||code.EndsWith("_USE")))value=-value;
                map[id][index]=value;
            }
        }
        foreach(var period in periods)
            foreach(var line in period.Lines){
                string k="face:SOCE:"+line.Key;
                if(!map.ContainsKey(k))map[k]=new decimal?[2];
                map[k][period.Run==v.Run?0:1]=line.Value.Reported;
                if(!exact.ContainsKey(k))exact[k]=new decimal?[2];
                if(line.Value.Low==0&&line.Value.High==0)exact[k][period.Run==v.Run?0:1]=line.Value.Amount;
            }
        foreach(var note in notes.Where(n=>n.Required)){
            string k="note:"+note.Code;
            decimal?[] pair;
            if(note.FaceCode!=null&&byCode.TryGetValue(note.FaceCode,out pair))exact[k]=pair;
            map[k]=new[]{note.ReportedAmount??(note.SourceCount>0?(decimal?)note.Amount:null),note.PriorAmount};
            foreach(var g in note.Lines.Where(l=>!String.IsNullOrWhiteSpace(l.SourceLineCode)).GroupBy(l=>l.SourceLineCode).Where(g=>g.Count()==1)){
                var l=g.First();
                if(byCode.TryGetValue(g.Key,out pair))exact[k+":"+g.Key]=pair;
                map[k+":"+g.Key]=new[]{l.ReportedAmount??(l.SourceCount>0?(decimal?)l.Amount:null),l.Prior};
            }
        }
        foreach(var schedule in v.Schedules){
            foreach(var row in schedule.Layout.Rows){
                decimal?[] pair=new decimal?[2],raw=new decimal?[2];
                int i=0;
                foreach(var cells in new[]{schedule.Current,schedule.Prior}){
                    var cell=cells[row.Key];
                    if(String.IsNullOrEmpty(cell.Issue)&&!(schedule.Layout.Splits??new NORMManualEntry.Split[0]).Any(x=>x.Entered==row.Key && NORMManualEntry.FailedSplit(cells[x.Residual])))
                        pair[i]=cell.Presented*schedule.Layout.UnitFactor/1000m;
                    if(pair[i].HasValue&&cell.Exact.HasValue)raw[i]=cell.Exact*schedule.Layout.UnitFactor/1000m;
                    i++;
                }
                map["manual:"+schedule.Code+":"+row.Key]=pair;
                exact["manual:"+schedule.Code+":"+row.Key]=raw;
            }
        }
        foreach(string k in new[]{"opening","purchases","construction","acquisition","disposal","depreciation","impairment","movement","closing","cash"}){
            for(int i=0;i<=3;i++){
                int column=i;
                map["asset:"+k+":"+i]=assets.Select(a=>{
                    int?[] values;
                    if(!a.rows.TryGetValue(k,out values))return (decimal?)null;
                    return column<3?(decimal?)values[column]:values.Any(x=>!x.HasValue)?null:(decimal?)values.Sum();
                }).ToArray();
            }
        }
        return map;
    }
    static void CheckRows(Item d){
        if(d.kind!="extra")return;
        Check(d.rows!=null && d.rows.Length<=120 && (!d.include||d.rows.Any(x=>x!=null && (x.kind=="linked"||x.kind=="manual"))),"Add a linked or manual detail to "+d.title+" or exclude the table.");
        foreach(var row in d.rows){
            Check(row!=null&&!String.IsNullOrWhiteSpace(row.label)&&row.label.Length<=180&&new[]{"group","linked","manual","subtotal","total"}.Contains(row.kind),"Use a labelled detail, heading or total.");
            if(row.kind=="linked")Check(row.links!=null&&row.links.Length>0&&row.links.Distinct().Count()==row.links.Length&&row.links.All(k=>!String.IsNullOrEmpty(k)&&k.Length<=300),"Select distinct financial sources for "+row.label+".");
            if(row.kind=="manual")Check(row.current.HasValue&&row.prior.HasValue&&!String.IsNullOrWhiteSpace(row.source),"Enter both manual amounts and the source for "+row.label+".");
            if(d.fairValue&&(row.kind=="linked"||row.kind=="manual"))Check(!String.IsNullOrWhiteSpace(row.classification)&&!String.IsNullOrWhiteSpace(row.priorClass),"Confirm both measurement classifications for "+row.label+".");
        }
    }
    internal static void CheckLinks(Layout layout,Dictionary<string,decimal?[]> sources,List<string> issues,int year){
        foreach(var d in layout.items.Where(x=>!x.include&&!String.IsNullOrEmpty(x.replacement)))
            if(!layout.items.Any(x=>x.include&&x.key==d.replacement&&new[]{"note","asset","extra"}.Contains(x.kind)))
                issues.Add("Check replacement for "+d.title);
        foreach(var d in layout.items.Where(x=>x.include&&x.kind=="extra")){
            foreach(var row in d.rows){
                if(row.kind=="linked"&&row.links.Any(k=>!sources.ContainsKey(k)||sources[k].Any(x=>!x.HasValue)))
                    issues.Add(d.title+" · "+row.label+" · replace missing links or complete both periods.");
                if(layout.year!=year&&(row.kind=="manual"||d.fairValue))issues.Add(d.title+" · review amounts and classifications for the new reporting year.");
            }
        }
    }
    // Resolve against the same reported amounts and relative periods when freezing a pack.
    internal static string Resolve(string html,Dictionary<string,decimal?[]> amounts,Dictionary<string,Item> headings,Action missing,int year=0,Dictionary<string,decimal?[]> exact=null){
        var rx=new System.Text.RegularExpressions.Regex(@"\[\[NORM\|([^|\]]+)\|(\w+)\|([01])\|([0-3])\]\]");
        return rx.Replace(html??"",m=>{
            string key=Uri.UnescapeDataString(m.Groups[1].Value),format=m.Groups[2].Value;
            Item d;decimal?[] pair;
            int period=Int32.Parse(m.Groups[3].Value);
            if(key.StartsWith("date:")&&year>0){
                int fy=year-period;
                if(key=="date:year"&&format=="year")return fy.ToString();
                if(key=="date:year"&&format=="range")return (fy-1)+"\u2013"+(fy%100).ToString("D2");
                if(key=="date:open"||key=="date:close"){
                    var date=key=="date:open"?new DateTime(fy-1,7,1):new DateTime(fy,6,30);
                    if(new[]{"long","short","month"}.Contains(format))return date.ToString(format=="long"?"d MMMM yyyy":format=="month"?"MMMM yyyy":"dd/MM/yyyy",System.Globalization.CultureInfo.InvariantCulture);
                }
            }
            bool displayed=format=="reported";
            if(displayed)format="thousands";
            if(key.StartsWith("heading:") && headings.TryGetValue(key.Substring(8),out d) && d.include){
                string value=format=="number"?d.number:format=="title"?d.title:format=="both"?((d.number??"")+" "+d.title).Trim():null;
                if(!String.IsNullOrWhiteSpace(value))return System.Web.HttpUtility.HtmlEncode(value);
            }
            if(amounts.TryGetValue(key,out pair)&&new[]{"dollars","thousands","millions"}.Contains(format)){
                decimal?[] raw;
                decimal? n=pair[period];
                bool rounded=false;
                if(!displayed&&exact!=null){
                    if(exact.TryGetValue(key,out raw)&&raw[period].HasValue)n=raw[period];
                    else rounded=format!="thousands"||m.Groups[4].Value!="0";
                }
                if(n.HasValue){
                    decimal v=n.Value*(format=="dollars"?1000m:format=="thousands"?1m:0.001m);
                    string suffix=rounded?" (rounded to thousands)":"";
                    string digits=rounded?(format=="millions"?"3":"0"):m.Groups[4].Value;
                    if(v==0)return "\u2013"+suffix;
                    return (v<0?"(":"")+(m.Index>0&&html[m.Index-1]=='$'?"":"$")+Math.Abs(v).ToString("N"+digits,System.Globalization.CultureInfo.InvariantCulture)+(v<0?")":"")+suffix;
                }
            }
            missing();return "[Missing reference]";
        });
    }
    internal static void Freeze(NORMReportingReview.View v,List<NORMReportingFramework.Disclosure> notes,string text,List<object> manifest){
        var blocks=NORMNarrativeBlocks.Load(v.Release);
        if(text.Length==0&&!blocks.Any(b=>(b.Html??"").Contains("[[NORM|")))return;
        var titles=new Dictionary<string,Item>();
        Action<string,string,string> add=(key,title,number)=>titles[key]=new Item{key=key,title=title,number=number,include=true};
        add("face:SOCI","Statement of Comprehensive Income","");
        add("face:SOFP","Statement of Financial Position","");
        add("face:SOCE","Statement of Changes in Equity","");
        add("face:SCF","Statement of Cash Flows","");
        add("overview","Overview","");
        add("assets","Property, plant and equipment movements","2.2A");
        int i=0;
        foreach(string title in new[]{"Financial performance","Financial position","People and relationships","Managing uncertainties","Other information"}){
            i++;add("section:"+i,title,i.ToString());
        }
        string[] codes={"1.1","1.2","2.1","2.2","2.3","2.4"};i=0;
        foreach(string title in new[]{"Expenses","Revenue and gains","Financial assets","Non-financial assets","Payables","Interest bearing liabilities"}){
            add("sub:"+codes[i],title,codes[i]);i++;
        }
        foreach(var d in notes.Where(x=>x.Required&&x.Code!="NI_IS_REV_INT"&&x.Code!="NI_IS_EXP_FIN"))add(d.Code,d.Title,d.NoteRef);
        foreach(var s in v.Schedules)add("MANUAL_"+s.Code,s.Layout.Title,s.Layout.Note);
        var profile=NORMReportingFramework.LoadProfile(v.Release);
        foreach(var topic in NORMReportingFramework.CapabilityDefinitions())
            if(profile.Requirements.ContainsKey(topic.Code)&&profile.Requirements[topic.Code])add("PROFILE_"+topic.Code,topic.Label,"");
        if(text.Length>0)foreach(var d in new JavaScriptSerializer().Deserialize<Layout>(text).items){
            if(titles.ContainsKey(d.key)||d.kind=="extra"||d.kind=="section"||d.kind=="sub"||d.key=="NI_IS_REV_INT"||d.key=="NI_IS_EXP_FIN")titles[d.key]=d;
        }
        foreach(var pair in titles.ToArray()){
            var item=pair.Value;
            Item target;
            if(!item.include&&!String.IsNullOrEmpty(item.replacement)&&titles.TryGetValue(item.replacement,out target)&&target.include)titles[pair.Key]=target;
            else if(!item.include&&(item.kind=="asset"||notes.Any(n=>n.Required&&n.Code==pair.Key&&n.Code!="NI_IS_REV_INT"&&n.Code!="NI_IS_EXP_FIN")||pair.Key.StartsWith("MANUAL_")))
                v.Judgement.Add("Excluded table · "+item.title+". Confirm the disclosure is covered elsewhere or is inapplicable.");
        }
        var resolved=new List<object>();
        foreach(var b in blocks){
            if((b.Kind=="Note"||b.Kind=="Schedule")&&(!titles.ContainsKey(b.Key)||!titles[b.Key].include))continue;
            string html=Resolve(b.Html,v.Amounts,titles,()=>v.Blockers.Add("Replace missing reference in "+(titles.ContainsKey(b.Key)?titles[b.Key].title:b.Key)),v.Year,v.Underlying);
            resolved.Add(new object[]{b.Id,b.Kind,b.Key,b.Placement,b.Sequence,html});
        }
        manifest.AddRange(new object[]{"Resolved disclosure text",resolved});
    }
    public sealed class Layout {
        public int year;
        public string wordTemplate,wordName;
        public Item[] items=new Item[0];
    }
    const string Filter="ConfigurationReleaseId=@r AND DisclosureCode='NORM_PUBLICATION' AND NarrativeType='Layout'";
    const string Read="SELECT TemplateText FROM dbo.tblNORM_NarrativeTemplate WHERE "+Filter+" AND IsDeactivated=0";
    // Presentation-only wording travels with a configuration. Original trial balances,
    // journal records, internal keys and submitted snapshots retain their source text.
    public static string Descriptions(int release){
        return Convert.ToString(NORMHelper.Scalar("SELECT TemplateText FROM dbo.tblNORM_NarrativeTemplate WHERE "+
            "ConfigurationReleaseId=@r AND DisclosureCode='NORM_PUBLICATION' AND NarrativeType='Descriptions' AND IsDeactivated=0",NORMHelper.P("@r",release)));
    }

    public static string Describe(string json,string descriptions){
        if(String.IsNullOrEmpty(descriptions))return json;
        var js=new JavaScriptSerializer{MaxJsonLength=Int32.MaxValue};
        var names=js.Deserialize<Dictionary<string,string>>(descriptions);
        // Match complete property values in serialised payloads only. Never replace substrings
        // in references, HTML, formulae, identifiers, ledger codes or numeric data.
        return System.Text.RegularExpressions.Regex.Replace(json,
            @"""(label|title|text|description|journalDescription|company)"":(""(?:[^""\\]|\\.)*"")",
            match=>{
                var value=match.Groups[2].Value;
                string label;
                if(!names.TryGetValue(js.Deserialize<string>(value).Trim(),out label))return match.Value;
                return match.Value.Substring(0,match.Value.Length-value.Length)+js.Serialize(label);
            });
    }

    public static string Load(int release){
        return Convert.ToString(NORMHelper.Scalar(Read,NORMHelper.P("@r",release)));
    }
    internal static Item[] Destinations(OleDbConnection c,OleDbTransaction t,int release){
        string text=c==null?Load(release):Convert.ToString(NORMHelper.Scalar(c,t,Read,NORMHelper.P("@r",release)));
        return text.Length==0?new Item[0]:new JavaScriptSerializer().Deserialize<Layout>(text).items;
    }
    public static object Payload(int release){
        string text=Load(release);
        return new {version=NORMCrypto.Sha256(text),layout=String.IsNullOrEmpty(text)?new Layout():new JavaScriptSerializer().Deserialize<Layout>(text)};
    }
    static void Check(bool ok,string message){
        if(!ok)throw new NORMMappingManagement.DraftAccountingException(message);
    }
    public static void Validate(Layout layout){
        Check(layout!=null && layout.items!=null && layout.items.Length<=300,"Check the publication list.");
        Check((layout.wordTemplate??"").Length<95000 && (layout.wordName??"").Length<=200,"Check Word template size and name.");
        var keys=new HashSet<string>();
        foreach(var d in layout.items){
            Check(d!=null && !String.IsNullOrWhiteSpace(d.key) && d.key.Length<=150 && keys.Add(d.key) && !String.IsNullOrWhiteSpace(d.title) && d.title.Length<=180 && (d.number??"").Length<=24 && d.order>=0 && d.order<=99999,"Check titles, numbering and sequence. Each entry needs its own position identifier.");
            CheckRows(d);
            Check(new[]{"section","sub","face","note","asset","extra","overview","topic"}.Contains(d.kind),"Unknown publication entry.");
        }
        foreach(var d in layout.items.Where(x=>!x.include && !String.IsNullOrEmpty(x.replacement)))
            Check(layout.items.Any(x=>x.include && x.key==d.replacement && new[]{"note","asset","extra"}.Contains(x.kind)),
                "Choose an included replacement or clear the replacement for "+d.title+".");
        foreach(var d in layout.items.Where(x=>!String.IsNullOrEmpty(x.parent))){
            var parent=layout.items.FirstOrDefault(x=>x.key==d.parent);
            Check(parent!=null && d.kind!="section" && d.kind!="face" && (parent.kind=="section" || ((parent.kind=="sub" || parent.kind=="topic") && d.kind!="sub" && d.kind!="topic")),"Place subheadings under sections and tables under a section or subheading.");
        }
    }
    public static void Save(OleDbConnection c,OleDbTransaction t,int release,int year,string version,string json){
        Check(!String.IsNullOrEmpty(json)&&json.Length<=250000,"Check the publication settings and table size.");
        var js=new JavaScriptSerializer();
        var layout=js.Deserialize<Layout>(json);
        Validate(layout);
        layout.year=year;
        string text=js.Serialize(layout);
        string old=Convert.ToString(NORMHelper.Scalar(c,t,Read,NORMHelper.P("@r",release)));
        Check(NORMCrypto.Sha256(old)==version,"The publication template changed. Reopen the current draft before editing.");
        if(text==old)return;
        if(old.Length>0)foreach(var previous in js.Deserialize<Layout>(old).items.Where(x=>x.kind=="extra")){
            if(layout.items.Any(x=>x.key==previous.key && x.kind=="extra"))continue;
            Check(!layout.items.Any(x=>x.replacement==previous.key || (x.rows??new Row[0]).Any(row=>
                (row.links??new string[0]).Any(link=>link.Contains(previous.key)))),
                "Remove the replacement or source link to "+previous.title+" first.");
            int used=Convert.ToInt32(NORMHelper.Scalar(c,t,
                "SELECT COUNT(*) FROM dbo.tblNORM_NarrativeBlock WHERE ConfigurationReleaseId=@r AND "+
                "(DestinationKey=@key OR CHARINDEX(@encoded,ContentHtml)>0 OR CHARINDEX(@raw,ContentHtml)>0)",
                NORMHelper.P("@r",release),NORMHelper.P("@key",previous.key),
                NORMHelper.P("@encoded",Uri.EscapeDataString(previous.key)),NORMHelper.P("@raw",previous.key)));
            Check(used==0,"Move text and replace references to "+previous.title+" before removing it.");
        }
        NORMHelper.Exec(c,t,String.IsNullOrEmpty(old)?
            "INSERT dbo.tblNORM_NarrativeTemplate(TemplateText,ConfigurationReleaseId,DisclosureCode,NarrativeType) VALUES(@text,@r,'NORM_PUBLICATION','Layout')":
            "UPDATE dbo.tblNORM_NarrativeTemplate SET TemplateText=@text WHERE "+Filter+" AND IsDeactivated=0",
            new OleDbParameter("@text",OleDbType.LongVarWChar,text.Length){Value=text},NORMHelper.P("@r",release));
        Check(Convert.ToString(NORMHelper.Scalar(c,t,Read,NORMHelper.P("@r",release)))==text,
            "Publication settings could not be verified. Check the table size and save again.");
        NORMHelper.Exec(c,t,"INSERT dbo.tblNORM_AuditEvent(EventCode,EntityType,EntityId,DetailText,PerformedBy) VALUES('LAYOUT','Publication',@r,@detail,@actor)",
            NORMHelper.P("@r",release.ToString()),NORMHelper.P("@detail",NORMCrypto.Sha256(text)),NORMHelper.P("@actor",NORMHelper.CurrentUserId()));
    }
}
