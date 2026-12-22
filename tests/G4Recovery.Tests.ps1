param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $TestDirectory){throw 'New fixture directory required'}
[void][IO.Directory]::CreateDirectory($TestDirectory)
. (Join-Path $PSScriptRoot '..\scripts\G4-Sitzung.ps1')
$script:checks=0;$script:index=0
function Check([bool]$Ok,[string]$Name){if(!$Ok){throw ('FAIL '+$Name)};$script:checks++;'PASS G4 recovery '+$Name}
function WriteJson($Path,$Object){[IO.File]::WriteAllText($Path,(ConvertTo-Json -Depth 8 -InputObject $Object),[Text.UTF8Encoding]::new($false))}
function Get-G4Now {return $script:now}
function Get-G4WatchdogAlive($Ready){return $script:alive}
function Start-Sleep([int]$Milliseconds){
 $script:now=$script:now.AddMilliseconds($Milliseconds)
 if($null -ne $script:delay -and ($script:now-$script:began).TotalSeconds -ge $script:delay -and !(Test-Path -LiteralPath $script:receiptPath)){WriteJson $script:receiptPath $script:receipt}
}
function Fixture {
 $script:index++;$script:now=[DateTimeOffset]::Parse('2026-11-12T12:00:00Z');$script:began=$script:now;$script:delay=$null;$script:alive=$true
 $runtime=Join-Path $TestDirectory ('r'+$script:index);$fault='a'*32;$session='b'*32;$project='cloud:'+('c'*40);$guid=[guid]'30000000-0000-0000-0000-000000000001'
 $dir=Join-Path $runtime ('g4-faults\'+$fault);[void][IO.Directory]::CreateDirectory($dir)
 $script:lease=@{schema=2;token=('d'*32);faultId=$fault;projectPath=$project;session=$session;adapterGuid=$guid.ToString();seconds=5;createdUtc=$script:now.ToString('o');terminalDeadlineUtc=$script:now.AddSeconds(85).ToString('o');controllerId=456}
 WriteJson (Join-Path $dir 'lease.json') $script:lease
 WriteJson (Join-Path $dir 'ready.json') @{token=$script:lease.token;adapterGuid=$guid.ToString();controllerId=456;processId=123;processStartedUtc=$script:now.ToString('o')}
 $script:receipt=@{schema=2;token=$script:lease.token;faultId=$fault;projectPath=$project;session=$session;adapterGuid=$guid.ToString();state='not-armed-no-fault';workerCreated=$false;disableInvoked=$false;networkFaultAttempted=$false;restoreAttempted=$false}
 $script:receiptPath=Join-Path $dir 'watchdog-result.json'
 return @{frame=@{runtime=$runtime;projectPath=$project;session=$session};fault=$fault;guid=$guid;dir=$dir}
}
foreach($seconds in 2..15){
 $f=Fixture;$script:delay=$seconds
 $r=Wait-G4Recovery $f.frame $f.fault $f.guid
 Check ($r.noFaultStarted -and !$r.verified -and ($script:now-$script:began).TotalSeconds -ge $seconds) ('late terminal receipt '+$seconds+'s is no-fault, not recovery-unconfirmed')
}
$f=Fixture;[IO.File]::Move((Join-Path $f.dir 'lease.json'),(Join-Path $f.dir 'old-lease.json'))
$r=Wait-G4Recovery $f.frame $f.fault $f.guid;Check ($r.noFaultStarted -and $r.state -ceq 'phase-missed') 'no lease is missed phase without fault'
$f=Fixture;$script:alive=$false;$r=Wait-G4Recovery $f.frame $f.fault $f.guid
Check (!$r.noFaultStarted -and !$r.verified -and $r.state -ceq 'recovery-unconfirmed' -and $script:now -eq $script:began) 'watchdog exit without receipt stays unconfirmed'
$f=Fixture;$r=Wait-G4Recovery $f.frame $f.fault $f.guid
Check (!$r.noFaultStarted -and $r.state -ceq 'recovery-unconfirmed' -and ($script:now-$script:began).TotalSeconds -eq 85) 'lease bounds waiting, missing receipt never passes'
$f=Fixture;WriteJson (Join-Path $f.dir 'arm.json') @{token=$script:lease.token};WriteJson $script:receiptPath $script:receipt
$r=Wait-G4Recovery $f.frame $f.fault $f.guid;Check (!$r.noFaultStarted -and !$r.verified) 'arm alone without matching finished worker evidence remains unconfirmed'
$f=Fixture;$script:receipt.workerCreated=$true;$script:receipt.workerExited=$true;$script:receipt.workerIdentityVerified=$true;WriteJson $script:receiptPath $script:receipt
$r=Wait-G4Recovery $f.frame $f.fault $f.guid;Check ($r.noFaultStarted -and !$r.verified) 'prewarmed worker fully exited before arm is no-fault'
$f=Fixture;$script:receipt.workerCreated=$true;$script:receipt.workerExited=$false;WriteJson $script:receiptPath $script:receipt
$r=Wait-G4Recovery $f.frame $f.fault $f.guid;Check (!$r.noFaultStarted) 'live prewarmed worker cannot be cleared'
function PostGoProof($Fixture){
 WriteJson (Join-Path $Fixture.dir 'arm.json') @{token=$script:lease.token}
 WriteJson (Join-Path $Fixture.dir 'go.json') @{token=$script:lease.token}
 WriteJson (Join-Path $Fixture.dir 'worker-permit.json') @{token=$script:lease.token;processId=1234}
 WriteJson (Join-Path $Fixture.dir 'disable-finished.json') @{token=$script:lease.token;processId=1234;disableAttempted=$false}
 $script:receipt.state='no-disable-invoked';$script:receipt.goIssued=$true;$script:receipt.workerCreated=$true;$script:receipt.workerExited=$true;$script:receipt.workerIdentityVerified=$true
 WriteJson $script:receiptPath $script:receipt
}
$f=Fixture;PostGoProof $f;$r=Wait-G4Recovery $f.frame $f.fault $f.guid
Check ($r.state -ceq 'phase-missed' -and $r.noFaultStarted -and !$r.verified) 'go issued then boundary rejected is missed phase without recovery acknowledgement'
foreach($defect in @('disable-invoked','missing-finished','foreign-finished','wrong-process','unknown-exit')){
 $f=Fixture;PostGoProof $f
 switch($defect){
  'disable-invoked'{WriteJson (Join-Path $f.dir 'disable-invoked.json') @{token=$script:lease.token}}
  'missing-finished'{[IO.File]::Move((Join-Path $f.dir 'disable-finished.json'),(Join-Path $f.dir 'not-finished.json'))}
  'foreign-finished'{WriteJson (Join-Path $f.dir 'disable-finished.json') @{token=('f'*32);processId=1234;disableAttempted=$false}}
  'wrong-process'{WriteJson (Join-Path $f.dir 'disable-finished.json') @{token=$script:lease.token;processId=9999;disableAttempted=$false}}
  'unknown-exit'{$script:receipt.workerExited=$false;WriteJson $script:receiptPath $script:receipt}
 }
 $r=Wait-G4Recovery $f.frame $f.fault $f.guid;Check ($r.state -ceq 'recovery-unconfirmed' -and !$r.noFaultStarted -and !$r.verified) ('post-go '+$defect+' stays unconfirmed')
}
$f=Fixture;$script:receipt.state='recovery-observed';$script:receipt.administrativelyRestored=$true;$script:receipt.workerExited=$true;$script:receipt.workerIdentityVerified=$true;$script:receipt.uncertainCimCompletion=$false;WriteJson (Join-Path $f.dir 'arm.json') @{token=$script:lease.token};WriteJson $script:receiptPath $script:receipt
$r=Wait-G4Recovery $f.frame $f.fault $f.guid;Check ($r.verified -and !$r.noFaultStarted) 'armed verified recovery remains required'
$armPath=Join-Path $f.dir 'arm.json';[IO.File]::Move($armPath,(Join-Path $f.dir 'removed-arm.json'));$r=Wait-G4Recovery $f.frame $f.fault $f.guid;Check (!$r.verified -and !$r.noFaultStarted) 'positive receipt without arm cannot confirm recovery';[IO.File]::Move((Join-Path $f.dir 'removed-arm.json'),$armPath)
$script:receipt.token='e'*32;WriteJson $script:receiptPath $script:receipt;$failed=$false;try{Wait-G4Recovery $f.frame $f.fault $f.guid|Out-Null}catch{$failed=$true};Check $failed 'foreign terminal receipt rejected'
'RESULT '+$script:checks+' recovery checks passed; virtual clock, no OS actions'
