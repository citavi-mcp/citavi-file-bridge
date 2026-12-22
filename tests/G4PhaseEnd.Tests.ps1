param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $TestDirectory){throw 'New fixture directory required'}
[void][IO.Directory]::CreateDirectory($TestDirectory)
. (Join-Path $PSScriptRoot '..\scripts\G4-Sitzung.ps1')
$script:checks=0;$script:index=0
function Check([bool]$Ok,[string]$Name){if(!$Ok){throw ('FAIL '+$Name)};$script:checks++;'PASS G4 ended phase '+$Name}
function Fixture {
 $script:index++;$folder=Join-Path $TestDirectory ('r'+$script:index);[void][IO.Directory]::CreateDirectory($folder)
 $now=[DateTimeOffset]::UtcNow;$request='a'*32;$session='b'*32;$key='c'*40;$project='cloud:'+$key
 $file=Join-Path $folder ($request+'.response.xml')
 [IO.File]::WriteAllText($file,('<result requestId="'+$request+'" session="'+$session+'" projectPath="'+$project+'" projectKey="'+$key+'" ok="false"/>'))
 [IO.File]::SetLastWriteTimeUtc($file,$now.AddMilliseconds(-100).UtcDateTime)
 $receipt=@{faultDuringPhaseEndedAfter=$true;disabledUtc=$now.AddSeconds(-2).ToString('o');uploadPendingBeforeDisableUtc=$now.AddSeconds(-3).ToString('o');uploadPendingAfterDisableUtc=$now.AddSeconds(-1.5).ToString('o');uploadEndedObservedUtc=$now.AddSeconds(-1).ToString('o');requestResponseObservedUtc=([DateTimeOffset](Get-Item -LiteralPath $file).LastWriteTimeUtc).ToString('o');ownedReferenceId='reference';ownedLocationId='location'}
 return @{frame=@{folder=$folder;session=$session;projectPath=$project;projectKey=$key};file=$file;state=@{caseNumber=11;requestId=$request;trigger=@{referenceId='reference';locationId='location'};recoveryEvidence=@{verified=$true;receipt=$receipt}}}
}
$f=Fixture;Check (Confirm-G4PhaseEndedAfter $f.frame $f.state) 'own pending after disabled then end and later bound failed response are distinct review evidence'
foreach($defect in @('not-verified','different-case','different-owner','end-before-pending','pending-before-disabled','no-post-pending','no-response','old-response','foreign-response','wrong-recorded-response-time')){
 $f=Fixture;$r=$f.state.recoveryEvidence.receipt
 switch($defect){
  'not-verified'{$f.state.recoveryEvidence.verified=$false}
  'different-case'{$f.state.caseNumber=12}
  'different-owner'{$r.ownedLocationId='foreign'}
  'end-before-pending'{$r.uploadEndedObservedUtc=$r.uploadPendingBeforeDisableUtc}
  'pending-before-disabled'{$r.uploadPendingAfterDisableUtc=$r.uploadPendingBeforeDisableUtc}
  'no-post-pending'{$r.uploadPendingAfterDisableUtc=$null}
  'no-response'{[IO.File]::Move($f.file,($f.file+'.absent'))}
  'old-response'{[IO.File]::SetLastWriteTimeUtc($f.file,([DateTimeOffset]::Parse($r.disabledUtc).AddSeconds(-1).UtcDateTime))}
  'foreign-response'{[IO.File]::WriteAllText($f.file,'<result requestId="foreign"/>')}
  'wrong-recorded-response-time'{$r.requestResponseObservedUtc=$r.disabledUtc}
 }
 Check (!(Confirm-G4PhaseEndedAfter $f.frame $f.state)) ($defect+' cannot promote ended phase evidence')
}
'RESULT '+$script:checks+' phase-ended checks; file metadata only, no SDK/network/process actions'
