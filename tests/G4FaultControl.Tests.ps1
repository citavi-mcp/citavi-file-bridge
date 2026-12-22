param([Parameter(Mandatory)][string]$TestDirectory,[string]$ModulePath)
$ErrorActionPreference='Stop'
if($PSVersionTable.PSEdition -ne 'Desktop'){throw 'Use Windows PowerShell 5.1.'}
if(Test-Path -LiteralPath $TestDirectory){throw 'New isolated test directory required.'}
[void][IO.Directory]::CreateDirectory($TestDirectory)
if(!$ModulePath){$ModulePath=Join-Path $PSScriptRoot '..\scripts\G4FaultControl.psm1'}
$module=Import-Module $ModulePath -Force -PassThru
$script:n=0
function Check([bool]$ok,[string]$label){if(!$ok){throw $label};$script:n++;'PASS G4 fault safety '+$label}
function Reject([scriptblock]$action,[string]$label){$failed=$false;try{& $action}catch{$failed=$true};Check $failed $label}
$now=[DateTimeOffset]::Parse('2026-11-09T10:00:00Z');$runtime=Join-Path $TestDirectory 'runtime'
function Fixture {
 $id='h'+('8'*30);$token='1'*32;$nonce='2'*32;$start=$now.AddMinutes(-5).ToString('o')
 return @{Settings=[pscustomobject]@{projectName='CitaviBridgeTest-Matrix';projectType='DesktopCloud';projectPath=('cloud:'+$id);cloudProjectId=$id;mode='CloudTestWrites';cloudWritesEnabled=$true;cloudTestProjectConfirmed=$true;runtimeDirectory=$runtime};
  Manifest=[pscustomobject]@{projectName='CitaviBridgeTest-Matrix';projectPath=('cloud:'+$id);session=$token;state='open';version='6';projectType='DesktopCloud';implementationVersion='9.4';processId=111;startedUtc=$now.AddMinutes(-1).ToString('o')};
  Observer=[pscustomobject]@{projectName='CitaviBridgeTest-Matrix';projectPath=('cloud:'+$id);session=$token;ready=$true;observerNonce=$nonce;shellCount=1;engineProjectCount=1;observedUtc=$now.AddMilliseconds(-100).ToString('o');processId=111;processStartedUtc=$start};
  Processes=@([pscustomobject]@{Id=111;Name='Citavi';Path='C:\Synthetic\Citavi.exe';StartedUtc=$start});ExpectedProjectPath=('cloud:'+$id);ExpectedSession=$token;ExpectedObserverNonce=$nonce}
}
function Validate($f){Assert-G4Context -Settings $f.Settings -Manifest $f.Manifest -Observer $f.Observer -CitaviProcesses $f.Processes -RuntimeDirectory $runtime -ExpectedProjectPath $f.ExpectedProjectPath -ExpectedSession $f.ExpectedSession -ExpectedObserverNonce $f.ExpectedObserverNonce -Now $now}
$f=Fixture;$good=Validate $f
Check ($good.ProcessId -eq 111 -and $good.Session -ceq ('1'*32)) 'exact single-project synthetic context is accepted'
foreach($case in @('original-name','wrong-cloud','readonly','unconfirmed','stale','future','multiple-shells','multiple-engine-projects','two-processes','reused-pid','wrong-pid','wrong-session','wrong-nonce','observer-not-ready','closed-manifest','wrong-runtime','fake-process')){
 $f=Fixture
 switch($case){
  'original-name' {$f.Settings.projectName='Original Library'}
  'wrong-cloud' {$f.Settings.cloudProjectId='j'+('9'*30)}
  'readonly' {$f.Settings.mode='CloudReadOnly'}
  'unconfirmed' {$f.Settings.cloudTestProjectConfirmed=$false}
  'stale' {$f.Observer.observedUtc=$now.AddSeconds(-4).ToString('o')}
  'future' {$f.Observer.observedUtc=$now.AddSeconds(1).ToString('o')}
  'multiple-shells' {$f.Observer.shellCount=2}
  'multiple-engine-projects' {$f.Observer.engineProjectCount=2}
  'two-processes' {$f.Processes+=@($f.Processes[0])}
  'reused-pid' {$f.Processes[0].StartedUtc=$now.AddMinutes(-3).ToString('o')}
  'wrong-pid' {$f.Observer.processId=222}
  'wrong-session' {$f.Observer.session='3'*32}
  'wrong-nonce' {$f.Observer.observerNonce='4'*32}
  'observer-not-ready' {$f.Observer.ready=$false}
  'closed-manifest' {$f.Manifest.state='closed'}
  'wrong-runtime' {$f.Settings.runtimeDirectory=Join-Path $runtime 'other'}
  'fake-process' {$f.Processes[0].Path='C:\Synthetic\other.exe'}
 }
 Reject {Validate $f} ($case+' denied before any action')
}
$exports=@(Get-Command -Module $module.Name|Select-Object -ExpandProperty Name)
Check ($exports.Count -eq 3 -and $exports -contains 'Invoke-G4NetworkLoss' -and $exports -contains 'Stop-G4VerifiedCitavi') 'only three validated APIs are exported'
Check (!(Get-Command Invoke-G4NetworkLoss).Parameters.ContainsKey('Ops')) 'public network API exposes no backend scriptblock injection'
Reject {Invoke-G4NetworkLoss -RuntimeDirectory $runtime -ExpectedProjectPath ('cloud:h'+('8'*30)) -ExpectedSession ('1'*32) -ExpectedObserverNonce ('2'*32) -FaultId ('5'*32) -AdapterGuid '10000000-0000-0000-0000-000000000001'} 'network change requires both explicit confirmations'
Reject {Stop-G4VerifiedCitavi -RuntimeDirectory $runtime -ExpectedProjectPath ('cloud:h'+('8'*30)) -ExpectedSession ('1'*32) -ExpectedObserverNonce ('2'*32) -FaultId ('6'*32)} 'process termination requires both explicit confirmations'

function Ops($state){
 return @{Context={
   $state.contextCalls++
   if($state.case -eq 'context-change' -and $state.contextCalls -gt 1){$copy=$good.PSObject.Copy();$copy.ObserverNonce='9'*32;return $copy};return $good
  }.GetNewClosure();Adapter={param($guid) return $state.adapter}.GetNewClosure();
  Now={return $state.now}.GetNewClosure();Sleep={$state.now=$state.now.AddSeconds(1)}.GetNewClosure();
  Watchdog={param($guid,$end) $state.watchCalls++;return [pscustomobject]@{Acknowledged=($state.case -ne 'no-ack')}}.GetNewClosure();
  Alive={param($watch) return !($state.case -eq 'watchdog-dies' -and $state.disableCalls -gt 0)}.GetNewClosure();
  Disable={param($adapter) $state.disableCalls++;$state.adapter.Status='Disabled';if($state.case -eq 'disable-throws'){throw 'simulated partial disable'}}.GetNewClosure();
  Enable={param($adapter) $state.enableCalls++;$state.adapter.Status='Up'}.GetNewClosure();
  Finish={param($watch) $state.finishCalls++}.GetNewClosure();Event={param($name) $state.events+=@($name)}.GetNewClosure()}
}
function State([string]$case){return [pscustomobject]@{case=$case;now=$now;adapter=[pscustomobject]@{Status='Up';InterfaceGuid='{10000000-0000-0000-0000-000000000001}'};contextCalls=0;watchCalls=0;disableCalls=0;enableCalls=0;finishCalls=0;events=@()}}
$guid='10000000-0000-0000-0000-000000000001'
$state=State 'normal';$ops=Ops $state;$ops.Stop={param($id,$start) $state.stopId=$id}.GetNewClosure();$state|Add-Member -NotePropertyName stopId -NotePropertyValue 0
$result=& $module {param($o) Stop-G4ProcessCore $o} $ops
Check ($state.stopId -eq 111 -and $result.ProcessId -eq 111) 'hard-stop core addresses only the twice-validated exact process'
$state=State 'context-change';$state|Add-Member -NotePropertyName stopId -NotePropertyValue 0;$ops=Ops $state;$ops.Stop={param($id,$start) $state.stopId=$id}.GetNewClosure()
Reject {& $module {param($o) Stop-G4ProcessCore $o} $ops} 'changed identity prevents hard stop'
Check ($state.stopId -eq 0) 'changed identity kills no process'
$run=& $module {param($r) New-G4Run $r ('a'*32)} $runtime
Reject {& $module {param($r) New-G4Run $r ('a'*32)} $runtime} 'reused fault ID cannot repeat an action'

# Public routing is exercised with a private inert implementation, never OS APIs.
$routed=& $module {
 $script:routedArguments=$null
 function Invoke-G4WorkerNetwork {param($r,$p,$s,$n,$f,$a,$seconds,$q,$phase,$location) $script:routedArguments=@($r,$p,$s,$n,$f,$a,$seconds,$q,$phase,$location);return @{routed=$true}}
 $x=Invoke-G4NetworkLoss -RuntimeDirectory 'synthetic-runtime' -ExpectedProjectPath ('cloud:h'+('8'*30)) -ExpectedSession ('1'*32) -ExpectedObserverNonce ('2'*32) -FaultId ('5'*32) -AdapterGuid '10000000-0000-0000-0000-000000000001' -Seconds 5 -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ExpectedRequestId ('7'*32) -ExpectedPhase 'upload-pending' -ExpectedLocationId '10000000-0000-0000-0000-000000000002'
 [pscustomobject]@{result=$x;arguments=$script:routedArguments}
}
Check ($routed.result.routed -and $routed.arguments.Count -eq 10 -and $routed.arguments[7] -ceq ('7'*32) -and $routed.arguments[8] -ceq 'upload-pending') 'public network wrapper routes exact phase and identity to reviewed worker only'
Reject {Stop-G4VerifiedCitavi -RuntimeDirectory $runtime -ExpectedProjectPath $good.ProjectPath -ExpectedSession $good.Session -ExpectedObserverNonce $good.ObserverNonce -FaultId ('6'*32) -ConfirmSyntheticSession -ConfirmProcessTermination} 'missing pending request phase rejects termination before context or process lookup'
Check (!(Test-Path -LiteralPath (Join-Path $runtime ('g4-faults\'+('6'*32))))) 'missing phase creates no termination run'
$cancelledId='9'*32;$cancelledRun=Join-Path $runtime ('g4-faults\'+$cancelledId);[void][IO.Directory]::CreateDirectory($cancelledRun)
[IO.File]::WriteAllText((Join-Path $cancelledRun 'cancel-before-start.json'),'{"schema":1}')
Reject {& $module {param($r,$id) New-G4Run $r $id} $runtime $cancelledId} 'preflight cancellation prevents late fault directory reuse'
$stale=& $module {
 function Get-G4Context {throw 'Observer evidence is stale or future dated.'}
 $message=$null;try{Get-G4FaultContext 'synthetic' 'cloud:synthetic' ('1'*32) ('2'*32) 'batch-partial'}catch{$message=$_.Exception.Message}
 Remove-Item Function:Get-G4Context
 return $message
}
Check ($stale -like 'phase-missed:*') 'typed stale observer is an honest missed phase without weakened freshness'
$bomPath=Join-Path $TestDirectory 'bom.json';[IO.File]::WriteAllText($bomPath,'{"ok":true}',[Text.UTF8Encoding]::new($true))
$bom=& $module {param($p) Read-G4Json $p} $bomPath
Check $bom.ok 'strict UTF8 evidence accepts an optional UTF8 BOM'
$shared=Join-Path $TestDirectory 'shared.json';[IO.File]::WriteAllText($shared,'{"ok":true}')
$holding=[IO.File]::Open($shared,[IO.FileMode]::Open,[IO.FileAccess]::Read,([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
try{$sharedResult=& $module {param($f) Read-G4Json $f} $shared;Check $sharedResult.ok 'bounded shared JSON reader works with delete-sharing peer'}finally{$holding.Dispose()}
$replaceSource=@'
using System;
using System.IO;
using System.Text;
using System.Threading;
public static class FeedbackG4Replace {
 public static Thread Writer;
 public static int Failures; public static int SuccessfulReplacements;
 public static void Start(string path) {
  Failures=0;SuccessfulReplacements=0;
  Writer=new Thread(delegate() {
   for(int i=0;i<150;i++) {
    string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
    try {File.WriteAllText(temp,"{\"ok\":true}",new UTF8Encoding(false));File.Replace(temp,path,null);SuccessfulReplacements++;}
    catch(IOException) {Failures++;if(File.Exists(temp))File.Delete(temp);}
    Thread.Sleep(1);
   }
  });Writer.IsBackground=true;Writer.Start();
 }
}
'@
Add-Type -TypeDefinition $replaceSource
$replacePath=Join-Path $TestDirectory 'replace-reader.json';[IO.File]::WriteAllText($replacePath,'{"ok":true}')
[FeedbackG4Replace]::Start($replacePath);$readOK=$true
try{for($i=0;$i -lt 150;$i++){try{$value=& $module {param($p) Read-G4Json $p} $replacePath;if(!$value.ok){$readOK=$false}}catch{$readOK=$false}}}finally{if(![FeedbackG4Replace]::Writer.Join(5000)){throw 'Isolated replacement writer did not stop.'}}
Check ($readOK -and [FeedbackG4Replace]::SuccessfulReplacements -gt 0) 'actual bounded reader coexists with repeated File.Replace through transient IO'

$adapterResult=& $module {
 param($id)
 function Get-NetAdapter {[CmdletBinding()]param([switch]$IncludeHidden) return [pscustomobject]@{InterfaceGuid=('{'+$id.ToUpperInvariant()+'}');Status='Up'}}
 $a=Adapter-ByGuid $id
 Remove-Item Function:Get-NetAdapter
 return $a
} $guid
Check ([guid]$adapterResult.InterfaceGuid -eq [guid]$guid) 'actual adapter lookup accepts braced uppercase CIM GUID'
$command=& $module {param($id) Get-G4RecoveryCommand ([guid]$id)} $guid
$script:recoveryEnabled=0;$script:duplicateAdapter=$false
function Get-NetAdapter {[CmdletBinding()]param([switch]$IncludeHidden) $a=[pscustomobject]@{InterfaceGuid=('{'+$guid.ToUpperInvariant()+'}')};if($script:duplicateAdapter){return @($a,$a)};return $a}
function Enable-NetAdapter {[CmdletBinding(SupportsShouldProcess=$true)]param([Parameter(ValueFromPipeline)]$InputObject)process{$script:recoveryEnabled++}}
& ([scriptblock]::Create($command))
Check ($script:recoveryEnabled -eq 1) 'generated manual recovery command enables one braced CIM adapter'
$script:duplicateAdapter=$true
Reject {& ([scriptblock]::Create($command))} 'manual recovery command rejects ambiguous adapter instead of silent pipeline'
Check ($script:recoveryEnabled -eq 1) 'ambiguous recovery lookup enables no adapter'
Remove-Item Function:Get-NetAdapter,Function:Enable-NetAdapter
# GetContext uses the producer's bridgeRoot path with a real XML/JSON fixture.
$contextRoot=Join-Path $TestDirectory 'context-real-path';[void][IO.Directory]::CreateDirectory((Join-Path $contextRoot 'bridge-data'))
$contextCopy=Join-Path $TestDirectory 'context-module.psm1';[IO.File]::Copy($ModulePath,$contextCopy)
$contextModule=Import-Module $contextCopy -Force -PassThru
$contextFixture=Fixture;$contextFixture.Settings.runtimeDirectory=$contextRoot;$contextFixture.Observer.observedUtc=[DateTimeOffset]::UtcNow.ToString('o')
[IO.File]::WriteAllText((Join-Path $contextRoot 'local-settings.json'),(ConvertTo-Json $contextFixture.Settings))
[IO.File]::WriteAllText((Join-Path $contextRoot 'bridge-data\g4-observer.json'),(ConvertTo-Json $contextFixture.Observer))
$manifest=New-Object Xml.XmlDocument;$manifest.LoadXml('<bridge/>');foreach($property in $contextFixture.Manifest.PSObject.Properties){$manifest.DocumentElement.SetAttribute($property.Name,[string]$property.Value)}
[IO.File]::WriteAllText((Join-Path $contextRoot 'bridge-data\testproject-session.xml'),$manifest.OuterXml)
$contextResult=& $contextModule {
 param($f,$runtime)
 $script:fakeProcess=[pscustomobject]@{Id=111;ProcessName='Citavi';Path='C:\Synthetic\Citavi.exe';StartTime=[DateTime]::Parse($f.Processes[0].StartedUtc).ToUniversalTime()}
 function Get-Process {[CmdletBinding()]param([string]$Name) return $script:fakeProcess}
 Get-G4Context $runtime $f.ExpectedProjectPath $f.ExpectedSession $f.ExpectedObserverNonce
} $contextFixture $contextRoot
Check ($contextResult.ProcessId -eq 111 -and !(Test-Path -LiteralPath (Join-Path $contextRoot 'g4-observer.json'))) 'actual fault context reads observer only from producer bridgeRoot'
Remove-Module $contextModule

$workerSource=& $module {Get-G4WorkerWatchdogSource}
$tokens=$null;$errors=$null;[void][Management.Automation.Language.Parser]::ParseInput($workerSource,[ref]$tokens,[ref]$errors)
Check ($errors.Count -eq 0 -and $workerSource.Contains('-WindowStyle Hidden') -and $workerSource.Contains('worker-permit.json')) 'independent worker/watchdog source parses and uses hidden separate processes'
function Recovery($exited,$identity,$timeout,$alive,$status,$seconds,$count){& $module {param($a,$b,$c,$d,$e,$f,$g) Get-G4RecoveryDecision $a $b $c $d $e $f $g} $exited $identity $timeout $alive $status $seconds $count}
Check ((Recovery $false $true $false $true 'Up' 5 9) -ceq 'wait-worker') 'enabled adapter never permits restorer exit while disable worker is in flight'
Check ((Recovery $false $true $true $true 'Up' 5 9) -ceq 'terminate-owned-worker') 'worker timeout requires termination before recovery completion'
Check ((Recovery $false $true $false $false 'Up' 5 9) -ceq 'terminate-owned-worker') 'controller death requires owned worker termination'
Check ((Recovery $true $false $false $true 'Up' 5 9) -ceq 'recovery-unconfirmed') 'PID reuse or unknown worker identity prevents recovery success'
Check ((Recovery $true $true $false $true 'Disabled' 0 0) -ceq 'enable-and-observe') 'late disable after worker exit requires another enable'
Check ((Recovery $true $true $false $true 'Up' 1 9) -ceq 'observe-enabled') 'one enabled read or short grace cannot complete recovery'
Check ((Recovery $true $true $false $true 'Up' 2.1 3) -ceq 'recovery-observed') 'only worker exit and repeated enabled grace complete recovery'
# Execute the emitted watchdog, not a simulated decision function. A dead
# controller or cancellation before arm must never create a worker or enable.
foreach($earlyMode in @('controller-dead-before-arm','cancel-before-arm','adapter-not-up')){
 $folder=Join-Path $TestDirectory $earlyMode;[void][IO.Directory]::CreateDirectory($folder)
 $script:earlyState=@{Start=[DateTime]::UtcNow.AddMinutes(-1);Status=$(if($earlyMode -eq 'adapter-not-up'){'Disabled'}else{'Up'});AdapterReads=0;Starts=0;Enables=0}
 function Get-NetAdapter {[CmdletBinding()]param([switch]$IncludeHidden) $script:earlyState.AdapterReads++;[pscustomobject]@{Status=$script:earlyState.Status;InterfaceGuid=$guid}}
 function Get-Process {[CmdletBinding()]param([int]$Id) if($Id -eq 12345){return};[pscustomobject]@{Id=$Id;StartTime=$script:earlyState.Start}}
 function Start-Process {[CmdletBinding()]param($FilePath,$ArgumentList,$WindowStyle,[switch]$PassThru) $script:earlyState.Starts++;throw 'No worker may be started'}
 function Enable-NetAdapter {[CmdletBinding(SupportsShouldProcess=$true)]param([Parameter(ValueFromPipeline)]$InputObject)process{$script:earlyState.Enables++;throw 'No enable may be called'}}
 function Start-Sleep {param($Milliseconds) throw 'No recovery polling allowed without a worker'}
 $lease=@{schema=2;token=('a'*32);faultId=('b'*32);adapterGuid=$guid;seconds=5;controllerId=12345;controllerStartedUtc=$script:earlyState.Start.ToString('o');projectPath=$good.ProjectPath;session=$good.Session}
 $leasePath=Join-Path $folder 'lease.json';[IO.File]::WriteAllText($leasePath,(ConvertTo-Json $lease))
 if($earlyMode -eq 'cancel-before-arm'){[IO.File]::WriteAllText((Join-Path $folder 'cancel.json'),(ConvertTo-Json @{schema=1;token=$lease.token;faultId=$lease.faultId;projectPath=$lease.projectPath;session=$lease.session}))}
 $timer=[Diagnostics.Stopwatch]::StartNew();& ([scriptblock]::Create($workerSource)) -LeasePath $leasePath;$timer.Stop()
 $result=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $folder 'watchdog-result.json')))
 Check ($timer.Elapsed.TotalSeconds -lt 1 -and $script:earlyState.Starts -eq 0 -and $script:earlyState.Enables -eq 0 -and $script:earlyState.AdapterReads -eq 1) ($earlyMode+' emitted watchdog terminates under1s with one read and no worker or enable')
 Check ($result.state -ceq $(if($earlyMode -eq 'adapter-not-up'){'recovery-unconfirmed'}else{'not-armed-no-fault'}) -and $result.workerCreated -eq $false -and $result.disableInvoked -eq $false -and $result.networkFaultAttempted -eq $false -and $result.restoreAttempted -eq $false) ($earlyMode+' exact no-worker terminal state is honest')
 Check (!(Test-Path -LiteralPath (Join-Path $folder 'events.ndjson')) -and !(Test-Path -LiteralPath (Join-Path $folder 'worker-permit.json'))) ($earlyMode+' leaves no restore event or worker permit')
 Remove-Item Function:Get-NetAdapter,Function:Get-Process,Function:Start-Process,Function:Enable-NetAdapter,Function:Start-Sleep
}
foreach($scenario in @('late-disable','controller-death','disable-throws')){
 $folder=Join-Path $TestDirectory ('worker-'+$scenario);[void][IO.Directory]::CreateDirectory($folder)
 $script:workerState=@{Mode=$scenario;Folder=$folder;Token=('e'*32);Status='Up';Exited=$false;Refreshes=0;Killed=0;Enabled=0;Trace=New-Object Collections.Generic.List[string];Start=[DateTime]::UtcNow.AddMinutes(-1)}
 function Get-NetAdapter {[CmdletBinding()]param([switch]$IncludeHidden)
  if($script:workerState.Mode -eq 'disable-throws' -and $script:workerState.Exited -and !$script:workerState.ContainsKey('delayedCommit')){$script:workerState.delayedCommit=$true;$script:workerState.Status='Disabled';$script:workerState.Trace.Add('late-disable-after-error')}
  [pscustomobject]@{Status=$script:workerState.Status;InterfaceGuid=('{'+$guid.ToUpperInvariant()+'}')}
 }
 function Enable-NetAdapter {[CmdletBinding(SupportsShouldProcess=$true)]param([Parameter(ValueFromPipeline)]$InputObject)process{$script:workerState.Trace.Add('enable');$script:workerState.Enabled++;$script:workerState.Status='Up'}}
 function Get-Process {[CmdletBinding()]param([int]$Id)
  if($Id -eq 12345 -and $script:workerState.Mode -eq 'controller-death' -and $script:workerState.Refreshes -gt 0){return}
  [pscustomobject]@{Id=$Id;StartTime=$script:workerState.Start}
 }
 function Start-Process {[CmdletBinding()]param($FilePath,$ArgumentList,$WindowStyle,[switch]$PassThru)
  $child=[pscustomobject]@{Id=222;StartTime=$script:workerState.Start}
  $child|Add-Member ScriptProperty HasExited {return $script:workerState.Exited}
  $child|Add-Member ScriptMethod Refresh {
   $script:workerState.Refreshes++
   if($script:workerState.Mode -eq 'disable-throws' -and $script:workerState.Refreshes -ge 3 -and !$script:workerState.Exited){
    $script:workerState.Exited=$true;$script:workerState.Trace.Add('worker-exit')
    [IO.File]::WriteAllText((Join-Path $script:workerState.Folder 'disable-invoked.json'),'{}')
    [IO.File]::WriteAllText((Join-Path $script:workerState.Folder 'disable-finished.json'),(ConvertTo-Json @{token=$script:workerState.Token;processId=222;outcome='worker-failed';disableAttempted=$true;error='CIM timeout after invocation'}))
   }
   if($script:workerState.Mode -eq 'late-disable' -and $script:workerState.Refreshes -ge 3 -and !$script:workerState.Exited){
    $script:workerState.Status='Disabled';$script:workerState.Trace.Add('late-disable');$script:workerState.Exited=$true;$script:workerState.Trace.Add('worker-exit')
    [IO.File]::WriteAllText((Join-Path $script:workerState.Folder 'disable-finished.json'),(ConvertTo-Json @{token=$script:workerState.Token;processId=222;outcome='disable-completed';phaseHit=$true;observedPhaseUtc=[DateTime]::UtcNow.ToString('o');disabledUtc=[DateTime]::UtcNow.ToString('o');responseAlreadyPresent=$false}))
   }
  }
  $child|Add-Member ScriptMethod Kill {$script:workerState.Killed++;$script:workerState.Status='Disabled';$script:workerState.Trace.Add('late-disable');$script:workerState.Exited=$true;$script:workerState.Trace.Add('worker-exit')}
  $child|Add-Member ScriptMethod WaitForExit {param($milliseconds) return $script:workerState.Exited}
  return $child
 }
 $lease=@{schema=2;token=('e'*32);faultId=('f'*32);adapterGuid=$guid;seconds=5;controllerId=12345;controllerStartedUtc=$script:workerState.Start.ToString('o');projectPath=$good.ProjectPath;session=$good.Session}
 $leasePath=Join-Path $folder 'lease.json';[IO.File]::WriteAllText($leasePath,(ConvertTo-Json $lease));[IO.File]::WriteAllText((Join-Path $folder 'arm.json'),(ConvertTo-Json @{token=$lease.token}))
 # Pretend controller dies after the late disable too, so this test never
 # waits out a fault duration. The actual watchdog still runs its UP grace.
 if($scenario -eq 'late-disable'){$script:workerState.Mode='late-disable'}
 & ([scriptblock]::Create($workerSource)) -LeasePath $leasePath
 $report=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $folder 'watchdog-result.json')))
 $trace=@($script:workerState.Trace)
 Check ($report.token -ceq $lease.token -and $report.faultId -ceq $lease.faultId -and $report.projectPath -ceq $lease.projectPath -and $report.session -ceq $lease.session -and [guid]$report.adapterGuid -eq [guid]$guid) ($scenario+' watchdog recovery receipt retains token and exact fault/project binding')
 Check ($report.manualRecoveryCommand -ceq $command) ($scenario+' watchdog recovery command matches the validated controller form')

 Check ($script:workerState.Enabled -ge 1 -and $trace.IndexOf('enable') -gt $trace.IndexOf('worker-exit')) ($scenario+' restores after late disable and definitive worker exit')
 if($scenario -eq 'controller-death'){Check ($script:workerState.Killed -eq 1 -and $report.state -ceq 'recovery-unconfirmed' -and $report.uncertainCimCompletion) 'controller death terminates only owned worker and blocks subsequent tests despite enabled observation'}
 elseif($scenario -eq 'disable-throws'){Check ($report.state -ceq 'recovery-unconfirmed' -and $report.uncertainCimCompletion -and !$report.administrativelyRestored -and $script:workerState.Enabled -ge 1) 'thrown disable with late driver effect remains unconfirmed after worker exit and restoration'}
 else{Check ($report.state -ceq 'recovery-observed' -and $report.enabledObserved -and $report.workerExited) 'actual watchdog requires definitive worker exit and repeated enabled grace'}
 Remove-Item Function:Get-NetAdapter,Function:Enable-NetAdapter,Function:Get-Process,Function:Start-Process
}
# Execute the emitted worker branch with inert adapter/process/boundary backends.
foreach($workerMode in @('success','disable-throws','phase-missed','cancelled','completed-before-disable-observed')){
 $folder=Join-Path $TestDirectory ('branch-'+$workerMode);[void][IO.Directory]::CreateDirectory($folder)
 $stubPath=Join-Path $folder ('boundary-'+$workerMode+'.psm1')
 $global:feedbackG4PhaseCalls=0
 $boundary='function Get-G4Context { return @{synthetic=$true} }; function Assert-G4Phase { '+$(if($workerMode -eq 'completed-before-disable-observed'){ 'param(); $global:feedbackG4PhaseCalls++; if($global:feedbackG4PhaseCalls -gt 1){throw ''phase-missed: request completed''}' }elseif($workerMode -eq 'phase-missed'){"throw 'phase-missed synthetic boundary'"}else{'return'})+' }; Export-ModuleMember -Function Get-G4Context,Assert-G4Phase'
 [IO.File]::WriteAllText($stubPath,$boundary)
 $script:branchState=@{Mode=$workerMode;Status='Up';DisableCalls=0;Start=[DateTime]::UtcNow.AddMinutes(-1)}
 function Get-NetAdapter {[CmdletBinding()]param([switch]$IncludeHidden) return [pscustomobject]@{Status=$script:branchState.Status;InterfaceGuid=('{'+$guid.ToUpperInvariant()+'}')}}
 function Get-Process {[CmdletBinding()]param([int]$Id) return [pscustomobject]@{Id=$Id;StartTime=$script:branchState.Start}}
 function Disable-NetAdapter {[CmdletBinding(SupportsShouldProcess=$true)]param([Parameter(ValueFromPipeline)]$InputObject)process{
  $script:branchState.DisableCalls++;$script:branchState.Status='Disabled'
  if($script:branchState.Mode -eq 'disable-throws'){throw 'Synthetic CIM invocation failed after starting'}
 }}
 $lease=@{schema=2;token=('a'*32);faultId=('b'*32);adapterGuid=$guid;seconds=5;modulePath=$stubPath;moduleSha256=(Get-FileHash -LiteralPath $stubPath).Hash;runtime='synthetic';projectPath=$good.ProjectPath;session=$good.Session;observerNonce=$good.ObserverNonce;requestId=('c'*32);phase='batch-partial';locationId=''}
 $leasePath=Join-Path $folder 'lease.json';[IO.File]::WriteAllText($leasePath,(ConvertTo-Json $lease))
 $permit=@{token=$lease.token;processId=$PID;processStartedUtc=$script:branchState.Start.ToString('o');watchdogId=333;watchdogStartedUtc=$script:branchState.Start.ToString('o');latestDisableUtc=[DateTime]::UtcNow.AddSeconds(4).ToString('o')}
 [IO.File]::WriteAllText((Join-Path $folder 'worker-permit.json'),(ConvertTo-Json $permit))
 if($workerMode -eq 'cancelled'){[IO.File]::WriteAllText((Join-Path $folder 'cancel.json'),(ConvertTo-Json @{schema=1;token=$lease.token;faultId=$lease.faultId;projectPath=$lease.projectPath;session=$lease.session}))}
 & ([scriptblock]::Create($workerSource)) -LeasePath $leasePath -Worker
 $finished=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $folder 'disable-finished.json')))
 if($workerMode -in @('phase-missed','cancelled')){
  Check ($script:branchState.DisableCalls -eq 0 -and !$finished.disableAttempted -and !(Test-Path -LiteralPath (Join-Path $folder 'disable-invoked.json'))) ($workerMode+' actual worker leaves adapter untouched before invocation')
 }else{
  Check ($script:branchState.DisableCalls -eq 1 -and $finished.disableAttempted -and (Test-Path -LiteralPath (Join-Path $folder 'disable-invoked.json'))) ($workerMode+' actual worker durably records invocation before one disable')
  Check ($finished.outcome -ceq $(if($workerMode -in @('success','completed-before-disable-observed')){'disable-completed'}else{'worker-failed'})) ($workerMode+' actual worker records honest completion/error state')
  if($workerMode -eq 'completed-before-disable-observed'){Check ($finished.phaseHit -eq $false -and $finished.disabledUtc -and $finished.observedPhaseUtc) 'actual worker detects target completion between preflight and observed disable'}
 }
 Remove-Module -Name ('boundary-'+$workerMode) -ErrorAction SilentlyContinue
 Remove-Item Function:Get-NetAdapter,Function:Get-Process,Function:Disable-NetAdapter
}

$phaseFolder=Join-Path $runtime ('bridge-data\'+$good.Session);[void][IO.Directory]::CreateDirectory($phaseFolder)
$req='7'*32;$key=$good.ProjectPath.Substring(6);$loc='10000000-0000-0000-0000-000000000002';$ref='10000000-0000-0000-0000-000000000003'
function Phase($kind,$location){& $module {param($r,$p,$s,$q,$k,$l,$c) Assert-G4Phase $r $p $s $q $k $l $c} $runtime $good.ProjectPath $good.Session $req $kind $location $good}
function TextFile($name,$text){[IO.File]::WriteAllText((Join-Path $phaseFolder $name),$text,[Text.UTF8Encoding]::new($false))}
$command='<command requestId="'+$req+'" session="'+$good.Session+'" projectPath="'+$good.ProjectPath+'" projectKey="'+$key+'" operation="apply-batch"><change id="a" field="Title"><value>A</value></change><change id="b" field="Title"><value>B</value></change></command>'
TextFile ($req+'.claimed.xml') $command
$journal='<journal state="prepared" requestId="'+$req+'" projectPath="'+$good.ProjectPath+'" projectKey="'+$key+'"><change id="a" field="Title" mutation="attempted" verified="true"><after>A</after><actual>A</actual></change><change id="b" field="Title" mutation="not-started"><after>B</after></change></journal>'
TextFile ($req+'.journal.xml') $journal
Phase 'batch-partial' '';Check $true 'typed batch guard accepts own verified-and-not-started journal'
foreach($journalState in @('rolling-back','rolled-back','applied','')){
 TextFile ($req+'.journal.xml') ($journal.Replace('state="prepared"',('state="'+$journalState+'"')))
 Reject {Phase 'batch-partial' ''} ('journal state '+$journalState+' is not a live prepared batch')
}
TextFile ($req+'.journal.xml') $journal

TextFile ($req+'.journal.xml') ($journal.Replace('not-started','attempted'))
Reject {Phase 'batch-partial' ''} 'completed or no-longer-partial batch cannot trigger a late fault'
TextFile ($req+'.journal.xml') ($journal.Replace('<after>B</after>','<after>foreign</after>'))
Reject {Phase 'batch-partial' ''} 'foreign journal values cannot trigger a batch fault'
TextFile ($req+'.journal.xml') $journal
TextFile ($req+'.response.xml') '<result />'
Reject {Phase 'batch-partial' ''} 'response appearing before boundary denies fault'
Remove-Item -LiteralPath (Join-Path $phaseFolder ($req+'.response.xml'))
$uploadPath=Join-Path $phaseFolder (('8'*32)+'.upload.xml')
TextFile ($req+'.claimed.xml') ($command.Replace('apply-batch','import-record'))
TextFile ($req+'.import.xml') ('<import requestId="'+$req+'" projectPath="'+$good.ProjectPath+'" projectKey="'+$key+'" newReferenceId="'+$ref+'"><attachment uploadJournal="'+$uploadPath+'" /></import>')
[IO.File]::WriteAllText($uploadPath,('<cloudAttachmentPrototype referenceId="'+$ref+'" ownedLocationId="'+$loc+'" sdkMutationAttempted="true" />'))
$pending=@{schema=1;ready=$true;projectName='CitaviBridgeTest-Matrix';projectPath=$good.ProjectPath;session=$good.Session;observerNonce=$good.ObserverNonce;processId=$good.ProcessId;processStartedUtc=$good.ProcessStartedUtc;shellCount=1;engineProjectCount=1;observedUtc=[DateTimeOffset]::UtcNow.ToString('o');pendingUploads=@(@{referenceId=$ref;locationId=$loc;isRunningOrPending=$true;observedUtc=[DateTimeOffset]::UtcNow.ToString('o')})}
[IO.File]::WriteAllText((Join-Path $runtime 'bridge-data\g4-observer.json'),(ConvertTo-Json -Depth 5 $pending))
Phase 'upload-pending' $loc;Check $true 'typed upload guard accepts exact own reference/location and fresh pending SDK task'
$pending.processStartedUtc=([DateTimeOffset]::Parse($good.ProcessStartedUtc)).UtcDateTime.ToString('o');[IO.File]::WriteAllText((Join-Path $runtime 'bridge-data\g4-observer.json'),(ConvertTo-Json -Depth 5 $pending))
Phase 'upload-pending' $loc;Check $true 'Z and UTC-offset process timestamps bind the same instant'
foreach($bufferChange in @(@{key='ready';value=$false},@{key='session';value=('d'*32)},@{key='observerNonce';value=('e'*32)},@{key='processId';value=999},@{key='projectPath';value='cloud:foreign'},@{key='observedUtc';value=[DateTimeOffset]::UtcNow.AddSeconds(-5).ToString('o')})){
 $prior=$pending[$bufferChange.key];$pending[$bufferChange.key]=$bufferChange.value
 [IO.File]::WriteAllText((Join-Path $runtime 'bridge-data\g4-observer.json'),(ConvertTo-Json -Depth 5 $pending))
 Reject {Phase 'upload-pending' $loc} ('new pending observer buffer '+$bufferChange.key+' cannot bypass phase identity guard')
 $pending[$bufferChange.key]=$prior
}
[IO.File]::WriteAllText((Join-Path $runtime 'bridge-data\g4-observer.json'),(ConvertTo-Json -Depth 5 $pending))

Reject {Phase 'upload-pending' '10000000-0000-0000-0000-000000000004'} 'other upload location cannot trigger the fault'
$pending.pendingUploads[0].observedUtc=[DateTimeOffset]::UtcNow.AddSeconds(-5).ToString('o');[IO.File]::WriteAllText((Join-Path $runtime 'bridge-data\g4-observer.json'),(ConvertTo-Json -Depth 5 $pending))
Reject {Phase 'upload-pending' $loc} 'stale pending SDK task prevents late upload fault'
'RESULT '+$script:n+' fault-control safety checks passed; pure metadata and mocked OS backends only'
