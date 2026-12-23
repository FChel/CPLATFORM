using System;
using System.IO;
class Check {
    static string Decide(NORMReportingReview.View view,string action){
        var method=typeof(NORMReportingReview).GetMethod("PackDecision",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
        try{return (string)method.Invoke(null,new object[]{view,action});}
        catch(System.Reflection.TargetInvocationException e){throw e.InnerException;}
    }
    static void Review(){
        string model="{\"statements\":[{\"rows\":[{\"label\":\"Imported wording\",\"code\":\"Imported wording\",\"reported\":42,\"sources\":[1],\"priorSources\":[2]}]}]}";
        string compact=NORMReportingReview.CompactBook(model);
        if(compact.Contains("ources")||!compact.Contains("\"reported\":42"))throw new Exception("Submitted display projection");
        string display=NORMPublication.Describe(compact,"{\"Imported wording\":\"Departmental wording\"}");
        if(!display.Contains("\"label\":\"Departmental wording\"")||!display.Contains("\"code\":\"Imported wording\"")||
           NORMPublication.Describe(compact,"")!=compact)throw new Exception("Configuration-scoped description");

        var v=new NORMReportingReview.View{Annual=true,Prepare=true,PackHash="one",PackState="Draft",History=new System.Collections.Generic.List<NORMReportingReview.Event>()};
        v.Blockers.Add("Missing cash");
        try{Decide(v,"Submit");throw new Exception("Missing source should block");}catch(NORMReportingReview.InputException){}
        v.Blockers.Clear();
        if(Decide(v,"Submit")!="Submitted")throw new Exception("Declaration");
        v.PackState="Prepared";
        v.History.Add(new NORMReportingReview.Event{Id=1,Check="PACK",Decision="Submitted",Hash="one",Detail=new NORMReportingReview.Detail{Book="first"}});
        try{Decide(v,"Accept");throw new Exception("Grant required");}catch(UnauthorizedAccessException){}
        v.Review=true;
        try{Decide(v,"Accept");throw new Exception("Independence required");}catch(UnauthorizedAccessException){}
        v.PackIndependent=true;
        v.History.Insert(0,new NORMReportingReview.Event{Id=2,Check="PACK",Decision="Raised"});
        try{Decide(v,"Accept");throw new Exception("Finding must block acceptance");}catch(NORMReportingReview.InputException){}
        v.History.Insert(0,new NORMReportingReview.Event{Id=3,Check="PACK",FindingId=2,Decision="Responded"});
        v.PackState="Draft";v.PackHash="two";
        if(Decide(v,"Submit")!="Submitted")throw new Exception("Resubmission");
        v.History.Insert(0,new NORMReportingReview.Event{Id=4,Check="PACK",Decision="Submitted",Hash="two",Detail=new NORMReportingReview.Detail{Book="second"}});
        v.PackState="Prepared";
        v.History.Insert(0,new NORMReportingReview.Event{Id=5,Check="PACK",FindingId=2,Decision="Closed"});
        if(Decide(v,"Accept")!="Accepted"||v.Approval!=null)throw new Exception("Separate approval");
        Console.WriteLine("Pack gates, review authority, response, resubmission and acceptance passed");
    }
    public static void Main(){
        Review();
        if(NORMDownloads.Name("DOOR",2025,"GL Mapping","","v 2",".xlsx")!="DOOR_FY2025_GL_Mapping_v_2.xlsx")throw new Exception("Filename");
        try {
            NORMHelper.RequireEntityAccess("AR08-ISOLATED");
            throw new Exception("Unauthorised entity access accepted");
        }catch(NORMHelper.EntityAccessDeniedException){}
        string text=File.ReadAllText("tools/tests/AR084/Suppliers.html");
        string clean=NORMNarrativeBlocks.Sanitize(text);
        if(clean!=NORMNarrativeBlocks.Sanitize(clean) || !clean.Contains("“") || !clean.Contains("<u>") || clean.Contains("style="))throw new Exception("Round trip");
        string policy="<p>Before</p><table><tbody><tr><th>Heading</th></tr><tr><td><strong>Asset</strong></td></tr></tbody></table><p>After</p>";
        if(NORMNarrativeBlocks.Sanitize(policy.Replace("<td>","<td onclick='x()'>"))!=policy)
            throw new Exception("Policy table sanitisation");
        string large=String.Concat(System.Linq.Enumerable.Repeat(clean,9));
        if(large.Length<=4000 || NORMNarrativeBlocks.Sanitize(large)!=large)throw new Exception("Long content");
        var p=new NORMAssets.Period{entries=new System.Collections.Generic.Dictionary<string,int[]>()};
        p.entries["closegross"]=new[]{440,142,2349};p.entries["closewip"]=new[]{0,0,347};p.entries["closeaccumulated"]=new[]{0,-3,-1067};
        foreach(var k in p.entries.Keys)p.rows[k]=Array.ConvertAll(p.entries[k],x=>(int?)x);
        p.rows["face"]=new int?[]{440,139,1629};
        NORMAssets.AdoptClosing(p,new[]{"Land","Buildings","Equipment"});
        if(p.issues.Count!=0||p.rows["closing"][2]!=1629)throw new Exception("adoption");
        p.rows["face"][2]=1628;NORMAssets.AdoptClosing(p,new[]{"Land","Buildings","Equipment"});
        if(p.issues.Count==0)throw new Exception("mismatch");
        var layout=new NORMPublication.Layout{items=new[]{new NORMPublication.Item{key="section:1",title="Expenses",kind="section"}}};
        NORMPublication.Validate(layout);
        layout.items[0].parent="section:1";
        try{NORMPublication.Validate(layout);throw new Exception("Cycle accepted");}catch(CPlatform.NORM.NORMMappingManagement.DraftAccountingException){}
        var sources=new System.Collections.Generic.Dictionary<string,decimal?[]>{{"asset:closing:3",new decimal?[]{2091,2208}}};
        var headings=new System.Collections.Generic.Dictionary<string,NORMPublication.Item>();
        bool missing=false;
        var rendered=NORMPublication.Resolve("[[NORM|asset%3Aclosing%3A3|dollars|0|0]] / [[NORM|asset%3Aclosing%3A3|millions|1|3]]",sources,headings,()=>missing=true);
        if(missing||rendered!="$2,091,000 / $2.208")throw new Exception(rendered);
        NORMPublication.Resolve("[[NORM|heading%3Aoff|title|0|0]]",sources,headings,()=>missing=true);
        if(!missing)throw new Exception("Missing heading");
        var raw=new System.Collections.Generic.Dictionary<string,decimal?[]>{{"inventory",new decimal?[]{388.486m,608.054m}}};
        sources["inventory"]=new decimal?[]{388,608};
        var date=NORMPublication.Resolve("[[NORM|date%3Aopen|long|1|0]] / [[NORM|inventory|dollars|0|0]]",sources,headings,()=>{throw new Exception("link");},2025,raw);
        if(date!="1 July 2023 / $388,486")throw new Exception(date);
        var excluded=new NORMPublication.Item{kind="note",title="Example",key="X",include=false};
        var linked=new NORMPublication.Row{kind="linked",links=new[]{"note:X"},label="Financial assets"};
        var table=new NORMPublication.Item{kind="extra",key="extra:test",title="Fair value",include=true,fairValue=true,rows=new[]{linked}};
        layout.items=new[]{excluded,table};layout.year=2025;
        try{NORMPublication.Validate(layout);throw new Exception("Unclassified fair value accepted");}catch(CPlatform.NORM.NORMMappingManagement.DraftAccountingException){}
        linked.classification="Level 2";linked.priorClass="Level 3";
        NORMPublication.Validate(layout);
        sources.Add("note:X",new decimal?[]{4,3});
        var issues=new System.Collections.Generic.List<string>();
        NORMPublication.CheckLinks(layout,sources,issues,2026);
        if(issues.Count!=1||!sources.ContainsKey("note:X"))throw new Exception("Excluded or rolled-forward table");
        Console.WriteLine("Filename, adopted balance, template, classification and snapshot reference checks passed");
        Console.WriteLine("Unicode and formatted narrative passed, "+large.Length+" characters");
    }
}