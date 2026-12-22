// TEST-ONLY UI-thread observer. No project save, SDK mutation, network or process control.
// Appended only to a private diagnostic macro; never part of the normal bridge.
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Xml;
using System.Windows.Forms;
using SwissAcademic.Citavi;
using SwissAcademic.Citavi.Shell;

public static class G4SessionObserver {
    internal static readonly string DiagnosticBuildId="{{G4_OBSERVER_BUILD_ID}}";
    sealed class ObserverIdentityException : InvalidOperationException {
        internal ObserverIdentityException(string reason):base(reason){}
    }
    sealed class ObserverClosedException : InvalidOperationException {
        internal ObserverClosedException():base("observer-session-closed"){}
    }
    internal sealed class Control {
        internal string Action,Nonce,Session,ProjectPath,ControlId,RequestId,LocationId;
        internal int Schema,ProcessId;
        internal DateTime ExpiresUtc;
    }
    sealed class Pending {
        internal string ReferenceId,LocationId,TaskStatus,ObservedUtc;
    }
    sealed class CloseResult {
        internal string ControlId,RequestId,LocationId,State;
        internal bool Attempted,CallSucceeded,EventObserved,Cancelled,Disposed;
    }
    static Timer timer;
    static Project project;
    static string nonce,session,startedUtc,controlHash;
    static int processId,transientFailures;
    static DateTime attachedUtc;
    static bool ticking;
    static readonly HashSet<string> baseline=new HashSet<string>(StringComparer.Ordinal);
    static readonly HashSet<string> controls=new HashSet<string>(StringComparer.Ordinal);
    static CloseResult closeResult;
    internal sealed class PersistenceEvent {
        internal long Sequence,Generation;
        internal string Utc,Session,Nonce,Phase,ReferenceId,ValueKind,OriginalValueKind,MapStatus;
        internal bool UiThread;
        internal bool? Dirty,EntityMatched,OriginalFieldObserved;
        internal int? UnsavedChanges;
    }
    internal sealed class SaveMapEvidence {
        internal string Status="map-unavailable",OriginalValueKind="unavailable";
        internal bool? EntityMatched,OriginalFieldObserved;
    }
    internal sealed class PersistenceBinding {
        internal readonly string Session,Nonce;internal readonly long Generation;
        internal PersistenceBinding(string boundSession,string boundNonce,long generation){Session=boundSession;Nonce=boundNonce;Generation=generation;}
    }
    sealed class TraceTarget {internal Reference Entity;internal string Id;internal bool Touched;internal System.ComponentModel.PropertyChangedEventHandler Handler;}
    static readonly object persistenceSync=new object();
    static readonly Queue<PersistenceEvent> persistenceEvents=new Queue<PersistenceEvent>();
    static readonly List<TraceTarget> persistenceTargets=new List<TraceTarget>();
    static Project persistenceProject;
    static ProjectSaveEventHandler persistenceSavingHandler,persistenceSavedHandler;
    static string persistenceSession,persistenceNonce,persistenceAttachedUtc;
    static int persistenceThread;
    static long persistenceSequence,persistenceDropped,persistenceFailures,persistenceGeneration;
    static bool persistenceActive,persistenceHooked;
    internal const int PersistenceCapacity=32;
    internal static string EvidencePath {get{return Path.Combine(CitaviMacro.Root,"g4-observer.json");}}

    public static void Attach() {
        if(ticking)throw new InvalidOperationException("G4 observer callback is active.");
        if(timer!=null) {
            if(!CanRetirePriorObserver())throw new InvalidOperationException("G4 observer already attached.");
            StopTimer();
        }
        ResetDetachedState();
        if(!System.Text.RegularExpressions.Regex.IsMatch(DiagnosticBuildId??"",@"\A[a-f0-9]{64}\z"))
            throw new InvalidOperationException("G4 observer diagnostic build identity is missing.");
        if(CitaviMacro.AllowedName!="CitaviBridgeTest-Matrix" || CitaviMacro.AllowedProjectType!="DesktopCloud" ||
           !System.Text.RegularExpressions.Regex.IsMatch(CitaviMacro.AllowedCloudId??"",@"\A[a-z][a-z0-9]{30,60}\z") ||
           CitaviMacro.AllowedPath!="cloud:"+CitaviMacro.AllowedCloudId)
            throw new InvalidOperationException("G4 observer requires the exactly configured cloud test matrix.");
        nonce=Guid.NewGuid().ToString("N");attachedUtc=DateTime.UtcNow;
        using(var current=System.Diagnostics.Process.GetCurrentProcess()) {
            processId=current.Id;startedUtc=current.StartTime.ToUniversalTime().ToString("o");
        }
        project=Program.ActiveProjectShell==null?null:Program.ActiveProjectShell.Project;
        RequireActiveProject();
        foreach(var reference in project.References)foreach(var location in reference.Locations)baseline.Add(location.Id.ToString());
        Directory.CreateDirectory(CitaviMacro.Root);
        timer=new Timer {Interval=50};timer.Tick+=Tick;timer.Start();
        try{Write(false,"awaiting-new-bridge-session",new List<Pending>());}catch(IOException){transientFailures++;}
    }

    internal static bool CanReplaceObserver(bool callbackActive,bool ownedFormOpen,bool hasBoundSession,bool exactClosedManifest) {
        return !callbackActive&&!ownedFormOpen&&(!hasBoundSession||exactClosedManifest);
    }
    static bool CanRetirePriorObserver() {
        string title="Citavi-Bruecke v9.4 CLOUD TEST (Protokoll 6) - "+CitaviMacro.AllowedName;
        bool open=Application.OpenForms.Cast<Form>().Any(x=>x.Text==title&&!x.IsDisposed);
        bool closed=false;
        if(session!=null) {
            try {
                var m=ReadXml(Path.Combine(CitaviMacro.Root,"testproject-session.xml")).DocumentElement;
                closed=m.Name=="bridge"&&m.GetAttribute("state")=="closed"&&m.GetAttribute("session")==session&&
                    m.GetAttribute("projectPath")==CitaviMacro.AllowedPath&&m.GetAttribute("projectName")==CitaviMacro.AllowedName&&
                    m.GetAttribute("processId")==processId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            } catch(IOException) {return false;}
        }
        return CanReplaceObserver(ticking,open,session!=null,closed);
    }
    static void StopTimer() {DetachPersistence();if(timer!=null){timer.Stop();timer.Dispose();timer=null;}}
    internal static void ResetDetachedState() {
        if(timer!=null||ticking)throw new InvalidOperationException("Cannot reset a live observer.");
        DetachPersistence();
        project=null;nonce=null;session=null;startedUtc=null;controlHash=null;processId=0;
        attachedUtc=default(DateTime);closeResult=null;transientFailures=0;
        baseline.Clear();controls.Clear();
        lock(persistenceSync){persistenceEvents.Clear();persistenceTargets.Clear();persistenceSession=null;persistenceNonce=null;persistenceAttachedUtc=null;persistenceThread=0;persistenceSequence=0;persistenceDropped=0;persistenceFailures=0;persistenceActive=false;}
    }
    internal static bool IsTerminalFailure(Exception error) {
        return error is ObserverIdentityException||error is ObserverClosedException;
    }

    static void RequireActiveProject() {
        if(project==null||project.IsDisposed||project.ProjectType!=ProjectType.DesktopCloud||
           Program.ActiveProjectShell==null||!Object.ReferenceEquals(Program.ActiveProjectShell.Project,project)||
           Program.ProjectShells.Count!=1||project.Engine==null||project.Engine.Projects.Count!=1||
           !String.Equals(project.Name,"CitaviBridgeTest-Matrix",StringComparison.Ordinal))
            throw new ObserverIdentityException("test-project-or-loaded-project-count-changed");
        var configuration=project.DesktopProjectConfiguration;
        var info=configuration==null?null:configuration.CloudProjectInfo;
        if(info==null||!info.Success||!String.Equals(info.ConnectionIdentifier,CitaviMacro.AllowedCloudId,StringComparison.Ordinal)||
           !String.Equals(configuration.ConnectionIdentifier,CitaviMacro.AllowedCloudId,StringComparison.Ordinal))
            throw new ObserverIdentityException("cloud-project-identity-changed");
    }

    static XmlDocument ReadXml(string path) {
        if(new FileInfo(path).Length>1048576)throw new InvalidOperationException("oversize-xml");
        var settings=new XmlReaderSettings {DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=1048576};
        using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
        using(var reader=XmlReader.Create(stream,settings)) {
            var document=new XmlDocument {XmlResolver=null};document.Load(reader);return document;
        }
    }

    static bool BindSession() {
        string path=Path.Combine(CitaviMacro.Root,"testproject-session.xml");
        if(!File.Exists(path))return false;
        var manifest=ReadXml(path).DocumentElement;
        DateTime start;
        if(manifest.Name!="bridge"||manifest.GetAttribute("version")!="6"||manifest.GetAttribute("attemptProtocol")!="1"||
           manifest.GetAttribute("projectName")!=CitaviMacro.AllowedName||manifest.GetAttribute("projectType")!="DesktopCloud"||
           manifest.GetAttribute("projectPath")!=CitaviMacro.AllowedPath||manifest.GetAttribute("projectKey")!=(project.Key??"")||manifest.GetAttribute("processId")!=processId.ToString(System.Globalization.CultureInfo.InvariantCulture)||
           !System.Text.RegularExpressions.Regex.IsMatch(manifest.GetAttribute("session"),@"\A[a-f0-9]{32}\z")||
           !DateTime.TryParse(manifest.GetAttribute("startedUtc"),System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.RoundtripKind,out start)) { if(session!=null)throw new ObserverIdentityException("bridge-manifest-identity-changed");return false; }
        if(start.ToUniversalTime()<attachedUtc)return false;
        string next=manifest.GetAttribute("session");
        string directory=Path.GetFullPath(Path.Combine(CitaviMacro.Root,next));
        if(!String.Equals(manifest.GetAttribute("directory"),directory,StringComparison.OrdinalIgnoreCase)) {if(session!=null)throw new ObserverIdentityException("bridge-session-directory-changed");return false;}
        if(session!=null&&session!=next)throw new ObserverIdentityException("observer-session-replaced");
        if(manifest.GetAttribute("state")!="open") {
            if(session!=null)throw new ObserverClosedException();
            return false;
        }
        session=next;return true;
    }

    // SDK events are diagnostic observations only. No disk writes, delays or
    // request attribution in the handlers; the existing UI timer publishes them.
    internal static void BeginPersistenceBuffer(string boundSession,string boundNonce,int uiThread) {
        if(!System.Text.RegularExpressions.Regex.IsMatch(boundSession??"",@"\A[a-f0-9]{32}\z")||!System.Text.RegularExpressions.Regex.IsMatch(boundNonce??"",@"\A[a-f0-9]{32}\z")||uiThread<=0)throw new InvalidOperationException("invalid-trace-binding");
        lock(persistenceSync){
            if(persistenceActive)throw new InvalidOperationException("trace-already-bound");
            persistenceEvents.Clear();persistenceSequence=0;persistenceDropped=0;persistenceFailures=0;
            persistenceGeneration++;
            persistenceSession=boundSession;persistenceNonce=boundNonce;persistenceThread=uiThread;
            persistenceAttachedUtc=DateTime.UtcNow.ToString("o");persistenceActive=true;
        }
    }
    internal static string ClassifyPersistenceValue(object value) {
        if(value==null)return "empty";
        var text=value as string;if(text==null)return "unavailable";
        if(text.Length==0)return "empty";
        return text.StartsWith("Citavi G4 ",StringComparison.Ordinal)?"g4-marker":"other-unrecorded";
    }
    internal static SaveMapEvidence InspectSaveMap(object map,object target) {
        try{return InspectSaveMapCore(map,target);}catch{return new SaveMapEvidence();}
    }
    static SaveMapEvidence InspectSaveMapCore(object map,object target) {
        var result=new SaveMapEvidence();var entries=map as System.Collections.IDictionary;
        if(entries==null||target==null||entries.Count>200)return result;
        object change=null;int matches=0;
        foreach(System.Collections.DictionaryEntry entry in entries)if(Object.ReferenceEquals(entry.Key,target)){change=entry.Value;matches++;}
        if(matches!=1){result.Status=matches==0?"entity-not-matched-by-reference":"ambiguous-entity";if(matches==0)result.EntityMatched=false;return result;}
        result.EntityMatched=true;
        try {
            var property=change==null?null:change.GetType().GetProperty("OriginalValuesMap");
            var originals=property==null?null:property.GetValue(change,null) as System.Collections.IDictionary;
            if(originals==null){result.Status="original-map-unavailable";return result;}
            if(!originals.Contains("CustomField2")){result.Status="exact-field-key-not-observed";return result;}
            result.OriginalFieldObserved=true;result.OriginalValueKind=ClassifyPersistenceValue(originals["CustomField2"]);result.Status="exact-field-key-observed";return result;
        }catch {result.Status="original-map-unavailable";return result;}
    }
    internal static bool AppendPersistence(PersistenceEvent item) {
        lock(persistenceSync){
            if(item==null||!persistenceActive||item.Session!=persistenceSession||item.Nonce!=persistenceNonce||item.Generation!=persistenceGeneration)return false;
            item.Sequence=++persistenceSequence;item.Utc=DateTime.UtcNow.ToString("o");
            if(persistenceEvents.Count==PersistenceCapacity){persistenceEvents.Dequeue();persistenceDropped++;}
            persistenceEvents.Enqueue(item);return true;
        }
    }
    internal static PersistenceBinding CurrentPersistenceBinding(){lock(persistenceSync){return new PersistenceBinding(persistenceSession,persistenceNonce,persistenceGeneration);}}
    static bool CurrentPersistenceBindingMatches(PersistenceBinding binding){lock(persistenceSync){return persistenceActive&&binding!=null&&binding.Session==persistenceSession&&binding.Nonce==persistenceNonce&&binding.Generation==persistenceGeneration;}}
    static void PersistenceCaptureFailed(PersistenceBinding binding){lock(persistenceSync){if(CurrentPersistenceBindingMatches(binding))persistenceFailures++;}}
    internal static System.ComponentModel.PropertyChangedEventHandler BoundFieldHandler(Action<object,System.ComponentModel.PropertyChangedEventArgs,PersistenceBinding> callback) {
        var binding=CurrentPersistenceBinding();return delegate(object sender,System.ComponentModel.PropertyChangedEventArgs args){if(!CurrentPersistenceBindingMatches(binding))return;try{callback(sender,args,binding);}catch{PersistenceCaptureFailed(binding);}};
    }
    internal static ProjectSaveEventHandler BoundSaveHandler(Action<object,object,PersistenceBinding> callback) {
        var binding=CurrentPersistenceBinding();return delegate(object sender,ProjectSaveEventArgs args){if(!CurrentPersistenceBindingMatches(binding))return;try{callback(sender,args,binding);}catch{PersistenceCaptureFailed(binding);}};
    }
    static void EnsurePersistenceHandlers() {
        if(persistenceHooked)return;
        RequireActiveProject();
        if(project.References.Count>100)throw new InvalidOperationException("trace-target-limit");
        BeginPersistenceBuffer(session,nonce,System.Threading.Thread.CurrentThread.ManagedThreadId);
        persistenceProject=project;
        try {
            foreach(var reference in project.References){var target=new TraceTarget {Entity=reference,Id=reference.Id.ToString(),Handler=BoundFieldHandler(ObserveField)};lock(persistenceSync){persistenceTargets.Add(target);}reference.PropertyChanged+=target.Handler;}
            persistenceSavingHandler=BoundSaveHandler(delegate(object sender,object args,PersistenceBinding binding){ObserveSave("saving",sender,args,binding);});
            persistenceSavedHandler=BoundSaveHandler(delegate(object sender,object args,PersistenceBinding binding){ObserveSave("saved",sender,args,binding);});
            persistenceProject.Saving+=persistenceSavingHandler;persistenceProject.Saved+=persistenceSavedHandler;persistenceHooked=true;
        }catch{DetachPersistence();throw;}
    }
    static void DetachPersistence() {
        TraceTarget[] targets;Project previous;ProjectSaveEventHandler saving,saved;
        lock(persistenceSync){persistenceActive=false;targets=persistenceTargets.ToArray();persistenceTargets.Clear();previous=persistenceProject;persistenceProject=null;saving=persistenceSavingHandler;saved=persistenceSavedHandler;persistenceSavingHandler=null;persistenceSavedHandler=null;persistenceHooked=false;}
        foreach(var target in targets)try{target.Entity.PropertyChanged-=target.Handler;}catch{}
        if(previous!=null){try{if(saving!=null)previous.Saving-=saving;}catch{}try{if(saved!=null)previous.Saved-=saved;}catch{}}
    }
    internal static PersistenceEvent CaptureFieldObservation(string boundSession,string boundNonce,string referenceId,Func<string> readValue,Func<bool> readDirty,Func<int> readUnsaved,PersistenceBinding binding=null) {
        bool ui;lock(persistenceSync){if(binding==null)binding=CurrentPersistenceBinding();ui=CurrentPersistenceBindingMatches(binding)&&boundSession==binding.Session&&boundNonce==binding.Nonce&&System.Threading.Thread.CurrentThread.ManagedThreadId==persistenceThread;}
        var item=new PersistenceEvent {Session=boundSession,Nonce=boundNonce,Generation=binding.Generation,Phase="field-changed",ReferenceId=referenceId,UiThread=ui,ValueKind="unavailable",MapStatus="off-ui-thread-sdk-not-read",OriginalValueKind="unavailable"};
        if(ui)try{item.ValueKind=ClassifyPersistenceValue(readValue());item.Dirty=readDirty();item.UnsavedChanges=readUnsaved();item.MapStatus="not-a-save-event";}catch{item.MapStatus="sdk-context-unavailable";}
        return item;
    }
    static void ObserveField(object sender,System.ComponentModel.PropertyChangedEventArgs args,PersistenceBinding binding) {
        if(args==null||args.PropertyName!="CustomField2")return;
        TraceTarget target=null;string boundSession,boundNonce;
        lock(persistenceSync){if(!CurrentPersistenceBindingMatches(binding))return;target=persistenceTargets.FirstOrDefault(x=>Object.ReferenceEquals(x.Entity,sender));if(target==null)return;target.Touched=true;boundSession=binding.Session;boundNonce=binding.Nonce;}
        var item=CaptureFieldObservation(boundSession,boundNonce,target.Id,delegate{RequireActiveProject();return target.Entity.CustomField2;},delegate{return project.IsDirty;},delegate{return project.UnsavedChangesCount;},binding);
        AppendPersistence(item);
    }
    static void ObserveSave(string phase,object sender,object args,PersistenceBinding binding) {
        TraceTarget[] targets;bool ui;string boundSession,boundNonce;
        lock(persistenceSync){if(!CurrentPersistenceBindingMatches(binding)||!Object.ReferenceEquals(sender,persistenceProject))return;targets=persistenceTargets.Where(x=>x.Touched).ToArray();ui=System.Threading.Thread.CurrentThread.ManagedThreadId==persistenceThread;boundSession=binding.Session;boundNonce=binding.Nonce;}
        if(targets.Length==0){AppendPersistence(new PersistenceEvent {Session=boundSession,Nonce=boundNonce,Generation=binding.Generation,Phase=phase,UiThread=ui,ValueKind="unavailable",MapStatus=ui?"no-observed-field-target":"off-ui-thread-sdk-not-read",OriginalValueKind="unavailable"});return;}
        object map=null;bool? dirty=null;int? unsaved=null;
        if(ui)try{RequireActiveProject();dirty=project.IsDirty;unsaved=project.UnsavedChangesCount;var property=args==null?null:args.GetType().GetProperty("ChangeMap");if(property!=null)map=property.GetValue(args,null);}catch{}
        foreach(var target in targets){
            var item=new PersistenceEvent {Session=boundSession,Nonce=boundNonce,Generation=binding.Generation,Phase=phase,ReferenceId=target.Id,UiThread=ui,ValueKind="unavailable",OriginalValueKind="unavailable",MapStatus="off-ui-thread-sdk-not-read",Dirty=dirty,UnsavedChanges=unsaved};
            if(ui){var evidence=InspectSaveMap(map,target.Entity);item.MapStatus=evidence.Status;item.EntityMatched=evidence.EntityMatched;item.OriginalFieldObserved=evidence.OriginalFieldObserved;item.OriginalValueKind=evidence.OriginalValueKind;try{if(dirty.HasValue)item.ValueKind=ClassifyPersistenceValue(target.Entity.CustomField2);}catch{}}
            AppendPersistence(item);
        }
    }
    static string NullableBool(bool? value){return value.HasValue?(value.Value?"true":"false"):"null";}
    internal static string PersistenceJson() {
        var b=new StringBuilder("{\"scope\":\"sdk-events-only\",\"remoteVerified\":false,\"requestCorrelation\":\"not-observed\",\"capacity\":32");
        lock(persistenceSync){
            b.Append(",\"active\":").Append(persistenceActive?"true":"false").Append(",\"attachedUtc\":").Append(Quote(persistenceAttachedUtc)).Append(",\"trackedReferences\":").Append(persistenceTargets.Count).Append(",\"dropped\":").Append(persistenceDropped).Append(",\"captureFailures\":").Append(persistenceFailures).Append(",\"events\":[");
            int i=0;foreach(var item in persistenceEvents){if(i++>0)b.Append(',');b.Append("{\"sequence\":").Append(item.Sequence).Append(",\"utc\":").Append(Quote(item.Utc)).Append(",\"session\":").Append(Quote(item.Session)).Append(",\"observerNonce\":").Append(Quote(item.Nonce)).Append(",\"requestId\":null,\"phase\":").Append(Quote(item.Phase)).Append(",\"referenceId\":").Append(Quote(item.ReferenceId)).Append(",\"uiThread\":").Append(item.UiThread?"true":"false").Append(",\"valueKind\":").Append(Quote(item.ValueKind)).Append(",\"originalValueKind\":").Append(Quote(item.OriginalValueKind)).Append(",\"mapStatus\":").Append(Quote(item.MapStatus)).Append(",\"entityMatched\":").Append(NullableBool(item.EntityMatched)).Append(",\"originalFieldObserved\":").Append(NullableBool(item.OriginalFieldObserved)).Append(",\"dirty\":").Append(NullableBool(item.Dirty)).Append(",\"unsavedChanges\":").Append(item.UnsavedChanges.HasValue?item.UnsavedChanges.Value.ToString(System.Globalization.CultureInfo.InvariantCulture):"null").Append('}');}
        }
        return b.Append("]}").ToString();
    }

    static void Tick(object sender,EventArgs args) {
        if(ticking)return;ticking=true;
        try {
            RequireActiveProject();
            if(!BindSession()) {
                Write(false,session==null?"awaiting-new-bridge-session":"no-valid-current-session",new List<Pending>());return;
            }
            EnsurePersistenceHandlers();
            var pending=new List<Pending>();
            foreach(var reference in project.References)foreach(var location in reference.Locations) {
                if(baseline.Contains(location.Id.ToString()))continue;
                var task=location.Address.GetAttachingTask();
                if(task!=null&&task.IsRunningOrPending)pending.Add(new Pending {ReferenceId=reference.Id.ToString(),LocationId=location.Id.ToString(),TaskStatus=task.Status.ToString(),ObservedUtc=DateTime.UtcNow.ToString("o")});
            }
            ObserveControl(pending);
            Write(true,"observing",pending);
        } catch(Exception error) {
            // Readers share deletion; residual sharing/IO/SDK glitches remain
            // temporary. Never copy exception strings or credentials to evidence.
            bool terminal=IsTerminalFailure(error);
            if(!terminal)transientFailures++;
            if(terminal)StopTimer();
            try{Write(false,terminal?"observer-invalid-or-stopped":"observer-transient-error",new List<Pending>());}catch{}
        } finally {ticking=false;}
    }

    internal static Control ParseControl(string text) {
        if(text==null||text.Length>4096)throw new InvalidOperationException("invalid-control-size");
        int position=text.Length>0&&text[0]=='\uFEFF'?1:0;while(position<text.Length&&Char.IsWhiteSpace(text[position]))position++;
        if(position>=text.Length||text[position++]!='{')throw new InvalidOperationException("invalid-control-json");
        var entries=new Dictionary<string,string>(StringComparer.Ordinal);
        var kinds=new Dictionary<string,bool>(StringComparer.Ordinal);
        var pattern=new System.Text.RegularExpressions.Regex(@"\G\s*""(?<key>[A-Za-z][A-Za-z0-9]*)""\s*:\s*(?:""(?<str>[^""\\\x00-\x1f]*)""|(?<num>0|[1-9][0-9]*))\s*",System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        while(true) {
            var match=pattern.Match(text,position);
            if(!match.Success||match.Index!=position||entries.ContainsKey(match.Groups["key"].Value))throw new InvalidOperationException("ambiguous-control-json");
            string key=match.Groups["key"].Value;
            entries.Add(key,match.Groups["str"].Success?match.Groups["str"].Value:match.Groups["num"].Value);kinds.Add(key,match.Groups["num"].Success);
            position=match.Index+match.Length;
            if(position>=text.Length)throw new InvalidOperationException("incomplete-control-json");
            char separator=text[position++];if(separator=='}')break;if(separator!=',')throw new InvalidOperationException("invalid-control-separator");
        }
        if(text.Substring(position).Trim().Length!=0||entries.Count!=10)throw new InvalidOperationException("unsupported-control-properties");
        string[] names={"schema","action","observerNonce","session","projectPath","processId","controlId","requestId","targetLocationId","expiresUtc"};
        foreach(string name in names)if(!entries.ContainsKey(name)||kinds[name]!=(name=="schema"||name=="processId"))throw new InvalidOperationException("invalid-control-property");
        int schema,pid;DateTime expires;
        if(!Int32.TryParse(entries["schema"],System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out schema)||
           !Int32.TryParse(entries["processId"],System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out pid)||
           !DateTime.TryParse(entries["expiresUtc"],System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.RoundtripKind,out expires)||expires.Kind!=DateTimeKind.Utc)
            throw new InvalidOperationException("invalid-control-value");
        return new Control {Schema=schema,ProcessId=pid,Action=entries["action"],Nonce=entries["observerNonce"],Session=entries["session"],ProjectPath=entries["projectPath"],ControlId=entries["controlId"],RequestId=entries["requestId"],LocationId=entries["targetLocationId"],ExpiresUtc=expires};
    }

    internal static void ValidateControl(Control c,string expectedNonce,string expectedSession,string expectedPath,int expectedPid,DateTime now,HashSet<string> consumed) {
        Guid id;
        if(c==null||c.Schema!=1||c.Action!="close-while-upload-pending"||c.Nonce!=expectedNonce||c.Session!=expectedSession||c.ProjectPath!=expectedPath||
           c.ProcessId!=expectedPid||c.ProcessId<=0||!Guid.TryParseExact(c.ControlId,"N",out id)||c.ControlId!=id.ToString("N")||id==Guid.Empty||
           !Guid.TryParseExact(c.RequestId,"N",out id)||c.RequestId!=id.ToString("N")||id==Guid.Empty||
           !Guid.TryParseExact(c.LocationId,"D",out id)||c.LocationId!=id.ToString("D")||id==Guid.Empty||
           c.ExpiresUtc<=now||c.ExpiresUtc>now.AddMinutes(2)||consumed.Contains(c.ControlId))throw new InvalidOperationException("control-rejected");
    }

    static void ObserveControl(List<Pending> pending) {
        string path=Path.Combine(CitaviMacro.Root,"g4-control.json");if(!File.Exists(path))return;
        if(new FileInfo(path).Length>4096)throw new InvalidOperationException("oversize-control");
        byte[] bytes=ReadSharedBytes(path,4096);string hash;
        using(var sha=System.Security.Cryptography.SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(bytes));
        if(hash==controlHash)return;controlHash=hash;
        Control c;
        try{c=ParseControl(new UTF8Encoding(false,true).GetString(bytes));ValidateControl(c,nonce,session,CitaviMacro.AllowedPath,processId,DateTime.UtcNow,controls);}
        catch{closeResult=new CloseResult {State="rejected-control"};return;}
        controls.Add(c.ControlId);
        closeResult=new CloseResult {ControlId=c.ControlId,RequestId=c.RequestId,LocationId=c.LocationId,State="phase-missed"};
        var target=pending.FirstOrDefault(x=>x.LocationId==c.LocationId);if(target==null)return;
        string folder=Path.Combine(CitaviMacro.Root,session);
        if(File.Exists(Path.Combine(folder,c.RequestId+".response.xml")))return;
        var request=ReadXml(Path.Combine(folder,c.RequestId+".claimed.xml")).DocumentElement;
        if(request.Name!="command"||request.GetAttribute("operation")!="import-record"||request.GetAttribute("requestId")!=c.RequestId||
           request.GetAttribute("session")!=session||request.GetAttribute("projectPath")!=CitaviMacro.AllowedPath||request.GetAttribute("projectKey")!=(project.Key??"")||request.GetAttribute("projectName")!=CitaviMacro.AllowedName||request.GetAttribute("projectType")!="DesktopCloud")return;
        var import=ReadXml(Path.Combine(folder,c.RequestId+".import.xml")).DocumentElement;
        if(import.Name!="import"||import.GetAttribute("requestId")!=c.RequestId||import.GetAttribute("projectPath")!=CitaviMacro.AllowedPath||import.GetAttribute("projectKey")!=(project.Key??"")||
           (import.GetAttribute("newReferenceId")!=target.ReferenceId&&import.GetAttribute("existingId")!=target.ReferenceId))return;
        bool owned=false;
        foreach(XmlElement attachment in import.SelectNodes("attachment")) {
            string receipt=attachment.GetAttribute("uploadJournal");
            if(!String.Equals(Path.GetDirectoryName(Path.GetFullPath(receipt)),Path.GetFullPath(folder),StringComparison.OrdinalIgnoreCase)||!receipt.EndsWith(".upload.xml",StringComparison.Ordinal))continue;
            var upload=ReadXml(receipt).DocumentElement;
            if(upload.Name=="cloudAttachmentPrototype"&&upload.GetAttribute("referenceId")==target.ReferenceId&&upload.GetAttribute("ownedLocationId")==target.LocationId&&upload.GetAttribute("sdkMutationAttempted")=="true")owned=true;
        }
        if(!owned)return;
        RequireActiveProject();
        var live=project.References.SelectMany(x=>x.Locations).SingleOrDefault(x=>x.Id.ToString()==c.LocationId);
        if(live==null||live.Address.GetAttachingTask()==null||!live.Address.GetAttachingTask().IsRunningOrPending)return;
        string title="Citavi-Bruecke v9.4 CLOUD TEST (Protokoll 6) - "+CitaviMacro.AllowedName;
        var forms=Application.OpenForms.Cast<Form>().Where(x=>x.Text==title&&!x.IsDisposed&&!x.InvokeRequired).ToArray();
        if(forms.Length!=1){closeResult.State="no-exact-owned-bridge-form";return;}
        Form form=forms[0];closeResult.Attempted=true;closeResult.State="close-attempting";Write(true,"observing",pending);
        FormClosingEventHandler observe=delegate(object sender,FormClosingEventArgs e){closeResult.EventObserved=true;closeResult.Cancelled=e.Cancel;};
        form.FormClosing+=observe;
        try{form.Close();closeResult.CallSucceeded=true;}finally{form.FormClosing-=observe;closeResult.Disposed=form.IsDisposed||!form.Visible;closeResult.State=closeResult.EventObserved&&closeResult.Cancelled&&!closeResult.Disposed?"cancelled-by-formclosing":"not-proven-blocked";}
    }

    internal static byte[] ReadSharedBytes(string path,int maximumBytes) {
        for(int attempt=0;;attempt++) {
            try {
                using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                using(var memory=new MemoryStream()) {
                    if(stream.Length>maximumBytes)throw new InvalidOperationException("oversize-shared-input");
                    var buffer=new byte[4096];int count;
                    while((count=stream.Read(buffer,0,buffer.Length))!=0){if(memory.Length+count>maximumBytes)throw new InvalidOperationException("oversize-shared-input");memory.Write(buffer,0,count);}
                    return memory.ToArray();
                }
            } catch(IOException) {if(attempt>=4)throw;System.Threading.Thread.Sleep(5);}
        }
    }
    internal static void WriteEvidenceFile(string path,string json) {
        string temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.Read)) {
                byte[] bytes=new UTF8Encoding(false,true).GetBytes(json);stream.Write(bytes,0,bytes.Length);stream.Flush(true);
            }
            if(File.Exists(path))File.Replace(temporary,path,null);else File.Move(temporary,path);
        } finally {try{if(File.Exists(temporary))File.Delete(temporary);}catch(IOException){}}
    }

    internal static string Quote(string value) {
        if(value==null)return "null";var b=new StringBuilder("\"");
        foreach(char c in value){switch(c){case '"':b.Append("\\\"");break;case '\\':b.Append("\\\\");break;case '\n':b.Append("\\n");break;case '\r':b.Append("\\r");break;case '\t':b.Append("\\t");break;default:if(c<32)b.Append("\\u"+((int)c).ToString("x4"));else b.Append(c);break;}}return b.Append('"').ToString();
    }
    static void Write(bool ready,string reason,List<Pending> pending) {
        var b=new StringBuilder("{\"schema\":1,\"ready\":").Append(ready?"true":"false");
        b.Append(",\"diagnosticBuildId\":").Append(Quote(DiagnosticBuildId)).Append(",\"transientFailures\":").Append(transientFailures);
        b.Append(",\"processId\":").Append(processId).Append(",\"processStartedUtc\":").Append(Quote(startedUtc));
        b.Append(",\"observerNonce\":").Append(Quote(nonce)).Append(",\"observedUtc\":").Append(Quote(DateTime.UtcNow.ToString("o")));
        b.Append(",\"projectPath\":").Append(Quote(CitaviMacro.AllowedPath)).Append(",\"projectName\":").Append(Quote(CitaviMacro.AllowedName));
        b.Append(",\"session\":").Append(Quote(session)).Append(",\"reason\":").Append(Quote(reason));
        b.Append(",\"shellCount\":").Append(Program.ProjectShells.Count).Append(",\"engineProjectCount\":").Append(project==null||project.IsDisposed||project.Engine==null?0:project.Engine.Projects.Count);
        b.Append(",\"referenceCount\":").Append(project==null||project.IsDisposed?0:project.References.Count).Append(",\"pendingUploads\":[");
        for(int i=0;i<pending.Count;i++){if(i>0)b.Append(',');var p=pending[i];b.Append("{\"referenceId\":").Append(Quote(p.ReferenceId)).Append(",\"locationId\":").Append(Quote(p.LocationId)).Append(",\"taskStatus\":").Append(Quote(p.TaskStatus)).Append(",\"isRunningOrPending\":true,\"observedUtc\":").Append(Quote(p.ObservedUtc)).Append('}');}
        b.Append("],\"closeAttempt\":");
        if(closeResult==null)b.Append("null");else b.Append("{\"controlId\":").Append(Quote(closeResult.ControlId)).Append(",\"requestId\":").Append(Quote(closeResult.RequestId)).Append(",\"targetLocationId\":").Append(Quote(closeResult.LocationId)).Append(",\"state\":").Append(Quote(closeResult.State)).Append(",\"attempted\":").Append(closeResult.Attempted?"true":"false").Append(",\"succeeded\":").Append(closeResult.CallSucceeded?"true":"false").Append(",\"formClosingEventObserved\":").Append(closeResult.EventObserved?"true":"false").Append(",\"cancelled\":").Append(closeResult.Cancelled?"true":"false").Append(",\"disposed\":").Append(closeResult.Disposed?"true":"false").Append('}');
        b.Append(",\"persistenceTrace\":").Append(PersistenceJson());
        b.Append('}');WriteEvidenceFile(EvidencePath,b.ToString());
    }
}
