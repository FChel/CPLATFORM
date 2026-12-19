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
        public string key,title,number,parent,kind;
        public int order;
        public bool contents,include,page,suppress;
    }
    public sealed class Layout {
        public int year;
        public Item[] items=new Item[0];
    }
    const string Filter="ConfigurationReleaseId=@r AND DisclosureCode='NORM_PUBLICATION' AND NarrativeType='Layout'";
    const string Read="SELECT TemplateText FROM dbo.tblNORM_NarrativeTemplate WHERE "+Filter+" AND IsDeactivated=0";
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
        var keys=new HashSet<string>();
        foreach(var d in layout.items){
            Check(d!=null && !String.IsNullOrWhiteSpace(d.key) && d.key.Length<=150 && keys.Add(d.key) && !String.IsNullOrWhiteSpace(d.title) && d.title.Length<=180 && (d.number??"").Length<=24 && d.order>=0 && d.order<=99999,"Check titles, numbering and sequence. Each entry needs its own position identifier.");
            Check(new[]{"section","sub","face","note","asset","extra","overview","topic"}.Contains(d.kind),"Unknown publication entry.");
        }
        foreach(var d in layout.items.Where(x=>!String.IsNullOrEmpty(x.parent))){
            var parent=layout.items.FirstOrDefault(x=>x.key==d.parent);
            Check(parent!=null && d.kind!="section" && d.kind!="face" && (parent.kind=="section" || (parent.kind=="sub" && d.kind!="sub")),"Place subheadings under sections and tables under a section or subheading.");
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
        NORMHelper.Exec(c,t,String.IsNullOrEmpty(old)?
            "INSERT dbo.tblNORM_NarrativeTemplate(TemplateText,ConfigurationReleaseId,DisclosureCode,NarrativeType) VALUES(@text,@r,'NORM_PUBLICATION','Layout')":
            "UPDATE dbo.tblNORM_NarrativeTemplate SET TemplateText=@text WHERE "+Filter,
            new OleDbParameter("@text",OleDbType.LongVarWChar,text.Length){Value=text},NORMHelper.P("@r",release));
        NORMHelper.Exec(c,t,"INSERT dbo.tblNORM_AuditEvent(EventCode,EntityType,EntityId,DetailText,PerformedBy) VALUES('LAYOUT','Publication',@r,@detail,@actor)",
            NORMHelper.P("@r",release.ToString()),NORMHelper.P("@detail",NORMCrypto.Sha256(text)),NORMHelper.P("@actor",NORMHelper.CurrentUserId()));
    }
}
