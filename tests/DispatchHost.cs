using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Reflection;
using System.Threading.Tasks;
using SwissAcademic.Citavi;

// Synthetic SDK process for real PowerShell-client / actual macro-dispatch integration.
// No real project is opened or saved. The UI guard and storage callback are explicit seams.
public class DispatchHost {
 public static int Main(string[] args){
  AppDomain.CurrentDomain.AssemblyResolve+=delegate(object s,ResolveEventArgs e){string f=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,new AssemblyName(e.Name).Name+".dll");return File.Exists(f)?Assembly.LoadFrom(f):null;};
  try{return Run(args);}catch(Exception ex){File.WriteAllText(Path.Combine(args[0],"host-error.txt"),ex.ToString());return 1;}
 }
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 static int Run(string[] args){
  string output=args[0],token=Guid.NewGuid().ToString("N"),session=Path.Combine(CitaviMacro.Root,token),attachments=Path.Combine(output,"a");
  foreach(string path in new[]{output,session,attachments,CitaviMacro.ImportSourceRoot})Directory.CreateDirectory(path);
  var project=TestSdkIsolation.CreateProject();string key=project.Key??"";
  var reference=new Reference(project,ReferenceType.Book,"Synthetic integration reference");project.References.Add(reference);
  // Seed legacy damage only in this volatile fixture: normal SDK setters sanitize it.
  var data=typeof(Reference).GetField("_valueData",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(reference);
  data.GetType().GetField("_customField2",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(data,"\u0001\uFFFD");
  var manifest=new XmlDocument();manifest.LoadXml("<bridge/>");var m=manifest.DocumentElement;
  foreach(var pair in new[]{new[]{"version","6"},new[]{"state","open"},new[]{"session",token},new[]{"directory",session},new[]{"projectKey",key},new[]{"projectName",CitaviMacro.AllowedName},new[]{"projectType","DesktopSQLite"},new[]{"projectPath",CitaviMacro.AllowedPath}})m.SetAttribute(pair[0],pair[1]);
  m.SetAttribute("attemptProtocol","1");
  CitaviMacro.AtomicSave(manifest,Path.Combine(session,"manifest.xml"));CitaviMacro.AtomicSave(manifest,Path.Combine(output,"ready.xml"));
  int handled=0,saves=0;var limit=DateTime.UtcNow.AddSeconds(110);
  while(DateTime.UtcNow<limit&&!File.Exists(Path.Combine(output,"stop"))){
   foreach(string path in Directory.GetFiles(session,"*.request.xml").OrderBy(x=>x)){
    if(CitaviMacro.ProcessRequestCoreAsync(project,path,session,token,key,CitaviMacro.AllowedPath,true,delegate{if(project.IsDisposed)throw new Exception("Synthetic project disposed");},async delegate{await Task.Delay(30);saves++;},CitaviMacro.ImportSourceRoot,attachments).GetAwaiter().GetResult())handled++;
   }
   System.Threading.Thread.Sleep(30);
  }
  m.SetAttribute("state","closed");m.SetAttribute("handled",handled.ToString());m.SetAttribute("syntheticSaveCalls",saves.ToString());
  CitaviMacro.AtomicSave(manifest,Path.Combine(session,"manifest.xml"));CitaviMacro.AtomicSave(manifest,Path.Combine(output,"finished.xml"));
  return File.Exists(Path.Combine(output,"stop"))?0:1;
 }
}
