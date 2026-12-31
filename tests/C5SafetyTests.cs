using System;
using System.IO;
using System.Xml;
using System.Text;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
class C5SafetyTests {
 static int n;static string root;
 static void Check(bool x,string label){if(!x)throw new Exception(label);n++;Console.WriteLine("PASS C5 "+label);}
 static void Reject(Action f,string label){bool x=false;try{f();}catch{x=true;}Check(x,label);}
 static XmlDocument Doc(string s){var x=new XmlDocument();x.LoadXml(s);return x;}
 static string Hash(string s){using(var h=System.Security.Cryptography.SHA256.Create())return BitConverter.ToString(h.ComputeHash(new UTF8Encoding(false,true).GetBytes(s))).Replace("-","").ToLowerInvariant();}
 static XmlDocument Snapshot(string title="baseline"){return Doc("<CitaviExchangeData Version='7.5.0.3'><ProjectUserSettings><UI>transient</UI></ProjectUserSettings><References><Reference id='r'><Title>"+title+"</Title><ModifiedOn>unchanged</ModifiedOn></Reference></References></CitaviExchangeData>");}
 static XmlDocument Plan(){return Doc("<comparisonPlan id='11111111111111111111111111111111' projectKey='test' projectPath='cloud:test'>"+Snapshot().OuterXml+"</comparisonPlan>");}
 static CloudWriteSafety New(string dir,string process="p:1"){return new CloudWriteSafety(dir,"test","cloud:test",process);}
 static string Folder(){string p=Path.Combine(root,Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(p);return p;}
 static CloudWriteSafety Ready(string dir){var s=New(dir);var p=Plan();s.BindPlan(p,Hash(p.OuterXml));s.Compare(Snapshot());s.RequireMutation();return s;}
 public static int Main(string[] args){AppDomain.CurrentDomain.AssemblyResolve+=delegate(object sender,ResolveEventArgs e){string f=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,new AssemblyName(e.Name).Name+".dll");return File.Exists(f)?Assembly.LoadFrom(f):null;};try{return Test(args);}catch(Exception e){Console.WriteLine(e);return 1;}}
 static int Test(string[] args){root=Path.Combine(args[0],"cases");Directory.CreateDirectory(root);
  string dir=Folder();var s=New(dir);Check(s.ComparisonRequired&&!s.PermanentSaveBlocked,"fresh runtime needs initial comparison");Reject(s.RequireMutation,"fresh runtime cannot write/save");
  var plan=Plan();Reject(delegate{s.BindPlan(plan,new string('0',64));},"altered plan hash rejected");var bad=Plan();bad.DocumentElement.SetAttribute("projectKey","foreign");Reject(delegate{s.BindPlan(bad,Hash(bad.OuterXml));},"foreign project plan rejected");
  s.BindPlan(plan,Hash(plan.OuterXml));Reject(s.RequireMutation,"binding alone never releases write lock");s.Compare(Snapshot());s.RequireMutation();Check(!s.ComparisonRequired,"exact planned baseline permits mutation");
  var changed=Snapshot("other");Reject(delegate{s.Compare(changed);},"changed field detected");Reject(s.RequireMutation,"mismatch stops writes");Reject(delegate{s.BindPlan(plan,Hash(plan.OuterXml));},"cannot replace plan while reconciliation pending");s.Compare(Snapshot());
  var ui=Snapshot();ui.SelectSingleNode("//UI").InnerText="different UI";s.Compare(ui);Check(!s.ComparisonRequired,"only transport UI excluded");
  var modified=Snapshot();modified.SelectSingleNode("//ModifiedOn").InnerText="different";Reject(delegate{s.Compare(modified);},"ModifiedOn drift is not hidden");s.Compare(Snapshot());
  var spaces=Snapshot(" ");Reject(delegate{s.Compare(spaces);},"whitespace-only leaf value is not erased by comparison");s.Compare(Snapshot());
  s.SaveFailed();Reject(s.RequireMutation,"offline failed save stops next save and writes");s=New(dir,"p:2");Check(s.ComparisonRequired,"failed save persists across restart");Reject(s.RequireMutation,"new process cannot trust dirty false");s.Compare(Snapshot());s.RequireMutation();Check(!s.ComparisonRequired,"matching plan releases comparison hold only");
  s.BlockUpload("unknown-after-sdk-attempt");s.Close();s=New(dir,"p:3");s.Compare(Snapshot());Check(s.PermanentSaveBlocked,"unknown upload lock survives clean close restart and exact comparison");Reject(s.RequireMutation,"unknown upload permanently blocks save");Reject(delegate{s.BindPlan(plan,Hash(plan.OuterXml));},"new plan cannot clear permanent upload hold");
  foreach(var status in new[]{"Pending","Running","Faulted","FaultedAndHold","Cancelled","Invalid",""}){
   dir=Folder();s=Ready(dir);s.ObserveUploadTask(status,false,"");Check(s.PermanentSaveBlocked,"upload status blocks "+status);Reject(s.RequireMutation,"no save after status "+status);
  }
  foreach(var status in new[]{"none","Completed","CompletedAndHold"}){s=Ready(Folder());s.ObserveUploadTask(status,false,"");Check(!s.PermanentSaveBlocked,"positive task status "+status);}
  s=Ready(Folder());s.ObserveUploadTask("Completed",true,"");Check(s.PermanentSaveBlocked,"running flag overrides completed label");s=Ready(Folder());s.ObserveUploadTask("Completed",false,"NotConnectedToCloud");Check(s.PermanentSaveBlocked,"task error overrides completed label");
  foreach(string receipt in new[]{"<cloudAttachmentPrototype/>","<upload state='unknown-after-sdk-attempt'/>","<upload sdkMutationAttempted='true' state='prepared'/>","<upload sdkMutationAttempted='true' state='completed-sdk-observed' sdkTaskStatus='FaultedAndHold'/>","malformed"}){
   dir=Folder();s=Ready(dir);File.WriteAllText(Path.Combine(dir,"a.upload.xml"),receipt);s.ScanReceipts();Check(s.PermanentSaveBlocked,"durable receipt locks: "+receipt);s=New(dir,"p:4");Check(s.PermanentSaveBlocked,"receipt lock persists after reopen");
  }
  dir=Folder();s=Ready(dir);File.WriteAllText(Path.Combine(dir,"a.upload.xml"),"<cloudAttachmentPrototype state='failed-no-sdk-mutation' sdkMutationAttempted='false'/>");s.ScanReceipts();Check(!s.PermanentSaveBlocked,"no SDK mutation does not claim unknown");
  dir=Folder();s=Ready(dir);s.Close();s=New(dir,"same-process");Reject(s.RequireMutation,"even clean macro reopening requires comparison");s.Compare(Snapshot());s.RequireMutation();Check(!s.ComparisonRequired,"clean reopening comparison succeeds");
  File.Delete(Path.Combine(dir,"cloud-write-safety.xml"));Reject(s.RequireMutation,"ledger deletion during session fails closed");s=New(dir,"p:5");Check(s.PermanentSaveBlocked,"missing ledger in used runtime cannot reset lock");
  dir=Folder();s=Ready(dir);File.AppendAllText(Path.Combine(dir,"safety-plan.xml")," ");Reject(s.RequireMutation,"changed stored plan fails closed");Reject(delegate{New(dir,"p:6");},"changed stored plan cannot be adopted on restart");
  // The plan is read once per content, but every check still hashes its bytes.
  dir=Folder();s=Ready(dir);string storedPlan=Path.Combine(dir,"safety-plan.xml");byte[] storedBytes=File.ReadAllBytes(storedPlan);
  for(int i=0;i<3;i++)s.RequireMutation();
  byte[] swapped=(byte[])storedBytes.Clone();swapped[Array.IndexOf(swapped,(byte)'b',new UTF8Encoding(false).GetString(storedBytes).IndexOf("baseline",StringComparison.Ordinal))]=(byte)'B';
  File.WriteAllBytes(storedPlan,swapped);Reject(s.RequireMutation,"same-length change is seen after earlier successful checks");Reject(delegate{s.Compare(Snapshot("Baseline"));},"changed bytes are never compared against");Reject(delegate{s.StoredCheckpointSnapshot();},"changed bytes are never handed out");Reject(delegate{s.StandsAtCheckpoint(Snapshot());},"changed bytes never count as the checkpoint");
  File.Delete(storedPlan);Reject(s.RequireMutation,"missing plan is seen after earlier successful checks");
  File.WriteAllBytes(storedPlan,storedBytes);s.RequireMutation();s.Compare(Snapshot());Check(s.StandsAtCheckpoint(Snapshot())&&!s.StandsAtCheckpoint(Snapshot("other")),"original bytes are accepted again");
  var nextPlan=Doc("<comparisonPlan id='33333333333333333333333333333333' projectKey='test' projectPath='cloud:test'>"+Snapshot("next").OuterXml+"</comparisonPlan>");
  s.BindPlan(nextPlan,Hash(nextPlan.OuterXml));Check(s.StandsAtCheckpoint(Snapshot("next"))&&!s.StandsAtCheckpoint(Snapshot()),"a new plan replaces the remembered state");
  s.Compare(Snapshot("next"));s.RequireMutation();Reject(delegate{s.Compare(Snapshot());},"the state before the new plan no longer passes");
  dir=Folder();s=Ready(dir);File.WriteAllText(Path.Combine(dir,"cloud-write-safety.xml"),"<broken/>");Reject(delegate{New(dir,"p:7");},"corrupt safety ledger fails closed");
  string persistent=Folder(),otherRuntime=Folder();s=Ready(persistent);File.WriteAllText(Path.Combine(otherRuntime,"prior.upload.xml"),"<upload sdkMutationAttempted='true' state='unknown-after-sdk-attempt'/>");s.ScanReceipts(otherRuntime);Check(s.PermanentSaveBlocked,"external runtime receipt taints shared project ledger");s=New(persistent,"another-runtime:99");s.Compare(Snapshot());Reject(s.RequireMutation,"different runtime cannot bypass shared permanent lock");
  dir=Folder();s=Ready(dir);s.PersonOperationFailed();Check(s.ComparisonRequired&&!s.PermanentSaveBlocked,"person failure stops writes pending plan comparison");var personFailure=CitaviMacro.LoadXml(Path.Combine(dir,"cloud-write-safety.xml"));Check(personFailure.DocumentElement.GetAttribute("reason")=="person-operation-failed-mandatory-plan-comparison","person failure receipt never claims a save attempt");
  var evidence=new SdkSaveEvidence();var result=Doc("<result/>").DocumentElement;evidence.WriteTo(result);Check(!result.HasAttribute("saveEvidenceBasis")&&result.GetAttribute("sdkSaveCompleted")=="false","no save has no evidence basis");evidence.SaveAsyncCompleted=true;evidence.WriteTo(result);Check(!result.HasAttribute("saveEvidenceBasis")&&result.GetAttribute("sdkSaveCompleted")=="false","unclean or failed post-save check never claims sdkSaveCompleted or evidence basis");evidence.SdkStateClean=true;evidence.WriteTo(result);Check(result.GetAttribute("saveEvidenceBasis")=="save-async-and-clean-sdk-state"&&result.GetAttribute("sdkSaveCompleted")=="true","completed clean save has evidence basis");
  evidence=new SdkSaveEvidence();evidence.WriteTo(result);Check(!result.HasAttribute("saveEvidenceBasis"),"reused XML element cannot retain stale save basis");
  // P3-3 / A-P2-6: AwaitBounded succeeds fast with long timeout and rejects stalled task with TimeoutException.
  CloudAttachmentUpload.AwaitBounded(Task.FromResult(true),System.Threading.CancellationToken.None,TimeSpan.FromMinutes(10)).GetAwaiter().GetResult();Check(true,"AwaitBounded cancels delay cleanly after fast task completion");
  var stalled=new TaskCompletionSource<bool>();bool timedOut=false;try{CloudAttachmentUpload.AwaitBounded(stalled.Task,System.Threading.CancellationToken.None,TimeSpan.FromMilliseconds(20)).GetAwaiter().GetResult();}catch(TimeoutException){timedOut=true;}Check(timedOut,"AwaitBounded throws TimeoutException for stalled task");
  // B-P1-5: CompareForRecovery enforces exact match outside pending-save state.
  dir=Folder();s=New(dir);var revSnap=Doc("<CitaviExchangeData Version='7.5.0.3' ConnectionIdentifier='test' Changeset='1'><References><Reference id='r'><Title>baseline</Title></Reference></References></CitaviExchangeData>");
  var revPlan=Doc("<comparisonPlan id='22222222222222222222222222222222' projectKey='test' projectPath='cloud:test'>"+revSnap.OuterXml+"</comparisonPlan>");
  s.BindPlan(revPlan,Hash(revPlan.OuterXml));s.CompareForRecovery(revSnap);Check(s.ComparisonKind=="exact","CompareForRecovery records exact comparisonKind");
  var revAdvance=Doc("<CitaviExchangeData Version='7.5.0.3' ConnectionIdentifier='test' Changeset='2'><References><Reference id='r'><Title>baseline</Title></Reference></References></CitaviExchangeData>");
  Reject(delegate{s.CompareForRecovery(revAdvance);},"CompareForRecovery rejects Changeset advance when not in pending-save state");
  // P1-1: Real status XML contract for InitialPlanBinding vs regular ComparisonRequired vs PermanentSaveBlocked vs Ready.
  var cloudOk=new CloudReadinessState{Available=true,HasCloudInfo=true,Initialized=true,Online=true,Connected=true,ReadPermission=true,WritePermission=true};
  var initSafety=New(Folder());
  var stDoc=Doc("<result/>");CitaviMacro.ApplyStatusReadiness(stDoc,stDoc.DocumentElement,cloudOk,"CitaviBridgeTest-Synthetic",true,true,true,initSafety,true);
  var stCr=stDoc.DocumentElement["cloudReadiness"];
  Check(stDoc.DocumentElement.GetAttribute("writes")=="False"&&stDoc.DocumentElement.GetAttribute("initialPlanBinding")=="true"&&stDoc.DocumentElement.GetAttribute("comparisonRequired")=="true"&&stDoc.DocumentElement.GetAttribute("safetyPlanId")==""&&stCr.GetAttribute("writeAllowed")=="False"&&stCr.GetAttribute("writeBlockReason")=="cloud-safety-initial-plan-binding","status reports cloud-safety-initial-plan-binding for fresh InitialPlanBinding with checked checkbox");
  stDoc=Doc("<result/>");CitaviMacro.ApplyStatusReadiness(stDoc,stDoc.DocumentElement,cloudOk,"CitaviBridgeTest-Synthetic",true,false,true,initSafety,true);
  Check(stDoc.DocumentElement["cloudReadiness"].GetAttribute("writeBlockReason")=="write-checkbox-disabled","status keeps write-checkbox-disabled when checkbox is unchecked during InitialPlanBinding");
  var boundCmpSafety=Ready(Folder());boundCmpSafety.SaveFailed();
  stDoc=Doc("<result/>");CitaviMacro.ApplyStatusReadiness(stDoc,stDoc.DocumentElement,cloudOk,"CitaviBridgeTest-Synthetic",true,true,true,boundCmpSafety,true);
  stCr=stDoc.DocumentElement["cloudReadiness"];
  Check(stDoc.DocumentElement.GetAttribute("writes")=="False"&&stDoc.DocumentElement.GetAttribute("initialPlanBinding")=="false"&&stDoc.DocumentElement.GetAttribute("safetyPlanId")!=""&&stCr.GetAttribute("writeAllowed")=="False"&&stCr.GetAttribute("writeBlockReason")=="cloud-safety-comparison-required","status reports cloud-safety-comparison-required after bound plan comparison hold");
  boundCmpSafety.BlockUpload("test-upload-lock");
  stDoc=Doc("<result/>");CitaviMacro.ApplyStatusReadiness(stDoc,stDoc.DocumentElement,cloudOk,"CitaviBridgeTest-Synthetic",true,true,true,boundCmpSafety,true);
  Check(stDoc.DocumentElement["cloudReadiness"].GetAttribute("writeBlockReason")=="cloud-safety-permanent-save-blocked","status reports cloud-safety-permanent-save-blocked when permanently blocked");
  var readySafety=Ready(Folder());
  stDoc=Doc("<result/>");CitaviMacro.ApplyStatusReadiness(stDoc,stDoc.DocumentElement,cloudOk,"CitaviBridgeTest-Synthetic",true,true,true,readySafety,true);
  Check(stDoc.DocumentElement.GetAttribute("writes")=="True"&&stDoc.DocumentElement["cloudReadiness"].GetAttribute("writeAllowed")=="True"&&stDoc.DocumentElement["cloudReadiness"].GetAttribute("writeBlockReason")=="","status reports writeAllowed=True and empty writeBlockReason when cloud and safety are ready");
  // AP-C5 10.0-rc1: RelationOperationFailed + Original-mode ApplyStatusReadiness + prepare-relation-plan ResetWritePermission.
  dir=Folder();s=Ready(dir);s.RelationOperationFailed();Check(s.ComparisonRequired&&!s.PermanentSaveBlocked,"relation failure stops writes pending plan comparison");
  var relFailure=CitaviMacro.LoadXml(Path.Combine(dir,"cloud-write-safety.xml"));Check(relFailure.DocumentElement.GetAttribute("reason")=="relation-operation-failed-mandatory-plan-comparison","relation failure receipt records mandatory plan comparison");
  string origCloudId="syntheticcloudprojectkey000000000001",origProjectName="Mein Originalprojekt";
  var origCloudOk=new CloudReadinessState{Available=true,HasCloudInfo=true,Initialized=true,Online=true,Connected=true,ReadPermission=true,WritePermission=true,CloudId=origCloudId,ConfiguredCloudId=origCloudId,ProjectName=origProjectName};
  stDoc=Doc("<result/>");CitaviMacro.ApplyStatusReadiness(stDoc,stDoc.DocumentElement,origCloudOk,origProjectName,false,true,true,readySafety,true,true,origCloudId);
  Check(stDoc.DocumentElement.GetAttribute("writes")=="True"&&stDoc.DocumentElement["cloudReadiness"].GetAttribute("writeAllowed")=="True"&&stDoc.DocumentElement["cloudReadiness"].GetAttribute("configuredOriginalWrites")=="True"&&stDoc.DocumentElement["cloudReadiness"].GetAttribute("pdfImportSupported")=="true","original mode status reports writeAllowed=True for exact bound project");
  var wrongOrigState=new CloudReadinessState{Available=true,HasCloudInfo=true,Initialized=true,Online=true,Connected=true,ReadPermission=true,WritePermission=true,CloudId="syntheticcloudprojectkey000000000002",ConfiguredCloudId="syntheticcloudprojectkey000000000002",ProjectName=origProjectName};
  stDoc=Doc("<result/>");CitaviMacro.ApplyStatusReadiness(stDoc,stDoc.DocumentElement,wrongOrigState,origProjectName,false,true,true,readySafety,true,true,origCloudId);
  Check(stDoc.DocumentElement.GetAttribute("writes")=="False"&&stDoc.DocumentElement["cloudReadiness"].GetAttribute("writeBlockReason")=="cloud-original-id-mismatch","original mode status blocks mismatched cloud ID");
  stDoc=Doc("<result/>");CitaviMacro.ApplyStatusReadiness(stDoc,stDoc.DocumentElement,origCloudOk,origProjectName,false,true,true,initSafety,true,true,origCloudId);
  Check(stDoc.DocumentElement.GetAttribute("writes")=="False"&&stDoc.DocumentElement["cloudReadiness"].GetAttribute("writeBlockReason")=="cloud-safety-initial-plan-binding","original mode status reports cloud-safety-initial-plan-binding for fresh safety state");
  // P2-New: Atomic <preparedPlans> embedded directly inside cloud-write-safety.xml (no prepared-plans.xml), FIFO cap 100, restart reload, and tamper rejection.
  dir=Folder();s=Ready(dir);
  string prepSess=new string('a',32),prepReq1=Guid.NewGuid().ToString("N"),prepHash1=new string('1',64);
  s.RecordPreparation(prepSess,prepReq1,prepHash1);
  Check(!File.Exists(Path.Combine(dir,"prepared-plans.xml")),"P2-New RecordPreparation creates no separate prepared-plans.xml file");
  var embeddedDoc=CitaviMacro.LoadXml(Path.Combine(dir,"cloud-write-safety.xml")).DocumentElement;
  Check(!embeddedDoc.HasAttribute("preparedPlansSha256")&&embeddedDoc.SelectNodes("preparedPlans/prepared").Count==1,"P2-New preparedPlans stored directly inside cloud-write-safety.xml");
  var reloadedSafety=New(dir,"p:prep-reload");reloadedSafety.Compare(Snapshot());
  reloadedSafety.RequirePreparedPlan(prepSess,prepReq1,prepHash1);Check(true,"P2-New restart loads embedded preparedPlans atomically from cloud-write-safety.xml");
  string lastPrepReq=null,lastPrepHash=null;
  for(int pi=0;pi<100;pi++){lastPrepReq=Guid.NewGuid().ToString("N");lastPrepHash=pi.ToString("x64");reloadedSafety.RecordPreparation(prepSess,lastPrepReq,lastPrepHash);}
  var cappedDoc=CitaviMacro.LoadXml(Path.Combine(dir,"cloud-write-safety.xml")).DocumentElement;
  Check(cappedDoc.SelectNodes("preparedPlans/prepared").Count==100,"P2-New preparedPlans enforces FIFO cap of 100 entries");
  Reject(delegate{reloadedSafety.RequirePreparedPlan(prepSess,prepReq1,prepHash1);},"P2-New oldest prepared plan evicted by FIFO cap");
  reloadedSafety.RequirePreparedPlan(prepSess,lastPrepReq,lastPrepHash);Check(true,"P2-New newest prepared plan retained under FIFO cap");
  string tamperDir=Folder();var ts=Ready(tamperDir);ts.RecordPreparation(prepSess,Guid.NewGuid().ToString("N"),new string('2',64));
  var badPrepDoc=CitaviMacro.LoadXml(Path.Combine(tamperDir,"cloud-write-safety.xml"));
  badPrepDoc.DocumentElement["preparedPlans"]["prepared"].SetAttribute("planSha256","not-a-sha");
  CitaviMacro.AtomicSave(badPrepDoc,Path.Combine(tamperDir,"cloud-write-safety.xml"));
  Reject(delegate{New(tamperDir,"p:tampered-prep");},"P2-New tampered embedded preparedPlans fails closed on restart");
  Reject(delegate{ts.RequirePreparedPlan(prepSess,Guid.NewGuid().ToString("N"),new string('2',64));},"P2-New in-session tampering of cloud-write-safety.xml fails closed via RequireState");
  DispatchIntegration();Console.WriteLine("C5 SAFETY CHECKS="+n);return 0;
 }
 static void DispatchIntegration(){
  // Real dispatcher plus volatile SDK project; callback is the save boundary,
  // not a Citavi process or cloud connection. No live database is opened.
  var p=TestSdkIsolation.CreateProject();string dir=Folder(),session=Path.Combine(dir,"session");Directory.CreateDirectory(session);var safety=Ready(Folder());int saves=0;
  Func<Task> save=delegate{saves++;throw new InvalidOperationException("offline failed save");};
  Func<string,XmlDocument> send=delegate(string op){string id=Guid.NewGuid().ToString("N");var c=Doc("<command/>").DocumentElement;
   foreach(var pair in new[]{new[]{"operation",op},new[]{"requestId",id},new[]{"session","token"},new[]{"projectKey",p.Key},new[]{"projectPath",CitaviMacro.AllowedPath},new[]{"projectName",CitaviMacro.AllowedName},new[]{"projectType",CitaviMacro.AllowedProjectType},new[]{"expiresUtc",DateTime.UtcNow.AddSeconds(30).ToString("o")}})c.SetAttribute(pair[0],pair[1]);
   string file=Path.Combine(session,id+".request.xml");CitaviMacro.AtomicSave(c.OwnerDocument,file);CitaviMacro.ProcessRequestCoreAsync(p,file,session,"token",p.Key,CitaviMacro.AllowedPath,true,delegate{},save,dir,dir,null,safety,true).GetAwaiter().GetResult();return CitaviMacro.LoadXml(Path.Combine(session,id+".response.xml"));};
  var reply=send("save");Check(reply.DocumentElement.GetAttribute("ok")=="false"&&saves==1&&safety.ComparisonRequired,"dispatcher failed save marks mandatory comparison");send("save");Check(saves==1,"dispatcher does not call SDK save a second time after failure");safety.Compare(Snapshot());safety.BlockUpload("unknown-after-sdk-attempt");send("save");Check(saves==1,"dispatcher refuses save after unknown upload");reply=send("status");Check(reply.DocumentElement.GetAttribute("ok")=="true"&&reply.DocumentElement.GetAttribute("writes")=="False","read status still available and truthful while blocked");
  // A-P2-6: Timeout in save callback triggers safety.SaveFailed() and blocks subsequent saves.
  string timeoutDir=Folder(),timeoutSession=Path.Combine(timeoutDir,"s");Directory.CreateDirectory(timeoutSession);var timeoutSafety=Ready(Folder());
  string tid=Guid.NewGuid().ToString("N");var tc=Doc("<command/>").DocumentElement;
  foreach(var pair in new[]{new[]{"operation","save"},new[]{"requestId",tid},new[]{"session","token"},new[]{"projectKey",p.Key},new[]{"projectPath",CitaviMacro.AllowedPath},new[]{"projectName",CitaviMacro.AllowedName},new[]{"projectType",CitaviMacro.AllowedProjectType},new[]{"expiresUtc",DateTime.UtcNow.AddSeconds(30).ToString("o")}})tc.SetAttribute(pair[0],pair[1]);
  string tfile=Path.Combine(timeoutSession,tid+".request.xml");CitaviMacro.AtomicSave(tc.OwnerDocument,tfile);
  var hang=new TaskCompletionSource<bool>();
  CitaviMacro.ProcessRequestCoreAsync(p,tfile,timeoutSession,"token",p.Key,CitaviMacro.AllowedPath,true,delegate{},delegate{return CloudAttachmentUpload.AwaitBounded(hang.Task,System.Threading.CancellationToken.None,TimeSpan.FromMilliseconds(20));},timeoutDir,timeoutDir,null,timeoutSafety,true).GetAwaiter().GetResult();
  var treply=CitaviMacro.LoadXml(Path.Combine(timeoutSession,tid+".response.xml")).DocumentElement;
  Check(treply.GetAttribute("ok")=="false"&&timeoutSafety.ComparisonRequired,"save timeout fails closed and marks mandatory comparison");
  // A-P2-7: status scans session receipts BEFORE deriving writes attribute.
  string scanDir=Folder(),scanSession=Path.Combine(scanDir,"s");Directory.CreateDirectory(scanSession);var scanSafety=Ready(Folder());
  File.WriteAllText(Path.Combine(scanSession,"bad.upload.xml"),"<cloudAttachmentPrototype state='unknown-after-sdk-attempt' sdkMutationAttempted='true'/>");
  string sid=Guid.NewGuid().ToString("N");var sc=Doc("<command/>").DocumentElement;
  foreach(var pair in new[]{new[]{"operation","status"},new[]{"requestId",sid},new[]{"session","token"},new[]{"projectKey",p.Key},new[]{"projectPath",CitaviMacro.AllowedPath},new[]{"projectName",CitaviMacro.AllowedName},new[]{"projectType",CitaviMacro.AllowedProjectType},new[]{"expiresUtc",DateTime.UtcNow.AddSeconds(30).ToString("o")}})sc.SetAttribute(pair[0],pair[1]);
  string sfile=Path.Combine(scanSession,sid+".request.xml");CitaviMacro.AtomicSave(sc.OwnerDocument,sfile);
  CitaviMacro.ProcessRequestCoreAsync(p,sfile,scanSession,"token",p.Key,CitaviMacro.AllowedPath,true,delegate{},delegate{return Task.FromResult(true);},scanDir,scanDir,null,scanSafety,true).GetAwaiter().GetResult();
  var sreply=CitaviMacro.LoadXml(Path.Combine(scanSession,sid+".response.xml")).DocumentElement;
  Check(sreply.GetAttribute("ok")=="true"&&sreply.GetAttribute("writes")=="False"&&sreply.GetAttribute("permanentSaveBlocked")=="true","status scans runtime receipts before building writes attribute");
  // A-P1-1: non-GUID, missing/cancelled, and malformed requests never throw; malformed claimed request resets checkbox fail-closed.
  string claimDir=Folder(),claimSession=Path.Combine(claimDir,"s");Directory.CreateDirectory(claimSession);
  string nonGuid=Path.Combine(claimSession,"not-a-guid.request.xml");File.WriteAllText(nonGuid,"<broken");
  bool callbackHit=false;
  bool nonGuidDone=CitaviMacro.ProcessRequestCoreAsync(p,nonGuid,claimSession,"token",p.Key,CitaviMacro.AllowedPath,true,delegate{},delegate{return Task.FromResult(true);},claimDir,claimDir,null,null,false,false,false,delegate(string op,bool ok){callbackHit=true;}).GetAwaiter().GetResult();
  Check(!nonGuidDone&&!callbackHit,"non-GUID request ignored without throwing or callback");
  string missingFile=Path.Combine(claimSession,Guid.NewGuid().ToString("N")+".request.xml");
  bool missingDone=CitaviMacro.ProcessRequestCoreAsync(p,missingFile,claimSession,"token",p.Key,CitaviMacro.AllowedPath,true,delegate{},delegate{return Task.FromResult(true);},claimDir,claimDir,null,null,false,false,false,delegate(string op,bool ok){callbackHit=true;}).GetAwaiter().GetResult();
  Check(!missingDone&&!callbackHit,"cancelled/missing request ignored without throwing or callback");
  string badId=Guid.NewGuid().ToString("N"),badFile=Path.Combine(claimSession,badId+".request.xml");File.WriteAllText(badFile,"<broken");
  string reportedOp="unset";bool reportedOk=true;
  bool badDone=CitaviMacro.ProcessRequestCoreAsync(p,badFile,claimSession,"token",p.Key,CitaviMacro.AllowedPath,true,delegate{},delegate{return Task.FromResult(true);},claimDir,claimDir,null,null,false,false,false,delegate(string op,bool ok){reportedOp=op;reportedOk=ok;}).GetAwaiter().GetResult();
  var badReply=CitaviMacro.LoadXml(Path.Combine(claimSession,badId+".response.xml")).DocumentElement;
  using(var cb=new System.Windows.Forms.CheckBox()){cb.Checked=true;CitaviMacro.ResetWritePermission(cb,reportedOp,reportedOk);Check(badDone&&badReply.GetAttribute("ok")=="false"&&reportedOp==""&&!reportedOk&&!cb.Checked,"malformed claimed request writes error reply and resets checkbox fail-closed");}
  using(var cb=new System.Windows.Forms.CheckBox()){cb.Checked=true;CitaviMacro.ResetWritePermission(cb,null);Check(!cb.Checked,"ResetWritePermission fails closed on null operation");}
  using(var cb=new System.Windows.Forms.CheckBox()){cb.Checked=true;CitaviMacro.ResetWritePermission(cb,"prepare-relation-plan");Check(cb.Checked,"read-only prepare-relation-plan preserves write checkbox");}
  using(var cb=new System.Windows.Forms.CheckBox()){cb.Checked=true;CitaviMacro.ResetWritePermission(cb,"apply-write-plan",false);Check(!cb.Checked,"failed mutation resets write checkbox");}
  // P2-4: Failed recognized read operation (get-field with ok=false) resets write checkbox fail-closed, while successful status preserves it.
  string gfId=Guid.NewGuid().ToString("N"),gfFile=Path.Combine(claimSession,gfId+".request.xml");
  var gfCmd=Doc("<command/>").DocumentElement;
  foreach(var pair in new[]{new[]{"operation","get-field"},new[]{"requestId",gfId},new[]{"session","token"},new[]{"projectKey",p.Key},new[]{"projectPath",CitaviMacro.AllowedPath},new[]{"projectName",CitaviMacro.AllowedName},new[]{"projectType",CitaviMacro.AllowedProjectType},new[]{"expiresUtc",DateTime.UtcNow.AddSeconds(30).ToString("o")},new[]{"id",Guid.NewGuid().ToString()},new[]{"field","Title"}})gfCmd.SetAttribute(pair[0],pair[1]);
  CitaviMacro.AtomicSave(gfCmd.OwnerDocument,gfFile);
  string gfOp="unset";bool gfOk=true;
  bool gfDone=CitaviMacro.ProcessRequestCoreAsync(p,gfFile,claimSession,"token",p.Key,CitaviMacro.AllowedPath,true,delegate{},delegate{return Task.FromResult(true);},claimDir,claimDir,null,null,false,false,false,delegate(string op,bool ok){gfOp=op;gfOk=ok;}).GetAwaiter().GetResult();
  var gfReply=CitaviMacro.LoadXml(Path.Combine(claimSession,gfId+".response.xml")).DocumentElement;
  using(var cb=new System.Windows.Forms.CheckBox()){cb.Checked=true;CitaviMacro.ResetWritePermission(cb,gfOp,gfOk);Check(gfDone&&gfReply.GetAttribute("ok")=="false"&&gfOp=="get-field"&&!gfOk&&!cb.Checked,"P2-4 failed get-field (ok=false) resets write checkbox");}
  string okStId=Guid.NewGuid().ToString("N"),okStFile=Path.Combine(claimSession,okStId+".request.xml");
  var okStCmd=Doc("<command/>").DocumentElement;
  foreach(var pair in new[]{new[]{"operation","status"},new[]{"requestId",okStId},new[]{"session","token"},new[]{"projectKey",p.Key},new[]{"projectPath",CitaviMacro.AllowedPath},new[]{"projectName",CitaviMacro.AllowedName},new[]{"projectType",CitaviMacro.AllowedProjectType},new[]{"expiresUtc",DateTime.UtcNow.AddSeconds(30).ToString("o")}})okStCmd.SetAttribute(pair[0],pair[1]);
  CitaviMacro.AtomicSave(okStCmd.OwnerDocument,okStFile);
  string stOp="unset";bool stOk=false;
  bool stDone=CitaviMacro.ProcessRequestCoreAsync(p,okStFile,claimSession,"token",p.Key,CitaviMacro.AllowedPath,true,delegate{},delegate{return Task.FromResult(true);},claimDir,claimDir,null,null,false,false,false,delegate(string op,bool ok){stOp=op;stOk=ok;}).GetAwaiter().GetResult();
  using(var cb=new System.Windows.Forms.CheckBox()){cb.Checked=true;CitaviMacro.ResetWritePermission(cb,stOp,stOk);Check(stDone&&stOp=="status"&&stOk&&cb.Checked,"P2-4 successful status preserves write checkbox");}
  // Duplicates are reported as failed. A status request is still read-only.
  foreach(string duplicateOperation in new[]{"status","apply-write-plan"}){
   okStCmd.SetAttribute("operation",duplicateOperation);
   string dupFile=Path.Combine(claimSession,okStId+".request.xml");
   CitaviMacro.AtomicSave(okStCmd.OwnerDocument,dupFile);
   string dupOp="unset";bool dupOk=true;bool dupCallbackHit=false;
   bool dupDone=CitaviMacro.ProcessRequestCoreAsync(p,dupFile,claimSession,"token",p.Key,CitaviMacro.AllowedPath,true,delegate{},delegate{return Task.FromResult(true);},claimDir,claimDir,null,null,false,false,false,delegate(string op,bool ok){dupCallbackHit=true;dupOp=op;dupOk=ok;}).GetAwaiter().GetResult();
   using(var cb=new System.Windows.Forms.CheckBox()){
    cb.Checked=true;
    if(dupCallbackHit)CitaviMacro.ResetWritePermission(cb,dupOp,dupOk);
    Check(!dupDone&&dupCallbackHit&&!dupOk&&dupOp==duplicateOperation&&cb.Checked==(duplicateOperation=="status"),
     "quarantine reports failure and only preserves read-only permission for "+duplicateOperation);
   }
  }
 }
}
