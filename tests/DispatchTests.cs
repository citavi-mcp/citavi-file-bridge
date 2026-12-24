using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Reflection;
using System.Threading.Tasks;
using SwissAcademic.Citavi;

// Exercises the exact claim/envelope/dispatch/reply function called by the timer.
// Only the UI's project-identity check and storage SaveAsync are synthetic seams.
public class DispatchTests {
 static int count;static string dir,session,token,key,projectPath,sources,attachments;static Project project;static bool writes=true,active=true;static int saves;
 static void Pass(string label){count++;Console.WriteLine("PASS "+label);}
 static XmlElement Command(string op){var d=new XmlDocument();d.LoadXml("<command/>");var c=d.DocumentElement;foreach(var pair in new[]{new[]{"operation",op},new[]{"requestId",Guid.NewGuid().ToString("N")},new[]{"session",token},new[]{"projectKey",key},new[]{"projectName",CitaviMacro.AllowedName},new[]{"projectPath",projectPath},new[]{"projectType","DesktopSQLite"},new[]{"expiresUtc",DateTime.UtcNow.AddSeconds(60).ToString("o")},new[]{"offset","0"},new[]{"limit","20"}})c.SetAttribute(pair[0],pair[1]);return c;}
 static string RequestPath(XmlElement c){return Path.Combine(session,c.GetAttribute("requestId")+".request.xml");}
 static XmlElement Send(XmlElement c){string path=RequestPath(c);CitaviMacro.AtomicSave(c.OwnerDocument,path);bool done=CitaviMacro.ProcessRequestCoreAsync(project,path,session,token,key,projectPath,writes,delegate{if(!active)throw new Exception("Synthetic active project changed");},delegate{saves++;return Task.FromResult(true);},sources,attachments).GetAwaiter().GetResult();if(!done)throw new Exception("Request not processed");return CitaviMacro.LoadXml(Path.Combine(session,c.GetAttribute("requestId")+".response.xml")).DocumentElement;}
 static void Ok(XmlElement r){if(r.GetAttribute("ok")!="true")throw new Exception(r.InnerText);}
 static void Fail(XmlElement r){if(r.GetAttribute("ok")!="false"||r["error"]==null)throw new Exception("Expected error reply");}
 static void SeedLegacy(Reference r,string value){var data=typeof(Reference).GetField("_valueData",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(r);data.GetType().GetField("_customField2",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(data,value);if(r.CustomField2!=value)throw new Exception("Synthetic legacy seed failed");}
 static void Change(XmlElement c,Reference r,string field,string before,string after){var e=c.OwnerDocument.CreateElement("change");e.SetAttribute("id",r.Id.ToString());e.SetAttribute("field",field);foreach(string name in new[]{"expected","value"}){var n=c.OwnerDocument.CreateElement(name);n.InnerText=name=="expected"?before:after;e.AppendChild(n);}c.AppendChild(e);}
 public static int Main(string[] args){AppDomain.CurrentDomain.AssemblyResolve+=delegate(object s,ResolveEventArgs e){string f=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,new AssemblyName(e.Name).Name+".dll");return File.Exists(f)?Assembly.LoadFrom(f):null;};try{return Run(args);}catch(Exception ex){Console.WriteLine(ex);return 1;}}
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 static int Run(string[] args){
  dir=args[0];token=Guid.NewGuid().ToString("N");session=Path.Combine(dir,"s");sources=Path.Combine(dir,"src");attachments=Path.Combine(dir,"att");foreach(string p in new[]{session,sources,attachments})Directory.CreateDirectory(p);
  project=TestSdkIsolation.CreateProject();key=project.Key??"";projectPath=CitaviMacro.AllowedPath;var reference=new Reference(project,ReferenceType.Book,"Synthetic dispatcher");project.References.Add(reference);
  var status=Command("status");Ok(Send(status));Pass("real dispatcher returns status with name attribute");
  var list=Send(Command("list"));Ok(list);if(list.SelectNodes("reference").Count!=1)throw new Exception("list incomplete");Pass("real dispatcher lists SDK reference");
  foreach(string damagedTitle in new[]{"Title\u0001", "Title\uD800", "Title\uFFFD", "   "}) {
   var titleData=typeof(Reference).GetField("_valueData",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(reference);
   titleData.GetType().GetField("_title",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(titleData,damagedTitle);
   if(reference.Title!=damagedTitle)throw new Exception("Synthetic title seed failed");
   var titleReply=Send(Command("list"));Ok(titleReply);var titleNode=(XmlElement)titleReply.SelectSingleNode("reference");
   if(CitaviMacro.ReadScalar(titleNode)!=damagedTitle)throw new Exception("List lost damaged title");
   var afterTitle=Send(Command("status"));Ok(afterTitle);
   Pass("MCP R04 damaged list title is lossless and dispatcher remains available "+CitaviMacro.EncodeOldValue(damagedTitle));
  }
  reference.Title="Synthetic dispatcher";
  var read=Command("get-field");read.SetAttribute("id",reference.Id.ToString());read.SetAttribute("field","Title");if(Send(read).InnerText!=reference.Title)throw new Exception("wrong field");Pass("real dispatcher reads field");
  var bad=Command("apply-batch");Change(bad,reference,"Title",reference.Title,"WRONG");bad.SetAttribute("session","wrong");Fail(Send(bad));if(reference.Title!="Synthetic dispatcher")throw new Exception("identity bypass");Pass("wrong envelope rejected before mutation");
  var expired=Command("status");expired.SetAttribute("expiresUtc",DateTime.UtcNow.AddSeconds(-1).ToString("o"));Fail(Send(expired));Pass("expired command rejected by real envelope guard");
  active=false;Fail(Send(Command("status")));active=true;Pass("active-project guard failure produces error reply");
  writes=false;var blocked=Command("apply-batch");Change(blocked,reference,"Title",reference.Title,"WRONG");Fail(Send(blocked));writes=true;Pass("dispatcher enforces write lock");
  var conflict=Command("apply-batch");Change(conflict,reference,"Title","wrong old value","WRONG");Fail(Send(conflict));if(reference.Title!="Synthetic dispatcher")throw new Exception("conflict changed data");Pass("field conflict leaves SDK reference unchanged");
  var batch=Command("apply-batch");Change(batch,reference,"CustomField2","","Prüfung & <ok>");Ok(Send(batch));if(reference.CustomField2!="Prüfung & <ok>")throw new Exception("encoding changed");Pass("real dispatcher applies Unicode XML field value");
  string batchId=batch.GetAttribute("requestId");var undo=Command("undo");undo.SetAttribute("undoRequestId",batchId);Ok(Send(undo));if(reference.CustomField2!="")throw new Exception("undo failed");Pass("real dispatcher undo restores empty value");
  var save=Send(Command("save"));Ok(save);if(save.GetAttribute("saved")!="true"||saves!=1)throw new Exception("save not awaited");Pass("dispatcher awaits synthetic save callback");
  var snap=Send(Command("snapshot"));Ok(snap);if(!File.Exists(snap.GetAttribute("file")))throw new Exception("snapshot absent");Pass("real dispatcher exports SDK snapshot");
  var unknown=Command("unsupported");Fail(Send(unknown));Pass("unknown operation produces bounded error response");
  string journal=Path.Combine(session,batchId+".journal.xml"),response=Path.Combine(session,batchId+".response.xml");string oldJournal=File.ReadAllText(journal),oldReply=File.ReadAllText(response);
  var duplicate=Command("apply-batch");duplicate.SetAttribute("requestId",batchId);Change(duplicate,reference,"Year","","1900");string replay=RequestPath(duplicate);CitaviMacro.AtomicSave(duplicate.OwnerDocument,replay);
  if(CitaviMacro.ProcessRequestCoreAsync(project,replay,session,token,key,projectPath,true,delegate{},delegate{return Task.FromResult(true);},sources,attachments).GetAwaiter().GetResult())throw new Exception("Replay executed");
  if(File.ReadAllText(journal)!=oldJournal||File.ReadAllText(response)!=oldReply||reference.Year!="")throw new Exception("Replay overwrote evidence");Pass("reused request ID quarantined without overwriting journal or response");
  if(Directory.GetFiles(session,batchId+".duplicate.*.xml").Length!=1)throw new Exception("Replay missing");Pass("replayed command retained as explicit duplicate evidence");
  string duplicateReceipt=Directory.GetFiles(session,"*.duplicate-result.xml").Single();var receipt=CitaviMacro.LoadXml(duplicateReceipt).DocumentElement;
  if(receipt.GetAttribute("outcome")!="not-executed-duplicate"||receipt.GetAttribute("requestId")!=batchId)throw new Exception("Missing explicit nonexecution receipt");Pass("duplicate quarantine has separate unambiguous nonexecution receipt");
  var attemptDuplicate=Command("apply-batch");attemptDuplicate.SetAttribute("requestId",batchId);string attemptId=Guid.NewGuid().ToString("N");attemptDuplicate.SetAttribute("attemptId",attemptId);string attemptPath=RequestPath(attemptDuplicate);CitaviMacro.AtomicSave(attemptDuplicate.OwnerDocument,attemptPath);
  bool dupCb=false,dupSucceeded=true;string dupOp=null;
  CitaviMacro.ProcessRequestCoreAsync(project,attemptPath,session,token,key,projectPath,true,delegate{},delegate{return Task.FromResult(true);},sources,attachments,null,null,false,false,false,delegate(string op,bool ok){dupCb=true;dupOp=op;dupSucceeded=ok;}).GetAwaiter().GetResult();
  receipt=CitaviMacro.LoadXml(Path.Combine(session,attemptId+".duplicate-result.xml")).DocumentElement;
  using(var cb=new System.Windows.Forms.CheckBox()){cb.Checked=true;if(dupCb)CitaviMacro.ResetWritePermission(cb,dupOp,dupSucceeded);if(!dupCb||dupSucceeded||cb.Checked)throw new Exception("Duplicate quarantine did not reset write checkbox");}
  if(receipt.GetAttribute("attemptId")!=attemptId||File.ReadAllText(response)!=oldReply||File.ReadAllText(journal)!=oldJournal)throw new Exception("Attempt duplicate overwrote old result");Pass("duplicate receipt binds fresh attempt, resets write checkbox, and preserves prior result");
  SeedLegacy(reference,"bad\u0001\uFFFD");read=Command("get-field");read.SetAttribute("id",reference.Id.ToString());read.SetAttribute("field","CustomField2");var damagedRead=Send(read);Ok(damagedRead);
  if(damagedRead.GetAttribute("encoding")!="base64-utf16le"||CitaviMacro.ReadScalar(damagedRead)!=reference.CustomField2)throw new Exception("Damaged read not exact");Pass("damaged legacy field returned as exact encoded scalar");
  var repair=Command("apply-batch");Change(repair,reference,"CustomField2","", "Repaired");CitaviMacro.WriteScalar((XmlElement)repair.SelectSingleNode("change/expected"),reference.CustomField2);var repairResult=Send(repair);Ok(repairResult);
  if(reference.CustomField2!="Repaired"||repairResult.SelectSingleNode("change").Attributes["undoOriginalAllowed"].Value!="false")throw new Exception("Repair not explicit");Pass("damaged expected repair uses encoded old value and strict new value");
  var blockedUndo=Command("undo");blockedUndo.SetAttribute("undoRequestId",repair.GetAttribute("requestId"));Fail(Send(blockedUndo));if(reference.CustomField2!="Repaired")throw new Exception("Undo reintroduced corrupt original");Pass("repair undo fails closed before reintroducing invalid new value");
  var cancel=Command("status");if(CitaviMacro.ProcessRequestCoreAsync(project,RequestPath(cancel),session,token,key,projectPath,true,delegate{},delegate{return Task.FromResult(true);},sources,attachments).GetAwaiter().GetResult())throw new Exception("Missing request processed");Pass("cancelled-before-claim command is benign");
  var malformed=Command("status");string malformedPath=RequestPath(malformed);File.WriteAllText(malformedPath,"<!DOCTYPE command [<!ENTITY x 'bad'>]><command>&x;</command>");if(!CitaviMacro.ProcessRequestCoreAsync(project,malformedPath,session,token,key,projectPath,true,delegate{},delegate{return Task.FromResult(true);},sources,attachments).GetAwaiter().GetResult())throw new Exception("DTD request absent");Fail(CitaviMacro.LoadXml(Path.Combine(session,malformed.GetAttribute("requestId")+".response.xml")).DocumentElement);Pass("DTD rejected with a real dispatcher error response");
  Console.WriteLine("RESULT "+count+" dispatcher checks passed");return 0;
 }
}
