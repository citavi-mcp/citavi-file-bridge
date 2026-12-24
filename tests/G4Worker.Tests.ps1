param([Parameter(Mandatory)][string]$TestDirectory,
 [ValidateRange(0,15)][int]$ShardIndex=0,[ValidateRange(1,16)][int]$ShardCount=1)
if($ShardIndex -ge $ShardCount){throw 'ShardIndex must be smaller than ShardCount.'}
# Every case belongs to exactly one shard. The cases share no state.
$script:case=0
function Mine([string[]]$Cases){foreach($c in $Cases){if($script:case++ % $ShardCount -eq $ShardIndex){$c}}}
$ErrorActionPreference='Stop'
if($PSVersionTable.PSEdition -ne 'Desktop'){throw 'Use Windows PowerShell5.1'}
if(Test-Path -LiteralPath $TestDirectory){throw 'New isolated directory required'}
[void][IO.Directory]::CreateDirectory($TestDirectory)
$module=Import-Module (Join-Path $PSScriptRoot '..\scripts\G4FaultControl.psm1') -Force -PassThru
$source=& $module {Get-G4WorkerWatchdogSource}
$script:checks=0
function Check([bool]$ok,[string]$label){if(!$ok){throw ('FAIL '+$label)};$script:checks++;'PASS G4 prewarm '+$label}
function JsonFile([string]$path,$value){[IO.File]::WriteAllText($path,(ConvertTo-Json -InputObject $value -Depth 8),[Text.UTF8Encoding]::new($false))}
$guid='10000000-0000-0000-0000-000000000001';$project='cloud:h'+('8'*30);$session='1'*32;$nonce='2'*32;$request='c'*32;$marker='G4 prewarm unique marker'
$phaseCode=& $module {
 $text=''
 foreach($name in @('NGuid','Utc','Read-G4SharedBytes','Read-G4Json','Read-G4Xml','Assert-G4Phase')){$text+='function '+$name+' {'+(Get-Command $name -CommandType Function).Definition+"}`n"}
 return $text
}
foreach($mode in (Mine @('valid','foreign-request','old-request','missing-phase','foreign-token','stale-go','expired-pre-go','cancel-no-trigger','controller-death-before-go','controller-death-with-go'))){
 $folder=Join-Path $TestDirectory $mode;[void][IO.Directory]::CreateDirectory($folder)
 $bridge=Join-Path $folder ('bridge-data\'+$session);[void][IO.Directory]::CreateDirectory($bridge)
 $modulePath=Join-Path $folder ('boundary-'+$mode+'.psm1')
 [IO.File]::WriteAllText($modulePath,($phaseCode+"`nfunction Get-G4Context { return @{synthetic=`$true} }; Export-ModuleMember -Function Get-G4Context,Assert-G4Phase,Read-G4Xml"),[Text.UTF8Encoding]::new($true))
 $script:prewarmState=@{Start=[DateTime]::UtcNow.AddMinutes(-1);Status='Up';DisableCalls=0;ForcedImports=0;NetImports=0;Mode=$mode}
 function Get-NetAdapter {[CmdletBinding()]param([switch]$IncludeHidden) [pscustomobject]@{Status=$script:prewarmState.Status;InterfaceGuid=$guid}}
 function Get-Process {[CmdletBinding()]param([int]$Id) if($Id -eq 12345 -and $script:prewarmState.Mode -in @('controller-death-before-go','controller-death-with-go')){return};[pscustomobject]@{Id=$Id;StartTime=$script:prewarmState.Start}}
 function Disable-NetAdapter {[CmdletBinding(SupportsShouldProcess=$true)]param([Parameter(ValueFromPipeline)]$InputObject)process{$script:prewarmState.DisableCalls++;$script:prewarmState.Status='Disabled'}}
 function Enable-NetAdapter {throw 'No enable in emitted worker branch'}
 function Import-Module {[CmdletBinding()]param([Parameter(Position=0)]$Name,[switch]$Force,[switch]$PassThru) if($Force){$script:prewarmState.ForcedImports++;throw 'No forced module import permitted'};if($Name -ceq 'NetAdapter'){$script:prewarmState.NetImports++;return};Microsoft.PowerShell.Core\Import-Module $Name -PassThru:$PassThru}
 $created=[DateTimeOffset]::UtcNow.AddSeconds(-2);$jobStarted=$created.AddSeconds(-1).ToString('o')
 $lease=@{schema=2;token=('a'*32);faultId=('b'*32);adapterGuid=$guid;seconds=5;createdUtc=$created.ToString('o');workerReadyDeadlineUtc=$created.AddSeconds(20).ToString('o');preGoDeadlineUtc=$(if($mode -ceq 'expired-pre-go'){$created.AddSeconds(-1).ToString('o')}else{$created.AddSeconds(60).ToString('o')});terminalDeadlineUtc=$created.AddSeconds(85).ToString('o');prewarm=$true;expectedMarker=$marker;faultJobStartedUtc=$jobStarted;controllerId=12345;controllerStartedUtc=$script:prewarmState.Start.ToString('o');modulePath=$modulePath;moduleSha256=(Get-FileHash -LiteralPath $modulePath).Hash;runtime=$folder;projectPath=$project;session=$session;observerNonce=$nonce;requestId='';phase='batch-partial';locationId=''}
 $leasePath=Join-Path $folder 'lease.json';JsonFile $leasePath $lease
 JsonFile (Join-Path $folder 'worker-permit.json') @{token=$lease.token;processId=$PID;processStartedUtc=$script:prewarmState.Start.ToString('o');watchdogId=333;watchdogStartedUtc=$script:prewarmState.Start.ToString('o');latestDisableUtc=$created.AddDays(-1).ToString('o')}
 $selected=if($mode -ceq 'foreign-request'){'d'*32}elseif($mode -ceq 'old-request'){'e'*32}else{$request}
 $value=if($mode -ceq 'foreign-request'){'foreign marker'}else{$marker}
 $key=$project.Substring(6)
 [IO.File]::WriteAllText((Join-Path $bridge ($selected+'.claimed.xml')),('<command requestId="'+$selected+'" session="'+$session+'" projectPath="'+$project+'" projectKey="'+$key+'" operation="apply-batch"><change id="a" field="Title"><value>'+ $value+'</value></change><change id="b" field="Title"><value>'+$value+'</value></change></command>'))
 [IO.File]::WriteAllText((Join-Path $bridge ($selected+'.journal.xml')),('<journal state="prepared" requestId="'+$selected+'" projectPath="'+$project+'" projectKey="'+$key+'"><change id="a" field="Title" mutation="attempted" verified="true"><after>'+$value+'</after><actual>'+$value+'</actual></change><change id="b" field="Title" mutation="not-started"><after>'+$value+'</after></change></journal>'))
 if($mode -ceq 'old-request'){[IO.File]::WriteAllText((Join-Path $bridge ($selected+'.response.xml')),'<result/>')}
 if($mode -ceq 'cancel-no-trigger'){JsonFile (Join-Path $folder 'cancel.json') @{schema=1;token=$lease.token;faultId=$lease.faultId;projectPath=$project;session=$session}}
 elseif($mode -cne 'controller-death-before-go'){
  $go=@{schema=1;token=$(if($mode -ceq 'foreign-token'){'f'*32}else{$lease.token});faultId=$lease.faultId;projectPath=$project;session=$session;requestId=$selected;phase=$(if($mode -ceq 'missing-phase'){''}else{'batch-partial'});locationId='';marker=$marker;triggerObservedUtc=[DateTimeOffset]::UtcNow.AddMilliseconds(-10).ToString('o');faultJobStartedUtc=$jobStarted;goWrittenUtc=$(if($mode -ceq 'stale-go'){[DateTimeOffset]::UtcNow.AddSeconds(-5).ToString('o')}else{[DateTimeOffset]::UtcNow.ToString('o')})}
  JsonFile (Join-Path $folder 'arm.json') $go;JsonFile (Join-Path $folder 'go.json') $go
 }
 & ([scriptblock]::Create($source)) -LeasePath $leasePath -Worker
 $finished=Get-Content -LiteralPath (Join-Path $folder 'disable-finished.json') -Raw|ConvertFrom-Json
 if($mode -ceq 'valid'){
  Check ($script:prewarmState.DisableCalls -eq 1 -and $finished.phaseHit -eq $true -and $finished.outcome -ceq 'disable-completed') 'valid go invokes disable once only after real typed phase guard'
  Check ($finished.goWrittenUtc -ceq $go.goWrittenUtc -and $finished.faultJobStartedUtc -ceq $jobStarted -and $finished.triggerObservedUtc -ceq $go.triggerObservedUtc -and $finished.goToDisabledMilliseconds -ge 0 -and $finished.goToDisabledMilliseconds -lt 3000) 'worker preserves timing fields and measures go-to-Disabled'
  Check ($script:prewarmState.NetImports -eq 1 -and $script:prewarmState.ForcedImports -eq 0) 'module and NetAdapter are loaded before ready with no forced boundary import'
  $wr=Get-Content -LiteralPath (Join-Path $folder 'worker-ready.json') -Raw|ConvertFrom-Json
  Check ($wr.workerProcessId -eq $PID -and $wr.watchdogProcessId -eq 333 -and $wr.marker -ceq $marker -and $wr.phase -ceq 'batch-partial' -and $wr.token -ceq $lease.token) 'worker readiness pins exact worker/watchdog identity and marker'
  Check ([DateTime]::Parse($finished.goWrittenUtc).ToUniversalTime() -gt [DateTime]::Parse((Get-Content -LiteralPath (Join-Path $folder 'worker-permit.json') -Raw|ConvertFrom-Json).latestDisableUtc).ToUniversalTime()) 'worker deadline is based on go despite expired startup permit deadline'
 }else{
  Check ($script:prewarmState.DisableCalls -eq 0 -and $finished.disableAttempted -eq $false -and !(Test-Path -LiteralPath (Join-Path $folder 'disable-invoked.json'))) ($mode+' never invokes disable')
 }
 Remove-Module -Name ('boundary-'+$mode) -ErrorAction SilentlyContinue
 Remove-Item Function:Get-NetAdapter,Function:Get-Process,Function:Disable-NetAdapter,Function:Enable-NetAdapter,Function:Import-Module
}
# Execute the full emitted watchdog with a pre-created, inert worker. This
# proves cancellation/controller-death handling without launching an OS process.
foreach($mode in (Mine @('cancel-prepared-worker','controller-death-prepared-worker'))){
 $folder=Join-Path $TestDirectory $mode;[void][IO.Directory]::CreateDirectory($folder)
 $script:preparedWatch=@{Folder=$folder;Start=[DateTime]::UtcNow.AddMinutes(-1);Exited=$false;Refreshes=0;Kills=0;Enables=0;Mode=$mode}
 function Get-NetAdapter {[CmdletBinding()]param([switch]$IncludeHidden) [pscustomobject]@{Status='Up';InterfaceGuid=$guid}}
 function Enable-NetAdapter {[CmdletBinding(SupportsShouldProcess=$true)]param([Parameter(ValueFromPipeline)]$InputObject)process{$script:preparedWatch.Enables++;throw 'Prepared worker never disabled; no enable permitted'}}
 function Get-Process {[CmdletBinding()]param([int]$Id) if($Id -eq 12345 -and $script:preparedWatch.Mode -ceq 'controller-death-prepared-worker' -and $script:preparedWatch.Refreshes -gt 0){return};[pscustomobject]@{Id=$Id;StartTime=$script:preparedWatch.Start}}
 function Start-Process {[CmdletBinding()]param($FilePath,$ArgumentList,$WindowStyle,[switch]$PassThru)
  $child=[pscustomobject]@{Id=222;StartTime=$script:preparedWatch.Start}
  $child|Add-Member ScriptProperty HasExited {return $script:preparedWatch.Exited}
  $child|Add-Member ScriptMethod Refresh {$script:preparedWatch.Refreshes++;if($script:preparedWatch.Mode -ceq 'cancel-prepared-worker'){$script:preparedWatch.Exited=$true;JsonFile (Join-Path $script:preparedWatch.Folder 'disable-finished.json') @{token=('a'*32);processId=222;outcome='worker-failed';disableAttempted=$false;error='phase-missed: cancelled before go'}}}
  $child|Add-Member ScriptMethod Kill {$script:preparedWatch.Kills++;$script:preparedWatch.Exited=$true}
  $child|Add-Member ScriptMethod WaitForExit {param($ms) return $script:preparedWatch.Exited}
  return $child
 }
 $created=[DateTimeOffset]::UtcNow
 $lease=@{schema=2;token=('a'*32);faultId=('b'*32);adapterGuid=$guid;seconds=5;createdUtc=$created.ToString('o');workerReadyDeadlineUtc=$created.AddSeconds(20).ToString('o');preGoDeadlineUtc=$(if($mode -ceq 'expired-pre-go'){$created.AddSeconds(-1).ToString('o')}else{$created.AddSeconds(60).ToString('o')});terminalDeadlineUtc=$created.AddSeconds(85).ToString('o');prewarm=$true;expectedMarker=$marker;faultJobStartedUtc=$created.ToString('o');controllerId=12345;controllerStartedUtc=$script:preparedWatch.Start.ToString('o');projectPath=$project;session=$session;phase='batch-partial'}
 $leasePath=Join-Path $folder 'lease.json';JsonFile $leasePath $lease
 $timer=[Diagnostics.Stopwatch]::StartNew();& ([scriptblock]::Create($source)) -LeasePath $leasePath;$timer.Stop()
 $report=Get-Content -LiteralPath (Join-Path $folder 'watchdog-result.json') -Raw|ConvertFrom-Json
 Check ($report.state -ceq 'not-armed-no-fault' -and $report.workerCreated -eq $true -and $report.workerExited -eq $true -and $report.disableInvoked -eq $false -and $report.restoreAttempted -eq $false -and $script:preparedWatch.Enables -eq 0 -and $timer.Elapsed.TotalSeconds -lt 1) ($mode+' terminates fast without fabricated recovery')
 Check (!(Test-Path -LiteralPath (Join-Path $folder 'arm.json')) -and !(Test-Path -LiteralPath (Join-Path $folder 'events.ndjson'))) ($mode+' leaves no arm or restore event')
 if($mode -ceq 'controller-death-prepared-worker'){Check ($script:preparedWatch.Kills -eq 1) 'controller death stops only the exact owned prepared worker'}
 Remove-Item Function:Get-NetAdapter,Function:Enable-NetAdapter,Function:Get-Process,Function:Start-Process
}
# Post-go: only an identity-bound worker finish can prove that no disable ran.
foreach($mode in (Mine @('go-no-disable','go-missing-finish','go-foreign-finish','go-invoked'))){
 $folder=Join-Path $TestDirectory $mode;[void][IO.Directory]::CreateDirectory($folder)
 $script:goWatch=@{Folder=$folder;Start=[DateTime]::UtcNow.AddMinutes(-1);Exited=$false;Enables=0;Mode=$mode;Status='Up'}
 function Get-NetAdapter {[CmdletBinding()]param([switch]$IncludeHidden) [pscustomobject]@{Status=$script:goWatch.Status;InterfaceGuid=$guid}}
 function Enable-NetAdapter {[CmdletBinding(SupportsShouldProcess=$true)]param([Parameter(ValueFromPipeline)]$InputObject)process{$script:goWatch.Enables++;$script:goWatch.Status='Up'}}
 function Get-Process {[CmdletBinding()]param([int]$Id) [pscustomobject]@{Id=$Id;StartTime=$script:goWatch.Start}}
 function Start-Process {[CmdletBinding()]param($FilePath,$ArgumentList,$WindowStyle,[switch]$PassThru)
  $child=[pscustomobject]@{Id=222;StartTime=$script:goWatch.Start}
  $child|Add-Member ScriptProperty HasExited {return $script:goWatch.Exited}
  $child|Add-Member ScriptMethod Refresh {
   $script:goWatch.Exited=$true
   if($script:goWatch.Mode -cne 'go-missing-finish'){
    JsonFile (Join-Path $script:goWatch.Folder 'disable-finished.json') @{token=$(if($script:goWatch.Mode -ceq 'go-foreign-finish'){'f'*32}else{'a'*32});processId=222;outcome='worker-failed';disableAttempted=($script:goWatch.Mode -ceq 'go-invoked');error='phase-missed: guard rejected go'}
   }
   if($script:goWatch.Mode -ceq 'go-invoked'){JsonFile (Join-Path $script:goWatch.Folder 'disable-invoked.json') @{token=('a'*32);processId=222}}
  }
  $child|Add-Member ScriptMethod Kill {$script:goWatch.Exited=$true}
  $child|Add-Member ScriptMethod WaitForExit {param($ms) return $script:goWatch.Exited}
  return $child
 }
 $created=[DateTimeOffset]::UtcNow.AddSeconds(-1)
 $lease=@{schema=2;token=('a'*32);faultId=('b'*32);adapterGuid=$guid;seconds=5;createdUtc=$created.ToString('o');workerReadyDeadlineUtc=$created.AddSeconds(20).ToString('o');preGoDeadlineUtc=$(if($mode -ceq 'expired-pre-go'){$created.AddSeconds(-1).ToString('o')}else{$created.AddSeconds(60).ToString('o')});terminalDeadlineUtc=$created.AddSeconds(85).ToString('o');prewarm=$true;expectedMarker=$marker;faultJobStartedUtc=$created.ToString('o');controllerId=12345;controllerStartedUtc=$script:goWatch.Start.ToString('o');projectPath=$project;session=$session;requestId='';phase='batch-partial';locationId=''}
 $go=@{schema=1;token=$lease.token;faultId=$lease.faultId;projectPath=$project;session=$session;requestId=$request;phase='batch-partial';locationId='';marker=$marker;triggerObservedUtc=[DateTimeOffset]::UtcNow.AddMilliseconds(-1).ToString('o');faultJobStartedUtc=$lease.faultJobStartedUtc;goWrittenUtc=[DateTimeOffset]::UtcNow.ToString('o')}
 JsonFile (Join-Path $folder 'arm.json') $go;JsonFile (Join-Path $folder 'go.json') $go
 $leasePath=Join-Path $folder 'lease.json';JsonFile $leasePath $lease
 & ([scriptblock]::Create($source)) -LeasePath $leasePath
 $report=Get-Content -LiteralPath (Join-Path $folder 'watchdog-result.json') -Raw|ConvertFrom-Json
 if($mode -ceq 'go-no-disable'){
  Check ($report.state -ceq 'no-disable-invoked' -and $report.goIssued -eq $true -and $report.workerExited -eq $true -and $report.workerIdentityVerified -eq $true -and $report.disableInvoked -eq $false -and $report.networkFaultAttempted -eq $false -and $report.restoreAttempted -eq $false -and $script:goWatch.Enables -eq 0) 'matching worker finish proves no-disable-invoked after go without recovery claim'
 }else{Check ($report.state -ceq 'recovery-unconfirmed' -and $report.goIssued -eq $true -and $report.uncertainCimCompletion -eq $true) ($mode+' cannot claim harmless no-disable without complete owned evidence')}
 Remove-Item Function:Get-NetAdapter,Function:Enable-NetAdapter,Function:Get-Process,Function:Start-Process
}
# Observe SDK-pending after Disable before accepting a later ended buffer.
foreach($mode in (Mine @('upload-ended','upload-status-string-true','upload-status-string-false','upload-status-null','upload-list-null','upload-list-object','upload-duplicate-foreign-reference','upload-foreign-reference','upload-no-post-pending','upload-response-before-disable','upload-no-response','upload-foreign-response','upload-foreign-buffer'))){
 $folder=Join-Path $TestDirectory $mode;[void][IO.Directory]::CreateDirectory($folder)
 $bridge=Join-Path $folder ('bridge-data\'+$session);[void][IO.Directory]::CreateDirectory($bridge)
 $loc='10000000-0000-0000-0000-000000000002';$ref='10000000-0000-0000-0000-000000000003'
 $script:uploadWatch=@{Folder=$folder;Bridge=$bridge;Start=[DateTime]::UtcNow.AddMinutes(-1);Exited=$false;Enables=0;Mode=$mode;Status='Up';Refreshes=0;Location=$loc;Reference=$ref;Project=$project;Session=$session;Nonce=$nonce;Request=$request}
 function Get-NetAdapter {[CmdletBinding()]param([switch]$IncludeHidden) [pscustomobject]@{Status=$script:uploadWatch.Status;InterfaceGuid=$guid}}
 function Enable-NetAdapter {[CmdletBinding(SupportsShouldProcess=$true)]param([Parameter(ValueFromPipeline)]$InputObject)process{$script:uploadWatch.Enables++;$script:uploadWatch.Status='Up'}}
 function Get-Process {[CmdletBinding()]param([int]$Id) if($Id -eq 12345 -and $script:uploadWatch.Refreshes -gt 0){return};[pscustomobject]@{Id=$Id;StartTime=$script:uploadWatch.Start}}
 function Start-Process {[CmdletBinding()]param($FilePath,$ArgumentList,$WindowStyle,[switch]$PassThru)
  $child=[pscustomobject]@{Id=222;StartTime=$script:uploadWatch.Start}
  $child|Add-Member ScriptProperty HasExited {return $script:uploadWatch.Exited}
  $child|Add-Member ScriptMethod Refresh {
   $script:uploadWatch.Refreshes++;$script:uploadWatch.Exited=$true;$script:uploadWatch.Status='Disabled';$now=[DateTimeOffset]::UtcNow
   JsonFile (Join-Path $script:uploadWatch.Folder 'disable-invoked.json') @{token=('a'*32);processId=222}
   JsonFile (Join-Path $script:uploadWatch.Folder 'disable-finished.json') @{token=('a'*32);processId=222;outcome='disable-completed';disableAttempted=$true;phaseHit=$false;observedPhaseUtc=$now.ToString('o');disabledUtc=$now.AddMilliseconds(-20).ToString('o');responseAlreadyPresent=$true;faultDuringPhaseEndedAfter=$false;uploadPendingBeforeDisableUtc=$now.AddMilliseconds(-30).ToString('o');uploadPendingAfterDisableUtc=$(if($script:uploadWatch.Mode -ceq 'upload-no-post-pending'){$null}else{$now.AddMilliseconds(-10).ToString('o')});uploadEndedObservedUtc=$null;requestResponseObservedUtc=$null;ownedReferenceId=$script:uploadWatch.Reference;ownedLocationId=$script:uploadWatch.Location}
   $o=@{schema=1;ready=$true;projectName='CitaviBridgeTest-Matrix';projectPath=$script:uploadWatch.Project;session=$script:uploadWatch.Session;observerNonce=$(if($script:uploadWatch.Mode -ceq 'upload-foreign-buffer'){'f'*32}else{$script:uploadWatch.Nonce});processId=777;processStartedUtc=$script:uploadWatch.Start.ToString('o');shellCount=1;engineProjectCount=1;observedUtc=$now.ToString('o');pendingUploads=@()}
   $item=@{referenceId=$script:uploadWatch.Reference;locationId=$script:uploadWatch.Location;isRunningOrPending=$false;observedUtc=$now.ToString('o')}
   switch -CaseSensitive ($script:uploadWatch.Mode){
    'upload-status-string-true' {$item.isRunningOrPending='true';$o.pendingUploads=@($item)}
    'upload-status-string-false' {$item.isRunningOrPending='false';$o.pendingUploads=@($item)}
    'upload-status-null' {$item.isRunningOrPending=$null;$o.pendingUploads=@($item)}
    'upload-list-null' {$o.pendingUploads=$null}
    'upload-list-object' {$o.pendingUploads=$item}
    'upload-duplicate-foreign-reference' {$foreign=$item.Clone();$foreign.referenceId='foreign-reference';$o.pendingUploads=@($item,$foreign)}
    'upload-foreign-reference' {$item.referenceId='foreign-reference';$o.pendingUploads=@($item)}
   }
   JsonFile (Join-Path (Split-Path $script:uploadWatch.Bridge -Parent) 'g4-observer.json') $o
   if($script:uploadWatch.Mode -cne 'upload-no-response'){
    $actualRequest=if($script:uploadWatch.Mode -ceq 'upload-foreign-response'){'f'*32}else{$script:uploadWatch.Request}
    $path=Join-Path $script:uploadWatch.Bridge ($script:uploadWatch.Request+'.response.xml')
    [IO.File]::WriteAllText($path,('<result requestId="'+$actualRequest+'" session="'+$script:uploadWatch.Session+'" projectPath="'+$script:uploadWatch.Project+'" projectKey="'+$script:uploadWatch.Project.Substring(6)+'" ok="false"/>'))
    if($script:uploadWatch.Mode -ceq 'upload-response-before-disable'){[IO.File]::SetLastWriteTimeUtc($path,$now.AddSeconds(-1).UtcDateTime)}
   }
  }
  $child|Add-Member ScriptMethod Kill {$script:uploadWatch.Exited=$true}
  $child|Add-Member ScriptMethod WaitForExit {param($ms) return $script:uploadWatch.Exited}
  return $child
 }
 $created=[DateTimeOffset]::UtcNow.AddSeconds(-1)
 $lease=@{schema=2;token=('a'*32);faultId=('b'*32);adapterGuid=$guid;seconds=5;createdUtc=$created.ToString('o');workerReadyDeadlineUtc=$created.AddSeconds(20).ToString('o');preGoDeadlineUtc=$(if($mode -ceq 'expired-pre-go'){$created.AddSeconds(-1).ToString('o')}else{$created.AddSeconds(60).ToString('o')});terminalDeadlineUtc=$created.AddSeconds(85).ToString('o');prewarm=$true;expectedMarker=$marker;faultJobStartedUtc=$created.ToString('o');controllerId=12345;controllerStartedUtc=$script:uploadWatch.Start.ToString('o');projectPath=$project;session=$session;observerNonce=$nonce;citaviProcessId=777;citaviProcessStartedUtc=$script:uploadWatch.Start.ToString('o');runtime=$folder;requestId='';phase='upload-pending';locationId=''}
 $go=@{schema=1;token=$lease.token;faultId=$lease.faultId;projectPath=$project;session=$session;requestId=$request;phase='upload-pending';locationId=$loc;marker=$marker;triggerObservedUtc=[DateTimeOffset]::UtcNow.AddMilliseconds(-1).ToString('o');faultJobStartedUtc=$lease.faultJobStartedUtc;goWrittenUtc=[DateTimeOffset]::UtcNow.ToString('o')}
 JsonFile (Join-Path $folder 'arm.json') $go;JsonFile (Join-Path $folder 'go.json') $go
 $leasePath=Join-Path $folder 'lease.json';JsonFile $leasePath $lease
 & ([scriptblock]::Create($source)) -LeasePath $leasePath
 $report=Get-Content -LiteralPath (Join-Path $folder 'watchdog-result.json') -Raw|ConvertFrom-Json
 Check ($report.state -ceq 'recovery-observed' -and $report.disableInvoked -eq $true -and $report.phaseHit -eq $false -and $report.networkFaultAttempted -eq $true) ($mode+' preserves real recovery and separate failed ordinary phase evidence')
 if($mode -ceq 'upload-ended'){
  Check ($report.faultDuringPhaseEndedAfter -eq $true -and $report.ownedReferenceId -ceq $ref -and $report.ownedLocationId -ceq $loc -and $report.uploadPendingBeforeDisableUtc -and $report.uploadPendingAfterDisableUtc -and $report.uploadEndedObservedUtc -and $report.requestResponseObservedUtc) 'upload ended after Disabled requires owned pre/post pending plus later ended buffer and response'
 }else{Check ($report.faultDuringPhaseEndedAfter -eq $false) ($mode+' never fabricates ordered upload-end evidence')}
 Remove-Item Function:Get-NetAdapter,Function:Enable-NetAdapter,Function:Get-Process,Function:Start-Process
}

# Execute the emitted worker itself against real typed upload guards and a
# synthetic SDK-observer producer. A fast ended upload has no post-Disable proof.
foreach($mode in (Mine @('upload-worker-post-pending','upload-worker-ended-immediately'))){
 $folder=Join-Path $TestDirectory $mode;[void][IO.Directory]::CreateDirectory($folder)
 $bridge=Join-Path $folder ('bridge-data\'+$session);[void][IO.Directory]::CreateDirectory($bridge)
 $loc='10000000-0000-0000-0000-000000000002';$ref='10000000-0000-0000-0000-000000000003';$start=[DateTime]::UtcNow.AddMinutes(-1)
 $global:g4UploadWorkerState=@{Folder=$folder;Start=$start;Status='Up';DisableCalls=0;Mode=$mode;Project=$project;Session=$session;Nonce=$nonce;Reference=$ref;Location=$loc}
 function Get-NetAdapter {[CmdletBinding()]param([switch]$IncludeHidden) [pscustomobject]@{Status=$global:g4UploadWorkerState.Status;InterfaceGuid=$guid}}
 function Get-Process {[CmdletBinding()]param([int]$Id) [pscustomobject]@{Id=$Id;StartTime=$global:g4UploadWorkerState.Start}}
 function Disable-NetAdapter {[CmdletBinding(SupportsShouldProcess=$true)]param([Parameter(ValueFromPipeline)]$InputObject)process{$global:g4UploadWorkerState.Status='Disabled';$global:g4UploadWorkerState.DisableCalls++}}
 function Import-Module {[CmdletBinding()]param([Parameter(Position=0)]$Name,[switch]$Force,[switch]$PassThru) if($Force){throw 'No forced imports'};if($Name -ceq 'NetAdapter'){return};Microsoft.PowerShell.Core\Import-Module $Name -PassThru:$PassThru}
 $contextCode=@'
function Get-G4Context {
 $s=$global:g4UploadWorkerState
 if($s.Status -ceq 'Disabled'){
  $now=[DateTimeOffset]::UtcNow.ToString('o');$pending=@()
  if($s.Mode -ceq 'upload-worker-post-pending'){$pending=@(@{referenceId=$s.Reference;locationId=$s.Location;isRunningOrPending=$true;observedUtc=$now})}
  $o=@{schema=1;ready=$true;projectName='CitaviBridgeTest-Matrix';projectPath=$s.Project;session=$s.Session;observerNonce=$s.Nonce;processId=777;processStartedUtc=$s.Start.ToString('o');shellCount=1;engineProjectCount=1;observedUtc=$now;pendingUploads=$pending}
  [IO.File]::WriteAllText((Join-Path $s.Folder 'bridge-data\g4-observer.json'),(ConvertTo-Json -InputObject $o -Depth 8))
 }
 return @{ProjectPath=$s.Project;Session=$s.Session;ObserverNonce=$s.Nonce;ProcessId=777;ProcessStartedUtc=$s.Start.ToString('o')}
}
Export-ModuleMember -Function Get-G4Context,Assert-G4Phase,Read-G4Xml
'@
 $modulePath=Join-Path $folder ($mode+'.psm1');[IO.File]::WriteAllText($modulePath,($phaseCode+"`n"+$contextCode),[Text.UTF8Encoding]::new($true))
 $key=$project.Substring(6)
 [IO.File]::WriteAllText((Join-Path $bridge ($request+'.claimed.xml')),('<command requestId="'+$request+'" session="'+$session+'" projectPath="'+$project+'" projectKey="'+$key+'" operation="import-record"><record><field name="Title">'+$marker+'</field></record></command>'))
 $uploadPath=Join-Path $bridge (('8'*32)+'.upload.xml')
 [IO.File]::WriteAllText((Join-Path $bridge ($request+'.import.xml')),('<import requestId="'+$request+'" projectPath="'+$project+'" projectKey="'+$key+'" newReferenceId="'+$ref+'"><attachment uploadJournal="'+$uploadPath+'"/></import>'))
 [IO.File]::WriteAllText($uploadPath,('<cloudAttachmentPrototype sdkMutationAttempted="true" referenceId="'+$ref+'" ownedLocationId="'+$loc+'"/>'))
 $now=[DateTimeOffset]::UtcNow.ToString('o')
 JsonFile (Join-Path $folder 'bridge-data\g4-observer.json') @{schema=1;ready=$true;projectName='CitaviBridgeTest-Matrix';projectPath=$project;session=$session;observerNonce=$nonce;processId=777;processStartedUtc=$start.ToString('o');shellCount=1;engineProjectCount=1;observedUtc=$now;pendingUploads=@(@{referenceId=$ref;locationId=$loc;isRunningOrPending=$true;observedUtc=$now})}
 $created=[DateTimeOffset]::UtcNow.AddSeconds(-1)
 $lease=@{schema=2;token=('a'*32);faultId=('b'*32);adapterGuid=$guid;seconds=5;createdUtc=$created.ToString('o');workerReadyDeadlineUtc=$created.AddSeconds(20).ToString('o');preGoDeadlineUtc=$created.AddSeconds(60).ToString('o');terminalDeadlineUtc=$created.AddSeconds(85).ToString('o');prewarm=$true;expectedMarker=$marker;faultJobStartedUtc=$created.ToString('o');controllerId=12345;controllerStartedUtc=$start.ToString('o');projectPath=$project;session=$session;observerNonce=$nonce;citaviProcessId=777;citaviProcessStartedUtc=$start.ToString('o');runtime=$folder;requestId='';phase='upload-pending';locationId='';modulePath=$modulePath;moduleSha256=(Get-FileHash -LiteralPath $modulePath).Hash}
 $leasePath=Join-Path $folder 'lease.json';JsonFile $leasePath $lease
 JsonFile (Join-Path $folder 'worker-permit.json') @{token=$lease.token;processId=$PID;processStartedUtc=$start.ToString('o');watchdogId=333;watchdogStartedUtc=$start.ToString('o');latestDisableUtc=$created.AddDays(-1).ToString('o')}
 $go=@{schema=1;token=$lease.token;faultId=$lease.faultId;projectPath=$project;session=$session;requestId=$request;phase='upload-pending';locationId=$loc;marker=$marker;triggerObservedUtc=[DateTimeOffset]::UtcNow.AddMilliseconds(-1).ToString('o');faultJobStartedUtc=$lease.faultJobStartedUtc;goWrittenUtc=[DateTimeOffset]::UtcNow.ToString('o')}
 JsonFile (Join-Path $folder 'arm.json') $go;JsonFile (Join-Path $folder 'go.json') $go
 & ([scriptblock]::Create($source)) -LeasePath $leasePath -Worker
 $finished=Get-Content -LiteralPath (Join-Path $folder 'disable-finished.json') -Raw|ConvertFrom-Json
 Check ($global:g4UploadWorkerState.DisableCalls -eq 1 -and $finished.disableAttempted -eq $true -and $finished.uploadPendingBeforeDisableUtc -and $finished.ownedReferenceId -ceq $ref -and $finished.ownedLocationId -ceq $loc) ($mode+' actual worker captures owned pre-Disable SDK pending evidence')
 if($mode -ceq 'upload-worker-post-pending'){
  Check ($finished.phaseHit -eq $true -and $finished.uploadPendingAfterDisableUtc -and [DateTimeOffset]::Parse($finished.uploadPendingAfterDisableUtc) -ge [DateTimeOffset]::Parse($finished.disabledUtc) -and $finished.faultDuringPhaseEndedAfter -eq $false) 'actual worker records fresh post-Disable pending but invents no upload end'
 }else{Check ($finished.phaseHit -eq $false -and !$finished.uploadPendingAfterDisableUtc -and $finished.faultDuringPhaseEndedAfter -eq $false) 'immediate upload disappearance cannot prove a post-Disable pending phase'}
 Remove-Module -Name $mode -ErrorAction SilentlyContinue
 Remove-Item Function:Get-NetAdapter,Function:Get-Process,Function:Disable-NetAdapter,Function:Import-Module
 Remove-Variable -Scope Global -Name g4UploadWorkerState
}

'RESULT '+$script:checks+' prewarm checks passed; emitted scripts executed with inert functions only'
