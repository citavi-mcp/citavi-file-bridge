using System;using System.IO;using System.Xml;
class C5IdentityTests {
 static int n;static void Check(bool value,string label){if(!value)throw new Exception(label);n++;Console.WriteLine("PASS C5 identity "+label);}
 static CitaviMacro.Facts Good(){return new CitaviMacro.Facts{Name=CitaviMacro.ExpectedName,Type="DesktopCloud",CloudId="h"+new string('1',30),ConfiguredCloudId="h"+new string('1',30),Key="synthetic-key",Permission="Write",Count=55,Unsaved=0,Initialized=true,Dirty=false,SaveFaulted=false,FixtureReady=true};}
 public static int Main(string[] args){try{
  CitaviMacro.Validate(Good());Check(true,"cached synthetic facts accepted without accessing SDK project");
  Action<CitaviMacro.Facts>[] mutations={f=>f.Name="Original",f=>f.Type="DesktopSQLite",f=>f.CloudId="short",f=>f.ConfiguredCloudId="foreign",f=>f.Key="",f=>f.Permission="Read",f=>f.Dirty=true,f=>f.Unsaved=1,f=>f.SaveFaulted=true,f=>f.Initialized=false,f=>f.FixtureReady=false,f=>f.Count=1,f=>f.Count=2001};
  for(int i=0;i<mutations.Length;i++){var f=Good();mutations[i](f);bool bad=false;try{CitaviMacro.Validate(f);}catch{bad=true;}Check(bad,"invalid identity/cache/fixture case "+i);}
  var a=Good();var b=Good();Check(CitaviMacro.Equal(a,b),"same read facts stable");b.Key="changed";Check(!CitaviMacro.Equal(a,b),"project identity change detected");b=Good();b.Count++;Check(!CitaviMacro.Equal(a,b),"reference count change detected");
  string file=Path.Combine(args[0],"identity.xml");CitaviMacro.Publish(a,file);var d=new XmlDocument();d.Load(file);var r=d.DocumentElement;
  Check(r.Name=="c5Identity"&&r.GetAttribute("readOnlyInspection")=="true"&&r.GetAttribute("projectMutationAttempted")=="false"&&r.GetAttribute("remoteVerified")=="false","published receipt is cached identity only, never a live write result");
  string before=File.ReadAllText(file);bool duplicate=false;try{CitaviMacro.Publish(a,file);}catch(IOException){duplicate=true;}Check(duplicate&&File.ReadAllText(file)==before,"existing receipt never overwritten");
  var invalid=Good();invalid.Name="Original";string absent=Path.Combine(args[0],"invalid.xml");bool rejected=false;try{CitaviMacro.Publish(invalid,absent);}catch{rejected=true;}Check(rejected&&!File.Exists(absent),"invalid identity creates no receipt");
  Console.WriteLine("C5 IDENTITY CHECKS="+n);return 0;
 }catch(Exception e){Console.WriteLine(e);return 1;}}
}
