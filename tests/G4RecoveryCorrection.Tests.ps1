param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $TestDirectory){throw 'Neues Testverzeichnis erforderlich.'}
[void][IO.Directory]::CreateDirectory($TestDirectory)
$script:count=0;$script:fixture=0
function Check([bool]$ok,[string]$label){if(!$ok){throw ('FAIL '+$label)};$script:count++;'PASS recovery correction '+$label}
function Json([string]$p,$v){[IO.File]::WriteAllText($p,(ConvertTo-Json -InputObject $v -Depth 12),[Text.UTF8Encoding]::new($false))}
function Hash([string]$p){(Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant()}
function ReadJson([string]$p){ConvertFrom-Json ([IO.File]::ReadAllText($p))}
function Fixture {
 $script:fixture++;$root=Join-Path $TestDirectory ('f'+$script:fixture);$cloud='m'+('1'*30);$session='a'*32;$request='b'*32;$plan='c'*32;$run='d'*32;$path='cloud:'+$cloud
 $three=Join-Path $root 'g4-cases\case-3';$four=Join-Path $root 'g4-cases\case-4';$bridge=Join-Path $root ('bridge-data\'+$session)
 foreach($dir in @($three,$four,$bridge)){[void][IO.Directory]::CreateDirectory($dir)}
 $baseline=Join-Path $bridge 'baseline.xml';$actual=Join-Path $bridge 'recovered.xml';$id='10000000-0000-0000-0000-000000000001';$marker='Citavi G4 3 synthetic'
 $xml='<CitaviExchangeData ConnectionIdentifier="'+$cloud+'"><References><Reference id="'+$id+'"><Title>Synthetic 1</Title><ModifiedOn>2026-01-01</ModifiedOn></Reference><Reference id="10000000-0000-0000-0000-000000000002"><Title>Synthetic 2</Title></Reference></References><Persons><Person id="p1"><LastName>Original</LastName></Person></Persons><Categories><Category id="c1"><Name>Chapter</Name></Category></Categories><Locations><Location id="l1"><Address>OriginalPDF</Address></Location></Locations></CitaviExchangeData>'
 [IO.File]::WriteAllText($baseline,$xml);[IO.File]::WriteAllText($actual,$xml.Replace('<ModifiedOn>2026-01-01</ModifiedOn>','<ModifiedOn>2026-01-02</ModifiedOn><CustomField2>'+ $marker+'</CustomField2>'))
 Json (Join-Path $root 'local-settings.json') @{projectName='CitaviBridgeTest-Matrix';projectType='DesktopCloud';mode='CloudTestWrites';projectPath=$path;cloudProjectId=$cloud}
 Json (Join-Path $three 'state.json') @{caseNumber=3;session=$session;requestId=$request;sessionPlanId=$plan;projectPath=$path;marker=$marker}
 Json (Join-Path $four 'state.json') @{caseNumber=4;sessionPlanId=$plan;projectPath=$path;caseRunId=$run}
 Json (Join-Path $three 'cleanup.json') @{state='cleanup-verified';originalRequestId=$request;fieldChangesRestored=1;reviewedSnapshot=$baseline;reviewedSnapshotSha256=(Hash $baseline)}
 Json (Join-Path $four 'recovery-inspection.json') @{control=@{caseRunId=$run;sessionPlanId=$plan;projectPath=$path};data=@{snapshot=$actual;snapshotSha256=(Hash $actual)}}
 Json (Join-Path $four 'web-readback-user.json') @{control=@{sessionPlanId=$plan;state='user-reported-web-value-mismatch'};data=@{project='CitaviBridgeTest-Matrix';title='Synthetic 1';field='CustomField2 / Freitext 2';actual=$marker;expected=''}}
 $journal=Join-Path $bridge ($request+'.journal.xml');[IO.File]::WriteAllText($journal,('<journal state="applied" requestId="'+$request+'" projectKey="'+$cloud+'" projectPath="'+$path+'"><change id="'+$id+'" field="CustomField2" verified="true"><before/><after>'+ $marker+'</after><actual>'+ $marker+'</actual></change></journal>'))
 return @{root=$root;three=$three;four=$four;baseline=$baseline;actual=$actual;journal=$journal;marker=$marker;output=(Join-Path $four 'recovery-correction-plan.json')}
}
function Prepare($f){& (Join-Path $PSScriptRoot '..\scripts\Prepare-G4RecoveryCorrection.ps1') -RuntimeDirectory $f.root}
$f=Fixture;$hashes=@{};foreach($p in @($f.baseline,$f.actual,$f.journal)){$hashes[$p]=Hash $p}
$result=Prepare $f;$proposal=ReadJson $f.output
Check ($result.state -ceq 'prepared-offline-not-authorized' -and !$proposal.control.projectMutationAttempted -and !$proposal.control.automaticApplyAllowed -and !$proposal.control.gatePassed -and !$proposal.control.remoteVerified) 'proposal is local only and never execution or gate approval'
Check ($proposal.control.requiresFreshSnapshot -and $proposal.control.requiresExplicitLiveStart -and $proposal.data.correction.expectedCurrent -ceq $f.marker -and $proposal.data.correction.proposedValue -ceq '') 'one guarded field correction requires fresh data and explicit live start'
Check ($proposal.data.otherMetadataEqual -and $proposal.data.mustNotReplayOriginalRequest -and $proposal.data.mustNotUndoPreparedCase4Journal) 'full metadata comparison and no replay or prepared-journal undo'
foreach($p in $hashes.Keys){Check ((Hash $p) -ceq $hashes[$p]) ('original bytes retained: '+[IO.Path]::GetFileName($p))}
$rejected=$false;try{Prepare $f|Out-Null}catch{$rejected=$true};Check $rejected 'existing proposal never overwritten'
foreach($bad in @('original-project','wrong-case-plan','cleanup-request','cleanup-state','cleanup-count','baseline-hash','recovered-hash','outside-snapshot','foreign-snapshot','wrong-marker','other-title','person','category','pdf','web-value','web-title','web-project','duplicate-title','journal-key','journal-field','journal-unverified','journal-no-actual','journal-wrong-actual','journal-duplicate-before')){
 $f=Fixture
 switch($bad){
  'original-project'{$p=Join-Path $f.root 'local-settings.json';$v=ReadJson $p;$v.projectName='ProtectedOriginal';Json $p $v}
  'wrong-case-plan'{$p=Join-Path $f.four 'state.json';$v=ReadJson $p;$v.sessionPlanId='0'*32;Json $p $v}
  'cleanup-request'{$p=Join-Path $f.three 'cleanup.json';$v=ReadJson $p;$v.originalRequestId='0'*32;Json $p $v}
  'cleanup-state'{$p=Join-Path $f.three 'cleanup.json';$v=ReadJson $p;$v.state='pending';Json $p $v}
  'cleanup-count'{$p=Join-Path $f.three 'cleanup.json';$v=ReadJson $p;$v.fieldChangesRestored=2;Json $p $v}
  'baseline-hash'{$p=Join-Path $f.three 'cleanup.json';$v=ReadJson $p;$v.reviewedSnapshotSha256='0'*64;Json $p $v}
  'recovered-hash'{$p=Join-Path $f.four 'recovery-inspection.json';$v=ReadJson $p;$v.data.snapshotSha256='0'*64;Json $p $v}
  'outside-snapshot'{$p=Join-Path $f.three 'cleanup.json';$v=ReadJson $p;$v.reviewedSnapshot=Join-Path $TestDirectory 'foreign.xml';Json $p $v}
  'foreign-snapshot'{[IO.File]::WriteAllText($f.actual,([IO.File]::ReadAllText($f.actual)).Replace('ConnectionIdentifier="m','ConnectionIdentifier="z'))}
  'wrong-marker'{[IO.File]::WriteAllText($f.actual,([IO.File]::ReadAllText($f.actual)).Replace($f.marker,'other marker'))}
  'other-title'{[IO.File]::WriteAllText($f.actual,([IO.File]::ReadAllText($f.actual)).Replace('Synthetic 2','Foreign change'))}
  'duplicate-title'{[IO.File]::WriteAllText($f.actual,([IO.File]::ReadAllText($f.actual)).Replace('Synthetic 2','Synthetic 1'))}
  'person'{[IO.File]::WriteAllText($f.actual,([IO.File]::ReadAllText($f.actual)).Replace('<LastName>Original','<LastName>Changed'))}
  'category'{[IO.File]::WriteAllText($f.actual,([IO.File]::ReadAllText($f.actual)).Replace('<Name>Chapter','<Name>Changed'))}
  'pdf'{[IO.File]::WriteAllText($f.actual,([IO.File]::ReadAllText($f.actual)).Replace('OriginalPDF','ChangedPDF'))}
  'web-value'{$p=Join-Path $f.four 'web-readback-user.json';$v=ReadJson $p;$v.data.actual='different';Json $p $v}
  'web-title'{$p=Join-Path $f.four 'web-readback-user.json';$v=ReadJson $p;$v.data.title='different';Json $p $v}
  'web-project'{$p=Join-Path $f.four 'web-readback-user.json';$v=ReadJson $p;$v.data.project='different';Json $p $v}
  'journal-key'{[IO.File]::WriteAllText($f.journal,([IO.File]::ReadAllText($f.journal)).Replace('projectKey="m','projectKey="z'))}
  'journal-field'{[IO.File]::WriteAllText($f.journal,([IO.File]::ReadAllText($f.journal)).Replace('CustomField2','Title'))}
  'journal-unverified'{[IO.File]::WriteAllText($f.journal,([IO.File]::ReadAllText($f.journal)).Replace('verified="true"','verified="false"'))}
  'journal-no-actual'{[IO.File]::WriteAllText($f.journal,([IO.File]::ReadAllText($f.journal)).Replace('<actual>'+ $f.marker+'</actual>',''))}
  'journal-wrong-actual'{[IO.File]::WriteAllText($f.journal,([IO.File]::ReadAllText($f.journal)).Replace('<actual>'+ $f.marker,'<actual>wrong'))}
  'journal-duplicate-before'{[IO.File]::WriteAllText($f.journal,([IO.File]::ReadAllText($f.journal)).Replace('<before/>','<before/><before/>'))}
 }
 if($bad -in @('foreign-snapshot','wrong-marker','other-title','duplicate-title','person','category','pdf')){$p=Join-Path $f.four 'recovery-inspection.json';$v=ReadJson $p;$v.data.snapshotSha256=Hash $f.actual;Json $p $v}
 $rejected=$false;try{Prepare $f|Out-Null}catch{$rejected=$true};Check ($rejected -and !(Test-Path -LiteralPath $f.output)) ($bad+' produces no correction proposal')
}
$f=Fixture
foreach($p in @($f.baseline,$f.actual)){$d=New-Object Xml.XmlDocument;$d.Load($p);$settings=New-Object Xml.XmlWriterSettings;$settings.Indent=$true;$settings.NewLineChars="`r`n";$writer=[Xml.XmlWriter]::Create($p,$settings);try{$d.Save($writer)}finally{$writer.Dispose()}}
$p=Join-Path $f.three 'cleanup.json';$v=ReadJson $p;$v.reviewedSnapshotSha256=Hash $f.baseline;Json $p $v
$p=Join-Path $f.four 'recovery-inspection.json';$v=ReadJson $p;$v.data.snapshotSha256=Hash $f.actual;Json $p $v
$result=Prepare $f;Check ($result.otherMetadataEqual) 'pretty CRLF snapshots preserve layout while removing only the known field indentation'
$source=[IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\scripts\Prepare-G4RecoveryCorrection.ps1'))
Check ($source -notmatch 'Invoke-G4Read|Start-G4Backend|Invoke-G4Kill|Invoke-G4Network|Start-Process|Invoke-WebRequest') 'preparation has no live bridge process or network entrypoint'
'RESULT '+$script:count+' recovery correction checks passed; local XML/JSON fixtures only'
