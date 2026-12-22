// Guarded cloud TEST upload backend, composed into the macro by the initializers.
// Uses only SDK APIs in an already-open, explicitly guarded cloud TEST project.
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using SwissAcademic.Citavi;

public static class CloudAttachmentUpload {
    public const string RequiredTestProjectPrefix="CitaviBridgeTest-";
    internal static bool IsTestProjectName(string name){return (name??"").StartsWith(RequiredTestProjectPrefix,StringComparison.Ordinal);}
    public sealed class Result {
        public string LocationId, JournalPath, StagedPdf, LocalSha256;
        public long SourceBytes;
        public bool SdkUploadAndSaveObserved;
        // Neither a local cache hash nor an SDK status is an independent remote readback.
        public bool RemoteReadbackVerified;
        public bool SaveTaskObserved;
        public string SaveTaskStatus;
    }
    internal sealed class Prepared {
        internal string SourcePdf, StagedPdf, Hash, JournalPath;
        internal XmlDocument Document;
        internal XmlElement Root {get{return Document.DocumentElement;}}
    }
    internal sealed class Observation {
        internal string LocationId, ResourceType, ResourceStatus, TaskStatus, TaskErrorCode;
        internal bool SaveTaskObserved;
        internal string SaveTaskStatus,SaveTaskErrorCode;
    }

    internal static bool MatchesOriginalBinding(ProjectType projectType,bool disposed,string actualName,string infoCloudId,string configCloudId,string expectedCloudId,string expectedProjectName) {
        if(disposed||projectType!=ProjectType.DesktopCloud)return false;
        if(String.IsNullOrWhiteSpace(expectedCloudId)||!Regex.IsMatch(expectedCloudId,@"\A[a-z][a-z0-9]{30,60}\z",System.Text.RegularExpressions.RegexOptions.CultureInvariant))return false;
        if(String.IsNullOrWhiteSpace(expectedProjectName)||!String.Equals(actualName,expectedProjectName,StringComparison.Ordinal))return false;
        return String.Equals(infoCloudId,expectedCloudId,StringComparison.Ordinal)&&String.Equals(configCloudId,expectedCloudId,StringComparison.Ordinal);
    }
    internal static bool IsBoundOriginalProject(Project project,string expectedCloudId,string expectedProjectName) {
        if(project==null)return false;
        var config=project.DesktopProjectConfiguration;var info=config==null?null:config.CloudProjectInfo;
        return MatchesOriginalBinding(project.ProjectType,project.IsDisposed,project.Name,info==null?null:info.ConnectionIdentifier,config==null?null:config.ConnectionIdentifier,expectedCloudId,expectedProjectName);
    }

    public static async Task<Result> UploadAsync(Project project,Reference target,
        string sourcePdf,string expectedSha256,string allowedSourceRoot,string stagingRoot,
        string journalPath,Action guard,CancellationToken cancellationToken,TimeSpan timeout,Action beforeSdkAttempt=null,Action beforeSave=null,
        bool allowOriginalMode=false,string expectedCloudId=null,string expectedProjectName=null) {
        if(guard==null)throw new ArgumentNullException("guard");
        bool identityOk=allowOriginalMode?IsBoundOriginalProject(project,expectedCloudId,expectedProjectName):IsTestProjectName(project==null?null:project.Name);
        if(project==null||target==null||project.IsDisposed||project.ProjectType!=ProjectType.DesktopCloud||!identityOk||
            target.Project!=project||!project.References.Contains(target))
            throw new InvalidOperationException(allowOriginalMode?"An existing reference in the exact bound cloud ORIGINAL project is required.":"An existing reference in an explicitly guarded cloud TEST project is required.");
        // The callback must pin the logical cloud identifier, test mode, project object,
        // write permission, online status and any deployment-specific readiness policy.
        // Type DesktopCloud alone is not an authorization decision.
        guard();
        ValidateTimeout(timeout);
        cancellationToken.ThrowIfCancellationRequested();
        var prepared=Prepare(sourcePdf,expectedSha256,allowedSourceRoot,stagingRoot,journalPath);
        prepared.Root.SetAttribute("referenceId",target.Id.ToString());
        var baseline=target.Locations.Select(x=>x.Id.ToString()).ToArray();
        prepared.Root.SetAttribute("beforeLocationIds",String.Join(",",baseline));Save(prepared);
        Location added=null;
        BackgroundTask attaching=null;
        bool saveTaskObserved=false;string saveTaskStatus="not-exposed",saveTaskError="";
        Func<BackgroundTask,Task> awaitSaveTask=async delegate(BackgroundTask task){
            if(task==null)return;
            saveTaskObserved=true;saveTaskStatus=task.Status.ToString();saveTaskError=task.ErrorInfo==null?"":task.ErrorInfo.ErrorCode.ToString();
            try{await AwaitBounded(task.AwaitBackgroundTask(),cancellationToken,timeout);}
            finally{saveTaskStatus=task.Status.ToString();saveTaskError=task.ErrorInfo==null?"":task.ErrorInfo.ErrorCode.ToString();}
            RequireTaskFinished(saveTaskStatus,false,saveTaskError);
            if(task.IsRunningOrPending)throw new InvalidOperationException("Save task remains running or pending.");
        };
        Func<Observation> observe=delegate {
            if(added==null)return null;
            return new Observation {LocationId=added.Id.ToString(),ResourceType=added.Address.LinkedResourceType.ToString(),
                ResourceStatus=added.Address.LinkedResourceStatus.ToString(),TaskStatus=attaching==null?"none":attaching.Status.ToString(),
                TaskErrorCode=attaching==null||attaching.ErrorInfo==null?"":attaching.ErrorInfo.ErrorCode.ToString(),
                SaveTaskObserved=saveTaskObserved,SaveTaskStatus=saveTaskStatus,SaveTaskErrorCode=saveTaskError};
        };
        try {
            return await ExecutePreparedAsync(prepared,guard,async delegate {
                // No manual writes to Citavi's ProjectCache or attachment cache folders.
                guard();if(beforeSdkAttempt!=null)beforeSdkAttempt();
                added=target.Locations.Add(prepared.StagedPdf,AttachmentAction.Copy,AttachmentNaming.Keep);
                prepared.Root.SetAttribute("locationId",added.Id.ToString());
                prepared.Root.SetAttribute("ownedLocationId",added.Id.ToString());
                prepared.Root.SetAttribute("locationOwnership","returned-by-this-sdk-call");Save(prepared);
                attaching=added.Address.GetAttachingTask();
                if(attaching!=null)await AwaitBounded(attaching.AwaitBackgroundTask(),cancellationToken,timeout);
                return observe();
            },async delegate {
                var before=project.SaveTask;
                if(before!=null){saveTaskObserved=true;saveTaskStatus=before.Status.ToString();saveTaskError=before.ErrorInfo==null?"":before.ErrorInfo.ErrorCode.ToString();}
                // beforeSave runs in ExecutePreparedAsync prior to saveAttempted=true.
                try{await project.SaveAsync();}
                finally{var exposed=project.SaveTask??before;if(exposed!=null){saveTaskObserved=true;saveTaskStatus=exposed.Status.ToString();saveTaskError=exposed.ErrorInfo==null?"":exposed.ErrorInfo.ErrorCode.ToString();}}
                var after=project.SaveTask;await awaitSaveTask(before);if(!Object.ReferenceEquals(before,after))await awaitSaveTask(after);
            },
                delegate {return !project.IsDirty&&!project.IsSaveFaulted&&!project.IsSaving&&project.UnsavedChangesCount==0;},
                observe,cancellationToken,timeout,beforeSave);
        } catch {
            // Add may mutate a collection and then throw before returning an object.
            // Log observations; never assume ownership or delete such locations.
            if(added==null&&prepared.Root.GetAttribute("sdkMutationAttempted")=="true") {
                foreach(var location in target.Locations.Where(x=>!baseline.Contains(x.Id.ToString()))) {
                    var node=prepared.Document.CreateElement("observedLocationAfterFailure");
                    node.SetAttribute("id",location.Id.ToString());node.SetAttribute("ownership","unproven");prepared.Root.AppendChild(node);
                }
                TrySave(prepared);
            }
            throw;
        }
    }

    static void ValidateTimeout(TimeSpan timeout) {
        if(timeout<=TimeSpan.Zero||timeout>TimeSpan.FromMinutes(10))throw new ArgumentOutOfRangeException("timeout");
    }
    internal static string LocalPath(string path,string label) {
        if(String.IsNullOrWhiteSpace(path)||!Path.IsPathRooted(path))throw new ArgumentException(label+" must be an absolute local path.");
        string full=Path.GetFullPath(path);
        if(full.StartsWith("\\",StringComparison.Ordinal)||full.Substring(Path.GetPathRoot(full).Length).Contains(':'))
            throw new ArgumentException(label+" must not be UNC or an alternate data stream.");
        for(string current=full;!String.IsNullOrEmpty(current);current=Path.GetDirectoryName(current))
            if((File.Exists(current)||Directory.Exists(current))&&(File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)
                throw new ArgumentException(label+" must not traverse a reparse point.");
        return full;
    }
    static string Hex(byte[] value){return BitConverter.ToString(value).Replace("-","").ToLowerInvariant();}
    static string Hash(string path) {
        using(var source=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var sha=SHA256.Create())return Hex(sha.ComputeHash(source));
    }

    internal static void ValidateHeader(Stream input,string path,bool allowEpub){
        string extension=Path.GetExtension(path).ToLowerInvariant();
        if(extension==".pdf"){
            var header=new byte[5];
            if(input.Read(header,0,5)!=5||Encoding.ASCII.GetString(header)!="%PDF-")
                throw new ArgumentException("PDF-Dateikopf stimmt nicht.");
            return;
        }
        if(extension!=".epub"||!allowEpub)throw new ArgumentException("Nur PDF oder EPUB an einem bestehenden Titel.");
        // EPUB OCF: first local member is the uncompressed mimetype, without extra fields.
        byte[] prefix=new byte[58];
        if(input.Read(prefix,0,prefix.Length)!=prefix.Length||BitConverter.ToUInt32(prefix,0)!=0x04034b50||
           (prefix[6]&1)!=0||BitConverter.ToUInt16(prefix,8)!=0||BitConverter.ToUInt16(prefix,26)!=8||
           BitConverter.ToUInt16(prefix,28)!=0||Encoding.ASCII.GetString(prefix,30,28)!="mimetypeapplication/epub+zip")
            throw new ArgumentException("Ungueltiger EPUB-Dateikopf.");
        // Inspect bounded ZIP metadata only. The macro has no ZipArchive reference.
        // Reject split/ZIP64 containers. No entry is decompressed or written.
        int tailLength=(int)Math.Min(input.Length,65557L);
        var reader=new BinaryReader(input,Encoding.UTF8,true);
        input.Position=input.Length-tailLength;
        byte[] tail=reader.ReadBytes(tailLength);
        int end=tail.Length-22;
        while(end>=0&&(BitConverter.ToUInt32(tail,end)!=0x06054b50u||end+22+BitConverter.ToUInt16(tail,end+20)!=tail.Length))end--;
        if(end<0||BitConverter.ToUInt32(tail,end+4)!=0||BitConverter.ToUInt16(tail,end+8)!=BitConverter.ToUInt16(tail,end+10))
            throw new ArgumentException("Ungueltiges EPUB-Verzeichnis.");
        long directory=BitConverter.ToUInt32(tail,end+16),length=BitConverter.ToUInt32(tail,end+12);
        int count=BitConverter.ToUInt16(tail,end+10);
        if(count==65535||directory+length!=input.Length-tailLength+end||length>16777216)
            throw new ArgumentException("Nicht unterstuetztes EPUB-Verzeichnis.");
        bool container=false,mime=false,package=false;
        var names=new HashSet<string>(StringComparer.Ordinal);
        var utf8=new UTF8Encoding(false,true);
        input.Position=directory;
        for(int i=0;i<count;i++){
            byte[] row=reader.ReadBytes(46);
            if(row.Length!=46||BitConverter.ToUInt32(row,0)!=0x02014b50u||BitConverter.ToUInt16(row,34)!=0)
                throw new ArgumentException("Ungueltiger EPUB-Eintrag.");
            int nameLength=BitConverter.ToUInt16(row,28);
            long offset=BitConverter.ToUInt32(row,42),size=BitConverter.ToUInt32(row,24);
            string name=utf8.GetString(reader.ReadBytes(nameLength));
            if(name==""||!names.Add(name)||name.StartsWith("/")||name.Contains("\\")||name.Contains(":")||
                name.Contains("\0")||name.Split('/').Contains("..")||offset+30+nameLength>directory)
                throw new ArgumentException("Unsicherer oder doppelter EPUB-Pfad.");
            long next=input.Position+BitConverter.ToUInt16(row,30)+BitConverter.ToUInt16(row,32);
            input.Position=offset;
            var local=reader.ReadBytes(30);
            if(local.Length!=30||BitConverter.ToUInt32(local,0)!=0x04034b50u||BitConverter.ToUInt16(local,26)!=nameLength||
               utf8.GetString(reader.ReadBytes(nameLength))!=name||input.Position+BitConverter.ToUInt16(local,28)+BitConverter.ToUInt32(row,20)>directory)
                throw new ArgumentException("EPUB-Dateikopf und Verzeichnis widersprechen sich.");
            input.Position=next;
            if(name=="mimetype"&&offset==0&&size==20&&BitConverter.ToUInt32(row,20)==20&&BitConverter.ToUInt16(row,10)==0)mime=true;
            if(name=="META-INF/container.xml"&&size>0)container=true;
            if(name.EndsWith(".opf",StringComparison.OrdinalIgnoreCase)&&size>0)package=true;
        }
        if(input.Position!=directory+length||!mime||!container||!package)throw new ArgumentException("EPUB-Container oder Paketbeschreibung fehlt.");
    }
    internal static void RecordSize(XmlElement entry,long sourceBytes,string cachePath){
        var culture=System.Globalization.CultureInfo.InvariantCulture;
        entry.SetAttribute("sourceBytes",sourceBytes.ToString(culture));
        entry.SetAttribute("sizeCheck","unavailable");entry.RemoveAttribute("citaviBytes");
        if(String.IsNullOrWhiteSpace(cachePath))return;
        try{
            var file=new FileInfo(LocalPath(cachePath,"Citavi cache"));
            if(!file.Exists)return;
            long stored=file.Length;
            entry.SetAttribute("citaviBytes",stored.ToString(culture));
            entry.SetAttribute("sizeCheck",sourceBytes>0&&Math.Abs((decimal)stored-sourceBytes)>=sourceBytes*0.20m?"large-difference":"ok");
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(NotSupportedException){}
    }

    // Pure filesystem preparation, separately testable without opening any SDK project.
    internal static Prepared Prepare(string sourcePdf,string expectedSha256,string allowedSourceRoot,string stagingRoot,string journalPath) {
        string source=LocalPath(sourcePdf,"source PDF"),allowed=LocalPath(allowedSourceRoot,"source root").TrimEnd('\\')+"\\";
        string stageRoot=LocalPath(stagingRoot,"staging root"),journal=LocalPath(journalPath,"journal path");
        if(!source.StartsWith(allowed,StringComparison.OrdinalIgnoreCase)||!File.Exists(source)||!new[]{".pdf",".epub"}.Contains(Path.GetExtension(source).ToLowerInvariant()))
            throw new ArgumentException("PDF is missing or outside the configured source root.");
        if(!Directory.Exists(stageRoot)||!Directory.Exists(Path.GetDirectoryName(journal))||Path.GetExtension(journal).ToLowerInvariant()!=".xml")
            throw new ArgumentException("Existing staging/journal directories and an XML journal path are required.");
        if(expectedSha256==null||!Regex.IsMatch(expectedSha256,@"\A[a-fA-F0-9]{64}\z"))throw new ArgumentException("An exact SHA-256 is required.");
        if(File.Exists(journal))throw new IOException("Journal already exists; do not reuse this operation.");
        // Isolate equal filenames by directory so AttachmentNaming.Keep sees the original basename.
        string operationDir=Path.Combine(stageRoot,Guid.NewGuid().ToString("N").Substring(0,16));
        string staged=Path.Combine(operationDir,Path.GetFileName(source));
        if(journal.Length+38>=260||staged.Length>=240)throw new PathTooLongException("Use shorter staging and journal directories.");
        Prepared prepared;
        using(var input=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read)) {
            ValidateHeader(input,source,true);
            input.Position=0;string actual;using(var sha=SHA256.Create())actual=Hex(sha.ComputeHash(input));
            if(actual!=expectedSha256.ToLowerInvariant())throw new ArgumentException("Source PDF SHA-256 mismatch.");
            var document=new XmlDocument {PreserveWhitespace=true,XmlResolver=null};document.LoadXml("<cloudAttachmentPrototype/>");
            var root=document.DocumentElement;
            root.SetAttribute("state","staging");root.SetAttribute("phase","local-staging-requested");
            root.SetAttribute("sourceBytes",input.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
            root.SetAttribute("sourcePdf",source);root.SetAttribute("stagedPdf",staged);root.SetAttribute("localSha256",actual);
            root.SetAttribute("sdkMutationAttempted","false");root.SetAttribute("saveAttempted","false");root.SetAttribute("remoteReadbackVerified","false");
            root.SetAttribute("prototype","true");root.SetAttribute("utc",DateTime.UtcNow.ToString("o"));
            prepared=new Prepared {SourcePdf=source,StagedPdf=staged,Hash=actual,JournalPath=journal,Document=document};
            // Reserve the receipt before creating the stage; never replace an earlier operation.
            using(var stream=new FileStream(journal,FileMode.CreateNew,FileAccess.Write,FileShare.Read)) {Write(document,stream);stream.Flush(true);}
            try {
                input.Position=0;
                Directory.CreateDirectory(operationDir);LocalPath(staged,"staging path");
                using(var output=new FileStream(staged,FileMode.CreateNew,FileAccess.Write,FileShare.Read)) {
                    root.SetAttribute("stagedFileOwnership","created-by-this-operation");Save(prepared);
                    input.CopyTo(output);output.Flush(true);
                }
                // Source remains locked against writers throughout verification and copy.
                if(Hash(staged)!=actual)throw new IOException("Staged PDF SHA-256 mismatch; no SDK mutation occurred.");
                File.SetAttributes(staged,File.GetAttributes(staged)|FileAttributes.ReadOnly);
                root.SetAttribute("state","prepared");root.SetAttribute("phase","local-staging-complete");Save(prepared);
            } catch(Exception exception) {
                root.SetAttribute("state","failed-no-sdk-mutation");root.SetAttribute("phase","local-staging-failed");
                root.SetAttribute("exceptionType",exception.GetType().FullName);TrySave(prepared);throw;
            }
        }
        return prepared;
    }

    internal static async Task<Result> ExecutePreparedAsync(Prepared prepared,Action guard,
        Func<Task<Observation>> addAndAwait,Func<Task> save,Func<bool> savedConfirmed,Func<Observation> observe,
        CancellationToken cancellationToken,TimeSpan timeout,Action beforeSave=null) {
        if(prepared==null||guard==null||addAndAwait==null||save==null||savedConfirmed==null||observe==null)throw new ArgumentNullException("Required upload guard/backend");
        ValidateTimeout(timeout);
        try {
            cancellationToken.ThrowIfCancellationRequested();
            if(Hash(prepared.StagedPdf)!=prepared.Hash||(File.GetAttributes(prepared.StagedPdf)&FileAttributes.ReadOnly)==0)
                throw new IOException("Readonly staged PDF changed before SDK mutation.");
            guard();
            prepared.Root.SetAttribute("phase","sdk-add-requested");prepared.Root.SetAttribute("sdkMutationAttempted","true");Save(prepared);
            var pending=await AwaitBounded(addAndAwait(),cancellationToken,timeout);
            if(pending!=null&&!String.IsNullOrEmpty(pending.LocationId)) {
                string owned=prepared.Root.GetAttribute("ownedLocationId");
                if(owned!=""&&owned!=pending.LocationId)throw new InvalidOperationException("SDK returned a different location than the originally created object.");
                prepared.Root.SetAttribute("ownedLocationId",pending.LocationId);prepared.Root.SetAttribute("locationId",pending.LocationId);
            }
            RecordObservation(prepared,pending);
            if(pending==null||String.IsNullOrEmpty(pending.LocationId)||pending.ResourceType!="AttachmentRemote"||
                (pending.ResourceStatus!="Attached"&&pending.ResourceStatus!="WaitingForServerTransaction")||
                !TaskFinished(pending.TaskStatus,true,pending.TaskErrorCode))
                throw new NotSupportedException("SDK did not report a completed remote upload or pending server transaction.");
            prepared.Root.SetAttribute("phase","sdk-upload-observed-not-yet-saved");Save(prepared);
            cancellationToken.ThrowIfCancellationRequested();
            guard();
            if(beforeSave!=null)beforeSave();
            prepared.Root.SetAttribute("saveAttempted","true");prepared.Root.SetAttribute("phase","sdk-save-requested");Save(prepared);
            await AwaitBounded(save(),cancellationToken,timeout);
            prepared.Root.SetAttribute("saveAsyncCompleted","true");
            guard(); // Re-check online/permission/project identity after asynchronous work.
            var final=observe();RecordObservation(prepared,final);
            bool clean=savedConfirmed();prepared.Root.SetAttribute("sdkStateClean",clean?"true":"false");
            // v0.6.9: Citavi Cloud may briefly report WaitingForServerTransaction immediately after SaveAsync()
            // on large PDFs before settling to Attached. Poll boundedly up to 15s ONLY while status is
            // WaitingForServerTransaction with stable LocationId/ResourceType and no task errors.
            if(final!=null&&final.LocationId==pending.LocationId&&final.ResourceType=="AttachmentRemote"&&final.ResourceStatus=="WaitingForServerTransaction"
                &&String.IsNullOrEmpty(final.TaskErrorCode)&&(!final.SaveTaskObserved||String.IsNullOrEmpty(final.SaveTaskErrorCode))){
                for(int settle=0;settle<15;settle++){
                    await Task.Delay(1000,cancellationToken);
                    guard();
                    final=observe();RecordObservation(prepared,final);
                    clean=savedConfirmed();prepared.Root.SetAttribute("sdkStateClean",clean?"true":"false");
                    if(final==null||final.LocationId!=pending.LocationId||final.ResourceType!="AttachmentRemote")break;
                    if(!String.IsNullOrEmpty(final.TaskErrorCode)||(final.SaveTaskObserved&&!String.IsNullOrEmpty(final.SaveTaskErrorCode)))break;
                    if(final.ResourceStatus!="WaitingForServerTransaction")break;
                }
            }
            if(!clean||final==null||final.LocationId!=pending.LocationId||final.ResourceType!="AttachmentRemote"||final.ResourceStatus!="Attached")
                throw new InvalidOperationException("Cloud SDK upload/save state remains unconfirmed.");
            RequireTaskFinished(final.TaskStatus,true,final.TaskErrorCode);
            if(final.SaveTaskObserved)RequireTaskFinished(final.SaveTaskStatus,false,final.SaveTaskErrorCode);
            else if(!String.IsNullOrEmpty(final.SaveTaskStatus)&&final.SaveTaskStatus!="none"&&final.SaveTaskStatus!="not-exposed")throw new InvalidOperationException("Save task status supplied without an observed task.");
            prepared.Root.SetAttribute("saveEvidenceBasis","save-async-and-clean-sdk-state");
            prepared.Root.SetAttribute("phase","sdk-upload-and-save-observed");prepared.Root.SetAttribute("state","completed-sdk-observed");Save(prepared);
            return new Result {LocationId=final.LocationId,JournalPath=prepared.JournalPath,StagedPdf=prepared.StagedPdf,
                SourceBytes=Int64.Parse(prepared.Root.GetAttribute("sourceBytes"),System.Globalization.CultureInfo.InvariantCulture),
                LocalSha256=prepared.Hash,SdkUploadAndSaveObserved=true,RemoteReadbackVerified=false,SaveTaskObserved=final.SaveTaskObserved,SaveTaskStatus=final.SaveTaskObserved?final.SaveTaskStatus:"not-exposed"};
        } catch(Exception exception) {
            prepared.Root.SetAttribute("state",prepared.Root.GetAttribute("sdkMutationAttempted")=="true"?"unknown-after-sdk-attempt":"failed-no-sdk-mutation");
            prepared.Root.SetAttribute("exceptionType",exception.GetType().FullName);prepared.Root.SetAttribute("hresult",exception.HResult.ToString());
            // SDK errors may contain server URLs; do not copy arbitrary messages/SAS queries to the receipt.
            try{RecordObservation(prepared,observe());}catch{}
            TrySave(prepared);
            throw new InvalidOperationException("Cloud attachment prototype did not complete; outcome="+prepared.Root.GetAttribute("state")+"; inspect journal "+prepared.JournalPath);
        }
    }
    static void RecordObservation(Prepared prepared,Observation observed) {
        if(observed==null)return;
        if(!String.IsNullOrEmpty(observed.LocationId))prepared.Root.SetAttribute("observedLocationId",observed.LocationId);
        prepared.Root.SetAttribute("sdkResourceType",observed.ResourceType??"");prepared.Root.SetAttribute("sdkResourceStatus",observed.ResourceStatus??"");
        prepared.Root.SetAttribute("sdkTaskStatus",observed.TaskStatus??"");prepared.Root.SetAttribute("sdkTaskErrorCode",observed.TaskErrorCode??"");
        prepared.Root.SetAttribute("saveTaskObserved",observed.SaveTaskObserved?"true":"false");
        prepared.Root.SetAttribute("saveTaskStatus",observed.SaveTaskObserved?(observed.SaveTaskStatus??""):"not-exposed");prepared.Root.SetAttribute("saveTaskErrorCode",observed.SaveTaskErrorCode??"");
    }
    static bool TaskFinished(string status,bool allowNone,string error){return String.IsNullOrEmpty(error)&&(status=="Completed"||status=="CompletedAndHold"||(allowNone&&status=="none"));}
    static void RequireTaskFinished(string status,bool allowNone,string error){if(!TaskFinished(status,allowNone,error))throw new InvalidOperationException("SDK task is not positively confirmed complete.");}
    internal static async Task AwaitBounded(Task task,CancellationToken cancellationToken,TimeSpan timeout) {
        if(task==null)throw new InvalidOperationException("SDK returned no awaitable task.");
        using(var linked=System.Threading.CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)) {
            var delay=Task.Delay(timeout,linked.Token);
            if(await Task.WhenAny(task,delay)!=task){cancellationToken.ThrowIfCancellationRequested();throw new TimeoutException("SDK task completion not observed.");}
            linked.Cancel();
        }
        await task;
    }
    internal static async Task<T> AwaitBounded<T>(Task<T> task,CancellationToken cancellationToken,TimeSpan timeout) {
        await AwaitBounded((Task)task,cancellationToken,timeout);return await task;
    }
    static void Write(XmlDocument document,Stream stream) {
        using(var writer=XmlWriter.Create(stream,new XmlWriterSettings {Encoding=new UTF8Encoding(false,true),Indent=false,CloseOutput=false,NewLineHandling=NewLineHandling.Entitize}))document.Save(writer);
    }
    static void Save(Prepared prepared) {
        string temp=prepared.JournalPath+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){Write(prepared.Document,stream);stream.Flush(true);}
            File.Replace(temp,prepared.JournalPath,null);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    static void TrySave(Prepared prepared){try{Save(prepared);}catch{/* Prior durable receipt remains; do not pretend the SDK action was rolled back. */}}
}
