using System;
using System.IO;
using System.Xml;
using System.Diagnostics;
using System.Reflection;
public class CloudPolicyTests {
    static int count;
    const string Id="syntheticcloudprojectkey000000000001",Name="CitaviBridgeTest-Synthetic";
    static void Pass(string text){count++;Console.WriteLine("PASS "+text);}
    static void Reject(Action action,string label){try{action();}catch{Pass(label);return;}throw new Exception("Expected rejection: "+label);}
    static CloudReadinessState Ready(){return new CloudReadinessState{Available=true,HasCloudInfo=true,Initialized=true,Online=true,Connected=true,ReadPermission=true,WritePermission=true};}
    static void Eq(bool condition,string label){if(!condition)throw new Exception(label);Pass(label);}
    public static int Main(string[] args){
        if(args.Length==2&&args[0]=="--try-lock"){try{using(CloudPolicy.AcquireLock(args[1]))return 0;}catch(IOException){return 2;}}
        string priorTemp=Environment.GetEnvironmentVariable("TEMP"),priorTmp=Environment.GetEnvironmentVariable("TMP");
        try{string temp=Path.GetFullPath(Path.Combine(args[0],"synthetic-temp"));Directory.CreateDirectory(temp);Environment.SetEnvironmentVariable("TEMP",temp);Environment.SetEnvironmentVariable("TMP",temp);return Run();}catch(Exception ex){Console.WriteLine(ex);return 1;}
        finally{Environment.SetEnvironmentVariable("TEMP",priorTemp);Environment.SetEnvironmentVariable("TMP",priorTmp);}
    }
    static int Run(){
        Eq(CloudPolicy.ValidId(Id),"cloud accepts exact synthetic logical ID");
        foreach(string value in new[]{"",Id.ToUpperInvariant(),"h123",Guid.NewGuid().ToString(),Id+"\n","cloud:"+Id,new string('a',62)})
            Reject(delegate{CloudPolicy.ValidateIdentity(value,Name,false);},"cloud rejects malformed identity "+count);
        CloudPolicy.ValidateIdentity(Id,"Synthetic original",false);Pass("cloud readonly may bind an exact ordinary project name");
        Reject(delegate{CloudPolicy.ValidateIdentity(Id,"Original",true);},"cloud writes reject original project name");
        Reject(delegate{CloudPolicy.ValidateIdentity(Id,"citavibridgetest-lowercase",true);},"cloud test-name prefix is ordinal");
        CloudPolicy.ValidateIdentity(Id,Name,true);Pass("cloud explicit test name accepted");
        Reject(delegate{CloudPolicy.RequireWrite(Ready(),Name,false,true);},"cloud readonly configuration cannot be overridden by checkbox");
        Reject(delegate{CloudPolicy.RequireWrite(Ready(),Name,true,false);},"cloud write checkbox required");
        CloudPolicy.RequireWrite(Ready(),Name,true,true);Pass("cloud ready DTO permits prototype test writes");
        foreach(Action<CloudReadinessState> corrupt in new Action<CloudReadinessState>[] {
            s=>s.Available=false,s=>s.HasCloudInfo=false,s=>s.Initialized=false,s=>s.Online=false,s=>s.Connected=false,
            s=>s.WritePermission=false,s=>s.SaveDisabledByAnotherUser=true,s=>s.SaveSuspended=true,s=>s.SaveFaulted=true}){
            var state=Ready();corrupt(state);Reject(delegate{CloudPolicy.RequireWrite(state,Name,true,true);},"cloud rejects unavailable or unsafe write state "+count);
        }
        var cached=Ready();cached.Online=false;cached.Connected=false;cached.WritePermission=false;
        CloudPolicy.RequireRead(cached);Pass("cloud cached read allowed only with resolved read permission");
        cached.ReadPermission=false;Reject(delegate{CloudPolicy.RequireRead(cached);},"cloud cached read rejects permission None");
        cached=Ready();cached.Initialized=false;Reject(delegate{CloudPolicy.RequireRead(cached);},"cloud read rejects failed initialization");
        CloudPolicy.RequireSaved(Ready());Pass("cloud clean DTO validates SDK save only");
        foreach(Action<CloudReadinessState> corrupt in new Action<CloudReadinessState>[] {
            s=>s.Available=false,s=>s.Initialized=false,s=>s.Dirty=true,s=>s.SaveFaulted=true,s=>s.UnsavedChanges=1}){
            var state=Ready();corrupt(state);Reject(delegate{CloudPolicy.RequireSaved(state);},"cloud rejects unconfirmed save state "+count);
        }
        foreach(string status in new[]{"Completed","CompletedAndHold"}){CloudPolicy.RequireCompletedTask(status,false);Pass("cloud accepts finished SDK task "+status);}
        foreach(string status in new[]{"Running","Pending","Faulted","FaultedAndHold","Cancelled","Unknown"})
            Reject(delegate{CloudPolicy.RequireCompletedTask(status,false);},"cloud rejects unfinished SDK task "+status);
        Reject(delegate{CloudPolicy.RequireCompletedTask("Completed",true);},"cloud pending task cannot masquerade as complete");
        var document=new XmlDocument();var xml=CloudPolicy.ToXml(document,Ready(),Name,false,true);
        Eq(xml.GetAttribute("remoteVerified")=="false"&&xml.GetAttribute("scope")=="cloud-sdk"&&xml.GetAttribute("writeAllowed")=="False"&&xml.GetAttribute("pdfImportSupported")=="false","cloud readiness reports limits and readonly state");
        Eq(!xml.OuterXml.Contains("ConnectionString")&&!xml.OuterXml.Contains("token")&&!xml.OuterXml.Contains(Id),"cloud readiness DTO omits account connection and credential payloads");
        Eq(CloudPolicy.LockPath(Id).StartsWith(Path.GetTempPath())&&CloudPolicy.LockPath(Id)==CloudPolicy.LockPath(Id),"cloud lock path is deterministic and independent of runtime folder");
        Eq(CloudPolicy.LockPath(Id)!=CloudPolicy.LockPath(Id+"1"),"cloud lock separates exact project identities");
        using(var first=CloudPolicy.AcquireLock(Id)){
            Reject(delegate{using(CloudPolicy.AcquireLock(Id)){}},"cloud lock rejects recursive second bridge on same thread");
            using(CloudPolicy.AcquireLock(Id+"1")){}Pass("cloud lock permits a distinct project");
            var domain=AppDomain.CreateDomain("SyntheticCloudLockDomain",null,new AppDomainSetup{ApplicationBase=AppDomain.CurrentDomain.BaseDirectory});
            try{var probe=(System.Collections.IComparer)domain.CreateInstanceFromAndUnwrap(Assembly.GetExecutingAssembly().Location,typeof(CloudLockDomainProbe).FullName);Eq(probe.Compare(Id,null)==1,"cloud lock rejects same-thread second AppDomain");}finally{AppDomain.Unload(domain);}
            var start=new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,"--try-lock "+Id){UseShellExecute=false,CreateNoWindow=true};
            using(var child=Process.Start(start)){if(!child.WaitForExit(10000)){child.Kill();throw new Exception("Synthetic lock probe timeout");}Eq(child.ExitCode==2,"cloud lock rejects second synthetic process without SDK cloud initialization");}
        }
        using(CloudPolicy.AcquireLock(Id)){}Pass("cloud lock releases after disposal");
        Eq(File.Exists(CloudPolicy.LockPath(Id)),"cloud lock file retained to prevent deletion races");
        var evidence=new SdkSaveEvidence{SaveAsyncCompleted=true,SdkStateClean=true};var saveXml=document.CreateElement("result");evidence.WriteTo(saveXml);
        Eq(saveXml.GetAttribute("sdkSaveCompleted")=="true"&&saveXml.GetAttribute("saveTaskObserved")=="false"&&saveXml.GetAttribute("saveTaskStatus")=="not-exposed","V91-02 clean SDK save does not claim an exposed background task");
        evidence.Observe("before","CompletedAndHold",false);evidence.WriteTo(saveXml);
        Eq(saveXml.GetAttribute("saveTaskBeforeObserved")=="true"&&saveXml.GetAttribute("saveTaskStatus")=="CompletedAndHold","V91-02 captured before-task status survives later unexposed task");
        Reject(delegate{evidence.Observe("after","Faulted",false);},"V91-02 exposed failed save task cannot be accepted");
        var failed=new SdkSaveEvidence();failed.WriteTo(saveXml);Eq(saveXml.GetAttribute("sdkSaveCompleted")=="false","V91-02 missing SaveAsync completion never claims SDK save success");
        Reject(delegate{CloudReadbackPolicy.RequireNewProcess(123,123);},"V91-09 unchanged PID cannot prove cloud reopen");
        CloudReadbackPolicy.RequireNewProcess(123,456);Pass("V91-09 distinct process evidence accepted without server-metadata claim");
        var container=new Uri("https://testaccount.blob.core.windows.net/testcontainer");
        CloudReadbackPolicy.RequireEndpoint(new Uri("https://testaccount.blob.core.windows.net/testcontainer/file.pdf?sig=SYNTHETIC"),container);Pass("V91-09 endpoint bound to exact SDK account and container");
        foreach(string endpoint in new[]{"https://otheraccount.blob.core.windows.net/testcontainer/file.pdf","https://testaccount.blob.core.windows.net/othercontainer/file.pdf","http://testaccount.blob.core.windows.net/testcontainer/file.pdf","https://user@testaccount.blob.core.windows.net/testcontainer/file.pdf","https://testaccount.blob.core.windows.net:444/testcontainer/file.pdf"})
            Reject(delegate{CloudReadbackPolicy.RequireEndpoint(new Uri(endpoint),container);},"V91-09 unrelated or unsafe endpoint rejected "+endpoint);
        Reject(delegate{CloudReadbackPolicy.RequireEndpoint(new Uri("https://testaccount.blob.core.windows.net/file.pdf"),new Uri("https://testaccount.blob.core.windows.net/"));},"V91-09 account root cannot stand in for a project container");
        // AP-C5 10.0-rc1: CloudOriginalWrites mode, strict identity binding, and test/original mutual exclusion.
        string origName="Mein Originalprojekt";
        CloudPolicy.ValidateIdentity(Id,origName,false,true);Pass("original mode ValidateIdentity accepts exact ordinary project name");
        Reject(delegate{CloudPolicy.ValidateIdentity(Id,"",false,true);},"original mode ValidateIdentity rejects empty name");
        Reject(delegate{CloudPolicy.ValidateIdentity("bad-id",origName,false,true);},"original mode ValidateIdentity rejects invalid cloud ID");
        bool conflictThrown=false;try{CloudPolicy.ValidateIdentity(Id,Name,true,true);}catch(InvalidOperationException){conflictThrown=true;}
        Eq(conflictThrown,"ValidateIdentity throws InvalidOperationException when both test and original modes are enabled");
        conflictThrown=false;try{CitaviMacro.ValidateWriteModeCombination(true,true);}catch(InvalidOperationException){conflictThrown=true;}
        Eq(conflictThrown,"ValidateWriteModeCombination rejects simultaneous test and original modes");
        Eq(CitaviMacro.RequirePlanLimit(1,"min")==1&&CitaviMacro.RequirePlanLimit(100,"max")==100,"plan limit guard accepts 1..100");
        Reject(delegate{CitaviMacro.RequirePlanLimit(0,"zero");},"plan limit guard rejects 0 (never disableable)");
        Reject(delegate{CitaviMacro.RequirePlanLimit(101,"over");},"plan limit guard rejects 101");
        Func<CloudReadinessState> readyOriginal=delegate{var st=Ready();st.CloudId=Id;st.ConfiguredCloudId=Id;st.ProjectName=origName;return st;};
        Eq(CloudPolicy.BlockReason(readyOriginal(),origName,false,true,true,Id,origName)=="","original mode allows exact bound cloud ID and name without CitaviBridgeTest- prefix");
        CloudPolicy.RequireWrite(readyOriginal(),origName,false,true,true,Id,origName);Pass("original mode RequireWrite accepts exact bound project");
        Eq(CloudPolicy.BlockReason(readyOriginal(),"Anderes Projekt",false,true,true,Id,origName)=="cloud-original-project-mismatch","original mode rejects different project name");
        var wrongNameState=readyOriginal();wrongNameState.ProjectName="Anderes Projekt";
        Eq(CloudPolicy.BlockReason(wrongNameState,origName,false,true,true,Id,origName)=="cloud-original-project-mismatch","original mode rejects mismatched state ProjectName");
        var wrongIdState=readyOriginal();wrongIdState.CloudId="syntheticcloudprojectkey000000000002";
        Eq(CloudPolicy.BlockReason(wrongIdState,origName,false,true,true,Id,origName)=="cloud-original-id-mismatch","original mode rejects different cloud ID");
        var wrongCfgIdState=readyOriginal();wrongCfgIdState.ConfiguredCloudId="syntheticcloudprojectkey000000000002";
        Eq(CloudPolicy.BlockReason(wrongCfgIdState,origName,false,true,true,Id,origName)=="cloud-original-id-mismatch","original mode rejects mismatched configured cloud ID");
        Eq(CloudPolicy.BlockReason(readyOriginal(),origName,false,false,true,Id,origName)=="write-checkbox-disabled","original mode requires write checkbox");
        foreach(Action<CloudReadinessState> corrupt in new Action<CloudReadinessState>[] {
            s=>s.Available=false,s=>s.HasCloudInfo=false,s=>s.Initialized=false,s=>s.Online=false,s=>s.Connected=false,
            s=>s.WritePermission=false,s=>s.SaveDisabledByAnotherUser=true,s=>s.SaveSuspended=true,s=>s.SaveFaulted=true}){
            var st=readyOriginal();corrupt(st);Reject(delegate{CloudPolicy.RequireWrite(st,origName,false,true,true,Id,origName);},"original mode rejects unsafe cloud readiness "+count);
        }
        Eq(CloudPolicy.BlockReason(readyOriginal(),origName,true,true,false)=="cloud-test-name-required","test mode continues rejecting ordinary original project name");
        Eq(CloudPolicy.BlockReason(readyOriginal(),Name,true,true,true,Id,Name)=="cloud-conflicting-write-modes","BlockReason rejects combined test and original modes");
        conflictThrown=false;try{CloudPolicy.RequireWrite(readyOriginal(),Name,true,true,true,Id,Name);}catch(InvalidOperationException){conflictThrown=true;}
        Eq(conflictThrown,"RequireWrite throws InvalidOperationException for combined test and original modes");
        var origXml=CloudPolicy.ToXml(document,readyOriginal(),origName,false,true,true,Id,origName);
        Eq(origXml.GetAttribute("writeAllowed")=="True"&&origXml.GetAttribute("configuredWrites")=="True"&&origXml.GetAttribute("configuredOriginalWrites")=="True"&&origXml.GetAttribute("pdfImportSupported")=="true"&&origXml.GetAttribute("remoteVerified")=="false","original mode ToXml reports allowed state and PDF support");
        Eq(!origXml.OuterXml.Contains(Id)&&!origXml.OuterXml.Contains("ConnectionString")&&!origXml.OuterXml.Contains("token"),"original mode ToXml omits cloud ID and credentials");
        var conflictXml=CloudPolicy.ToXml(document,readyOriginal(),Name,true,true,true,Id,Name);
        Eq(conflictXml.GetAttribute("writeAllowed")=="False"&&conflictXml.GetAttribute("writeBlockReason")=="cloud-conflicting-write-modes"&&conflictXml.GetAttribute("pdfImportSupported")=="false","conflicting mode ToXml fails closed");
        // P2-1 fail-closed original-mode identity checks on direct Policy API and ToXml pdfImportSupported consistency.
        Eq(CloudPolicy.BlockReason(readyOriginal(),origName,false,true,true,Id,null)=="cloud-original-name-missing","original mode fails closed when expectedName is null");
        Eq(CloudPolicy.BlockReason(readyOriginal(),origName,false,true,true,null,origName)=="cloud-original-id-invalid","original mode fails closed when expectedCloudId is null");
        Eq(CloudPolicy.BlockReason(readyOriginal(),origName,false,true,true)=="cloud-original-name-missing","original mode fails closed when both expectedCloudId and expectedName are omitted");
        var nullCfgIdState=readyOriginal();nullCfgIdState.ConfiguredCloudId=null;
        Eq(CloudPolicy.BlockReason(nullCfgIdState,origName,false,true,true,Id,origName)=="cloud-original-id-mismatch","original mode fails closed when ConfiguredCloudId is null");
        var nullCloudIdState=readyOriginal();nullCloudIdState.CloudId=null;
        Eq(CloudPolicy.BlockReason(nullCloudIdState,origName,false,true,true,Id,origName)=="cloud-original-id-mismatch","original mode fails closed when CloudId is null");
        var nullProjectNameState=readyOriginal();nullProjectNameState.ProjectName=null;
        Eq(CloudPolicy.BlockReason(nullProjectNameState,origName,false,true,true,Id,origName)=="cloud-original-project-mismatch","original mode fails closed when state ProjectName is null");
        var mismatchStateXml=CloudPolicy.ToXml(document,wrongNameState,origName,false,true,true,Id,origName);
        Eq(mismatchStateXml.GetAttribute("writeAllowed")=="False"&&mismatchStateXml.GetAttribute("writeBlockReason")=="cloud-original-project-mismatch"&&mismatchStateXml.GetAttribute("pdfImportSupported")=="false","original mode ToXml reports pdfImportSupported=false when state ProjectName mismatches");
        var nullCfgXml=CloudPolicy.ToXml(document,nullCfgIdState,origName,false,true,true,Id,origName);
        Eq(nullCfgXml.GetAttribute("writeAllowed")=="False"&&nullCfgXml.GetAttribute("writeBlockReason")=="cloud-original-id-mismatch"&&nullCfgXml.GetAttribute("pdfImportSupported")=="false","original mode ToXml reports pdfImportSupported=false when ConfiguredCloudId is null");
        var missingExpectedXml=CloudPolicy.ToXml(document,readyOriginal(),origName,false,true,true);
        Eq(missingExpectedXml.GetAttribute("writeAllowed")=="False"&&missingExpectedXml.GetAttribute("pdfImportSupported")=="false","original mode ToXml fails closed when expected identity args are omitted");
        Console.WriteLine("RESULT "+count+" cloud policy checks passed");return 0;
    }
}
public class CloudLockDomainProbe:MarshalByRefObject,System.Collections.IComparer {
    public int Compare(object first,object ignored){try{using(CloudPolicy.AcquireLock((string)first)){}return 0;}catch(IOException){return 1;}}
}
