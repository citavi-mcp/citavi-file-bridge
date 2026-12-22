[CmdletBinding()]
param(
 [Parameter(Mandatory)][string]$RootDirectory,
 [ValidateSet('Prepare','Inspect','Configure','Collect','Plan','Apply','Save','Observe','RestartCompare','ResumeSession')][string]$Action='Inspect',
 [string]$ProjectName='CitaviBridgeTest-C5-Matrix',[string]$PdfFile,[string]$ArchivePath,
 [string]$ManifestSha256,[string]$ApprovedPlanSha256,[ValidateSet("matched","missing","different","not-checked")][string]$ObservationOutcome,[string]$ObservedPlanSha256,[string]$Observation,[string]$ObservedAtUtc,[string]$NewSessionToken,
 [string]$ConfirmedTestCloudId,[switch]$ConfirmSyntheticC5Binding,[switch]$ConfirmSyntheticC5Run
)
$ErrorActionPreference='Stop'
$Action=@{Prepare='Prepare';Inspect='Inspect';Configure='Configure';Collect='Collect';Plan='Plan';Apply='Apply';Save='Save';Observe='Observe';RestartCompare='RestartCompare';ResumeSession='ResumeSession'}[$Action]
function Full([string]$p){if([string]::IsNullOrWhiteSpace($p) -or $p.StartsWith('\\') -or $p.StartsWith('//')){throw 'Lokaler Pfad ohne Datenstrom erforderlich.'};$f=[IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($p));if($f.Length -lt 3 -or $f.StartsWith('\\') -or $f.Substring(2).Contains(':')){throw 'Lokaler Pfad ohne Datenstrom erforderlich.'};return $f}
function Bytes([string]$p,[long]$max=8388608){$s=[IO.File]::Open($p,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read);try{if($s.Length -gt $max){throw 'Eingabe zu gross.'};$m=New-Object IO.MemoryStream;$s.CopyTo($m);return ,$m.ToArray()}finally{if($m){$m.Dispose()};$s.Dispose()}}
function Digest([byte[]]$b){$h=[Security.Cryptography.SHA256]::Create();try{return [BitConverter]::ToString($h.ComputeHash($b)).Replace('-','').ToLowerInvariant()}finally{$h.Dispose()}}
function Json([byte[]]$b){return ConvertFrom-Json ([Text.UTF8Encoding]::new($false,$true).GetString($b).TrimStart([char]0xFEFF))}
function Xml([byte[]]$b){$c=New-Object Xml.XmlReaderSettings;$c.DtdProcessing=[Xml.DtdProcessing]::Prohibit;$c.XmlResolver=$null;$c.MaxCharactersInDocument=67108864;$s=New-Object IO.MemoryStream(,$b);$r=[Xml.XmlReader]::Create($s,$c);try{$d=New-Object Xml.XmlDocument;$d.XmlResolver=$null;$d.Load($r);return ,$d}finally{$r.Dispose();$s.Dispose()}}
function NewFile([string]$p,[byte[]]$b){$s=[IO.File]::Open($p,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None);try{$s.Write($b,0,$b.Length);$s.Flush($true)}finally{$s.Dispose()}}
function ReplaceFile([string]$source,[string]$destination){
 $replaced=$false
 try{
  for($attempt=0;$attempt -lt 5;$attempt++){
   try{
    [IO.File]::Replace($source,$destination,[NullString]::Value)
    $replaced=$true;break
   }catch [IO.IOException],[UnauthorizedAccessException]{
    if($attempt -eq 4){throw}
    Start-Sleep -Milliseconds (50*($attempt+1))
   }
  }
 }finally{
  if(!$replaced -and (Test-Path -LiteralPath $source)){Remove-Item -LiteralPath $source -Force -ErrorAction SilentlyContinue}
 }
}
function Cs([string]$s){return '@"'+$s.Replace('"','""')+'"'}
$utf8=[Text.UTF8Encoding]::new($false,$true);$root=Full $RootDirectory;$repo=Full (Join-Path $PSScriptRoot '..')
if(!(Test-Path -LiteralPath (Join-Path $root 'PLAN.md')) -or !(Test-Path -LiteralPath (Join-Path $root 'FORTSCHRITT.md'))){throw 'Expliziter Projekt-Testordner mit PLAN.md/FORTSCHRITT.md erforderlich.'}
$bridge=Join-Path $root 'Bruecke';$diagnose=Join-Path $bridge 'Diagnose';$runtime=Join-Path $bridge 'C5';$evidence=Join-Path (Join-Path $root 'Nachweise') 'C5-Identitaet.xml';$macro=Join-Path $diagnose 'C5-Identitaet.cs';$pdf=Join-Path $diagnose 'C5-Test.pdf';$launcher=Join-Path $bridge 'C5-Start.ps1';$bundlePath=Join-Path $diagnose 'C5-Start.json';$setupPath=Join-Path $runtime 'C5-Einrichtung.json'
function SourceRows {
 $c5Files=@(
  'src\C5IdentityInspection.cs.in',
  'src\CitaviBridge.cs.in',
  'src\CloudAttachmentUpload.cs',
  'src\Invoke-CitaviBridge.ps1.in',
  'src\PeopleEdits.cs',
  'src\RelationEdits.cs',
  'src\ReadAndInspect.cs',
  'src\KnowledgeAndPdfEdits.cs',
  'src\OrganizeAndStyleEdits.cs',
  'src\Restore-CitaviBridge.ps1.in',
  'src\WritePlans.cs',
  'src\core-version.json',
  'scripts\Bruecke.ps1',
  'scripts\C5-Matrix.ps1',
  'scripts\C5-Plan.ps1',
  'scripts\Importtest.ps1',
  'scripts\Initialize-CloudBridge.ps1',
  'scripts\Lesetest.ps1',
  'scripts\Matrix-befuellen.ps1',
  'scripts\Prepare-C5Matrix.ps1',
  'scripts\Pruefe-Auftrag.ps1',
  'scripts\Pruefe-Planarchiv.ps1',
  'scripts\Server-Test-vorbereiten.ps1',
  'scripts\Sicherung-pruefen.ps1',
  'scripts\Snapshot-vergleichen.ps1',
  'scripts\Start-C5Matrix.ps1',
  'scripts\Word-Rueckweg-pruefen.ps1'
 )
 $rows=@();foreach($rel in $c5Files){$full=Join-Path $repo $rel;if(!(Test-Path -LiteralPath $full -PathType Leaf)){throw ('C5-Quelldatei fehlt: '+$rel)};$rows+=@{file=$rel;sha256=(Digest (Bytes $full))}};return ,$rows
}
if($Action -ceq 'Prepare'){
 if($ProjectName -isnot [string] -or !$ProjectName.StartsWith('CitaviBridgeTest-C5-',[StringComparison]::Ordinal)){throw 'Nur neuer C5-Testname erlaubt.'};[void][Xml.XmlConvert]::VerifyXmlChars($ProjectName)
 if(!$PdfFile){throw 'Neue synthetische Test-PDF angeben.'};$pdfBytes=Bytes (Full $PdfFile) 26214400;if($pdfBytes.Length -lt 8 -or [Text.Encoding]::ASCII.GetString($pdfBytes,0,5) -cne '%PDF-'){throw 'PDF-Header fehlt.'}
 foreach($p in @($macro,$pdf,$launcher,$bundlePath)){if(Test-Path -LiteralPath $p){throw 'C5-Startvorbereitung existiert teilweise/bereits; erhalten und auswerten.'}}
 $template=[IO.File]::ReadAllText((Join-Path $repo 'src\C5IdentityInspection.cs.in'));$values=@{'{{PROJECT_NAME_LITERAL}}'=(Cs $ProjectName);'{{EVIDENCE_FILE_LITERAL}}'=(Cs $evidence)}
 $code=[regex]::Replace($template,'\{\{[A-Z_]+\}\}',[Text.RegularExpressions.MatchEvaluator]{param($m)if(!$values.ContainsKey($m.Value)){throw 'Unbekannter Platzhalter.'};$values[$m.Value]})
 $source64=[Convert]::ToBase64String($utf8.GetBytes((Join-Path $PSScriptRoot 'Start-C5Matrix.ps1')))
 $wrapper=@'
[CmdletBinding()]
param([ValidateSet('Inspect','Configure','Collect','Plan','Apply','Save','Observe','RestartCompare','ResumeSession')][string]$Action='Inspect',
 [string]$ArchivePath,[string]$ManifestSha256,[string]$ApprovedPlanSha256,[ValidateSet("matched","missing","different","not-checked")][string]$ObservationOutcome,[string]$ObservedPlanSha256,[string]$Observation,[string]$ObservedAtUtc,[string]$NewSessionToken,
 [string]$ConfirmedTestCloudId,[switch]$ConfirmSyntheticC5Binding,[switch]$ConfirmSyntheticC5Run)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$source=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{{SOURCE_BASE64}}'))
& $source -RootDirectory $root @PSBoundParameters
'@
 $wrapper=$wrapper.Replace('{{SOURCE_BASE64}}',$source64);$t=$null;$errors=$null;[void][Management.Automation.Language.Parser]::ParseInput($wrapper,[ref]$t,[ref]$errors);if($errors.Count){throw 'Starter nicht parsebar.'}
 $bom=[Text.UTF8Encoding]::new($true);$macroBytes=$bom.GetPreamble()+$utf8.GetBytes($code);$wrapperBytes=$bom.GetPreamble()+$utf8.GetBytes($wrapper)
 $bundle=[ordered]@{control=@{schema=1;state='offline-start-prepared';runtimeConfigured=$false;projectMutationAttempted=$false;remoteVerified=$false};data=@{root=$root;projectName=$ProjectName;identityEvidence=$evidence;runtime=$runtime;sources=(SourceRows);artifacts=@(@{file=$macro;sha256=(Digest $macroBytes)},@{file=$pdf;sha256=(Digest $pdfBytes)},@{file=$launcher;sha256=(Digest $wrapperBytes)})}}
 foreach($p in @($diagnose,(Split-Path $evidence -Parent))){[void][IO.Directory]::CreateDirectory($p)};NewFile $macro $macroBytes;NewFile $pdf $pdfBytes;NewFile $launcher $wrapperBytes;NewFile $bundlePath ($utf8.GetBytes((ConvertTo-Json -InputObject $bundle -Depth 8)))
 [pscustomobject]@{control=$bundle.control;data=@{identityMacro=$macro;identityEvidence=$evidence;starter=$launcher;pdf=$pdf;expectedProject=$ProjectName;runtime=$runtime}};return
}
$bundle=Json (Bytes $bundlePath);if($bundle.control.schema -ne 1 -or $bundle.control.state -cne 'offline-start-prepared' -or $bundle.data.root -ine $root -or $bundle.data.runtime -ine $runtime -or $bundle.data.identityEvidence -ine $evidence -or !$bundle.data.projectName.StartsWith('CitaviBridgeTest-C5-',[StringComparison]::Ordinal)){throw 'Gebundene unveraenderte C5-Startvorbereitung erforderlich.'}
$sources=SourceRows
$driftList=New-Object 'Collections.Generic.List[string]'
foreach($s in $sources){$match=@($bundle.data.sources|Where-Object {$_.file -ceq $s.file});if($match.Count -ne 1 -or $match[0].sha256 -cne $s.sha256){$driftList.Add($s.file)}}
foreach($old in @($bundle.data.sources)){$match=@($sources|Where-Object {$_.file -ceq $old.file});if($match.Count -ne 1 -and !$driftList.Contains($old.file)){$driftList.Add($old.file)}}
$driftFiles=@($driftList|Sort-Object -Unique)
$sourceDrift=($driftFiles.Count -gt 0)
if($sourceDrift -and $Action -cne 'Inspect'){throw ('Quellstand weicht von der Startvorbereitung ab ('+($driftFiles -join ', ')+'); keine automatische Aktualisierung.')}
$verifiedAssets=@{};foreach($p in @($macro,$pdf,$launcher)){$match=@($bundle.data.artifacts|Where-Object {$_.file -ieq $p});$bytes=Bytes $p 26214400;if($match.Count -ne 1 -or (Digest $bytes) -cne $match[0].sha256){throw 'Startdatei wurde veraendert.'};$verifiedAssets[$p]=$bytes}
if($Action -ceq 'Inspect' -and !(Test-Path -LiteralPath $setupPath)){
 [pscustomobject]@{control=@{state=if(Test-Path -LiteralPath $runtime){'stopped-partial-configuration'}elseif(Test-Path -LiteralPath $evidence){'needs-offline-configuration'}else{'needs-user-identity-inspection'};projectMutationAttempted=$false;remoteVerified=$false};data=@{identityMacro=$macro;identityEvidence=$evidence;expectedProject=$bundle.data.projectName;starter=$launcher;runtime=$runtime;sourceDrift=$sourceDrift;sourceDriftFiles=$driftFiles}};return
}
if($Action -ceq 'Configure'){
 if(!$ConfirmSyntheticC5Binding -or !$ArchivePath){throw 'Explizite C5-Testbindung und frisches Archiv erforderlich; keine Einrichtung erzeugt.'};if(Test-Path -LiteralPath $runtime){throw 'C5-Laufzeit existiert teilweise/bereits; nicht ueberschreiben.'}
 $identityBytes=Bytes $evidence 65536;$id=(Xml $identityBytes).DocumentElement;$time=[DateTime]::MinValue;$total=0
 if($id.get_Name() -cne 'c5Identity' -or $id.NamespaceURI -or $id.GetAttribute('name') -cne $bundle.data.projectName -or $id.GetAttribute('type') -cne 'DesktopCloud' -or $id.GetAttribute('cloudId') -cnotmatch '\A[a-z][a-z0-9]{30,60}\z' -or $id.GetAttribute('projectPath') -cne ('cloud:'+$id.GetAttribute('cloudId')) -or !$id.GetAttribute('projectKey') -or $id.GetAttribute('permission') -cne 'Write' -or $id.GetAttribute('readOnlyInspection') -cne 'true' -or $id.GetAttribute('projectMutationAttempted') -cne 'false' -or $id.GetAttribute('readScope') -cne 'cloud-sdk-cache' -or $id.GetAttribute('remoteVerified') -cne 'false' -or $id.GetAttribute('dirty') -cne 'false' -or $id.GetAttribute('unsavedChangesCount') -cne '0' -or $id.GetAttribute('saveFaulted') -cne 'false' -or $id.GetAttribute('initialized') -cne 'true' -or $id.GetAttribute('fixtureReady') -cne 'true' -or ![int]::TryParse($id.GetAttribute('references'),[ref]$total) -or $total -lt 2 -or $total -gt 2000 -or ![DateTime]::TryParse($id.GetAttribute('observedUtc'),[Globalization.CultureInfo]::InvariantCulture,[Globalization.DateTimeStyles]::RoundtripKind,[ref]$time) -or $time.Kind -ne [DateTimeKind]::Utc -or $time -gt [DateTime]::UtcNow -or [DateTime]::UtcNow-$time -gt [TimeSpan]::FromHours(24)){throw 'Passender sauberer C5-Cachebeleg maximal24Stunden alt erforderlich.'}
 if($ConfirmedTestCloudId -cnotmatch '\A[a-z][a-z0-9]{30,60}\z' -or $ConfirmedTestCloudId -cne $id.GetAttribute('cloudId')){throw 'Separat bestaetigte stabile C5-Test-ID stimmt nicht mit dem Cachebeleg ueberein.'}
 $original=Join-Path (Join-Path $root 'Nachweise') 'Original-Identitaet.xml';$old=(Xml (Bytes $original 65536)).DocumentElement
 if($old.get_Name() -cne 'cloudIdentityInspection' -or $old.NamespaceURI -or $old.GetAttribute('type') -cne 'DesktopCloud' -or $old.GetAttribute('readOnlyInspection') -cne 'true' -or $old.GetAttribute('projectMutationAttempted') -cne 'false' -or $old.GetAttribute('cloudId') -cnotmatch '\A[a-z][a-z0-9]{30,60}\z'){throw 'Gueltiger unabhaengiger Original-ID-Ausschlussbeleg erforderlich.'}
 if($old.GetAttribute('cloudId') -ceq $id.GetAttribute('cloudId')){throw 'Original-ID bleibt gesperrt, unabhaengig vom Namen.'}
 $archive=Full $ArchivePath;$lease=[IO.File]::Open($archive,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
 try{
 $checked=& (Join-Path $PSScriptRoot 'Sicherung-pruefen.ps1') -ArchivePath $archive
 if(!$checked.crcVerified -or !$checked.sqliteHeaderVerified){throw 'Archiv-CRC oder SQLite-Dateikopf nicht bestaetigt.'}
 Add-Type -AssemblyName System.IO.Compression;$zip=[IO.Compression.ZipArchive]::new($lease,[IO.Compression.ZipArchiveMode]::Read,$true)
 try{$info=$zip.GetEntry('ArchiveInfo.json');if(!$info -or $info.Length -gt 65536){throw 'ArchiveInfo fehlt/zu gross.'};$s=$info.Open();$m=New-Object IO.MemoryStream;try{$s.CopyTo($m);$archiveInfo=Json $m.ToArray()}finally{$m.Dispose();$s.Dispose()}}finally{$zip.Dispose()}
 $created=[DateTimeOffset]::MinValue;if($archiveInfo.OriginalProjectName -cne $bundle.data.projectName -or $archiveInfo.ArchiveDateTime -isnot [string] -or ![DateTimeOffset]::TryParse($archiveInfo.ArchiveDateTime,[Globalization.CultureInfo]::InvariantCulture,[Globalization.DateTimeStyles]::RoundtripKind,[ref]$created) -or $created -gt [DateTimeOffset]::UtcNow -or [DateTimeOffset]::UtcNow-$created -gt [TimeSpan]::FromHours(24)){throw 'Archivname oder Archivzeit unpassend; kein Dateizeitstempel als Ersatz.'}
 $generated=& (Join-Path $PSScriptRoot 'Initialize-CloudBridge.ps1') -CloudProjectId $id.GetAttribute('cloudId') -ProjectName $bundle.data.projectName -RuntimeDirectory $runtime -EnableCloudTestWrites -ConfirmCloudTestProject
 $config=Json (Bytes $generated.Settings);$import=Join-Path $config.importSourceDirectory 'c5-test.pdf';NewFile $import $verifiedAssets[$pdf]
 $runtimeFiles=@();foreach($f in Get-ChildItem -LiteralPath $runtime -File){$runtimeFiles+=@{file=$f.FullName;sha256=(Digest (Bytes $f.FullName))}};$runtimeFiles+=@{file=$import;sha256=(Digest (Bytes $import 26214400))}
 $setup=[ordered]@{control=@{schema=1;state='offline-configured-not-started';projectMutationAttempted=$false;remoteVerified=$false;archiveIntegrityChecked=$true;archiveIdentityMappingVerified=$false};data=@{root=$root;runtime=$runtime;projectName=$id.GetAttribute('name');cloudId=$id.GetAttribute('cloudId');projectKey=$id.GetAttribute('projectKey');referenceCount=$total;identitySha256=(Digest $identityBytes);archive=$archive;archiveSha256=$checked.archiveSha256;archiveCreatedUtc=$created.UtcDateTime.ToString('o');files=$runtimeFiles;pdf=$import}}
 NewFile $setupPath ($utf8.GetBytes((ConvertTo-Json -InputObject $setup -Depth 8)));[pscustomobject]@{control=$setup.control;data=@{macro=$generated.Macro;runtime=$runtime;starter=$launcher}};return
 }finally{$lease.Dispose()}
}
$setup=Json (Bytes $setupPath);if($setup.control.schema -ne 1 -or $setup.control.state -cne 'offline-configured-not-started' -or $setup.data.root -ine $root -or $setup.data.runtime -ine $runtime -or $setup.data.projectName -cne $bundle.data.projectName -or $setup.data.identitySha256 -cne (Digest (Bytes $evidence 65536))){throw 'Unveraenderte C5-Einrichtung erforderlich.'}
foreach($file in $setup.data.files){if(!(Full $file.file).StartsWith($runtime.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) -or (Digest (Bytes $file.file 26214400)) -cne $file.sha256){throw 'C5-Laufzeitdatei wurde veraendert.'}}
if($Action -ceq 'Collect'){
 if(!$ConfirmSyntheticC5Run){throw 'Lesender Live-Start muss ausdruecklich bestaetigt sein.'};$receipt=Join-Path $runtime 'C5-Sammlung.json';if((Test-Path -LiteralPath $receipt) -or (Test-Path -LiteralPath (Join-Path $runtime 'C5-Eingaben'))){throw 'Sammlung existiert; auswerten, nicht wiederholen.'}
 # Reload the fixed private configuration; never infer a cloud project from the pointer.
 $config=Json (Bytes (Join-Path $runtime 'local-settings.json') 65536)
 $pointer=(Xml (Bytes (Join-Path $config.bridgeRoot 'testproject-session.xml') 65536)).DocumentElement
 if($pointer.get_Name() -cne 'bridge' -or $pointer.GetAttribute('state') -cne 'open' -or $pointer.GetAttribute('implementationVersion') -cne '10.1-rc15' -or $pointer.GetAttribute('planProtocol') -cne '1' -or $pointer.GetAttribute('projectName') -cne $setup.data.projectName -or $pointer.GetAttribute('projectPath') -cne ('cloud:'+$setup.data.cloudId) -or $pointer.GetAttribute('projectKey') -cne $setup.data.projectKey -or $pointer.GetAttribute('session') -cnotmatch '\A[a-f0-9]{32}\z'){throw 'Passendes laufendes C5-Makro erforderlich.'}
 $sessionToken=$pointer.GetAttribute('session')
 $manifestPath=Join-Path (Join-Path $config.bridgeRoot $sessionToken) 'manifest.xml'
 if(!(Test-Path -LiteralPath $manifestPath -PathType Leaf)){throw 'Sitzungsmanifest (manifest.xml) fehlt; keine Sammlung gestartet.'}
 $live=(Xml (Bytes $manifestPath 65536)).DocumentElement
 if($live.get_Name() -cne 'bridge' -or $live.GetAttribute('state') -cne 'open' -or $live.GetAttribute('implementationVersion') -cne '10.1-rc15' -or $live.GetAttribute('planProtocol') -cne '1' -or $live.GetAttribute('session') -cne $sessionToken -or $live.GetAttribute('projectName') -cne $setup.data.projectName -or $live.GetAttribute('projectPath') -cne ('cloud:'+$setup.data.cloudId) -or $live.GetAttribute('projectKey') -cne $setup.data.projectKey){throw 'Sitzungsmanifest ist geschlossen oder passt nicht zum gebundenen C5-Projekt; keine Sammlung gestartet.'}
 foreach($attr in @('processId','startedUtc')){if($pointer.GetAttribute($attr) -and $live.GetAttribute($attr) -cne $pointer.GetAttribute($attr)){throw 'Sitzungs-Prozessbindung weicht zwischen Zeiger und Manifest ab; keine Sammlung gestartet.'}}
 $procId=0;$stamp=[DateTimeOffset]::MinValue
 if(![int]::TryParse($live.GetAttribute('processId'),[ref]$procId) -or $procId -le 0 -or ![DateTimeOffset]::TryParse($live.GetAttribute('startedUtc'),[Globalization.CultureInfo]::InvariantCulture,[Globalization.DateTimeStyles]::RoundtripKind,[ref]$stamp) -or $stamp.Offset -ne [TimeSpan]::Zero){throw 'Prozessbindung in manifest.xml fehlt oder ist ungueltig; keine Sammlung gestartet.'}
 $proc=$null
 try{
  try{$proc=[Diagnostics.Process]::GetProcessById($procId)}
  catch [ArgumentException]{throw 'Citavi laeuft fuer diese Sitzung nicht mehr; keine Sammlung gestartet.'}
  if($proc.HasExited){throw 'Citavi-Prozess wurde beendet; keine Sammlung gestartet.'}
  try{$birth=$proc.StartTime.ToUniversalTime()}catch{throw 'Citavi-Prozess laesst sich nicht sicher pruefen; keine Sammlung gestartet.'}
  if($birth -gt $stamp.UtcDateTime){throw 'Sitzung ist veraltet (Prozessnummer neu vergeben); keine Sammlung gestartet.'}
 }finally{if($null -ne $proc){$proc.Dispose()}}
 $document=[ordered]@{control=[ordered]@{schema=1;state='read-collection-started';projectMutationAttempted=$false;remoteVerified=$false};data=[ordered]@{session=$sessionToken;operations=@();error=$null}}
 $state=$document.control;$collection=$document.data
 NewFile $receipt ($utf8.GetBytes((ConvertTo-Json -InputObject $document -Depth 8)))
 function SaveReceipt {$tmp=$receipt+'.'+[guid]::NewGuid().ToString('N')+'.tmp';NewFile $tmp ($utf8.GetBytes((ConvertTo-Json -InputObject $document -Depth 8)));ReplaceFile $tmp $receipt}
 try{
  $replyFiles=@();$requests=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
  foreach($op in @('status','snapshot')){
   $collection.operations+=@{operation=$op;state='attempted';requestId=$null};SaveReceipt
   $raw=& (Join-Path $runtime 'Invoke-CitaviBridge.ps1') -SessionToken $collection.session -ProjectKey $setup.data.projectKey -Operation $op -TimeoutSeconds 20;$r=(Xml ($utf8.GetBytes(($raw -join "`n")))).DocumentElement
   if($r.get_Name() -cne 'result' -or $r.GetAttribute('ok') -cne 'true' -or $r.GetAttribute('session') -cne $collection.session -or $r.GetAttribute('projectKey') -cne $setup.data.projectKey -or $r.GetAttribute('projectPath') -cne $config.projectPath -or $r.GetAttribute('readScope') -cne 'cloud-sdk-cache' -or $r.GetAttribute('remoteVerified') -cne 'false' -or $r.GetAttribute('requestId') -cnotmatch '\A[a-f0-9]{32}\z' -or !$requests.Add($r.GetAttribute('requestId'))){throw 'Lesebindung ungueltig.'}
   if($op -ceq 'status' -and ($r.GetAttribute('name') -cne $setup.data.projectName -or $r.GetAttribute('type') -cne 'DesktopCloud' -or $r.GetAttribute('total') -cne ([string]$setup.data.referenceCount) -or $r.GetAttribute('dirty') -ine 'False' -or $r.GetAttribute('writes') -ine 'False' -or @($r.SelectNodes('cloudReadiness')).Count -ne 1 -or $r.SelectSingleNode('cloudReadiness').GetAttribute('writeCheckbox') -ine 'False' -or $r.GetAttribute('permanentSaveBlocked') -cne 'false')){throw 'Sauberer Teststatus mit ausgeschalteter Schreibfreigabe erforderlich.'}
   $replyFiles+=Join-Path (Join-Path $config.bridgeRoot $collection.session) ($r.GetAttribute('requestId')+'.response.xml');$collection.operations[-1].state='response-received';$collection.operations[-1].requestId=$r.GetAttribute('requestId');SaveReceipt
  }
  $prepared=& (Join-Path $PSScriptRoot 'Prepare-C5Matrix.ps1') -RuntimeDirectory $runtime -StatusFile $replyFiles[0] -SnapshotResponseFile $replyFiles[1] -PdfFile $setup.data.pdf -ConfirmSyntheticPreparation
  $state.state='inputs-prepared-not-applied';SaveReceipt;$prepared;return
 }catch{$state.state='stopped-read-collection';$collection.error=$_.Exception.Message;SaveReceipt;throw}
}
if($Action -ceq 'Inspect' -and !(Test-Path -LiteralPath (Join-Path $runtime 'C5-Eingaben\Matrix.json'))){[pscustomobject]@{control=@{state=if(Test-Path -LiteralPath (Join-Path $runtime 'C5-Sammlung.json')){'stopped-incomplete-read-collection'}else{'needs-user-macro-start-and-read-collection'};projectMutationAttempted=$false;remoteVerified=$false};data=@{macro=(Join-Path $runtime 'CitaviBridge.cs');starter=$launcher;sourceDrift=$sourceDrift;sourceDriftFiles=$driftFiles}};return}
$arguments=@{RuntimeDirectory=$runtime;Action=$Action};foreach($name in @('ManifestSha256','ApprovedPlanSha256','ArchivePath','ObservationOutcome','ObservedPlanSha256','Observation','ObservedAtUtc','NewSessionToken','ConfirmSyntheticC5Run')){if($PSBoundParameters.ContainsKey($name)){$arguments[$name]=$PSBoundParameters[$name]}}
$result=& (Join-Path $PSScriptRoot 'C5-Matrix.ps1') @arguments
if($Action -ceq 'Inspect' -and $result -and $result.data -is [hashtable]){$result.data['sourceDrift']=$sourceDrift;$result.data['sourceDriftFiles']=$driftFiles}
$result
