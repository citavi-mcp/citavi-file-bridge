param([Parameter(Mandatory)][string]$TestDirectory,[string]$CitaviBin)
$ErrorActionPreference='Stop'
if($PSVersionTable.PSEdition -eq 'Core'){throw 'Use Windows PowerShell 5.1.'}
$TestDirectory=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($TestDirectory)
if(Test-Path -LiteralPath $TestDirectory){throw 'New isolated test directory required.'}
[void][IO.Directory]::CreateDirectory($TestDirectory)
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$source=[IO.File]::ReadAllText((Join-Path $repo 'src\G4SessionObserver.cs'))
$script:n=0
function Check([bool]$ok,[string]$label){if(!$ok){throw $label};$script:n++;'PASS G4 observer '+$label}
Check ($source.Contains('CitaviMacro.AllowedName!="CitaviBridgeTest-Matrix"') -and $source.Contains('CitaviMacro.AllowedPath!="cloud:"+CitaviMacro.AllowedCloudId')) 'exact configured cloud test matrix required'
Check ($source.Contains('Program.ProjectShells.Count!=1') -and $source.Contains('project.Engine.Projects.Count!=1') -and $source.Contains('Object.ReferenceEquals(Program.ActiveProjectShell.Project,project)')) 'single shell single engine project exact active object required'
Check ($source.Contains('info.ConnectionIdentifier,CitaviMacro.AllowedCloudId,StringComparison.Ordinal') -and $source.Contains('configuration.ConnectionIdentifier,CitaviMacro.AllowedCloudId,StringComparison.Ordinal')) 'both cloud identity getters pinned ordinally'
Check ($source.Contains('new Timer {Interval=50}') -and $source.Contains('baseline.Contains(location.Id.ToString())') -and $source.Contains('task!=null&&task.IsRunningOrPending')) 'UI timer sees only new locations with actual pending SDK task'
Check ($source.Contains('manifest.GetAttribute("processId")!=processId.ToString') -and $source.Contains('start.ToUniversalTime()<attachedUtc') -and $source.Contains('session!=null&&session!=next')) 'same PID fresh manifest no session replacement'
Check ($source.Contains('DtdProcessing=DtdProcessing.Prohibit') -and $source.Contains('MaxCharactersInDocument=1048576')) 'bounded XML prohibits entities'
Check ($source.Contains('c.ExpiresUtc<=now||c.ExpiresUtc>now.AddMinutes(2)') -and $source.Contains('controls.Add(c.ControlId)')) 'control short lived and consumed once'
Check ($source.Contains('c.RequestId+".claimed.xml"') -and $source.Contains('c.RequestId+".response.xml"') -and $source.Contains('upload.GetAttribute("ownedLocationId")==target.LocationId')) 'close binds still-claimed import to exact owned upload receipt'
Check ($source.Contains('live.Address.GetAttachingTask().IsRunningOrPending') -and $source.Contains('forms.Length!=1') -and $source.Contains('closeResult.Cancelled=e.Cancel')) 'pending task rechecked exact form actual cancel event observed'
Check ($source.Contains('State="phase-missed"') -and $source.Contains('"not-proven-blocked"') -and $source.Contains('timer.Stop();timer.Dispose();timer=null;')) 'missed phase not success and invalid observer stops'
Check ($source -notmatch '(?i)\b(?:HttpClient|WebClient|WebRequest|NetworkInterface|ProcessStartInfo|SendKeys|SendInput|PInvoke|DllImport)\b|\.(?:Kill|SaveAsync|OpenProject|CreateProject|AddReference|RemoveReference)\s*\(|Process\.Start\s*\(') 'no network process control native input or SDK mutation APIs'
Check ($source.Contains('FileMode.CreateNew,FileAccess.Write,FileShare.Read') -and $source.Contains('File.Replace(temporary,path,null)') -and $source.Contains('stream.Flush(true)')) 'atomic durable observer evidence'
$runtime=Join-Path $TestDirectory 'r'
$generated=& (Join-Path $repo 'scripts\Initialize-CloudBridge.ps1') -CloudProjectId ('h'+('7'*30)) -ProjectName 'CitaviBridgeTest-Matrix' -RuntimeDirectory $runtime -EnableCloudTestWrites -ConfirmCloudTestProject
$core=[IO.File]::ReadAllText($generated.Macro);$entry='public static void Main() {'
if(([regex]::Matches($core,[regex]::Escape($entry))).Count -ne 1){throw 'Expected exactly one macro entry.'}
$compiledObserver=$source.Replace('{{G4_OBSERVER_BUILD_ID}}',('a'*64))
$combined=$core.Replace($entry,$entry+"`r`n        G4SessionObserver.Attach();")+"`r`n"+[regex]::Replace($compiledObserver,'(?m)^using [^;]+;\r?\n','')
$macro=Join-Path $TestDirectory 'ObservedMacro.cs';[IO.File]::WriteAllText($macro,$combined,[Text.UTF8Encoding]::new($true))
$output=@(& (Join-Path $PSScriptRoot 'Compilation.Tests.ps1') -TestDirectory (Join-Path $TestDirectory 'compile') -Macro $macro -CitaviBin $CitaviBin)
Check (($output -join "`n") -match 'PASS generated supplied macro compiles without unreachable-code warnings') 'private diagnostic macro compiles against SDK without execution'
Check ([IO.File]::ReadAllText($generated.Macro) -ceq $core -and !(Test-Path -LiteralPath (Join-Path (Join-Path $runtime 'bridge-data') 'g4-observer.json'))) 'original generated core unchanged no live evidence during compilation'
# The real PowerShell serializer feeds the real C# control parser (no Run).
. (Join-Path $repo 'scripts\G4-Sitzung.ps1')
$psControlPath=Join-Path $TestDirectory 'powershell-control.json'
$psNow=[DateTimeOffset]::new(2026,1,1,0,0,0,[TimeSpan]::Zero)
Write-G4State $psControlPath @{schema=1;action='close-while-upload-pending';observerNonce=('1'*32);session=('2'*32);projectPath=('cloud:h'+('7'*30));processId=123;controlId='abcdefababcdefababcdefababcdefab';requestId=('4'*32);targetLocationId='10000000-0000-0000-0000-000000000005';expiresUtc=$psNow.AddSeconds(30).UtcDateTime.ToString('o')}
# Pure fixture contains no dollar signs: expandable here-string is intentional.
$fixture=@"
using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
class CitaviMacro {
 public static string Root; public const string AllowedName="CitaviBridgeTest-Matrix",AllowedCloudId="h777777777777777777777777777777";
 public const string AllowedPath="cloud:h777777777777777777777777777777";
 public static readonly string AllowedProjectType="DesktopCloud";
}
class G4ObserverFixture {
 public class TraceChange {public System.Collections.IDictionary OriginalValuesMap {get;set;}}
 public class BadTraceChange {public System.Collections.IDictionary OriginalValuesMap {get{throw new Exception("untrusted exception text");}}}
 public class SameValueTarget {public override bool Equals(object other){return other is SameValueTarget;}public override int GetHashCode(){return 1;}}
 public class ThrowingTraceMap : System.Collections.Hashtable {public override int Count {get{throw new Exception("unavailable map count");}}}
 static int n;
 static void Check(bool ok,string name){if(!ok)throw new Exception(name);n++;Console.WriteLine("PASS G4 observer pure "+name);}
 static void Reject(Action action,string name){bool rejected=false;try{action();}catch{rejected=true;}Check(rejected,name);}
 static string nonce=new string('1',32),session=new string('2',32),controlId="abcdefababcdefababcdefababcdefab",requestId=new string('4',32),location="10000000-0000-0000-0000-000000000005";
 static DateTime now=new DateTime(2026,1,1,0,0,0,DateTimeKind.Utc);
 static string Json(){return "{\"schema\":1,\"action\":\"close-while-upload-pending\",\"observerNonce\":\""+nonce+"\",\"session\":\""+session+"\",\"projectPath\":\""+CitaviMacro.AllowedPath+"\",\"processId\":123,\"controlId\":\""+controlId+"\",\"requestId\":\""+requestId+"\",\"targetLocationId\":\""+location+"\",\"expiresUtc\":\"2026-01-01T00:01:00.0000000Z\"}";}
 static void Valid(string json,HashSet<string> seen=null){G4SessionObserver.ValidateControl(G4SessionObserver.ParseControl(json),nonce,session,CitaviMacro.AllowedPath,123,now,seen??new HashSet<string>(StringComparer.Ordinal));}
 static volatile bool readDone;
 static Exception readFailure;
 public static int Main(string[] args){
  AppDomain.CurrentDomain.AssemblyResolve+=delegate(object s,ResolveEventArgs e){string p=Path.Combine(args[0],new AssemblyName(e.Name).Name+".dll");return File.Exists(p)?Assembly.LoadFrom(p):null;};
  return Run(args);
 }
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 static int Run(string[] args){
  try{
   CitaviMacro.Root=args[1];Directory.CreateDirectory(CitaviMacro.Root);
   Check(G4SessionObserver.EvidencePath==Path.Combine(CitaviMacro.Root,"g4-observer.json"),"observer evidence path is the configured bridgeRoot");
   Check(G4SessionObserver.DiagnosticBuildId==new string('a',64),"compiled diagnostic identity is emitted from builder marker");
   Valid(File.ReadAllText(args[2]));Check(true,"actual PowerShell Write-G4State UTC output accepted by CSharp policy");
   Check(G4SessionObserver.CanReplaceObserver(false,false,true,true),"closed bound observer may be replaced in the same assembly");
   Check(G4SessionObserver.CanReplaceObserver(false,false,false,false),"unbound observer with no form may be retried");
   Check(!G4SessionObserver.CanReplaceObserver(false,true,true,true),"live owned form prevents duplicate attachment");
   Check(!G4SessionObserver.CanReplaceObserver(true,false,true,true),"active callback prevents state reset");
   Check(!G4SessionObserver.CanReplaceObserver(false,false,true,false),"unclosed bound session cannot be replaced");
   var flags=BindingFlags.Static|BindingFlags.NonPublic;
   typeof(G4SessionObserver).GetField("session",flags).SetValue(null,"old-session");
   typeof(G4SessionObserver).GetField("nonce",flags).SetValue(null,"old-nonce");
   ((HashSet<string>)typeof(G4SessionObserver).GetField("baseline",flags).GetValue(null)).Add("old-location");
   ((HashSet<string>)typeof(G4SessionObserver).GetField("controls",flags).GetValue(null)).Add("old-control");
   G4SessionObserver.ResetDetachedState();
   Check(typeof(G4SessionObserver).GetField("session",flags).GetValue(null)==null&&typeof(G4SessionObserver).GetField("nonce",flags).GetValue(null)==null,"reattach resets old static session and nonce");
   Check(((HashSet<string>)typeof(G4SessionObserver).GetField("baseline",flags).GetValue(null)).Count==0&&((HashSet<string>)typeof(G4SessionObserver).GetField("controls",flags).GetValue(null)).Count==0,"reattach resets static location and control sets");
   Check(!G4SessionObserver.IsTerminalFailure(new IOException("sharing")),"sharing failure is transient and does not retire observer");
   Check(!G4SessionObserver.IsTerminalFailure(new InvalidOperationException("temporary task")),"temporary task failure does not retire observer");
   var identityType=typeof(G4SessionObserver).GetNestedType("ObserverIdentityException",BindingFlags.NonPublic);
   var identity=(Exception)Activator.CreateInstance(identityType,BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{"identity"},null);
   Check(G4SessionObserver.IsTerminalFailure(identity),"identity violation still terminates observer");
   string evidence=G4SessionObserver.EvidencePath;
   G4SessionObserver.WriteEvidenceFile(evidence,"{\"n\":0}");
   bool blocked=false;
   using(var held=new FileStream(evidence,FileMode.Open,FileAccess.Read,FileShare.Read)){
    try{G4SessionObserver.WriteEvidenceFile(evidence,"{\"n\":1}");}catch(IOException error){blocked=true;Check(!G4SessionObserver.IsTerminalFailure(error),"actual locked Replace failure remains transient");}
   }
   Check(blocked,"legacy reader reproduces real sharing conflict without Citavi");
   G4SessionObserver.WriteEvidenceFile(evidence,"{\"n\":2}");
   Check(System.Text.Encoding.UTF8.GetString(G4SessionObserver.ReadSharedBytes(evidence,4096))=="{\"n\":2}","next replace succeeds after temporary reader lock is released");
   var reader=new System.Threading.Thread(delegate(){try{while(!readDone){string value=System.Text.Encoding.UTF8.GetString(G4SessionObserver.ReadSharedBytes(evidence,4096));if(!value.StartsWith("{\"n\":"))throw new Exception("partial evidence");}}catch(Exception error){readFailure=error;}});
   reader.Start();try{for(int i=3;i<60;i++)G4SessionObserver.WriteEvidenceFile(evidence,"{\"n\":"+i+"}");}finally{readDone=true;reader.Join();}
   if(readFailure!=null)Console.WriteLine(readFailure.ToString());Check(readFailure==null,"shared-delete reader tolerates repeated actual atomic replacements");
   Reject(delegate{G4SessionObserver.ReadSharedBytes(evidence,2);},"shared reads retain byte limit");
   Valid(Json());Check(true,"exact valid control accepted by pure policy only");
   Valid("\uFEFF"+Json());Check(true,"UTF8 BOM accepted without weakening control validation");
   Reject(delegate{Valid(Json().Replace("close-while-upload-pending","delete"));},"arbitrary action rejected");
   Reject(delegate{Valid(Json().Replace(nonce,new string('9',32)));},"wrong observer nonce rejected");
   Reject(delegate{Valid(Json().Replace(session,new string('9',32)));},"wrong session rejected");
   Reject(delegate{Valid(Json().Replace(CitaviMacro.AllowedPath,"cloud:wrong"));},"wrong project rejected");
   Reject(delegate{Valid(Json().Replace("\"processId\":123","\"processId\":124"));},"wrong PID rejected");
   Reject(delegate{Valid(Json().Replace("\"schema\":1","\"schema\":2"));},"wrong schema rejected");
   Reject(delegate{Valid(Json().Replace(controlId,controlId.ToUpperInvariant()));},"noncanonical control GUID rejected");
   Reject(delegate{Valid(Json().Replace(location,Guid.Empty.ToString()));},"zero location GUID rejected");
   Reject(delegate{Valid(Json().Replace("00:01:00.0000000Z","00:00:00.0000000Z"));},"expired control rejected");
   Reject(delegate{Valid(Json().Replace("00:01:00.0000000Z","00:03:00.0000000Z"));},"expiry beyond two minutes rejected");
   Reject(delegate{Valid(Json().Replace("00:01:00.0000000Z","00:01:00.0000000+00:00"));},"nonUTC expiry encoding rejected");
   Reject(delegate{Valid(Json(),new HashSet<string>(StringComparer.Ordinal){controlId});},"reused control GUID rejected");
   Reject(delegate{Valid(Json().Replace("\"schema\":1","\"schema\":1,\"schema\":1"));},"duplicate control key rejected");
   Reject(delegate{Valid(Json().Replace("\"processId\":123","\"processId\":\"123\""));},"string PID rejected");
   Reject(delegate{Valid(Json().Replace("{","{\"extra\":1,"));},"unknown control field rejected");
   Reject(delegate{Valid(Json()+" trailing");},"trailing JSON content rejected");
   Reject(delegate{Valid(Json().Replace("}",",}"));},"trailing comma rejected");
   Reject(delegate{G4SessionObserver.ParseControl(new string('x',4097));},"oversize control rejected");
   Check(G4SessionObserver.Quote("a\"b\\c\n")=="\"a\\\"b\\\\c\\n\"","JSON evidence strings safely escaped");
   G4SessionObserver.ResetDetachedState();
   Reject(delegate{G4SessionObserver.BeginPersistenceBuffer("bad",nonce,1);},"trace requires valid session binding");
   Reject(delegate{G4SessionObserver.BeginPersistenceBuffer(session,"bad",1);},"trace requires valid nonce binding");
   Reject(delegate{G4SessionObserver.BeginPersistenceBuffer(session,nonce,0);},"trace requires owning UI thread");
   G4SessionObserver.BeginPersistenceBuffer(session,nonce,System.Threading.Thread.CurrentThread.ManagedThreadId);
   Reject(delegate{G4SessionObserver.BeginPersistenceBuffer(session,nonce,1);},"live trace cannot be rebound");
   Check(G4SessionObserver.ClassifyPersistenceValue(null)=="empty"&&G4SessionObserver.ClassifyPersistenceValue("")=="empty","trace distinguishes empty SDK values");
   Check(G4SessionObserver.ClassifyPersistenceValue("Citavi G4 3 synthetic")=="g4-marker","trace classifies own marker without retaining it");
   Check(G4SessionObserver.ClassifyPersistenceValue("sensitive field text")=="other-unrecorded"&&G4SessionObserver.ClassifyPersistenceValue(new object())=="unavailable","trace never formats arbitrary values");
   var target=new object();var originals=new System.Collections.Hashtable();originals["CustomField2"]="Citavi G4 old marker";
   var map=new System.Collections.Hashtable();map[target]=new TraceChange {OriginalValuesMap=originals};
   var summary=G4SessionObserver.InspectSaveMap(map,target);
   Check(summary.EntityMatched==true&&summary.OriginalFieldObserved==true&&summary.OriginalValueKind=="g4-marker","exact target and original field in SDK map observed");
   originals["CustomField2"]="";summary=G4SessionObserver.InspectSaveMap(map,target);
   Check(summary.OriginalFieldObserved==true&&summary.OriginalValueKind=="empty","original empty value is not confused with missing field key");
   originals.Clear();originals["customField2"]="hidden";summary=G4SessionObserver.InspectSaveMap(map,target);
   Check(summary.EntityMatched==true&&summary.OriginalFieldObserved==null&&summary.Status=="exact-field-key-not-observed","unknown field key stays unobserved rather than claiming no tracking");
   summary=G4SessionObserver.InspectSaveMap(null,target);Check(summary.EntityMatched==null&&summary.OriginalFieldObserved==null,"missing map remains unknown");
   summary=G4SessionObserver.InspectSaveMap(new object(),target);Check(summary.Status=="map-unavailable","unsupported map remains unknown");
   summary=G4SessionObserver.InspectSaveMap(new ThrowingTraceMap(),target);Check(summary.Status=="map-unavailable","throwing map cannot abort SDK save");
   var equalKey=new SameValueTarget();map.Clear();map[equalKey]=new TraceChange {OriginalValuesMap=originals};
   summary=G4SessionObserver.InspectSaveMap(map,new SameValueTarget());Check(summary.EntityMatched==false&&summary.Status=="entity-not-matched-by-reference","entity correlation uses object identity not equality");
   map.Clear();map[target]=new object();summary=G4SessionObserver.InspectSaveMap(map,target);Check(summary.EntityMatched==true&&summary.OriginalFieldObserved==null,"missing original-values property remains unknown");
   map[target]=new BadTraceChange();summary=G4SessionObserver.InspectSaveMap(map,target);Check(summary.Status=="original-map-unavailable","throwing original-values getter is contained");
   map.Clear();for(int i=0;i<201;i++)map[new object()]=new object();summary=G4SessionObserver.InspectSaveMap(map,target);Check(summary.Status=="map-unavailable","oversized SDK map is not enumerated");
   int getterCalls=0;
   var captured=G4SessionObserver.CaptureFieldObservation(session,nonce,location,delegate{getterCalls++;return "";},delegate{getterCalls++;return true;},delegate{getterCalls++;return 1;});
   Check(captured.UiThread&&captured.ValueKind=="empty"&&captured.Dirty==true&&captured.UnsavedChanges==1&&getterCalls==3,"owning thread captures only explicit SDK observations");
   Check(G4SessionObserver.AppendPersistence(captured),"captured trace event retains original binding");
   G4SessionObserver.PersistenceEvent foreignThread=null;
   var traceThread=new System.Threading.Thread(delegate(){foreignThread=G4SessionObserver.CaptureFieldObservation(session,nonce,location,delegate{getterCalls++;throw new Exception("SDK getter forbidden");},delegate{getterCalls++;return true;},delegate{getterCalls++;return 1;});});
   traceThread.Start();traceThread.Join();
   Check(getterCalls==3&&!foreignThread.UiThread&&foreignThread.Dirty==null&&foreignThread.UnsavedChanges==null&&foreignThread.MapStatus=="off-ui-thread-sdk-not-read","foreign thread performs zero SDK getter calls");
   Check(G4SessionObserver.AppendPersistence(foreignThread),"foreign-thread event is recorded explicitly as unavailable");
   var unavailable=G4SessionObserver.CaptureFieldObservation(session,nonce,location,delegate{throw new Exception("secret exception must not escape");},delegate{return false;},delegate{return 0;});
   Check(unavailable.MapStatus=="sdk-context-unavailable","SDK getter failure is contained and marked unavailable");
   G4SessionObserver.AppendPersistence(unavailable);
   string traceJson=G4SessionObserver.PersistenceJson();
   Check(traceJson.Contains("sdk-events-only")&&traceJson.Contains("\"remoteVerified\":false")&&traceJson.Contains("\"requestId\":null")&&traceJson.Contains("not-observed"),"trace does not fabricate server verification or request ownership");
   Check(!traceJson.Contains("secret exception")&&!traceJson.Contains("sensitive field text")&&!traceJson.Contains("old marker"),"trace serializes no raw field values maps or exceptions");
   var late=G4SessionObserver.CaptureFieldObservation(session,nonce,location,delegate{return "";},delegate{return false;},delegate{return 0;});
   int callbackCalls=0;object sameSender=new object();
   var oldFieldCallback=G4SessionObserver.BoundFieldHandler(delegate(object s,System.ComponentModel.PropertyChangedEventArgs e,G4SessionObserver.PersistenceBinding binding){if(Object.ReferenceEquals(s,sameSender))callbackCalls++;});
   var oldSaveCallback=G4SessionObserver.BoundSaveHandler(delegate(object s,object e,G4SessionObserver.PersistenceBinding binding){if(Object.ReferenceEquals(s,sameSender))callbackCalls++;});
   oldFieldCallback(sameSender,new System.ComponentModel.PropertyChangedEventArgs("CustomField2"));oldSaveCallback(sameSender,null);
   Check(callbackCalls==2,"current actual subscribed delegate factories invoke callbacks");
   typeof(G4SessionObserver).GetMethod("DetachPersistence",flags).Invoke(null,null);
   Check(!G4SessionObserver.AppendPersistence(late)&&G4SessionObserver.PersistenceJson().Contains("\"active\":false"),"detached observer cannot accept pending events");
   G4SessionObserver.BeginPersistenceBuffer(session,nonce,System.Threading.Thread.CurrentThread.ManagedThreadId);
   oldFieldCallback(sameSender,new System.ComponentModel.PropertyChangedEventArgs("CustomField2"));oldSaveCallback(sameSender,null);
   Check(callbackCalls==2,"old subscribed delegates reject same sender even with identical rebound session and nonce");
   Check(!G4SessionObserver.AppendPersistence(late),"generation rejects delayed old row even when session and nonce are reused");
   var guardedFailure=G4SessionObserver.BoundSaveHandler(delegate(object s,object e,G4SessionObserver.PersistenceBinding binding){throw new Exception("diagnostic failure must not abort save");});
   guardedFailure(sameSender,null);Check(G4SessionObserver.PersistenceJson().Contains("\"captureFailures\":1"),"diagnostic callback failure cannot escape and remains observable");
   typeof(G4SessionObserver).GetMethod("DetachPersistence",flags).Invoke(null,null);
   string newSession=new string('5',32),newNonce=new string('6',32);
   G4SessionObserver.BeginPersistenceBuffer(newSession,newNonce,System.Threading.Thread.CurrentThread.ManagedThreadId);
   Check(!G4SessionObserver.AppendPersistence(late),"late previous-session event cannot be relabelled to a new session");
   Check(G4SessionObserver.PersistenceJson().Contains("\"events\":[]"),"new observer begins without previous-session events");
   for(int i=0;i<G4SessionObserver.PersistenceCapacity+3;i++)G4SessionObserver.AppendPersistence(new G4SessionObserver.PersistenceEvent {Session=newSession,Nonce=newNonce,Generation=G4SessionObserver.CurrentPersistenceBinding().Generation,Phase="saving",ReferenceId=location,ValueKind="unavailable",OriginalValueKind="unavailable",MapStatus="map-unavailable"});
   traceJson=G4SessionObserver.PersistenceJson();
   Check(System.Text.RegularExpressions.Regex.Matches(traceJson,"\\\"sequence\\\":").Count==32&&traceJson.Contains("\"dropped\":3"),"trace ring is bounded and reports every dropped event");
   Check(traceJson.Contains("\"sequence\":4,")&&traceJson.Contains("\"sequence\":35,"),"trace exposes sequence gaps and newest event");
   Check(System.Text.Encoding.UTF8.GetByteCount(traceJson)<32768,"bounded trace leaves room under observer JSON limit");
   Check(!G4SessionObserver.AppendPersistence(null),"null trace event is refused without affecting save");
   G4SessionObserver.ResetDetachedState();
   Check(G4SessionObserver.PersistenceJson().Contains("\"events\":[]")&&G4SessionObserver.PersistenceJson().Contains("\"dropped\":0")&&G4SessionObserver.PersistenceJson().Contains("\"active\":false"),"observer reset clears trace and counters");
   Console.WriteLine("RESULT "+n+" pure observer checks passed; no SDK or app calls");return 0;
  }catch(Exception error){Console.WriteLine(error);return 1;}
 }
}
"@
$fixtureObserverPath=Join-Path $TestDirectory 'FixtureObserver.cs';[IO.File]::WriteAllText($fixtureObserverPath,$compiledObserver,[Text.UTF8Encoding]::new($true))
$fixturePath=Join-Path $TestDirectory 'PureFixture.cs';[IO.File]::WriteAllText($fixturePath,$fixture,[Text.UTF8Encoding]::new($true))
if(!$CitaviBin){$CitaviBin=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Citavi 7\bin'}
$refs=@('System.dll','System.Core.dll','System.Xml.dll','System.Windows.Forms.dll','System.Drawing.dll')
$refs+=Join-Path $CitaviBin 'Citavi.exe'
$refs+=@('SwissAcademic.Citavi.dll','SwissAcademic.dll','SwissAcademic.Desktop.dll','SwissAcademic.Controls.dll')|ForEach-Object{Join-Path $CitaviBin $_}
$refs+=[Reflection.Assembly]::Load('netstandard, Version=2.0.0.0, Culture=neutral, PublicKeyToken=cc7b13ffcd2ddd51').Location
$provider=New-Object Microsoft.CSharp.CSharpCodeProvider
try{
 $options=New-Object System.CodeDom.Compiler.CompilerParameters;$options.GenerateExecutable=$true;$options.MainClass='G4ObserverFixture';$options.OutputAssembly=Join-Path $TestDirectory 'G4ObserverFixture.exe'
 foreach($ref in $refs){[void]$options.ReferencedAssemblies.Add($ref)}
 $compiled=$provider.CompileAssemblyFromFile($options,[string[]]@($fixtureObserverPath,$fixturePath))
 if($compiled.Errors.HasErrors){$compiled.Errors|ForEach-Object{$_.ToString()};throw 'Pure observer fixture compilation failed.'}
 Check $true 'pure control fixture compiles without constructing SDK projects'
 $lines=@(& $options.OutputAssembly $CitaviBin (Join-Path $runtime 'bridge-data') $psControlPath);$exit=$LASTEXITCODE
 $lines|ForEach-Object{Write-Output $_}
 if($exit -ne 0 -or ($lines -join "`n") -notmatch 'RESULT (\d+) pure observer checks passed'){throw 'Pure observer fixture failed.'}
 $script:n+=[int]$Matches[1]
}finally{$provider.Dispose()}
Check (!(Test-Path -LiteralPath (Join-Path $runtime 'g4-observer.json'))) 'pure fixture publishes only synthetic bridgeRoot evidence and never attaches observer'
'RESULT '+$script:n+' G4 observer checks passed; static compilation and pure-control fixtures only, no live case'
