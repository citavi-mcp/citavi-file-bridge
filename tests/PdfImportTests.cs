using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Reflection;
using SwissAcademic.Citavi;
class PdfImportTests {
 static Project p;static string sources,attachments,journals;static int tests;
 static void Pass(string s){tests++;Console.WriteLine("PASS "+s);}
 static void Check(bool ok,string s){if(!ok)throw new Exception(s);Pass(s);}
 static void Reject(Action action,string s){try{action();}catch{Pass(s);return;}throw new Exception("Expected rejection: "+s);}
 static XmlElement Command(string title,string type,string existing="",string parent="",params string[] files){
  var d=new XmlDocument();d.LoadXml("<command><record/></command>");var c=d.DocumentElement;c.SetAttribute("requestId",Guid.NewGuid().ToString("N"));c.SetAttribute("projectPath","test");var r=c["record"];r.SetAttribute("type",type);r.SetAttribute("existingId",existing);
  var f=d.CreateElement("field");f.SetAttribute("name","Title");f.InnerText=title;r.AppendChild(f);
  if(parent!=""){var par=d.CreateElement("parent");par.SetAttribute("id",parent);par.SetAttribute("expectedTitle","Container");par.SetAttribute("expectedIsbn","");r.AppendChild(par);}
  if(files.Length==0)r.SetAttribute("container","true");
  foreach(string path in files){var file=d.CreateElement("file");file.SetAttribute("source",path);file.SetAttribute("sha256",CitaviPdfImport.Hash(path));r.AppendChild(file);}
  return c;
 }
 static XmlElement Run(XmlElement c,Action<int> inject=null,bool writes=true,Action<Stream,Stream> copy=null){var d=new XmlDocument();d.LoadXml("<result/>");CitaviPdfImport.ExecuteCore(p,c,d.DocumentElement,writes,Path.Combine(journals,Guid.NewGuid().ToString("N")+".xml"),sources,attachments,inject,copy);return d.DocumentElement;}
 static void Field(XmlElement command,string name,string value){var field=command.OwnerDocument.CreateElement("field");field.SetAttribute("name",name);field.InnerText=value;command["record"].AppendChild(field);}
 public static int Main(string[] args){AppDomain.CurrentDomain.AssemblyResolve+=delegate(object s,ResolveEventArgs e){var f=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,new AssemblyName(e.Name).Name+".dll");return File.Exists(f)?Assembly.LoadFrom(f):null;};try{return Test(args);}catch(Exception ex){Console.WriteLine(ex);return 1;}}
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 static int Test(string[] args){
  string dir=Path.Combine(args[0],Guid.NewGuid().ToString("N"));sources=Path.Combine(dir,"sources");attachments=Path.Combine(dir,"attachments");journals=Path.Combine(dir,"journals");foreach(string x in new[]{sources,attachments,journals})Directory.CreateDirectory(x);
  p=TestSdkIsolation.CreateProject();
  string one=Path.Combine(sources,"One.pdf"),two=Path.Combine(sources,"Two.pdf");File.WriteAllText(one,"%PDF-1.4\nTest 1");File.WriteAllText(two,"%PDF-1.4\nTest 2");
  var container=Run(Command("Container","BookEdited"));string parent=container.GetAttribute("referenceId");Check(p.References.Count==1,"Container angelegt");
  var command=Command("Paper","Contribution","",parent,one);var author=command.OwnerDocument.CreateElement("author");author.SetAttribute("last","Test");author.SetAttribute("first","Ada");command["record"].AppendChild(author);
  var response=Run(command);var r=p.References.First(x=>x.Id.ToString()==response.GetAttribute("referenceId"));Check(r.ParentReference.Id.ToString()==parent&&r.Authors.Count==1,"Beitrag, Elternwerk und Autor verifiziert");
  Check(r.Locations.Count==1&&CitaviPdfImport.Hash(r.Locations[0].Address.Resolve().LocalPath)==CitaviPdfImport.Hash(one),"PDF kopiert, aufloesbar und SHA256 identisch");
  response=Run(Command("Paper","Contribution",r.Id.ToString(),parent,one));Check(response.GetAttribute("attached")=="0"&&r.Locations.Count==1,"identischer Anhang wird nicht doppelt angelegt");
  response=Run(Command("Paper","Contribution",r.Id.ToString(),parent,two));Check(r.Locations.Count==2&&p.References.Count==2,"zweite PDF an bestehendem Titel, kein doppelter Titel");
  Reject(delegate{Run(Command("Paper","Contribution","",parent,one));},"Titelduplikat vor Mutation abgewiesen");
  var wrong=Command("Wrong hash","Book","","",one);wrong["record"]["file"].SetAttribute("sha256",new string('0',64));Reject(delegate{Run(wrong);},"falscher PDF-Hash abgewiesen");Check(p.References.Count==2,"Hashfehler hinterlaesst keinen Titel");
  Reject(delegate{Run(Command("Locked","Book","","",one),null,false);},"Import-Schreibsperre");
  int refCount=p.References.Count,personCount=p.Persons.Count,fileCount=Directory.GetFiles(attachments).Length;
  var broken=Command("Broken","Book","","",one,two);var person=broken.OwnerDocument.CreateElement("author");person.SetAttribute("last","Failure");person.SetAttribute("first","Test");broken["record"].AppendChild(person);
  Reject(delegate{Run(broken,delegate(int i){if(i==1)throw new Exception("Injected after one attachment");});},"Fehler nach erstem Anhang wird gemeldet");
  Check(p.References.Count==refCount&&p.Persons.Count==personCount&&Directory.GetFiles(attachments).Length==fileCount,"Teilimport: neuer Titel und neue Person zurueckgenommen, vorhandene Dateien erhalten");
  Reject(delegate{Run(Command("Not Paper","Contribution",r.Id.ToString(),parent,one));},"Altidentitaet eines vorhandenen Titels geprueft");
  Check(r.Title=="Paper"&&r.Locations.Count==2,"vorhandene Metadaten und Anhaenge erhalten");
  var failed=Directory.GetFiles(journals).Select(CitaviMacro.LoadXml).FirstOrDefault(x=>x.DocumentElement.GetAttribute("state")=="rolled-back");Check(failed!=null,"Import-Ruecknahme im Journal dokumentiert");
  var identity=new Reference(p,ReferenceType.Book,"Identity target");p.References.Add(identity);identity.Year="2020";identity.Edition="1";identity.Isbn="9783161484100";identity.Doi="10.1000/test";
  int identityCount=p.References.Count,identityFiles=Directory.GetFiles(attachments).Length,identityLocations=identity.Locations.Count;
  foreach(string name in new[]{"Year","Edition","Isbn","Doi"}){
   var conflict=Command(identity.Title,"Book",identity.Id.ToString(),"",one);
   Field(conflict,name,name=="Year"?"2025":name=="Edition"?"2":name=="Isbn"?"9780306406157":"10.1000/other");
   Reject(delegate{Run(conflict);},"abweichende Zielidentitaet vor Anhang gesperrt: "+name);
  }
  Check(identity.Locations.Count==identityLocations&&p.References.Count==identityCount&&Directory.GetFiles(attachments).Length==identityFiles,"Identitaetskonflikte hinterlassen Bestand unveraendert");
  var duplicateTitle=Command("Fresh title","Book");Field(duplicateTitle,"Title",identity.Title);
  Reject(delegate{Run(duplicateTitle);},"doppeltes Titelfeld kann Dublettenpruefung nicht umgehen");
  var duplicateYear=Command("Fresh year","Book");Field(duplicateYear,"Year","2020");Field(duplicateYear,"Year","2025");
  Reject(delegate{Run(duplicateYear);},"doppeltes bibliografisches Feld vor Mutation gesperrt");
  var duplicateRecord=Command("Fresh record","Book");duplicateRecord.AppendChild(duplicateRecord.OwnerDocument.ImportNode(duplicateRecord["record"],true));
  Reject(delegate{Run(duplicateRecord);},"mehrere Importdatensaetze statt stiller Teilausfuehrung gesperrt");
  var duplicateParent=Command("Fresh parent","Contribution","",parent);duplicateParent["record"].AppendChild(duplicateParent.OwnerDocument.ImportNode(duplicateParent["record"]["parent"],true));
  Reject(delegate{Run(duplicateParent);},"mehrdeutiges Elternwerk gesperrt");
  Check(p.References.Count==identityCount,"mehrdeutige Auftraege erzeugen keine Titel");
  string partialSource=Path.Combine(sources,"Partial.pdf");File.WriteAllText(partialSource,"%PDF-1.4\nDistinct partial-copy fixture");
  bool partialCopyStarted=false;
  Reject(delegate{Run(Command("Partial copy","Book","","",partialSource),null,true,delegate(Stream input,Stream output){partialCopyStarted=true;output.WriteByte((byte)input.ReadByte());throw new IOException("Injected copy failure after first byte");});},"Kopierfehler nach Dateierstellung gemeldet");
  Check(partialCopyStarted&&p.References.Count==identityCount&&Directory.GetFiles(attachments).Length==identityFiles,"partielle PDF-Kopie und neuer Titel nach Kopierfehler entfernt");
  // External Claude CR-04: ambiguous work identity must block new records conservatively.
  var caseDup=Command("identity TARGET","Book");Field(caseDup,"Year","2020");
  Reject(delegate{Run(caseDup);},"CR04 case-folded title candidate blocks new title");
  var isbnDup=Command("Identity target including subtitle","Book");Field(isbnDup,"Isbn","978-3-16-148410-0");
  Reject(delegate{Run(isbnDup);},"CR04 same valid ISBN blocks title variant");
  var doiDup=Command("Completely different title","JournalArticle");Field(doiDup,"Doi","https://doi.org/10.1000/test");
  Reject(delegate{Run(doiDup);},"CR04 same DOI URL blocks metadata conflict");
  var missingYear=new Reference(p,ReferenceType.Book,"Known without year");p.References.Add(missingYear);
  var yearDup=Command(missingYear.Title,"Book");Field(yearDup,"Year","2026");
  Reject(delegate{Run(yearDup);},"CR04 missing existing year is not proof of different work");
  Reject(delegate{Run(Command(missingYear.Title,"BookEdited"));},"CR04 related document types remain candidates");
  var editionCandidate=Command(identity.Title,"Book");Field(editionCandidate,"Edition","2");Field(editionCandidate,"Year","2025");
  Reject(delegate{Run(editionCandidate);},"CR04 different edition needs explicit candidate acknowledgement");
  editionCandidate["record"].SetAttribute("allowNewDespite",identity.Id.ToString());editionCandidate["record"].SetAttribute("allowNewReason","Verified second edition in source document");
  var editionResult=Run(editionCandidate);var editionJournal=CitaviMacro.LoadXml(editionResult.GetAttribute("journal"));
  Check(editionJournal.DocumentElement.GetAttribute("allowNewDespite")==identity.Id.ToString()&&editionJournal.DocumentElement.GetAttribute("allowNewReason")!="","CR04 explicit edition acknowledgement retained in journal");
  var missingAck=Command(identity.Title,"Book");missingAck["record"].SetAttribute("allowNewDespite",identity.Id.ToString());
  Reject(delegate{Run(missingAck);},"CR04 candidate acknowledgement without reason rejected");
  var parentless=Command("Contribution without parent","Contribution");
  Reject(delegate{Run(parentless);},"CR12 contribution requires suitable parent before mutation");
  var ignored=Command(identity.Title,"Book",identity.Id.ToString(),"",one);Field(ignored,"Subtitle","Not the existing subtitle");
  Reject(delegate{Run(ignored);},"CR13 conflicting existing subtitle rejected instead of silently ignored");
  var ignoredPerson=Command(identity.Title,"Book",identity.Id.ToString(),"",one);var mismatchPerson=ignoredPerson.OwnerDocument.CreateElement("author");mismatchPerson.SetAttribute("last","Not present");ignoredPerson["record"].AppendChild(mismatchPerson);
  Reject(delegate{Run(ignoredPerson);},"CR13 conflicting existing person assertion rejected");
  var journalCommand=Command("Journal immediate objects","JournalArticle","","",one);var jp=journalCommand.OwnerDocument.CreateElement("author");jp.SetAttribute("last","Journalled");jp.SetAttribute("first","Person");journalCommand["record"].AppendChild(jp);
  var jpub=journalCommand.OwnerDocument.CreateElement("publisher");jpub.InnerText="Journalled Publisher";journalCommand["record"].AppendChild(jpub);
  var jperiod=journalCommand.OwnerDocument.CreateElement("periodical");jperiod.InnerText="Journalled Periodical";journalCommand["record"].AppendChild(jperiod);
  string immediatePath=Path.Combine(journals,"immediate.xml");bool immediateSeen=false;var immediateResult=journalCommand.OwnerDocument.CreateElement("result");
  Reject(delegate{CitaviPdfImport.ExecuteCore(p,journalCommand,immediateResult,true,immediatePath,sources,attachments,delegate(int n){var doc=CitaviMacro.LoadXml(immediatePath);immediateSeen=doc.SelectNodes("/import/createdObject").Count==4;throw new Exception("After all metadata, before attachment");},null);},"CR05 injected import failure after structural objects");
  var immediate=CitaviMacro.LoadXml(immediatePath);Check(immediateSeen&&immediate.SelectNodes("/import/createdObject[@rollback='removed']").Count==4,"CR05 each object journalled immediately and rollback outcome retained");
  var retainedProject=TestSdkIsolation.CreateProject();var retainedHolder=new Reference(retainedProject,ReferenceType.Book,"External holder");retainedProject.References.Add(retainedHolder);
  var retainedCommand=Command("Retained metadata test","JournalArticle","","",one);
  foreach(string role in new[]{"author","publisher","periodical"}){var node=retainedCommand.OwnerDocument.CreateElement(role);if(role=="author"){node.SetAttribute("last","Retained");node.SetAttribute("first","Person");}else node.InnerText="Retained "+role;retainedCommand["record"].AppendChild(node);}
  string retainedPath=Path.Combine(journals,"retained-metadata.xml");
  Reject(delegate{CitaviPdfImport.ExecuteCore(retainedProject,retainedCommand,retainedCommand.OwnerDocument.CreateElement("result"),true,retainedPath,sources,attachments,delegate(int n){retainedHolder.Authors.Add(retainedProject.Persons.Single());retainedHolder.Publishers.Add(retainedProject.Publishers.Single());retainedHolder.Periodical=retainedProject.Periodicals.Single();throw new Exception("New metadata externally used before compensation");},null);},"CR05 metadata rollback failure reproduced without deleting external links");
  var retainedMetadata=CitaviMacro.LoadXml(retainedPath);Check(retainedMetadata.DocumentElement.GetAttribute("state")=="rollback-failed"&&retainedMetadata.SelectNodes("/import/createdObject[@rollback='failed']").Count==3&&retainedMetadata.SelectNodes("/import/createdObject[@kind='reference'][@rollback='removed']").Count==1,"CR05 retained metadata IDs and failures journalled per object");
  Check(retainedProject.References.Count==1&&retainedHolder.Authors.Count==1&&retainedHolder.Publishers.Count==1&&retainedHolder.Periodical!=null,"CR05 compensation preserves independently linked metadata");
  var sideEffectProject=TestSdkIsolation.CreateProject();var sideCommand=Command("SDK side-effect observation","Book","","",one);string sidePath=Path.Combine(journals,"untracked-metadata.xml");
  Reject(delegate{CitaviPdfImport.ExecuteCore(sideEffectProject,sideCommand,sideCommand.OwnerDocument.CreateElement("result"),true,sidePath,sources,attachments,delegate(int n){sideEffectProject.Persons.Add("Untracked","Actor");sideEffectProject.Publishers.Add("Untracked Publisher");sideEffectProject.Periodicals.Add("Untracked Periodical");throw new Exception("Simulated SDK mutation before throw");},null);},"CR05 SDK post-mutation exception observed before compensation");
  var sideDoc=CitaviMacro.LoadXml(sidePath);Check(sideDoc.DocumentElement.GetAttribute("state")=="rollback-failed"&&sideDoc.SelectNodes("/import/observedAfterFailure[@rollback='retained-untracked']").Count==3&&sideEffectProject.References.Count==0,"CR05 unknown ownership is recorded and retained instead of guessed deletion");
  var existingAssertions=Command(identity.Title,"Book",identity.Id.ToString(),"",one);Field(existingAssertions,"Subtitle",identity.Subtitle??"");var existingResult=Run(existingAssertions);
  Check(existingResult.GetAttribute("metadataAction")=="assertions-only"&&existingResult.GetAttribute("assertedFields").Contains("Subtitle"),"CR13 existing metadata result explicitly reports assertion semantics");
  var badText=Command("Invalid replacement \uFFFD","Book");Reject(delegate{Run(badText);},"CR01 import replacement character rejected before mutation");
  var isbn10=new Reference(p,ReferenceType.Book,"ISBN ten fixture");p.References.Add(isbn10);isbn10.Isbn="0-306-40615-2";
  var isbn13=Command("Different format title","Book");Field(isbn13,"Isbn","9780306406157");Reject(delegate{Run(isbn13);},"CR04 equivalent valid ISBN10 and ISBN13 identify a candidate");
  var multiIsbn=Command("Multi ISBN title variant","Book");Field(multiIsbn,"Isbn","9783161484100;9780306406157");Reject(delegate{Run(multiIsbn);},"CR04 multiple ISBN values are checked individually for candidates");
  var journalFaultProject=TestSdkIsolation.CreateProject();var journalFaultCommand=Command("Journal I/O fault","Book","","",one);var faultPerson=journalFaultCommand.OwnerDocument.CreateElement("author");faultPerson.SetAttribute("last","JournalFault");journalFaultCommand["record"].AppendChild(faultPerson);
  string faultPath=Path.Combine(journals,"journal-fault.xml");FileStream heldJournal=null;
  try{
   Reject(delegate{CitaviPdfImport.ExecuteCore(journalFaultProject,journalFaultCommand,journalFaultCommand.OwnerDocument.CreateElement("result"),true,faultPath,sources,attachments,delegate(int n){heldJournal=new FileStream(faultPath,FileMode.Open,FileAccess.Read,FileShare.None);throw new Exception("Journal became inaccessible after metadata");},null);},"CR05 journal I/O failure during compensation is reported");
  }finally{if(heldJournal!=null)heldJournal.Dispose();}
  var faultJournal=CitaviMacro.LoadXml(faultPath);
  Check(journalFaultProject.References.Count==0&&journalFaultProject.Persons.Count==0&&faultJournal.SelectNodes("/import/createdObject").Count==2,"CR05 journal write failure does not stop compensating remaining known objects");
  Console.WriteLine("RESULT "+tests+" import checks passed");return 0;
 }
}
