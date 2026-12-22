using System;using System.IO;using System.Xml;using System.Reflection;using SwissAcademic.Citavi;
class C5FieldTests {
 static string root;static int n;
 static void Check(bool x,string s){if(!x)throw new Exception(s);n++;Console.WriteLine("PASS C5 fields "+s);}
 static void Reject(Action f,string s){bool bad=false;try{f();}catch{bad=true;}Check(bad,s);}
 static XmlElement Batch(Reference r,string field,string value,string mode=null){var d=new XmlDocument();d.LoadXml("<command><change><expected/><value/></change></command>");var c=d.DocumentElement;c.SetAttribute("projectPath",CitaviMacro.ProjectPath(r.Project));c.SetAttribute("requestId",Guid.NewGuid().ToString("N"));var x=c["change"];x.SetAttribute("id",r.Id.ToString());x.SetAttribute("field",field);if(mode!=null)x.SetAttribute("expectedUpdateType",mode);CitaviMacro.WriteScalar(x["expected"],CitaviMacro.Read(r,field));x["value"].InnerText=value;return c;}
 static string Apply(Project p,XmlElement c){string id=c.GetAttribute("requestId"),f=Path.Combine(root,id+".journal.xml");CitaviMacro.ApplyBatch(p,c,c.OwnerDocument.CreateElement("result"),true,f);return f;}
 static void Undo(Project p,string journal){var d=new XmlDocument();d.LoadXml("<command/>");d.DocumentElement.SetAttribute("undoRequestId",Path.GetFileName(journal).Replace(".journal.xml",""));try{typeof(CitaviMacro).GetMethod("Undo",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{p,d.DocumentElement,d.CreateElement("result"),true,root,Path.Combine(root,Guid.NewGuid().ToString("N")+".journal.xml")});}catch(TargetInvocationException ex){throw ex.InnerException;}}
 public static int Main(string[] args){AppDomain.CurrentDomain.AssemblyResolve+=delegate(object s,ResolveEventArgs e){string p=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,new AssemblyName(e.Name).Name+".dll");return File.Exists(p)?Assembly.LoadFrom(p):null;};try{return Test(args);}catch(Exception e){Console.WriteLine(e);return 1;}}
 static int Test(string[] args){root=Path.Combine(args[0],"cases");Directory.CreateDirectory(root);var p=TestSdkIsolation.CreateProject();var r=p.References.Add(ReferenceType.Book);r.Title="Synthetic law source";
  var initialMode=r.CitationKeyUpdateType;Reject(delegate{Apply(p,Batch(r,"CitationKey","blocked",initialMode.ToString()));},"disabled global key setting rejected before mutation");Check(r.CitationKeyUpdateType==initialMode&&!p.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled,"global setting and mode remain unchanged");
  p.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled=true; // isolated in-memory engine only

  foreach(var pair in new[]{new[]{"Volume","12"},new[]{"Number","17. November 2026"},new[]{"OnlineAddress","https://example.org/article"},new[]{"TitleSupplement","Diss. Synthetic 2026"},new[]{"Doi","10.1234/synthetic"},new[]{"Isbn","978-3-16-148410-0"},new[]{"AccessDate","17.11.2026"}}){
   string before=CitaviMacro.Read(r,pair[0]);string path=Apply(p,Batch(r,pair[0],pair[1]));Check(CitaviMacro.Read(r,pair[0])==pair[1],pair[0]+" exact SDK readback");var j=CitaviMacro.LoadXml(path).DocumentElement;Check(j.GetAttribute("state")=="applied"&&j["change"]["before"].InnerText==before&&j["change"]["after"].InnerText==pair[1],pair[0]+" journal before/after");Undo(p,path);Check(CitaviMacro.Read(r,pair[0])==before,pair[0]+" undo exact");
  }
  foreach(var mode in new[]{UpdateType.Automatic,UpdateType.Manual}){
   r.CitationKeyUpdateType=UpdateType.Manual;r.CitationKey="old key";r.CitationKeyUpdateType=mode;string before=r.CitationKey??"";var c=Batch(r,"CitationKey","SyntheticKey2026",mode.ToString());string path=Apply(p,c);Check(r.CitationKey=="SyntheticKey2026"&&r.CitationKeyUpdateType==UpdateType.Manual,"manual key write from "+mode);r.Title="Changed title";Check(r.CitationKey=="SyntheticKey2026","key survives title change in manual mode "+mode);r.Title="Synthetic law source";Undo(p,path);Check(r.CitationKey==before&&r.CitationKeyUpdateType==mode,"undo restores value AND mode "+mode);
  }
  Reject(delegate{Apply(p,Batch(r,"CitationKey","bad"));},"key requires old mode assertion");var bad=Batch(r,"CitationKey","bad",r.CitationKeyUpdateType==UpdateType.Manual?"Automatic":"Manual");Reject(delegate{Apply(p,bad);},"stale mode rejected before mutation");
  bad=Batch(r,"CitationKey","bad",r.CitationKeyUpdateType.ToString());bad["change"].SetAttribute("restoreUpdateType","Automatic");Reject(delegate{Apply(p,bad);},"direct caller cannot force automatic key mode");
  bad=Batch(r,"CitationKey","bad",r.CitationKeyUpdateType.ToString());bad.AppendChild(bad.OwnerDocument.ImportNode(Batch(r,"Title","Other")["change"],true));Reject(delegate{Apply(p,bad);},"key separated from other fields for exact automatic undo");
  Reject(delegate{Apply(p,Batch(r,"ShortTitle","not approved"));},"ShortTitle remains outside approved scope");Reject(delegate{Apply(p,Batch(r,"Notes","not approved"));},"Notes remain outside approved scalar scope");
  foreach(var priorType in new[]{UpdateType.Automatic,UpdateType.Manual}){
   r.CitationKeyUpdateType=UpdateType.Manual;r.CitationKey="OldKeyBeforeNorm";r.CitationKeyUpdateType=priorType;
   var normCmd=Batch(r,"CitationKey"," SyntheticKey2026 ",priorType.ToString());
   string normJournal=Path.Combine(root,normCmd.GetAttribute("requestId")+".journal.xml");
   Reject(delegate{CitaviMacro.ApplyBatch(p,normCmd,normCmd.OwnerDocument.CreateElement("result"),true,normJournal);},"SDK key normalization is rejected "+priorType);
   var nj=CitaviMacro.LoadXml(normJournal).DocumentElement;
   Check(r.CitationKey=="SyntheticKey2026"&&nj.GetAttribute("state")=="rollback-failed"&&nj["change"].GetAttribute("rollback")=="foreign-value-preserved"&&CitaviMacro.ReadScalar(nj["change"]["observedForeign"])=="SyntheticKey2026","P1-C unconfirmed SDK normalized key value is preserved rather than blindly overwritten "+priorType);
   r.CitationKeyUpdateType=UpdateType.Manual;r.CitationKey="OldKeyBeforeNorm";r.CitationKeyUpdateType=priorType;
  }
  var keyCommand=Batch(r,"CitationKey","rollback-key",r.CitationKeyUpdateType.ToString());string prior=r.CitationKey;var priorMode=r.CitationKeyUpdateType;string f=Path.Combine(root,Guid.NewGuid().ToString("N")+".journal.xml");Reject(delegate{CitaviMacro.ApplyBatchCore(p,keyCommand,keyCommand.OwnerDocument.CreateElement("result"),true,f,delegate(int ignored){throw new Exception("synthetic guard failure");});},"key guard failure stops before mutation");Check(r.CitationKey==prior&&r.CitationKeyUpdateType==priorMode,"key guard failure preserves value and mode");
  // A-P1-2: UndoAtPath rejects journals whose requestId does not match undoRequestId.
  string origTitle=r.Title;var batch=Batch(r,"Title","RequestIdMismatchTarget");string goodJournal=Apply(p,batch);
  string mismatchId=Guid.NewGuid().ToString("N"),mismatchPath=Path.Combine(root,mismatchId+".journal.xml");
  File.Copy(goodJournal,mismatchPath);
  Reject(delegate{Undo(p,mismatchPath);},"undo rejects journal with mismatched requestId");Check(r.Title=="RequestIdMismatchTarget","mismatched requestId undo leaves reference unchanged");
  var missingReqDoc=CitaviMacro.LoadXml(mismatchPath);missingReqDoc.DocumentElement.RemoveAttribute("requestId");
  string missingReqId=Guid.NewGuid().ToString("N"),missingReqPath=Path.Combine(root,missingReqId+".journal.xml");
  CitaviMacro.AtomicSave(missingReqDoc,missingReqPath);
  Reject(delegate{Undo(p,missingReqPath);},"undo rejects journal without requestId");
  Undo(p,goodJournal);Check(r.Title==origTitle,"valid matching requestId undo still succeeds");
  // Regression 10.0-test9: Real Citavi 7 recalculates an automatic CitationKey when Undo restores Automatic from an empty prior value.
  r.CitationKeyUpdateType=UpdateType.Manual;r.CitationKey="C5_AutoRecalc_Test";
  string autoId=Guid.NewGuid().ToString("N"),autoJournalPath=Path.Combine(root,autoId+".journal.xml");
  var autoDoc=new XmlDocument();autoDoc.LoadXml("<journal state='applied'><change field='CitationKey' beforeUpdateType='Automatic' afterUpdateType='Manual' verified='true'><before></before><after>C5_AutoRecalc_Test</after><actual>C5_AutoRecalc_Test</actual></change></journal>");
  var ar=autoDoc.DocumentElement;ar.SetAttribute("projectKey",p.Key??"");ar.SetAttribute("projectName",CitaviMacro.AllowedName);ar.SetAttribute("projectPath",CitaviMacro.ProjectPath(p));ar.SetAttribute("requestId",autoId);ar["change"].SetAttribute("id",r.Id.ToString());
  CitaviMacro.AtomicSave(autoDoc,autoJournalPath);
  System.ComponentModel.PropertyChangedEventHandler autoGen=delegate(object s,System.ComponentModel.PropertyChangedEventArgs ea){if((ea.PropertyName=="CitationKeyUpdateType"||ea.PropertyName=="CitationKey")&&r.CitationKeyUpdateType==UpdateType.Automatic&&r.CitationKey!="Matrixperson01 2026"){var vd=typeof(Reference).GetField("_valueData",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(r);vd.GetType().GetField("_citationKey",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(vd,"Matrixperson01 2026");}};
  r.PropertyChanged+=autoGen;
  try{
   var undoCmd=Batch(r,"Title","x");undoCmd.RemoveAll();undoCmd.SetAttribute("operation","undo");undoCmd.SetAttribute("undoRequestId",autoId);undoCmd.SetAttribute("projectPath",CitaviMacro.ProjectPath(p));
   string autoUndoOut=Path.Combine(root,Guid.NewGuid().ToString("N")+".undo.xml");
   try{typeof(CitaviMacro).GetMethod("Undo",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{p,undoCmd,undoCmd.OwnerDocument.CreateElement("result"),true,root,autoUndoOut});}catch(TargetInvocationException ex){throw ex.InnerException;}
   var autoUndoJournal=CitaviMacro.LoadXml(autoUndoOut).DocumentElement;
   Check(r.CitationKeyUpdateType==UpdateType.Automatic&&r.CitationKey=="Matrixperson01 2026","10.0-test9 undo restores Automatic mode and retains Citavi recalculated key");
   Check(autoUndoJournal.GetAttribute("state")=="applied"&&autoUndoJournal["change"].GetAttribute("automaticRecalculated")=="true"&&autoUndoJournal["change"]["actual"].InnerText=="Matrixperson01 2026","10.0-test9 undo journal explicitly marks automaticRecalculated and records actual key");
  }finally{r.PropertyChanged-=autoGen;}
  // P1-5: Pre-Set CitationKeyUpdateType drift triggers ALTWERTKONFLIKT before mutation.
  r.CitationKeyUpdateType=UpdateType.Manual;r.CitationKey="P15KeyBefore";
  var keyDriftCmd=Batch(r,"CitationKey","P15KeyAfter","Manual");
  string keyDriftJournal=Path.Combine(root,Guid.NewGuid().ToString("N")+".journal.xml");
  Reject(delegate{CitaviMacro.ApplyBatchCore(p,keyDriftCmd,keyDriftCmd.OwnerDocument.CreateElement("result"),true,keyDriftJournal,delegate(int idx){if(idx==0){r.CitationKeyUpdateType=UpdateType.Automatic;}});},"P1-5 pre-Set CitationKeyUpdateType drift rejected with ALTWERTKONFLIKT");
  Check(r.CitationKeyUpdateType==UpdateType.Automatic&&r.CitationKey!="P15KeyAfter","P1-5 drifted CitationKeyUpdateType preserved without mutation");
  Console.WriteLine("C5 FIELD CHECKS="+n);return 0;
 }
}
