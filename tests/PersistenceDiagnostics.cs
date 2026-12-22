// Optional licensed UI probes for the marked disposable Synthetic.ctv6 only.
// Never included in the normal macro. No save is called by the persistence probe.
using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Windows.Forms;
using SwissAcademic.Citavi;
using SwissAcademic.Citavi.Shell;

public static class V8FixtureGuard {
 public static Project Check(){
  var shell=Program.ActiveProjectShell;var p=shell==null?null:shell.Project;CitaviMacro.CheckAllowed(p);
  if(p.Name!="Synthetic"||Path.GetFileName(CitaviMacro.ProjectPath(p))!="Synthetic.ctv6"||
     !File.Exists(Path.Combine(Path.GetDirectoryName(CitaviMacro.ProjectPath(p)),"DISPOSABLE-V8.txt"))||
     p.Engine.Projects.Count!=1||p.References.Count!=2||p.References.Any(x=>!x.Title.StartsWith("V8 Matrix ")))throw new Exception("Only the two-reference disposable fixture may run this probe; close other Citavi projects.");
  return p;
 }
}

public static class V8CloseDuringSaveDiagnostics {
 public static void Run(){
  Project p;try{p=V8FixtureGuard.Check();}catch(Exception ex){MessageBox.Show(ex.Message);return;}
  string report=Path.Combine(CitaviMacro.Root,"close-save-probe.xml"),arm=Path.Combine(CitaviMacro.Root,"close-save-arm.xml");
  var doc=new XmlDocument();doc.LoadXml("<closeSaveProbe state='waiting'/>");CitaviMacro.AtomicSave(doc,report);bool observed=false;
  ProjectSaveEventHandler handler=delegate {
   if(observed||!File.Exists(arm))return;
   var a=CitaviMacro.LoadXml(arm).DocumentElement;Guid sid,rid;
   if(!Guid.TryParseExact(a.GetAttribute("session"),"N",out sid)||!Guid.TryParseExact(a.GetAttribute("requestId"),"N",out rid))return;
   string folder=Path.Combine(CitaviMacro.Root,a.GetAttribute("session"));
   if(!File.Exists(Path.Combine(folder,a.GetAttribute("requestId")+".claimed.xml"))||File.Exists(Path.Combine(folder,a.GetAttribute("requestId")+".response.xml")))return;
   var form=Application.OpenForms.Cast<Form>().FirstOrDefault(x=>x.Text.StartsWith("Citavi-Bruecke v8 TEST"));if(form==null)return;
   Action check=delegate {
    observed=true;form.Close();
    doc.DocumentElement.SetAttribute("state",form.IsDisposed||!form.Visible?"failed":"passed");
    doc.DocumentElement.SetAttribute("closeAttemptedDuringSaving","true");doc.DocumentElement.SetAttribute("formRemainedOpen",(!form.IsDisposed&&form.Visible).ToString());
    doc.DocumentElement.SetAttribute("requestId",a.GetAttribute("requestId"));doc.DocumentElement.SetAttribute("projectPath",CitaviMacro.ProjectPath(p));CitaviMacro.AtomicSave(doc,report);
   };
   if(form.InvokeRequired)form.Invoke(check);else check();
  };
  p.Saving+=handler;try{CitaviMacro.StartBridge();}finally{p.Saving-=handler;}
 }
}

public static class V8PersistenceDiagnostics {
 public static void Run(bool hardCrash){
  Project project;try{project=V8FixtureGuard.Check();if(!File.Exists(Path.Combine(Path.GetDirectoryName(CitaviMacro.ProjectPath(project)),"PERSISTENCE-BASELINE.ctv6")))throw new Exception("Verified persistence baseline backup is missing.");}catch(Exception ex){MessageBox.Show(ex.Message);return;}
  string mode=hardCrash?"hard-crash":"normal-close";
  using(var form=new Form()){
   form.Text="V8 "+mode+" - DISPOSABLE Synthetic ONLY";form.Width=820;form.Height=310;
   var label=new Label{Left=15,Top=15,Width=770,Height=100,Text=CitaviMacro.ProjectPath(project)+"\nOnly this disposable project is loaded. No bridge save will be called.\n"+(hardCrash?"The explicit button below terminates THIS Citavi process after setting the test value.":"After setting the test value, close this window and then exit Citavi normally. Report any save prompt.")};form.Controls.Add(label);
   var confirm=new CheckBox{Left=15,Top=125,Width=770,Text=hardCrash?"Only Synthetic is open; deliberately terminate its Citavi process for this test":"Set an unsaved test value in Synthetic"};form.Controls.Add(confirm);
   var button=new Button{Left=15,Top=165,Width=750,Height=45,Text=hardCrash?"Set test value WITHOUT save, then HARD TERMINATE Citavi":"Set test value WITHOUT save"};form.Controls.Add(button);
   button.Click+=delegate {
    if(!confirm.Checked)return;
    try{
     V8FixtureGuard.Check();string reportPath=Path.Combine(CitaviMacro.Root,mode+"-probe.xml");if(File.Exists(reportPath))throw new Exception("Probe already recorded. Do not rerun or overwrite evidence.");
     var reference=project.References.Single(x=>x.Title=="V8 Matrix Baseline");string before=reference.CustomField2??"",marker="V8_UNSAVED_"+mode+"_"+Guid.NewGuid().ToString("N");
     string request=Guid.NewGuid().ToString("N"),folder=Path.Combine(CitaviMacro.Root,"persistence");Directory.CreateDirectory(folder);
     var log=new XmlDocument();log.LoadXml("<persistenceProbe/>");var e=log.DocumentElement;e.SetAttribute("mode",mode);e.SetAttribute("state","prepared");e.SetAttribute("projectPath",CitaviMacro.ProjectPath(project));e.SetAttribute("processId",System.Diagnostics.Process.GetCurrentProcess().Id.ToString());e.SetAttribute("referenceId",reference.Id.ToString());e.SetAttribute("field","CustomField2");e.SetAttribute("requestId",request);e.SetAttribute("utc",DateTime.UtcNow.ToString("o"));e.SetAttribute("saveCalled","false");
     foreach(var pair in new[]{new[]{"before",before},new[]{"testValue",marker}}){var value=log.CreateElement(pair[0]);value.InnerText=pair[1];e.AppendChild(value);}CitaviMacro.AtomicSave(log,reportPath);
     var d=new XmlDocument();d.LoadXml("<command/>");var c=d.DocumentElement;c.SetAttribute("requestId",request);c.SetAttribute("projectPath",CitaviMacro.ProjectPath(project));var change=d.CreateElement("change");change.SetAttribute("id",reference.Id.ToString());change.SetAttribute("field","CustomField2");var expected=d.CreateElement("expected");expected.InnerText=before;change.AppendChild(expected);var target=d.CreateElement("value");target.InnerText=marker;change.AppendChild(target);c.AppendChild(change);
     var result=d.CreateElement("result");CitaviMacro.ApplyBatch(project,c,result,true,Path.Combine(folder,request+".journal.xml"));if(reference.CustomField2!=marker)throw new Exception("Unsaved value not read back exactly");
     e.SetAttribute("state","value-set-no-save");e.SetAttribute("dirty",project.IsDirty.ToString());CitaviMacro.AtomicSave(log,reportPath);button.Enabled=false;confirm.Enabled=false;
     if(hardCrash){V8FixtureGuard.Check();System.Diagnostics.Process.GetCurrentProcess().Kill();}
     else label.Text="Test value set and read back; no SaveAsync called.\nClose this window, then exit Citavi normally.\nReport any save prompt.\n"+reportPath;
    }catch(Exception ex){label.Text="FAILED: "+ex.Message;}
   };
   form.ShowDialog();
  }
 }
}
