using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Xml;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using SwissAcademic.Citavi;

public static class CloudAttachmentPrototypeTests {
    static string root;static int checks;
    static void Check(bool value,string label){if(!value)throw new Exception(label);checks++;Console.WriteLine("PASS "+label);}
    static void Reject(Action operation,string label){try{operation();}catch{Check(true,label);return;}throw new Exception("Expected rejection: "+label);}
    static string Hash(string file){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(file))).Replace("-","").ToLowerInvariant();}
    sealed class Fixture {
        public string Dir,Source,Allowed,Staging,Journal;
        public Fixture(){Dir=Path.Combine(root,Guid.NewGuid().ToString("N").Substring(0,8));Allowed=Path.Combine(Dir,"in");Staging=Path.Combine(Dir,"st");Directory.CreateDirectory(Allowed);Directory.CreateDirectory(Staging);Source=Path.Combine(Allowed,"a.pdf");Journal=Path.Combine(Dir,"j.xml");File.WriteAllText(Source,"%PDF-1.4\nSYNTHETIC TEST ONLY",Encoding.ASCII);}
        public CloudAttachmentUpload.Prepared Prepare(){return CloudAttachmentUpload.Prepare(Source,Hash(Source),Allowed,Staging,Journal);}
        public string State(){var d=new XmlDocument();d.Load(Journal);return d.DocumentElement.GetAttribute("state");}
    }
    static CloudAttachmentUpload.Observation Observed(string status="Attached",string type="AttachmentRemote",string id="owned-location"){
        return new CloudAttachmentUpload.Observation {LocationId=id,ResourceType=type,ResourceStatus=status,TaskStatus="Completed",TaskErrorCode=""};
    }
    static CloudAttachmentUpload.Result Execute(CloudAttachmentUpload.Prepared prepared,Action guard,
        Func<Task<CloudAttachmentUpload.Observation>> upload,Func<Task> save,Func<bool> saved,
        Func<CloudAttachmentUpload.Observation> observe,CancellationToken token=default(CancellationToken),TimeSpan? timeout=null){
        return CloudAttachmentUpload.ExecutePreparedAsync(prepared,guard,upload,save,saved,observe,token,timeout??TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
    }
    public static int Main(string[] args){
        AppDomain.CurrentDomain.AssemblyResolve+=delegate(object sender,ResolveEventArgs e){var p=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,new AssemblyName(e.Name).Name+".dll");return File.Exists(p)?Assembly.LoadFrom(p):null;};
        try{root=Path.GetFullPath(args[0]);Directory.CreateDirectory(root);Run();Console.WriteLine("RESULT "+checks+" cloud attachment prototype checks passed (no cloud-project API calls; memory settings)");return 0;}
        catch(Exception ex){Console.WriteLine(ex);return 1;}
    }
    static void Run(){
        Check(!CloudAttachmentUpload.IsTestProjectName("Synthetic-OriginalProject")&&!CloudAttachmentUpload.IsTestProjectName("citavibridgetest-case")&&CloudAttachmentUpload.IsTestProjectName("CitaviBridgeTest-Synthetic"),"hard-coded test project prefix rejects originals and case variants");
        var epub=new Fixture();epub.Source=Path.Combine(epub.Allowed,"Titel.epub");
  File.WriteAllBytes(epub.Source,Convert.FromBase64String("UEsDBBQAAAAAAAAAIQBvYassFAAAABQAAAAIAAAAbWltZXR5cGVhcHBsaWNhdGlvbi9lcHViK3ppcFBLAwQUAAAAAAAAACEAVJlfkwwAAAAMAAAAFgAAAE1FVEEtSU5GL2NvbnRhaW5lci54bWw8Y29udGFpbmVyLz5QSwMEFAAAAAAAAAAhAJt9CDoKAAAACgAAAA4AAABPRUJQUy9ib29rLm9wZjxwYWNrYWdlLz5QSwECFAAUAAAAAAAAACEAb2GrLBQAAAAUAAAACAAAAAAAAAAAAAAAgAEAAAAAbWltZXR5cGVQSwECFAAUAAAAAAAAACEAVJlfkwwAAAAMAAAAFgAAAAAAAAAAAAAAgAE6AAAATUVUQS1JTkYvY29udGFpbmVyLnhtbFBLAQIUABQAAAAAAAAAIQCbfQg6CgAAAAoAAAAOAAAAAAAAAAAAAACAAXoAAABPRUJQUy9ib29rLm9wZlBLBQYAAAAAAwADALYAAACwAAAAAAA="));
  var book=epub.Prepare();
  Check(Path.GetFileName(book.StagedPdf)=="Titel.epub"&&Hash(epub.Source)==Hash(book.StagedPdf),"EPUB name and bytes preserved");
  var fake=new Fixture();fake.Source=Path.Combine(fake.Allowed,"fake.epub");File.WriteAllText(fake.Source,"%PDF-fake");
  Reject(delegate{fake.Prepare();},"renamed PDF rejected as EPUB");
  var size=new XmlDocument();size.LoadXml("<file/>");var item=size.DocumentElement;
  var cache=Path.Combine(epub.Dir,"cached.pdf");
  CloudAttachmentUpload.RecordSize(item,8700000,cache);
  Check(item.GetAttribute("sizeCheck")=="unavailable"&&!item.HasAttribute("citaviBytes"),"missing cache is not a zero byte file");
  using(var file=File.Create(cache))file.SetLength(1000000);
  CloudAttachmentUpload.RecordSize(item,8700000,cache);
  Check(item.GetAttribute("sizeCheck")=="large-difference"&&item.GetAttribute("sourceBytes")=="8700000"&&item.GetAttribute("citaviBytes")=="1000000","size loss warning");
  CloudAttachmentUpload.RecordSize(item,1000000,cache);
  Check(item.GetAttribute("sizeCheck")=="ok","matching sizes");
  var f=new Fixture();string originalHash=Hash(f.Source);var prepared=f.Prepare();
  Check(Path.GetFileName(prepared.StagedPdf)==Path.GetFileName(f.Source),"original PDF basename");
  var other=CloudAttachmentUpload.Prepare(f.Source,originalHash,f.Allowed,f.Staging,Path.Combine(f.Dir,"other.xml"));
  Check(other.StagedPdf!=prepared.StagedPdf&&Path.GetFileName(other.StagedPdf)==Path.GetFileName(f.Source),"identical basenames isolated");
        Check(Hash(f.Source)==originalHash&&Hash(prepared.StagedPdf)==originalHash&&(File.GetAttributes(prepared.StagedPdf)&FileAttributes.ReadOnly)!=0&&f.State()=="prepared","verified readonly staging preserves source and receipt");
        f=new Fixture();File.WriteAllText(f.Source,"NOT A PDF");var bad=f;Reject(delegate{bad.Prepare();},"non-PDF header rejected before SDK");
        f=new Fixture();var wrong=f;Reject(delegate{CloudAttachmentUpload.Prepare(wrong.Source,new string('0',64),wrong.Allowed,wrong.Staging,wrong.Journal);},"SHA mismatch rejected before SDK");
        f=new Fixture();var outside=f;Reject(delegate{CloudAttachmentUpload.Prepare(outside.Source,Hash(outside.Source),outside.Staging,outside.Staging,outside.Journal);},"source outside configured root rejected");
        f=new Fixture();var relative=f;Reject(delegate{CloudAttachmentUpload.Prepare("a.pdf",Hash(relative.Source),relative.Allowed,relative.Staging,relative.Journal);},"relative source path rejected");
        f=new Fixture();File.WriteAllText(f.Journal,"original receipt");var reused=f;Reject(delegate{reused.Prepare();},"existing journal path cannot be reused");Check(File.ReadAllText(f.Journal)=="original receipt","existing receipt is preserved");
        var volatileProject=TestSdkIsolation.CreateProject();var reference=new Reference(volatileProject,ReferenceType.Book,"Synthetic");volatileProject.References.Add(reference);
        f=new Fixture();var local=f;
        Reject(delegate{CloudAttachmentUpload.UploadAsync(volatileProject,reference,local.Source,Hash(local.Source),local.Allowed,local.Staging,local.Journal,delegate{},CancellationToken.None,TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();},"public adapter rejects local/volatile project even with permissive callback");
        Reject(delegate{CloudAttachmentUpload.UploadAsync(volatileProject,reference,local.Source,Hash(local.Source),local.Allowed,local.Staging,local.Journal,null,CancellationToken.None,TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();},"public adapter requires guard callback");
        // P2-3: Original-mode identity binding checks (IsBoundOriginalProject, MatchesOriginalBinding, and UploadAsync allowOriginalMode).
        string validCloudId="syntheticcloudprojectkey000000000001",otherCloudId="syntheticcloudprojectkey000000000002",origName="Mein Originalprojekt";
        Check(!CloudAttachmentUpload.IsBoundOriginalProject(null,validCloudId,origName),"IsBoundOriginalProject rejects null project");
        Check(!CloudAttachmentUpload.IsBoundOriginalProject(volatileProject,validCloudId,volatileProject.Name),"IsBoundOriginalProject rejects non-cloud volatile project");
        Check(!CloudAttachmentUpload.IsBoundOriginalProject(volatileProject,null,volatileProject.Name),"IsBoundOriginalProject rejects null cloud ID");
        Check(!CloudAttachmentUpload.IsBoundOriginalProject(volatileProject,"INVALID-ID",volatileProject.Name),"IsBoundOriginalProject rejects invalid cloud ID");
        Check(!CloudAttachmentUpload.IsBoundOriginalProject(volatileProject,validCloudId,""),"IsBoundOriginalProject rejects empty expected project name");
        Check(CloudAttachmentUpload.MatchesOriginalBinding(ProjectType.DesktopCloud,false,origName,validCloudId,validCloudId,validCloudId,origName),"MatchesOriginalBinding accepts exact bound original cloud project without test prefix");
        Check(!CloudAttachmentUpload.MatchesOriginalBinding(ProjectType.DesktopCloud,true,origName,validCloudId,validCloudId,validCloudId,origName),"MatchesOriginalBinding rejects disposed project");
        Check(!CloudAttachmentUpload.MatchesOriginalBinding(ProjectType.DesktopSQLite,false,origName,validCloudId,validCloudId,validCloudId,origName),"MatchesOriginalBinding rejects non-cloud project type");
        Check(!CloudAttachmentUpload.MatchesOriginalBinding(ProjectType.DesktopCloud,false,origName,validCloudId,validCloudId,null,origName),"MatchesOriginalBinding rejects null expectedCloudId");
        Check(!CloudAttachmentUpload.MatchesOriginalBinding(ProjectType.DesktopCloud,false,origName,validCloudId,validCloudId,"BAD_ID",origName),"MatchesOriginalBinding rejects invalid expectedCloudId");
        Check(!CloudAttachmentUpload.MatchesOriginalBinding(ProjectType.DesktopCloud,false,origName,validCloudId,validCloudId,validCloudId,""),"MatchesOriginalBinding rejects empty expectedProjectName");
        Check(!CloudAttachmentUpload.MatchesOriginalBinding(ProjectType.DesktopCloud,false,"Anderes Projekt",validCloudId,validCloudId,validCloudId,origName),"MatchesOriginalBinding rejects mismatched project name");
        Check(!CloudAttachmentUpload.MatchesOriginalBinding(ProjectType.DesktopCloud,false,origName.ToLowerInvariant(),validCloudId,validCloudId,validCloudId,origName),"MatchesOriginalBinding enforces ordinal project name match");
        Check(!CloudAttachmentUpload.MatchesOriginalBinding(ProjectType.DesktopCloud,false,origName,otherCloudId,validCloudId,validCloudId,origName),"MatchesOriginalBinding rejects mismatched info cloud ID");
        Check(!CloudAttachmentUpload.MatchesOriginalBinding(ProjectType.DesktopCloud,false,origName,validCloudId,otherCloudId,validCloudId,origName),"MatchesOriginalBinding rejects mismatched config cloud ID");
        Check(!CloudAttachmentUpload.MatchesOriginalBinding(ProjectType.DesktopCloud,false,origName,null,validCloudId,validCloudId,origName),"MatchesOriginalBinding rejects null info cloud ID");
        Check(!CloudAttachmentUpload.MatchesOriginalBinding(ProjectType.DesktopCloud,false,origName,validCloudId,null,validCloudId,origName),"MatchesOriginalBinding rejects null config cloud ID");
        Reject(delegate{CloudAttachmentUpload.UploadAsync(volatileProject,reference,local.Source,Hash(local.Source),local.Allowed,local.Staging,local.Journal,delegate{},CancellationToken.None,TimeSpan.FromSeconds(1),null,null,true,validCloudId,volatileProject.Name).GetAwaiter().GetResult();},"UploadAsync allowOriginalMode=true rejects non-cloud/volatile project");
        Reject(delegate{CloudAttachmentUpload.UploadAsync(volatileProject,reference,local.Source,Hash(local.Source),local.Allowed,local.Staging,local.Journal,delegate{},CancellationToken.None,TimeSpan.FromSeconds(1),null,null,true,null,origName).GetAwaiter().GetResult();},"UploadAsync allowOriginalMode=true rejects null cloud ID");
        Reject(delegate{CloudAttachmentUpload.UploadAsync(volatileProject,reference,local.Source,Hash(local.Source),local.Allowed,local.Staging,local.Journal,delegate{},CancellationToken.None,TimeSpan.FromSeconds(1),null,null,true,"INVALID",origName).GetAwaiter().GetResult();},"UploadAsync allowOriginalMode=true rejects invalid cloud ID");
        Reject(delegate{CloudAttachmentUpload.UploadAsync(volatileProject,reference,local.Source,Hash(local.Source),local.Allowed,local.Staging,local.Journal,delegate{},CancellationToken.None,TimeSpan.FromSeconds(1),null,null,true,validCloudId,"").GetAwaiter().GetResult();},"UploadAsync allowOriginalMode=true rejects empty project name");
        Reject(delegate{CloudAttachmentUpload.UploadAsync(volatileProject,reference,local.Source,Hash(local.Source),local.Allowed,local.Staging,local.Journal,delegate{},CancellationToken.None,TimeSpan.FromSeconds(1),null,null,false,validCloudId,origName).GetAwaiter().GetResult();},"UploadAsync allowOriginalMode=false rejects non-test original project");
        Check(volatileProject.References.Count==1&&reference.Locations.Count==0&&!File.Exists(local.Journal),"rejected public call changes no SDK objects or files");

        f=new Fixture();prepared=f.Prepare();int uploadCalls=0,saveCalls=0;var denied=prepared;
        Reject(delegate{Execute(denied,delegate{throw new Exception("Not authorized");},delegate{uploadCalls++;return Task.FromResult(Observed());},delegate{saveCalls++;return Task.CompletedTask;},delegate{return true;},delegate{return null;});},"guard denial before add is reported");
        Check(uploadCalls==0&&saveCalls==0&&f.State()=="failed-no-sdk-mutation","pre-add guard denial does not attempt SDK work");

        f=new Fixture();prepared=f.Prepare();int guardCalls=0;saveCalls=0;bool saved=false;var success=prepared;
        var result=Execute(success,delegate{guardCalls++;},delegate{return Task.FromResult(Observed("WaitingForServerTransaction"));},delegate{saveCalls++;saved=true;return Task.CompletedTask;},delegate{return saved;},delegate{return Observed(saved?"Attached":"WaitingForServerTransaction");});
        Check(guardCalls==3&&saveCalls==1&&result.SdkUploadAndSaveObserved&&!result.RemoteReadbackVerified&&f.State()=="completed-sdk-observed","SDK-observed upload/save requires pre-add/pre-save/post-save guards without claiming remote readback");
        Check(File.Exists(result.StagedPdf)&&result.LocationId=="owned-location","completed prototype keeps exact observed location and staged bytes");

        f=new Fixture();prepared=f.Prepare();var fails=prepared;saveCalls=0;
        Reject(delegate{Execute(fails,delegate{},delegate{throw new IOException("synthetic backend error");},delegate{saveCalls++;return Task.CompletedTask;},delegate{return true;},delegate{return null;});},"SDK add exception is reported");
        Check(f.State()=="unknown-after-sdk-attempt"&&saveCalls==0&&File.Exists(prepared.StagedPdf),"post-attempt error retains stage and unknown outcome without automatic rollback");

        f=new Fixture();prepared=f.Prepare();guardCalls=0;saveCalls=0;var deniedSave=prepared;
        Reject(delegate{Execute(deniedSave,delegate{guardCalls++;if(guardCalls==2)throw new Exception("Permission lost");},delegate{return Task.FromResult(Observed());},delegate{saveCalls++;return Task.CompletedTask;},delegate{return true;},delegate{return Observed();});},"permission lost before save is reported");
        Check(f.State()=="unknown-after-sdk-attempt"&&saveCalls==0,"before-save guard prevents save and preserves unknown upload outcome");

        f=new Fixture();prepared=f.Prepare();var nonremote=prepared;saveCalls=0;
        Reject(delegate{Execute(nonremote,delegate{},delegate{return Task.FromResult(Observed("Attached","AttachmentFile"));},delegate{saveCalls++;return Task.CompletedTask;},delegate{return true;},delegate{return Observed();});},"local file link is not accepted as cloud upload");
        Check(saveCalls==0&&f.State()=="unknown-after-sdk-attempt","unsupported upload observation is not called successful");

        f=new Fixture();prepared=f.Prepare();var pending=prepared;
        Reject(delegate{Execute(pending,delegate{},delegate{return Task.FromResult(Observed("WaitingForServerTransaction"));},delegate{return Task.CompletedTask;},delegate{return true;},delegate{return Observed("WaitingForServerTransaction");});},"pending transaction after save remains unconfirmed");
        Check(f.State()=="unknown-after-sdk-attempt","pending post-save transaction is journalled unknown");

        f=new Fixture();prepared=f.Prepare();var dirty=prepared;
        Reject(delegate{Execute(dirty,delegate{},delegate{return Task.FromResult(Observed());},delegate{return Task.CompletedTask;},delegate{return false;},delegate{return Observed();});},"dirty/faulted save observation cannot report completion");

        f=new Fixture();prepared=f.Prepare();var cancelled=prepared;uploadCalls=0;var cancel=new CancellationTokenSource();cancel.Cancel();
        Reject(delegate{Execute(cancelled,delegate{},delegate{uploadCalls++;return Task.FromResult(Observed());},delegate{return Task.CompletedTask;},delegate{return true;},delegate{return null;},cancel.Token);},"cancellation before SDK is reported");
        Check(uploadCalls==0&&f.State()=="failed-no-sdk-mutation","pre-SDK cancellation does not invoke upload");

        f=new Fixture();prepared=f.Prepare();var timed=prepared;var unfinished=new TaskCompletionSource<CloudAttachmentUpload.Observation>();
        Reject(delegate{Execute(timed,delegate{},delegate{return unfinished.Task;},delegate{return Task.CompletedTask;},delegate{return true;},delegate{return null;},CancellationToken.None,TimeSpan.FromMilliseconds(10));},"SDK timeout is reported");
        Check(f.State()=="unknown-after-sdk-attempt"&&File.Exists(prepared.StagedPdf),"timed-out work is not declared rolled back or retried");

        f=new Fixture();prepared=f.Prepare();File.SetAttributes(prepared.StagedPdf,FileAttributes.Normal);File.WriteAllText(prepared.StagedPdf,"changed");var changed=prepared;uploadCalls=0;
        Reject(delegate{Execute(changed,delegate{},delegate{uploadCalls++;return Task.FromResult(Observed());},delegate{return Task.CompletedTask;},delegate{return true;},delegate{return null;});},"changed staged bytes rejected before SDK call");
        Check(uploadCalls==0&&f.State()=="failed-no-sdk-mutation","staging integrity failure does not mutate SDK");

        f=new Fixture();prepared=f.Prepare();var differentId=prepared;
        Reject(delegate{Execute(differentId,delegate{},delegate{return Task.FromResult(Observed());},delegate{return Task.CompletedTask;},delegate{return true;},delegate{return Observed("Attached","AttachmentRemote","different-location");});},"final observation must refer to exact returned location ID");
        var idReceipt=new XmlDocument();idReceipt.Load(f.Journal);Check(idReceipt.DocumentElement.GetAttribute("ownedLocationId")=="owned-location"&&idReceipt.DocumentElement.GetAttribute("observedLocationId")=="different-location","ownership receipt keeps original SDK object ID separate from unexpected observations");

        foreach(string taskStatus in new[]{"Invalid","Running","Pending","WaitingForActivation","Faulted","FaultedAndHold","Cancelled"}){
            f=new Fixture();var badTask=f.Prepare();var fixture=f;
            Reject(delegate{Execute(badTask,delegate{},delegate{var o=Observed();o.TaskStatus=taskStatus;return Task.FromResult(o);},delegate{return Task.CompletedTask;},delegate{return true;},delegate{var o=Observed();o.TaskStatus=taskStatus;return o;});},"V91-03 attaching task rejected "+taskStatus);
            Check(fixture.State()=="unknown-after-sdk-attempt","V91-03 unsuccessful attaching task remains unknown "+taskStatus);
        }
        f=new Fixture();var lateFault=f.Prepare();Reject(delegate{Execute(lateFault,delegate{},delegate{return Task.FromResult(Observed());},delegate{return Task.CompletedTask;},delegate{return true;},delegate{var o=Observed();o.TaskStatus="Faulted";return o;});},"V91-03 final attaching fault after save cannot report success");
        foreach(string taskStatus in new[]{"Invalid","Pending","Faulted","Cancelled"}){
            f=new Fixture();var badSave=f.Prepare();Reject(delegate{Execute(badSave,delegate{},delegate{return Task.FromResult(Observed());},delegate{return Task.CompletedTask;},delegate{return true;},delegate{var o=Observed();o.SaveTaskObserved=true;o.SaveTaskStatus=taskStatus;return o;});},"V91-03 exposed save task rejected "+taskStatus);
        }
        f=new Fixture();var noneSave=f.Prepare();var noneResult=Execute(noneSave,delegate{},delegate{return Task.FromResult(Observed());},delegate{return Task.CompletedTask;},delegate{return true;},delegate{return Observed();});
        Check(!noneResult.SaveTaskObserved&&noneResult.SaveTaskStatus=="not-exposed","V91-02 prototype truthfully reports absent save task");
        f=new Fixture();var doneSave=f.Prepare();var doneResult=Execute(doneSave,delegate{},delegate{return Task.FromResult(Observed());},delegate{return Task.CompletedTask;},delegate{return true;},delegate{var o=Observed();o.SaveTaskObserved=true;o.SaveTaskStatus="CompletedAndHold";return o;});
        Check(doneResult.SaveTaskObserved&&doneResult.SaveTaskStatus=="CompletedAndHold","V91-03 positively finished save task accepted and exposed");
        f=new Fixture();prepared=f.Prepare();var postSave=prepared;guardCalls=0;saveCalls=0;
        Reject(delegate{Execute(postSave,delegate{guardCalls++;if(guardCalls==3)throw new Exception("Disconnected during save");},delegate{return Task.FromResult(Observed());},delegate{saveCalls++;return Task.CompletedTask;},delegate{return true;},delegate{return Observed();});},"post-save policy loss prevents a success claim");
        Check(saveCalls==1&&f.State()=="unknown-after-sdk-attempt","post-save guard denial does not claim persistence was rolled back");
        foreach(bool attemptSave in new[]{false,true}){
            f=new Fixture();var noProof=f.Prepare();int actualSaveCalls=0;
            Reject(delegate{Execute(noProof,delegate{},delegate{var o=Observed();if(!attemptSave)o.TaskStatus="FaultedAndHold";return Task.FromResult(o);},delegate{actualSaveCalls++;throw new Exception("Synthetic save failed");},delegate{return false;},delegate{return Observed();});},"C5 upload failure remains unknown "+attemptSave);
            var receipt=new XmlDocument();receipt.Load(f.Journal);
            Check(actualSaveCalls==(attemptSave?1:0)&&!receipt.DocumentElement.HasAttribute("saveEvidenceBasis"),"C5 no confirmed save means no evidence basis "+attemptSave);
        }
        f=new Fixture();var savedProof=f.Prepare();Execute(savedProof,delegate{},delegate{return Task.FromResult(Observed());},delegate{return Task.CompletedTask;},delegate{return true;},delegate{return Observed();});
        var confirmed=new XmlDocument();confirmed.Load(f.Journal);Check(confirmed.DocumentElement.GetAttribute("saveEvidenceBasis")=="save-async-and-clean-sdk-state","C5 confirmed upload save alone records evidence basis");
        // P1-3: beforeSave callback rejects expired archive before saveAttempted=true and before SaveAsync is ever invoked.
        f=new Fixture();var expiredBeforeSave=f.Prepare();int expiredSaveCalls=0;
        Reject(delegate{CloudAttachmentUpload.ExecutePreparedAsync(expiredBeforeSave,delegate{},delegate{return Task.FromResult(Observed());},delegate{expiredSaveCalls++;return Task.CompletedTask;},delegate{return true;},delegate{return Observed();},CancellationToken.None,TimeSpan.FromSeconds(2),delegate{throw new InvalidOperationException("Archiv/Pruefbeleg aelter als 24 Stunden.");}).GetAwaiter().GetResult();},"P1-3 beforeSave archive freshness rejection aborts before internal SDK save");
        var expiredReceipt=new XmlDocument();expiredReceipt.Load(f.Journal);
        Check(expiredSaveCalls==0&&expiredReceipt.DocumentElement.GetAttribute("state")=="unknown-after-sdk-attempt"&&expiredReceipt.DocumentElement.GetAttribute("saveAttempted")=="false"&&!expiredReceipt.DocumentElement.HasAttribute("saveEvidenceBasis"),"P1-3 expired archive beforeSave never calls SaveAsync and keeps saveAttempted=false");

    }
}
