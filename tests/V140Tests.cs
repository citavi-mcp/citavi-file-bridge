using System;using System.IO;using System.Linq;using System.Xml;using System.Reflection;using SwissAcademic.Citavi;
// 1.4.0 regression checks on synthetic SDK projects.
class V140Tests {
 static int tests;static int failures;static string dir;
 static void Check(bool ok,string s){if(ok){tests++;Console.WriteLine("PASS "+s);}else{failures++;Console.WriteLine("FAIL "+s);}}
 static string Refusal(Action a){try{a();return "";}catch(Exception e){return e.Message;}}
 static XmlElement Doc(string s){var d=new XmlDocument();d.LoadXml(s);return d.DocumentElement;}
 static string Journal(){return Path.Combine(dir,Guid.NewGuid().ToString("N").Substring(0,8)+".xml");}
 static XmlElement Paths(params string[] paths){return Doc("<command operation='create-categories'>"+String.Join("",paths.Select(p=>"<path>"+String.Join("",p.Split('/').Select(s=>"<segment>"+s+"</segment>"))+"</path>"))+"</command>");}
 public static int Main(string[] args){AppDomain.CurrentDomain.AssemblyResolve+=delegate(object s,ResolveEventArgs e){var f=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,new AssemblyName(e.Name).Name+".dll");return File.Exists(f)?Assembly.LoadFrom(f):null;};try{return Run(args);}catch(Exception e){Console.WriteLine(e);return 1;}}
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] static int Run(string[] args){
  dir=Path.Combine(args[0],Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(dir);
  CategoryLimit();
  LocalCacheOnly();
  RenameAnywhere();
  Console.WriteLine("RESULT "+tests+" passed, "+failures+" failed");return failures==0?0:1;
 }
 const string Cover="{'$type':'LinkedResource','UriString':'cover/a.jpg','OriginalString':'a.jpg','LinkedResourceStatus':'8','Properties':{'$type':'Properties'}}";
 const string LoadedCover="{'$type':'LinkedResource','UriString':'cover/a.jpg','OriginalString':'a.jpg','LinkedResourceStatus':'24','ErrorMessage':'Fehler','Properties':{'$type':'Properties','ContentType':'image/jpeg','ContentDisposition':'filename=a.jpg','FileName':'a b.jpg'}}";
 const string Address="{'$id':'1','UriString':'f/a.pdf','OriginalString':'a.pdf'}";
 const string CachedAddress="{'$id':'1','UriString':'f/a.pdf','OriginalString':'a.pdf','CacheFilePath':'C:\\\\cache\\\\a.pdf'}";
 static XmlDocument Snap(string cover=Cover,string address=Address,string categories="ab",string tree="a;b",string title="t",string changeset="5"){
  var d=new XmlDocument();
  d.LoadXml("<CitaviExchangeData Version='7.5.0.3' Changeset='"+changeset+"'><References><Reference id='r'><Title>"+title+"</Title><CoverPath/></Reference></References><Locations><Location id='l'><Address/></Location></Locations><Categories>"+String.Join("",categories.Select(c=>"<Category id='"+c+"'><Name>"+c+"</Name></Category>"))+"</Categories><CategoryCategories><OnetoN>00000000-0000-0000-0000-000000000000;"+tree+"</OnetoN></CategoryCategories></CitaviExchangeData>");
  d.SelectSingleNode("//CoverPath").InnerText=cover.Replace('\'','"');d.SelectSingleNode("//Address").InnerText=address.Replace('\'','"');return d;
 }
 static void LocalCacheOnly(){
  var folder=Path.Combine(dir,"cache");Directory.CreateDirectory(folder);
  var plan=new XmlDocument();plan.LoadXml("<comparisonPlan id='11111111111111111111111111111111' projectKey='test' projectPath='cloud:test'>"+Snap().DocumentElement.OuterXml+"</comparisonPlan>");
  bool clean=true;
  var s=new CloudWriteSafety(folder,"test","cloud:test","p:1");
  s.NoUnsavedChanges=delegate{return clean;};
  s.BindPlan(plan,CitaviWritePlans.Hash(plan.DocumentElement));
  var proof=Doc("<proof archiveSha256='aa' archivePath='x' archiveCreatedUtc='2026-01-01T00:00:00Z' inspectedUtc='2026-01-01T00:00:00Z'/>");
  Func<string> anchor=delegate{return Doc(File.ReadAllText(Path.Combine(folder,"cloud-write-safety.xml"))).GetAttribute("anchorArchiveSha256");};
  Action reset=delegate{clean=true;s.Compare(Snap());s.RecordArchiveAnchor(proof,"bb");};
  Func<XmlDocument,string> compare=delegate(XmlDocument current){reset();return Refusal(delegate{s.Compare(current);});};
  Action<XmlDocument,string> accepted=delegate(XmlDocument current,string name){var r=compare(current);Check(r==""&&s.ComparisonKind=="local-cache-only"&&anchor()=="aa"&&!s.ComparisonRequired,name+" is local-cache-only and keeps the archive anchor "+r);};
  Action<XmlDocument,string> refused=delegate(XmlDocument current,string name){Check(compare(current).StartsWith("PLANABWEICHUNG:")&&anchor()=="",name+" stays a deviation");};
  accepted(Snap(cover:LoadedCover),"lazily loaded cover data");
  accepted(Snap(address:CachedAddress),"address cache path");
  accepted(Snap(categories:"ba"),"category row order");
  accepted(Snap(LoadedCover,CachedAddress,"ba"),"all three together");
  refused(Snap(cover:LoadedCover.Replace("cover/a.jpg","cover/b.jpg")),"another cover file");
  refused(Snap(cover:LoadedCover.Replace("'OriginalString':'a.jpg'","'OriginalString':'b.jpg'")),"another original cover name");
  refused(Snap(cover:LoadedCover.Replace("'ContentType'","'Unknown'")),"an unknown cover field");
  refused(Snap(cover:LoadedCover.Replace("'ContentType'","'UnknownField':{},'ContentType'")),"an unknown field with an empty object");
  refused(Snap(cover:"not json"),"an unreadable cover value");
  refused(Snap(address:CachedAddress.Replace("f/a.pdf","f/b.pdf")),"another attachment address");
  refused(Snap(cover:LoadedCover,title:"u"),"a changed title");
  refused(Snap(cover:LoadedCover,tree:"b;a"),"a moved category");
  refused(Snap(cover:LoadedCover,categories:"abc"),"an added category");
  refused(Snap(cover:LoadedCover,changeset:"6"),"a newer cloud revision");
  reset();clean=false;
  Check(Refusal(delegate{s.Compare(Snap(cover:LoadedCover));}).StartsWith("PLANABWEICHUNG:"),"unsaved changes keep the comparison strict");
  reset();s.NoUnsavedChanges=null;
  Check(Refusal(delegate{s.Compare(Snap(cover:LoadedCover));}).StartsWith("PLANABWEICHUNG:"),"without knowledge of unsaved changes the comparison stays strict");
 }
 static XmlElement Rename(params string[] rows){return Doc("<command operation='rename-categories' projectPath='p' requestId='r'>"+String.Join("",rows.Select(r=>{var x=r.Split('|');return "<rename id='"+x[0]+"' expectedName='"+x[1]+"' newName='"+x[2]+"' anywhere='true'/>";}))+"</command>");}
 static void RenameAnywhere(){
  var p=TestSdkIsolation.CreateProject();
  var top=p.Categories.Add("Teil");var child=top.Categories.Add("1. Eins");var other=top.Categories.Add("2. Zwei");
  var dup1=p.Categories.Add("Doppelt");p.Categories.Add("Doppelt");
  var result=Doc("<result/>");
  var r=Refusal(delegate{CitaviChapterCategories.Rename(p,Rename(child.Id+"|1. Eins|2. Eins",other.Id+"|2. Zwei|3. Zwei",top.Id+"|Teil|§ 1 Teil"),result,true,Journal(),null);});
  Check(r==""&&child.Name=="2. Eins"&&other.Name=="3. Zwei"&&top.Name=="§ 1 Teil","categories outside the chapter root are renamed, top level included "+r);
  Check(Refusal(delegate{CitaviChapterCategories.Rename(p,Rename(child.Id+"|2. Eins|3. Zwei"),result,true,Journal(),null);})!=""&&child.Name=="2. Eins","a name a sibling already has is refused");
  Check(Refusal(delegate{CitaviChapterCategories.Rename(p,Rename(child.Id+"|falsch|neu"),result,true,Journal(),null);})!=""&&child.Name=="2. Eins","a wrong old name is refused");
  p.Categories.Add(CitaviChapterCategories.RootName);
  Check(Refusal(delegate{CitaviChapterCategories.Rename(p,Doc("<command operation='rename-categories'><rename id='"+child.Id+"' expectedName='2. Eins' newName='neu'/></command>"),result,true,Journal(),null);})!=""&&child.Name=="2. Eins","a rename without the mark stays inside the chapter root");
 }
 static void CategoryLimit(){
  var p=TestSdkIsolation.CreateProject();
  // Six paths with four levels are 24 segments, but only 9 new categories.
  var shared=Enumerable.Range(1,6).Select(i=>"Teil/Abschnitt/Paragraf/Kapitel "+i).ToArray();
  Check(Refusal(delegate{CitaviOrganizeStyle.ValidateCreateCategories(p,Paths(shared),25);})=="","shared parents count once");
  var hundred=Enumerable.Range(1,99).Select(i=>"Wurzel/Kind "+i).ToArray();
  Check(Refusal(delegate{CitaviOrganizeStyle.ValidateCreateCategories(p,Paths(hundred),25);})=="","100 new categories are allowed");
  var tooMany=Refusal(delegate{CitaviOrganizeStyle.ValidateCreateCategories(p,Paths(hundred.Concat(new[]{"Wurzel/Kind 100"}).ToArray()),25);});
  Check(tooMany.Contains("101")&&tooMany.Contains("100"),"101 new categories are refused with count and limit: "+tooMany);
  var result=Doc("<result/>");
  CitaviOrganizeStyle.CreateCategories(p,Paths(hundred),result,true,Journal(),null,25);
  Check(p.AllCategories.Count==100,"100 categories created in one plan");
  // Existing categories do not count.
  Check(Refusal(delegate{CitaviOrganizeStyle.ValidateCreateCategories(p,Paths(hundred.Concat(Enumerable.Range(100,100).Select(i=>"Wurzel/Kind "+i)).ToArray()),25);})=="","existing categories do not count");
 }
}
