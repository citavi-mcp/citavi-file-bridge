[CmdletBinding()]
param([switch]$ConfirmSyntheticImportTest)
$ErrorActionPreference='Stop'
if(!$ConfirmSyntheticImportTest){throw 'Explizite Bestaetigung fuer den synthetischen Importtest erforderlich.'}
$runtime=[IO.Path]::GetFullPath($PSScriptRoot);$b=Join-Path $runtime 'Bruecke.ps1'
$settings=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $runtime 'local-settings.json'),[Text.UTF8Encoding]::new($false,$true)))
if($settings.runtimeDirectory -ine $runtime -or $settings.bridgeRoot -ine (Join-Path $runtime 'bridge-data') -or
 $settings.projectName -cne 'CitaviBridgeTest-Matrix' -or $settings.projectType -cne 'DesktopCloud' -or
 $settings.mode -cne 'CloudTestWrites' -or $settings.cloudWritesEnabled -ne $true -or $settings.cloudTestProjectConfirmed -ne $true){throw 'Nur die fest gebundene bestaetigte Cloud-Testmatrix ist zugelassen.'}
$report=Join-Path $runtime 'Importtest.json';$inputs=Join-Path $runtime 'Importtest-Daten'
if((Test-Path -LiteralPath $report) -or (Test-Path -LiteralPath $inputs)){throw 'Importtest-Belege existieren bereits; auswerten, nicht erneut starten.'}
$fixture=Join-Path $runtime 'Fixture';$seed=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $runtime 'Matrix-Anlage.json'),[Text.UTF8Encoding]::new($false,$true)))
if($seed.state -cne 'sdk-seed-completed' -or $seed.projectPath -cne $settings.projectPath -or @($seed.records).Count -ne 50 -or $seed.pendingRecord){throw 'Abgeschlossene 50-Titel-Matrix fehlt.'}
$seedIds=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
foreach($row in $seed.records){$parsed=[guid]::Empty;if(![guid]::TryParse([string]$row.referenceId,[ref]$parsed) -or $parsed -eq [guid]::Empty -or !$seedIds.Add([string]$row.referenceId)){throw 'Matrix-Titel-IDs ungueltig oder doppelt.'}}
$manifest=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $fixture 'matrix-manifest.json'),[Text.UTF8Encoding]::new($false,$true)))
if($manifest.schema -ne 1 -or $manifest.expectedProjectName -cne 'CitaviBridgeTest-Matrix' -or @($manifest.pdfs).Count -ne 3){throw 'PDF-Manifest fehlt oder ist ungueltig.'}
$pdfs=@()
for($i=0;$i -lt 2;$i++){
 $pdf=$manifest.pdfs[$i];$relative='imports/matrix-{0:D2}.pdf' -f ($i+1)
 if($pdf.path -cne $relative -or $pdf.sha256 -cnotmatch '^[a-f0-9]{64}$'){throw 'Unerwarteter PDF-Manifestpfad oder Hash.'}
 $path=Join-Path $fixture $relative;$prefix=[IO.Path]::GetFullPath($settings.importSourceDirectory).TrimEnd('\')+'\'
 if(![IO.Path]::GetFullPath($path).StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)){throw 'PDF liegt ausserhalb des erlaubten Importordners.'}
 $stream=[IO.File]::OpenRead($path);$sha=[Security.Cryptography.SHA256]::Create()
 try{$head=New-Object byte[] 5;if($stream.Read($head,0,5) -ne 5 -or [Text.Encoding]::ASCII.GetString($head) -cne '%PDF-'){throw 'PDF-Dateikopf fehlt.'};$stream.Position=0;$hash=[BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose();$stream.Dispose()}
 if($hash -cne $pdf.sha256){throw 'PDF-Hash stimmt nicht.'};$pdfs+=@{path=$path;sha256=$hash}
}
$evidence=[ordered]@{schema=1;state='prepared';projectPath=$settings.projectPath;session=$null;remoteVerified=$false;baselineCount=50;finalCount=$null;pending=$null;operations=@();created=@();duplicateRejected=$false;duplicateUnchanged=$false;snapshots=@();error=$null}
$reserve=[IO.File]::Open($report,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None);$reserve.Dispose()
function Persist {$tmp=$report+'.'+[guid]::NewGuid().ToString('N')+'.tmp';[IO.File]::WriteAllText($tmp,(ConvertTo-Json -InputObject $evidence -Depth 8),[Text.UTF8Encoding]::new($false,$true));[IO.File]::Replace($tmp,$report,[NullString]::Value)}
Persist
$seen=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
$newIds=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
function Bind($d){
 $r=$d.DocumentElement
 if($r.get_Name() -cne 'result' -or $r.GetAttribute('projectPath') -cne $settings.projectPath -or $r.GetAttribute('session') -cnotmatch '^[a-f0-9]{32}$' -or $r.GetAttribute('requestId') -cnotmatch '^[a-f0-9]{32}$' -or !$seen.Add($r.GetAttribute('requestId')) -or $r.GetAttribute('remoteVerified') -cne 'false'){throw 'Antwortbindung oder Cloud-Scope ungueltig.'}
 if($evidence.session -and $r.GetAttribute('session') -cne $evidence.session){throw 'Sitzung waehrend Importtest gewechselt.'};$evidence.session=$r.GetAttribute('session')
}
function Call([string]$op,[hashtable]$parameters=@{}){
 $evidence.pending=@{operation=$op;parameters=$parameters};Persist
 $d=[xml](& $b $op @parameters -TimeoutSeconds 120);Bind $d
 if($d.DocumentElement.GetAttribute('ok') -cne 'true'){throw 'Auftrag nicht bestaetigt.'}
 $evidence.operations+=@{operation=$op;requestId=$d.DocumentElement.GetAttribute('requestId')};$evidence.pending=$null;Persist;return ,$d
}
function SaveChecked {$d=Call save;if($d.result.GetAttribute('saved') -cne 'true'){throw 'SDK-Speicherung nicht bestaetigt.'}}
function ReadXml([string]$path){$cfg=New-Object Xml.XmlReaderSettings;$cfg.DtdProcessing=[Xml.DtdProcessing]::Prohibit;$cfg.XmlResolver=$null;$cfg.MaxCharactersInDocument=67108864;$reader=[Xml.XmlReader]::Create($path,$cfg);try{$d=New-Object Xml.XmlDocument;$d.XmlResolver=$null;$d.Load($reader);return ,$d}finally{$reader.Dispose()}}
function Snapshot{
 $r=Call snapshot;$path=[IO.Path]::GetFullPath($r.result.GetAttribute('file'));$prefix=(Join-Path $settings.bridgeRoot $evidence.session).TrimEnd('\')+'\'
 if(!$path.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)){throw 'Snapshot ausserhalb der gebundenen Sitzung.'}
 $d=ReadXml $path;if($d.DocumentElement.get_Name() -cne 'CitaviExchangeData'){throw 'Unerwarteter Snapshottyp.'};$evidence.snapshots+=$path;Persist;return ,@($path,$d)
}
function Record([string]$name,[string]$title,[string]$type='Book',$pdf=$null,[string]$existing='', [string]$parent='', [string]$allow=''){
 $d=New-Object Xml.XmlDocument;$d.LoadXml('<record/>');$root=$d.DocumentElement;$root.SetAttribute('type',$type)
 if(!$pdf){$root.SetAttribute('metadataOnly','true')};if($existing){$root.SetAttribute('existingId',$existing)}
 if($allow){$root.SetAttribute('allowNewDespite',$allow);$root.SetAttribute('allowNewReason','Bewusste synthetische Dublettenfreigabe im isolierten Importtest; kein Originalbestand.')}
 foreach($pair in @(@('Title',$title),@('Year','2026'),@('Notes','Synthetische Importabnahme'))){$node=$d.CreateElement('field');$node.SetAttribute('name',$pair[0]);$node.InnerText=$pair[1];[void]$root.AppendChild($node)}
 if($parent){$node=$d.CreateElement('parent');$node.SetAttribute('id',$parent);$node.SetAttribute('expectedTitle','Citavi Importprobe Sammelwerk');$node.SetAttribute('expectedIsbn','');[void]$root.AppendChild($node)}
 if($pdf){$node=$d.CreateElement('file');$node.SetAttribute('source',$pdf.path);$node.SetAttribute('sha256',$pdf.sha256);$node.SetAttribute('notes','Synthetische Importabnahme');[void]$root.AppendChild($node)}
 $path=Join-Path $inputs ($name+'.xml');$f=[IO.File]::Open($path,[IO.FileMode]::CreateNew);try{$d.Save($f)}finally{$f.Dispose()};return $path
}
function Import([string]$path,[bool]$created,[int]$attached,[string]$title,[string]$expectedId=''){
 $d=Call import-record @{RecordFile=$path};$r=$d.result;$id=$r.GetAttribute('referenceId');$parsed=[guid]::Empty
 $action=if($created){'created'}else{'assertions-only'}
 if(![guid]::TryParse($id,[ref]$parsed) -or $parsed -eq [guid]::Empty -or $r.GetAttribute('created') -ine [string]$created -or $r.GetAttribute('attached') -cne [string]$attached -or $r.GetAttribute('verification') -cne 'cloud-sdk' -or $r.GetAttribute('metadataAction') -cne $action -or ($expectedId -and $id -cne $expectedId)){throw 'Importergebnis passt nicht zum vorgesehenen Fall.'}
 if($created){if($seedIds.Contains($id) -or !$newIds.Add($id)){throw 'Neuanlage-ID nicht neu.'};$evidence.created+=@{id=$id;title=$title};Persist}
 $rows=@($r.SelectNodes('attachment'));if($rows.Count -ne $attached){throw 'SDK-Anhangsanzahl stimmt nicht.'}
 if($attached){$record=ReadXml $path;$files=@($record.SelectNodes('/record/file'));if($files.Count -ne $attached){throw 'Eingabe-Anhangsanzahl stimmt nicht.'};for($i=0;$i -lt $attached;$i++){$location=[guid]::Empty;if($rows[$i].GetAttribute('verified') -cne 'true' -or ![guid]::TryParse($rows[$i].GetAttribute('locationId'),[ref]$location) -or $location -eq [guid]::Empty -or $rows[$i].GetAttribute('sha256') -cne $files[$i].GetAttribute('sha256')){throw 'SDK-Anhangsbeleg, Hash oder Location-ID fehlt.'}}}
 $read=Call get-field @{Id=$id;Field='Title'};if($read.result.InnerText -cne $title){throw 'Titelruecklese falsch.'};SaveChecked;return $id
}
try{
 [void][IO.Directory]::CreateDirectory($inputs)
 $s=Call status;$ready=$s.result.SelectSingleNode('cloudReadiness')
 if($s.result.GetAttribute('name') -cne 'CitaviBridgeTest-Matrix' -or $s.result.GetAttribute('type') -cne 'DesktopCloud' -or $s.result.GetAttribute('total') -cne '50' -or $s.result.GetAttribute('writes') -ine 'True' -or $s.result.GetAttribute('dirty') -ine 'False' -or !$ready -or $ready.GetAttribute('pdfImportSupported') -cne 'true' -or $ready.GetAttribute('writeAllowed') -ine 'True' -or $ready.GetAttribute('unsavedChangesCount') -cne '0'){throw 'Saubere 50-Titel-Testmatrix mit Schreibfreigabe und Uploadfaehigkeit erforderlich.'}
 $baseline=Snapshot;$refs=@($baseline[1].SelectNodes('/CitaviExchangeData/References/Reference'));$actualIds=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
 foreach($ref in $refs){if(!$actualIds.Add($ref.GetAttribute('id'))){throw 'Doppelte Baseline-ID.'}}
 if(!$actualIds.SetEquals($seedIds)){throw 'Baseline stimmt nicht mit den 50 angelegten Titeln ueberein.'}
 $aTitle='Citavi Importprobe Ohne PDF';$bTitle='Citavi Importprobe Mit PDF';$pTitle='Citavi Importprobe Sammelwerk';$cTitle='Citavi Importprobe Beitrag'
 $a=Import (Record '01-ohne-pdf' $aTitle) $true 0 $aTitle
 $null=Import (Record '02-mit-pdf' $bTitle 'Book' $pdfs[0]) $true 1 $bTitle
 $null=Import (Record '03-bestehender-titel-pdf' $aTitle 'Book' $pdfs[1] $a) $false 1 $aTitle $a
 $parent=Import (Record '04-sammelwerk' $pTitle 'BookEdited') $true 0 $pTitle
 $child=Import (Record '05-beitrag' $cTitle 'Contribution' $null '' $parent) $true 0 $cTitle
 $link=Call get-field @{Id=$child;Field='ParentReference'};if($link.result.InnerText -cne $parent){throw 'Elternwerk-Ruecklese falsch.'}
 $before=Snapshot;$duplicate=Record '06-dublette-abweisen' $aTitle
 $evidence.pending=@{operation='import-record-expected-duplicate';parameters=@{RecordFile=$duplicate}};Persist
 $failure=$null;try{$null=& $b import-record -RecordFile $duplicate -TimeoutSeconds 120}catch{$failure=$_.Exception}
 if(!$failure -or $failure.Data['outcome'] -cne 'failed-or-unknown' -or $failure.Data['session'] -cne $evidence.session -or [string]$failure.Data['requestId'] -cnotmatch '^[a-f0-9]{32}$'){throw 'Erwartete Dublettenablehnung nicht sicher nachgewiesen; nicht wiederholen.'}
 $requestId=[string]$failure.Data['requestId'];$expected=Join-Path (Join-Path $settings.bridgeRoot $evidence.session) ($requestId+'.response.xml')
 if([string]$failure.Data['responsePath'] -cne $expected){throw 'Dublettenantwort nicht an gebundenen Pfad gebunden.'}
 $d=ReadXml $expected;Bind $d
 $errors=@($d.result.SelectNodes('error'))
 if($d.result.GetAttribute('requestId') -cne $requestId -or $d.result.GetAttribute('ok') -cne 'false' -or $errors.Count -ne 1 -or $errors[0].InnerText -cne ('Moegliche Dublette oder andere Ausgabe; Kandidaten pruefen und exakt bestaetigen: '+$a) -or (Test-Path -LiteralPath (Join-Path (Join-Path $settings.bridgeRoot $evidence.session) ($requestId+'.import.xml')))){throw 'Kein eindeutiger Dubletten-Preflightfehler; Zustand separat pruefen.'}
 $evidence.operations+=@{operation='expected-duplicate-rejection';requestId=$requestId};$evidence.pending=$null;$evidence.duplicateRejected=$true;Persist
 $after=Snapshot;$compare=Join-Path $runtime 'Snapshot-vergleichen.ps1';$comparison=& $compare -Before $before[0] -After $after[0]
 if(!$comparison.control.metadataEqual){throw 'Snapshot nach Dublettenablehnung veraendert; kein weiterer Import.'}
 $evidence.duplicateUnchanged=$true;Persist
 $null=Import (Record '07-dublette-freigeben' $aTitle 'Book' $null '' '' $a) $true 0 $aTitle
 $final=Snapshot;$s=Call status
 if($s.result.GetAttribute('total') -cne '55' -or $s.result.GetAttribute('dirty') -ine 'False' -or $final[1].SelectNodes('/CitaviExchangeData/References/Reference').Count -ne 55){throw '55-Titel-Endzustand nicht bestaetigt.'}
 foreach($id in $seedIds){if(!$final[1].SelectSingleNode('/CitaviExchangeData/References/Reference[@id="'+$id+'"]')){throw 'Baseline-Titel fehlt.'}}
 foreach($row in $evidence.created){$ref=$final[1].SelectSingleNode('/CitaviExchangeData/References/Reference[@id="'+$row.id+'"]');if(!$ref -or [string]$ref.Title -cne $row.title){throw 'Neuer Titel fehlt im Endsnapshot.'}}
 $evidence.finalCount=55;$evidence.state='sdk-import-test-completed';Persist
 [pscustomobject]@{state=$evidence.state;newReferences=5;pdfAttachments=2;remoteVerified=$false;report=$report}
}catch{$evidence.state='stopped-or-unknown';$evidence.error=$_.Exception.Message;Persist;throw}
