[CmdletBinding()]
param([Parameter(Mandatory)][string]$TestDirectory,
 [ValidateSet('All','Completion','Guards','RestartMismatch')][string]$Group='All')
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $TestDirectory){throw 'Neues Testverzeichnis erforderlich.'};[void][IO.Directory]::CreateDirectory($TestDirectory)
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'));$runner=Join-Path $repo 'scripts\C5-Matrix.ps1';$prep=Join-Path $repo 'scripts\Prepare-C5Matrix.ps1';$script:n=0;$script:index=0
function Check([bool]$ok,[string]$label){if(!$ok){throw ('FAIL '+$label)};$script:n++;'PASS C5 workflow '+$label}
# Import only known synthetic fixture functions, never execute another test suite.
$tokens=$null;$errors=$null;$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'C5MatrixPreparation.Tests.ps1'),[ref]$tokens,[ref]$errors)
foreach($name in @('Fixture','WriteXml','SnapshotPath')){$f=$ast.FindAll({param($x)$x -is [Management.Automation.Language.FunctionDefinitionAst] -and $x.Name -ceq $name},$true);if($f.Count -ne 1){throw 'Fixturefunktion nicht eindeutig.'};. ([scriptblock]::Create($f[0].Extent.Text))}
$stub=@'
param([string]$Action,[string]$Operation,[string]$SessionToken,[string]$ProjectKey,[string]$TargetOperation,[string]$ChangesFile,[string]$PersonCommandFile,[string]$CategoryCommandFile,[string]$RecordFile,[string]$PlanFile,[string]$PlanSha256,[string]$ArchivePath,[string]$ArchiveEvidenceFile,[string]$UndoRequestId,[string]$OriginalSessionToken,[int]$TimeoutSeconds)
$ErrorActionPreference='Stop';$op=if($Action){$Action}else{$Operation};$config=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'local-settings.json')))
$call=@{operation=$op;session=$SessionToken;key=$ProjectKey;target=$TargetOperation;categoryFile=$CategoryCommandFile;undoId=$UndoRequestId;origin=$OriginalSessionToken;archive=$ArchivePath;archiveEvidence=$ArchiveEvidenceFile;planFile=$PlanFile;planHash=$PlanSha256};[IO.File]::AppendAllText((Join-Path $PSScriptRoot 'calls.ndjson'),(($call|ConvertTo-Json -Compress)+"`n"))
$mode=if(Test-Path -LiteralPath (Join-Path $PSScriptRoot 'mode.txt')){[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'mode.txt'))}else{''}
$id=[guid]::NewGuid().ToString('N');if($mode -ceq 'repeat-id'){$id='f'*32}
$session=Join-Path $config.bridgeRoot $SessionToken;[void][IO.Directory]::CreateDirectory($session)
$r=New-Object Xml.XmlDocument;$r.LoadXml('<result ok="true" readScope="cloud-sdk-cache" remoteVerified="false"/>')
foreach($pair in @(@('requestId',$id),@('session',$SessionToken),@('projectKey',$ProjectKey),@('projectPath',$config.projectPath))){$r.DocumentElement.SetAttribute($pair[0],$pair[1])}
$modelPath=Join-Path $PSScriptRoot 'model.xml';$model=New-Object Xml.XmlDocument;$model.Load($modelPath)
function SaveModel {$model.Save($modelPath)}
function CheckboxOff {[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'checkbox.txt'),'false')}
if($op -ceq 'status'){
 foreach($pair in @(@('name',$config.projectName),@('type','DesktopCloud'),@('total',$model.SelectNodes('/CitaviExchangeData/References/Reference').Count.ToString()),@('dirty','False'),@('permanentSaveBlocked','false'),@('writes',[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'checkbox.txt'))))){$r.DocumentElement.SetAttribute($pair[0],$pair[1])}
 if($mode -cin @('initial-binding','restart-comparison','initial-binding-wrong-reason','initial-binding-write-allowed-true')){
  $e=$r.CreateElement('cloudReadiness');$checked=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'checkbox.txt'));$e.SetAttribute('writeCheckbox',$checked)
  if($mode -ceq 'initial-binding'){
   $e.SetAttribute('writeAllowed','False');$e.SetAttribute('writeBlockReason',$(if($checked -ieq 'true'){'cloud-safety-initial-plan-binding'}else{'write-checkbox-unchecked'}))
  }elseif($mode -ceq 'initial-binding-wrong-reason'){
   $e.SetAttribute('writeAllowed','False');$e.SetAttribute('writeBlockReason','cloud-safety-comparison-required')
  }elseif($mode -ceq 'initial-binding-write-allowed-true'){
   $e.SetAttribute('writeAllowed','True');$e.SetAttribute('writeBlockReason','')
  }else{
   $e.SetAttribute('writeAllowed','False');$e.SetAttribute('writeBlockReason','cloud-safety-comparison-required')
  }
  [void]$r.DocumentElement.AppendChild($e)
  $r.DocumentElement.SetAttribute('writes','False');$r.DocumentElement.SetAttribute('comparisonRequired','true');$r.DocumentElement.SetAttribute('safetyPlanId','');$r.DocumentElement.SetAttribute('initialPlanBinding',$(if($mode -ceq 'restart-comparison'){'false'}else{'true'}))
 }
 if($mode -ceq 'resume-with-compare'){$r.DocumentElement.SetAttribute('comparisonRequired','true');$r.DocumentElement.SetAttribute('safetyPlanId','plan123')}
 if($mode -ceq 'status-fail-closed'){throw 'Die gebundene Brueckensitzung ist geschlossen (state=closed).'}
 if($mode -ceq 'foreign-key'){$r.DocumentElement.SetAttribute('projectKey','foreign')};if($mode -ceq 'other-session'){$r.DocumentElement.SetAttribute('session',('e'*32))};if($mode -ceq 'permanent-block'){$r.DocumentElement.SetAttribute('permanentSaveBlocked','true')}
}elseif($op -ceq 'plan'){
 if($mode -ceq 'plan-refused'){
  [IO.File]::WriteAllText((Join-Path $session ($id+'.claimed.xml')),'<command operation="prepare-write-plan" session="'+$SessionToken+'"/>')
  [IO.File]::WriteAllText((Join-Path $session ($id+'.response.xml')),'<result ok="false" session="'+$SessionToken+'" projectKey="'+$ProjectKey+'" projectPath="'+$config.projectPath+'" permanentSaveBlocked="false"><error>CitationKey deaktiviert</error></result>')
  throw ('Auftrag fehlgeschlagen; Auftrag='+$id+'; Fehler=CitationKey deaktiviert')
 }
 $plan=New-Object Xml.XmlDocument;$plan.PreserveWhitespace=$true;$plan.LoadXml('<writePlan schema="1" version="10.1-rc15"><before/><command/></writePlan>');$p=$plan.DocumentElement
 foreach($pair in @(@('id',[guid]::NewGuid().ToString('N')),@('projectKey',$ProjectKey),@('projectPath',$config.projectPath),@('projectName',$config.projectName),@('createdUtc',[DateTime]::UtcNow.ToString('o')),@('originSession',$SessionToken),@('preparationRequestId',$id),@('sdkSaveDuringApply',$(if($TargetOperation -ceq 'import-record'){'true'}else{'false'})))){$p.SetAttribute($pair[0],$pair[1])};[void]$p.SelectSingleNode('before').AppendChild($plan.ImportNode($model.DocumentElement,$true))
 $c=$p.SelectSingleNode('command');$c.SetAttribute('operation',$TargetOperation);$c.SetAttribute('requestId',[guid]::NewGuid().ToString('N'));if($UndoRequestId){$c.SetAttribute('undoRequestId',$UndoRequestId);$c.SetAttribute('originalSessionToken',$OriginalSessionToken)}
 if($CategoryCommandFile){$payload=New-Object Xml.XmlDocument;$payload.Load($CategoryCommandFile);foreach($node in $payload.DocumentElement.SelectNodes('*')){[void]$c.AppendChild($plan.ImportNode($node,$true))}}
 $file=Join-Path $session ($id+'.write-plan.xml');[IO.File]::WriteAllText($file,$plan.OuterXml,[Text.UTF8Encoding]::new($false));$sha=[Security.Cryptography.SHA256]::Create();try{$hash=[BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($p.OuterXml))).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}
 $r.DocumentElement.SetAttribute('planFile',$file);$r.DocumentElement.SetAttribute('planSha256',$hash);CheckboxOff
}elseif($op -ceq 'anwenden'){
 $plan=New-Object Xml.XmlDocument;$plan.Load($PlanFile);$c=$plan.SelectSingleNode('/writePlan/command')
 [IO.File]::AppendAllText((Join-Path $PSScriptRoot 'apply.log'),$c.GetAttribute('requestId')+"`n")
 if($mode -ceq 'apply-timeout'){throw 'synthetic timeout AFTER possible SDK attempt; foreign text stays data'}
 if($c.GetAttribute('operation') -ceq 'create-category-paths'){
  foreach($section in @('Categories','CategoryCategories','ReferenceCategories')){if(!$model.SelectSingleNode('/CitaviExchangeData/'+$section)){[void]$model.DocumentElement.AppendChild($model.CreateElement($section))}}
  foreach($pair in @(@('30000000-0000-0000-0000-000000000001',$config.categoryRootName),@([guid]::NewGuid().ToString('D'),$c.SelectSingleNode('path/segment').InnerText),@('30000000-0000-0000-0000-000000000003','Existing'))){$cat=$model.CreateElement('Category');$cat.SetAttribute('id',$pair[0]);$name=$model.CreateElement('Name');$name.InnerText=$pair[1];[void]$cat.AppendChild($name);[void]$model.SelectSingleNode('/CitaviExchangeData/Categories').AppendChild($cat)}
  $leaf=$model.SelectSingleNode('/CitaviExchangeData/Categories/Category[2]').GetAttribute('id');$link=$model.CreateElement('OnetoN');$link.InnerText='30000000-0000-0000-0000-000000000001;'+$leaf+';30000000-0000-0000-0000-000000000003';[void]$model.SelectSingleNode('/CitaviExchangeData/CategoryCategories').AppendChild($link)
  $link=$model.CreateElement('OnetoN');$link.InnerText='10000000-0000-0000-0000-000000000001;30000000-0000-0000-0000-000000000003;30000000-0000-0000-0000-000000000001';[void]$model.SelectSingleNode('/CitaviExchangeData/ReferenceCategories').AppendChild($link);SaveModel
 }elseif($c.GetAttribute('operation') -ceq 'assign-categories'){
  $a=$c.SelectSingleNode('assignment');$link=$model.CreateElement('OnetoN');$link.InnerText=$a.GetAttribute('id')+';'+$a.SelectSingleNode('category').GetAttribute('id');[void]$model.SelectSingleNode('/CitaviExchangeData/ReferenceCategories').AppendChild($link);SaveModel
 }elseif($c.GetAttribute('operation') -ceq 'rename-categories'){
  $a=$c.SelectSingleNode('rename');$model.SelectSingleNode('/CitaviExchangeData/Categories/Category[@id="'+$a.GetAttribute('id')+'"]/Name').InnerText=$a.GetAttribute('newName');SaveModel
 }elseif($c.GetAttribute('operation') -ceq 'import-record'){$reference=$model.CreateElement('Reference');$reference.SetAttribute('id',[guid]::NewGuid().ToString('D'));[void]$model.SelectSingleNode('/CitaviExchangeData/References').AppendChild($reference);SaveModel}
 if($c.GetAttribute('operation') -ceq 'import-record'){$r.DocumentElement.SetAttribute('state','plan-completed-sdk-upload-saved-final-save-required');$r.DocumentElement.SetAttribute('sdkUploadSaveCount','1')}else{$r.DocumentElement.SetAttribute('state','plan-completed-sdk-not-saved')}
 $cpPath=Join-Path $session ($id+'.plan-checkpoint.xml');$model.Save($cpPath);$r.DocumentElement.SetAttribute('checkpointFile',$cpPath)
 $r.DocumentElement.SetAttribute('nativeRequestId',$c.GetAttribute('requestId'));$r.DocumentElement.SetAttribute('planSha256',$PlanSha256);CheckboxOff
}elseif($op -ceq 'save'){
 [IO.File]::AppendAllText((Join-Path $PSScriptRoot 'save.log'),$PlanSha256+"`n");if($mode -ceq 'save-timeout'){throw 'synthetic save timeout'};$r.DocumentElement.SetAttribute('saved','true');CheckboxOff
}elseif($op -ceq 'snapshot'){
 if($mode -ceq 'missing-category'){$node=$model.SelectSingleNode('/CitaviExchangeData/Categories/Category[2]');[void]$node.ParentNode.RemoveChild($node)}
 $file=Join-Path $session ($id+'.snapshot.xml');$model.Save($file);$r.DocumentElement.SetAttribute('file',$file)
}elseif($op -ceq 'abgleichen'){if($mode -ceq 'comparison-mismatch'){throw 'synthetic checkpoint mismatch'};$r.DocumentElement.SetAttribute('state','stored-plan-checkpoint-matched')}
else{throw ('Unexpected simulated operation '+$op)}
if($mode -cne 'missing-response'){$out=$r.OuterXml;if($mode -ceq 'response-mismatch'){$out=$out.Replace('synthetic-key','different-key')};[IO.File]::WriteAllText((Join-Path $session ($id+'.response.xml')),$out,[Text.UTF8Encoding]::new($false))}
$r.OuterXml
'@
$defaultArchStub=@'
param([string]$ArchivePath,[string]$PlanFile,[string]$CheckpointSnapshotFile,[string]$RuntimeDirectory,[string]$ReportPath,[switch]$ConfirmTestOnly)
if(Test-Path -LiteralPath (Join-Path $PSScriptRoot 'fail-archive')){throw 'Synthetic offline archive proof failure'}
@{ArchivePath=$ArchivePath;PlanFile=$PlanFile;CheckpointSnapshotFile=$CheckpointSnapshotFile;RuntimeDirectory=$RuntimeDirectory;ReportPath=$ReportPath;ConfirmTestOnly=[bool]$ConfirmTestOnly}|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $PSScriptRoot 'archive-call.json') -Encoding UTF8
[IO.File]::WriteAllText($ReportPath,'<archiveEvidence schema="1"/>')
[pscustomobject]@{state='test-plan-archive-verified';report=$ReportPath}
'@
function NewFixture {
 $f=Fixture;$path=Join-Path $f.RuntimeDirectory 'local-settings.json';$config=ConvertFrom-Json ([IO.File]::ReadAllText($path));$config|Add-Member NoteProperty categoryRootName 'Synthetic Chapters';[IO.File]::WriteAllText($path,($config|ConvertTo-Json),[Text.UTF8Encoding]::new($true))
 [IO.File]::Copy((SnapshotPath $f),(Join-Path $f.RuntimeDirectory 'model.xml'));$p=& $prep @f
 foreach($entry in @('Invoke-CitaviBridge.ps1','C5-Plan.ps1')){[IO.File]::WriteAllText((Join-Path $f.RuntimeDirectory $entry),$stub,[Text.UTF8Encoding]::new($true))}
 [IO.File]::WriteAllText((Join-Path $f.RuntimeDirectory 'Pruefe-Planarchiv.ps1'),$defaultArchStub,[Text.UTF8Encoding]::new($true))
 [IO.File]::WriteAllText((Join-Path $f.RuntimeDirectory 'checkbox.txt'),'false');$archive=Join-Path $f.RuntimeDirectory 'backup.ctv6archive';[IO.File]::WriteAllText($archive,'SYNTHETIC POLICY BYTES; real ZIP/SQLite checker covered in C5ArchiveProof.Tests.ps1')
 return @{runtime=$f.RuntimeDirectory;hash=(Get-FileHash -LiteralPath $p.data.manifest -Algorithm SHA256).Hash.ToLowerInvariant();archive=$archive}
}
function Calls($f,[string]$op=''){if(!(Test-Path -LiteralPath (Join-Path $f.runtime 'calls.ndjson'))){return @()};$rows=@([IO.File]::ReadAllLines((Join-Path $f.runtime 'calls.ndjson'))|ForEach-Object {ConvertFrom-Json $_});if($op){$rows=@($rows|Where-Object {$_.operation -ceq $op})};return $rows}
function Step($f,[string]$action,[hashtable]$extra=@{}){
 if($action -iin @('Apply','Save')){[IO.File]::WriteAllText((Join-Path $f.runtime 'checkbox.txt'),'true')}
 & $runner -RuntimeDirectory $f.runtime -ManifestSha256 $f.hash -Action $action -ConfirmSyntheticC5Run @extra
}
function Reject($f,[scriptblock]$act,[string]$label){$count=@(Calls $f).Count;$bad=$false;try{& $act|Out-Null}catch{$bad=$true};Check ($bad -and @(Calls $f).Count -eq $count) ($label+' before IPC')}
function Mode($f,[string]$value){[IO.File]::WriteAllText((Join-Path $f.runtime 'mode.txt'),$value)}
function Observe($f,$current){
 if(!$current){$current=Step $f Inspect}
 Step $f Observe @{ObservationOutcome='matched';ObservedPlanSha256=$current.data.plan.sha256;Observation='Synthetic operator report only; not independently validated';ObservedAtUtc=[DateTime]::UtcNow.ToString('o')}
}
function Forward($f){$r=Step $f plan;$hash=$r.data.plan.sha256;$native=$r.data.plan.nativeRequestId;$r=Step $f Apply @{ApprovedPlanSha256=$hash;ArchivePath=$f.archive};$saveExtra=if($r.control.case -ceq 'pdf-import'){@{ArchivePath=$f.archive}}else{@{}};$r=Step $f Save $saveExtra;$r=Observe $f $r;return @{view=$r;native=$native}}
function CompleteCases($f){for($i=0;$i -lt 9;$i++){$result=Forward $f;if($i -lt 5){$r=Step $f Plan;$r=Step $f Apply @{ApprovedPlanSha256=$r.data.plan.sha256;ArchivePath=$f.archive};$r=Step $f Save;$r=Observe $f $r}}}
if($Group -in 'All','Completion'){
$f=NewFixture;$view=& $runner -RuntimeDirectory $f.runtime
Check ($view.control.state -ceq 'awaiting-plan' -and @(Calls $f).Count -eq 0 -and !(Test-Path -LiteralPath (Join-Path $f.runtime 'C5-Eingaben\C5-Lauf'))) 'Inspect creates no state and publishes no request'
Reject $f {& $runner -RuntimeDirectory $f.runtime -ManifestSha256 $f.hash -Action Plan} 'explicit run flag required'
Reject $f {& $runner -RuntimeDirectory $f.runtime -ManifestSha256 ('0'*64) -Action Plan -ConfirmSyntheticC5Run} 'wrong input manifest hash'
$view=Step $f pLaN;Check ($view.control.state -ceq 'planned' -and $view.data.plan.sha256.Length -eq 64 -and @(Calls $f 'anwenden').Count -eq 0 -and @(Calls $f 'save').Count -eq 0) 'case-insensitive Plan only reads and returns reviewable plan'
$hash=$view.data.plan.sha256;Reject $f {Step $f Apply @{ApprovedPlanSha256=('0'*64);ArchivePath=$f.archive}} 'explicit approved plan hash required'
Reject $f {Step $f Apply @{ApprovedPlanSha256=$hash;ArchivePath=(Join-Path $f.runtime 'missing')}} 'existing archive required'
[IO.File]::WriteAllText((Join-Path $f.runtime 'checkbox.txt'),'false');$view=& $runner -RuntimeDirectory $f.runtime -ManifestSha256 $f.hash -Action Apply -ApprovedPlanSha256 $hash -ArchivePath $f.archive -ConfirmSyntheticC5Run
Check ($view.control.state -ceq 'planned' -and !$view.control.pending -and @(Calls $f 'anwenden').Count -eq 0 -and !$view.control.projectMutationAttempted) 'unchecked permission pauses before write without consuming or retrying the plan'
Mode $f 'restart-comparison';$blocked=Step $f Apply @{ApprovedPlanSha256=$hash;ArchivePath=$f.archive};Check ($blocked.control.state -ceq 'planned' -and @(Calls $f 'anwenden').Count -eq 0) 'old checkpoint cannot use first plan binding'
Mode $f 'initial-binding-wrong-reason';$blocked=Step $f Apply @{ApprovedPlanSha256=$hash;ArchivePath=$f.archive};Check ($blocked.control.state -ceq 'planned' -and @(Calls $f 'anwenden').Count -eq 0) 'P1-1 initial binding rejects cloud-safety-comparison-required'
Mode $f 'initial-binding-write-allowed-true';$blocked=Step $f Apply @{ApprovedPlanSha256=$hash;ArchivePath=$f.archive};Check ($blocked.control.state -ceq 'planned' -and @(Calls $f 'anwenden').Count -eq 0) 'P1-1 initial binding rejects legacy writeAllowed=True without explicit binding reason'
Mode $f 'initial-binding';$view=Step $f Apply @{ApprovedPlanSha256=$hash;ArchivePath=$f.archive};Mode $f '';Check ($view.control.state -ceq 'awaiting-save' -and @(Calls $f 'anwenden').Count -eq 1 -and @(Calls $f 'save').Count -eq 0) 'one apply never implicitly saves'
Reject $f {Step $f Apply @{ApprovedPlanSha256=$hash;ArchivePath=$f.archive}} 'second apply forbidden'
[IO.File]::WriteAllText((Join-Path $f.runtime 'checkbox.txt'),'false');$paused=& $runner -RuntimeDirectory $f.runtime -ManifestSha256 $f.hash -Action Save -ConfirmSyntheticC5Run;Check ($paused.control.state -ceq 'awaiting-save' -and !$paused.control.pending -and @(Calls $f 'save').Count -eq 0) 'unchecked save pauses before consuming its save ticket'
$view=Step $f Save;Check ($view.control.state -ceq 'awaiting-observation' -and @(Calls $f 'save').Count -eq 1) 'separate Save once then actual web observation required'
Reject $f {Step $f Save} 'second save forbidden'
Reject $f {Step $f Observe @{Observation='';ObservedAtUtc=[DateTime]::UtcNow.ToString('o')}} 'empty observation'
Reject $f {Step $f Observe @{Observation='synthetic';ObservedAtUtc=[DateTime]::UtcNow.AddHours(1).ToString('o')}} 'future observation time'
Reject $f {Step $f Observe @{Observation='synthetic';ObservedAtUtc='2000-01-01T00:00:00Z'}} 'observation before save'
foreach($outcome in @('missing','different','not-checked')){
 $negative=Step $f Observe @{ObservationOutcome=$outcome;ObservedPlanSha256=$hash;Observation='Synthetic negative observation';ObservedAtUtc=[DateTime]::UtcNow.ToString('o')}
 Check ($negative.control.state -ceq 'awaiting-observation' -and $negative.control.direction -ceq 'forward') ('negative observation stops progression '+$outcome)
}
$view=Observe $f;Check ($view.control.direction -ceq 'undo' -and $view.control.state -ceq 'awaiting-plan' -and $view.data.observations[0].source -ceq 'operator-reported-unreviewed' -and !$view.control.remoteVerified -and !$view.control.independentVerificationComplete) 'operator statement remains data and does not become server verification'
$r=Step $f Plan;$call=(Calls $f 'plan')[-1];Check ($call.target -ceq 'undo' -and $call.undoId -cmatch '^[a-f0-9]{32}$' -and $call.origin -ceq ('b'*32)) 'undo derives exact origin and native journal ID'
$r=Step $f Apply @{ApprovedPlanSha256=$r.data.plan.sha256;ArchivePath=$f.archive};$r=Step $f Save;$view=Observe $f;Check ($view.control.case -ceq 'citation-key' -and $view.control.direction -ceq 'forward') 'next case only after separate undo save and observation'
for($i=1;$i -lt 9;$i++){
 if($i -eq 8){
  # P2-2 (rc3): pdf-import (N -> N+1) Save requires fresh post-apply archive and passes ArchiveEvidenceFile verified against checkpointFile
  $r=Step $f Plan;$impHash=$r.data.plan.sha256
  $r=Step $f Apply @{ApprovedPlanSha256=$impHash;ArchivePath=$f.archive}
  Check ($r.control.case -ceq 'pdf-import' -and $r.control.state -ceq 'awaiting-save' -and ![string]::IsNullOrWhiteSpace($r.data.plan.checkpointFile) -and (Test-Path -LiteralPath $r.data.plan.checkpointFile -PathType Leaf)) 'P2-2 Apply records checkpointFile on activePlan'
  $impCp=$r.data.plan.checkpointFile
  Reject $f {Step $f Save} 'P2-2 Save after pdf-import without fresh post-apply archive rejected'
  $afterReject=& $runner -RuntimeDirectory $f.runtime
  Check ($afterReject.control.state -ceq 'awaiting-save' -and !$afterReject.control.pending) 'P2-2 rejected pdf-import Save keeps awaiting-save without pending'
  $postArch=Join-Path $f.runtime 'post-import.ctv6archive';[IO.File]::WriteAllText($postArch,'SYNTHETIC POST-IMPORT ARCHIVE')
  $r=Step $f Save @{ArchivePath=$postArch}
  $saveCall=(Calls $f 'save')[-1]
  $archCall=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $f.runtime 'archive-call.json')))
  Check ($r.control.state -ceq 'awaiting-observation' -and $archCall.ArchivePath -ceq $postArch -and $archCall.CheckpointSnapshotFile -ceq $impCp -and $archCall.ConfirmTestOnly -eq $true -and $saveCall.archiveEvidence -ceq $archCall.ReportPath) 'P2-2 pdf-import Save verifies fresh archive against checkpointFile and forwards ArchiveEvidenceFile'
  $view=Observe $f
  continue
 }
 $result=Forward $f;$view=$result.view
 if($i -lt 5){$r=Step $f Plan;$call=(Calls $f 'plan')[-1];$expected=if($i -eq 1){'undo'}else{'undo-persons'};Check ($call.target -ceq $expected -and $call.undoId -ceq $result.native) ('native undo provenance for case '+$i);$r=Step $f Apply @{ApprovedPlanSha256=$r.data.plan.sha256;ArchivePath=$f.archive};$r=Step $f Save;$view=Observe $f}
 if($i -eq 6){$call=@(Calls $f 'plan'|Where-Object {$_.target -ceq 'assign-categories'})[-1];$d=[xml]([IO.File]::ReadAllText($call.categoryFile));$model=[xml]([IO.File]::ReadAllText((Join-Path $f.runtime 'model.xml')));$leaf=$model.SelectSingleNode('/CitaviExchangeData/Categories/Category[2]').GetAttribute('id');Check ($d.assignments.assignment.category.id -ceq $leaf -and $d.assignments.assignment.expectedCategories -ceq '30000000-0000-0000-0000-000000000003,30000000-0000-0000-0000-000000000001') 'fresh category ID resolved and existing assignment precondition preserved'}
 if($i -eq 7){$call=@(Calls $f 'plan'|Where-Object {$_.target -ceq 'rename-categories'})[-1];$d=[xml]([IO.File]::ReadAllText($call.categoryFile));Check ($d.renames.rename.expectedName -like '*C5 Matrix*' -and $d.renames.rename.newName.EndsWith(' geprueft')) 'rename has fresh exact category name and ID'}
}
Check ($view.control.state -ceq 'awaiting-restart-comparison' -and $view.data.completed.Count -eq 9 -and $view.data.observations.Count -eq 17 -and @(Calls $f 'anwenden').Count -eq 14 -and @(Calls $f 'save').Count -eq 14 -and !$view.control.gatePassed) 'all nine forward cases and five undos recorded without claiming a gate pass'
Check (@(Calls $f|Where-Object {$_.key -cne 'synthetic-key' -or $_.session -cne ('b'*32)}).Count -eq 0) 'every request explicitly pins session and key without following a pointer'
Reject $f {Step $f RestartCompare @{NewSessionToken=('b'*32)}} 'same session is not a restart'
$view=Step $f RestartCompare @{NewSessionToken=('d'*32)};Check ($view.control.state -ceq 'workflow-recorded-unreviewed' -and $view.data.session -ceq ('d'*32) -and @(Calls $f 'abgleichen').Count -eq 1 -and !$view.control.gatePassed -and !$view.control.remoteVerified) 'explicit new session uses stored checkpoint and final result stays unreviewed'
Reject $f {Step $f Plan} 'completed workflow cannot start another mutation'
$calls=@(Calls $f).Count;$before=@(Get-ChildItem -LiteralPath (Join-Path $f.runtime 'C5-Eingaben\C5-Lauf') -File|ForEach-Object {(Get-FileHash -LiteralPath $_.FullName).Hash});$view=& $runner -RuntimeDirectory $f.runtime;$after=@(Get-ChildItem -LiteralPath (Join-Path $f.runtime 'C5-Eingaben\C5-Lauf') -File|ForEach-Object {(Get-FileHash -LiteralPath $_.FullName).Hash});Check (@(Calls $f).Count -eq $calls -and @((Compare-Object $before $after)).Count -eq 0) 'Inspect leaves all ledger bytes and request count unchanged'
}
if($Group -in 'All','Guards'){
$f=NewFixture;Mode $f 'apply-timeout';$view=Step $f Plan;$failed=$false;try{Step $f Apply @{ApprovedPlanSha256=$view.data.plan.sha256;ArchivePath=$f.archive}|Out-Null}catch{$failed=$true};$view=& $runner -RuntimeDirectory $f.runtime
Check ($failed -and $view.control.state -ceq 'stopped-failed-or-unknown' -and $view.control.pending -and $view.control.projectMutationAttempted -and @(Calls $f 'anwenden').Count -eq 1 -and @(Calls $f 'save').Count -eq 0) 'unknown apply persists hold before dispatch and never saves'
Reject $f {Step $f Apply @{ApprovedPlanSha256=$view.data.plan.sha256;ArchivePath=$f.archive}} 'unknown apply cannot be retried'
Check ($view.data.error.message -like '*foreign text*' -and $view.control.hint -notlike '*foreign text*') 'foreign error remains data outside fixed control hint'
$f=NewFixture;$view=Step $f Plan;$view=Step $f Apply @{ApprovedPlanSha256=$view.data.plan.sha256;ArchivePath=$f.archive};Mode $f 'save-timeout';$bad=$false;try{Step $f Save|Out-Null}catch{$bad=$true};$view=& $runner -RuntimeDirectory $f.runtime;Check ($bad -and $view.control.pending -and @(Calls $f 'save').Count -eq 1) 'unknown save remains pending honestly';Reject $f {Step $f Save} 'unknown save cannot be retried'
foreach($mode in @('foreign-key','other-session','permanent-block','repeat-id','missing-response','response-mismatch')){$f=NewFixture;Mode $f $mode;$bad=$false;try{Step $f Plan|Out-Null}catch{$bad=$true};Check ($bad -and @(Calls $f 'anwenden').Count -eq 0 -and @(Calls $f 'save').Count -eq 0) ($mode+' stops before mutation')}
$f=NewFixture;$r=Step $f Plan;$d=[xml]([IO.File]::ReadAllText($r.data.plan.file));$d.writePlan.SetAttribute('projectKey','foreign');WriteXml $d $r.data.plan.file;Reject $f {Step $f Apply @{ApprovedPlanSha256=$r.data.plan.sha256;ArchivePath=$f.archive}} 'changed SDK plan content'
$f=NewFixture;$r=Step $f Plan;$events=Join-Path $f.runtime 'C5-Eingaben\C5-Lauf';$path=Join-Path $events 'event-0000.json';[IO.File]::AppendAllText($path,' ');Reject $f {Step $f Apply @{ApprovedPlanSha256=$r.data.plan.sha256;ArchivePath=$f.archive}} 'changed ledger chain'
$f=NewFixture;$r=Step $f Plan;[IO.File]::AppendAllText($r.data.lastResponse.file,' ');Reject $f {Step $f Apply @{ApprovedPlanSha256=$r.data.plan.sha256;ArchivePath=$f.archive}} 'changed original response evidence'
$f=NewFixture;$r=Step $f Plan;$events=Join-Path $f.runtime 'C5-Eingaben\C5-Lauf';$pointer=Join-Path $events 'latest.txt';$parts=[IO.File]::ReadAllText($pointer).Split('|');$last=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $events ('event-{0:D4}.json' -f [int]$parts[0]))));$last.sequence++;$last.previousSha256=$parts[1];$last.completedResponseId='';$last.state.pending=$true;$last.state.lastOperation='anwenden';$last.state.mutationAttempted=$true;$bytes=[Text.Encoding]::UTF8.GetBytes(($last|ConvertTo-Json -Depth 16));$file=Join-Path $events ('event-{0:D4}.json' -f $last.sequence);[IO.File]::WriteAllBytes($file,$bytes);$sha=(Get-FileHash -LiteralPath $file).Hash.ToLowerInvariant();[IO.File]::WriteAllText($pointer,($last.sequence.ToString()+'|'+$sha));$view=& $runner -RuntimeDirectory $f.runtime
Check ($view.control.pending -and $view.control.hint -like '*nicht wiederholen*' -and @(Calls $f 'anwenden').Count -eq 0) 'simulated interruption after durable intent stays pending without a fake response'
Reject $f {Step $f Apply @{ApprovedPlanSha256=$r.data.plan.sha256;ArchivePath=$f.archive}} 'persisted interrupted write cannot be resent'
$f=NewFixture;$r=Step $f Plan;$path=Join-Path $f.runtime 'C5-Eingaben\Matrix.json';[IO.File]::AppendAllText($path,' ');Reject $f {Step $f Apply @{ApprovedPlanSha256=$r.data.plan.sha256;ArchivePath=$f.archive}} 'changed package after planning'
$f=NewFixture;for($i=0;$i -lt 6;$i++){$result=Forward $f;if($i -lt 5){$r=Step $f Plan;$r=Step $f Apply @{ApprovedPlanSha256=$r.data.plan.sha256;ArchivePath=$f.archive};$r=Step $f Save;$r=Observe $f}};Mode $f 'missing-category';$plans=@(Calls $f 'plan').Count;$bad=$false;try{Step $f Plan|Out-Null}catch{$bad=$true};$catView=& $runner -RuntimeDirectory $f.runtime;Check ($bad -and !$catView.control.pending -and @(Calls $f 'plan').Count -eq $plans -and @(Calls $f 'snapshot').Count -eq 1) 'missing fresh category finishes snapshot before parsing and stops before publishing an assignment plan'
# B-P1-2: Mid-workflow ResumeSession (active phases, planned resets to awaiting-plan, comparisonRequired+safetyPlanId calls abgleichen, recovery from closed-manifest status stop)
$f=NewFixture;$newTok='c'*32
$view=Step $f ResumeSession @{NewSessionToken=$newTok}
Check ($view.control.state -ceq 'awaiting-plan' -and !$view.control.pending -and $view.data.session -ceq $newTok -and @(Calls $f 'abgleichen').Count -eq 0) 'B-P1-2 ResumeSession in awaiting-plan switches session without abgleichen when not required'
$view=Step $f Plan;$nextTok='d'*32;Mode $f 'resume-with-compare'
$resumed=Step $f ResumeSession @{NewSessionToken=$nextTok};Mode $f ''
Check ($resumed.control.state -ceq 'awaiting-plan' -and $null -eq $resumed.data.plan -and !$resumed.control.pending -and $resumed.data.session -ceq $nextTok -and @(Calls $f 'abgleichen').Count -eq 1) 'B-P1-2 ResumeSession from planned runs abgleichen when required and resets to awaiting-plan'
$view=Step $f Plan;$view=Step $f Apply @{ApprovedPlanSha256=$view.data.plan.sha256;ArchivePath=$f.archive};$view=Step $f Save;$obsTok='e'*32
$resumed=Step $f ResumeSession @{NewSessionToken=$obsTok}
Check ($resumed.control.state -ceq 'awaiting-observation' -and $null -ne $resumed.data.plan -and !$resumed.control.pending -and $resumed.data.session -ceq $obsTok) 'B-P1-2 ResumeSession in awaiting-observation preserves phase and activePlan'
# B-P1-2: Recovery from stopped-failed-or-unknown ONLY when lastOperation=status and old manifest is closed
function WriteSessionManifest($f,[string]$tok,[string]$state,[int]$procId=$PID,[string]$startedUtc=''){
 $cfg=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $f.runtime 'local-settings.json')))
 $dir=Join-Path $cfg.bridgeRoot $tok;[void][IO.Directory]::CreateDirectory($dir)
 if(!$startedUtc){$startedUtc=[Diagnostics.Process]::GetCurrentProcess().StartTime.ToUniversalTime().ToString('o')}
 $m=New-Object Xml.XmlDocument;$m.LoadXml('<bridge version="6" attemptProtocol="1" planProtocol="1" cloudMode="CloudTestWrites"/>')
 foreach($pair in @(@('state',$state),@('session',$tok),@('projectKey','synthetic-key'),@('projectName',$cfg.projectName),@('projectPath',$cfg.projectPath),@('directory',$dir),@('processId',[string]$procId),@('startedUtc',$startedUtc))){$m.DocumentElement.SetAttribute($pair[0],$pair[1])}
 $m.Save((Join-Path $dir 'manifest.xml'))
 return $m
}
$f=NewFixture;Mode $f 'status-fail-closed';$bad=$false;try{Step $f Plan|Out-Null}catch{$bad=$true};Mode $f ''
$stopped=& $runner -RuntimeDirectory $f.runtime
Check ($bad -and $stopped.control.state -ceq 'stopped-failed-or-unknown') 'status failure stops workflow'
Reject $f {Step $f ResumeSession @{NewSessionToken=('c'*32)}} 'B-P1-2 ResumeSession from status stop rejected without closed old manifest'
$null=WriteSessionManifest $f ('b'*32) 'closed'
$null=WriteSessionManifest $f ('c'*32) 'open'
$cfg=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $f.runtime 'local-settings.json')))
$ptr=WriteSessionManifest $f ('c'*32) 'open';$ptr.Save((Join-Path $cfg.bridgeRoot 'testproject-session.xml'))
$inspected=& $runner -RuntimeDirectory $f.runtime
Check ($inspected.data.nextAction -ceq 'ResumeSession' -and $inspected.data.detectedOpenSession -ceq ('c'*32) -and $inspected.control.hint -like '*ResumeSession*') 'B-P3 Inspect reports ResumeSession nextAction and detectedOpenSession'
$recovered=Step $f ResumeSession @{NewSessionToken=('c'*32)}
Check ($recovered.control.state -ceq 'awaiting-plan' -and !$recovered.control.pending -and $recovered.data.session -ceq ('c'*32) -and $null -eq $recovered.data.error) 'B-P1-2 ResumeSession recovers verified pre-dispatch closed-session status stop'
$f=NewFixture;Mode $f 'apply-timeout';$v=Step $f Plan;try{Step $f Apply @{ApprovedPlanSha256=$v.data.plan.sha256;ArchivePath=$f.archive}|Out-Null}catch{};Mode $f ''
$null=WriteSessionManifest $f ('b'*32) 'closed';$null=WriteSessionManifest $f ('c'*32) 'open'
Reject $f {Step $f ResumeSession @{NewSessionToken=('c'*32)}} 'B-P1-2 ResumeSession never recovers after apply timeout'
# B-P1-3: Local manifest check fails fast before pending=true and offline Pruefe-Planarchiv fails fast before pending/mutationAttempted
$f=NewFixture;$null=WriteSessionManifest $f ('b'*32) 'closed'
$errMsg=$null;try{Step $f Plan|Out-Null}catch{$errMsg=$_.Exception.Message}
$view=& $runner -RuntimeDirectory $f.runtime
Check ($errMsg -like '*ResumeSession*' -and $view.control.state -ceq 'awaiting-plan' -and !$view.control.pending -and !$view.control.projectMutationAttempted -and @(Calls $f).Count -eq 0) 'B-P1-3 closed local manifest fails fast before Persist/pending with ResumeSession hint'
$f=NewFixture;$null=WriteSessionManifest $f ('b'*32) 'open' 999999
$errMsg=$null;try{Step $f Plan|Out-Null}catch{$errMsg=$_.Exception.Message}
$view=& $runner -RuntimeDirectory $f.runtime
Check ($errMsg -like '*ResumeSession*' -and $view.control.state -ceq 'awaiting-plan' -and !$view.control.pending -and @(Calls $f).Count -eq 0) 'B-P1-3 dead PID in manifest fails fast before Persist/pending'
$f=NewFixture;$v=Step $f Plan
$archStub=@'
param([string]$ArchivePath,[string]$PlanFile,[string]$RuntimeDirectory,[string]$ReportPath,[switch]$ConfirmTestOnly)
if(Test-Path -LiteralPath (Join-Path $PSScriptRoot 'fail-archive')){throw 'Synthetic offline archive proof failure'}
[IO.File]::WriteAllText($ReportPath,'<archiveEvidence schema="1"/>')
[pscustomobject]@{state='test-plan-archive-verified';report=$ReportPath}
'@
[IO.File]::WriteAllText((Join-Path $f.runtime 'Pruefe-Planarchiv.ps1'),$archStub,[Text.UTF8Encoding]::new($true))
[IO.File]::WriteAllText((Join-Path $f.runtime 'fail-archive'),'1')
$bad=$false;try{Step $f Apply @{ApprovedPlanSha256=$v.data.plan.sha256;ArchivePath=$f.archive}|Out-Null}catch{$bad=$true}
$view=& $runner -RuntimeDirectory $f.runtime
Check ($bad -and $view.control.state -ceq 'planned' -and !$view.control.pending -and !$view.control.projectMutationAttempted -and @(Calls $f 'anwenden').Count -eq 0) 'B-P1-3 failed offline archive proof leaves workflow planned without pending or mutationAttempted'
[IO.File]::Delete((Join-Path $f.runtime 'fail-archive'))
$view=Step $f Apply @{ApprovedPlanSha256=$v.data.plan.sha256;ArchivePath=$f.archive}
$applyCall=(Calls $f 'anwenden')[-1]
Check ($view.control.state -ceq 'awaiting-save' -and $applyCall.archiveEvidence -like '*.archive-evidence.xml' -and (Test-Path -LiteralPath $applyCall.archiveEvidence)) 'B-P1-3 Apply passes pre-verified ArchiveEvidenceFile to C5-Plan'
$f=NewFixture;$file=Join-Path $f.runtime 'C5-Eingaben\Matrix.json';$m=ConvertFrom-Json ([IO.File]::ReadAllText($file));$m.data.cases[0].operation='save';[IO.File]::WriteAllText($file,($m|ConvertTo-Json -Depth 12));$f.hash=(Get-FileHash -LiteralPath $file).Hash.ToLowerInvariant();Reject $f {Step $f Plan} 'forged operation despite matching package hash'
$f=NewFixture;$file=Join-Path $f.runtime 'local-settings.json';$c=ConvertFrom-Json ([IO.File]::ReadAllText($file));$c.mode='CloudOriginalWrites';[IO.File]::WriteAllText($file,($c|ConvertTo-Json));Reject $f {Step $f Plan} 'Original mode'
foreach($badOrigFlag in @($true,'false')){
 $f=NewFixture;$file=Join-Path $f.runtime 'local-settings.json';$c=ConvertFrom-Json ([IO.File]::ReadAllText($file));$c|Add-Member -Force NoteProperty cloudOriginalWritesEnabled $badOrigFlag;[IO.File]::WriteAllText($file,($c|ConvertTo-Json))
 Reject $f {Step $f Plan} ('P2-5 C5-Matrix rejects cloudOriginalWritesEnabled='+$badOrigFlag)
}
# Regression: verified read-only prepare-write-plan refusal (e.g. CitationKey disabled) permits ResumeSession without losing completed cases.
$f=NewFixture;Mode $f 'plan-refused'
$planRefused=$false;try{Step $f Plan|Out-Null}catch{$planRefused=$true}
$view=& $runner -RuntimeDirectory $f.runtime;Check ($planRefused -and $view.control.state -ceq 'stopped-failed-or-unknown' -and $view.data.nextAction -ceq 'ResumeSession') 'verified read-only plan refusal marks nextAction ResumeSession'
Mode $f '';$resumed=Step $f ResumeSession @{NewSessionToken=('e'*32)};Check ($resumed.control.state -ceq 'awaiting-plan' -and !$resumed.control.pending -and $resumed.data.session -ceq ('e'*32)) 'ResumeSession recovers cleanly after verified read-only plan refusal'
# P2-2 (rc3): Save accepts locally verified -ArchiveEvidenceFile in session dir and rejects outside/invalid evidence before IPC
$f=NewFixture;$v=Step $f Plan;$v=Step $f Apply @{ApprovedPlanSha256=$v.data.plan.sha256;ArchivePath=$f.archive}
$evCfg=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $f.runtime 'local-settings.json')))
$evSessDir=Join-Path $evCfg.bridgeRoot ('b'*32)
$evGood=Join-Path $evSessDir (([guid]::NewGuid().ToString('N'))+'.archive-evidence.xml')
$evDoc=New-Object Xml.XmlDocument;$evDoc.LoadXml('<archiveEvidence schema="1"/>')
foreach($pair in @(@('projectKey','synthetic-key'),@('projectPath',$evCfg.projectPath),@('projectName',$evCfg.projectName),@('archivePath',$f.archive),@('referenceIdsVerified','true'),@('attachmentMappingVerified','true'),@('crcVerified','true'))){$evDoc.DocumentElement.SetAttribute($pair[0],$pair[1])}
$evDoc.Save($evGood)
$evOutside=Join-Path $f.runtime 'outside.archive-evidence.xml';[IO.File]::Copy($evGood,$evOutside)
Reject $f {Step $f Save @{ArchiveEvidenceFile=$evOutside}} 'P2-2 Save rejects ArchiveEvidenceFile outside session dir'
[IO.File]::WriteAllText((Join-Path $f.runtime 'fail-archive'),'1')
Reject $f {Step $f Save @{ArchiveEvidenceFile=$evGood}} 'RC4 Save with -ArchiveEvidenceFile alone re-runs full Pruefe-Planarchiv and rejects on failure'
[IO.File]::Delete((Join-Path $f.runtime 'fail-archive'))
$v=Step $f Save @{ArchiveEvidenceFile=$evGood}
$saveEvCall=(Calls $f 'save')[-1]
Check ($v.control.state -ceq 'awaiting-observation' -and $saveEvCall.archiveEvidence -cne $evGood -and $saveEvCall.archiveEvidence -like '*.archive-evidence.xml' -and (Test-Path -LiteralPath $saveEvCall.archiveEvidence)) 'RC4 Save with -ArchiveEvidenceFile re-runs full Pruefe-Planarchiv freshly and forwards new report'
$tokens=$null;$errors=$null;[void][Management.Automation.Language.Parser]::ParseFile($runner,[ref]$tokens,[ref]$errors);Check ($errors.Count -eq 0) 'Windows PowerShell parser accepts workflow'
Check ([IO.File]::ReadAllText($runner) -notmatch 'Start-Process|Stop-Process|NetAdapter|Checked\s*=|Invoke-Expression|SwissAcademic|File\]::Delete|Directory\]::Delete') 'workflow has no process network checkbox SDK or deletion backend'
}
if($Group -in 'All','RestartMismatch'){
 $f=NewFixture
 CompleteCases $f
 Mode $f 'comparison-mismatch'
 $bad=$false
 try{Step $f RestartCompare @{NewSessionToken=('d'*32)}|Out-Null}catch{$bad=$true}
 $view=& $runner -RuntimeDirectory $f.runtime
 Check ($bad -and $view.control.state -ceq 'stopped-failed-or-unknown' -and $view.data.session -ceq ('b'*32) -and !$view.control.gatePassed) 'failed restart comparison never adopts another session or baseline'
 Reject $f {Step $f RestartCompare @{NewSessionToken=('d'*32)}} 'failed restart comparison not retried'
}
'RESULT '+$script:n+' C5 workflow checks; explicit fake file endpoints only, no live Citavi'
