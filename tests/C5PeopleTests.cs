using System;using System.IO;using System.Xml;using System.Linq;using System.Reflection;using SwissAcademic.Citavi;
class C5PeopleTests {
 static int n;static string root;
 static void Check(bool good,string label){if(!good)throw new Exception(label);n++;Console.WriteLine("PASS C5 people "+label);}
 static void Reject(Action action,string label){bool rejected=false;try{action();}catch{rejected=true;}Check(rejected,label);}
 static XmlElement Spec(string operation,int max=10){var d=new XmlDocument();d.LoadXml("<people/>");d.DocumentElement.SetAttribute("operation",operation);d.DocumentElement.SetAttribute("maximumAffectedReferences",max.ToString());return d.DocumentElement;}
 static XmlDocument Rename(Project p,Person person,string last,string first,int max=10){var s=Spec("rename-person",max);s.SetAttribute("personId",person.Id.ToString());s.SetAttribute("LastName",last);s.SetAttribute("FirstName",first);return CitaviPeople.Prepare(p,s,"cloud:synthetic");}
 static XmlDocument Merge(Project p,Person source,Person target,int max=10){var s=Spec("merge-persons",max);s.SetAttribute("sourceId",source.Id.ToString());s.SetAttribute("targetId",target.Id.ToString());return CitaviPeople.Prepare(p,s,"cloud:synthetic");}
 static XmlDocument Replace(Project p,Reference reference,string role,params Person[] people){return ReplaceMax(p,reference,role,10,people);}
 static XmlDocument ReplaceMax(Project p,Reference reference,string role,int max,params Person[] people){var s=Spec("replace-reference-persons",max);s.SetAttribute("referenceId",reference.Id.ToString());s.SetAttribute("role",role);foreach(var person in people){var e=s.OwnerDocument.CreateElement("person");e.SetAttribute("id",person.Id.ToString());s.AppendChild(e);}return CitaviPeople.Prepare(p,s,"cloud:synthetic");}
 static XmlElement Command(XmlDocument plan){var d=new XmlDocument();d.LoadXml("<command/>");var c=d.DocumentElement;c.SetAttribute("operation",plan.DocumentElement.GetAttribute("operation"));c.SetAttribute("projectPath","cloud:synthetic");c.SetAttribute("requestId",Guid.NewGuid().ToString("N"));c.SetAttribute("planSha256",CitaviPeople.Hash(plan.DocumentElement));c.AppendChild(d.ImportNode(plan.DocumentElement,true));return c;}
 static string Apply(Project p,XmlDocument plan,Action<int> fault=null,Action guard=null){string file=Path.Combine(root,Guid.NewGuid().ToString("N")+".persons.xml");var c=Command(plan);CitaviPeople.Execute(p,c,c.OwnerDocument.CreateElement("result"),true,file,guard??delegate{},fault);return file;}
 static void Undo(Project p,string old,Action<int> fault=null){var d=new XmlDocument();d.LoadXml("<command operation='undo-persons' projectPath='cloud:synthetic'/>");d.DocumentElement.SetAttribute("requestId",Guid.NewGuid().ToString("N"));d.DocumentElement.SetAttribute("undoRequestId",CitaviMacro.LoadXml(old).DocumentElement.GetAttribute("requestId"));CitaviPeople.Undo(p,d.DocumentElement,d.CreateElement("result"),true,old,Path.Combine(root,Guid.NewGuid().ToString("N")+".persons.xml"),delegate{},fault);}
 static string Ids(System.Collections.Generic.IEnumerable<Person> list){return String.Join(",",list.Select(x=>x.Id.ToString()));}
 public static int Main(string[] args){AppDomain.CurrentDomain.AssemblyResolve+=delegate(object s,ResolveEventArgs e){string p=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,new AssemblyName(e.Name).Name+".dll");return File.Exists(p)?Assembly.LoadFrom(p):null;};try{return Test(args);}catch(Exception e){Console.WriteLine(e);return 1;}}
 static int Test(string[] args){root=Path.Combine(args[0],"cases");Directory.CreateDirectory(root);
  var p=TestSdkIsolation.CreateProject();var source=p.Persons.Add("Muler","Ada");var target=p.Persons.Add("Mueller","Ada");var other=p.Persons.Add("Other","Bo");var a=p.References.Add(ReferenceType.BookEdited);a.Title="Synthetic parent";a.Authors.Add(source);a.Editors.Add(source);var b=p.References.Add(ReferenceType.Book);b.Title="Second";b.Collaborators.Add(source);b.Organizations.Add(source);b.OthersInvolved.Add(source);b.Translators.Add(source);b.Authors.Add(other);b.Authors.Add(target);
  var child=p.References.Add(ReferenceType.Contribution);child.Title="Synthetic child";child.ParentReference=a;
  var series=p.SeriesTitles.Add("Synthetic series");series.Editors.Add(source);var serialRef=p.References.Add(ReferenceType.Book);serialRef.Title="Series member";serialRef.SeriesTitle=series;
  int peopleBefore=p.Persons.Count,refsBefore=p.References.Count;string aAuthors=Ids(a.Authors);var plan=Rename(p,source,"Müller","Adèle");
  Check(source.LastName=="Muler"&&source.FirstName=="Ada"&&Ids(a.Authors)==aAuthors,"planning does not mutate names or links");Check(plan.SelectNodes("/personPlan/before/state/references/reference").Count==4,"rename plan includes roles series member and inherited contribution");
  Reject(delegate{Rename(p,source,"Müller","Ada",3);},"explicit affected-title cap enforced");
  var file=Apply(p,plan);Check(source.LastName=="Müller"&&source.FirstName=="Adèle","rename exact Unicode SDK readback");Check(p.Persons.Count==peopleBefore&&p.References.Count==refsBefore&&Ids(a.Authors)==aAuthors,"rename preserves entities and role ordering");
  var journal=CitaviMacro.LoadXml(file);Check(journal.DocumentElement.GetAttribute("state")=="applied"&&journal.SelectNodes("//personPlan").Count==1&&journal.SelectNodes("/personJournal/steps/step[@beforeSha256 and @afterSha256]").Count==2,"rename journal contains full plan names and step states");Undo(p,file);Check(source.LastName=="Muler"&&source.FirstName=="Ada","rename undo restores first and last names");
  foreach(string role in new[]{"Authors","Editors","Collaborators"}){
   var list=(ReferencePersonCollection)typeof(Reference).GetProperty(role).GetValue(a,null);list.Clear();list.Add(source);list.Add(other);var old=Ids(list);var replacement=Replace(p,a,role,other,target);file=Apply(p,replacement);Check(Ids(list)==Ids(new[]{other,target}),role+" replace/reorder exact");Undo(p,file);Check(Ids(list)==old,role+" undo exact order");
  }
  Reject(delegate{Replace(p,a,"Organizations",target);},"replace does not silently expand approved roles");Reject(delegate{Replace(p,a,"Authors",source,source);},"duplicate replacement person rejected");
  file=Apply(p,Replace(p,a,"Authors"));Check(a.Authors.Count==0,"explicitly empty replacement clears role only");Undo(p,file);Check(a.Authors.Count==2,"empty replacement undo restores ordered list");
  a.Authors.Clear();a.Authors.Add(source);a.Authors.Add(other);a.Authors.Add(target);a.Editors.Clear();a.Editors.Add(source);a.Editors.Add(target);string oldAuthors=Ids(a.Authors),oldEditors=Ids(a.Editors),oldCollaborators=Ids(b.Collaborators);
  plan=Merge(p,source,target);file=Apply(p,plan);Check(Ids(a.Authors)==Ids(new[]{target,other})&&Ids(a.Editors)==target.Id.ToString(),"merge deduplicates at earliest position deterministically");Check(Ids(b.Collaborators)==target.Id.ToString()&&Ids(b.Organizations)==target.Id.ToString()&&Ids(b.OthersInvolved)==target.Id.ToString()&&Ids(b.Translators)==target.Id.ToString(),"merge covers all direct roles");Check(Ids(series.Editors)==target.Id.ToString(),"merge covers series editors");Check(p.Persons.Contains(source)&&p.Persons.Contains(target)&&p.Persons.Count==peopleBefore&&p.References.Count==refsBefore,"merge never deletes orphan person or reference");Undo(p,file);Check(Ids(a.Authors)==oldAuthors&&Ids(a.Editors)==oldEditors&&Ids(b.Collaborators)==oldCollaborators&&Ids(series.Editors)==source.Id.ToString(),"merge undo restores all roles series and duplicates positions");
  Reject(delegate{Merge(p,source,source);},"self merge rejected");
  plan=Rename(p,source,"New","Name");source.LastName="External";Reject(delegate{Apply(p,plan);},"stale participant name prevents any edit");source.LastName="Muler";
  plan=Merge(p,source,target);var extra=p.References.Add(ReferenceType.Book);extra.Authors.Add(source);Reject(delegate{Apply(p,plan);},"new outside link invalidates affected title inventory");extra.Authors.Clear();
  plan=Rename(p,source,"New","Name");var c=Command(plan);c.SetAttribute("planSha256",new string('0',64));Reject(delegate{CitaviPeople.Execute(p,c,c.OwnerDocument.CreateElement("result"),true,Path.Combine(root,"bad-hash.persons.xml"),delegate{});},"wrong plan hash rejected");c=Command(plan);c["personPlan"].SelectSingleNode("after/state/persons/person").Attributes["LastName"].Value="Injected";c.SetAttribute("planSha256",CitaviPeople.Hash(c["personPlan"]));Reject(delegate{CitaviPeople.Execute(p,c,c.OwnerDocument.CreateElement("result"),true,Path.Combine(root,"bad-derived.persons.xml"),delegate{});},"after state rederived even with matching malicious hash");
  plan=Rename(p,source,"New","Name");int guards=0;string failed=Path.Combine(root,"partial-rename.persons.xml");c=Command(plan);var failureResult=c.OwnerDocument.CreateElement("result");Reject(delegate{CitaviPeople.Execute(p,c,failureResult,true,failed,delegate{guards++;},delegate(int step){if(step==1)throw new Exception("synthetic fault");});},"partial rename failure reported");Check(source.LastName=="Muler"&&source.FirstName=="Ada"&&CitaviMacro.LoadXml(failed).DocumentElement.GetAttribute("state")=="rolled-back"&&guards>=3,"partial rename compensated with guard and receipt");Check(failureResult.GetAttribute("journal")==failed&&failureResult.GetAttribute("personOutcome")=="rolled-back","failed dispatcher result retains exact durable journal and compensation state");
  plan=Replace(p,a,"Authors",target,other);failed=Path.Combine(root,"partial-role.persons.xml");c=Command(plan);Reject(delegate{CitaviPeople.Execute(p,c,c.OwnerDocument.CreateElement("result"),true,failed,delegate{},delegate(int step){if(step==1)throw new Exception("after clear");});},"failure after role clear reported");Check(Ids(a.Authors)==oldAuthors&&CitaviMacro.LoadXml(failed).DocumentElement.GetAttribute("state")=="rolled-back","clear rollback restores exact prior ordering");
  plan=Merge(p,source,target);failed=Path.Combine(root,"partial-merge.persons.xml");c=Command(plan);Reject(delegate{CitaviPeople.Execute(p,c,c.OwnerDocument.CreateElement("result"),true,failed,delegate{},delegate(int step){if(step==2)throw new Exception("merge midway");});},"merge partial SDK failure reported");Check(Ids(a.Authors)==oldAuthors&&Ids(a.Editors)==oldEditors&&Ids(series.Editors)==source.Id.ToString()&&p.Persons.Count==peopleBefore&&CitaviMacro.LoadXml(failed).DocumentElement.GetAttribute("state")=="rolled-back","partial merge compensation preserves IDs entities role order and series");
  plan=Rename(p,source,"New","Name");file=Apply(p,plan);source.FirstName="external";Reject(delegate{Undo(p,file);},"undo refuses changed poststate");source.FirstName="Name";var original=CitaviMacro.LoadXml(file);original.SelectSingleNode("/personJournal/before/state/persons/person").Attributes["FirstName"].Value="forged";string altered=Path.Combine(root,"altered.persons.xml");CitaviMacro.AtomicSave(original,altered);Reject(delegate{Undo(p,altered);},"undo rejects altered journal state not covered by source plan");Undo(p,file);
  Reject(delegate{Rename(p,source,"X","Y",0);},"zero affected-title cap rejected");Reject(delegate{Rename(p,source,"X","Y",101);},"oversized affected-title cap rejected");Reject(delegate{Rename(p,source,"","Y");},"empty last name rejected");
  var unsupported=Spec("rename-person");unsupported.SetAttribute("personId",source.Id.ToString());unsupported.SetAttribute("LastName","X");unsupported.SetAttribute("FirstName","Y");unsupported.SetAttribute("UnknownField","ignored?");Reject(delegate{CitaviPeople.Prepare(p,unsupported,"cloud:synthetic");},"unknown specification field is never silently ignored");
  plan=Rename(p,source,"New","Name");c=Command(plan);failed=Path.Combine(root,"denied.persons.xml");Reject(delegate{CitaviPeople.Execute(p,c,c.OwnerDocument.CreateElement("result"),false,failed,delegate{});},"write checkbox denied before mutation");Check(!File.Exists(failed)&&source.LastName=="Muler","denial creates no journal or edit");
  Reject(delegate{Apply(p,plan,null,delegate{throw new Exception("guard");});},"guard denial before mutation");Check(source.LastName=="Muler"&&source.FirstName=="Ada","guard denial preserves state");
  failed=Path.Combine(root,"foreign-change.persons.xml");c=Command(plan);Reject(delegate{CitaviPeople.Execute(p,c,c.OwnerDocument.CreateElement("result"),true,failed,delegate{},delegate(int step){if(step==1){source.FirstName="External";throw new Exception("external state");}});},"foreign state during partial edit stops compensation");Check(source.FirstName=="External"&&CitaviMacro.LoadXml(failed).DocumentElement.GetAttribute("state")=="rollback-failed","foreign change is preserved and rollback never falsely confirmed");source.LastName="Muler";source.FirstName="Ada";
  Reject(delegate{Rename(p,source," Normalized ","Ada");},"SDK-normalized name rejected during readonly planning");Check(source.LastName=="Muler"&&source.FirstName=="Ada","normalization preflight leaves names unchanged");
  // Version check (10.0-rc1) + A-P2-5 (replace-reference-persons includes ParentReference contributions) + A-P2-4 (Undo validation).
  Check(CitaviPeople.ModuleVersion=="10.1-rc16"&&Rename(p,source,"Ver","Check").DocumentElement.GetAttribute("moduleVersion")=="10.1-rc16","people moduleVersion updated to 10.1-rc16");
  var replaceWithChild=Replace(p,a,"Editors",other);
  Check(replaceWithChild.SelectNodes("/personPlan/before/state/references/reference").Count==2&&replaceWithChild.SelectSingleNode("/personPlan/before/state/references/reference[@id='"+child.Id+"']")!=null,"replace-reference-persons includes inherited child contributions");
  Reject(delegate{ReplaceMax(p,a,"Editors",1,other);},"replace-reference-persons cap counts inherited child contributions");
  plan=Rename(p,source,"UndoGuard","Ada");file=Apply(p,plan);
  // Protected person rejected during Undo.
  source.Protected=true;Reject(delegate{Undo(p,file);},"undo rejects protected participant person");Check(source.LastName=="UndoGuard","protected rejection leaves person unchanged");source.Protected=false;
  // Forged plan/@projectKey, plan/@projectPath, empty LastName, uncleaned LastName rejected even with matching planSha256.
  foreach(string mode in new[]{"bad-plan-key","bad-plan-path","empty-last","unclean-last"}){
   var forged=CitaviMacro.LoadXml(file);var fp=forged.DocumentElement["personPlan"];
   if(mode=="bad-plan-key")fp.SetAttribute("projectKey","foreign-key");
   if(mode=="bad-plan-path")fp.SetAttribute("projectPath","cloud:foreign");
   if(mode=="empty-last"){((XmlElement)fp.SelectSingleNode("before/state/persons/person[@id='"+source.Id+"']")).SetAttribute("LastName","");((XmlElement)forged.DocumentElement.SelectSingleNode("before/state/persons/person[@id='"+source.Id+"']")).SetAttribute("LastName","");}
   if(mode=="unclean-last"){((XmlElement)fp.SelectSingleNode("before/state/persons/person[@id='"+source.Id+"']")).SetAttribute("LastName"," Untrimmed ");((XmlElement)forged.DocumentElement.SelectSingleNode("before/state/persons/person[@id='"+source.Id+"']")).SetAttribute("LastName"," Untrimmed ");}
   forged.DocumentElement.SetAttribute("planSha256",CitaviPeople.Hash(fp));
   string forgedPath=Path.Combine(root,"forged-"+mode+".persons.xml");CitaviMacro.AtomicSave(forged,forgedPath);
   Reject(delegate{Undo(p,forgedPath);},"undo rejects "+mode);
  }
  Undo(p,file);Check(source.LastName=="Muler","legitimate undo still succeeds after forged checks");
  // Forged replace-reference-persons undo targeting forbidden role Organizations rejected.
  a.Organizations.Clear();a.Organizations.Add(target);
  var forgedRoleDoc=CitaviMacro.LoadXml(Apply(p,Replace(p,a,"Editors",other)));
  var forgedRolePlan=forgedRoleDoc.DocumentElement["personPlan"];forgedRolePlan.SetAttribute("role","Organizations");
  forgedRoleDoc.DocumentElement.SetAttribute("planSha256",CitaviPeople.Hash(forgedRolePlan));
  string forgedRolePath=Path.Combine(root,"forged-role.persons.xml");CitaviMacro.AtomicSave(forgedRoleDoc,forgedRolePath);
  Reject(delegate{Undo(p,forgedRolePath);},"undo rejects forbidden role Organizations");
  a.Organizations.Clear();a.Editors.Clear();a.Editors.Add(source);a.Editors.Add(target);
  // P2-6: Backwards-compatible Undo for 10.0-test9..10.0-rc19 person journals; foreign version 9.3 rejected; Execute still requires 10.0-rc20.
  foreach(string compatVer in new[]{"10.0-test9","10.0-rc1","10.0-rc2"}){
   var compatPlan=Rename(p,source,"CompatUndo","Ada");string compatApplied=Apply(p,compatPlan);
   var compatDoc=CitaviMacro.LoadXml(compatApplied);var cp=compatDoc.DocumentElement["personPlan"];
   cp.SetAttribute("moduleVersion",compatVer);compatDoc.DocumentElement.SetAttribute("planSha256",CitaviPeople.Hash(cp));
   string compatPath=Path.Combine(root,"compat-"+compatVer+".persons.xml");CitaviMacro.AtomicSave(compatDoc,compatPath);
   Undo(p,compatPath);Check(source.LastName=="Muler"&&source.FirstName=="Ada","P2-6 undo accepts compatible "+compatVer+" person journal");
  }
  var foreignPlan=Rename(p,source,"ForeignVer","Ada");string foreignApplied=Apply(p,foreignPlan);
  var foreignDoc=CitaviMacro.LoadXml(foreignApplied);var fvp=foreignDoc.DocumentElement["personPlan"];
  fvp.SetAttribute("moduleVersion","9.3");foreignDoc.DocumentElement.SetAttribute("planSha256",CitaviPeople.Hash(fvp));
  string foreignVerPath=Path.Combine(root,"foreign-ver-93.persons.xml");CitaviMacro.AtomicSave(foreignDoc,foreignVerPath);
  Reject(delegate{Undo(p,foreignVerPath);},"P2-6 undo rejects incompatible moduleVersion 9.3");
  Undo(p,foreignApplied);Check(source.LastName=="Muler","original applied journal still undoes cleanly after 9.3 rejection");
  var oldExecPlan=Rename(p,source,"OldExec","Ada");oldExecPlan.DocumentElement.SetAttribute("moduleVersion","10.0-rc2");
  var oldExecCmd=Command(oldExecPlan);
  Reject(delegate{CitaviPeople.Execute(p,oldExecCmd,oldExecCmd.OwnerDocument.CreateElement("result"),true,Path.Combine(root,"old-exec.persons.xml"),delegate{});},"P2-6 forward Execute still requires 10.0-rc20");
  // v0.5.1: rename-person converting Organization (FirstName="", Sex=Unknown, IsOrganization=True) -> Person (FirstName="Lukas", Sex=Male, IsOrganization=False) + rollback + undo
  var orgPerson=p.Persons.Add("Lukas Huber");
  Check(orgPerson.IsOrganization&&orgPerson.Sex==SwissAcademic.Sex.Unknown&&String.IsNullOrEmpty(orgPerson.FirstName),"v0.5.1 fixture orgPerson starts as Organization with Sex=Unknown");
  var orgSpec=Spec("rename-person");orgSpec.SetAttribute("personId",orgPerson.Id.ToString());orgSpec.SetAttribute("LastName","Huber");orgSpec.SetAttribute("FirstName","Lukas");orgSpec.SetAttribute("Abbreviation","LH");
  var orgPlan=CitaviPeople.Prepare(p,orgSpec,"cloud:synthetic");
  string orgFailJournal=Path.Combine(root,"v051-org-fail.persons.xml");
  var orgFailCmd=Command(orgPlan);
  Reject(delegate{CitaviPeople.Execute(p,orgFailCmd,orgFailCmd.OwnerDocument.CreateElement("result"),true,orgFailJournal,delegate{},delegate(int idx){if(idx==2)throw new InvalidOperationException("injected step 2 failure");});},"v0.5.1 mid-step failure after FirstName triggers rollback");
  Check(CitaviMacro.LoadXml(orgFailJournal).DocumentElement.GetAttribute("state")=="rolled-back"&&orgPerson.LastName=="Lukas Huber"&&String.IsNullOrEmpty(orgPerson.FirstName)&&orgPerson.Sex==SwissAcademic.Sex.Unknown&&orgPerson.IsOrganization,"v0.5.1 rollback restores FirstName, LastName, Sex=Unknown and IsOrganization=True");
  string orgApplied=Apply(p,orgPlan);
  Check(orgPerson.FirstName=="Lukas"&&orgPerson.LastName=="Huber"&&orgPerson.Abbreviation=="LH"&&!orgPerson.IsOrganization&&orgPerson.Sex==SwissAcademic.Sex.Male,"v0.5.1 rename-person converts org to person and accepts SDK-derived Sex=Male & IsOrganization=False");
  Undo(p,orgApplied);
  Check(String.IsNullOrEmpty(orgPerson.FirstName)&&orgPerson.LastName=="Lukas Huber"&&String.IsNullOrEmpty(orgPerson.Abbreviation)&&orgPerson.Sex==SwissAcademic.Sex.Unknown&&orgPerson.IsOrganization,"v0.5.1 undo-persons restores exact original Organization state (Sex=Unknown, IsOrganization=True)");
  // Codex P1-1 regression: concurrent Sex edit after FirstName verified must stop rollback and preserve external Sex
  string orgConcJournal=Path.Combine(root,"v051-org-conc.persons.xml");
  var orgConcCmd=Command(orgPlan);
  Reject(delegate{CitaviPeople.Execute(p,orgConcCmd,orgConcCmd.OwnerDocument.CreateElement("result"),true,orgConcJournal,delegate{},delegate(int idx){if(idx==2){orgPerson.Sex=SwissAcademic.Sex.Female;throw new InvalidOperationException("concurrent sex edit");}});},"v0.5.1 concurrent Sex edit before step 2 stops rollback");
  Check(CitaviMacro.LoadXml(orgConcJournal).DocumentElement.GetAttribute("state")=="rollback-failed"&&orgPerson.Sex==SwissAcademic.Sex.Female,"v0.5.1 concurrent Sex edit preserved without false rolled-back");
  orgPerson.LastName="Lukas Huber";orgPerson.FirstName="";orgPerson.Sex=SwissAcademic.Sex.Unknown;
  // Codex P1-3 regression: equal-endpoint undo where original manual Sex differs from Citavi auto-inference on FirstName
  var manualSexPerson=p.Persons.Add("Muster","Lukas");manualSexPerson.Sex=SwissAcademic.Sex.Female;
  var eqPlan=Rename(p,manualSexPerson,"Muster","Alex");
  string eqApplied=Apply(p,eqPlan);
  Check(manualSexPerson.FirstName=="Alex"&&manualSexPerson.Sex==SwissAcademic.Sex.Female,"v0.5.1 equal-endpoint rename preserves manual Sex=Female");
  Undo(p,eqApplied);
  Check(manualSexPerson.FirstName=="Lukas"&&manualSexPerson.Sex==SwissAcademic.Sex.Female,"v0.5.1 equal-endpoint undo restores FirstName=Lukas AND preserves manual Sex=Female");
  // v0.6.0: pre-mutation uniqueness check on rename-person (PERSON_NAME_NOT_UNIQUE)
  var dupA=p.Persons.Add("Duplikat","Anna");
  var dupB=p.Persons.Add("Anders","Anna");
  bool uniqRejected=false;
  try{Rename(p,dupB,"Duplikat","Anna");}catch(Exception uex){uniqRejected=uex.Message.IndexOf("PERSON_NAME_NOT_UNIQUE",StringComparison.Ordinal)>=0;}
  Check(uniqRejected,"v0.6.0 rename-person pre-mutation check rejects duplicate target name with PERSON_NAME_NOT_UNIQUE");
  // v0.6.0: Org->Person merge-persons with deleteEmptySource=true + full Undo recreating deleted person with original Guid
  var orgDup=p.Persons.Add("Hans Keller");
  var realPerson=p.Persons.Add("Keller","Hans");
  var refOrg=p.References.Add(ReferenceType.Book);refOrg.Title="OrgMergeBook";refOrg.Authors.Add(orgDup);
  Guid orgDupGuid=orgDup.Id;
  int personsBeforeDel=p.Persons.Count;
  var delSpec=Spec("merge-persons");delSpec.SetAttribute("sourceId",orgDupGuid.ToString());delSpec.SetAttribute("targetId",realPerson.Id.ToString());delSpec.SetAttribute("deleteEmptySource","true");
  var delPlan=CitaviPeople.Prepare(p,delSpec,"cloud:synthetic");
  string delJournal=Apply(p,delPlan);
  Check(p.Persons.Count==personsBeforeDel-1&&!p.Persons.Any(x=>x.Id==orgDupGuid)&&Ids(refOrg.Authors)==realPerson.Id.ToString(),"v0.6.0 Org->Person merge-persons with deleteEmptySource=true migrates links and deletes empty source");
  Undo(p,delJournal);
  Check(p.Persons.Count==personsBeforeDel&&p.Persons.Any(x=>x.Id==orgDupGuid)&&Ids(refOrg.Authors)==orgDupGuid.ToString(),"v0.6.0 undo-persons recreates deleted source person with original Guid and restores links");
  // N20: a failed undo removes the recreated person only while nothing else has been linked to it.
  foreach(string linked in new[]{"nothing","title","series"}){
   delSpec.SetAttribute("sourceId",orgDupGuid.ToString());var again=CitaviPeople.Prepare(p,delSpec,"cloud:synthetic");string againJournal=Apply(p,again);
   var foreignTitle=p.References.Add(ReferenceType.Book);foreignTitle.Title="Foreign "+linked;var foreignSeries=p.SeriesTitles.Add("Foreign "+linked);string undoError="";
   try{Undo(p,againJournal,delegate(int index){
     var back=p.Persons.Single(x=>x.Id==orgDupGuid);if(linked=="title")foreignTitle.Editors.Add(back);if(linked=="series")foreignSeries.Editors.Add(back);throw new Exception("N20 injected");});
   }catch(Exception e){undoError=e.Message;}
   bool kept=p.Persons.Any(x=>x.Id==orgDupGuid);
   Check(undoError.Contains("N20 injected")&&kept==(linked!="nothing")&&foreignTitle.Editors.Count==(linked=="title"?1:0)&&foreignSeries.Editors.Count==(linked=="series"?1:0),"N20 failed undo keeps a new link: "+linked+" "+undoError);
   Check(undoError.Contains("bleibt im Projekt")==kept,"N20 the message names the remaining person: "+linked);
   foreignTitle.Editors.Clear();foreignSeries.Editors.Clear();
   if(kept)p.Persons.Remove(p.Persons.Single(x=>x.Id==orgDupGuid));
   Undo(p,againJournal);Check(Ids(refOrg.Authors)==orgDupGuid.ToString(),"N20 undo works afterwards: "+linked);
  }
  var orphan=p.Persons.Add("Orphan","Anna");
  orphan.Title="Dr.";orphan.MiddleName="Lee";orphan.Abbreviation="ALO";orphan.Notes="First & second";orphan.LastNameForSorting="OrphanSort";
  var orphanId=orphan.Id;var originalCreated=orphan.CreatedOn;var originalModified=orphan.ModifiedOn;
  var orphanTarget=p.Persons.Add("Survivor","Anna");
  var orphanSpec=Spec("merge-persons");orphanSpec.SetAttribute("sourceId",orphanId.ToString());orphanSpec.SetAttribute("targetId",orphanTarget.Id.ToString());
  Reject(delegate{CitaviPeople.Prepare(p,orphanSpec,"cloud:synthetic");},"orphan no-op rejected without deletion");
  orphanSpec.SetAttribute("deleteEmptySource","false");
  Reject(delegate{CitaviPeople.Prepare(p,orphanSpec,"cloud:synthetic");},"orphan no-op rejected with deletion disabled");
  orphanSpec.SetAttribute("deleteEmptySource","true");
  var orphanPlan=CitaviPeople.Prepare(p,orphanSpec,"cloud:synthetic");
  Check(orphanPlan.SelectNodes("/personPlan/before/state/references/reference").Count==0,"orphan deletion plans no edges");
  bool injected=false;
  Reject(delegate{Apply(p,orphanPlan,delegate(int index){injected=true;throw new Exception("before removal");});},"orphan removal can fail before SDK Remove");
  Check(injected&&p.Persons.Single(x=>x.Id==orphanId).Notes=="First & second","failed removal leaves source intact");
  string orphanPath=Apply(p,orphanPlan);
  var receipt=CitaviMacro.LoadXml(orphanPath);
  Check(!p.Persons.Any(x=>x.Id==orphanId)&&receipt.DocumentElement.GetAttribute("sourceDeleted")=="true"&&
   receipt.SelectNodes("/personJournal/steps/step[@kind='delete-source' and @state='verified']").Count==1&&
   receipt.DocumentElement["deletedSource"].GetAttribute("Notes")=="First & second","orphan deletion has a verified receipt and full source");
  CitaviPeople.ValidateUndoPrecheck(p,receipt.DocumentElement,"cloud:synthetic",receipt.DocumentElement.GetAttribute("requestId"));
  receipt.DocumentElement["deletedSource"].SetAttribute("Notes","changed");
  string damagedPath=Path.Combine(root,"bad-orphan.xml");CitaviMacro.AtomicSave(receipt,damagedPath);
  Reject(delegate{Undo(p,damagedPath);},"tampered orphan evidence rejected before recreation");
  Undo(p,orphanPath);
  var restored=p.Persons.Single(x=>x.Id==orphanId);
  Check(restored.Title=="Dr."&&restored.MiddleName=="Lee"&&restored.Abbreviation=="ALO"&&restored.LastNameForSorting=="OrphanSort"&&
   restored.Notes=="First & second"&&restored.CreatedOn==originalCreated&&restored.ModifiedOn==originalModified,"orphan Undo restores identity, descriptive fields and audit dates");
  restored.Protected=true;
  Reject(delegate{CitaviPeople.Prepare(p,orphanSpec,"cloud:synthetic");},"protected orphan cannot be deleted");
  restored.Protected=false;
  var link=new EntityLink(p);link.Source=restored;link.Target=a;link.Indication=EntityLink.ReferenceLinkIndication;p.EntityLinks.Add(link);
  Check(restored.EntityLinks.Any(),"orphan has a non-role entity link");
  Reject(delegate{CitaviPeople.Prepare(p,orphanSpec,"cloud:synthetic");},"orphan with entity links cannot be deleted");
  var institution=p.Persons.Add("Orphan Institute");var institutionId=institution.Id;
  Check(institution.IsOrganization&&String.IsNullOrEmpty(institution.FirstName),"synthetic orphan organization");
  orphanSpec.SetAttribute("sourceId",institutionId.ToString());
  var institutionPath=Apply(p,CitaviPeople.Prepare(p,orphanSpec,"cloud:synthetic"));
  Check(!p.Persons.Any(x=>x.Id==institutionId),"orphan organization removed");
  Undo(p,institutionPath);
  var institute=p.Persons.Single(x=>x.Id==institutionId);
  Check(institute.IsOrganization&&String.IsNullOrEmpty(institute.FirstName)&&institute.LastName=="Orphan Institute","orphan organization restored with organization flag");
  Dispatch(p,source);
  Check(TestSdkIsolation.WebStoreRequests>0&&p.Engine.Settings.General.UserName=="CitaviBridgeSynthetic","optional SDK web-store lookups intercepted by existing null test-store factory");Console.WriteLine("C5 PEOPLE CHECKS="+n);return 0;
 }
 static void Dispatch(Project p,Person person){
  string directory=Path.Combine(root,"dispatch"),oldSession=Path.Combine(directory,new string('a',32)),session=Path.Combine(directory,new string('b',32));Directory.CreateDirectory(oldSession);Directory.CreateDirectory(session);int saves=0;string applied=null;
  Func<string,XmlElement,string,string,XmlElement> send=delegate(string operation,XmlElement data,string sha,string undo){
   string id=Guid.NewGuid().ToString("N");var d=new XmlDocument();d.LoadXml("<command/>");var c=d.DocumentElement;
   foreach(var pair in new[]{new[]{"operation",operation},new[]{"requestId",id},new[]{"session","token"},new[]{"projectKey",p.Key},new[]{"projectPath",CitaviMacro.AllowedPath},new[]{"projectName",CitaviMacro.AllowedName},new[]{"projectType",CitaviMacro.AllowedProjectType},new[]{"expiresUtc",DateTime.UtcNow.AddSeconds(30).ToString("o")}})c.SetAttribute(pair[0],pair[1]);
   if(data!=null)c.AppendChild(d.ImportNode(data,true));if(sha!=null)c.SetAttribute("planSha256",sha);if(undo!=null){c.SetAttribute("undoRequestId",undo);c.SetAttribute("originalSessionToken",new string('a',32));}
   string folder=operation=="undo-persons"?session:oldSession,file=Path.Combine(folder,id+".request.xml");CitaviMacro.AtomicSave(d,file);
   CitaviMacro.ProcessRequestCoreAsync(p,file,folder,"token",p.Key,CitaviMacro.AllowedPath,true,delegate{},delegate{saves++;return System.Threading.Tasks.Task.FromResult(true);},root,root).GetAwaiter().GetResult();var receipt=CitaviMacro.LoadXml(Path.Combine(folder,id+".response.xml")).DocumentElement;if(operation=="rename-person")applied=id;return receipt;
  };
  var spec=Spec("rename-person");spec.SetAttribute("personId",person.Id.ToString());spec.SetAttribute("LastName","Dispatcher");spec.SetAttribute("FirstName","Synthetic");var reply=send("prepare-person-plan",spec,null,null);Check(reply.GetAttribute("ok")=="true"&&person.LastName=="Muler","real dispatcher prepares readonly plan");var plan=CitaviMacro.LoadXml(reply.GetAttribute("planFile"));string hash=reply.GetAttribute("planSha256");reply=send("rename-person",plan.DocumentElement,hash,null);Check(reply.GetAttribute("ok")=="true"&&person.LastName=="Dispatcher","real dispatcher applies exact person plan");reply=send("undo-persons",null,null,applied);Check(reply.GetAttribute("ok")=="true"&&person.LastName=="Muler"&&person.FirstName=="Ada","real dispatcher restores from prior session journal");Check(saves==0,"planning person edits and undo never implicitly save");
 }

}
