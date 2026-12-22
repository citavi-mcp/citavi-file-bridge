using System;using System.IO;using System.Reflection;using System.Security;using System.Security.Permissions;using SwissAcademic.Citavi;
public static class SdkIsolationTests {
 public static int Main(string[] args){
  AppDomain.CurrentDomain.AssemblyResolve+=delegate(object sender,ResolveEventArgs e){var f=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,new AssemblyName(e.Name).Name+".dll");return File.Exists(f)?Assembly.LoadFrom(f):null;};
  try{return Run();}catch(Exception e){Console.WriteLine(e);return 1;}
 }
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 static int Run(){
  var p=TestSdkIsolation.CreateProject();var c=p.Categories.Add("Synthetic");var r=new Reference(p,ReferenceType.Book,"Synthetic");p.References.Add(r);
  if(p.Engine.Settings.General.UserName!="CitaviBridgeSynthetic"||p.Categories.Count!=1)throw new Exception("Synthetic settings missing");Console.WriteLine("PASS SDK entities use explicit volatile in-memory settings and synthetic creator");
  var compression=p.Engine.Settings.General.PdfCompression;GC.KeepAlive(compression);
  if(TestSdkIsolation.WebStoreRequests<1)throw new Exception("Expected guarded web-store lookup not exercised");Console.WriteLine("PASS SDK settings web-store factory is intercepted by null test store");
  var other=TestSdkIsolation.CreateProject();other.Engine.Settings.General.UserName="Other synthetic";
  if(p.Engine.Settings.General.UserName!="CitaviBridgeSynthetic")throw new Exception("Settings leaked between volatile projects");Console.WriteLine("PASS synthetic settings are not shared between test projects");return 0;
 }
}
