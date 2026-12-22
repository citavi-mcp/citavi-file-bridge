[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$runtime=[IO.Path]::GetFullPath($PSScriptRoot);$b=Join-Path $runtime 'Bruecke.ps1'
$settings=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $runtime 'local-settings.json'),[Text.UTF8Encoding]::new($false,$true)))
if($settings.runtimeDirectory -ine $runtime -or $settings.bridgeRoot -ine (Join-Path $runtime 'bridge-data') -or $settings.projectName -cne 'CitaviBridgeTest-Matrix' -or $settings.projectType -cne 'DesktopCloud' -or $settings.mode -cne 'CloudTestWrites' -or $settings.cloudWritesEnabled -ne $true -or $settings.cloudTestProjectConfirmed -ne $true){throw 'Nur die fest gebundene bestaetigte Cloud-Testmatrix ist zugelassen.'}
$report=Join-Path $runtime 'Server-Test.json';$output=Join-Path $runtime 'Server-Test-Daten'
if((Test-Path -LiteralPath $report) -or (Test-Path -LiteralPath $output)){throw 'Server-Testvorbereitung existiert bereits; auswerten, nicht automatisch wiederholen.'}
$seed=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $runtime 'Matrix-Anlage.json'),[Text.UTF8Encoding]::new($false,$true)))
if($seed.state -cne 'sdk-seed-completed' -or $seed.projectPath -cne $settings.projectPath -or @($seed.records).Count -ne 50 -or $seed.pendingRecord){throw 'Abgeschlossene gebundene 50-Titel-Matrix fehlt.'}
$pdfRecords=@($seed.records|Where-Object {@($_.attachments).Count -gt 0})
if($pdfRecords.Count -ne 3){throw 'Genau drei angelegte Titel mit PDF-Belegen erforderlich.'}
$seedIds=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
foreach($row in $seed.records){$id=[guid]::Empty;if(![guid]::TryParse([string]$row.referenceId,[ref]$id) -or $id -eq [guid]::Empty -or !$seedIds.Add([string]$row.referenceId)){throw '50 eindeutige Ausgangstitel-IDs erforderlich.'}}
$ids=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal);$locations=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
foreach($row in $pdfRecords){$id=[guid]::Empty;$loc=[guid]::Empty;if(![guid]::TryParse([string]$row.referenceId,[ref]$id) -or $id -eq [guid]::Empty -or !$ids.Add([string]$row.referenceId) -or @($row.attachments).Count -ne 1 -or ![guid]::TryParse([string]$row.attachments[0].locationId,[ref]$loc) -or $loc -eq [guid]::Empty -or !$locations.Add([string]$row.attachments[0].locationId) -or $row.attachments[0].sha256 -isnot [string] -or $row.attachments[0].sha256 -cnotmatch '^[a-f0-9]{64}$' -or $row.title -isnot [string] -or $row.title -cnotmatch '^Citavi Matrix [0-9]{3}$' -or $row.categoryKey -cnotin @('p1','p2','p3')){throw 'Unvollstaendige oder mehrdeutige PDF-Titelbelege.'}}
$evidence=[ordered]@{schema=1;state='preparing';projectPath=$settings.projectPath;session=$null;projectKey=$null;operations=@();outputs=@();error=$null;projectMutationAttempted=$false;remoteVerified=$false;independentWebVerificationPerformed=$false}
$f=[IO.File]::Open($report,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None);$f.Dispose()
function Persist {$tmp=$report+'.'+[guid]::NewGuid().ToString('N')+'.tmp';[IO.File]::WriteAllText($tmp,(ConvertTo-Json -InputObject $evidence -Depth 8),[Text.UTF8Encoding]::new($false,$true));[IO.File]::Replace($tmp,$report,[NullString]::Value)}
Persist
$requests=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
function ReadCall([string]$op){
 if($op -cnotin @('status','snapshot')){throw 'Nur die zwei festen Leseoperationen sind zugelassen.'}
 $r=[xml](& $b $op -TimeoutSeconds 20);$node=$r.DocumentElement
 if($node.get_Name() -cne 'result' -or $node.GetAttribute('ok') -cne 'true' -or $node.GetAttribute('projectPath') -cne $settings.projectPath -or $node.GetAttribute('session') -cnotmatch '^[a-f0-9]{32}$' -or $node.GetAttribute('requestId') -cnotmatch '^[a-f0-9]{32}$' -or !$requests.Add($node.GetAttribute('requestId')) -or !$node.GetAttribute('projectKey') -or $node.GetAttribute('readScope') -cne 'cloud-sdk-cache' -or $node.GetAttribute('remoteVerified') -cne 'false'){throw 'Lesebindung ungueltig.'}
 if($evidence.session -and ($evidence.session -cne $node.GetAttribute('session') -or $evidence.projectKey -cne $node.GetAttribute('projectKey'))){throw 'Sitzungs- oder Projektschluesselwechsel.'}
 $evidence.session=$node.GetAttribute('session');$evidence.projectKey=$node.GetAttribute('projectKey');$evidence.operations+=@{operation=$op;requestId=$node.GetAttribute('requestId')};Persist;return ,$r
}
function XmlFile([string]$path){$cfg=New-Object Xml.XmlReaderSettings;$cfg.DtdProcessing=[Xml.DtdProcessing]::Prohibit;$cfg.XmlResolver=$null;$cfg.MaxCharactersInDocument=67108864;$reader=[Xml.XmlReader]::Create($path,$cfg);try{$d=New-Object Xml.XmlDocument;$d.XmlResolver=$null;$d.Load($reader);return ,$d}finally{$reader.Dispose()}}
function HashFile([string]$path){$f=[IO.File]::OpenRead($path);$sha=[Security.Cryptography.SHA256]::Create();try{return [BitConverter]::ToString($sha.ComputeHash($f)).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose();$f.Dispose()}}
function NewFile([string]$path,[byte[]]$bytes){$f=[IO.File]::Open($path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None);try{$f.Write($bytes,0,$bytes.Length);$f.Flush($true)}finally{$f.Dispose()};$evidence.outputs+=@{path=$path;sha256=(HashFile $path)};Persist}
try{
 $status=ReadCall status;$ready=$status.result.SelectSingleNode('cloudReadiness');$total=0
 if($status.result.GetAttribute('name') -cne 'CitaviBridgeTest-Matrix' -or $status.result.GetAttribute('type') -cne 'DesktopCloud' -or ![int]::TryParse($status.result.GetAttribute('total'),[ref]$total) -or $total -notin @(50,55) -or $status.result.GetAttribute('dirty') -ine 'False' -or !$ready -or $ready.GetAttribute('available') -ine 'True' -or $ready.GetAttribute('initialized') -ine 'True' -or $ready.GetAttribute('readPermission') -ine 'True' -or $ready.GetAttribute('configuredWrites') -ine 'True' -or $ready.GetAttribute('dirty') -ine 'False' -or $ready.GetAttribute('unsavedChangesCount') -cne '0'){throw 'Saubere initialisierte Testmatrix mit 50 oder 55 Titeln erforderlich.'}
 $snapshot=ReadCall snapshot;$path=[IO.Path]::GetFullPath($snapshot.result.GetAttribute('file'));$prefix=(Join-Path $settings.bridgeRoot $evidence.session).TrimEnd('\')+'\'
 if(!$path.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)){throw 'Snapshot ausserhalb der Sitzung.'}
 $d=XmlFile $path;if($d.DocumentElement.get_Name() -cne 'CitaviExchangeData' -or $d.DocumentElement.NamespaceURI -or $d.SelectNodes('/CitaviExchangeData/References/Reference').Count -ne $total){throw 'Snapshottyp oder Titelzahl abweichend.'}
 $allIds=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
 foreach($ref in $d.SelectNodes('/CitaviExchangeData/References/Reference')){if(!$allIds.Add($ref.GetAttribute('id'))){throw 'Doppelte Snapshot-ID.'}}
 foreach($row in $seed.records){if(!$allIds.Contains([string]$row.referenceId)){throw 'Ein Ausgangstitel fehlt.'}}
 $changes=@();$webChecks=@();$renames=New-Object Xml.XmlDocument;$renames.LoadXml('<renames/>');$categoryIds=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal);$stamp=[DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')
 $index=0
 foreach($row in $pdfRecords){
  $index++;$ref=$d.SelectSingleNode('/CitaviExchangeData/References/Reference[@id="'+$row.referenceId+'"]');if(!$ref -or [string]$ref.Title -cne $row.title){throw 'PDF-Titelidentitaet im aktuellen Snapshot abweichend.'}
  $nodes=@($ref.SelectNodes('CustomField2'));if($nodes.Count -gt 1){throw 'Mehrdeutiger Feldaltwert.'};$old=if($nodes.Count){$nodes[0].InnerText}else{''};$value='Cloud Ruecklese '+$index+' '+$stamp;if($old -ceq $value){throw 'Testwert entspricht bereits dem Altwert.'}
  $changes+=@{id=[string]$row.referenceId;field='CustomField2';expected=[string]$old;value=$value}
  $links=@($d.SelectNodes('/CitaviExchangeData/ReferenceCategories/OnetoN')|Where-Object {$_.InnerText.Split(';')[0] -ceq $row.referenceId});if($links.Count -ne 1 -or $links[0].InnerText.Split(';').Count -ne 2){throw 'Eindeutige Kapitelzuordnung fehlt.'}
  $categoryId=$links[0].InnerText.Split(';')[1];$parsed=[guid]::Empty;if(![guid]::TryParse($categoryId,[ref]$parsed) -or $parsed -eq [guid]::Empty -or !$categoryIds.Add($categoryId)){throw 'Drei verschiedene Kapitelziele erforderlich.'};$category=@($d.SelectNodes('/CitaviExchangeData/Categories/Category[@id="'+$categoryId+'"]'));if($category.Count -ne 1 -or !$category[0].SelectSingleNode('Name')){throw 'Kapitelname fehlt.'}
  $rename=$renames.CreateElement('rename');$rename.SetAttribute('id',$categoryId);$rename.SetAttribute('expectedName',$category[0].SelectSingleNode('Name').InnerText);$newName=([string][char]0x00a7)+' '+$index+' Cloud Ruecklese '+$stamp;$rename.SetAttribute('newName',$newName);[void]$renames.DocumentElement.AppendChild($rename)
  $recordFile=Join-Path (Join-Path $runtime 'Fixture') ('record-'+$row.title.Substring('Citavi Matrix '.Length)+'.xml');$record=XmlFile $recordFile;$files=@($record.SelectNodes('/record/file'));if($files.Count -ne 1){throw 'Eindeutige PDF-Quelldatei fehlt.'}
  $source=[IO.Path]::GetFullPath($files[0].GetAttribute('source'));$sourcePrefix=[IO.Path]::GetFullPath($settings.importSourceDirectory).TrimEnd('\')+'\'
  if(!$source.StartsWith($sourcePrefix,[StringComparison]::OrdinalIgnoreCase) -or [IO.Path]::GetExtension($source) -ine '.pdf' -or $files[0].GetAttribute('sha256') -cne $row.attachments[0].sha256 -or (HashFile $source) -cne $row.attachments[0].sha256){throw 'PDF-Quelle oder Hash abweichend.'}
  $webChecks+=@{referenceId=[string]$row.referenceId;title=[string]$row.title;expectedField=@{name='CustomField2';value=$value};expectedCategory=@{id=$categoryId;name=$newName};pdf=@{locationId=[string]$row.attachments[0].locationId;source=$source;sourceSha256=[string]$row.attachments[0].sha256};fieldObservedInWeb=$false;categoryObservedInWeb=$false;pdfOpenedInWeb=$false;pdfPagesAndContentMatched=$false;downloadedBytesMatched=$false;observedAtUtc=$null}
 }
 [void][IO.Directory]::CreateDirectory($output)
 NewFile (Join-Path $output 'Felder.json') ([Text.UTF8Encoding]::new($false,$true).GetBytes((ConvertTo-Json -InputObject $changes -Depth 6)))
 NewFile (Join-Path $output 'Kategorien.xml') ([Text.UTF8Encoding]::new($false,$true).GetBytes($renames.OuterXml))
 $expectations=@{control=@{state='not-performed';remoteVerified=$false;projectMutationAttempted=$false;independentVerificationComplete=$false};data=@{projectName=$settings.projectName;projectPath=$settings.projectPath;preparationSession=$evidence.session;snapshot=$path;snapshotSha256=(HashFile $path);referenceCount=$total;saveStartedUtc=$null;saveAcknowledgedUtc=$null;citaviRestartConfirmed=$false;checks=$webChecks}}
 NewFile (Join-Path $output 'Web-Pruefung.json') ([Text.UTF8Encoding]::new($false,$true).GetBytes((ConvertTo-Json -InputObject $expectations -Depth 10)))
 $evidence.state='test-inputs-prepared';Persist
 [pscustomobject]@{control=@{state=$evidence.state;projectMutationAttempted=$false;remoteVerified=$false;independentVerificationComplete=$false};data=@{fields=3;categories=3;pdfs=3;directory=$output;report=$report}}
}catch{$evidence.state='preparation-stopped-no-write-dispatched';$evidence.error=$_.Exception.Message;Persist;throw}
