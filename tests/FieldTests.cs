using System;
using System.IO;
using System.Xml;
using System.Reflection;
using SwissAcademic.Citavi;
public class FieldTests {
 static int count=0; static string dir;
 static void Pass(string s){count++;Console.WriteLine("PASS "+s);}
 static void Eq(string a,string b){if(a!=b)throw new Exception(a+" != "+b);}
 static void Reject(Action a,string label){try{a();}catch{Pass(label);return;}throw new Exception("Expected rejection: "+label);}
 static XmlElement Batch(Reference r,params string[] fields){
  var d=new XmlDocument();d.LoadXml("<command/>");var c=d.DocumentElement;
  c.SetAttribute("projectPath","test");c.SetAttribute("requestId",Guid.NewGuid().ToString("N"));
  for(int i=0;i<fields.Length;i+=3){var x=d.CreateElement("change");x.SetAttribute("id",r.Id.ToString());x.SetAttribute("field",fields[i]);var e=d.CreateElement("expected");e.InnerText=fields[i+1];x.AppendChild(e);var v=d.CreateElement("value");v.InnerText=fields[i+2];x.AppendChild(v);c.AppendChild(x);}
  return c;
 }
 static string Apply(Project p,XmlElement c,bool writes){var d=new XmlDocument();d.LoadXml("<result/>");string path=Path.Combine(dir,Guid.NewGuid().ToString("N")+".xml");CitaviMacro.ApplyBatch(p,c,d.DocumentElement,writes,path);return path;}
 public static int Main(string[] args){
  AppDomain.CurrentDomain.AssemblyResolve+=delegate(object s,ResolveEventArgs e){var p=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,new AssemblyName(e.Name).Name+".dll");return File.Exists(p)?Assembly.LoadFrom(p):null;};
  try{return Run(args);}catch(Exception ex){Console.WriteLine(ex);return 1;}
 }
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 static int Run(string[] args){
  dir=args[0];Directory.CreateDirectory(dir);var p=TestSdkIsolation.CreateProject();var r=new Reference(p,ReferenceType.Book,"Original");p.References.Add(r);
  Reject(delegate{CitaviMacro.CheckAllowed(p);},"falsches / nicht lokales Projekt gesperrt");
  var d=new XmlDocument();d.LoadXml("<command/>");var c=d.DocumentElement;c.SetAttribute("session","token");c.SetAttribute("projectKey","key");c.SetAttribute("projectName",CitaviMacro.AllowedName);c.SetAttribute("projectType","DesktopSQLite");c.SetAttribute("projectPath","path");c.SetAttribute("expiresUtc",DateTime.UtcNow.AddSeconds(60).ToString("o"));
  CitaviMacro.CheckEnvelope(c,"token","key","path");Pass("korrekte Sitzung und Identitaet");
  Reject(delegate{CitaviMacro.CheckEnvelope(c,"other","key","path");},"andere Sitzung gesperrt");
  Reject(delegate{CitaviMacro.CheckEnvelope(c,"token","cloud-key","path");},"anderer Projekt-Key gesperrt");
  Reject(delegate{CitaviMacro.CheckEnvelope(c,"token","key","other-path");},"anderer Projektpfad gesperrt");
  c.SetAttribute("expiresUtc",DateTime.UtcNow.AddSeconds(-1).ToString("o"));Reject(delegate{CitaviMacro.CheckEnvelope(c,"token","key","path");},"abgelaufener Auftrag gesperrt");
  c.SetAttribute("expiresUtc",DateTime.UtcNow.AddSeconds(60).ToString("o"));c.SetAttribute("projectType","DesktopCloud");Reject(delegate{CitaviMacro.CheckEnvelope(c,"token","key","path");},"Cloud-Typ gesperrt");
  Reject(delegate{Apply(p,Batch(r,"Title","Original","Neu"),false);},"Schreibsperre");Eq(r.Title,"Original");
  Reject(delegate{Apply(p,Batch(r,"Title","Original","Neu","Year","falscher Altwert","2026"),true);},"gesamter Batch vorab auf Altwerte geprueft");Eq(r.Title,"Original");
  Reject(delegate{Apply(p,Batch(r,"Title","Original","Neu","Title","Original","Anders"),true);},"doppelte Felder gesperrt");Eq(r.Title,"Original");
  Reject(delegate{Apply(p,Batch(r,"ReferenceType","Book","Contribution"),true);},"ungetesteter Dokumenttypwechsel gesperrt");
  string path=Apply(p,Batch(r,"Title","Original","Ue & < Test","Year","","2026"),true);Eq(r.Title,"Ue & < Test");Eq(r.Year,"2026");
  var journal=CitaviMacro.LoadXml(path);Eq(journal.DocumentElement.GetAttribute("state"),"applied");Eq(journal.SelectSingleNode("//before").InnerText,"Original");Eq(journal.SelectSingleNode("//after").InnerText,r.Title);Pass("Mehrfeldauftrag und Sollwert-Journal");
  Apply(p,Batch(r,"Title",r.Title,"Original","Year","2026",""),true);Eq(r.Title,"Original");Eq(r.Year,"");Pass("Ruecknahme mit Altwertvergleich");
  string locked=Path.Combine(dir,"locked.xml");using(var fs=new FileStream(locked,FileMode.Create,FileAccess.ReadWrite,FileShare.None)){
   Reject(delegate{CitaviMacro.ApplyBatch(p,Batch(r,"Title","Original","Darf nicht schreiben"),d.CreateElement("result"),true,locked);},"Journalfehler verhindert Mutation");Eq(r.Title,"Original");
  }
  string interrupted=Path.Combine(dir,"interrupted.xml");
  Reject(delegate{CitaviMacro.ApplyBatchCore(p,Batch(r,"Title","Original","Vor Fehler","Year","","2026"),d.CreateElement("result"),true,interrupted,delegate(int n){if(n==1)throw new Exception("Absichtlicher Abbruch nach dem ersten Feld");});},"Abbruch nach Teilmutation wird gemeldet");
  Eq(r.Title,"Original");Eq(r.Year,"");Eq(CitaviMacro.LoadXml(interrupted).DocumentElement.GetAttribute("state"),"rolled-back");Pass("Teilmutation zurueckgenommen und Journal bestaetigt");
  Eq(CitaviMacro.LoadXml(interrupted).SelectSingleNode("//change[@field='Year']").Attributes["rollback"].Value,"not-mutated");Pass("V91-07 guard failure before a field is not journaled as rollback failure");
  // Exercise the same undo entry point used by live requests.
  var applied=Apply(p,Batch(r,"Title","Original","Undo-Test"),true);
  var appliedId=Path.GetFileNameWithoutExtension(applied);File.Move(applied,Path.Combine(dir,appliedId+".journal.xml"));
  var source=CitaviMacro.LoadXml(Path.Combine(dir,appliedId+".journal.xml"));source.DocumentElement.SetAttribute("projectPath",CitaviMacro.ProjectPath(p));source.DocumentElement.SetAttribute("requestId",appliedId);CitaviMacro.AtomicSave(source,Path.Combine(dir,appliedId+".journal.xml"));
  var undo=Batch(r);undo.SetAttribute("undoRequestId",appliedId);
  try {typeof(CitaviMacro).GetMethod("Undo",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{p,undo,d.CreateElement("result"),true,dir,Path.Combine(dir,"undo.xml")});}catch(TargetInvocationException ex){throw ex.InnerException;}
  Eq(r.Title,"Original");Pass("echter Undo-Befehl stellt Altwert wieder her");
  int customFieldEvents=0;bool customFieldSenderMatches=true;var customFieldValues=new System.Collections.Generic.List<string>();
  System.ComponentModel.PropertyChangedEventHandler customFieldHandler=delegate(object sender,System.ComponentModel.PropertyChangedEventArgs eventArgs){if(eventArgs.PropertyName=="CustomField2"){customFieldEvents++;customFieldSenderMatches=customFieldSenderMatches&&Object.ReferenceEquals(sender,r);customFieldValues.Add(r.CustomField2??"");}};
  r.PropertyChanged+=customFieldHandler;
  var emptyFieldApplied=Apply(p,Batch(r,"CustomField2","","Synthetic prior case marker"),true);
  var emptyFieldId=Guid.NewGuid().ToString("N");var emptyFieldSource=Path.Combine(dir,emptyFieldId+".journal.xml");
  File.Move(emptyFieldApplied,emptyFieldSource);var emptyFieldJournal=CitaviMacro.LoadXml(emptyFieldSource);
  emptyFieldJournal.DocumentElement.SetAttribute("projectPath",CitaviMacro.ProjectPath(p));emptyFieldJournal.DocumentElement.SetAttribute("requestId",emptyFieldId);CitaviMacro.AtomicSave(emptyFieldJournal,emptyFieldSource);
  var emptyFieldUndo=Batch(r);emptyFieldUndo.SetAttribute("undoRequestId",emptyFieldId);var emptyFieldUndoPath=Path.Combine(dir,"empty-field-undo.xml");
  try{typeof(CitaviMacro).GetMethod("Undo",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{p,emptyFieldUndo,d.CreateElement("result"),true,dir,emptyFieldUndoPath});}catch(TargetInvocationException ex){throw ex.InnerException;}
  Eq(r.CustomField2??"","");Pass("G4 empty CustomField2 restored by actual Undo in volatile SDK; no cloud durability claim");
  var emptyFieldResult=CitaviMacro.LoadXml(emptyFieldUndoPath).DocumentElement;
  Eq(emptyFieldResult.GetAttribute("state"),"applied");Eq(emptyFieldResult.SelectSingleNode("change/after").InnerText,"");Eq(emptyFieldResult.SelectSingleNode("change/actual").InnerText,"");Pass("G4 empty undo target and actual value retained in applied journal");
  r.PropertyChanged-=customFieldHandler;
  if(customFieldEvents!=2||!customFieldSenderMatches)throw new Exception("SDK CustomField2 event subscription did not observe both setter operations on the same reference");Pass("G4 actual volatile SDK emits CustomField2 PropertyChanged for apply and empty undo");
  Eq(customFieldValues[0],"Synthetic prior case marker");Eq(customFieldValues[1],"");Pass("G4 actual SDK change notifications expose marker then empty value without cloud save");
  string whitespace=Path.Combine(dir,"whitespace.request.xml");File.WriteAllText(whitespace,"<command projectPath='test'><change id='"+r.Id+"' field='Subtitle'><expected></expected><value>   </value></change></command>");
  var whitespaceCommand=CitaviMacro.LoadXml(whitespace).DocumentElement;Eq(whitespaceCommand.SelectSingleNode("change/value").InnerText,"   ");
  Reject(delegate{Apply(p,whitespaceCommand,true);},"CR09 whitespace-only request rejected rather than silently cleared");Eq(r.Subtitle,"");
  string emptyJournal=Apply(p,Batch(r,"Subtitle","","Filled"),true);var exact=CitaviMacro.LoadXml(emptyJournal);Eq(exact.DocumentElement.SelectSingleNode("change/before").InnerText,"");
  if(File.ReadAllText(emptyJournal).Contains("\n"))throw new Exception("Journal indented empty scalar");Pass("CR09 empty journal value is exactly empty without formatting whitespace");
  string immutable=File.ReadAllText(emptyJournal);Reject(delegate{CitaviMacro.ApplyBatch(p,Batch(r,"Year","","1900"),d.CreateElement("result"),true,emptyJournal);},"CR10 existing journal path rejected before mutation");Eq(r.Year,"");Eq(File.ReadAllText(emptyJournal),immutable);Pass("CR10 first journal and SDK values preserved");
  var roundtrip=new XmlDocument();roundtrip.LoadXml("<value/>");roundtrip.DocumentElement.InnerText="First\r\nSecond & <third>";string roundtripPath=Path.Combine(dir,"roundtrip.xml");CitaviMacro.AtomicSave(roundtrip,roundtripPath);Eq(CitaviMacro.LoadXml(roundtripPath).DocumentElement.InnerText,roundtrip.DocumentElement.InnerText);Pass("CR09 CRLF text survives XML save and load exactly");
  Reject(delegate{Apply(p,Batch(r,"Subtitle","Filled","bad\uFFFDtext"),true);},"CR01 replacement character rejected by macro as defence in depth");Eq(r.Subtitle,"Filled");
  string lockedAtomic=Path.Combine(dir,"locked-atomic.xml");using(var fs=new FileStream(lockedAtomic,FileMode.Create,FileAccess.ReadWrite,FileShare.None)){Reject(delegate{CitaviMacro.AtomicSave(roundtrip,lockedAtomic);},"CR15 atomic replacement failure reported");}
  if(Directory.GetFiles(dir,"locked-atomic.xml.*.tmp").Length!=0)throw new Exception("AtomicSave leaked owned temp file");Pass("CR15 owned temp file removed after atomic-save failure");
  // Normal SDK setters sanitize some invalid text. Seed legacy data only in this
  // volatile synthetic fixture, modelling already-stored damage without weakening production.
  foreach(string damaged in new[]{"legacy\uFFFD","   ","legacy\u0001","legacy\uD800"}){
   var data=typeof(Reference).GetField("_valueData",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(r);data.GetType().GetField("_customField2",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(data,damaged);Eq(r.CustomField2,damaged);
   var repair=Batch(r,"CustomField2","","Clean");CitaviMacro.WriteScalar((XmlElement)repair.SelectSingleNode("change/expected"),damaged);
   string repaired=Apply(p,repair,true);Eq(r.CustomField2,"Clean");var repairedJournal=CitaviMacro.LoadXml(repaired).DocumentElement;
   Eq(CitaviMacro.ReadScalar((XmlElement)repairedJournal.SelectSingleNode("change/before")),damaged);Eq(repairedJournal.SelectSingleNode("change").Attributes["undoOriginalAllowed"].Value,"false");Pass("N8-05 damaged prior UTF16 value repaired and journalled exactly "+CitaviMacro.EncodeOldValue(damaged));
  }
  var invalidEncoded=Batch(r,"CustomField2","Clean","New");var invalidOld=(XmlElement)invalidEncoded.SelectSingleNode("change/expected");invalidOld.SetAttribute("encoding","base64-utf16le");invalidOld.InnerText="AQ==";Reject(delegate{Apply(p,invalidEncoded,true);},"N8-05 odd-length encoded prior value rejected");Eq(r.CustomField2,"Clean");
  string prior="Old\u0001";var raw=typeof(Reference).GetField("_valueData",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(r);raw.GetType().GetField("_customField2",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(raw,prior);
  var rollbackRepair=Batch(r,"CustomField2","","Clean","Year","","2026");CitaviMacro.WriteScalar((XmlElement)rollbackRepair.SelectSingleNode("change/expected"),prior);
  string rollbackPath=Path.Combine(dir,"repair-rollback.xml");Reject(delegate{CitaviMacro.ApplyBatchCore(p,rollbackRepair,d.CreateElement("result"),true,rollbackPath,delegate(int n){if(n==1)throw new Exception("Synthetic failure after repair");});},"N8-05 repair partial failure is reported");
  // SDK may sanitize a corrupt value while compensating; never claim restoration then.
  string rollbackState=CitaviMacro.LoadXml(rollbackPath).DocumentElement.GetAttribute("state");
  if(r.CustomField2==prior){Eq(rollbackState,"rolled-back");}else{Eq(rollbackState,"rollback-failed");}
  Eq(CitaviMacro.ReadScalar((XmlElement)CitaviMacro.LoadXml(rollbackPath).SelectSingleNode("/journal/change/before")),prior);Pass("N8-05 rollback truthfully reports SDK sanitation and retains exact original");
  // A valid original may be restored even if an older writer damaged the applied value.
  string legacyId=Guid.NewGuid().ToString("N"),legacyBad="Old writer\uFFFD";raw.GetType().GetField("_customField2",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(raw,legacyBad);
  var legacy=new XmlDocument();legacy.LoadXml("<journal state='applied'><change field='CustomField2' verified='true'><before>Valid original</before><after/><actual/></change></journal>");var lr=legacy.DocumentElement;lr.SetAttribute("projectKey",p.Key??"");lr.SetAttribute("projectPath",CitaviMacro.ProjectPath(p));lr.SetAttribute("requestId",legacyId);var lc=(XmlElement)lr.SelectSingleNode("change");lc.SetAttribute("id",r.Id.ToString());CitaviMacro.WriteScalar(lc["after"],legacyBad);CitaviMacro.WriteScalar(lc["actual"],legacyBad);CitaviMacro.AtomicSave(legacy,Path.Combine(dir,legacyId+".journal.xml"));
  var legacyUndo=Batch(r);legacyUndo.SetAttribute("undoRequestId",legacyId);
  try{typeof(CitaviMacro).GetMethod("Undo",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{p,legacyUndo,d.CreateElement("result"),true,dir,Path.Combine(dir,"legacy-repair-undo.xml")});}catch(TargetInvocationException ex){throw ex.InnerException;}
  Eq(r.CustomField2,"Valid original");Pass("N8-05 undo can restore valid original against exact damaged applied value");
  // P1-5: Foreign value written to an already-mutated field before a subsequent field fails is preserved (never overwritten) and journaled as rollback-failed / foreign-value-preserved.
  r.Title="P15-Before";r.Year="2020";
  string foreignRollbackPath=Path.Combine(dir,"p15-foreign-rollback.xml");
  Reject(delegate{CitaviMacro.ApplyBatchCore(p,Batch(r,"Title","P15-Before","P15-Written","Year","2020","2026"),d.CreateElement("result"),true,foreignRollbackPath,delegate(int idx){if(idx==1){r.Title="Foreign-Concurrent-Edit";throw new Exception("Failure after foreign edit");}});},"P1-5 partial batch failure with foreign intermediate value reported");
  Eq(r.Title,"Foreign-Concurrent-Edit");Eq(r.Year,"2020");
  var foreignJournal=CitaviMacro.LoadXml(foreignRollbackPath).DocumentElement;
  Eq(foreignJournal.GetAttribute("state"),"rollback-failed");
  var titleChange=(XmlElement)foreignJournal.SelectSingleNode("change[@field='Title']");
  var yearChange=(XmlElement)foreignJournal.SelectSingleNode("change[@field='Year']");
  Eq(titleChange.GetAttribute("rollback"),"foreign-value-preserved");
  Eq(CitaviMacro.ReadScalar(titleChange["observedForeign"]),"Foreign-Concurrent-Edit");
  Eq(yearChange.GetAttribute("rollback"),"not-mutated");
  Pass("P1-5 foreign intermediate value preserved with rollback-failed and observedForeign");
  // P1-5: Drift detected immediately before Set(...) raises ALTWERTKONFLIKT before mutation and cleanly rolls back untouched prior field.
  r.Title="P15-DriftBefore";r.Year="2021";
  string driftRollbackPath=Path.Combine(dir,"p15-drift-before-set.xml");
  Reject(delegate{CitaviMacro.ApplyBatchCore(p,Batch(r,"Title","P15-DriftBefore","P15-Step1","Year","2021","2027"),d.CreateElement("result"),true,driftRollbackPath,delegate(int idx){if(idx==1){r.Year="2099";}});},"P1-5 pre-Set drift triggers ALTWERTKONFLIKT before mutating second field");
  Eq(r.Title,"P15-DriftBefore");Eq(r.Year,"2099");
  var driftJournal=CitaviMacro.LoadXml(driftRollbackPath).DocumentElement;
  Eq(driftJournal.GetAttribute("state"),"rolled-back");
  Eq(driftJournal.SelectSingleNode("change[@field='Title']").Attributes["rollback"].Value,"verified");
  Eq(driftJournal.SelectSingleNode("change[@field='Year']").Attributes["rollback"].Value,"not-mutated");
  Pass("P1-5 pre-Set drift preserves drifted second field and verifies rollback of first field");
  Eq(r.ShortTitle,r.BuildAutoShortTitle());Eq(r.ShortTitleUpdateType.ToString(),"Automatic");
  Pass("N15 the automatic short title follows the restored title and the foreign year");
  // N15: a short title that is neither the written nor the calculated one stays untouched.
  r.Title="N15-Before";r.Year="2021";string n15Path=Path.Combine(dir,"n15-foreign-short.xml");
  Reject(delegate{CitaviMacro.ApplyBatchCore(p,Batch(r,"Title","N15-Before","N15-Step1","Year","2021","2027"),d.CreateElement("result"),true,n15Path,delegate(int idx){if(idx==1){r.Year="2099";r.ShortTitle="N15-Foreign";}});},"N15 foreign short title");
  Eq(CitaviMacro.LoadXml(n15Path).DocumentElement.GetAttribute("state"),"rollback-failed");Eq(r.ShortTitle,"N15-Foreign");
  Pass("N15 foreign short title is not overwritten");
  // P1-C: Foreign third value directly on first readback after Set(...) is NEVER overwritten by rollback (preserved with foreign-value-preserved / rollback-failed).
  r.Title="P1C-Before";
  string p1cPath=Path.Combine(dir,"p1c-first-readback-foreign.xml");
  bool p1cInjected=false;
  System.ComponentModel.PropertyChangedEventHandler p1cHandler=delegate(object sender,System.ComponentModel.PropertyChangedEventArgs ea){
   if(!p1cInjected&&ea.PropertyName=="Title"&&r.Title=="P1C-Intended"){p1cInjected=true;r.Title="P1C-Third-Foreign-Value";}
  };
  r.PropertyChanged+=p1cHandler;
  try{
   Reject(delegate{CitaviMacro.ApplyBatch(p,Batch(r,"Title","P1C-Before","P1C-Intended"),d.CreateElement("result"),true,p1cPath);},"P1-C third foreign value on first readback triggers SOLLWERTABWEICHUNG");
  }finally{r.PropertyChanged-=p1cHandler;}
  Eq(r.Title,"P1C-Third-Foreign-Value");
  var p1cJournal=CitaviMacro.LoadXml(p1cPath).DocumentElement;
  Eq(p1cJournal.GetAttribute("state"),"rollback-failed");
  var p1cChange=(XmlElement)p1cJournal.SelectSingleNode("change[@field='Title']");
  Eq(p1cChange.GetAttribute("rollback"),"foreign-value-preserved");
  Eq(CitaviMacro.ReadScalar(p1cChange["observedForeign"]),"P1C-Third-Foreign-Value");
  Pass("P1-C foreign third value at first readback is preserved and journaled as foreign-value-preserved / rollback-failed");
  Console.WriteLine("RESULT "+count+" checks passed");return 0;
 }
}
