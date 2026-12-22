param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $TestDirectory){throw 'New fixture directory required'}
[void][IO.Directory]::CreateDirectory($TestDirectory)
. (Join-Path $PSScriptRoot '..\scripts\G4-Sitzung.ps1')
$script:checks=0;$script:index=0
function Check([bool]$Ok,[string]$Name){if(!$Ok){throw ('FAIL '+$Name)};$script:checks++;'PASS G4 prewarm '+$Name}
function Reject([scriptblock]$Body,[string]$Name){$bad=$false;try{& $Body|Out-Null}catch{$bad=$true};Check $bad $Name}
function Get-G4WatchdogAlive($Ready){return $script:processesAlive}
function Fixture {
 $script:index++;$script:processesAlive=$true
 $runtime=Join-Path $TestDirectory ('r'+$script:index);$fault='a'*32;$session='b'*32;$project='cloud:'+('c'*40);$guid=[guid]'30000000-0000-0000-0000-000000000001'
 $dir=Join-Path $runtime ('g4-faults\'+$fault);[void][IO.Directory]::CreateDirectory($dir)
 $lease=@{schema=2;token=('d'*32);faultId=$fault;projectPath=$project;session=$session;adapterGuid=$guid.ToString();prewarm=$true;expectedMarker='Synthetic owned marker';phase='batch-partial'}
 $ready=@{schema=1;token=$lease.token;faultId=$fault;projectPath=$project;session=$session;adapterGuid=$guid.ToString();marker=$lease.expectedMarker;phase=$lease.phase;workerProcessId=123;workerProcessStartedUtc=[DateTimeOffset]::UtcNow.ToString('o');watchdogProcessId=456;watchdogProcessStartedUtc=[DateTimeOffset]::UtcNow.ToString('o')}
 Write-G4State (Join-Path $dir 'lease.json') $lease;Write-G4State (Join-Path $dir 'worker-ready.json') $ready
 return @{frame=@{runtime=$runtime;projectPath=$project;session=$session};fault=$fault;guid=$guid;dir=$dir;lease=$lease;ready=$ready}
}
$f=Fixture;$binding=Wait-G4NetworkReady $f.frame $f.fault $f.guid ([pscustomobject]@{State='Running'}) 'Synthetic owned marker' 'batch-partial'
Check ($binding.lease.token -ceq $f.lease.token -and !(Test-Path -LiteralPath (Join-Path $f.dir 'go.json'))) 'readiness binds both identities without authorizing disable'
Reject {Wait-G4NetworkReady $f.frame $f.fault $f.guid ([pscustomobject]@{State='Failed'}) 'Synthetic owned marker' 'batch-partial'} 'terminal fault job cannot authorize backend despite existing ready file'
$trigger=@{requestId=('e'*32);triggerObservedUtc=[DateTimeOffset]::UtcNow.UtcDateTime.ToString('o')}
$go=Write-G4Go $f.frame $binding $trigger ([DateTimeOffset]::UtcNow.UtcDateTime.ToString('o'))
$stored=Read-G4Json (Join-Path $f.dir 'go.json')
Check ($stored.token -ceq $f.lease.token -and $stored.requestId -ceq $trigger.requestId -and $stored.phase -ceq 'batch-partial' -and $stored.marker -ceq 'Synthetic owned marker' -and $stored.triggerObservedUtc -and $stored.faultJobStartedUtc -and $stored.goWrittenUtc) 'go stores typed exact request and all three timestamps'
Check ((Hash-G4File (Join-Path $f.dir 'go.json')) -ceq (Hash-G4File (Join-Path $f.dir 'arm.json'))) 'arm and go contain identical binding'
Reject {Write-G4Go $f.frame $binding $trigger ''} 'second go cannot overwrite prior authorization'
foreach($defect in @('token','marker','phase','projectPath')){
 $f=Fixture;$f.ready[$defect]='foreign';Write-G4State (Join-Path $f.dir 'worker-ready.json') $f.ready
 Reject {Wait-G4NetworkReady $f.frame $f.fault $f.guid ([pscustomobject]@{State='Running'}) 'Synthetic owned marker' 'batch-partial'} ('foreign ready '+$defect+' rejected')
}
$f=Fixture;$script:processesAlive=$false
Reject {Wait-G4NetworkReady $f.frame $f.fault $f.guid ([pscustomobject]@{State='Running'}) 'Synthetic owned marker' 'batch-partial'} 'unverified prewarmed process blocks publication'
$f=Fixture;$b=@{lease=$f.lease;ready=$f.ready;directory=$f.dir;marker=$f.lease.expectedMarker;phase='batch-partial'}
Reject {Write-G4Go $f.frame $b $null ''} 'missing required phase trigger cannot arm'
$trigger=@{requestId=('e'*32);triggerObservedUtc=[DateTimeOffset]::UtcNow.AddSeconds(-5).ToString('o')}
Reject {Write-G4Go $f.frame $b $trigger ''} 'stale trigger cannot arm'
Check (!(Test-Path -LiteralPath (Join-Path $f.dir 'arm.json'))) 'invalid go validation leaves no arm file'
$f=Fixture;$b=@{lease=$f.lease;ready=$f.ready;directory=$f.dir;marker=$f.lease.expectedMarker;phase='upload-pending'}
$trigger=@{requestId=('e'*32);triggerObservedUtc=[DateTimeOffset]::UtcNow.ToString('o')}
Reject {Write-G4Go $f.frame $b $trigger ''} 'upload go without owned location cannot arm'
$f=Fixture;$f.lease.preGoDeadlineUtc=[DateTimeOffset]::UtcNow.AddSeconds(-1).ToString('o');$b=@{lease=$f.lease;ready=$f.ready;directory=$f.dir;marker=$f.lease.expectedMarker;phase='batch-partial'}
$trigger=@{requestId=('e'*32);triggerObservedUtc=[DateTimeOffset]::UtcNow.ToString('o')}
Reject {Write-G4Go $f.frame $b $trigger ''} 'expired immutable pre-Go deadline cannot authorize disable'
Check (!(Test-Path -LiteralPath (Join-Path $f.dir 'arm.json'))) 'expired pre-Go creates no arm'
'RESULT '+$script:checks+' prewarm controller checks; fake processes, no OS mutation'
