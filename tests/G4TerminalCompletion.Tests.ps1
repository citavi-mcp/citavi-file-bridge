param([Parameter(Mandatory)][string]$TestDirectory,[string]$ModulePath,
 [ValidateRange(0,15)][int]$ShardIndex=0,[ValidateRange(1,16)][int]$ShardCount=1)
$ErrorActionPreference='Stop'
if($ShardIndex -ge $ShardCount){throw 'ShardIndex must be smaller than ShardCount.'}
if(!$ModulePath){$ModulePath=Join-Path $PSScriptRoot '..\scripts\G4FaultControl.psm1'}
if(Test-Path -LiteralPath $TestDirectory){throw 'New fixture directory required.'}
[void][IO.Directory]::CreateDirectory($TestDirectory)
$module=Import-Module $ModulePath -Force -PassThru;$source=& $module {Get-G4WorkerWatchdogSource}
$script:checks=0
function Check([bool]$ok,[string]$label){if(!$ok){throw ('FAIL '+$label)};$script:checks++;'PASS terminal completion '+$label}
function WriteFixture([string]$p,$v){[IO.File]::WriteAllText($p,(ConvertTo-Json -InputObject $v -Depth 8),[Text.UTF8Encoding]::new($false))}
$guid='10000000-0000-0000-0000-000000000001';$project='cloud:h'+('8'*30);$session='1'*32
$modes=@('complete-before-exit','complete-at-real-deadline','complete-exits-after-receipt','missing-finish','foreign-token','foreign-pid','foreign-start','late-finish','late-file','string-attempt','bad-order','foreign-go','missing-invoked','oversize-finish','failed-outcome','error-with-outcome')
for($i=$ShardIndex;$i -lt $modes.Count;$i+=$ShardCount){
 $mode=$modes[$i]
 $dir=Join-Path $TestDirectory $mode;[void][IO.Directory]::CreateDirectory($dir)
 $created=[DateTimeOffset]::UtcNow.AddSeconds(-1)
 $lease=@{schema=2;token=('a'*32);faultId=('b'*32);adapterGuid=$guid;seconds=5;createdUtc=$created.ToString('o');preGoDeadlineUtc=$created.AddSeconds(60).ToString('o');workerReadyDeadlineUtc=$created.AddSeconds(20).ToString('o');terminalDeadlineUtc=$created.AddSeconds(85).ToString('o');prewarm=$true;expectedMarker='Citavi G4 synthetic';controllerId=12345;controllerStartedUtc=[DateTimeOffset]::UtcNow.AddMinutes(-1).ToString('o');projectPath=$project;session=$session;requestId='';phase='';locationId='';faultJobStartedUtc=$created.ToString('o')}
 $go=@{schema=1;token=$lease.token;faultId=$lease.faultId;projectPath=$project;session=$session;requestId='';phase='';locationId='';marker=$lease.expectedMarker;goWrittenUtc=[DateTimeOffset]::UtcNow.ToString('o');triggerObservedUtc=$null;faultJobStartedUtc=$lease.faultJobStartedUtc}
 WriteFixture (Join-Path $dir 'go.json') $go;WriteFixture (Join-Path $dir 'arm.json') $go;WriteFixture (Join-Path $dir 'lease.json') $lease
 $script:terminalFixture=@{Mode=$mode;Dir=$dir;Start=[DateTimeOffset]::Parse($lease.controllerStartedUtc).UtcDateTime;Status='Up';Refreshes=0;Exited=$false;Kills=0;Enables=0;Go=$go.goWrittenUtc;Token=$lease.token}
 function Get-Process {[CmdletBinding()]param([int]$Id) if($Id -eq 12345 -and $script:terminalFixture.Refreshes -gt 0 -and $script:terminalFixture.Mode -cne 'complete-at-real-deadline'){return};[pscustomobject]@{Id=$Id;StartTime=$script:terminalFixture.Start}}
 function Get-NetAdapter {[CmdletBinding()]param([switch]$IncludeHidden) [pscustomobject]@{Status=$script:terminalFixture.Status;InterfaceGuid=$guid}}
 function Enable-NetAdapter {[CmdletBinding(SupportsShouldProcess=$true)]param([Parameter(ValueFromPipeline)]$InputObject)process{$script:terminalFixture.Enables++;$script:terminalFixture.Status='Up'}}
 function Start-Process {[CmdletBinding()]param($FilePath,$ArgumentList,$WindowStyle,[switch]$PassThru)
  $child=[pscustomobject]@{Id=222;StartTime=$script:terminalFixture.Start}
  $child|Add-Member ScriptProperty HasExited {return $script:terminalFixture.Exited}
  $child|Add-Member ScriptMethod Refresh {
   $s=$script:terminalFixture;$s.Refreshes++
   if($s.Refreshes -ne 1){if($s.Mode -ceq 'complete-exits-after-receipt'){$s.Exited=$true};return}
   $s.Status='Disabled';$goTime=[DateTimeOffset]::Parse($s.Go);$now=[DateTimeOffset]::UtcNow
   WriteFixture (Join-Path $s.Dir 'disable-start.json') @{token=$s.Token;processId=222;processStartedUtc=$(if($s.Mode -ceq 'foreign-start'){$s.Start.AddMinutes(1).ToString('o')}else{$s.Start.ToString('o')});utc=$goTime.ToString('o')}
   if($s.Mode -cne 'missing-invoked'){WriteFixture (Join-Path $s.Dir 'disable-invoked.json') @{token=$s.Token;processId=222;utc=$goTime.ToString('o')}}
   if($s.Mode -eq 'missing-finish'){return}
   $finished=@{token=$(if($s.Mode -ceq 'foreign-token'){'f'*32}else{$s.Token});processId=$(if($s.Mode -ceq 'foreign-pid'){223}else{222});outcome=$(if($s.Mode -ceq 'failed-outcome'){'worker-failed'}else{'disable-completed'});disableAttempted=$(if($s.Mode -ceq 'string-attempt'){'true'}else{$true});error=$(if($s.Mode -ceq 'error-with-outcome'){'failed'}else{$null});goWrittenUtc=$(if($s.Mode -ceq 'foreign-go'){$goTime.AddSeconds(-1).ToString('o')}else{$s.Go});disabledUtc=$(if($s.Mode -ceq 'bad-order'){$goTime.AddSeconds(-1).ToString('o')}else{$now.ToString('o')});utc=$(if($s.Mode -ceq 'late-finish'){$goTime.AddSeconds(6.001).ToString('o')}else{$now.ToString('o')});phaseHit=$null;observedPhaseUtc=$null;responseAlreadyPresent=$false}
   $finishPath=Join-Path $s.Dir 'disable-finished.json'
   if($s.Mode -ceq 'oversize-finish'){[IO.File]::WriteAllText($finishPath,('x'*32769))}else{WriteFixture $finishPath $finished}
   if($s.Mode -ceq 'late-file'){[IO.File]::SetLastWriteTimeUtc($finishPath,$goTime.AddSeconds(6.001).UtcDateTime)}
  }
  $child|Add-Member ScriptMethod Kill {$script:terminalFixture.Kills++;$script:terminalFixture.Exited=$true}
  $child|Add-Member ScriptMethod WaitForExit {param($Milliseconds) return $script:terminalFixture.Exited}
  return $child
 }
 & ([scriptblock]::Create($source)) -LeasePath (Join-Path $dir 'lease.json')
 $report=Get-Content -LiteralPath (Join-Path $dir 'watchdog-result.json') -Raw -Encoding UTF8|ConvertFrom-Json
 if($mode -in @('complete-before-exit','complete-at-real-deadline','complete-exits-after-receipt')){
  Check ($report.state -ceq 'recovery-observed' -and !$report.uncertainCimCompletion -and $report.workerExited -and $report.workerIdentityVerified -and $report.administrativelyRestored) ($mode+' recognizes completed CIM before process teardown')
  Check ($report.terminalCompletionAccepted -eq $true -and $script:terminalFixture.Status -ceq 'Up' -and $script:terminalFixture.Enables -gt 0) ($mode+' restores adapter after independent terminal proof')
  Check ($script:terminalFixture.Kills -eq $(if($mode -ceq 'complete-exits-after-receipt'){0}else{1})) ($mode+' only terminates the still-live exact owned child')
  Check ($report.workerStopDecisionBasis -ceq $(if($mode -ceq 'complete-at-real-deadline'){'deadline-reached'}else{'controller-not-alive'}) -and $report.workerStopDecisionUtc) ($mode+' records stop decision basis separately from later recovery reason')
 }else{Check ($report.state -ceq 'recovery-unconfirmed' -and $report.uncertainCimCompletion -and !$report.terminalCompletionAccepted) ($mode+' never treats uncertain CIM as confirmed completion')}
 Remove-Item Function:Get-Process,Function:Get-NetAdapter,Function:Enable-NetAdapter,Function:Start-Process
}
# Pure boundary predicate reproduces the observed 5.921-second completion without sleep.
if($ShardIndex -eq 0){
$goTime=[DateTimeOffset]::new(2026,1,1,0,0,0,[TimeSpan]::Zero);$start=$goTime.AddMinutes(-1).ToString('o');$lease=@{token=('a'*32)}
$finished=[pscustomobject]@{token=$lease.token;processId=222;outcome='disable-completed';disableAttempted=$true;error=$null;goWrittenUtc=$goTime.ToString('o');disabledUtc=$goTime.AddMilliseconds(5921).ToString('o');utc=$goTime.AddMilliseconds(5922).ToString('o')}
$started=[pscustomobject]@{token=$lease.token;processId=222;processStartedUtc=$start;utc=$goTime.ToString('o')};$invoked=[pscustomobject]@{token=$lease.token;processId=222;utc=$goTime.ToString('o')};$permit=[pscustomobject]@{token=$lease.token;processId=222;processStartedUtc=$start}
$accepted=& $module {param($l,$f,$s,$i,$p,$b,$g) Test-G4TerminalDisableReceipt $l $f $s $i $p 222 $b $g.AddSeconds(6) $g.AddMilliseconds(5923) $g.ToString('o')} $lease $finished $started $invoked $permit $start $goTime
Check $accepted 'actual 5.921-second completion fits unchanged six-second deadline'
$finished.utc=$goTime.AddMilliseconds(6001).ToString('o')
$accepted=& $module {param($l,$f,$s,$i,$p,$b,$g) Test-G4TerminalDisableReceipt $l $f $s $i $p 222 $b $g.AddSeconds(6) $g.AddMilliseconds(6002) $g.ToString('o')} $lease $finished $started $invoked $permit $start $goTime
Check (!$accepted) 'completion after six seconds is not excused or retried'
$finished.utc=$goTime.AddMilliseconds(5922).ToString('o')
foreach($bad in @('string-pid','array-token','boolean-error','array-timestamp')){
 $copy=ConvertFrom-Json (ConvertTo-Json $finished);$startCopy=ConvertFrom-Json (ConvertTo-Json $started)
 switch($bad){'string-pid'{$copy.processId='222'};'array-token'{$copy.token=@($lease.token)};'boolean-error'{$copy.error=$false};'array-timestamp'{$startCopy.utc=@($started.utc)}}
 $accepted=& $module {param($l,$f,$s,$i,$p,$b,$g) Test-G4TerminalDisableReceipt $l $f $s $i $p 222 $b $g.AddSeconds(6) $g.AddMilliseconds(5923) $g.ToString('o')} $lease $copy $startCopy $invoked $permit $start $goTime
 Check (!$accepted) ($bad+' cannot weaken terminal receipt binding')
}
$accepted=& $module {param($l,$f,$s,$i,$p,$b,$g) Test-G4TerminalDisableReceipt $l $f $s $i $p 222 $b $g.AddSeconds(6) $g.AddMilliseconds(6001) $g.ToString('o')} $lease $finished $started $invoked $permit $start $goTime
Check (!$accepted) 'late publication cannot rely only on an earlier claimed completion time'
$accepted=& $module {param($l,$f,$s,$i,$p,$b,$g) Test-G4TerminalDisableReceipt $l $f $s $i $p 222 $b $g.AddSeconds(7) $g.AddMilliseconds(5923) $g.ToString('o')} $lease $finished $started $invoked $permit $start $goTime
Check (!$accepted) 'prepared-worker six-second deadline cannot be silently enlarged'
}
'RESULT '+$script:checks+' terminal completion checks passed; all adapter and process functions inert'
