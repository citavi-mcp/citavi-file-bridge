using System;using System.IO;using System.Linq;using System.Xml;using System.Reflection;using SwissAcademic.Citavi;
// Imports the previously generated fifty-record test fixture into a volatile SDK project only.
class MatrixImportTests {
 static int count;static void Check(bool ok,string label){if(!ok)throw new Exception(label);count++;Console.WriteLine("PASS matrix SDK "+label);}
 public static int Main(string[] args){AppDomain.CurrentDomain.AssemblyResolve+=delegate(object s,ResolveEventArgs e){string p=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,new AssemblyName(e.Name).Name+".dll");return File.Exists(p)?Assembly.LoadFrom(p):null;};try{return Run(args);}catch(Exception ex){Console.WriteLine(ex);return 1;}}
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 static int Run(string[] args){
  string fixture=Path.Combine(Path.GetDirectoryName(args[0]),"mx","fixture-"+'\u00dc'+" test");string sources=Path.Combine(fixture,"imports"),dest=Path.Combine(args[0],"attachments");
  var p=TestSdkIsolation.CreateProject();
  foreach(string path in Directory.GetFiles(fixture,"record-*.xml").OrderBy(x=>x)){
   var record=CitaviMacro.LoadXml(path).DocumentElement;var d=new XmlDocument();d.LoadXml("<command/>");d.DocumentElement.SetAttribute("requestId",Guid.NewGuid().ToString("N"));d.DocumentElement.SetAttribute("projectPath","synthetic-matrix");d.DocumentElement.AppendChild(d.ImportNode(record,true));
   var reply=new XmlDocument();reply.LoadXml("<result/>");CitaviPdfImport.Execute(p,d.DocumentElement,reply.DocumentElement,true,Path.Combine(args[0],Guid.NewGuid().ToString("N")+".import.xml"),sources,dest,null);
  }
  Check(p.References.Count==50&&p.References.Select(x=>x.Title).Distinct().Count()==50,"fifty generated import records accepted by real shared core");
  Check(p.Persons.Count==10&&p.References.All(x=>x.Authors.Count==1),"ten people reused with fifty author roles");
  Check(p.References.All(x=>CitaviMacro.Read(x,"Notes").StartsWith("Synthetische Wiederherstellungspruefung ",StringComparison.Ordinal)),"all fifty notes preserved through SDK wrappers");
  Check(p.References.Sum(x=>x.Locations.Count)==3&&Directory.GetFiles(dest,"*.pdf").Length==3,"three exact synthetic PDF copies attached locally");
  var paths=CitaviMacro.LoadXml(Path.Combine(fixture,"category-paths.xml"));var result=new XmlDocument();result.LoadXml("<result/>");CitaviChapterCategories.CreatePaths(p,paths.DocumentElement,result.DocumentElement,true,Path.Combine(args[0],"paths.xml"),null);
  var ids=result.DocumentElement.SelectNodes("path").Cast<XmlElement>().ToDictionary(x=>x.GetAttribute("key"),x=>x.GetAttribute("id"));
  var assignments=new XmlDocument();assignments.LoadXml("<assignments/>");int number=0;
  foreach(var r in p.References.OrderBy(x=>x.Title)) {var row=assignments.CreateElement("assignment");row.SetAttribute("id",r.Id.ToString());row.SetAttribute("title",r.Title);row.SetAttribute("expectedCategories","");var c=assignments.CreateElement("category");c.SetAttribute("id",ids["p"+((number++%3)+1)]);row.AppendChild(c);assignments.DocumentElement.AppendChild(row);}
  CitaviChapterCategories.Assign(p,assignments.DocumentElement,result.DocumentElement,true,Path.Combine(args[0],"assign.xml"),null);
  Check(p.AllCategories.Count==5&&p.References.All(x=>x.Categories.Count==1),"three generated chapter targets assigned to fifty references");
  string snapshot=Path.Combine(args[0],"matrix.snapshot.xml");p.SaveAsXml(snapshot,ProjectXmlExportCompatibility.Citavi6);var exported=CitaviMacro.LoadXml(snapshot);
  Check(exported.SelectNodes("/CitaviExchangeData/References/Reference").Count==50,"volatile project snapshot exports fifty references");
  Check(p.References.All(r=>{var x=exported.SelectSingleNode("/CitaviExchangeData/References/Reference[@id='"+r.Id+"']");return x!=null&&x.SelectSingleNode("Year").InnerText=="2026"&&x.SelectSingleNode("Notes").InnerText==CitaviMacro.Read(r,"Notes");}),"snapshot schema preserves exact year and notes used by seed verification");
  Check(p.References.All(r=>exported.SelectNodes("/CitaviExchangeData/ReferenceAuthors/OnetoN").Cast<XmlNode>().Count(x=>x.InnerText==r.Id+";"+r.Authors[0].Id)==1)&&p.Persons.All(person=>{var x=exported.SelectSingleNode("/CitaviExchangeData/Persons/Person[@id='"+person.Id+"']");return x!=null&&x.SelectSingleNode("FirstName").InnerText==person.FirstName&&x.SelectSingleNode("LastName").InnerText==person.LastName;}),"snapshot author roles and person field names match typed SDK identities");
  Check(ids.All(pair=>{var x=exported.SelectSingleNode("/CitaviExchangeData/Categories/Category[@id='"+pair.Value+"']/Name");var expected=paths.SelectNodes("/paths/path[@key='"+pair.Key+"']/segment").Cast<XmlNode>().Last().InnerText;return x!=null&&x.InnerText==expected;})&&ids.Values.Distinct().Count()==3,"snapshot contains three distinct chapter target IDs and exact names");
  Check(p.References.Sum(r=>r.Locations.Count)==3&&exported.SelectNodes("/CitaviExchangeData/Locations/Location").Count==0,"SDK snapshot omits attachment locations and cannot prove title PDF association");
  Check(p.Engine.Settings.General.UserName=="CitaviBridgeSynthetic","SDK project uses isolated synthetic settings only");
  Console.WriteLine("RESULT "+count+" matrix fixture SDK checks passed; no cloud project opened");return 0;
 }
}
