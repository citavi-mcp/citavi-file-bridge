// Optional licensed Citavi UI diagnostic. Compile only into a configured disposable
// macro variant, never into the normal production macro. No original database allowed.
using System.Threading.Tasks;
using System.Linq;

public static class V8LiveMatrixDiagnostics {
 static SwissAcademic.Citavi.Project project;
 static string session,token,key,path,reportPath;
 static System.Xml.XmlDocument report;
 static void Check() {
  CitaviMacro.CheckAllowed(project);
  if(project.Name!="Synthetic" || System.IO.Path.GetFileName(path)!="Synthetic.ctv6" ||
     !System.IO.File.Exists(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path),"DISPOSABLE-V8.txt")) ||
     SwissAcademic.Citavi.Shell.Program.ActiveProjectShell==null ||
     !object.ReferenceEquals(project,SwissAcademic.Citavi.Shell.Program.ActiveProjectShell.Project))throw new System.Exception("Disposable fixture guard failed");
 }
 static System.Xml.XmlElement Element(string xml){var d=new System.Xml.XmlDocument();d.PreserveWhitespace=true;d.LoadXml(xml);return d.DocumentElement;}
 static void Pass(string name){var e=report.CreateElement("check");e.SetAttribute("name",name);e.SetAttribute("passed","true");report.DocumentElement.AppendChild(e);CitaviMacro.AtomicSave(report,reportPath);}
 static async Task<System.Xml.XmlElement> Send(string operation,System.Xml.XmlElement payload=null,string id=null,string field=null,string undo=null) {
  Check();var d=new System.Xml.XmlDocument();d.LoadXml("<command/>");var c=d.DocumentElement;
  string rid=System.Guid.NewGuid().ToString("N");
  foreach(var pair in new[]{new[]{"operation",operation},new[]{"requestId",rid},new[]{"session",token},new[]{"projectKey",key},new[]{"projectPath",path},new[]{"projectName",CitaviMacro.AllowedName},new[]{"projectType","DesktopSQLite"},new[]{"expiresUtc",System.DateTime.UtcNow.AddSeconds(90).ToString("o")},new[]{"id",id??""},new[]{"field",field??""},new[]{"undoRequestId",undo??""},new[]{"offset","0"},new[]{"limit","10"}})c.SetAttribute(pair[0],pair[1]);
  if(payload!=null)c.AppendChild(d.ImportNode(payload,true));
  string request=System.IO.Path.Combine(session,rid+".request.xml");CitaviMacro.AtomicSave(d,request);
  // No bridge window is open here. The guard above allows nothing but the disposable fixture, so the matrix answers itself.
  await CitaviMacro.ProcessRequestAsync(project,request,session,token,key,path,true,null,null,null,null,null,new WriteApproval(delegate{return Task.FromResult(true);}));
  var result=CitaviMacro.LoadXml(System.IO.Path.Combine(session,rid+".response.xml")).DocumentElement;
  if(result.GetAttribute("ok")!="true")throw new System.Exception("Live dispatch "+operation+": "+result.InnerText);
  return result;
 }
 static async Task Snapshot(string label){var result=await Send("snapshot");var e=report.CreateElement("snapshot");e.SetAttribute("label",label);e.SetAttribute("file",result.GetAttribute("file"));report.DocumentElement.AppendChild(e);CitaviMacro.AtomicSave(report,reportPath);}
 static string[] Ids<T>(System.Collections.Generic.IEnumerable<T> list,System.Func<T,string> id){return list.Select(id).OrderBy(x=>x).ToArray();}
 public static void Run(){
  var shell=SwissAcademic.Citavi.Shell.Program.ActiveProjectShell;project=shell==null?null:shell.Project;
  try{CitaviMacro.CheckAllowed(project);path=CitaviMacro.ProjectPath(project);Check();if(project.References.Count!=0)throw new System.Exception("Start requires the empty disposable fixture (0 references)");}
  catch(System.Exception ex){System.Windows.Forms.MessageBox.Show(ex.Message);return;}
  using(var form=new System.Windows.Forms.Form()){
   form.Text="V8 LIVE MATRIX - DISPOSABLE Synthetic ONLY";form.Width=760;form.Height=240;
   var label=new System.Windows.Forms.Label{Left=15,Top=15,Width=700,Height=130,Text="Running isolated saved-project checks..."};form.Controls.Add(label);
   bool busy=true;form.FormClosing+=delegate(object sender,System.Windows.Forms.FormClosingEventArgs e){if(busy)e.Cancel=true;};
   form.Shown+=async delegate{
    try{
     token=System.Guid.NewGuid().ToString("N");key=project.Key;session=System.IO.Path.Combine(CitaviMacro.Root,token);System.IO.Directory.CreateDirectory(session);
     reportPath=System.IO.Path.Combine(session,"live-matrix.xml");report=Element("<liveMatrix state='running'/>").OwnerDocument;
     report.DocumentElement.SetAttribute("projectPath",path);report.DocumentElement.SetAttribute("session",token);
     report.DocumentElement.SetAttribute("processId",System.Diagnostics.Process.GetCurrentProcess().Id.ToString());
     report.DocumentElement.SetAttribute("loadedProjects",project.Engine.Projects.Count.ToString());
     var pointer=Element("<matrixReport/>");pointer.SetAttribute("file",reportPath);CitaviMacro.AtomicSave(pointer.OwnerDocument,System.IO.Path.Combine(CitaviMacro.Root,"live-matrix-current.xml"));
     string attachmentRoot=System.IO.Path.GetFullPath(project.Addresses.AttachmentsFolderPath);
     string fixtureRoot=System.IO.Path.GetFullPath(System.IO.Path.GetDirectoryName(path)).TrimEnd('\\')+"\\";
     if(!attachmentRoot.StartsWith(fixtureRoot,System.StringComparison.OrdinalIgnoreCase))throw new System.Exception("Attachments are outside disposable fixture");
     using(var held=CitaviMacro.AcquireProjectLock(path)){
      await Snapshot("empty-baseline");Pass("production identity and snapshot");
      var created=await Send("import-record",Element("<record type='Book' metadataOnly='true'><field name='Title'>V8 Matrix Baseline</field><field name='Year'>2026</field></record>"));
      string rid=created.GetAttribute("referenceId");Pass("metadata import through production dispatcher");
      var change=Element("<change id='"+rid+"' field='CustomField2'><expected></expected><value>Prüfung Zürich &amp; &lt;Text&gt;</value></change>");
      var applied=await Send("apply-batch",change);var read=await Send("get-field",null,rid,"CustomField2");
      if(read.InnerText!="Prüfung Zürich & <Text>")throw new System.Exception("Exact Unicode read failed");
      await Send("undo",null,null,null,applied.GetAttribute("requestId"));read=await Send("get-field",null,rid,"CustomField2");if(read.InnerText!="")throw new System.Exception("Undo failed");Pass("Unicode mutation and empty-value undo");
      var cats=await Send("create-category-paths",Element("<path key='main'><segment>§ 1 Matrixprüfung</segment></path>"));
      var cat=project.AllCategories.Single(x=>x.Name=="§ 1 Matrixprüfung");string cid=cat.Id.ToString();
      await Send("assign-categories",Element("<assignment id='"+rid+"' title='V8 Matrix Baseline' expectedCategories=''><category id='"+cid+"'/></assignment>"));
      await Send("rename-categories",Element("<rename id='"+cid+"' expectedName='§ 1 Matrixprüfung' newName='§ 1 Geprüft'/>"));
      if(!project.References.Single(x=>x.Id.ToString()==rid).Categories.Contains(cat)||cat.Name!="§ 1 Geprüft")throw new System.Exception("Category result mismatch");Pass("category create assign rename retain IDs");
      string pdf=System.IO.Path.Combine(CitaviMacro.ImportSourceRoot,"matrix.pdf");
      var record=Element("<record type='Book'><field name='Title'>V8 Matrix PDF</field><field name='Year'>2026</field><file/></record>");
      record["file"].SetAttribute("source",pdf);record["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pdf));await Send("import-record",record);Pass("PDF import through production dispatcher");
      await Send("save");await Snapshot("before-injected-rollback");Pass("real SaveAsync confirmed");
      var beforeRefs=Ids(project.References,x=>x.Id.ToString());var beforePeople=Ids(project.Persons,x=>x.Id.ToString());var beforePubs=Ids(project.Publishers,x=>x.Id.ToString());var beforePeriodicals=Ids(project.Periodicals,x=>x.Id.ToString());var beforeFiles=System.IO.Directory.GetFiles(attachmentRoot).OrderBy(x=>x).ToArray();
      var command=Element("<command><record type='JournalArticle'><field name='Title'>V8 Rollback Journal Article</field><author last='V8Rollback' first='Person'/><publisher>V8Rollback Publisher</publisher><periodical>V8Rollback Periodical</periodical><file/></record></command>");
      string rollbackPdf=System.IO.Path.Combine(CitaviMacro.ImportSourceRoot,"matrix-rollback.pdf");
      command.SetAttribute("projectPath",path);command.SetAttribute("requestId",System.Guid.NewGuid().ToString("N"));command["record"]["file"].SetAttribute("source",rollbackPdf);command["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(rollbackPdf));
      string journal=System.IO.Path.Combine(session,command.GetAttribute("requestId")+".import.xml");bool injected=false;
      try{Check();CitaviPdfImport.Execute(project,command,Element("<result/>"),true,journal,CitaviMacro.ImportSourceRoot,attachmentRoot,delegate(int n){injected=true;throw new System.Exception("V8_INTENTIONAL_AFTER_COPY_FAILURE");});throw new System.Exception("Expected import failure missing");}
      catch(System.Exception ex){if(!injected||!ex.Message.Contains("V8_INTENTIONAL_AFTER_COPY_FAILURE"))throw;}
      if(CitaviMacro.LoadXml(journal).DocumentElement.GetAttribute("state")!="rolled-back"||!beforeRefs.SequenceEqual(Ids(project.References,x=>x.Id.ToString()))||!beforePeople.SequenceEqual(Ids(project.Persons,x=>x.Id.ToString()))||!beforePubs.SequenceEqual(Ids(project.Publishers,x=>x.Id.ToString()))||!beforePeriodicals.SequenceEqual(Ids(project.Periodicals,x=>x.Id.ToString()))||!beforeFiles.SequenceEqual(System.IO.Directory.GetFiles(attachmentRoot).OrderBy(x=>x)))throw new System.Exception("Import compensation differs from before state");
      var rollback=report.CreateElement("rollbackJournal");rollback.SetAttribute("file",journal);report.DocumentElement.AppendChild(rollback);Pass("injected import failure restores references metadata and owned files");
      var beforeCats=Ids(project.AllCategories,x=>x.Id.ToString());string cj=System.IO.Path.Combine(session,System.Guid.NewGuid().ToString("N")+".categories.xml");bool catInjected=false;
      try{CitaviChapterCategories.CreatePaths(project,Element("<command><path key='fail'><segment>V8 rollback parent</segment><segment>V8 rollback child</segment></path></command>"),Element("<result/>"),true,cj,delegate(int n){catInjected=true;throw new System.Exception("V8_CATEGORY_FAILURE");});throw new System.Exception("Expected category failure missing");}
      catch(System.Exception ex){if(!catInjected||!ex.Message.Contains("V8_CATEGORY_FAILURE"))throw;}
      if(!beforeCats.SequenceEqual(Ids(project.AllCategories,x=>x.Id.ToString())))throw new System.Exception("Category compensation differs");Pass("injected category failure restores tree");
      await Send("save");await Snapshot("after-rollback-saved");report.DocumentElement.SetAttribute("state","passed");report.DocumentElement.SetAttribute("referenceCount",project.References.Count.ToString());
     }
     CitaviMacro.AtomicSave(report,reportPath);label.Text="PASS. Saved live matrix completed.\n"+reportPath+"\n\nClose this window. Citavi and the disposable project remain open for reopen/persistence checks.";
    }catch(System.Exception ex){if(report!=null){report.DocumentElement.SetAttribute("state","failed");report.DocumentElement.SetAttribute("error",ex.ToString());CitaviMacro.AtomicSave(report,reportPath);}label.Text="FAILED: "+ex.Message+"\n"+reportPath;}
    finally{busy=false;}
   };
   form.ShowDialog();
  }
 }
}
