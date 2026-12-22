[CmdletBinding()]
param([Parameter(Mandatory)][ValidateSet('plan','anwenden','abgleichen','neuabgleichen','speichern')][string]$Action,
 [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{32}$')][string]$SessionToken,[Parameter(Mandatory)][string]$ProjectKey,
 [ValidateSet('apply-batch','create-category-paths','assign-categories','rename-categories','import-record','rename-person','replace-reference-persons','merge-persons','undo','undo-persons','merge-periodicals','set-reference-periodical','set-parent-reference','convert-commentary','undo-relations','create-knowledge-item','update-knowledge-item','add-pdf-highlight','undo-knowledge','reorder-categories','reorder-organizer','add-subheading','set-citation-style','assign-groups','assign-keywords','add-reference-link','add-task','update-task','add-saved-search','undo-organize')][string]$TargetOperation='apply-batch',[string]$ChangesFile,[string]$RecordFile,[string]$CategoryCommandFile,[string]$PersonCommandFile,[string]$RelationCommandFile,[string]$KnowledgeCommandFile,[string]$OrganizeCommandFile,
 [string]$PlanFile,[string]$PlanSha256,[string]$ArchivePath,[string]$ArchiveEvidenceFile,[string]$CheckpointSnapshotFile,[string]$SnapshotFile,[string]$OriginalSessionToken,[string]$UndoRequestId,[int]$TimeoutSeconds=20)
$ErrorActionPreference='Stop'
$runtime=[IO.Path]::GetFullPath($PSScriptRoot)
$config=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $runtime 'local-settings.json')))
$isTestMode=($config.projectType -ceq 'DesktopCloud' -and $config.mode -ceq 'CloudTestWrites' -and $config.cloudWritesEnabled -is [bool] -and $config.cloudWritesEnabled -and ($null -eq $config.cloudOriginalWritesEnabled -or ($config.cloudOriginalWritesEnabled -is [bool] -and !$config.cloudOriginalWritesEnabled)) -and $config.cloudTestProjectConfirmed -is [bool] -and $config.cloudTestProjectConfirmed -and $config.projectName -is [string] -and $config.projectName.StartsWith('CitaviBridgeTest-',[StringComparison]::Ordinal))
$isOriginalMode=($config.projectType -ceq 'DesktopCloud' -and $config.mode -ceq 'CloudOriginalWrites' -and $config.cloudOriginalWritesEnabled -is [bool] -and $config.cloudOriginalWritesEnabled -and $config.cloudWritesEnabled -is [bool] -and !$config.cloudWritesEnabled -and ($null -eq $config.cloudTestProjectConfirmed -or ($config.cloudTestProjectConfirmed -is [bool] -and !$config.cloudTestProjectConfirmed)) -and $config.projectName -is [string] -and ![string]::IsNullOrWhiteSpace($config.projectName))
if((!$isTestMode -and !$isOriginalMode) -or $config.runtimeDirectory -ine $runtime -or $config.bridgeRoot -ine (Join-Path $runtime 'bridge-data')){throw 'Planbedienung ausschliesslich im bestaetigten Cloud-Testmodus oder Cloud-Originalmodus.'}
$client=Join-Path $runtime 'Invoke-CitaviBridge.ps1'
$bound=@{SessionToken=$SessionToken;ProjectKey=$ProjectKey;TimeoutSeconds=$TimeoutSeconds}
if($Action -ceq 'abgleichen'){
 if($PlanFile -or $PlanSha256 -or $ArchivePath -or $ArchiveEvidenceFile -or $PSBoundParameters.ContainsKey('CheckpointSnapshotFile') -or $PSBoundParameters.ContainsKey('SnapshotFile')){throw 'Abgleichen waehlt keinen neuen Stand; keine Plan-/Archivparameter angeben.'}
 & $client @bound -Operation compare-write-state
 return
}
if($Action -ceq 'neuabgleichen'){
 if($PlanFile -or $PlanSha256 -or $PSBoundParameters.ContainsKey('CheckpointSnapshotFile')){throw 'Neuabgleichen arbeitet mit frischem Snapshot und Vollarchiv, nicht mit PlanFile/PlanSha256; nichts versandt.'}
 if(!$ArchivePath -or !$SnapshotFile){throw 'Neuabgleichen braucht ArchivePath und SnapshotFile; nichts versandt.'}
 $sessionDir=[IO.Path]::GetFullPath((Join-Path $config.bridgeRoot $SessionToken))
 $report=Join-Path $sessionDir ([guid]::NewGuid().ToString('N')+'.archive-evidence.xml')
 $verifyArgs=@{ArchivePath=$ArchivePath;SnapshotFile=$SnapshotFile;ProjectKey=$ProjectKey;RuntimeDirectory=$runtime;ReportPath=$report}
 if($isOriginalMode){
  $verifyArgs.ConfirmOriginalArchiveBinding=$true
  $checked=& (Join-Path $runtime 'Pruefe-Planarchiv.ps1') @verifyArgs
  if($checked.state -cne 'original-plan-archive-verified' -or $checked.report -cne $report){throw 'Original-Archivbindung fuer Neuabgleich nicht bestaetigt; nichts versandt.'}
 }else{
  $verifyArgs.ConfirmTestOnly=$true
  $checked=& (Join-Path $runtime 'Pruefe-Planarchiv.ps1') @verifyArgs
  if($checked.state -cne 'test-plan-archive-verified' -or $checked.report -cne $report){throw 'Archivbindung fuer Neuabgleich nicht bestaetigt; nichts versandt.'}
 }
 & $client @bound -Operation rebaseline-write-state -ArchiveEvidenceFile $report
 return
}
if($Action -ceq 'plan'){
 if($PSBoundParameters.ContainsKey('CheckpointSnapshotFile')){throw 'CheckpointSnapshotFile ist nur fuer speichern vorgesehen.'}
 $bound.Operation='prepare-write-plan';$bound.TargetOperation=$TargetOperation
 foreach($name in @('ChangesFile','RecordFile','CategoryCommandFile','PersonCommandFile','RelationCommandFile','KnowledgeCommandFile','OrganizeCommandFile','OriginalSessionToken','UndoRequestId')){if($PSBoundParameters.ContainsKey($name)){$bound[$name]=$PSBoundParameters[$name]}}
 & $client @bound
 return
}
if($Action -ceq 'speichern'){
 if($PSBoundParameters.ContainsKey('CheckpointSnapshotFile') -and [string]::IsNullOrWhiteSpace($CheckpointSnapshotFile)){throw 'CheckpointSnapshotFile darf nicht leer sein; nichts versandt.'}
 if(!$PlanFile -or $PlanSha256 -cnotmatch '\A[a-f0-9]{64}\z'){throw 'Speichern braucht PlanFile und exakten PlanSha256; nichts versandt.'}
 $settings=New-Object Xml.XmlReaderSettings;$settings.DtdProcessing=[Xml.DtdProcessing]::Prohibit;$settings.XmlResolver=$null;$settings.MaxCharactersInDocument=67108864
 $reader=[Xml.XmlReader]::Create($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($PlanFile),$settings)
 try{$plan=New-Object Xml.XmlDocument;$plan.PreserveWhitespace=$true;$plan.XmlResolver=$null;$plan.Load($reader)}finally{$reader.Dispose()}
 $sha=[Security.Cryptography.SHA256]::Create();try{$actual=[BitConverter]::ToString($sha.ComputeHash([Text.UTF8Encoding]::new($false,$true).GetBytes($plan.DocumentElement.OuterXml))).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}
 if($actual -cne $PlanSha256 -or $plan.DocumentElement.get_Name() -cne 'writePlan' -or $plan.DocumentElement.GetAttribute('projectKey') -cne $ProjectKey -or $plan.DocumentElement.GetAttribute('projectPath') -cne $config.projectPath -or $plan.DocumentElement.GetAttribute('projectName') -cne $config.projectName){throw 'Planhash oder Projektbindung abweichend; nichts versandt.'}
 $sessionDir=[IO.Path]::GetFullPath((Join-Path $config.bridgeRoot $SessionToken))
 $report=$null
 if($ArchiveEvidenceFile){
  $evReport=[IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ArchiveEvidenceFile))
  if(!$evReport.StartsWith($sessionDir.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) -or !$evReport.EndsWith('.archive-evidence.xml',[StringComparison]::OrdinalIgnoreCase) -or !(Test-Path -LiteralPath $evReport -PathType Leaf)){throw 'Vorab gepruefter Archivbeleg liegt ausserhalb der Sitzung oder fehlt; nichts versandt.'}
  $evReader=[Xml.XmlReader]::Create($evReport,$settings)
  try{$evDoc=New-Object Xml.XmlDocument;$evDoc.PreserveWhitespace=$true;$evDoc.XmlResolver=$null;$evDoc.Load($evReader)}finally{$evReader.Dispose()}
  $ev=$evDoc.DocumentElement
  if($ev.get_Name() -cne 'archiveEvidence' -or $ev.NamespaceURI -or $ev.GetAttribute('projectKey') -cne $ProjectKey -or $ev.GetAttribute('projectPath') -cne $config.projectPath -or $ev.GetAttribute('projectName') -cne $config.projectName -or $ev.GetAttribute('referenceIdsVerified') -cne 'true' -or $ev.GetAttribute('attachmentMappingVerified') -cne 'true' -or $ev.GetAttribute('crcVerified') -cne 'true'){throw 'Vorab gepruefter Archivbeleg passt nicht zu Projekt oder Pruefkriterien; nichts versandt.'}
  if($ArchivePath){
   $expectedArchive=[IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ArchivePath))
   if($ev.GetAttribute('archivePath') -ine $expectedArchive){throw 'Vorab gepruefter Archivbeleg gehoert zu einem anderen Archivpfad; nichts versandt.'}
  }
  if($isOriginalMode -or $ArchivePath -or $CheckpointSnapshotFile){
   if([string]::IsNullOrWhiteSpace($CheckpointSnapshotFile) -or !(Test-Path -LiteralPath ([IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($CheckpointSnapshotFile))) -PathType Leaf)){throw 'Fuer die Nachher-Archivpruefung bei speichern ist -CheckpointSnapshotFile (checkpointFile aus anwenden) erforderlich; nichts versandt.'}
   $targetArchive=if($ArchivePath){$ArchivePath}else{$ev.GetAttribute('archivePath')}
   if([string]::IsNullOrWhiteSpace($targetArchive)){throw 'Vorab gepruefter Archivbeleg enthaelt keinen archivePath; nichts versandt.'}
   $freshReport=Join-Path $sessionDir ([guid]::NewGuid().ToString('N')+'.archive-evidence.xml')
   $verifyArgs=@{ArchivePath=$targetArchive;PlanFile=$PlanFile;CheckpointSnapshotFile=$CheckpointSnapshotFile;RuntimeDirectory=$runtime;ReportPath=$freshReport}
   if($isOriginalMode){
    $verifyArgs.ConfirmOriginalArchiveBinding=$true
    $checked=& (Join-Path $runtime 'Pruefe-Planarchiv.ps1') @verifyArgs
    if($checked.state -cne 'original-plan-archive-verified' -or $checked.report -cne $freshReport){throw 'Original-Archivbindung nicht bestaetigt; nichts versandt.'}
   }else{
    $verifyArgs.ConfirmTestOnly=$true
    $checked=& (Join-Path $runtime 'Pruefe-Planarchiv.ps1') @verifyArgs
    if($checked.state -cne 'test-plan-archive-verified' -or $checked.report -cne $freshReport){throw 'Archivbindung nicht bestaetigt; nichts versandt.'}
   }
   $report=$freshReport
  }else{
   $report=$evReport
  }
 }elseif($isOriginalMode -or $ArchivePath -or $CheckpointSnapshotFile){
  if(!$ArchivePath){throw 'Speichern braucht ArchivePath oder ArchiveEvidenceFile fuer die Archivpruefung; nichts versandt.'}
  if([string]::IsNullOrWhiteSpace($CheckpointSnapshotFile) -or !(Test-Path -LiteralPath ([IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($CheckpointSnapshotFile))) -PathType Leaf)){throw 'Fuer die Nachher-Archivpruefung bei speichern ist -CheckpointSnapshotFile (checkpointFile aus anwenden) erforderlich; nichts versandt.'}
  $freshReport=Join-Path $sessionDir ([guid]::NewGuid().ToString('N')+'.archive-evidence.xml')
  $verifyArgs=@{ArchivePath=$ArchivePath;PlanFile=$PlanFile;CheckpointSnapshotFile=$CheckpointSnapshotFile;RuntimeDirectory=$runtime;ReportPath=$freshReport}
  if($isOriginalMode){
   $verifyArgs.ConfirmOriginalArchiveBinding=$true
   $checked=& (Join-Path $runtime 'Pruefe-Planarchiv.ps1') @verifyArgs
   if($checked.state -cne 'original-plan-archive-verified' -or $checked.report -cne $freshReport){throw 'Original-Archivbindung nicht bestaetigt; nichts versandt.'}
  }else{
   $verifyArgs.ConfirmTestOnly=$true
   $checked=& (Join-Path $runtime 'Pruefe-Planarchiv.ps1') @verifyArgs
   if($checked.state -cne 'test-plan-archive-verified' -or $checked.report -cne $freshReport){throw 'Archivbindung nicht bestaetigt; nichts versandt.'}
  }
  $report=$freshReport
 }
 $saveArgs=@{Operation='save';PlanSha256=$PlanSha256}
 if($report){$saveArgs.ArchiveEvidenceFile=$report}
 & $client @bound @saveArgs
 return
}
if($PSBoundParameters.ContainsKey('CheckpointSnapshotFile')){throw 'CheckpointSnapshotFile ist nur fuer speichern vorgesehen.'}
if(!$PlanFile -or $PlanSha256 -cnotmatch '\A[a-f0-9]{64}\z' -or (!$ArchivePath -and !$ArchiveEvidenceFile)){throw 'Anwenden braucht PlanFile, exakten PlanSha256 und ArchivePath oder geprueftes ArchiveEvidenceFile; nichts versandt.'}
$settings=New-Object Xml.XmlReaderSettings;$settings.DtdProcessing=[Xml.DtdProcessing]::Prohibit;$settings.XmlResolver=$null;$settings.MaxCharactersInDocument=67108864
$reader=[Xml.XmlReader]::Create($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($PlanFile),$settings)
try{$plan=New-Object Xml.XmlDocument;$plan.PreserveWhitespace=$true;$plan.XmlResolver=$null;$plan.Load($reader)}finally{$reader.Dispose()}
$sha=[Security.Cryptography.SHA256]::Create();try{$actual=[BitConverter]::ToString($sha.ComputeHash([Text.UTF8Encoding]::new($false,$true).GetBytes($plan.DocumentElement.OuterXml))).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}
if($actual -cne $PlanSha256 -or $plan.DocumentElement.get_Name() -cne 'writePlan' -or $plan.DocumentElement.GetAttribute('projectKey') -cne $ProjectKey -or $plan.DocumentElement.GetAttribute('projectPath') -cne $config.projectPath -or $plan.DocumentElement.GetAttribute('projectName') -cne $config.projectName){throw 'Planhash oder Projektbindung abweichend; nichts versandt.'}
$sessionDir=[IO.Path]::GetFullPath((Join-Path $config.bridgeRoot $SessionToken))
if($ArchiveEvidenceFile){
 $report=[IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ArchiveEvidenceFile))
 if(!$report.StartsWith($sessionDir.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) -or !$report.EndsWith('.archive-evidence.xml',[StringComparison]::OrdinalIgnoreCase) -or !(Test-Path -LiteralPath $report -PathType Leaf)){throw 'Vorab gepruefter Archivbeleg liegt ausserhalb der Sitzung oder fehlt; nichts versandt.'}
 $evReader=[Xml.XmlReader]::Create($report,$settings)
 try{$evDoc=New-Object Xml.XmlDocument;$evDoc.PreserveWhitespace=$true;$evDoc.XmlResolver=$null;$evDoc.Load($evReader)}finally{$evReader.Dispose()}
 $ev=$evDoc.DocumentElement
 if($ev.get_Name() -cne 'archiveEvidence' -or $ev.NamespaceURI -or $ev.GetAttribute('projectKey') -cne $ProjectKey -or $ev.GetAttribute('projectPath') -cne $config.projectPath -or $ev.GetAttribute('projectName') -cne $config.projectName -or $ev.GetAttribute('referenceIdsVerified') -cne 'true' -or $ev.GetAttribute('attachmentMappingVerified') -cne 'true' -or $ev.GetAttribute('crcVerified') -cne 'true'){throw 'Vorab gepruefter Archivbeleg passt nicht zu Projekt oder Pruefkriterien; nichts versandt.'}
 if($ArchivePath){
  $expectedArchive=[IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ArchivePath))
  if($ev.GetAttribute('archivePath') -ine $expectedArchive){throw 'Vorab gepruefter Archivbeleg gehoert zu einem anderen Archivpfad; nichts versandt.'}
 }
 $snapNode=$plan.DocumentElement.SelectSingleNode('before/CitaviExchangeData')
 if($snapNode){
  $sha2=[Security.Cryptography.SHA256]::Create();try{$snapHash=[BitConverter]::ToString($sha2.ComputeHash([Text.UTF8Encoding]::new($false,$true).GetBytes($snapNode.OuterXml))).Replace('-','').ToLowerInvariant()}finally{$sha2.Dispose()}
  if($ev.GetAttribute('snapshotSha256') -cne $snapHash){throw 'Vorab gepruefter Archivbeleg stimmt nicht mit dem Plan-Snapshot ueberein; nichts versandt.'}
 }
 if($isOriginalMode){
  $evArchivePath=$ev.GetAttribute('archivePath')
  if([string]::IsNullOrWhiteSpace($evArchivePath)){throw 'Vorab gepruefter Archivbeleg enthaelt keinen archivePath; nichts versandt.'}
  $freshReport=Join-Path $sessionDir ([guid]::NewGuid().ToString('N')+'.archive-evidence.xml')
  $checked=& (Join-Path $runtime 'Pruefe-Planarchiv.ps1') -ArchivePath $evArchivePath -PlanFile $PlanFile -RuntimeDirectory $runtime -ReportPath $freshReport -ConfirmOriginalArchiveBinding
  if($checked.state -cne 'original-plan-archive-verified' -or $checked.report -cne $freshReport){throw 'Original-Archivbindung nicht bestaetigt; nichts versandt.'}
  $report=$freshReport
 }
}else{
 $report=Join-Path $sessionDir ([guid]::NewGuid().ToString('N')+'.archive-evidence.xml')
 if($isOriginalMode){
  $checked=& (Join-Path $runtime 'Pruefe-Planarchiv.ps1') -ArchivePath $ArchivePath -PlanFile $PlanFile -RuntimeDirectory $runtime -ReportPath $report -ConfirmOriginalArchiveBinding
  if($checked.state -cne 'original-plan-archive-verified' -or $checked.report -cne $report){throw 'Original-Archivbindung nicht bestaetigt; nichts versandt.'}
 }else{
  $checked=& (Join-Path $runtime 'Pruefe-Planarchiv.ps1') -ArchivePath $ArchivePath -PlanFile $PlanFile -RuntimeDirectory $runtime -ReportPath $report -ConfirmTestOnly
  if($checked.state -cne 'test-plan-archive-verified' -or $checked.report -cne $report){throw 'Archivbindung nicht bestaetigt; nichts versandt.'}
 }
}
& $client @bound -Operation apply-write-plan -PlanFile $PlanFile -PlanSha256 $PlanSha256 -ArchiveEvidenceFile $report
# No automatic save or second publication after any result.
