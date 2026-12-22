[CmdletBinding()]
param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $TestDirectory){throw 'Neues Testverzeichnis erforderlich.'};[void][IO.Directory]::CreateDirectory($TestDirectory)
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'));$cloud='h'+('1'*30)
$generated=& (Join-Path $repo 'scripts\Initialize-CloudBridge.ps1') -RuntimeDirectory (Join-Path $TestDirectory 'r') -CloudProjectId $cloud -ProjectName 'CitaviBridgeTest-Synthetic' -EnableCloudTestWrites -ConfirmCloudTestProject
$runtime=Split-Path $generated.Macro -Parent;$config=ConvertFrom-Json ([IO.File]::ReadAllText($generated.Settings));$token='b'*32;$key='synthetic-key';$session=Join-Path $config.bridgeRoot $token;[void][IO.Directory]::CreateDirectory($session)
$process=[Diagnostics.Process]::GetCurrentProcess();$manifest=New-Object Xml.XmlDocument;$manifest.LoadXml('<bridge/>')
foreach($pair in @(@('version','6'),@('attemptProtocol','1'),@('planProtocol','1'),@('cloudMode','CloudTestWrites'),@('state','open'),@('session',$token),@('projectKey',$key),@('projectName',$config.projectName),@('projectType','DesktopCloud'),@('projectPath',$config.projectPath),@('directory',$session),@('processId',[string]$PID),@('startedUtc',$process.StartTime.ToUniversalTime().ToString('o')))){$manifest.DocumentElement.SetAttribute([string]$pair[0],[string]$pair[1])}
$manifest.Save((Join-Path $session 'manifest.xml'));$manifest.Save((Join-Path $config.bridgeRoot 'testproject-session.xml'))
# Stub only the IPC endpoint: command forwarding tests do not open an SDK project.
$stub=@'
param([string]$SessionToken,[string]$ProjectKey,[string]$Operation,[string]$TargetOperation,[string]$ChangesFile,[string]$RecordFile,[string]$CategoryCommandFile,[string]$PersonCommandFile,[string]$PlanFile,[string]$PlanSha256,[string]$ArchiveEvidenceFile,[string]$OriginalSessionToken,[string]$UndoRequestId,[int]$TimeoutSeconds)
$count=Join-Path $PSScriptRoot 'calls.log';[IO.File]::AppendAllText($count,$Operation+"`n")
$PSBoundParameters|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $PSScriptRoot 'call.json') -Encoding UTF8
'<result ok="true"/>'
'@
[IO.File]::WriteAllText((Join-Path $runtime 'Invoke-CitaviBridge.ps1'),$stub,[Text.UTF8Encoding]::new($true))
$archiveStub=@'
param([string]$ArchivePath,[string]$PlanFile,[string]$RuntimeDirectory,[string]$ReportPath,[string]$CheckpointSnapshotFile,[switch]$ConfirmTestOnly,[switch]$ConfirmOriginalArchiveBinding)
if(Test-Path -LiteralPath (Join-Path $PSScriptRoot 'archive-denied')){throw 'Synthetic archive refusal'}
[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'archive-called'),'true');[IO.File]::WriteAllText($ReportPath,'<archiveEvidence schema="1"/>')
@{ArchivePath=$ArchivePath;PlanFile=$PlanFile;RuntimeDirectory=$RuntimeDirectory;ReportPath=$ReportPath;CheckpointSnapshotFile=$CheckpointSnapshotFile;ConfirmTestOnly=[bool]$ConfirmTestOnly;ConfirmOriginalArchiveBinding=[bool]$ConfirmOriginalArchiveBinding}|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $PSScriptRoot 'archive-call.json') -Encoding UTF8
[pscustomobject]@{state='test-plan-archive-verified';report=$ReportPath}
'@
[IO.File]::WriteAllText((Join-Path $runtime 'Pruefe-Planarchiv.ps1'),$archiveStub,[Text.UTF8Encoding]::new($true))
$b=Join-Path $runtime 'Bruecke.ps1';$script:n=0
function Check([bool]$value,[string]$label){if(!$value){throw ('FAIL '+$label)};$script:n++;'PASS C5 plan client '+$label}
function Calls {if(Test-Path -LiteralPath (Join-Path $runtime 'calls.log')){return @([IO.File]::ReadAllLines((Join-Path $runtime 'calls.log'))).Count};return 0}
function Reject([scriptblock]$action,[string]$label){$before=Calls;$failed=$false;try{& $action|Out-Null}catch{$failed=$true};Check ($failed -and (Calls) -eq $before) ($label+' without IPC publication')}
function PlanHash($xml){$sha=[Security.Cryptography.SHA256]::Create();try{return [BitConverter]::ToString($sha.ComputeHash([Text.UTF8Encoding]::new($false,$true).GetBytes($xml.DocumentElement.OuterXml))).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}}
$changes=Join-Path $runtime 'changes.json';[IO.File]::WriteAllText($changes,'[{"id":"test","field":"Title","value":"New"}]')
$null=& $b plan -ChangesFile $changes
$call=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $runtime 'call.json')))
Check ($call.Operation -ceq 'prepare-write-plan' -and $call.TargetOperation -ceq 'apply-batch' -and $call.ChangesFile -ceq $changes -and $call.SessionToken -ceq $token -and $call.ProjectKey -ceq $key) 'human plan alias forwards exact current session and proposal once'
Check (!(Test-Path -LiteralPath (Join-Path $runtime 'archive-called'))) 'readonly planning never invokes archive writer or SDK mutation'
$null=& $b abgleichen;$call=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $runtime 'call.json')))
Check ($call.Operation -ceq 'compare-write-state') 'human compare alias selects stored checkpoint only'
Reject {& $b abgleichen -PlanFile $changes} 'compare refuses alternate baseline file'
$plan=New-Object Xml.XmlDocument;$plan.LoadXml('<writePlan schema="1" version="10.1-rc15"/>');$plan.DocumentElement.SetAttribute('projectKey',$key);$plan.DocumentElement.SetAttribute('projectPath',$config.projectPath);$plan.DocumentElement.SetAttribute('projectName',$config.projectName)
$planFile=Join-Path $runtime 'plan.xml';$plan.Save($planFile);$hash=PlanHash $plan;$archive=Join-Path $runtime 'backup.ctv6archive';[IO.File]::WriteAllText($archive,'synthetic policy fixture')
$before=Calls;$null=& $b anwenden $planFile $hash -ArchivePath $archive;$call=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $runtime 'call.json')))
Check ((Calls) -eq $before+1 -and $call.Operation -ceq 'apply-write-plan' -and $call.PlanSha256 -ceq $hash -and $call.PlanFile -ceq $planFile -and (Test-Path -LiteralPath $call.ArchiveEvidenceFile)) 'positional apply alias verifies then sends exact plan and archive proof once'
Check (([IO.File]::ReadAllLines((Join-Path $runtime 'calls.log')) -notcontains 'save')) 'apply alias never automatically saves'
Reject {& $b anwenden $planFile ('0'*64) -ArchivePath $archive} 'wrong hash'
Reject {& $b anwenden $planFile $hash} 'missing archive'
$plan.DocumentElement.SetAttribute('projectKey','foreign');$plan.Save($planFile);Reject {& $b anwenden $planFile (PlanHash $plan) -ArchivePath $archive} 'foreign key even with matching hash'
$plan.DocumentElement.SetAttribute('projectKey',$key);$plan.Save($planFile)
[IO.File]::WriteAllText((Join-Path $runtime 'archive-denied'),'true');Reject {& $b anwenden $planFile $hash -ArchivePath $archive} 'failed archive proof'
$null=& $b save -PlanSha256 $hash;$call=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $runtime 'call.json')))
Check ($call.Operation -ceq 'save' -and $call.PlanSha256 -ceq $hash) 'explicit separate save forwards bound plan hash'
# B-P1-3 & B-P2: pre-verified ArchiveEvidenceFile skips re-running Pruefe-Planarchiv, forged evidence rejected, save removed from TargetOperation, ArchivePath rejected on restore, non-bool flags rejected
[IO.File]::Delete((Join-Path $runtime 'archive-denied'))
if(Test-Path -LiteralPath (Join-Path $runtime 'archive-called')){[IO.File]::Delete((Join-Path $runtime 'archive-called'))}
$preEvidence=Join-Path $session (([guid]::NewGuid().ToString('N'))+'.archive-evidence.xml')
$evXml=New-Object Xml.XmlDocument;$evXml.LoadXml('<archiveEvidence schema="1"/>')
foreach($pair in @(@('projectKey',$key),@('projectPath',$config.projectPath),@('projectName',$config.projectName),@('archivePath',$archive),@('referenceIdsVerified','true'),@('attachmentMappingVerified','true'),@('crcVerified','true'))){$evXml.DocumentElement.SetAttribute($pair[0],$pair[1])}
$evXml.Save($preEvidence)
$before=Calls;$null=& (Join-Path $runtime 'C5-Plan.ps1') -Action anwenden -SessionToken $token -ProjectKey $key -PlanFile $planFile -PlanSha256 $hash -ArchivePath $archive -ArchiveEvidenceFile $preEvidence
$call=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $runtime 'call.json')))
Check ((Calls) -eq $before+1 -and $call.ArchiveEvidenceFile -ceq $preEvidence -and !(Test-Path -LiteralPath (Join-Path $runtime 'archive-called'))) 'B-P1-3 pre-verified ArchiveEvidenceFile forwards without double archive verification'
$before=Calls;$null=& $b save -PlanSha256 $hash -ArchiveEvidenceFile $preEvidence;$call=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $runtime 'call.json')))
Check ((Calls) -eq $before+1 -and $call.Operation -ceq 'save' -and $call.PlanSha256 -ceq $hash -and $call.ArchiveEvidenceFile -ceq $preEvidence) 'P1-3 Bruecke save forwards optional renewed ArchiveEvidenceFile'
$outsideEvidence=Join-Path $runtime 'outside.archive-evidence.xml';[IO.File]::Copy($preEvidence,$outsideEvidence)
Reject {& (Join-Path $runtime 'C5-Plan.ps1') -Action anwenden -SessionToken $token -ProjectKey $key -PlanFile $planFile -PlanSha256 $hash -ArchiveEvidenceFile $outsideEvidence} 'B-P1-3 ArchiveEvidenceFile outside session dir rejected'
Reject {& (Join-Path $runtime 'C5-Plan.ps1') -Action anwenden -SessionToken 'not-a-guid' -ProjectKey $key -PlanFile $planFile -PlanSha256 $hash -ArchivePath $archive} 'B-P2 invalid SessionToken rejected by C5-Plan'
Reject {& $b plan -TargetOperation save} 'A-P2-2 save removed from TargetOperation'
Reject {& $b restore -OriginalSessionToken ('c'*32) -OriginalRequestId ('d'*32) -ArchivePath $archive} 'B-P2 ArchivePath rejected on restore'
# P1-A (rc3): Bruecke speichern / save with CheckpointSnapshotFile + C5-Plan -Action speichern
$cpFile=Join-Path $session 'after.snapshot.xml';[IO.File]::WriteAllText($cpFile,'<CitaviExchangeData/>')
if(Test-Path -LiteralPath (Join-Path $runtime 'archive-call.json')){[IO.File]::Delete((Join-Path $runtime 'archive-call.json'))}
$before=Calls;$null=& $b speichern $planFile $hash -ArchivePath $archive -CheckpointSnapshotFile $cpFile
$call=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $runtime 'call.json')))
$archCall=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $runtime 'archive-call.json')))
Check ((Calls) -eq $before+1 -and $call.Operation -ceq 'save' -and $call.PlanSha256 -ceq $hash -and $call.ArchiveEvidenceFile -ceq $archCall.ReportPath -and $archCall.ConfirmTestOnly -eq $true -and $archCall.CheckpointSnapshotFile -ceq $cpFile) 'P1-A Bruecke speichern runs Pruefe-Planarchiv with CheckpointSnapshotFile and sends save with fresh evidence'
[IO.File]::Delete((Join-Path $runtime 'archive-call.json'))
$before=Calls;$null=& $b save -PlanFile $planFile -PlanSha256 $hash -ArchivePath $archive -CheckpointSnapshotFile $cpFile
$call=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $runtime 'call.json')))
$archCall=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $runtime 'archive-call.json')))
Check ((Calls) -eq $before+1 -and $call.Operation -ceq 'save' -and $call.PlanSha256 -ceq $hash -and $call.ArchiveEvidenceFile -ceq $archCall.ReportPath -and $archCall.CheckpointSnapshotFile -ceq $cpFile) 'P1-A Bruecke save with ArchivePath+PlanFile+CheckpointSnapshotFile runs full verifier'
Reject {& $b save -ArchivePath $archive -CheckpointSnapshotFile $cpFile} 'P1-A Bruecke save with ArchivePath/CheckpointSnapshotFile without PlanFile/PlanSha256 rejected'
Reject {& $b speichern $planFile $hash -ArchivePath $archive} 'P2-1 Bruecke speichern with -ArchivePath without -CheckpointSnapshotFile rejected'
Reject {& (Join-Path $runtime 'C5-Plan.ps1') -Action speichern -SessionToken $token -ProjectKey $key -PlanFile $planFile -PlanSha256 $hash -ArchivePath $archive} 'P2-1 C5-Plan speichern with -ArchivePath without -CheckpointSnapshotFile rejected'
Reject {& $b speichern $planFile $hash -ArchivePath $archive -CheckpointSnapshotFile (Join-Path $session 'missing-cp.xml')} 'P2-1 Bruecke speichern with nonexistent -CheckpointSnapshotFile rejected'
Reject {& $b speichern $planFile ('0'*64) -ArchivePath $archive -CheckpointSnapshotFile $cpFile} 'P1-A Bruecke speichern rejects wrong PlanSha256'
Reject {& $b restore -OriginalSessionToken ('c'*32) -OriginalRequestId ('d'*32) -CheckpointSnapshotFile $cpFile} 'P1-A Bruecke restore rejects CheckpointSnapshotFile'
Reject {& $b status -CheckpointSnapshotFile $cpFile} 'P1-A Bruecke status rejects CheckpointSnapshotFile'
[IO.File]::WriteAllText((Join-Path $runtime 'archive-denied'),'true')
Reject {& $b speichern $planFile $hash -ArchivePath $archive -CheckpointSnapshotFile $cpFile} 'P1-A Bruecke speichern blocks save when archive verifier fails'
[IO.File]::Delete((Join-Path $runtime 'archive-denied'))
$savedSettings=[IO.File]::ReadAllText($generated.Settings)
try{
 $badCfg=ConvertFrom-Json $savedSettings;$badCfg.cloudWritesEnabled='true';[IO.File]::WriteAllText($generated.Settings,($badCfg|ConvertTo-Json),[Text.UTF8Encoding]::new($true))
 Reject {& $b plan -ChangesFile $changes} 'B-P2 non-bool cloudWritesEnabled string rejected by Bruecke'
 Reject {& (Join-Path $runtime 'C5-Plan.ps1') -Action abgleichen -SessionToken $token -ProjectKey $key} 'B-P2 non-bool cloudWritesEnabled string rejected by C5-Plan'
}finally{[IO.File]::WriteAllText($generated.Settings,$savedSettings,[Text.UTF8Encoding]::new($true))}
'RESULT '+$script:n+' C5 plan CLI checks; IPC and archive verifier stubbed here, real archive reader tested separately'
