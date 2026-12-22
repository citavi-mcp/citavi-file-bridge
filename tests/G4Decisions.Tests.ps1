param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $TestDirectory){throw 'New test directory required.'}
[void][IO.Directory]::CreateDirectory($TestDirectory)
. (Join-Path $PSScriptRoot '..\scripts\G4-Sitzung.ps1')
$script:checks=0;$script:index=0
function Check([bool]$Condition,[string]$Name){if(!$Condition){throw ('FAIL '+$Name)};$script:checks++;'PASS G4 decisions '+$Name}
function Reject([scriptblock]$Body,[string]$Name){$bad=$false;try{& $Body|Out-Null}catch{$bad=$true};Check $bad $Name}
function WriteJson([string]$Path,$Value){[IO.File]::WriteAllText($Path,(ConvertTo-Json -Depth 10 -InputObject $Value),[Text.UTF8Encoding]::new($false))}
function Fixture {
 $script:index++;$runtime=Join-Path $TestDirectory ('r'+$script:index);[void][IO.Directory]::CreateDirectory($runtime)
 $cloud='m'+('1'*30);$guid=[guid]'30000000-0000-0000-0000-000000000001'
 $config=@{projectName='CitaviBridgeTest-Matrix';projectType='DesktopCloud';mode='CloudTestWrites';projectPath=('cloud:'+$cloud);cloudProjectId=$cloud;runtimeDirectory=$runtime;cloudWritesEnabled=$true;cloudTestProjectConfirmed=$true}
 WriteJson (Join-Path $runtime 'local-settings.json') $config
 return @{runtime=$runtime;config=$config;guid=$guid;path=(Join-Path $runtime 'g4-session-decisions.json')}
}
function MakeDecision($Fixture){return New-G4DecisionFile -RuntimeDirectory $Fixture.runtime -AdapterInterfaceGuid $Fixture.guid -ConfirmSyntheticSession -ConfirmOriginalClosed -ConfirmAdapterRoute}
function BoundPlan($Fixture,$Decision){return [pscustomobject]@{sessionPlanId=$Decision.sessionPlanId;projectPath=$Fixture.config.projectPath;adapter=@{interfaceGuid=$Fixture.guid.ToString()}}}
function Pdf([string]$Path,[long]$Bytes,[string]$Header='%PDF-'){
 $stream=[IO.File]::Open($Path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
 try{$stream.SetLength($Bytes);$prefix=[Text.Encoding]::ASCII.GetBytes($Header);$stream.Write($prefix,0,$prefix.Length)}finally{$stream.Dispose()}
}

$f=Fixture;$created=MakeDecision $f;$d=Read-G4Json $f.path;$plan=BoundPlan $f $d
Check ($created.state -ceq 'decisions-created-not-run' -and !$created.remoteVerified -and !$created.gatePassed) 'decision creation makes no live/pass claim'
Check ($d.schema -eq 2 -and $d.sessionPlanId -cmatch '\A[a-f0-9]{32}\z' -and $d.projectPath -ceq $f.config.projectPath) 'schema2 binds a fresh plan identity and exact matrix'
Check ($d.phaseMissedPolicy -ceq 'continue-other-cases-no-retry' -and $d.maximumPdfMiB -eq 25 -and ($d.notProducibleCases -join ',') -ceq '2' -and ($d.acceptedUnverifiedCases -join ',') -ceq '7,8,9,15') 'approved continue PDF25 and case2 choices are exact'
Check ($d.notProducibleReasons.'2'.state -ceq 'not-producible-accepted' -and $d.notProducibleReasons.'2'.batchSeconds -eq 1.27 -and $d.notProducibleReasons.'2'.shutdownSeconds -eq 0.88 -and $d.notProducibleReasons.'2'.coreDelayAllowed -is [bool] -and !$d.notProducibleReasons.'2'.coreDelayAllowed -and $d.notProducibleReasons.'2'.reason) 'case2 retains measured rationale without core delay or pass'
Check ((Assert-G4Decisions $f.runtime $plan).sessionPlanId -ceq $d.sessionPlanId) 'actual validator accepts exact fresh bound decisions'
$before=Hash-G4File $f.path
Reject {MakeDecision $f} 'existing decisions cannot be overwritten'
Check ((Hash-G4File $f.path) -ceq $before) 'rejected creation preserves exact original bytes'
foreach($missing in @('ConfirmSyntheticSession','ConfirmOriginalClosed','ConfirmAdapterRoute')){
 $f=Fixture;$params=@{RuntimeDirectory=$f.runtime;AdapterInterfaceGuid=$f.guid;ConfirmSyntheticSession=$true;ConfirmOriginalClosed=$true;ConfirmAdapterRoute=$true};$params.Remove($missing)
 Reject {New-G4DecisionFile @params} ('missing '+$missing+' refuses creation')
 Check (!(Test-Path -LiteralPath $f.path)) ('missing '+$missing+' writes no decisions')
}
$f=Fixture
Reject {New-G4DecisionFile -RuntimeDirectory $f.runtime -AdapterInterfaceGuid ([guid]::Empty) -ConfirmSyntheticSession -ConfirmOriginalClosed -ConfirmAdapterRoute} 'empty adapter identity rejected'
Check (!(Test-Path -LiteralPath $f.path)) 'invalid adapter writes no decisions'
$f=Fixture;$f.config.projectName='Original Library';WriteJson (Join-Path $f.runtime 'local-settings.json') $f.config
Reject {MakeDecision $f} 'original library cannot receive synthetic decisions'
foreach($defect in @('old-schema','wrong-plan','wrong-project','unconfirmed','missing-reason','wrong-measurement','core-delay','pdf-too-large','foreign-adapter')){
 $f=Fixture;$null=MakeDecision $f;$d=Read-G4Json $f.path;$plan=BoundPlan $f $d
 switch($defect){
  'old-schema'{$d.schema=1}
  'wrong-plan'{$d.sessionPlanId='f'*32}
  'wrong-project'{$d.projectPath='cloud:foreign'}
  'unconfirmed'{$d.userConfirmed=$false}
  'missing-reason'{$d.notProducibleReasons.'2'.reason=''}
  'wrong-measurement'{$d.notProducibleReasons.'2'.batchSeconds=99}
  'core-delay'{$d.notProducibleReasons.'2'.coreDelayAllowed=$true}
  'pdf-too-large'{$d.maximumPdfMiB=26}
  'foreign-adapter'{$d.adapterInterfaceGuid='30000000-0000-0000-0000-000000000002'}
 }
 WriteJson $f.path $d
 Reject {Assert-G4Decisions $f.runtime $plan} ($defect+' cannot authorize a bound plan')
}
$f=Fixture;$null=MakeDecision $f;$d=Read-G4Json $f.path;$plan=BoundPlan $f $d
$plan|Add-Member NoteProperty decisionsSha256 (Hash-G4File $f.path)
Check ((Assert-G4Decisions $f.runtime $plan).maximumPdfMiB -eq 25) 'prepared hash accepts identical decision file'
[IO.File]::AppendAllText($f.path,' ')
Reject {Assert-G4Decisions $f.runtime $plan} 'even valid JSON with changed bytes violates prepared hash'

$f=Fixture;$created=New-G4DecisionFile -RuntimeDirectory $f.runtime -AdapterInterfaceGuid $f.guid -ConfirmSyntheticSession -ConfirmOriginalClosed -ConfirmAdapterRoute -StartCase 11
$d=Read-G4Json $f.path;$plan=BoundPlan $f $d;$plan|Add-Member NoteProperty startCase 11
Check ($d.startCase -is [int] -and $d.startCase -eq 11 -and (Assert-G4Decisions $f.runtime $plan).startCase -eq 11) 'single-upload decisions bind explicit integer profile11'
$plan.startCase=3;Reject {Assert-G4Decisions $f.runtime $plan} 'single-upload decision cannot authorize legacy multicase plan'
$plan.startCase=11;$d.PSObject.Properties.Remove('startCase');WriteJson $f.path $d;Reject {Assert-G4Decisions $f.runtime $plan} 'legacy decision without profile cannot authorize single-upload plan'
$plan.startCase=3;Check ((Assert-G4Decisions $f.runtime $plan).sessionPlanId -ceq $d.sessionPlanId) 'legacy profile3 remains compatible with existing profile-less decisions'

$pdf25=Join-Path $TestDirectory 'size25.pdf';Pdf $pdf25 (25L*1048576)
$info=Assert-G4Pdf $pdf25 25 ''
Check ($info.bytes -eq 25L*1048576 -and $info.maximumMiB -eq 25 -and $info.sha256 -cmatch '\A[a-f0-9]{64}\z') 'exact25MiB PDF allowed at approved25MiB limit'
$above=Join-Path $TestDirectory 'size25plus1.pdf';Pdf $above (25L*1048576+1)
Reject {Assert-G4Pdf $above 25 ''} '25MiB plus one byte is rejected'
$minimum=Join-Path $TestDirectory 'minimum.pdf';Pdf $minimum 1048576
Check ((Assert-G4Pdf $minimum 1 '').bytes -eq 1048576) 'exact1MiB lower boundary allowed'
$small=Join-Path $TestDirectory 'belowminimum.pdf';Pdf $small 1048575
Reject {Assert-G4Pdf $small 25 ''} 'below1MiB rejected'
$wrong=Join-Path $TestDirectory 'wrongheader.pdf';Pdf $wrong 1048576 'TEXT!'
Reject {Assert-G4Pdf $wrong 25 ''} 'nonPDF header rejected'
foreach($limit in @(0,26)){Reject {Assert-G4Pdf $minimum $limit ''} ('invalid MiB maximum '+$limit+' rejected')}
Check ((Assert-G4Pdf $pdf25 25 $info.sha256).sha256 -ceq $info.sha256) 'matching prepared PDF hash accepted'
$stream=[IO.File]::Open($pdf25,[IO.FileMode]::Open,[IO.FileAccess]::Write,[IO.FileShare]::None)
try{[void]$stream.Seek(-1,[IO.SeekOrigin]::End);$stream.WriteByte(1)}finally{$stream.Dispose()}
Reject {Assert-G4Pdf $pdf25 25 $info.sha256} 'PDF byte change after Prepare rejected'

$pdf5=Join-Path $TestDirectory 'size5.pdf';Pdf $pdf5 (5L*1048576)
$f=Fixture;$null=MakeDecision $f;$d=Read-G4Json $f.path;$plan=BoundPlan $f $d;$d.maximumPdfMiB=4;WriteJson $f.path $d
$limited=Assert-G4Decisions $f.runtime $plan
Check ($limited.maximumPdfMiB -eq 4) 'validator reads per-plan4MiB limit rather than hardcoding25'
Reject {Assert-G4Pdf $pdf5 $limited.maximumPdfMiB ''} 'approved4MiB cap rejects5MiB PDF'
$d.maximumPdfMiB=25;WriteJson $f.path $d;$wide=Assert-G4Decisions $f.runtime $plan
Check ((Assert-G4Pdf $pdf5 $wide.maximumPdfMiB '').bytes -eq 5L*1048576) 'same5MiB PDF allowed when decision cap is25'
'RESULT '+$script:checks+' G4 decision/PDF checks passed; fixture files only, no OS or Citavi actions'
