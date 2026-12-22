[CmdletBinding(PositionalBinding=$false)]
param(
 [Parameter(Position=0)][ValidateSet('status','list','get-field','apply-batch','undo','snapshot','save','import-record','create-category-paths','assign-categories','rename-categories','restore','prepare-person-plan','rename-person','replace-reference-persons','merge-persons','undo-persons','prepare-relation-plan','merge-periodicals','set-reference-periodical','set-parent-reference','convert-commentary','undo-relations','plan','anwenden','abgleichen','speichern','prepare-write-plan','apply-write-plan','compare-write-state','describe-type','find-members','inspect-object','list-categories-tree','list-knowledge-items','list-organizer','list-project-entities','get-citation-style','find-citavi-duplicates','lookup-identifier','export-ris','list-attachments','export-attachment','pdf-extract-text','pdf-search-text','create-knowledge-item','update-knowledge-item','add-pdf-highlight','undo-knowledge','reorder-categories','reorder-organizer','add-subheading','set-citation-style','assign-groups','assign-keywords','add-reference-link','add-task','update-task','add-saved-search','undo-organize')][string]$Operation='status',
 [string]$Id,[string]$Field,[string]$ChangesFile,[string]$RecordFile,[string]$CategoryCommandFile,[string]$PersonCommandFile,[string]$RelationCommandFile,[string]$KnowledgeCommandFile,[string]$OrganizeCommandFile,
 [string]$LocationId,[string]$Kind,[string]$Query,[string]$TypeName,[string]$Identifier,[string]$IdentifierType,[string]$StartPage,[string]$EndPage,[string]$TriggerCache,[string]$AllowLinked,
 [Parameter(Position=1)][string]$PlanFile,[string]$ArchivePath,[string]$ArchiveEvidenceFile,[string]$CheckpointSnapshotFile,
 [ValidateSet('apply-batch','create-category-paths','assign-categories','rename-categories','import-record','rename-person','replace-reference-persons','merge-persons','undo','undo-persons','merge-periodicals','set-reference-periodical','set-parent-reference','convert-commentary','undo-relations','create-knowledge-item','update-knowledge-item','add-pdf-highlight','undo-knowledge','reorder-categories','reorder-organizer','add-subheading','set-citation-style','assign-groups','assign-keywords','add-reference-link','add-task','update-task','add-saved-search','undo-organize')][string]$TargetOperation='apply-batch',
 [Parameter(Position=2)][ValidatePattern('^[a-f0-9]{64}$')][string]$PlanSha256,
 [ValidatePattern('^[a-f0-9]{32}$')][string]$UndoRequestId,
 [ValidatePattern('^[a-f0-9]{32}$')][string]$OriginalSessionToken,
 [ValidatePattern('^[a-f0-9]{32}$')][string]$OriginalRequestId,
 [ValidateRange(0,2147483647)][int]$Offset=0,
 [ValidateRange(1,200)][int]$Limit=50,
 [ValidateRange(1,120)][int]$TimeoutSeconds=20
)
$ErrorActionPreference='Stop'
$Operation=$Operation.ToLowerInvariant()
if($Operation -eq 'restore'){
 if(!$OriginalSessionToken -or !$OriginalRequestId){throw 'Restore braucht OriginalSessionToken und OriginalRequestId aus dem geprueften Journal.'}
 foreach($name in @('Id','Field','ChangesFile','RecordFile','CategoryCommandFile','PersonCommandFile','RelationCommandFile','KnowledgeCommandFile','OrganizeCommandFile','LocationId','Kind','Query','TypeName','Identifier','IdentifierType','StartPage','EndPage','TriggerCache','AllowLinked','PlanFile','ArchivePath','ArchiveEvidenceFile','CheckpointSnapshotFile','TargetOperation','PlanSha256','UndoRequestId','Offset','Limit','TimeoutSeconds')){
  if($PSBoundParameters.ContainsKey($name)){throw 'Dieser Parameter gehoert nicht zum Restore-Aufruf.'}
 }
}elseif(($PSBoundParameters.ContainsKey('OriginalSessionToken') -and $Operation -notin @('undo-persons','undo-relations','undo-knowledge','undo-organize','plan','prepare-write-plan')) -or $PSBoundParameters.ContainsKey('OriginalRequestId')){
 throw 'OriginalSessionToken und OriginalRequestId sind nur fuer restore vorgesehen.'
}
if($PSBoundParameters.ContainsKey('CheckpointSnapshotFile') -and $Operation -notin @('speichern','save')){
 throw 'CheckpointSnapshotFile ist nur fuer speichern oder save vorgesehen.'
}

function ReadBridgeManifest([string]$path){
 $document=New-Object Xml.XmlDocument
 $document.XmlResolver=$null
 $settings=New-Object Xml.XmlReaderSettings
 $settings.DtdProcessing=[Xml.DtdProcessing]::Prohibit
 $settings.XmlResolver=$null
 $settings.MaxCharactersInDocument=65536
 try{
  $reader=[Xml.XmlReader]::Create($path,$settings)
  try{$document.Load($reader)}finally{$reader.Dispose()}
 }catch{throw 'Die Sitzungsdatei fehlt oder ist unlesbar. Starte das Makro dieser Laufzeit in Citavi erneut.'}
 if($null -eq $document.DocumentElement -or $document.DocumentElement.get_Name() -cne 'bridge'){throw 'Die Sitzungsdatei ist ungueltig. Starte das Makro dieser Laufzeit erneut.'}
 return ,$document.DocumentElement
}

$settingsPath=Join-Path $PSScriptRoot 'local-settings.json'
try{$configured=ConvertFrom-Json ([IO.File]::ReadAllText($settingsPath))}
catch{throw 'Die Laufzeit ist nicht eingerichtet. Erzeuge sie zuerst mit dem passenden Initialize-Skript.'}
foreach($name in @('projectName','projectPath','projectType','bridgeRoot','runtimeDirectory')){
 if($configured.$name -isnot [string] -or [string]::IsNullOrWhiteSpace($configured.$name)){
  throw 'Die Laufzeitkonfiguration ist unvollstaendig. Erzeuge diese Laufzeit neu.'
 }
}
if($configured.protocolVersion -ne 6 -or $configured.projectType -cnotin @('DesktopSQLite','DesktopCloud')){
 throw 'Die Laufzeitkonfiguration passt nicht zu diesem Client. Erzeuge diese Laufzeit neu.'
}
$runtime=[IO.Path]::GetFullPath($PSScriptRoot)
$root=[IO.Path]::GetFullPath($configured.bridgeRoot)
$expectedRoot=[IO.Path]::GetFullPath((Join-Path $runtime 'bridge-data'))
if(![string]::Equals([IO.Path]::GetFullPath($configured.runtimeDirectory),$runtime,[StringComparison]::OrdinalIgnoreCase) -or
 ![string]::Equals($root,$expectedRoot,[StringComparison]::OrdinalIgnoreCase)){
 throw 'Diese Laufzeit wurde verschoben oder umgebogen. Erzeuge sie am neuen Ort neu.'
}

function AssertBridgeIdentity([Xml.XmlElement]$manifest){
 $comparison=if($configured.projectType -ceq 'DesktopCloud'){[StringComparison]::Ordinal}else{[StringComparison]::OrdinalIgnoreCase}
 if($manifest.GetAttribute('version') -cne '6' -or $manifest.GetAttribute('attemptProtocol') -cne '1' -or
    $manifest.GetAttribute('projectName') -cne $configured.projectName -or
    $manifest.GetAttribute('projectType') -cne $configured.projectType -or
    ![string]::Equals($manifest.GetAttribute('projectPath'),$configured.projectPath,$comparison)){
  throw 'Die Sitzung passt nicht zum eingerichteten Projekt. Oeffne das richtige Projekt und starte dessen Makro.'
 }
 if($manifest.GetAttribute('state') -cne 'open'){
  throw 'Das Brueckenfenster ist geschlossen. Starte das Makro dieser Laufzeit in Citavi erneut.'
 }
}

$pointer=ReadBridgeManifest (Join-Path $root 'testproject-session.xml')
AssertBridgeIdentity $pointer
$token=$pointer.GetAttribute('session')
$key=$pointer.GetAttribute('projectKey')
if($token -cnotmatch '\A[a-f0-9]{32}\z' -or [string]::IsNullOrWhiteSpace($key)){
 throw 'Die Sitzungsbindung ist unvollstaendig. Starte das Makro erneut.'
}
$session=Join-Path $root $token
if(![string]::Equals($pointer.GetAttribute('directory'),$session,[StringComparison]::OrdinalIgnoreCase)){
 throw 'Der Sitzungsordner stimmt nicht. Erzeuge die Laufzeit neu und starte ihr Makro.'
}
$live=ReadBridgeManifest (Join-Path $session 'manifest.xml')
AssertBridgeIdentity $live
foreach($name in @('session','projectKey','processId','startedUtc')){
 if($live.GetAttribute($name) -cne $pointer.GetAttribute($name)){
  throw 'Die Sitzungsbindung hat sich geaendert. Pruefe das Brueckenfenster, bevor du erneut einen Auftrag gibst.'
 }
}
if(![string]::Equals($live.GetAttribute('directory'),$session,[StringComparison]::OrdinalIgnoreCase)){
 throw 'Der aktive Sitzungsordner stimmt nicht. Starte das Makro erneut.'
}
$processId=0
$stamp=[DateTimeOffset]::MinValue
if(![int]::TryParse($live.GetAttribute('processId'),[ref]$processId) -or $processId -le 0 -or
 ![DateTimeOffset]::TryParse($live.GetAttribute('startedUtc'),[Globalization.CultureInfo]::InvariantCulture,[Globalization.DateTimeStyles]::None,[ref]$stamp) -or
 $stamp.Offset -ne [TimeSpan]::Zero){
 throw 'Die Prozessbindung ist ungueltig. Starte das Makro erneut.'
}
$process=$null
try{
 try{$process=[Diagnostics.Process]::GetProcessById($processId)}
 catch [ArgumentException]{throw 'Citavi laeuft fuer diese Sitzung nicht mehr. Oeffne das Projekt und starte das Makro erneut.'}
 if($process.HasExited){throw 'Citavi wurde beendet. Oeffne das Projekt und starte das Makro erneut.'}
 try{$birth=$process.StartTime.ToUniversalTime()}
 catch{throw 'Der Citavi-Prozess laesst sich nicht sicher pruefen. Schliesse das alte Brueckenfenster und starte das Makro erneut.'}
 if($birth -gt $stamp.UtcDateTime){throw 'Die Sitzung ist veraltet und die Prozessnummer neu vergeben. Starte das Makro erneut.'}
}finally{if($null -ne $process){$process.Dispose()}}

$isOriginalConfigured=($configured.projectType -ceq 'DesktopCloud' -and $configured.mode -ceq 'CloudOriginalWrites' -and $configured.cloudOriginalWritesEnabled -is [bool] -and $configured.cloudOriginalWritesEnabled)
if($Operation -in @('plan','anwenden','abgleichen','speichern') -or ($Operation -ceq 'save' -and ($PSBoundParameters.ContainsKey('ArchivePath') -or $PSBoundParameters.ContainsKey('CheckpointSnapshotFile') -or ($isOriginalConfigured -and $PSBoundParameters.ContainsKey('ArchiveEvidenceFile'))))){
 $isTestCloud=($configured.projectType -ceq 'DesktopCloud' -and $configured.mode -ceq 'CloudTestWrites' -and $configured.cloudWritesEnabled -is [bool] -and $configured.cloudWritesEnabled -and ($null -eq $configured.cloudOriginalWritesEnabled -or ($configured.cloudOriginalWritesEnabled -is [bool] -and !$configured.cloudOriginalWritesEnabled)) -and $configured.cloudTestProjectConfirmed -is [bool] -and $configured.cloudTestProjectConfirmed)
 $isOriginalCloud=($configured.projectType -ceq 'DesktopCloud' -and $configured.mode -ceq 'CloudOriginalWrites' -and $configured.cloudOriginalWritesEnabled -is [bool] -and $configured.cloudOriginalWritesEnabled -and $configured.cloudWritesEnabled -is [bool] -and !$configured.cloudWritesEnabled -and ($null -eq $configured.cloudTestProjectConfirmed -or ($configured.cloudTestProjectConfirmed -is [bool] -and !$configured.cloudTestProjectConfirmed)))
 if(!$isTestCloud -and !$isOriginalCloud){throw 'Planbedienung nur im bestaetigten Cloud-Testmodus oder Cloud-Originalmodus.'}
 $planAction=if($Operation -ceq 'save'){'speichern'}else{$Operation}
 if($Operation -ceq 'save' -and (!$PlanFile -or !$PlanSha256)){throw 'Save mit ArchivePath, ArchiveEvidenceFile (Originalmodus) oder CheckpointSnapshotFile erfordert PlanFile, PlanSha256 und CheckpointSnapshotFile (verwende Bruecke.ps1 speichern <PlanFile> <PlanSha256> -ArchivePath <Archiv> -CheckpointSnapshotFile <Checkpoint>).'}
 $planArgs=@{Action=$planAction;SessionToken=$token;ProjectKey=$key;TimeoutSeconds=$TimeoutSeconds}
 foreach($name in @('TargetOperation','ChangesFile','RecordFile','CategoryCommandFile','PersonCommandFile','RelationCommandFile','KnowledgeCommandFile','OrganizeCommandFile','PlanFile','PlanSha256','ArchivePath','ArchiveEvidenceFile','CheckpointSnapshotFile','OriginalSessionToken','UndoRequestId')){if($PSBoundParameters.ContainsKey($name)){$planArgs[$name]=$PSBoundParameters[$name]}}
 & (Join-Path $runtime 'C5-Plan.ps1') @planArgs
 return
}
# The existing clients retain every publication, lock, identity and value guard.
$bound=@{SessionToken=$token;ProjectKey=$key}
if($Operation -eq 'restore'){
 & (Join-Path $runtime 'Restore-CitaviBridge.ps1') @bound -OriginalSessionToken $OriginalSessionToken -OriginalRequestId $OriginalRequestId
}else{
 $bound.Operation=$Operation
 if($Operation -in @('undo-persons','undo-relations','undo-knowledge','undo-organize','prepare-write-plan') -and $OriginalSessionToken){$bound.OriginalSessionToken=$OriginalSessionToken}
 foreach($name in @('Id','Field','ChangesFile','RecordFile','CategoryCommandFile','PersonCommandFile','RelationCommandFile','KnowledgeCommandFile','OrganizeCommandFile','LocationId','Kind','Query','TypeName','Identifier','IdentifierType','StartPage','EndPage','TriggerCache','AllowLinked','PlanFile','ArchiveEvidenceFile','TargetOperation','PlanSha256','UndoRequestId','Offset','Limit','TimeoutSeconds')){
  if($PSBoundParameters.ContainsKey($name)){$bound[$name]=$PSBoundParameters[$name]}
 }
 & (Join-Path $runtime 'Invoke-CitaviBridge.ps1') @bound
}
