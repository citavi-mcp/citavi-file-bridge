using System;using System.IO;using System.Linq;using System.Xml;using System.Reflection;using SwissAcademic.Citavi;
class CategoryRenameTests {
 static int tests;static string dir;
 static void Check(bool ok,string s){if(!ok)throw new Exception(s);tests++;Console.WriteLine("PASS "+s);}
 static void Reject(Action a,string s){try{a();}catch{tests++;Console.WriteLine("PASS "+s);return;}throw new Exception("Expected rejection "+s);}
 static XmlElement Command(params string[] args){var d=new XmlDocument();d.LoadXml("<command/>");for(int i=0;i<args.Length;i+=3){var e=d.CreateElement("rename");e.SetAttribute("id",args[i]);e.SetAttribute("expectedName",args[i+1]);e.SetAttribute("newName",args[i+2]);d.DocumentElement.AppendChild(e);}return d.DocumentElement;}
 static XmlElement Result(){var d=new XmlDocument();d.LoadXml("<result/>");return d.DocumentElement;}
 static string Journal(){return Path.Combine(dir,Guid.NewGuid().ToString("N")+".xml");}
 public static int Main(string[] args){AppDomain.CurrentDomain.AssemblyResolve+=delegate(object s,ResolveEventArgs e){var f=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,new AssemblyName(e.Name).Name+".dll");return File.Exists(f)?Assembly.LoadFrom(f):null;};try{return Run(args);}catch(Exception e){Console.WriteLine(e);return 1;}}
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] static int Run(string[] args){
  dir=Path.Combine(args[0],Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);var p=TestSdkIsolation.CreateProject();var legacy=p.Categories.Add("Legacy");var root=p.Categories.Add(CitaviChapterCategories.RootName);var a=root.Categories.Add("First");var b=root.Categories.Add("Second");var r=new Reference(p,ReferenceType.Book,"Paper");p.References.Add(r);r.Categories.Add(a);string aid=a.Id.ToString(),bid=b.Id.ToString();
  Reject(delegate{CitaviChapterCategories.Rename(p,Command(aid,"First","§ 1 First"),Result(),false,Journal(),null);},"Umbenennung durch Schreibsperre blockiert");
  Reject(delegate{CitaviChapterCategories.Rename(p,Command(aid,"Wrong","§ 1 First"),Result(),true,Journal(),null);},"Altname vor Umbenennung geprueft");
  Reject(delegate{CitaviChapterCategories.Rename(p,Command(legacy.Id.ToString(),"Legacy","Change"),Result(),true,Journal(),null);},"Kategorie ausserhalb des eigenen Zweigs gesperrt");
  Reject(delegate{CitaviChapterCategories.Rename(p,Command(aid,"First","Second"),Result(),true,Journal(),null);},"Kollision mit Geschwisterkategorie gesperrt");
  Reject(delegate{CitaviChapterCategories.Rename(p,Command(aid,"First","second"),Result(),true,Journal(),null);},"Gross-Kleinschreibung bei Geschwisterkollision vor Mutation geprueft");
  string journal=Journal();Reject(delegate{CitaviChapterCategories.Rename(p,Command(aid,"First","§ 1 First",bid,"Second","§ 2 Second"),Result(),true,journal,delegate(int n){if(n==1)throw new Exception("Abbruch");});},"Teilabbruch der Umbenennung abgefangen");
  Check(a.Name=="First"&&b.Name=="Second"&&CitaviMacro.LoadXml(journal).DocumentElement.GetAttribute("state")=="rolled-back","Namen nach Teilabbruch wiederhergestellt");
  string damagedJournal=Journal();Reject(delegate{CitaviChapterCategories.Rename(p,Command(aid,"First","Broken \uFFFD name"),Result(),true,damagedJournal,null);},"V91-06 damaged new category name rejected before mutation");
  Check(a.Name=="First"&&!File.Exists(damagedJournal),"V91-06 invalid name creates no mutation journal and leaves category unchanged");
  CitaviChapterCategories.Rename(p,Command(aid,"First","§ 1 First",bid,"Second","§ 2 Second"),Result(),true,Journal(),null);
  Check(a.Name=="§ 1 First"&&b.Name=="§ 2 Second","Wordartige Paragrafenbezeichnungen uebernommen");Check(a.Id.ToString()==aid&&r.Categories.Contains(a)&&r.Categories.Count==1,"Kategorie-IDs und Quellenzuordnungen erhalten");
  Console.WriteLine("RESULT "+tests+" rename checks passed");return 0;
 }
}
