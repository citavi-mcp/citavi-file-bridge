using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Reflection;
using System.Threading.Tasks;
using SwissAcademic.Citavi;

// Shared-core parity only: volatile SDK projects, injected attachment backend, no cloud calls.
class CloudImportTests {
 static int tests,guards,uploads;static string root,sources,pdf;static bool failBefore,failAfter;
 static void Check(bool ok,string name){if(!ok)throw new Exception(name);tests++;Console.WriteLine("PASS cloud import "+name);}
 static void Reject(Action action,string name){bool failed=false;try{action();}catch{failed=true;}Check(failed,name);}
 static XmlElement Result(){var d=new XmlDocument();d.LoadXml("<result/>");return d.DocumentElement;}
 static XmlElement Record(string title,bool withPdf=false,string type="Book",string existing=""){
  var d=new XmlDocument();d.LoadXml("<command><record/></command>");var c=d.DocumentElement;c.SetAttribute("projectPath","cloud:synthetic-import-tests");c.SetAttribute("requestId",Guid.NewGuid().ToString("N"));
  var r=c["record"];r.SetAttribute("type",type);if(existing!="")r.SetAttribute("existingId",existing);if(!withPdf)r.SetAttribute("metadataOnly","true");
  foreach(var pair in new[]{new[]{"Title",title},new[]{"Year","2026"},new[]{"Notes","Synthetic note"}}){var f=d.CreateElement("field");f.SetAttribute("name",pair[0]);f.InnerText=pair[1];r.AppendChild(f);}
  var person=d.CreateElement("author");person.SetAttribute("last","Matrixperson");person.SetAttribute("first","Test");r.AppendChild(person);
  if(withPdf){var f=d.CreateElement("file");f.SetAttribute("source",pdf);f.SetAttribute("sha256",CitaviPdfImport.Hash(pdf));r.AppendChild(f);}return c;
 }
 static Task Upload(Reference target,XmlElement file,XmlElement entry,Action before){
  uploads++;if(failBefore)throw new Exception("Synthetic pre-upload error");before();
  if(failAfter)throw new Exception("Synthetic failure after first SDK upload attempt");
  var location=target.Locations.Add(file.GetAttribute("source"),AttachmentAction.None,AttachmentNaming.Keep);
  entry.SetAttribute("locationId",location.Id.ToString());entry.SetAttribute("verified","true");return Task.FromResult(true);
 }
 static XmlElement Run(Project p,XmlElement c,bool cloud,string path,bool writes=true,Action guard=null){
  var result=Result();if(cloud)CitaviPdfImport.ExecuteCoreAsync(p,c,result,writes,path,sources,Path.Combine(root,"unused-cloud-copy"),null,null,Upload,guard??delegate{guards++;}).GetAwaiter().GetResult();
  else CitaviPdfImport.Execute(p,c,result,writes,path,sources,Path.Combine(root,"local-copy"),null);
  return result;
 }
 static string Journal(){return Path.Combine(root,Guid.NewGuid().ToString("N")+".import.xml");}
 public static int Main(string[] args){AppDomain.CurrentDomain.AssemblyResolve+=delegate(object s,ResolveEventArgs e){string p=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,new AssemblyName(e.Name).Name+".dll");return File.Exists(p)?Assembly.LoadFrom(p):null;};try{return Test(args);}catch(Exception ex){Console.WriteLine(ex);return 1;}}
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 static int Test(string[] args){
  root=Path.Combine(args[0],"cases");sources=Path.Combine(root,"sources");Directory.CreateDirectory(sources);pdf=Path.Combine(sources,"test.pdf");File.WriteAllText(pdf,"%PDF-1.4\nSYNTHETIC\n%%EOF");
  foreach(bool withPdf in new[]{false,true}){
   var local=TestSdkIsolation.CreateProject();var remote=TestSdkIsolation.CreateProject();var a=Run(local,Record("Parity "+withPdf,withPdf),false,Journal());var b=Run(remote,Record("Parity "+withPdf,withPdf),true,Journal());
   var x=local.References.Single();var y=remote.References.Single();
   Check(x.Title==y.Title&&CitaviMacro.Read(x,"Notes")==CitaviMacro.Read(y,"Notes")&&x.Year==y.Year&&x.Authors.Count==y.Authors.Count,"metadata and people parity "+withPdf);
   Check(a.GetAttribute("created")==b.GetAttribute("created")&&a.GetAttribute("attached")==b.GetAttribute("attached")&&a.GetAttribute("metadataAction")==b.GetAttribute("metadataAction"),"common result format parity "+withPdf);
   Check(b.GetAttribute("remoteVerified")=="false","no remote verification claim "+withPdf);
   Check(y.Locations.Count==(withPdf?1:0),"injected backend exact attachment count "+withPdf);
  }
  Check(guards>5&&!Directory.Exists(Path.Combine(root,"unused-cloud-copy")),"mandatory guards and no local cloud attachment directory");
  var p=TestSdkIsolation.CreateProject();string journal=Journal();Run(p,Record("Duplicate",true),true,journal);var prior=p.References.Single();int before=uploads;
  Reject(delegate{Run(p,Record("duplicate",true),true,Journal());},"title candidate prevents repeated new import");
  Check(p.References.Count==1&&uploads==before,"duplicate rejection precedes new SDK upload");
  Reject(delegate{Run(p,Record("Duplicate",true,"Book",prior.Id.ToString()),true,Journal());},"existing target same PDF receipt blocks repeated upload");
  Check(uploads==before,"receipt deduplication invokes no backend");
  var record=Record("Duplicate",false,"Book",prior.Id.ToString());record["record"].SelectSingleNode("field[@name='Year']").InnerText="2025";
  Reject(delegate{Run(p,record,true,Journal());},"existingId retains scalar assertion checks");
  foreach(bool cloud in new[]{false,true}){
   var fresh=TestSdkIsolation.CreateProject();Reject(delegate{Run(fresh,Record("Denied"),cloud,Journal(),false);},"writes disabled rejected "+cloud);Check(fresh.References.Count==0,"write rejection leaves project empty "+cloud);
   var bad=Record("No parent",false,"Contribution");Reject(delegate{Run(fresh,bad,cloud,Journal());},"contribution requires compatible parent "+cloud);
   bad=Record("Wrong hash",true);bad["record"]["file"].SetAttribute("sha256",new string('0',64));Reject(delegate{Run(fresh,bad,cloud,Journal());},"hash checked before metadata "+cloud);
   bad=Record("Duplicate PDF",true);bad["record"].AppendChild(bad["record"]["file"].CloneNode(true));Reject(delegate{Run(fresh,bad,cloud,Journal());},"duplicate PDF inputs rejected "+cloud);
   Check(fresh.References.Count==0&&fresh.Persons.Count==0,"invalid record parity leaves no metadata "+cloud);
  }
  p=TestSdkIsolation.CreateProject();failBefore=true;journal=Journal();Reject(delegate{Run(p,Record("Before SDK",true),true,journal);},"upload preparation failure reported");failBefore=false;
  Check(p.References.Count==0&&p.Persons.Count==0&&CitaviMacro.LoadXml(journal).DocumentElement.GetAttribute("state")=="rolled-back","pre-upload failure compensates new metadata");
  p=TestSdkIsolation.CreateProject();failAfter=true;journal=Journal();var result=Result();
  Reject(delegate{CitaviPdfImport.ExecuteCoreAsync(p,Record("After SDK",true),result,true,journal,sources,"unused",null,null,Upload,delegate{}).GetAwaiter().GetResult();},"post-attempt failure reported unknown");failAfter=false;
  Check(p.References.Count==1&&p.Persons.Count==1,"post-attempt failure retains all created metadata");
  Check(result.GetAttribute("outcome")=="unknown-after-sdk-attempt"&&CitaviMacro.LoadXml(journal).DocumentElement.GetAttribute("rollback")=="not-attempted-after-upload-start","unknown result and durable journal agree");
  var retained=p.References.Single();before=uploads;
  Reject(delegate{Run(p,Record("After SDK",true,"Book",retained.Id.ToString()),true,Journal());},"unknown receipt prevents duplicate PDF retry");Check(uploads==before,"unknown retry publishes no upload");
  p=TestSdkIsolation.CreateProject();var pending=new TaskCompletionSource<bool>();journal=Journal();result=Result();
  var running=CitaviPdfImport.ExecuteCoreAsync(p,Record("Delayed SDK",true),result,true,journal,sources,"unused",null,null,
    delegate(Reference t,XmlElement f,XmlElement e,Action start){start();return pending.Task;},delegate{});
  Check(!running.IsCompleted&&CitaviMacro.LoadXml(journal).DocumentElement.GetAttribute("state")=="prepared","unfinished upload is awaited without reporting success");
  pending.SetResult(true);running.GetAwaiter().GetResult();Check(CitaviMacro.LoadXml(journal).DocumentElement.GetAttribute("state")=="applied","same delayed upload completes without another publication");
  p=TestSdkIsolation.CreateProject();pending=new TaskCompletionSource<bool>();journal=Journal();result=Result();bool allowed=true;
  running=CitaviPdfImport.ExecuteCoreAsync(p,Record("Revoked during await",true),result,true,journal,sources,"unused",null,null,
    delegate(Reference t,XmlElement f,XmlElement e,Action start){start();return pending.Task;},delegate{if(!allowed)throw new Exception("Synthetic checkbox revoked");});
  allowed=false;pending.SetResult(true);Reject(delegate{running.GetAwaiter().GetResult();},"write permission checked again after asynchronous upload");
  Check(p.References.Count==1&&result.GetAttribute("outcome")=="unknown-after-sdk-attempt","revoked permission retains attempted objects without false rollback");
  p=TestSdkIsolation.CreateProject();var parent= new Reference(p,ReferenceType.BookEdited,"Synthetic parent");p.References.Add(parent);var contribution=Record("Contribution",false,"Contribution");
  var pe=contribution.OwnerDocument.CreateElement("parent");pe.SetAttribute("id",parent.Id.ToString());pe.SetAttribute("expectedTitle",parent.Title);pe.SetAttribute("expectedIsbn","");contribution["record"].AppendChild(pe);
  var response=Run(p,contribution,true,Journal());Check(p.References.Single(x=>x.Id.ToString()==response.GetAttribute("referenceId")).ParentReference==parent,"cloud shared core links contribution to asserted parent");
  p=TestSdkIsolation.CreateProject();Reject(delegate{Run(p,Record("Guard"),true,Journal(),true,delegate{throw new Exception("Denied guard");});},"guard denial before metadata");Check(p.References.Count==0,"guard denial unchanged SDK project");
  Reject(delegate{CitaviPdfImport.ExecuteCloudAsync(p,Record("Public API"),Result(),true,Journal(),sources,delegate{}).GetAwaiter().GetResult();},"public cloud adapter rejects local volatile project");
  Check(TestSdkIsolation.WebStoreRequests>0&&p.Engine.Settings.General.UserName=="CitaviBridgeSynthetic","SDK settings lookups intercepted by existing null test-store factory");
  Console.WriteLine("RESULT "+tests+" shared cloud import checks passed; injected backend only");return 0;
 }
}
