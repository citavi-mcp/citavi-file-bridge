using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Reflection;
using SwissAcademic.Citavi;
class ChapterCategoryTests {
 static string dir;static int tests;
 static void Check(bool ok,string message){if(!ok)throw new Exception(message);tests++;Console.WriteLine("PASS "+message);}
 static void Reject(Action a,string message){try{a();}catch{tests++;Console.WriteLine("PASS "+message);return;}throw new Exception("Expected rejection: "+message);}
 static XmlElement Paths(params string[][] paths){var d=new XmlDocument();d.LoadXml("<command/>");int i=0;foreach(var parts in paths){var p=d.CreateElement("path");p.SetAttribute("key",(i++).ToString());foreach(string name in parts){var n=d.CreateElement("segment");n.InnerText=name;p.AppendChild(n);}d.DocumentElement.AppendChild(p);}return d.DocumentElement;}
 static XmlElement Assignments(Reference r,params string[] targets){var d=new XmlDocument();d.LoadXml("<command/>");var row=d.CreateElement("assignment");row.SetAttribute("id",r.Id.ToString());row.SetAttribute("title",r.Title);row.SetAttribute("expectedCategories",string.Join(",",r.Categories.Select(x=>x.Id.ToString()).ToArray()));foreach(string id in targets){var c=d.CreateElement("category");c.SetAttribute("id",id);row.AppendChild(c);}d.DocumentElement.AppendChild(row);return d.DocumentElement;}
 static XmlElement Result(){var d=new XmlDocument();d.LoadXml("<result/>");return d.DocumentElement;}
 static string Journal(){return Path.Combine(dir,Guid.NewGuid().ToString("N")+".xml");}
 public static int Main(string[] args){AppDomain.CurrentDomain.AssemblyResolve+=delegate(object s,ResolveEventArgs e){var f=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,new AssemblyName(e.Name).Name+".dll");return File.Exists(f)?Assembly.LoadFrom(f):null;};try{return Test(args);}catch(Exception ex){Console.WriteLine(ex);return 1;}}
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 static int Test(string[] args){
  dir=Path.Combine(args[0],Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);var p=TestSdkIsolation.CreateProject();var r=new Reference(p,ReferenceType.Book,"Paper");p.References.Add(r);var keep=p.Categories.Add("Bestehende Zuordnung");r.Categories.Add(keep);
  Reject(delegate{CitaviChapterCategories.CreatePaths(p,Paths(new[]{"Main","Sub"}),Result(),false,Journal(),null);},"Schreibsperre fuer Kategorien");
  var result=Result();CitaviChapterCategories.CreatePaths(p,Paths(new[]{"Main","Sub"},new[]{"Main","Other"}),result,true,Journal(),null);
  string sub=((XmlElement)result.SelectSingleNode("path[@key='0']")).GetAttribute("id"),other=((XmlElement)result.SelectSingleNode("path[@key='1']")).GetAttribute("id");
  Check(p.Categories.Any(x=>x.Name==CitaviChapterCategories.RootName)&&p.AllCategories.Count==5,"Kapitelbaum unter eigener Wurzel angelegt");
  int count=p.AllCategories.Count;CitaviChapterCategories.CreatePaths(p,Paths(new[]{"Main","Sub"}),Result(),true,Journal(),null);Check(p.AllCategories.Count==count,"erneute Pfadanlage erzeugt keine Dubletten");
  var bad=Assignments(r,sub);((XmlElement)bad.FirstChild).SetAttribute("expectedCategories","wrong");Reject(delegate{CitaviChapterCategories.Assign(p,bad,Result(),true,Journal(),null);},"Altwertkonflikt vor Kategorieaenderung");Check(r.Categories.Count==1,"Altwertkonflikt hinterlaesst Bestand unveraendert");
  Reject(delegate{CitaviChapterCategories.Assign(p,Assignments(r,keep.Id.ToString()),Result(),true,Journal(),null);},"Ziel ausserhalb des Kapitelzweigs gesperrt");
  bad=Assignments(r,sub);((XmlElement)bad.FirstChild).SetAttribute("title","Other");Reject(delegate{CitaviChapterCategories.Assign(p,bad,Result(),true,Journal(),null);},"Titelidentitaet geprueft");
  CitaviChapterCategories.Assign(p,Assignments(r,sub),Result(),true,Journal(),null);Check(r.Categories.Count==2&&r.Categories.Contains(keep),"neue Zuordnung erhaelt vorhandene Kategorie");
  var repeat=Result();CitaviChapterCategories.Assign(p,Assignments(r,sub),repeat,true,Journal(),null);Check(repeat.GetAttribute("linksAdded")=="0"&&r.Categories.Count==2,"wiederholte Zuordnung ist idempotent");
  var r2=new Reference(p,ReferenceType.Book,"Second");p.References.Add(r2);r2.Categories.Add(keep);var command=Assignments(r,other);var row=Assignments(r2,sub).FirstChild;command.AppendChild(command.OwnerDocument.ImportNode(row,true));
  string path=Journal();Reject(delegate{CitaviChapterCategories.Assign(p,command,Result(),true,path,delegate(int n){if(n==1)throw new Exception("Abbruch nach erster Zuordnung");});},"Teilabbruch wird gemeldet");
  Check(r.Categories.Count==2&&r.Categories.Contains(keep)&&r2.Categories.Count==1&&r2.Categories.Contains(keep),"Teilabbruch nimmt nur neue Links zurueck");Check(CitaviMacro.LoadXml(path).DocumentElement.GetAttribute("state")=="rolled-back","Ruecknahme im Journal bestaetigt");
  var p2=TestSdkIsolation.CreateProject();Reject(delegate{CitaviChapterCategories.CreatePaths(p2,Paths(new[]{"New","Child"}),Result(),true,Journal(),delegate(int n){throw new Exception("Abbruch");});},"Abbruch beim Anlegen des Kapitelbaums");Check(p2.AllCategories.Count==0,"neue leere Kategorien nach Fehler entfernt");
  Reject(delegate{CitaviChapterCategories.CreatePaths(p2,Paths(new[]{" Leading "}),Result(),true,Journal(),null);},"stille Kategorienamen-Normalisierung wird erkannt");
  Check(p2.AllCategories.Count==0,"normalisierter Kapitelbaum vollstaendig zurueckgenommen");
  Reject(delegate{CitaviChapterCategories.CreatePaths(p2,Paths(new[]{"Chapter\nLine"}),Result(),true,Journal(),null);},"Zeilenumbruch wird nicht still in Leerzeichen umgewandelt");
  Check(p2.AllCategories.Count==0,"fehlgeschlagene Namenspruefung hinterlaesst keine Kategorien");
  var duplicateKeys=Paths(new[]{"First"},new[]{"Second"});((XmlElement)duplicateKeys.LastChild).SetAttribute("key","0");
  Reject(delegate{CitaviChapterCategories.CreatePaths(p2,duplicateKeys,Result(),true,Journal(),null);},"doppelter Pfadschluessel vor Mutation gesperrt");
  Check(p2.AllCategories.Count==0,"mehrdeutige Pfadschluessel hinterlassen keinen Baum");
  var caseResult=Result();CitaviChapterCategories.CreatePaths(p2,Paths(new[]{"Chapter"}),caseResult,true,Journal(),null);int caseCount=p2.AllCategories.Count;
  Reject(delegate{CitaviChapterCategories.CreatePaths(p2,Paths(new[]{"chapter"}),Result(),true,Journal(),null);},"Gross-Kleinschreibung erzeugt keine unbemerkte Suffixkategorie");
  Check(p2.AllCategories.Count==caseCount&&!p2.AllCategories.Any(x=>x.Name=="chapter 2"),"SDK-Namenskollision erhaelt vorhandenen Kapitelbaum");
  var root=p.Categories.Single(x=>x.Name==CitaviChapterCategories.RootName);
  Reject(delegate{CitaviChapterCategories.Assign(p,Assignments(r,root.Id.ToString()),Result(),true,Journal(),null);},"CR11 root is not a chapter assignment target");
  var retained=TestSdkIsolation.CreateProject();var holder=new Reference(retained,ReferenceType.Book,"Holder");retained.References.Add(holder);string retainedJournal=Journal();bool idsVisibleBeforeFailure=false;
  Reject(delegate{CitaviChapterCategories.CreatePaths(retained,Paths(new[]{"Main","Sub"}),Result(),true,retainedJournal,delegate(int n){if(n==3){idsVisibleBeforeFailure=CitaviMacro.LoadXml(retainedJournal).SelectNodes("/categoryJournal/created").Count==3;holder.Categories.Add(retained.AllCategories.Single(x=>x.Name=="Sub"));throw new Exception("External reference prevents compensation");}});},"CR05 category rollback failure reproduced with externally linked node");
  var retainedDoc=CitaviMacro.LoadXml(retainedJournal);Check(idsVisibleBeforeFailure&&retainedDoc.DocumentElement.GetAttribute("state")=="rollback-failed"&&retainedDoc.SelectNodes("/categoryJournal/created[@rollback='failed']").Count==3,"CR05 created IDs and per-node failed compensation retained");
  var lockedProject=TestSdkIsolation.CreateProject();string lockedJournal=Journal();FileStream journalLock=null;
  try{Reject(delegate{CitaviChapterCategories.CreatePaths(lockedProject,Paths(new[]{"Main","Sub"}),Result(),true,lockedJournal,delegate(int n){if(n==3){journalLock=new FileStream(lockedJournal,FileMode.Open,FileAccess.Read,FileShare.None);throw new Exception("Journal inaccessible during compensation");}});},"CR05 journal failure during category compensation is reported");}
  finally{if(journalLock!=null)journalLock.Dispose();}
  Check(lockedProject.AllCategories.Count==0&&CitaviMacro.LoadXml(lockedJournal).SelectNodes("/categoryJournal/created").Count==3,"CR05 category cleanup continues despite journal write failure");
  Console.WriteLine("RESULT "+tests+" category checks passed");return 0;
 }
}
