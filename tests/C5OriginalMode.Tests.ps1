[CmdletBinding()]
param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
if($PSVersionTable.PSEdition -ne 'Desktop'){throw 'Windows PowerShell 5.1 erforderlich.'}
$TestDirectory=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($TestDirectory)
if(Test-Path -LiteralPath $TestDirectory){throw 'Neues Testverzeichnis erforderlich.'}
[void][IO.Directory]::CreateDirectory($TestDirectory)
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$initializer=Join-Path $repo 'scripts\Initialize-CloudBridge.ps1'
$archiveHelper=Join-Path $repo 'scripts\Pruefe-Planarchiv.ps1'
$bin=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Citavi 7\bin'
$cloudId='h'+('4'*30)
$otherCloudId='h'+('5'*30)
$origAnchorId='x'+('9'*30)
$script:n=0;$script:authIndex=0;$script:rtIndex=0;$script:probeIndex=0
function Check([bool]$value,[string]$label){if(!$value){throw ('FAIL '+$label)};$script:n++;'PASS C5 original mode '+$label}
function RejectNoDir([string]$dir,[scriptblock]$action,[string]$label){
 $failed=$false;try{& $action|Out-Null}catch{$failed=$true}
 Check ($failed -and !(Test-Path -LiteralPath $dir)) ($label+' (0 files created)')
}
function Sha256File([string]$path){return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()}
function ExpectedStatement([string]$projectName,[string]$cid){
 return 'Ich gebe das Schreiben im Originalmodus fuer das Cloud-Projekt "'+$projectName+'" ('+$cid+') ausdruecklich frei.'
}
$authDir=Join-Path $TestDirectory 'a';[void][IO.Directory]::CreateDirectory($authDir)
function WriteAuth([string]$ProjectName='Synthetic Original',[string]$Cid=$cloudId,[scriptblock]$edit=$null,[string]$fileName='FREIGABE-ORIGINAL.json',[string]$rawJson=$null,[bool]$IncludeOrigAnchor=$true,[scriptblock]$EditOrigAnchor=$null,[string]$SubFolder='Nachweise'){
 $script:authIndex++
 $ws=Join-Path $authDir ('w'+$script:authIndex)
 $nachweise=Join-Path $ws $SubFolder
 [void][IO.Directory]::CreateDirectory($nachweise)
 $evFiles=@{}
 foreach($g in @('G1','G2','G3','G4','G5')){
  $p=Join-Path $nachweise ($g+'-Beleg.txt')
  [IO.File]::WriteAllText($p,('Synthetic evidence for '+$g+' case '+$script:authIndex),[Text.UTF8Encoding]::new($false))
  $evFiles[$g]=[ordered]@{path=($SubFolder+'\'+$g+'-Beleg.txt');sha256=(Sha256File $p)}
 }
 if($IncludeOrigAnchor){
  $anchorDoc=New-Object Xml.XmlDocument;$anchorDoc.LoadXml('<cloudIdentityInspection/>');$ae=$anchorDoc.DocumentElement
  foreach($pair in @(@('type','DesktopCloud'),@('cloudId',$Cid),@('name',$ProjectName),@('readOnlyInspection','true'),@('projectMutationAttempted','false'))){$ae.SetAttribute($pair[0],$pair[1])}
  if($EditOrigAnchor){& $EditOrigAnchor $anchorDoc}
  [IO.File]::WriteAllText((Join-Path $nachweise 'Original-Identitaet.xml'),$anchorDoc.OuterXml,[Text.UTF8Encoding]::new($false))
 }
 $pastDate=[DateTime]::UtcNow.AddDays(-1).ToString('yyyy-MM-dd')
 $obj=[ordered]@{
  schemaVersion=1
  status='authorized'
  originalWritesAuthorized=$true
  originalConfigurationAllowed=$true
  targetProject=[ordered]@{
   cloudId=$Cid
   projectName=$ProjectName
   projectType='DesktopCloud'
  }
  gates=[ordered]@{
   G1=[ordered]@{status='passed';date=$pastDate;evidence=$evFiles['G1']}
   G2=[ordered]@{status='passed';date=$pastDate;evidence=$evFiles['G2']}
   G3=[ordered]@{status='passed';date=$pastDate;evidence=$evFiles['G3']}
   G4=[ordered]@{status='closed-with-documented-exceptions-accepted';date=$pastDate;riskAcceptanceConfirmed=$true;evidence=$evFiles['G4']}
   G5=[ordered]@{status='passed';date=$pastDate;evidence=$evFiles['G5']}
  }
  authorization=[ordered]@{
   confirmedAt=[DateTimeOffset]::UtcNow.AddMinutes(-5).ToString('o')
   statement=(ExpectedStatement $ProjectName $Cid)
  }
 }
 if($edit){& $edit $obj $ws}
 $path=Join-Path $nachweise $fileName
 $json=if($rawJson.Length -gt 0){$rawJson}else{($obj|ConvertTo-Json -Depth 10)}
 [IO.File]::WriteAllText($path,$json,[Text.UTF8Encoding]::new($false))
 return $path
}
function WriteProbeEvidences([string]$ProjectName='CitaviBridgeTest-OriginalProbe',[string]$Cid=$cloudId,[string]$OrigId=$origAnchorId,[string]$OrigName='Real Original Library',[scriptblock]$editMatrix=$null,[scriptblock]$editOrig=$null){
 $script:probeIndex++
 $pDir=Join-Path $authDir ('p'+$script:probeIndex)
 [void][IO.Directory]::CreateDirectory($pDir)
 $mDoc=New-Object Xml.XmlDocument;$mDoc.LoadXml('<c5Identity/>');$m=$mDoc.DocumentElement
 foreach($pair in @(@('name',$ProjectName),@('type','DesktopCloud'),@('cloudId',$Cid),@('projectPath',('cloud:'+$Cid)),@('permission','Write'),@('readOnlyInspection','true'),@('projectMutationAttempted','false'),@('dirty','false'),@('unsavedChangesCount','0'),@('saveFaulted','false'),@('initialized','true'),@('fixtureReady','true'),@('observedUtc',[DateTime]::UtcNow.AddMinutes(-2).ToString('o')))){$m.SetAttribute($pair[0],$pair[1])}
 if($editMatrix){& $editMatrix $mDoc}
 $mPath=Join-Path $pDir 'C5-Identitaet.xml'
 [IO.File]::WriteAllText($mPath,$mDoc.OuterXml,[Text.UTF8Encoding]::new($false))
 $oDoc=New-Object Xml.XmlDocument;$oDoc.LoadXml('<cloudIdentityInspection/>');$o=$oDoc.DocumentElement
 foreach($pair in @(@('type','DesktopCloud'),@('cloudId',$OrigId),@('readOnlyInspection','true'),@('projectMutationAttempted','false'))){$o.SetAttribute($pair[0],$pair[1])}
 if($OrigName){$o.SetAttribute('name',$OrigName)}
 if($editOrig){& $editOrig $oDoc}
 $oPath=Join-Path $pDir 'Original-Identitaet.xml'
 [IO.File]::WriteAllText($oPath,$oDoc.OuterXml,[Text.UTF8Encoding]::new($false))
 return @{Matrix=$mPath;Original=$oPath;Dir=$pDir}
}
function NextRt {
 $script:rtIndex++
 return (Join-Path $TestDirectory ('r'+$script:rtIndex))
}

# 1. A missing authorization and a draft must both be refused without creating a runtime.
$d=NextRt
$missingDraft=Join-Path $TestDirectory 'missing\Nachweise\FREIGABE-ORIGINAL.json'
RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Original' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Original' -AuthorizationFile $missingDraft} 'missing authorization rejected'
$draft=Join-Path (Split-Path (Split-Path $repo -Parent) -Parent) 'Nachweise\FREIGABE-ORIGINAL.json'
if(!(Test-Path -LiteralPath $draft -PathType Leaf)){
 # Standalone checkouts have no external workspace draft. Use an explicitly unauthorized test file.
 $draft=WriteAuth -ProjectName 'Original' -rawJson '{"schemaVersion":1,"status":"draft-not-authorized","originalWritesAuthorized":false,"originalConfigurationAllowed":false}'
}
Check (Test-Path -LiteralPath $draft -PathType Leaf) 'draft rejection uses an existing file'
$d=NextRt
RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Original' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Original' -AuthorizationFile $draft} 'draft FREIGABE-ORIGINAL.json rejected'

# 2. Incomplete/invalid authorizations and parameter violations MUST be rejected (0 files created)
$futureDate=[DateTime]::UtcNow.AddDays(2).ToString('yyyy-MM-dd')
$yesterdayDate=[DateTime]::UtcNow.AddDays(-1).ToString('yyyy-MM-dd')
$badCases=@(
 @{label='schemaVersion=2';edit={param($a,$ws)$a.schemaVersion=2}},
 @{label='status draft';edit={param($a,$ws)$a.status='draft-not-authorized'}},
 @{label='originalWritesAuthorized false';edit={param($a,$ws)$a.originalWritesAuthorized=$false}},
 @{label='originalWritesAuthorized string';edit={param($a,$ws)$a.originalWritesAuthorized='true'}},
 @{label='originalConfigurationAllowed false';edit={param($a,$ws)$a.originalConfigurationAllowed=$false}},
 @{label='missing targetProject';edit={param($a,$ws)$a.Remove('targetProject')}},
 @{label='wrong targetProject.cloudId';edit={param($a,$ws)$a.targetProject.cloudId=$otherCloudId}},
 @{label='wrong targetProject.projectName';edit={param($a,$ws)$a.targetProject.projectName='Other Project'}},
 @{label='wrong targetProject.projectType';edit={param($a,$ws)$a.targetProject.projectType='DesktopSQLite'}},
 @{label='G1 open';edit={param($a,$ws)$a.gates.G1.status='open'}},
 @{label='G2 open';edit={param($a,$ws)$a.gates.G2.status='open'}},
 @{label='G3 open';edit={param($a,$ws)$a.gates.G3.status='open'}},
 @{label='G4 not-passed';edit={param($a,$ws)$a.gates.G4.status='closed-with-documented-exceptions-not-passed'}},
 @{label='G4 accepted without riskAcceptanceConfirmed';edit={param($a,$ws)$a.gates.G4.riskAcceptanceConfirmed=$false}},
 @{label='G4 accepted with bad sha256';edit={param($a,$ws)$a.gates.G4.evidence.sha256='bad-hash'}},
 @{label='G5 open';edit={param($a,$ws)$a.gates.G5.status='open'}},
 @{label='G1 missing date';edit={param($a,$ws)$a.gates.G1.date=$null}},
 @{label='G2 date trailing space';edit={param($a,$ws)$a.gates.G2.date=($yesterdayDate+' ')}},
 @{label='G4 non-ISO date';edit={param($a,$ws)$a.gates.G4.date='17.11.2026'}},
 @{label='G5 invalid calendar date';edit={param($a,$ws)$a.gates.G5.date='2026-02-30'}},
 @{label='P1-2 future gate date';edit={param($a,$ws)$a.gates.G5.date=$futureDate}},
 @{label='P1-2 gate date after confirmedAt';edit={param($a,$ws)$a.authorization.confirmedAt=[DateTimeOffset]::UtcNow.AddDays(-3).ToString('o');$a.gates.G5.date=$yesterdayDate}},
 @{label='P1-2 G1 missing evidence';edit={param($a,$ws)$a.gates.G1.Remove('evidence')}},
 @{label='P1-2 G2 missing evidence file';edit={param($a,$ws)$a.gates.G2.evidence.path='Nachweise\does-not-exist.txt'}},
 @{label='P1-2 G3 evidence sha256 mismatch';edit={param($a,$ws)$a.gates.G3.evidence.sha256=('0'*64)}},
 @{label='P1-2 G4 evidence path traversal';edit={param($a,$ws)$a.gates.G4.evidence.path='..\escape.txt'}},
 @{label='P1-2 G5 rooted evidence path';edit={param($a,$ws)$a.gates.G5.evidence.path='C:\Windows\win.ini'}},
 @{label='P1-2 G1 ADS evidence path';edit={param($a,$ws)$a.gates.G1.evidence.path='Nachweise\G1-Beleg.txt:stream'}},
 @{label='empty authorization statement';edit={param($a,$ws)$a.authorization.statement='   '}},
 @{label='P1-2 arbitrary authorization statement';edit={param($a,$ws)$a.authorization.statement='Synthetic test authorization in temp only; not real Original approval.'}},
 @{label='P1-2 negated authorization statement';edit={param($a,$ws)$a.authorization.statement='Ich gebe das Schreiben im Originalmodus fuer das Cloud-Projekt "Synthetic Original" ('+$cloudId+') ausdruecklich NICHT frei.'}},
 @{label='future confirmedAt';edit={param($a,$ws)$a.authorization.confirmedAt=[DateTimeOffset]::UtcNow.AddHours(1).ToString('o')}},
 @{label='non-UTC confirmedAt offset';edit={param($a,$ws)$a.authorization.confirmedAt='2026-11-22T12:00:00+02:00'}},
 @{label='offsetless confirmedAt';edit={param($a,$ws)$a.authorization.confirmedAt='2026-11-22T12:00:00'}}
)
foreach($case in $badCases){
 $authPath=WriteAuth -ProjectName 'Synthetic Original' -Cid $cloudId -edit $case.edit
 $d=NextRt
 RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original' -AuthorizationFile $authPath} ('invalid auth rejected: '+$case.label)
}

# P1-2: targetProject with CitaviBridgeTest- prefix rejected in AuthorizationFile flow
$testPrefixAuth=WriteAuth -ProjectName 'CitaviBridgeTest-ForbiddenInAuth' -Cid $cloudId
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-ForbiddenInAuth' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'CitaviBridgeTest-ForbiddenInAuth' -AuthorizationFile $testPrefixAuth} 'P1-2 AuthorizationFile rejects CitaviBridgeTest- projectName'

# P1-2: Wrong filename rejected (must be exact FREIGABE-ORIGINAL.json)
$wrongNameAuth=WriteAuth -ProjectName 'Synthetic Original' -Cid $cloudId -fileName 'other-auth.json'
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original' -AuthorizationFile $wrongNameAuth} 'P1-2 wrong filename rejected'
$wrongCaseAuth=WriteAuth -ProjectName 'Synthetic Original' -Cid $cloudId -fileName 'freigabe-original.json'
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original' -AuthorizationFile $wrongCaseAuth} 'P1-2 lowercase filename freigabe-original.json rejected'

# P1-2: Duplicate JSON members rejected (top-level exact, case-colliding, nested)
$validAuthFile=WriteAuth -ProjectName 'Synthetic Original' -Cid $cloudId
$validAuthText=[IO.File]::ReadAllText($validAuthFile)
$dupExact=$validAuthText.Replace('"status":  "authorized"','"status": "draft-not-authorized", "status": "authorized"')
if($dupExact -ceq $validAuthText){$dupExact=$validAuthText.Replace('"status":"authorized"','"status":"draft-not-authorized","status":"authorized"')}
$dupAuth1=WriteAuth -ProjectName 'Synthetic Original' -Cid $cloudId -rawJson $dupExact
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original' -AuthorizationFile $dupAuth1} 'P1-2 duplicate top-level JSON key rejected'
$dupCase=$validAuthText.Replace('"status":  "authorized"','"Status": "draft-not-authorized", "status": "authorized"')
if($dupCase -ceq $validAuthText){$dupCase=$validAuthText.Replace('"status":"authorized"','"Status":"draft-not-authorized","status":"authorized"')}
$dupAuth2=WriteAuth -ProjectName 'Synthetic Original' -Cid $cloudId -rawJson $dupCase
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original' -AuthorizationFile $dupAuth2} 'P1-2 case-colliding duplicate JSON key rejected'
$dupNested=$validAuthText.Replace('"projectType":  "DesktopCloud"','"projectType": "DesktopSQLite", "projectType": "DesktopCloud"')
if($dupNested -ceq $validAuthText){$dupNested=$validAuthText.Replace('"projectType":"DesktopCloud"','"projectType":"DesktopSQLite","projectType":"DesktopCloud"')}
$dupAuth3=WriteAuth -ProjectName 'Synthetic Original' -Cid $cloudId -rawJson $dupNested
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original' -AuthorizationFile $dupAuth3} 'P1-2 duplicate nested JSON key rejected'

# P3-1: Bounded stream reads (ReadBoundedFileBytes) reject >1 MiB, empty, and 1-byte FREIGABE-ORIGINAL.json without Get-Item+ReadAllBytes TOCTOU
$bigAuth=WriteAuth -ProjectName 'Synthetic Original' -Cid $cloudId -rawJson ('{"pad":"'+('x'*1048600)+'"}')
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original' -AuthorizationFile $bigAuth} 'P3-1 >1 MiB FREIGABE-ORIGINAL.json rejected'
$tinyAuth=WriteAuth -ProjectName 'Synthetic Original' -Cid $cloudId -rawJson '{'
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original' -AuthorizationFile $tinyAuth} 'P3-1 1-byte FREIGABE-ORIGINAL.json rejected'
$emptyAuth=WriteAuth -ProjectName 'Synthetic Original' -Cid $cloudId
[IO.File]::WriteAllBytes($emptyAuth,[byte[]]::new(0))
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original' -AuthorizationFile $emptyAuth} 'P3-1 empty FREIGABE-ORIGINAL.json rejected'
$initSrc=[IO.File]::ReadAllText($initializer)
Check ($initSrc.Contains('function ReadBoundedFileBytes') -and !$initSrc.Contains('ReadAllBytes') -and !$initSrc.Contains('Get-Item')) 'P3-1 Initialize-CloudBridge uses single-stream ReadBoundedFileBytes without Get-Item or ReadAllBytes'

# P3-3: Ordinal comparison rejects NFC vs NFD (U+00DC vs U+0055 U+0308)
$nfcName='Synthetic ' + [char]0x00DC + 'bung'
$nfdName='Synthetic U' + [char]0x0308 + 'bung'
$nfcAuth=WriteAuth -ProjectName $nfcName -Cid $cloudId
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName $nfcName -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName $nfdName -AuthorizationFile $nfcAuth} 'P3-3 NFC vs NFD rejected in ConfirmOriginalProjectName'
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName $nfdName -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName $nfdName -AuthorizationFile $nfcAuth} 'P3-3 NFC vs NFD rejected in targetProject.projectName'
$nfcRoot=Split-Path (Split-Path $nfcAuth -Parent) -Parent
$nfcDir=NextRt
$nfcRes=& $initializer -CloudProjectId $cloudId -ProjectName $nfcName -RuntimeDirectory $nfcDir -EnableCloudOriginalWrites -ConfirmOriginalProjectName $nfcName -AuthorizationFile $nfcAuth -EvidenceRoot $nfcRoot
Check ($nfcRes.Mode -ceq 'CloudOriginalWrites') 'P3-3 exact ordinal NFC projectName succeeds'

# Parameter mismatch & exclusivity checks
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Wrong Name' -AuthorizationFile $validAuthFile} 'mismatched ConfirmOriginalProjectName rejected'
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'synthetic original' -AuthorizationFile $validAuthFile} 'case-mismatched ConfirmOriginalProjectName rejected'
$probeEv=WriteProbeEvidences
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-OriginalProbe' -RuntimeDirectory $d -EnableCloudOriginalWrites -EnableCloudTestWrites -ConfirmCloudTestProject -ConfirmOriginalProjectName 'CitaviBridgeTest-OriginalProbe' -ConfirmOriginalModeMatrixProbe -MatrixIdentityEvidencePath $probeEv.Matrix -OriginalIdentityEvidencePath $probeEv.Original} 'mixing Original and Test writes rejected'
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-OriginalProbe' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmCloudTestProject -ConfirmOriginalProjectName 'CitaviBridgeTest-OriginalProbe' -ConfirmOriginalModeMatrixProbe -MatrixIdentityEvidencePath $probeEv.Matrix -OriginalIdentityEvidencePath $probeEv.Original} 'mixing Original with ConfirmCloudTestProject rejected'
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-OriginalProbe' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'CitaviBridgeTest-OriginalProbe' -ConfirmOriginalModeMatrixProbe -AuthorizationFile $validAuthFile -MatrixIdentityEvidencePath $probeEv.Matrix -OriginalIdentityEvidencePath $probeEv.Original} 'mixing MatrixProbe with AuthorizationFile rejected'
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-OriginalProbe' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'CitaviBridgeTest-OriginalProbe' -ConfirmOriginalModeMatrixProbe -EvidenceRoot $TestDirectory -MatrixIdentityEvidencePath $probeEv.Matrix -OriginalIdentityEvidencePath $probeEv.Original} 'mixing MatrixProbe with EvidenceRoot rejected'
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original' -AuthorizationFile $validAuthFile -MatrixIdentityEvidencePath $probeEv.Matrix -OriginalIdentityEvidencePath $probeEv.Original} 'P1-1 probe evidence parameters rejected without ConfirmOriginalModeMatrixProbe'
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original' -RuntimeDirectory $d -MatrixIdentityEvidencePath $probeEv.Matrix} 'P1-1 MatrixIdentityEvidencePath rejected without EnableCloudOriginalWrites'
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original' -RuntimeDirectory $d -OriginalIdentityEvidencePath $probeEv.Original} 'P1-1 OriginalIdentityEvidencePath rejected without EnableCloudOriginalWrites'
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original' -RuntimeDirectory $d -EvidenceRoot $TestDirectory} 'EvidenceRoot rejected without EnableCloudOriginalWrites'
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original'} 'Original without AuthorizationFile or MatrixProbe rejected'
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original' -AuthorizationFile '\\server\share\FREIGABE-ORIGINAL.json'} 'UNC AuthorizationFile rejected'
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original' -AuthorizationFile ($validAuthFile+':stream')} 'ADS AuthorizationFile rejected'
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original' -RuntimeDirectory $d -ConfirmOriginalProjectName 'Synthetic Original'} 'ConfirmOriginalProjectName without EnableCloudOriginalWrites rejected'
foreach($badLimit in @(
 @{param='MaxFieldChanges';val=0},@{param='MaxFieldChanges';val=101},
 @{param='MaxCategoryActions';val=0},@{param='MaxCategoryActions';val=101},
 @{param='MaxAffectedReferences';val=0},@{param='MaxAffectedReferences';val=101}
)){
 $d=NextRt
 $p=@{CloudProjectId=$cloudId;ProjectName='Synthetic Original';RuntimeDirectory=$d;EnableCloudOriginalWrites=$true;ConfirmOriginalProjectName='Synthetic Original';AuthorizationFile=$validAuthFile}
 $p[$badLimit.param]=$badLimit.val
 RejectNoDir $d {& $initializer @p} ('limit out of range rejected: '+$badLimit.param+'='+$badLimit.val)
}

# 3. Valid synthetic FREIGABE-ORIGINAL.json (in Temp, with explicit -EvidenceRoot) creates CloudOriginalWrites runtime
$origAuth=WriteAuth -ProjectName 'Synthetic Original Project' -Cid $cloudId
$evRootCanonical=Split-Path (Split-Path $origAuth -Parent) -Parent
$origDir=Join-Path $TestDirectory 'o1'
$orig=& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original Project' -RuntimeDirectory $origDir -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original Project' -AuthorizationFile $origAuth -EvidenceRoot $evRootCanonical -MaxFieldChanges 15 -MaxCategoryActions 30 -MaxAffectedReferences 40
$origSettings=ConvertFrom-Json ([IO.File]::ReadAllText($orig.Settings))
Check ($origSettings.mode -ceq 'CloudOriginalWrites' -and $origSettings.cloudOriginalWritesEnabled -eq $true -and $origSettings.cloudWritesEnabled -eq $false -and $origSettings.originalModeMatrixProbe -eq $false -and $origSettings.planMaxFieldChanges -eq 15 -and $origSettings.planMaxCategoryActions -eq 30 -and $origSettings.planMaxAffectedReferences -eq 40) 'valid synthetic auth creates CloudOriginalWrites settings with custom limits'
$origMacro=[IO.File]::ReadAllText($orig.Macro)
Check ($origMacro -match 'CloudOriginalWritesEnabled\s*=\s*true' -and $origMacro -match 'CloudWritesEnabled\s*=\s*false' -and $origMacro -match 'PlanMaxFieldChanges\s*=\s*15' -and $origMacro -match 'PlanMaxCategoryActions\s*=\s*30' -and $origMacro -match 'PlanMaxAffectedReferences\s*=\s*40') 'generated Original macro embeds exact constants and limits'
Check ($origMacro.Contains(('original?"Cloud '+[char]0xB7+' Lesen und '+[char]0xE4+'ndern"')) -and $origMacro.Contains('wie lange die KI das Projekt') -and $origMacro.Contains('Bis zum Speichern') -and $origMacro.Contains('Ganze Sitzung') -and $origMacro.Contains('CloudOriginalWritesEnabled||LocalWrites,BridgeVersion') -and $origMacro.Contains('class CitaviRelations')) 'generated Original macro shows its write mode and scoped consent choices and embeds CitaviRelations'
Check ((Test-Path -LiteralPath (Join-Path $origDir 'C5-Plan.ps1') -PathType Leaf) -and (Test-Path -LiteralPath (Join-Path $origDir 'Pruefe-Planarchiv.ps1') -PathType Leaf) -and !(Test-Path -LiteralPath (Join-Path $origDir 'Matrix-befuellen.ps1')) -and !(Test-Path -LiteralPath (Join-Path $origDir 'Importtest.ps1')) -and !(Test-Path -LiteralPath (Join-Path $origDir 'Server-Test-vorbereiten.ps1'))) 'Original runtime deploys C5-Plan and Pruefe-Planarchiv without test-matrix helpers'

$g4PassedAuth=WriteAuth -ProjectName 'Synthetic Original Passed' -Cid $cloudId -edit {param($a,$ws)$a.gates.G4.status='passed';$a.gates.G4.Remove('riskAcceptanceConfirmed')}
$g4PassedRoot=Split-Path (Split-Path $g4PassedAuth -Parent) -Parent
$origDir2=Join-Path $TestDirectory 'o2'
$orig2=& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original Passed' -RuntimeDirectory $origDir2 -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original Passed' -AuthorizationFile $g4PassedAuth -EvidenceRoot $g4PassedRoot
$orig2Settings=ConvertFrom-Json ([IO.File]::ReadAllText($orig2.Settings))
Check ($orig2Settings.mode -ceq 'CloudOriginalWrites' -and $orig2Settings.planMaxFieldChanges -eq 50 -and $orig2Settings.planMaxCategoryActions -eq 25 -and $orig2Settings.planMaxAffectedReferences -eq 20) 'valid synthetic auth with G4=passed uses default limits 50/25/20'

# P1-2 (rc4/rc5): Omitting -EvidenceRoot rejects a copied FREIGABE-ORIGINAL.json outside the canonical workspace root with NO fallback
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original Project' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original Project' -AuthorizationFile $origAuth} 'RC4 P1-2 copied FREIGABE-ORIGINAL.json in temp without -EvidenceRoot rejected against canonical workspace'
Check (!([IO.File]::ReadAllText($initializer).Contains('$evRootCandidate'))) 'RC5 Initialize-CloudBridge has no fallback deriving EvidenceRoot from an arbitrary AuthorizationFile'

# P1-2 (rc3): Canonical path binding <EvidenceRoot>\Nachweise\FREIGABE-ORIGINAL.json + Nachweise\Original-Identitaet.xml
$origDir3=NextRt
$orig3=& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original Project' -RuntimeDirectory $origDir3 -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original Project' -AuthorizationFile $origAuth -EvidenceRoot $evRootCanonical
Check ($orig3.Mode -ceq 'CloudOriginalWrites') 'P1-2 explicit -EvidenceRoot matching canonical <root>\Nachweise\FREIGABE-ORIGINAL.json succeeds'

$altAuthFolder=Join-Path $authDir 'alt-auth-loc';[void][IO.Directory]::CreateDirectory($altAuthFolder)
$altAuthPath=Join-Path $altAuthFolder 'FREIGABE-ORIGINAL.json'
[IO.File]::Copy($origAuth,$altAuthPath)
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original Project' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original Project' -AuthorizationFile $altAuthPath -EvidenceRoot $evRootCanonical} 'P1-2 FREIGABE-ORIGINAL.json outside Nachweise rejected even with -EvidenceRoot'
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original Project' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original Project' -AuthorizationFile $altAuthPath} 'P1-2 FREIGABE-ORIGINAL.json outside Nachweise rejected without -EvidenceRoot'

$lowerNachweiseAuth=WriteAuth -ProjectName 'Synthetic Original Project' -Cid $cloudId -SubFolder 'nachweise'
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original Project' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original Project' -AuthorizationFile $lowerNachweiseAuth} 'P1-2 lowercase nachweise folder rejected'

$otherEvRoot=Split-Path (Split-Path $g4PassedAuth -Parent) -Parent
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original Project' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original Project' -AuthorizationFile $origAuth -EvidenceRoot $otherEvRoot} 'P1-2 mismatched -EvidenceRoot vs AuthorizationFile rejected'

$noAnchorAuth=WriteAuth -ProjectName 'Synthetic Original Project' -Cid $cloudId -IncludeOrigAnchor $false
$noAnchorRoot=Split-Path (Split-Path $noAnchorAuth -Parent) -Parent
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original Project' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original Project' -AuthorizationFile $noAnchorAuth} 'P1-2 missing Nachweise\Original-Identitaet.xml rejected without -EvidenceRoot'
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original Project' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original Project' -AuthorizationFile $noAnchorAuth -EvidenceRoot $noAnchorRoot} 'P1-2 missing Nachweise\Original-Identitaet.xml rejected with -EvidenceRoot'

foreach($badAnchor in @(
 @{label='wrong cloudId';edit={param($x)$x.DocumentElement.SetAttribute('cloudId',$otherCloudId)}},
 @{label='wrong name';edit={param($x)$x.DocumentElement.SetAttribute('name','Other Original')}},
 @{label='empty name';edit={param($x)$x.DocumentElement.SetAttribute('name','')}},
 @{label='missing name';edit={param($x)$x.DocumentElement.RemoveAttribute('name')}},
 @{label='mutationAttempted true';edit={param($x)$x.DocumentElement.SetAttribute('projectMutationAttempted','true')}},
 @{label='wrong type';edit={param($x)$x.DocumentElement.SetAttribute('type','DesktopSQLite')}}
)){
 $badAnchorAuth=WriteAuth -ProjectName 'Synthetic Original Project' -Cid $cloudId -EditOrigAnchor $badAnchor.edit
 $d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original Project' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original Project' -AuthorizationFile $badAnchorAuth} ('P1-2 invalid Nachweise\Original-Identitaet.xml rejected: '+$badAnchor.label)
}
$bigAnchorAuth=WriteAuth -ProjectName 'Synthetic Original Project' -Cid $cloudId
[IO.File]::WriteAllText((Join-Path (Split-Path $bigAnchorAuth -Parent) 'Original-Identitaet.xml'),('<cloudIdentityInspection pad="'+('a'*70000)+'"/>'),[Text.UTF8Encoding]::new($false))
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original Project' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original Project' -AuthorizationFile $bigAnchorAuth} 'P3-1 >64 KiB Nachweise\Original-Identitaet.xml rejected'

# 4. P1-1 -ConfirmOriginalModeMatrixProbe requires MatrixIdentityEvidencePath + OriginalIdentityEvidencePath
$probeDir=Join-Path $TestDirectory 'op'
$probe=& $initializer -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-OriginalProbe' -RuntimeDirectory $probeDir -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'CitaviBridgeTest-OriginalProbe' -ConfirmOriginalModeMatrixProbe -MatrixIdentityEvidencePath $probeEv.Matrix -OriginalIdentityEvidencePath $probeEv.Original
$probeSettings=ConvertFrom-Json ([IO.File]::ReadAllText($probe.Settings))
Check ($probeSettings.mode -ceq 'CloudOriginalWrites' -and $probeSettings.cloudOriginalWritesEnabled -eq $true -and $probeSettings.originalModeMatrixProbe -eq $true -and $probeSettings.cloudWritesEnabled -eq $false -and !(Test-Path -LiteralPath (Join-Path $probeDir 'Matrix-befuellen.ps1'))) 'P1-1 ConfirmOriginalModeMatrixProbe with valid identities creates CloudOriginalWrites probe without Matrix-befuellen'

$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-OriginalProbe' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'CitaviBridgeTest-OriginalProbe' -ConfirmOriginalModeMatrixProbe} 'P1-1 MatrixProbe without identity evidence rejected'
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-OriginalProbe' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'CitaviBridgeTest-OriginalProbe' -ConfirmOriginalModeMatrixProbe -MatrixIdentityEvidencePath $probeEv.Matrix} 'P1-1 MatrixProbe without OriginalIdentityEvidencePath rejected'
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-OriginalProbe' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'CitaviBridgeTest-OriginalProbe' -ConfirmOriginalModeMatrixProbe -OriginalIdentityEvidencePath $probeEv.Original} 'P1-1 MatrixProbe without MatrixIdentityEvidencePath rejected'
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original' -ConfirmOriginalModeMatrixProbe -MatrixIdentityEvidencePath $probeEv.Matrix -OriginalIdentityEvidencePath $probeEv.Original} 'ConfirmOriginalModeMatrixProbe rejects non-test project name'
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'citavibridgetest-lower' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'citavibridgetest-lower' -ConfirmOriginalModeMatrixProbe -MatrixIdentityEvidencePath $probeEv.Matrix -OriginalIdentityEvidencePath $probeEv.Original} 'ConfirmOriginalModeMatrixProbe requires exact case-sensitive CitaviBridgeTest- prefix'

# P1-1: Second prefix-compliant test identity with different cloudId rejected
$evWrongId=WriteProbeEvidences -ProjectName 'CitaviBridgeTest-OriginalProbe' -Cid $otherCloudId
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-OriginalProbe' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'CitaviBridgeTest-OriginalProbe' -ConfirmOriginalModeMatrixProbe -MatrixIdentityEvidencePath $evWrongId.Matrix -OriginalIdentityEvidencePath $evWrongId.Original} 'P1-1 second prefix-compliant test identity with mismatched cloudId rejected'

# P1-1: Expired and future observedUtc rejected
$evExpired=WriteProbeEvidences -editMatrix {param($x)$x.DocumentElement.SetAttribute('observedUtc',[DateTime]::UtcNow.AddHours(-25).ToString('o'))}
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-OriginalProbe' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'CitaviBridgeTest-OriginalProbe' -ConfirmOriginalModeMatrixProbe -MatrixIdentityEvidencePath $evExpired.Matrix -OriginalIdentityEvidencePath $evExpired.Original} 'P1-1 expired (>24h) observedUtc rejected'
$evFuture=WriteProbeEvidences -editMatrix {param($x)$x.DocumentElement.SetAttribute('observedUtc',[DateTime]::UtcNow.AddHours(1).ToString('o'))}
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-OriginalProbe' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'CitaviBridgeTest-OriginalProbe' -ConfirmOriginalModeMatrixProbe -MatrixIdentityEvidencePath $evFuture.Matrix -OriginalIdentityEvidencePath $evFuture.Original} 'P1-1 future observedUtc rejected'

# P1-1: Dirty / unready c5Identity rejected
$evDirty=WriteProbeEvidences -editMatrix {param($x)$x.DocumentElement.SetAttribute('dirty','true')}
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-OriginalProbe' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'CitaviBridgeTest-OriginalProbe' -ConfirmOriginalModeMatrixProbe -MatrixIdentityEvidencePath $evDirty.Matrix -OriginalIdentityEvidencePath $evDirty.Original} 'P1-1 dirty c5Identity rejected'

# P1-1: Original-ID collision, Original-name collision, and missing/empty Original name rejected before CreateDirectory
$evCollision=WriteProbeEvidences -ProjectName 'CitaviBridgeTest-OriginalProbe' -Cid $cloudId -OrigId $cloudId
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-OriginalProbe' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'CitaviBridgeTest-OriginalProbe' -ConfirmOriginalModeMatrixProbe -MatrixIdentityEvidencePath $evCollision.Matrix -OriginalIdentityEvidencePath $evCollision.Original} 'P1-1 Original-ID collision rejected'
$evNameCollision=WriteProbeEvidences -ProjectName 'CitaviBridgeTest-OriginalProbe' -Cid $cloudId -OrigId $origAnchorId -OrigName 'CitaviBridgeTest-OriginalProbe'
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-OriginalProbe' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'CitaviBridgeTest-OriginalProbe' -ConfirmOriginalModeMatrixProbe -MatrixIdentityEvidencePath $evNameCollision.Matrix -OriginalIdentityEvidencePath $evNameCollision.Original} 'P1-1 Original-name collision rejected'
$evNoOrigName=WriteProbeEvidences -ProjectName 'CitaviBridgeTest-OriginalProbe' -Cid $cloudId -OrigId $origAnchorId -OrigName '' -editOrig {param($x)$x.DocumentElement.RemoveAttribute('name')}
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-OriginalProbe' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'CitaviBridgeTest-OriginalProbe' -ConfirmOriginalModeMatrixProbe -MatrixIdentityEvidencePath $evNoOrigName.Matrix -OriginalIdentityEvidencePath $evNoOrigName.Original} 'P1-1 OriginalIdentityEvidencePath missing name attribute rejected'
$evEmptyOrigName=WriteProbeEvidences -ProjectName 'CitaviBridgeTest-OriginalProbe' -Cid $cloudId -OrigId $origAnchorId -editOrig {param($x)$x.DocumentElement.SetAttribute('name','')}
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-OriginalProbe' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'CitaviBridgeTest-OriginalProbe' -ConfirmOriginalModeMatrixProbe -MatrixIdentityEvidencePath $evEmptyOrigName.Matrix -OriginalIdentityEvidencePath $evEmptyOrigName.Original} 'P1-1 OriginalIdentityEvidencePath empty name="" rejected'
$evSpaceOrigName=WriteProbeEvidences -ProjectName 'CitaviBridgeTest-OriginalProbe' -Cid $cloudId -OrigId $origAnchorId -editOrig {param($x)$x.DocumentElement.SetAttribute('name','   ')}
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-OriginalProbe' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'CitaviBridgeTest-OriginalProbe' -ConfirmOriginalModeMatrixProbe -MatrixIdentityEvidencePath $evSpaceOrigName.Matrix -OriginalIdentityEvidencePath $evSpaceOrigName.Original} 'P1-1 OriginalIdentityEvidencePath whitespace name rejected'

# P3-3: NFC vs NFD mismatch in MatrixIdentityEvidencePath name rejected
$probeNfc='CitaviBridgeTest-' + [char]0x00DC + 'Probe'
$probeNfd='CitaviBridgeTest-U' + [char]0x0308 + 'Probe'
$evNfc=WriteProbeEvidences -ProjectName $probeNfc -Cid $cloudId
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName $probeNfd -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName $probeNfd -ConfirmOriginalModeMatrixProbe -MatrixIdentityEvidencePath $evNfc.Matrix -OriginalIdentityEvidencePath $evNfc.Original} 'P3-3 NFC vs NFD mismatch in MatrixIdentityEvidencePath rejected'

# P3-1 & DTD: Oversize (>64 KiB) and DTD identity XML rejected
$bigXmlPath=Join-Path $authDir 'big-identity.xml'
[IO.File]::WriteAllText($bigXmlPath,('<c5Identity pad="'+('a'*70000)+'"/>'),[Text.UTF8Encoding]::new($false))
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-OriginalProbe' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'CitaviBridgeTest-OriginalProbe' -ConfirmOriginalModeMatrixProbe -MatrixIdentityEvidencePath $bigXmlPath -OriginalIdentityEvidencePath $probeEv.Original} 'P3-1 >64 KiB MatrixIdentityEvidencePath rejected'
$dtdXmlPath=Join-Path $authDir 'dtd-identity.xml'
[IO.File]::WriteAllText($dtdXmlPath,'<!DOCTYPE c5Identity [<!ENTITY x "1">]><c5Identity/>',[Text.UTF8Encoding]::new($false))
$d=NextRt;RejectNoDir $d {& $initializer -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-OriginalProbe' -RuntimeDirectory $d -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'CitaviBridgeTest-OriginalProbe' -ConfirmOriginalModeMatrixProbe -MatrixIdentityEvidencePath $dtdXmlPath -OriginalIdentityEvidencePath $probeEv.Original} 'P1-1 DTD in MatrixIdentityEvidencePath rejected'

# 5. Pruefe-Planarchiv.ps1 -ConfirmOriginalArchiveBinding (real ZIP + SQLite + LinkedResourceType 5 + strict mode isolation)
[void][Reflection.Assembly]::LoadFrom((Join-Path $bin 'System.Data.SQLite.dll'))
Add-Type -AssemblyName System.IO.Compression;Add-Type -AssemblyName System.IO.Compression.FileSystem
$astTokens=$null;$astErrors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'G4ArchiveBinding.Tests.ps1'),[ref]$astTokens,[ref]$astErrors)
if($astErrors.Count){throw 'G4ArchiveBinding fixture parser failed.'}
foreach($fnName in @('Sql','FileHash','Fixture')){
 $fn=$ast.FindAll({param($node)$node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -ceq $fnName},$true)
 if($fn.Count -ne 1){throw ('Fixture function not unique: '+$fnName)}
 . ([scriptblock]::Create($fn[0].Extent.Text))
}
$script:fixtureIndex=0
function BuildOriginalArchiveFixture([string]$mode='CloudOriginalWrites',[string]$projectName='Synthetic Original Project'){
 $f=Fixture 'good' 2 1
 $dir=Split-Path $f.ArchivePath -Parent
 $zip=[IO.Compression.ZipFile]::Open($f.ArchivePath,[IO.Compression.ZipArchiveMode]::Update)
 try{
  $infoEntry=$zip.GetEntry('ArchiveInfo.json');$infoEntry.Delete()
  $newInfo=$zip.CreateEntry('ArchiveInfo.json')
  $w=New-Object IO.StreamWriter($newInfo.Open())
  try{$w.Write((ConvertTo-Json -Compress @{OriginalProjectName=$projectName;ArchiveDateTime=$f.Now.ToString('o')}))}finally{$w.Dispose()}
 }finally{$zip.Dispose()}
 $isOrig=($mode -ceq 'CloudOriginalWrites');$isTest=($mode -ceq 'CloudTestWrites')
 $cfg=[ordered]@{
  projectType='DesktopCloud';mode=$mode
  cloudWritesEnabled=$isTest;cloudOriginalWritesEnabled=$isOrig
  cloudTestProjectConfirmed=$isTest;originalModeMatrixProbe=$false
  runtimeDirectory=$dir;projectName=$projectName
  projectPath=('cloud:'+$f.CloudProjectId);cloudProjectId=$f.CloudProjectId
 }
 [IO.File]::WriteAllText((Join-Path $dir 'local-settings.json'),($cfg|ConvertTo-Json),[Text.UTF8Encoding]::new($true))
 $snap=New-Object Xml.XmlDocument;$snap.PreserveWhitespace=$true;$snap.Load($f.SnapshotPath)
 $ref0=$snap.SelectSingleNode('/CitaviExchangeData/References/Reference[1]').GetAttribute('id')
 $urlId=[guid]::NewGuid().ToString('D')
 $urlAddr=ConvertTo-Json -Compress @{LinkedResourceType=5;UriString='https://example.org/original-mode-url'}
 $urlLoc=$snap.CreateElement('Location');$urlLoc.SetAttribute('id',$urlId)
 $rn=$snap.CreateElement('ReferenceID');$rn.InnerText=$ref0;[void]$urlLoc.AppendChild($rn)
 $an=$snap.CreateElement('Address');$an.InnerText=$urlAddr;[void]$urlLoc.AppendChild($an)
 [void]$snap.SelectSingleNode('/CitaviExchangeData/Locations').AppendChild($urlLoc)
 $tmpDbDir=Join-Path $dir 'db';[void][IO.Directory]::CreateDirectory($tmpDbDir);$dbFile=Join-Path $tmpDbDir 'synthetic.ctv6'
 $zip=[IO.Compression.ZipFile]::Open($f.ArchivePath,[IO.Compression.ZipArchiveMode]::Update)
 try{
  $dbEntry=$zip.GetEntry('synthetic.ctv6')
  [IO.Compression.ZipFileExtensions]::ExtractToFile($dbEntry,$dbFile,$true)
  $conn=New-Object System.Data.SQLite.SQLiteConnection(('Data Source='+$dbFile+';Pooling=False'))
  $conn.Open()
  try{Sql $conn 'INSERT INTO Location (ID,ReferenceID,Address) VALUES (@id,@ref,@address);' @{id=[guid]$urlId;ref=[guid]$ref0;address=$urlAddr}}finally{$conn.Dispose()}
  $dbEntry.Delete();$newDb=$zip.CreateEntry('synthetic.ctv6')
  $out=$newDb.Open();try{$bytes=[IO.File]::ReadAllBytes($dbFile);$out.Write($bytes,0,$bytes.Length)}finally{$out.Dispose()}
 }finally{$zip.Dispose()}
 $plan=New-Object Xml.XmlDocument;$plan.PreserveWhitespace=$true;$plan.LoadXml('<writePlan schema="1" version="10.1-rc15"><before/></writePlan>')
 $r=$plan.DocumentElement;$r.SetAttribute('projectKey',$f.CloudProjectId);$r.SetAttribute('projectPath',$cfg.projectPath);$r.SetAttribute('projectName',$cfg.projectName)
 [void]$r.SelectSingleNode('before').AppendChild($plan.ImportNode($snap.DocumentElement,$true))
 $planFile=Join-Path $dir 'write-plan.xml';$plan.Save($planFile)
 return @{ArchivePath=$f.ArchivePath;PlanFile=$planFile;RuntimeDirectory=$dir;ReportPath=(Join-Path $dir 'evidence.xml');CitaviBin=$bin;Now=$f.Now}
}
$af=BuildOriginalArchiveFixture 'CloudOriginalWrites' 'Synthetic Original Project'
$archBefore=FileHash $af.ArchivePath
$archRes=& $archiveHelper -ArchivePath $af.ArchivePath -PlanFile $af.PlanFile -RuntimeDirectory $af.RuntimeDirectory -ReportPath $af.ReportPath -ConfirmOriginalArchiveBinding -CitaviBin $af.CitaviBin -Now $af.Now
$evXml=New-Object Xml.XmlDocument;$evXml.Load($af.ReportPath)
Check ($archRes.state -ceq 'original-plan-archive-verified' -and $archRes.referenceCount -eq 2 -and $archRes.attachmentCount -eq 1 -and !$archRes.remoteVerified -and !$archRes.projectOpened -and (FileHash $af.ArchivePath) -ceq $archBefore) 'Pruefe-Planarchiv -ConfirmOriginalArchiveBinding verifies Original archive with LinkedResourceType=5 and PDF'
Check ($evXml.DocumentElement.GetAttribute('projectName') -ceq 'Synthetic Original Project' -and $evXml.DocumentElement.GetAttribute('referenceIdsVerified') -ceq 'true' -and $evXml.DocumentElement.GetAttribute('attachmentMappingVerified') -ceq 'true' -and $evXml.DocumentElement.GetAttribute('crcVerified') -ceq 'true') 'Original archive evidence XML binds exact Original project name and verification flags'

# P1-A (rc3): Original-mode Pruefe-Planarchiv -CheckpointSnapshotFile verifies N+1 archive (comparisonPlan & CitaviExchangeData) and rejects stale N archive
$afPost=BuildOriginalArchiveFixture 'CloudOriginalWrites' 'Synthetic Original Project'
$staleOrigArch=Join-Path $afPost.RuntimeDirectory 'stale-n-orig.ctv6archive'
[IO.File]::Copy($afPost.ArchivePath,$staleOrigArch)
$newOrigRefId=[guid]::NewGuid().ToString('D')
$tmpOrigDbDir=Join-Path $afPost.RuntimeDirectory 'postdb';[void][IO.Directory]::CreateDirectory($tmpOrigDbDir)
$tmpOrigDb=Join-Path $tmpOrigDbDir 'synthetic.ctv6'
$zipPost=[IO.Compression.ZipFile]::Open($afPost.ArchivePath,[IO.Compression.ZipArchiveMode]::Update)
try{
 $dbE=$zipPost.GetEntry('synthetic.ctv6')
 [IO.Compression.ZipFileExtensions]::ExtractToFile($dbE,$tmpOrigDb,$true)
 $cPost=New-Object System.Data.SQLite.SQLiteConnection(('Data Source='+$tmpOrigDb+';Pooling=False'))
 $cPost.Open()
 try{Sql $cPost 'INSERT INTO Reference (ID) VALUES (@id);' @{id=[guid]$newOrigRefId}}finally{$cPost.Dispose()}
 $dbE.Delete();$newDbE=$zipPost.CreateEntry('synthetic.ctv6')
 $outS=$newDbE.Open();try{$bPost=[IO.File]::ReadAllBytes($tmpOrigDb);$outS.Write($bPost,0,$bPost.Length)}finally{$outS.Dispose()}
}finally{$zipPost.Dispose()}
$origPlanXml=New-Object Xml.XmlDocument;$origPlanXml.PreserveWhitespace=$true;$origPlanXml.Load($afPost.PlanFile)
$origCpSnap=New-Object Xml.XmlDocument;$origCpSnap.PreserveWhitespace=$true;$origCpSnap.LoadXml($origPlanXml.SelectSingleNode('/writePlan/before/CitaviExchangeData').OuterXml)
$newOrigRefEl=$origCpSnap.CreateElement('Reference');$newOrigRefEl.SetAttribute('id',$newOrigRefId);[void]$origCpSnap.SelectSingleNode('/CitaviExchangeData/References').AppendChild($newOrigRefEl)
$origCpDirectFile=Join-Path $afPost.RuntimeDirectory 'orig-cp-direct.xml';$origCpSnap.Save($origCpDirectFile)
$origCpPlan=New-Object Xml.XmlDocument;$origCpPlan.PreserveWhitespace=$true;$origCpPlan.LoadXml('<comparisonPlan/>')
$origCpPlan.DocumentElement.SetAttribute('id','orig-cp-1')
$origCpPlan.DocumentElement.SetAttribute('projectKey',$origPlanXml.DocumentElement.GetAttribute('projectKey'))
$origCpPlan.DocumentElement.SetAttribute('projectPath',$origPlanXml.DocumentElement.GetAttribute('projectPath'))
[void]$origCpPlan.DocumentElement.AppendChild($origCpPlan.ImportNode($origCpSnap.DocumentElement,$true))
$origCpPlanFile=Join-Path $afPost.RuntimeDirectory 'orig-cp-plan.xml';$origCpPlan.Save($origCpPlanFile)
$origCpRes1=& $archiveHelper -ArchivePath $afPost.ArchivePath -PlanFile $afPost.PlanFile -RuntimeDirectory $afPost.RuntimeDirectory -ReportPath (Join-Path $afPost.RuntimeDirectory 'ev-cp-direct.xml') -ConfirmOriginalArchiveBinding -CheckpointSnapshotFile $origCpDirectFile -CitaviBin $afPost.CitaviBin -Now $afPost.Now
Check ($origCpRes1.state -ceq 'original-plan-archive-verified' -and $origCpRes1.referenceCount -eq 3 -and $origCpRes1.attachmentCount -eq 1) 'P1-A Original Pruefe-Planarchiv verifies N+1 archive against direct CitaviExchangeData checkpoint'
$origCpRes2=& $archiveHelper -ArchivePath $afPost.ArchivePath -PlanFile $afPost.PlanFile -RuntimeDirectory $afPost.RuntimeDirectory -ReportPath (Join-Path $afPost.RuntimeDirectory 'ev-cp-plan.xml') -ConfirmOriginalArchiveBinding -CheckpointSnapshotFile $origCpPlanFile -CitaviBin $afPost.CitaviBin -Now $afPost.Now
Check ($origCpRes2.state -ceq 'original-plan-archive-verified' -and $origCpRes2.referenceCount -eq 3 -and $origCpRes2.attachmentCount -eq 1) 'P1-A Original Pruefe-Planarchiv verifies N+1 archive against comparisonPlan checkpoint'
$staleOrigRep=Join-Path $afPost.RuntimeDirectory 'ev-cp-stale.xml'
$failed=$false;try{& $archiveHelper -ArchivePath $staleOrigArch -PlanFile $afPost.PlanFile -RuntimeDirectory $afPost.RuntimeDirectory -ReportPath $staleOrigRep -ConfirmOriginalArchiveBinding -CheckpointSnapshotFile $origCpPlanFile -CitaviBin $afPost.CitaviBin -Now $afPost.Now|Out-Null}catch{$failed=$true}
Check ($failed -and !(Test-Path -LiteralPath $staleOrigRep)) 'P1-A Original Pruefe-Planarchiv rejects stale N archive against N+1 checkpoint'

$afWrongFlag=BuildOriginalArchiveFixture 'CloudOriginalWrites' 'Synthetic Original Project'
$failed=$false;try{& $archiveHelper -ArchivePath $afWrongFlag.ArchivePath -PlanFile $afWrongFlag.PlanFile -RuntimeDirectory $afWrongFlag.RuntimeDirectory -ReportPath $afWrongFlag.ReportPath -ConfirmTestOnly -CitaviBin $afWrongFlag.CitaviBin -Now $afWrongFlag.Now|Out-Null}catch{$failed=$true}
Check ($failed -and !(Test-Path -LiteralPath $afWrongFlag.ReportPath)) 'Pruefe-Planarchiv rejects -ConfirmTestOnly in CloudOriginalWrites'

$afBothFlags=BuildOriginalArchiveFixture 'CloudOriginalWrites' 'Synthetic Original Project'
$failed=$false;try{& $archiveHelper -ArchivePath $afBothFlags.ArchivePath -PlanFile $afBothFlags.PlanFile -RuntimeDirectory $afBothFlags.RuntimeDirectory -ReportPath $afBothFlags.ReportPath -ConfirmTestOnly -ConfirmOriginalArchiveBinding -CitaviBin $afBothFlags.CitaviBin -Now $afBothFlags.Now|Out-Null}catch{$failed=$true}
Check ($failed -and !(Test-Path -LiteralPath $afBothFlags.ReportPath)) 'Pruefe-Planarchiv rejects combining -ConfirmTestOnly and -ConfirmOriginalArchiveBinding'

$afTestMode=BuildOriginalArchiveFixture 'CloudTestWrites' 'CitaviBridgeTest-Matrix'
$failed=$false;try{& $archiveHelper -ArchivePath $afTestMode.ArchivePath -PlanFile $afTestMode.PlanFile -RuntimeDirectory $afTestMode.RuntimeDirectory -ReportPath $afTestMode.ReportPath -ConfirmOriginalArchiveBinding -CitaviBin $afTestMode.CitaviBin -Now $afTestMode.Now|Out-Null}catch{$failed=$true}
Check ($failed -and !(Test-Path -LiteralPath $afTestMode.ReportPath)) 'Pruefe-Planarchiv rejects -ConfirmOriginalArchiveBinding in CloudTestWrites'

$afReadOnly=BuildOriginalArchiveFixture 'CloudReadOnly' 'Synthetic Original Project'
$failed=$false;try{& $archiveHelper -ArchivePath $afReadOnly.ArchivePath -PlanFile $afReadOnly.PlanFile -RuntimeDirectory $afReadOnly.RuntimeDirectory -ReportPath $afReadOnly.ReportPath -ConfirmOriginalArchiveBinding -CitaviBin $afReadOnly.CitaviBin -Now $afReadOnly.Now|Out-Null}catch{$failed=$true}
Check ($failed -and !(Test-Path -LiteralPath $afReadOnly.ReportPath)) 'Pruefe-Planarchiv rejects -ConfirmOriginalArchiveBinding in CloudReadOnly'

# P3-2: Original mode rejects cloudTestProjectConfirmed=true or non-bool in Pruefe-Planarchiv
foreach($badTestFlag in @($true,'false')){
 $afBadFlag=BuildOriginalArchiveFixture 'CloudOriginalWrites' 'Synthetic Original Project'
 $cfgPath=Join-Path $afBadFlag.RuntimeDirectory 'local-settings.json'
 $cfgObj=ConvertFrom-Json ([IO.File]::ReadAllText($cfgPath));$cfgObj.cloudTestProjectConfirmed=$badTestFlag
 [IO.File]::WriteAllText($cfgPath,($cfgObj|ConvertTo-Json),[Text.UTF8Encoding]::new($true))
 $failed=$false;try{& $archiveHelper -ArchivePath $afBadFlag.ArchivePath -PlanFile $afBadFlag.PlanFile -RuntimeDirectory $afBadFlag.RuntimeDirectory -ReportPath $afBadFlag.ReportPath -ConfirmOriginalArchiveBinding -CitaviBin $afBadFlag.CitaviBin -Now $afBadFlag.Now|Out-Null}catch{$failed=$true}
 Check ($failed -and !(Test-Path -LiteralPath $afBadFlag.ReportPath)) ('P3-2 Pruefe-Planarchiv rejects CloudOriginalWrites with cloudTestProjectConfirmed='+$badTestFlag)
}

# 6. Real Invoke-CitaviBridge.ps1 & Restore-CitaviBridge.ps1 in CloudOriginalWrites (RelationCommandFile, P2-1 archive check, P1-3 save archiveEvidence, P2-5 legacy forbid)
$token='c'*32;$key='orig-session-key';$session=Join-Path $origSettings.bridgeRoot $token;[void][IO.Directory]::CreateDirectory($session)
$proc=[Diagnostics.Process]::GetCurrentProcess()
$manifest=New-Object Xml.XmlDocument;$manifest.LoadXml('<bridge/>')
foreach($pair in @(@('version','6'),@('attemptProtocol','1'),@('peopleProtocol','1'),@('relationsProtocol','1'),@('planProtocol','1'),@('cloudMode','CloudOriginalWrites'),@('state','open'),@('session',$token),@('directory',$session),@('projectKey',$key),@('projectName',$origSettings.projectName),@('projectType','DesktopCloud'),@('projectPath',$origSettings.projectPath),@('processId',[string]$PID),@('startedUtc',$proc.StartTime.ToUniversalTime().ToString('o')))){$manifest.DocumentElement.SetAttribute($pair[0],$pair[1])}
$manifest.Save((Join-Path $session 'manifest.xml'));$manifest.Save((Join-Path $origSettings.bridgeRoot 'testproject-session.xml'))
$job=Start-Job -ArgumentList $session -ScriptBlock {
 param($folder);$ErrorActionPreference='Stop';$end=[DateTime]::UtcNow.AddSeconds(60)
 while([DateTime]::UtcNow -lt $end){
  foreach($file in Get-ChildItem -LiteralPath $folder -Filter '*.request.xml'){
   if($file.Name -cnotmatch '^([a-f0-9]{32})\.request\.xml$'){continue}
   $requestId=$Matches[1]
   $claimed=$file.FullName+'.claimed'
   [IO.File]::Move($file.FullName,$claimed)
   $d=New-Object Xml.XmlDocument;$d.PreserveWhitespace=$true;$d.Load($claimed);$c=$d.DocumentElement
   if($c.GetAttribute('requestId') -cne $requestId){throw 'Synthetic request filename and XML identity disagree.'}
   [IO.File]::Copy($claimed,(Join-Path $folder ($requestId+'.capture.xml')))
   $resp=[xml]'<result ok="true" type="DesktopCloud"/>'
   foreach($nm in 'requestId','attemptId','session','projectKey','projectPath'){$resp.DocumentElement.SetAttribute($nm,$c.GetAttribute($nm))}
   $responsePath=Join-Path $folder ($requestId+'.response.xml')
   $resp.Save($responsePath+'.tmp');[IO.File]::Move($responsePath+'.tmp',$responsePath)
  }
  Start-Sleep -Milliseconds 40
 }
}
try{
 function RejectBeforeSend([scriptblock]$action,[string]$label){
  $before=@(Get-ChildItem -LiteralPath $session -Filter '*.capture.xml').Count
  $bad=$false;try{& $action|Out-Null}catch{$bad=$true}
  Check ($bad -and @(Get-ChildItem -LiteralPath $session -Filter '*.capture.xml').Count -eq $before -and @(Get-ChildItem -LiteralPath $session -Filter '*.request.xml').Count -eq 0) ($label+' blocked before send')
 }
 function BuildZipArchive([string]$path,[string]$projName,[bool]$includeInfo=$true,[bool]$validSqlite=$true,[string]$archiveDateTime='',[int]$extraInfoPad=0){
  if(!$archiveDateTime){$archiveDateTime=[DateTimeOffset]::UtcNow.AddMinutes(-5).ToString('o')}
  $fs=[IO.File]::Open($path,[IO.FileMode]::CreateNew)
  $z=[IO.Compression.ZipArchive]::new($fs,[IO.Compression.ZipArchiveMode]::Create,$false)
  try{
   if($includeInfo){
    $e1=$z.CreateEntry('ArchiveInfo.json',[IO.Compression.CompressionLevel]::NoCompression)
    $s1=$e1.Open();try{
     $infoHash=[ordered]@{OriginalProjectName=$projName;ArchiveDateTime=$archiveDateTime}
     if($extraInfoPad -gt 0){$infoHash['Pad']=('p'*$extraInfoPad)}
     $b=[Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -Compress $infoHash));$s1.Write($b,0,$b.Length)
    }finally{$s1.Dispose()}
   }
   $e2=$z.CreateEntry('Project/Orig.ctv6',[IO.Compression.CompressionLevel]::NoCompression)
   $s2=$e2.Open();try{$hdr=if($validSqlite){"SQLite format 3`0"+('x'*64)}else{'NOT A SQLITE DB HEADER 1234567890'};$b=[Text.Encoding]::ASCII.GetBytes($hdr);$s2.Write($b,0,$b.Length)}finally{$s2.Dispose()}
  }finally{$z.Dispose()}
 }
 function WriteArchiveEvidence([string]$evPath,[string]$archPath,[string]$archSha,[string]$createdUtc,[string]$inspectedUtc){
  $ed=New-Object Xml.XmlDocument;$ed.LoadXml('<archiveEvidence schema="1"><references/></archiveEvidence>');$e=$ed.DocumentElement
  foreach($pair in @(@('projectKey',$key),@('projectPath',$origSettings.projectPath),@('projectName',$origSettings.projectName),@('archivePath',$archPath),@('archiveSha256',$archSha),@('archiveCreatedUtc',$createdUtc),@('inspectedUtc',$inspectedUtc),@('referenceIdsVerified','true'),@('attachmentMappingVerified','true'),@('crcVerified','true'))){$e.SetAttribute($pair[0],$pair[1])}
  [IO.File]::WriteAllText($evPath,$ed.OuterXml,[Text.UTF8Encoding]::new($false))
 }
 $relFile=Join-Path $TestDirectory 'rel.xml'
 $relXml='<relations operation="merge-periodicals" sourceId="11111111-1111-1111-1111-111111111111" targetId="22222222-2222-2222-2222-222222222222" maximumAffectedReferences="20"></relations>'
 [IO.File]::WriteAllText($relFile,$relXml,[Text.UTF8Encoding]::new($false))
 $badRelFile=Join-Path $TestDirectory 'bad-rel.xml'
 [IO.File]::WriteAllText($badRelFile,'<people operation="merge-persons"/>',[Text.UTF8Encoding]::new($false))

 # Direct mutations and save without PlanSha256 blocked in CloudOriginalWrites
 foreach($directOp in @('apply-batch','undo','import-record','create-category-paths','assign-categories','rename-categories','rename-person','replace-reference-persons','merge-persons','undo-persons','merge-periodicals','set-reference-periodical','set-parent-reference','undo-relations')){
  RejectBeforeSend {& $orig.Client -SessionToken $token -ProjectKey $key -Operation $directOp} ('Original direct mutation '+$directOp)
 }
 RejectBeforeSend {& $orig.Client -SessionToken $token -ProjectKey $key -Operation save} 'Original save without PlanSha256'
 RejectBeforeSend {& $orig.Client -SessionToken $token -ProjectKey $key -Operation prepare-write-plan -TargetOperation merge-periodicals -RelationCommandFile $badRelFile} 'wrong root element in RelationCommandFile'

 # P2-5: AllowLegacyNonPlanTestProtocol ALWAYS forbidden in CloudOriginalWrites
 RejectBeforeSend {& $orig.Client -SessionToken $token -ProjectKey $key -Operation status -AllowLegacyNonPlanTestProtocol} 'P2-5 Original client forbids AllowLegacyNonPlanTestProtocol'
 RejectBeforeSend {& $orig.Client -SessionToken $token -ProjectKey $key -Operation apply-batch -AllowLegacyNonPlanTestProtocol} 'P2-5 Original direct apply-batch forbids AllowLegacyNonPlanTestProtocol'

 # prepare-relation-plan & prepare-write-plan with RelationCommandFile succeed and preserve exact XML
 $reply=[xml](& $orig.Client -SessionToken $token -ProjectKey $key -Operation prepare-relation-plan -RelationCommandFile $relFile)
 $cap=New-Object Xml.XmlDocument;$cap.PreserveWhitespace=$true;$cap.Load((Join-Path $session ($reply.result.requestId+'.capture.xml')))
 Check ($cap.DocumentElement.GetAttribute('operation') -ceq 'prepare-relation-plan' -and $cap.DocumentElement.SelectSingleNode('relations').OuterXml -ceq $relXml) 'Invoke-CitaviBridge dispatches prepare-relation-plan preserving exact XML'

 $reply=[xml](& $orig.Client -SessionToken $token -ProjectKey $key -Operation prepare-write-plan -TargetOperation merge-periodicals -RelationCommandFile $relFile)
 $cap=New-Object Xml.XmlDocument;$cap.PreserveWhitespace=$true;$cap.Load((Join-Path $session ($reply.result.requestId+'.capture.xml')))
 Check ($cap.DocumentElement.GetAttribute('operation') -ceq 'prepare-write-plan' -and $cap.DocumentElement.SelectSingleNode('proposal').GetAttribute('operation') -ceq 'merge-periodicals' -and $cap.DocumentElement.SelectSingleNode('proposal/relations').OuterXml -ceq $relXml) 'Invoke-CitaviBridge dispatches prepare-write-plan merge-periodicals with exact RelationCommandFile'

 $reply=[xml](& $orig.Client -SessionToken $token -ProjectKey $key -Operation prepare-write-plan -TargetOperation undo-relations -UndoRequestId ('d'*32) -OriginalSessionToken ('e'*32))
 $cap=New-Object Xml.XmlDocument;$cap.PreserveWhitespace=$true;$cap.Load((Join-Path $session ($reply.result.requestId+'.capture.xml')))
 $prop=$cap.DocumentElement.SelectSingleNode('proposal')
 Check ($prop.GetAttribute('operation') -ceq 'undo-relations' -and $prop.GetAttribute('undoRequestId') -ceq ('d'*32) -and $prop.GetAttribute('originalSessionToken') -ceq ('e'*32)) 'Invoke-CitaviBridge dispatches prepare-write-plan undo-relations with journal pinning'

 $reply=[xml](& $orig.Client -SessionToken $token -ProjectKey $key -Operation save -PlanSha256 ('a'*64))
 $cap=New-Object Xml.XmlDocument;$cap.Load((Join-Path $session ($reply.result.requestId+'.capture.xml')))
 Check ($cap.DocumentElement.GetAttribute('operation') -ceq 'save' -and $cap.DocumentElement.GetAttribute('planSha256') -ceq ('a'*64) -and $null -eq $cap.DocumentElement.SelectSingleNode('archiveEvidence')) 'Invoke-CitaviBridge allows save with explicit PlanSha256 in Original mode'

 # P2-1 & P1-3: Direct Original-client archive verification for apply-write-plan and save -ArchiveEvidenceFile
 $directPlanFile=Join-Path $session 'direct-plan.xml'
 [IO.File]::WriteAllText($directPlanFile,'<writePlan schema="1" version="10.1-rc15"/>',[Text.UTF8Encoding]::new($false))
 $nowStr=[DateTimeOffset]::UtcNow.AddMinutes(-2).ToString('o')
 $createdStr=[DateTimeOffset]::UtcNow.AddMinutes(-5).ToString('o')
 $goodZip=Join-Path $TestDirectory 'orig-good.ctv6archive'
 BuildZipArchive $goodZip $origSettings.projectName $true $true $createdStr
 $goodSha=Sha256File $goodZip
 $goodEv=Join-Path $session 'good.archive-evidence.xml'
 WriteArchiveEvidence $goodEv $goodZip $goodSha $createdStr $nowStr

 $reply=[xml](& $orig.Client -SessionToken $token -ProjectKey $key -Operation apply-write-plan -PlanFile $directPlanFile -PlanSha256 ('b'*64) -ArchiveEvidenceFile $goodEv)
 $cap=New-Object Xml.XmlDocument;$cap.Load((Join-Path $session ($reply.result.requestId+'.capture.xml')))
 Check ($cap.DocumentElement.GetAttribute('operation') -ceq 'apply-write-plan' -and $null -ne $cap.DocumentElement.SelectSingleNode('archiveEvidence')) 'P2-1 Original client accepts apply-write-plan with verified real ZIP archive'

 # P1-3: Renewed archiveEvidence embedded on save
 $reply=[xml](& $orig.Client -SessionToken $token -ProjectKey $key -Operation save -PlanSha256 ('a'*64) -ArchiveEvidenceFile $goodEv)
 $cap=New-Object Xml.XmlDocument;$cap.Load((Join-Path $session ($reply.result.requestId+'.capture.xml')))
 Check ($cap.DocumentElement.GetAttribute('operation') -ceq 'save' -and $cap.DocumentElement.GetAttribute('planSha256') -ceq ('a'*64) -and $cap.DocumentElement.SelectSingleNode('archiveEvidence').GetAttribute('archiveSha256') -ceq $goodSha) 'P1-3 Original client embeds verified renewed archiveEvidence on save'

 # P2-1 negative cases: fake text file, wrong sha, missing ArchiveInfo, bad SQLite header, expired, future
 $fakeTxt=Join-Path $TestDirectory 'fake.ctv6archive';[IO.File]::WriteAllText($fakeTxt,'NOT A ZIP FILE')
 $fakeEv=Join-Path $session 'fake.archive-evidence.xml'
 WriteArchiveEvidence $fakeEv $fakeTxt (Sha256File $fakeTxt) $createdStr $nowStr
 RejectBeforeSend {& $orig.Client -SessionToken $token -ProjectKey $key -Operation apply-write-plan -PlanFile $directPlanFile -PlanSha256 ('b'*64) -ArchiveEvidenceFile $fakeEv} 'P2-1 direct Original apply-write-plan rejects text-file archive'
 RejectBeforeSend {& $orig.Client -SessionToken $token -ProjectKey $key -Operation save -PlanSha256 ('a'*64) -ArchiveEvidenceFile $fakeEv} 'P1-3 direct Original save rejects text-file archiveEvidence'

 $wrongShaEv=Join-Path $session 'wrongsha.archive-evidence.xml'
 WriteArchiveEvidence $wrongShaEv $goodZip ('0'*64) $createdStr $nowStr
 RejectBeforeSend {& $orig.Client -SessionToken $token -ProjectKey $key -Operation apply-write-plan -PlanFile $directPlanFile -PlanSha256 ('b'*64) -ArchiveEvidenceFile $wrongShaEv} 'P2-1 direct Original client rejects archive SHA-256 mismatch'

 $noInfoZip=Join-Path $TestDirectory 'noinfo.ctv6archive';BuildZipArchive $noInfoZip $origSettings.projectName $false $true $createdStr
 $noInfoEv=Join-Path $session 'noinfo.archive-evidence.xml'
 WriteArchiveEvidence $noInfoEv $noInfoZip (Sha256File $noInfoZip) $createdStr $nowStr
 RejectBeforeSend {& $orig.Client -SessionToken $token -ProjectKey $key -Operation apply-write-plan -PlanFile $directPlanFile -PlanSha256 ('b'*64) -ArchiveEvidenceFile $noInfoEv} 'P2-1 direct Original client rejects ZIP without ArchiveInfo.json'

 $badSqlZip=Join-Path $TestDirectory 'badsql.ctv6archive';BuildZipArchive $badSqlZip $origSettings.projectName $true $false $createdStr
 $badSqlEv=Join-Path $session 'badsql.archive-evidence.xml'
 WriteArchiveEvidence $badSqlEv $badSqlZip (Sha256File $badSqlZip) $createdStr $nowStr
 RejectBeforeSend {& $orig.Client -SessionToken $token -ProjectKey $key -Operation apply-write-plan -PlanFile $directPlanFile -PlanSha256 ('b'*64) -ArchiveEvidenceFile $badSqlEv} 'P2-1 direct Original client rejects .ctv6 without SQLite header'

 $oldEv=Join-Path $session 'old.archive-evidence.xml'
 WriteArchiveEvidence $oldEv $goodZip $goodSha ([DateTimeOffset]::UtcNow.AddHours(-25).ToString('o')) $nowStr
 RejectBeforeSend {& $orig.Client -SessionToken $token -ProjectKey $key -Operation apply-write-plan -PlanFile $directPlanFile -PlanSha256 ('b'*64) -ArchiveEvidenceFile $oldEv} 'P2-1 direct Original client rejects expired (>24h) archiveCreatedUtc'

 $futEv=Join-Path $session 'future.archive-evidence.xml'
 WriteArchiveEvidence $futEv $goodZip $goodSha $createdStr ([DateTimeOffset]::UtcNow.AddHours(1).ToString('o'))
 RejectBeforeSend {& $orig.Client -SessionToken $token -ProjectKey $key -Operation apply-write-plan -PlanFile $directPlanFile -PlanSha256 ('b'*64) -ArchiveEvidenceFile $futEv} 'P2-1 direct Original client rejects future inspectedUtc'

 # P2 (review #36/#37): Manipulated fresh archiveEvidence pointing to stale (>24h), future, mismatched, or >64 KiB ArchiveInfo.json rejected on both apply-write-plan and save
 $staleZip=Join-Path $TestDirectory 'stale-info.ctv6archive';BuildZipArchive $staleZip $origSettings.projectName $true $true ([DateTimeOffset]::UtcNow.AddHours(-26).ToString('o'))
 $staleEv=Join-Path $session 'stale-info.archive-evidence.xml'
 WriteArchiveEvidence $staleEv $staleZip (Sha256File $staleZip) $createdStr $nowStr
 RejectBeforeSend {& $orig.Client -SessionToken $token -ProjectKey $key -Operation apply-write-plan -PlanFile $directPlanFile -PlanSha256 ('b'*64) -ArchiveEvidenceFile $staleEv} 'P2 direct Original apply-write-plan rejects forged fresh evidence for stale (>24h) ArchiveInfo.json'
 RejectBeforeSend {& $orig.Client -SessionToken $token -ProjectKey $key -Operation save -PlanSha256 ('a'*64) -ArchiveEvidenceFile $staleEv} 'P2 direct Original save rejects forged fresh evidence for stale (>24h) ArchiveInfo.json'

 $mismatchZip=Join-Path $TestDirectory 'mismatch-info.ctv6archive';BuildZipArchive $mismatchZip $origSettings.projectName $true $true ([DateTimeOffset]::UtcNow.AddMinutes(-10).ToString('o'))
 $mismatchEv=Join-Path $session 'mismatch-info.archive-evidence.xml'
 WriteArchiveEvidence $mismatchEv $mismatchZip (Sha256File $mismatchZip) $createdStr $nowStr
 RejectBeforeSend {& $orig.Client -SessionToken $token -ProjectKey $key -Operation apply-write-plan -PlanFile $directPlanFile -PlanSha256 ('b'*64) -ArchiveEvidenceFile $mismatchEv} 'P2 direct Original apply-write-plan rejects ArchiveInfo.json ArchiveDateTime mismatch against archiveCreatedUtc'

 $futInfoZip=Join-Path $TestDirectory 'future-info.ctv6archive';BuildZipArchive $futInfoZip $origSettings.projectName $true $true ([DateTimeOffset]::UtcNow.AddHours(2).ToString('o'))
 $futInfoEv=Join-Path $session 'future-info.archive-evidence.xml'
 WriteArchiveEvidence $futInfoEv $futInfoZip (Sha256File $futInfoZip) $createdStr $nowStr
 RejectBeforeSend {& $orig.Client -SessionToken $token -ProjectKey $key -Operation apply-write-plan -PlanFile $directPlanFile -PlanSha256 ('b'*64) -ArchiveEvidenceFile $futInfoEv} 'P2 direct Original apply-write-plan rejects future ArchiveInfo.json ArchiveDateTime'

 $bigInfoZip=Join-Path $TestDirectory 'big-info.ctv6archive';BuildZipArchive $bigInfoZip $origSettings.projectName $true $true $createdStr 70000
 $bigInfoEv=Join-Path $session 'big-info.archive-evidence.xml'
 WriteArchiveEvidence $bigInfoEv $bigInfoZip (Sha256File $bigInfoZip) $createdStr $nowStr
 RejectBeforeSend {& $orig.Client -SessionToken $token -ProjectKey $key -Operation apply-write-plan -PlanFile $directPlanFile -PlanSha256 ('b'*64) -ArchiveEvidenceFile $bigInfoEv} 'P2 direct Original apply-write-plan rejects >64 KiB ArchiveInfo.json'

 # Restore-CitaviBridge.ps1 blocked in CloudOriginalWrites before writing any restore-*.json (with and without legacy switch)
 $restoreScript=Join-Path $origDir 'Restore-CitaviBridge.ps1'
 $restoreBefore=@(Get-ChildItem -LiteralPath $session -Filter 'restore-*.json').Count
 $restoreMsg=$null;try{& $restoreScript -SessionToken $token -ProjectKey $key -OriginalSessionToken ('e'*32) -OriginalRequestId ('d'*32)|Out-Null}catch{$restoreMsg=$_.Exception.Message}
 Check ($restoreMsg -and $restoreMsg -match 'Bruecke\.ps1 plan -TargetOperation undo' -and @(Get-ChildItem -LiteralPath $session -Filter 'restore-*.json').Count -eq $restoreBefore) 'Restore-CitaviBridge blocked in CloudOriginalWrites before writing files'
 $restoreLegacyMsg=$null;try{& $restoreScript -SessionToken $token -ProjectKey $key -OriginalSessionToken ('e'*32) -OriginalRequestId ('d'*32) -AllowLegacyNonPlanTestProtocol|Out-Null}catch{$restoreLegacyMsg=$_.Exception.Message}
 Check ($restoreLegacyMsg -and $restoreLegacyMsg -match 'AllowLegacyNonPlanTestProtocol' -and @(Get-ChildItem -LiteralPath $session -Filter 'restore-*.json').Count -eq $restoreBefore) 'P2-5 Restore-CitaviBridge forbids AllowLegacyNonPlanTestProtocol in CloudOriginalWrites'

 # P2-2: Original client fails closed when manifest lacks planProtocol=1 or cloudMode=CloudOriginalWrites
 $manifestPath=Join-Path $session 'manifest.xml'
 $goodManifestXml=[IO.File]::ReadAllText($manifestPath)
 try{
  $mNoPlan=New-Object Xml.XmlDocument;$mNoPlan.LoadXml($goodManifestXml);$mNoPlan.DocumentElement.RemoveAttribute('planProtocol');$mNoPlan.Save($manifestPath)
  RejectBeforeSend {& $orig.Client -SessionToken $token -ProjectKey $key -Operation status} 'P2-2 Original status without planProtocol=1'
  RejectBeforeSend {& $orig.Client -SessionToken $token -ProjectKey $key -Operation apply-batch} 'P2-2 Original direct apply-batch without planProtocol=1'
  RejectBeforeSend {& $orig.Client -SessionToken $token -ProjectKey $key -Operation save} 'P2-2 Original save without PlanSha256 when planProtocol missing'
  $mNoMode=New-Object Xml.XmlDocument;$mNoMode.LoadXml($goodManifestXml);$mNoMode.DocumentElement.RemoveAttribute('cloudMode');$mNoMode.Save($manifestPath)
  RejectBeforeSend {& $orig.Client -SessionToken $token -ProjectKey $key -Operation status} 'P2-2 Original without cloudMode attribute'
  foreach($wrongMode in @('CloudTestWrites','CloudReadOnly','LocalTest')){
   $mWrong=New-Object Xml.XmlDocument;$mWrong.LoadXml($goodManifestXml);$mWrong.DocumentElement.SetAttribute('cloudMode',$wrongMode);$mWrong.Save($manifestPath)
   RejectBeforeSend {& $orig.Client -SessionToken $token -ProjectKey $key -Operation status} ('P2-2 Original with wrong cloudMode='+$wrongMode)
  }
 }finally{[IO.File]::WriteAllText($manifestPath,$goodManifestXml,[Text.UTF8Encoding]::new($false))}
}finally{Stop-Job $job -ErrorAction SilentlyContinue;Remove-Job $job -Force -ErrorAction SilentlyContinue}

# 7. Bruecke.ps1 & C5-Plan.ps1 in CloudOriginalWrites (RelationCommandFile, ConfirmOriginalArchiveBinding, P2-1 no bypass, P1-3 save ArchiveEvidenceFile)
$bAuth=WriteAuth -ProjectName 'Synthetic Original CLI' -Cid $cloudId
$bAuthRoot=Split-Path (Split-Path $bAuth -Parent) -Parent
$bDir=Join-Path $TestDirectory 'bc'
$bc=& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Original CLI' -RuntimeDirectory $bDir -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'Synthetic Original CLI' -AuthorizationFile $bAuth -EvidenceRoot $bAuthRoot
$bCfg=ConvertFrom-Json ([IO.File]::ReadAllText($bc.Settings))
$bTok='f'*32;$bKey='orig-cli-key';$bSess=Join-Path $bCfg.bridgeRoot $bTok;[void][IO.Directory]::CreateDirectory($bSess)
$bManifest=New-Object Xml.XmlDocument;$bManifest.LoadXml('<bridge/>')
foreach($pair in @(@('version','6'),@('attemptProtocol','1'),@('peopleProtocol','1'),@('relationsProtocol','1'),@('planProtocol','1'),@('cloudMode','CloudOriginalWrites'),@('state','open'),@('session',$bTok),@('directory',$bSess),@('projectKey',$bKey),@('projectName',$bCfg.projectName),@('projectType','DesktopCloud'),@('projectPath',$bCfg.projectPath),@('processId',[string]$PID),@('startedUtc',$proc.StartTime.ToUniversalTime().ToString('o')))){$bManifest.DocumentElement.SetAttribute($pair[0],$pair[1])}
$bManifest.Save((Join-Path $bSess 'manifest.xml'));$bManifest.Save((Join-Path $bCfg.bridgeRoot 'testproject-session.xml'))
$invokeStub=@'
param([string]$SessionToken,[string]$ProjectKey,[string]$Operation,[string]$TargetOperation,[string]$ChangesFile,[string]$RecordFile,[string]$CategoryCommandFile,[string]$PersonCommandFile,[string]$RelationCommandFile,[string]$PlanFile,[string]$PlanSha256,[string]$ArchiveEvidenceFile,[string]$OriginalSessionToken,[string]$UndoRequestId,[int]$TimeoutSeconds)
$PSBoundParameters|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $PSScriptRoot 'call.json') -Encoding UTF8
'<result ok="true"/>'
'@
[IO.File]::WriteAllText((Join-Path $bDir 'Invoke-CitaviBridge.ps1'),$invokeStub,[Text.UTF8Encoding]::new($true))
$archStub=@'
param([string]$ArchivePath,[string]$PlanFile,[string]$RuntimeDirectory,[string]$ReportPath,[string]$CheckpointSnapshotFile,[switch]$ConfirmTestOnly,[switch]$ConfirmOriginalArchiveBinding)
@{ArchivePath=$ArchivePath;PlanFile=$PlanFile;RuntimeDirectory=$RuntimeDirectory;ReportPath=$ReportPath;CheckpointSnapshotFile=$CheckpointSnapshotFile;ConfirmTestOnly=[bool]$ConfirmTestOnly;ConfirmOriginalArchiveBinding=[bool]$ConfirmOriginalArchiveBinding}|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $PSScriptRoot 'archive-call.json') -Encoding UTF8
if(Test-Path -LiteralPath (Join-Path $PSScriptRoot 'archive-denied')){throw 'Synthetic original archive refusal'}
if($ConfirmTestOnly -or !$ConfirmOriginalArchiveBinding){throw 'Expected ConfirmOriginalArchiveBinding only!'}
[IO.File]::WriteAllText($ReportPath,'<archiveEvidence schema="1"/>')
[pscustomobject]@{state='original-plan-archive-verified';report=$ReportPath}
'@
[IO.File]::WriteAllText((Join-Path $bDir 'Pruefe-Planarchiv.ps1'),$archStub,[Text.UTF8Encoding]::new($true))
$bruecke=Join-Path $bDir 'Bruecke.ps1'
$relFile2=Join-Path $bDir 'rel2.xml';[IO.File]::WriteAllText($relFile2,'<relations operation="set-parent-reference" referenceId="11111111-1111-1111-1111-111111111111" parentReferenceId="22222222-2222-2222-2222-222222222222"/>',[Text.UTF8Encoding]::new($false))
$null=& $bruecke plan -TargetOperation set-parent-reference -RelationCommandFile $relFile2
$call=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $bDir 'call.json')))
Check ($call.Operation -ceq 'prepare-write-plan' -and $call.TargetOperation -ceq 'set-parent-reference' -and $call.RelationCommandFile -ceq $relFile2) 'Bruecke + C5-Plan forward RelationCommandFile in CloudOriginalWrites'

$null=& $bruecke plan -TargetOperation undo-relations -OriginalSessionToken ('e'*32) -UndoRequestId ('d'*32)
$call=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $bDir 'call.json')))
Check ($call.Operation -ceq 'prepare-write-plan' -and $call.TargetOperation -ceq 'undo-relations' -and $call.OriginalSessionToken -ceq ('e'*32) -and $call.UndoRequestId -ceq ('d'*32)) 'Bruecke + C5-Plan forward undo-relations with OriginalSessionToken'

$null=& $bruecke abgleichen
$call=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $bDir 'call.json')))
Check ($call.Operation -ceq 'compare-write-state') 'Bruecke + C5-Plan support abgleichen in CloudOriginalWrites'

$planDoc=New-Object Xml.XmlDocument;$planDoc.LoadXml('<writePlan schema="1" version="10.1-rc15"/>')
$planDoc.DocumentElement.SetAttribute('projectKey',$bKey);$planDoc.DocumentElement.SetAttribute('projectPath',$bCfg.projectPath);$planDoc.DocumentElement.SetAttribute('projectName',$bCfg.projectName)
$pFile=Join-Path $bDir 'plan.xml';$planDoc.Save($pFile)
$sha=[Security.Cryptography.SHA256]::Create();try{$pHash=[BitConverter]::ToString($sha.ComputeHash([Text.UTF8Encoding]::new($false,$true).GetBytes($planDoc.DocumentElement.OuterXml))).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}
$dummyArch=Join-Path $bDir 'orig.ctv6archive';[IO.File]::WriteAllText($dummyArch,'synthetic')
$null=& $bruecke anwenden $pFile $pHash -ArchivePath $dummyArch
$archCall=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $bDir 'archive-call.json')))
$call=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $bDir 'call.json')))
Check ($archCall.ConfirmOriginalArchiveBinding -eq $true -and !$archCall.ConfirmTestOnly -and $call.Operation -ceq 'apply-write-plan' -and $call.PlanSha256 -ceq $pHash) 'C5-Plan in CloudOriginalWrites invokes Pruefe-Planarchiv with -ConfirmOriginalArchiveBinding and sends apply-write-plan'

# P2-1: In Original mode, pre-supplied -ArchiveEvidenceFile NEVER bypasses Pruefe-Planarchiv.ps1
[IO.File]::Delete((Join-Path $bDir 'archive-call.json'))
$preEv=Join-Path $bSess (([guid]::NewGuid().ToString('N'))+'.archive-evidence.xml')
$preDoc=New-Object Xml.XmlDocument;$preDoc.LoadXml('<archiveEvidence schema="1"/>')
foreach($pair in @(@('projectKey',$bKey),@('projectPath',$bCfg.projectPath),@('projectName',$bCfg.projectName),@('archivePath',$dummyArch),@('referenceIdsVerified','true'),@('attachmentMappingVerified','true'),@('crcVerified','true'))){$preDoc.DocumentElement.SetAttribute($pair[0],$pair[1])}
$preDoc.Save($preEv)
$null=& $bruecke anwenden $pFile $pHash -ArchiveEvidenceFile $preEv
Check (Test-Path -LiteralPath (Join-Path $bDir 'archive-call.json') -PathType Leaf) 'P2-1 Original C5-Plan always runs Pruefe-Planarchiv even when ArchiveEvidenceFile is supplied'
$archCall2=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $bDir 'archive-call.json')))
$call2=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $bDir 'call.json')))
Check ($archCall2.ConfirmOriginalArchiveBinding -eq $true -and $archCall2.ArchivePath -ceq $dummyArch -and $call2.ArchiveEvidenceFile -cne $preEv -and $call2.ArchiveEvidenceFile -ceq $archCall2.ReportPath) 'P2-1 Original C5-Plan forwards fresh Pruefe-Planarchiv report instead of pre-supplied file'

# P1-A + P2-1 (rc3/rc4): Bruecke speichern & save in CloudOriginalWrites ALWAYS re-verify via Pruefe-Planarchiv -ConfirmOriginalArchiveBinding with CheckpointSnapshotFile
$cpOrigFile=Join-Path $bSess 'post-apply.checkpoint.xml';[IO.File]::WriteAllText($cpOrigFile,'<CitaviExchangeData/>')
[IO.File]::Delete((Join-Path $bDir 'archive-call.json'))
$null=& $bruecke speichern $pFile $pHash -ArchivePath $dummyArch -CheckpointSnapshotFile $cpOrigFile
$archCallSave1=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $bDir 'archive-call.json')))
$callSave1=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $bDir 'call.json')))
Check ($archCallSave1.ConfirmOriginalArchiveBinding -eq $true -and !$archCallSave1.ConfirmTestOnly -and $archCallSave1.CheckpointSnapshotFile -ceq $cpOrigFile -and $callSave1.Operation -ceq 'save' -and $callSave1.PlanSha256 -ceq $pHash -and $callSave1.ArchiveEvidenceFile -ceq $archCallSave1.ReportPath) 'P1-A Original Bruecke speichern runs Pruefe-Planarchiv -ConfirmOriginalArchiveBinding with CheckpointSnapshotFile and forwards fresh report'

[IO.File]::Delete((Join-Path $bDir 'archive-call.json'))
$null=& $bruecke speichern $pFile $pHash -ArchiveEvidenceFile $preEv -CheckpointSnapshotFile $cpOrigFile
$archCallSave2=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $bDir 'archive-call.json')))
$callSave2=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $bDir 'call.json')))
Check ($archCallSave2.ConfirmOriginalArchiveBinding -eq $true -and $archCallSave2.ArchivePath -ceq $dummyArch -and $archCallSave2.CheckpointSnapshotFile -ceq $cpOrigFile -and $callSave2.ArchiveEvidenceFile -cne $preEv -and $callSave2.ArchiveEvidenceFile -ceq $archCallSave2.ReportPath) 'P2-1 Original C5-Plan speichern NEVER trusts pre-supplied ArchiveEvidenceFile and re-runs Pruefe-Planarchiv freshly against CheckpointSnapshotFile'

[IO.File]::Delete((Join-Path $bDir 'archive-call.json'))
$null=& $bruecke save -PlanFile $pFile -PlanSha256 $pHash -ArchivePath $dummyArch -CheckpointSnapshotFile $cpOrigFile
$archCallSave3=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $bDir 'archive-call.json')))
$callSave3=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $bDir 'call.json')))
Check ($archCallSave3.ConfirmOriginalArchiveBinding -eq $true -and $archCallSave3.CheckpointSnapshotFile -ceq $cpOrigFile -and $callSave3.Operation -ceq 'save' -and $callSave3.ArchiveEvidenceFile -ceq $archCallSave3.ReportPath) 'P1-A Original Bruecke save with ArchivePath+PlanFile+CheckpointSnapshotFile runs full verifier'

# RC4: Original Bruecke save with -ArchiveEvidenceFile alone ALSO routes through C5-Plan speichern (never bypasses full verifier)
[IO.File]::Delete((Join-Path $bDir 'call.json'))
$failed=$false;try{& $bruecke save -PlanSha256 $pHash -ArchiveEvidenceFile $preEv|Out-Null}catch{$failed=$true}
Check ($failed -and !(Test-Path -LiteralPath (Join-Path $bDir 'call.json'))) 'RC4 Original Bruecke save -ArchiveEvidenceFile alone without PlanFile+CheckpointSnapshotFile rejected before IPC'
[IO.File]::Delete((Join-Path $bDir 'archive-call.json'))
$null=& $bruecke save -PlanFile $pFile -PlanSha256 $pHash -ArchiveEvidenceFile $preEv -CheckpointSnapshotFile $cpOrigFile
$archCallSave4=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $bDir 'archive-call.json')))
$callSave4=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $bDir 'call.json')))
Check ($archCallSave4.ConfirmOriginalArchiveBinding -eq $true -and $archCallSave4.ArchivePath -ceq $dummyArch -and $archCallSave4.CheckpointSnapshotFile -ceq $cpOrigFile -and $callSave4.ArchiveEvidenceFile -cne $preEv -and $callSave4.ArchiveEvidenceFile -ceq $archCallSave4.ReportPath) 'RC4 Original Bruecke save -ArchiveEvidenceFile routes through full Pruefe-Planarchiv freshly'

[IO.File]::Delete((Join-Path $bDir 'call.json'))
$failed=$false;try{& $bruecke speichern $pFile $pHash|Out-Null}catch{$failed=$true}
Check ($failed -and !(Test-Path -LiteralPath (Join-Path $bDir 'call.json'))) 'P2-1 Original Bruecke speichern without ArchivePath or ArchiveEvidenceFile rejected before IPC'

# P2-1 (counter-review #47/#48): speichern with archive verification REQUIRES existing -CheckpointSnapshotFile
$failed=$false;try{& $bruecke speichern $pFile $pHash -ArchivePath $dummyArch|Out-Null}catch{$failed=$true}
Check ($failed -and !(Test-Path -LiteralPath (Join-Path $bDir 'call.json'))) 'P2-1 Original Bruecke speichern with -ArchivePath without -CheckpointSnapshotFile rejected before IPC'
$failed=$false;try{& $bruecke speichern $pFile $pHash -ArchiveEvidenceFile $preEv|Out-Null}catch{$failed=$true}
Check ($failed -and !(Test-Path -LiteralPath (Join-Path $bDir 'call.json'))) 'P2-1 Original Bruecke speichern with -ArchiveEvidenceFile without -CheckpointSnapshotFile rejected before IPC'
$failed=$false;try{& $bruecke speichern $pFile $pHash -ArchivePath $dummyArch -CheckpointSnapshotFile (Join-Path $bSess 'missing-checkpoint.xml')|Out-Null}catch{$failed=$true}
Check ($failed -and !(Test-Path -LiteralPath (Join-Path $bDir 'call.json'))) 'P2-1 Original Bruecke speichern with missing -CheckpointSnapshotFile rejected before IPC'

[IO.File]::WriteAllText((Join-Path $bDir 'archive-denied'),'1')
$failed=$false;try{& $bruecke speichern $pFile $pHash -ArchiveEvidenceFile $preEv -CheckpointSnapshotFile $cpOrigFile|Out-Null}catch{$failed=$true}
Check ($failed -and !(Test-Path -LiteralPath (Join-Path $bDir 'call.json'))) 'P1-A Original Bruecke speichern aborts before IPC when Pruefe-Planarchiv rejects stale/invalid archive'
[IO.File]::Delete((Join-Path $bDir 'archive-denied'))

$failed=$false;try{& $bruecke restore -OriginalSessionToken ('e'*32) -OriginalRequestId ('d'*32) -RelationCommandFile $relFile2|Out-Null}catch{$failed=$true}
Check $failed 'Bruecke restore rejects RelationCommandFile parameter'

# P3-2: Bruecke.ps1 and C5-Plan.ps1 reject CloudOriginalWrites when cloudTestProjectConfirmed is true or non-bool
$savedOrigSettings=[IO.File]::ReadAllText($bc.Settings)
try{
 foreach($badFlag in @($true,'false')){
  $mut=ConvertFrom-Json $savedOrigSettings;$mut.cloudTestProjectConfirmed=$badFlag
  [IO.File]::WriteAllText($bc.Settings,($mut|ConvertTo-Json),[Text.UTF8Encoding]::new($true))
  $failed=$false;try{& $bruecke abgleichen|Out-Null}catch{$failed=$true}
  Check $failed ('P3-2 Bruecke rejects CloudOriginalWrites with cloudTestProjectConfirmed='+$badFlag)
  $failed=$false;try{& (Join-Path $bDir 'C5-Plan.ps1') -Action abgleichen -SessionToken $bTok -ProjectKey $bKey|Out-Null}catch{$failed=$true}
  Check $failed ('P3-2 C5-Plan rejects CloudOriginalWrites with cloudTestProjectConfirmed='+$badFlag)
 }
}finally{[IO.File]::WriteAllText($bc.Settings,$savedOrigSettings,[Text.UTF8Encoding]::new($true))}

'RESULT '+$script:n+' C5 Original-mode gate, archive-binding and relation-client checks; synthetic only, no real Original configured'
