[CmdletBinding()]
param([switch]$ConfirmSyntheticMatrixSeed)
$ErrorActionPreference='Stop'
if(!$ConfirmSyntheticMatrixSeed){throw 'Explizite Bestaetigung fuer die synthetische Cloud-Matrix erforderlich.'}
$runtime=[IO.Path]::GetFullPath($PSScriptRoot);$fixture=Join-Path $runtime 'Fixture';$b=Join-Path $runtime 'Bruecke.ps1'
$settings=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $runtime 'local-settings.json'),[Text.UTF8Encoding]::new($false,$true)))
if($settings.runtimeDirectory -ine $runtime -or $settings.bridgeRoot -ine (Join-Path $runtime 'bridge-data') -or
 $settings.projectName -cne 'CitaviBridgeTest-Matrix' -or $settings.projectType -cne 'DesktopCloud' -or
 $settings.mode -cne 'CloudTestWrites' -or $settings.cloudWritesEnabled -ne $true -or $settings.cloudTestProjectConfirmed -ne $true){throw 'Nur die fest gebundene bestaetigte Cloud-Testmatrix ist zugelassen.'}
$report=Join-Path $runtime 'Matrix-Anlage.json'
if(Test-Path -LiteralPath $report){throw 'Matrix-Anlage.json existiert. Vorherigen Lauf auswerten; keine automatische Fortsetzung oder Wiederholung.'}
$m=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $fixture 'matrix-manifest.json'),[Text.UTF8Encoding]::new($false,$true)))
if($m.schema -ne 1 -or $m.state -cne 'prepared-only' -or $m.expectedProjectName -cne 'CitaviBridgeTest-Matrix' -or
 $m.referenceCount -ne 50 -or $m.pdfCount -ne 3 -or @($m.records).Count -ne 50 -or @($m.pdfs).Count -ne 3){throw 'Ungueltiges Matrixmanifest.'}
$records=@();$titles=New-Object 'Collections.Generic.HashSet[string]';$paths=New-Object 'Collections.Generic.HashSet[string]';$pdfCount=0
function Digest([string]$path){$f=[IO.File]::OpenRead($path);$s=[Security.Cryptography.SHA256]::Create();try{return [BitConverter]::ToString($s.ComputeHash($f)).Replace('-','').ToLowerInvariant()}finally{$s.Dispose();$f.Dispose()}}
function Xml([string]$path){$cfg=New-Object Xml.XmlReaderSettings;$cfg.DtdProcessing=[Xml.DtdProcessing]::Prohibit;$cfg.XmlResolver=$null;$cfg.MaxCharactersInDocument=1048576;$reader=[Xml.XmlReader]::Create($path,$cfg);try{$d=New-Object Xml.XmlDocument;$d.XmlResolver=$null;$d.Load($reader);return ,$d}finally{$reader.Dispose()}}
foreach($record in $m.records){
 if($record.path -cnotmatch '^record-[0-9]{3}\.xml$' -or !$paths.Add([string]$record.path) -or !$titles.Add([string]$record.title) -or $record.categoryKey -cnotin @('p1','p2','p3')){throw 'Mehrdeutige Matrixdatei, Titel oder Kapitelangabe.'}
 $path=Join-Path $fixture $record.path;if((Digest $path) -cne $record.sha256){throw 'Matrixdatensatz-Hash stimmt nicht.'}
 $d=Xml $path;$title=$d.SelectSingleNode('/record/field[@name="Title"]')
 if($d.DocumentElement.get_Name() -cne 'record' -or $d.record.type -cne 'Book' -or !$title -or $title.InnerText -cne $record.title -or
  $d.record.HasAttribute('existingId') -or $d.record.HasAttribute('allowNewDespite') -or !$title.InnerText.StartsWith('Citavi Matrix ',[StringComparison]::Ordinal)){throw 'Keine reine synthetische Neuanlage.'}
 $files=@($d.SelectNodes('/record/file'));$pdfCount+=$files.Count
 foreach($file in $files){$source=[IO.Path]::GetFullPath($file.GetAttribute('source'));$prefix=(Join-Path $fixture 'imports').TrimEnd('\')+'\';if(!$source.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase) -or (Digest $source) -cne $file.GetAttribute('sha256')){throw 'PDF-Quelle ausserhalb der Fixture oder Hash abweichend.'}}
 if(!$files.Count -and $d.record.metadataOnly -cne 'true'){throw 'metadataOnly fehlt.'}
 $fields=@{};foreach($name in @('Year','Notes')){$nodes=@($d.SelectNodes('/record/field[@name="'+$name+'"]'));if($nodes.Count -ne 1 -or [string]::IsNullOrWhiteSpace($nodes[0].InnerText)){throw 'Matrix-Jahr oder Notiz fehlt oder ist mehrdeutig.'};$fields[$name]=$nodes[0].InnerText}
 $authors=@($d.SelectNodes('/record/author'));if($authors.Count -ne 1 -or !$authors[0].GetAttribute('last') -or !$authors[0].GetAttribute('first')){throw 'Genau ein bestimmter synthetischer Autor erforderlich.'}
 $expectedFiles=@();foreach($file in $files){$expectedFiles+=@{source=$file.GetAttribute('source');sha256=$file.GetAttribute('sha256')}}
 $records+=@{path=$path;title=[string]$record.title;categoryKey=[string]$record.categoryKey;fields=$fields;author=@{first=$authors[0].GetAttribute('first');last=$authors[0].GetAttribute('last')};files=$expectedFiles}
}
if($pdfCount -ne 3 -or $m.categoryPaths.path -cne 'category-paths.xml'){throw 'Genau drei PDF-Zuordnungen und der feste Kategorienplan erforderlich.'}
$categoryFile=Join-Path $fixture 'category-paths.xml';if((Digest $categoryFile) -cne $m.categoryPaths.sha256){throw 'Kategorienplan-Hash stimmt nicht.'}
$categoryDocument=Xml $categoryFile;$categoryNames=@{};$pathSignatures=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal);$leafNames=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
$categoryRows=@($categoryDocument.SelectNodes('/paths/path'));if($categoryRows.Count -ne 3){throw 'Genau drei Kapitelpfade erforderlich.'}
foreach($row in $categoryRows){$key=$row.GetAttribute('key');$segments=@($row.SelectNodes('segment')|ForEach-Object {$_.InnerText});if($key -cnotin @('p1','p2','p3') -or $categoryNames.ContainsKey($key) -or !$segments.Count -or @($segments|Where-Object {[string]::IsNullOrWhiteSpace($_)}).Count -or !$pathSignatures.Add(($segments -join [char]31)) -or !$leafNames.Add($segments[-1])){throw 'Kapitelpfade und Blattnamen muessen eindeutig und vollstaendig sein.'};$categoryNames[$key]=$segments[-1]}
$evidence=[ordered]@{schema=1;state='prepared';session=$null;projectPath=$settings.projectPath;remoteVerified=$false;records=@();pendingRecord=$null;categoryRequestId=$null;assignmentRequestId=$null;error=$null}
function Persist {
 $tmp=$report+'.'+[guid]::NewGuid().ToString('N')+'.tmp';[IO.File]::WriteAllText($tmp,(ConvertTo-Json -InputObject $evidence -Depth 7),[Text.UTF8Encoding]::new($false,$true));[IO.File]::Replace($tmp,$report,[NullString]::Value)
}
$reserve=[IO.File]::Open($report,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None);$reserve.Dispose();Persist
$requests=New-Object 'Collections.Generic.HashSet[string]'
$createdIds=New-Object 'Collections.Generic.HashSet[string]'
$locationIds=New-Object 'Collections.Generic.HashSet[string]'
function Checked([string]$op,[hashtable]$parameters=@{}) {
 $r=[xml](& $b $op @parameters -TimeoutSeconds 120)
 if($r.DocumentElement.get_Name() -cne 'result' -or $r.result.GetAttribute('ok') -cne 'true' -or $r.result.GetAttribute('projectPath') -cne $settings.projectPath -or
  $r.result.GetAttribute('session') -cnotmatch '^[a-f0-9]{32}$' -or $r.result.GetAttribute('requestId') -cnotmatch '^[a-f0-9]{32}$' -or !$requests.Add($r.result.GetAttribute('requestId'))){throw 'Antwortbindung ungueltig.'}
 if($evidence.session -and $evidence.session -cne $r.result.GetAttribute('session')){throw 'Sitzungswechsel waehrend Matrixanlage.'}
 $evidence.session=$r.result.GetAttribute('session');return ,$r
}
function SaveChecked {$r=Checked save;if($r.result.GetAttribute('saved') -cne 'true'){throw 'SDK-Speicherung nicht bestaetigt.'};return ,$r}
function SnapshotDocument($response) {
 $file=[IO.Path]::GetFullPath($response.result.GetAttribute('file'));$prefix=(Join-Path $settings.bridgeRoot $evidence.session).TrimEnd('\')+'\'
 if(!$file.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)){throw 'Snapshot ausserhalb der gebundenen Sitzung.'}
 return ,(Xml $file)
}
try {
 $s=Checked status;$ready=$s.result.SelectSingleNode('cloudReadiness')
 if($s.result.GetAttribute('name') -cne 'CitaviBridgeTest-Matrix' -or $s.result.GetAttribute('type') -cne 'DesktopCloud' -or
  $s.result.GetAttribute('total') -cne '0' -or $s.result.GetAttribute('writes') -ine 'True' -or $s.result.GetAttribute('dirty') -ine 'False' -or
  !$ready -or $ready.GetAttribute('pdfImportSupported') -cne 'true' -or $ready.GetAttribute('writeAllowed') -ine 'True' -or $ready.GetAttribute('unsavedChangesCount') -cne '0'){throw 'Nur leere saubere Matrix mit aktivierter Schreibfreigabe und Uploadfaehigkeit befuellen.'}
 $initial=SnapshotDocument (Checked snapshot)
 if($initial.DocumentElement.get_Name() -cne 'CitaviExchangeData' -or $initial.SelectNodes('/CitaviExchangeData/References/Reference|/CitaviExchangeData/Persons/Person|/CitaviExchangeData/Categories/Category').Count -ne 0){throw 'Matrix muss vor Befuellung auch frei von Personen und Kategorien sein.'}
 foreach($record in $records){
  $evidence.pendingRecord=@{path=$record.path;title=$record.title};Persist
  $r=Checked import-record @{RecordFile=$record.path};$id=$r.result.GetAttribute('referenceId');$parsed=[guid]::Empty
  $evidence.pendingRecord.requestId=$r.result.GetAttribute('requestId');Persist
  if(![guid]::TryParse($id,[ref]$parsed) -or $parsed -eq [guid]::Empty -or !$createdIds.Add($id) -or $r.result.GetAttribute('created') -ine 'True'){throw 'Neuer eindeutiger Testtitel nicht bestaetigt.'}
  if($r.result.GetAttribute('attached') -cne [string]$record.files.Count -or $r.result.GetAttribute('verification') -cne 'cloud-sdk' -or $r.result.GetAttribute('remoteVerified') -cne 'false' -or $r.result.GetAttribute('metadataAction') -cne 'created'){throw 'Import-/PDF-Ergebnis im Cloud-SDK nicht vollstaendig bestaetigt.'}
  $proofs=@($r.result.SelectNodes('attachment'));if($proofs.Count -ne $record.files.Count){throw 'PDF-Anhangsbelege fehlen.'};$attachments=@()
  for($i=0;$i -lt $proofs.Count;$i++){$location=[guid]::Empty;if($proofs[$i].GetAttribute('verified') -cne 'true' -or $proofs[$i].GetAttribute('sha256') -cne $record.files[$i].sha256 -or ![guid]::TryParse($proofs[$i].GetAttribute('locationId'),[ref]$location) -or $location -eq [guid]::Empty -or !$locationIds.Add($proofs[$i].GetAttribute('locationId'))){throw 'PDF-Hash, SDK-Bestaetigung oder eindeutige Location-ID fehlt.'};$attachments+=@{sha256=$proofs[$i].GetAttribute('sha256');locationId=$proofs[$i].GetAttribute('locationId')}}
  $evidence.records+=@{referenceId=$id;title=$record.title;categoryKey=$record.categoryKey;fields=$record.fields;author=$record.author;attachments=$attachments;requestId=$r.result.GetAttribute('requestId')};$evidence.pendingRecord=$null;Persist
  $read=Checked get-field @{Id=$id;Field='Title'};if($read.result.InnerText -cne $record.title){throw 'Titelruecklese stimmt nicht.'}
  $null=SaveChecked
 }
 $categories=Checked create-category-paths @{CategoryCommandFile=$categoryFile};$evidence.categoryRequestId=$categories.result.GetAttribute('requestId');Persist
 $targets=@{};$targetIds=New-Object 'Collections.Generic.HashSet[string]';$paths=@($categories.result.SelectNodes('path'));if($paths.Count -ne 3){throw 'Drei Kapitelziele nicht bestaetigt.'}
 foreach($path in $paths){$key=$path.GetAttribute('key');$id=$path.GetAttribute('id');$parsed=[guid]::Empty;if(!$categoryNames.ContainsKey($key) -or $targets.ContainsKey($key) -or ![guid]::TryParse($id,[ref]$parsed) -or $parsed -eq [guid]::Empty -or !$targetIds.Add($id)){throw 'Doppelte oder ungueltige Kapitelziele.'};$targets[$key]=$id}
 $d=New-Object Xml.XmlDocument;$d.LoadXml('<assignments/>')
 foreach($record in $evidence.records){$row=$d.CreateElement('assignment');$row.SetAttribute('id',$record.referenceId);$row.SetAttribute('title',$record.title);$row.SetAttribute('expectedCategories','');$id=$targets[$record.categoryKey];$parsed=[guid]::Empty;if(![guid]::TryParse($id,[ref]$parsed)){throw 'Kapitel-ID fehlt.'};$category=$d.CreateElement('category');$category.SetAttribute('id',$id);[void]$row.AppendChild($category);[void]$d.DocumentElement.AppendChild($row)}
 $assignmentFile=Join-Path $runtime 'Matrix-Zuordnungen.xml';if(Test-Path -LiteralPath $assignmentFile){throw 'Zuordnungsdatei existiert bereits.'};$d.Save($assignmentFile)
 $assigned=Checked assign-categories @{CategoryCommandFile=$assignmentFile};$evidence.assignmentRequestId=$assigned.result.GetAttribute('requestId');Persist
 $null=SaveChecked;$final=SnapshotDocument (Checked snapshot);$s=Checked status
 if($s.result.GetAttribute('total') -cne '50' -or $s.result.GetAttribute('dirty') -ine 'False'){throw 'Matrix-Endzustand nicht bestaetigt.'}
 if($final.DocumentElement.get_Name() -cne 'CitaviExchangeData' -or $final.SelectNodes('/CitaviExchangeData/References/Reference').Count -ne 50 -or $final.SelectNodes('/CitaviExchangeData/Persons/Person').Count -ne 10){throw 'Snapshot bestaetigt Titel-/Personenzahl nicht.'}
 foreach($key in $targets.Keys){$categories=@($final.SelectNodes('/CitaviExchangeData/Categories/Category[@id="'+$targets[$key]+'"]'));if($categories.Count -ne 1 -or !$categories[0].SelectSingleNode('Name') -or $categories[0].SelectSingleNode('Name').InnerText -cne $categoryNames[$key]){throw 'Geplantes Kapitelobjekt oder Kapitelname im Snapshot fehlt.'}}
 foreach($record in $evidence.records){
  $ref=$final.SelectSingleNode('/CitaviExchangeData/References/Reference[@id="'+$record.referenceId+'"]');if(!$ref -or [string]$ref.Title -cne $record.title){throw 'Titel-ID oder Titel fehlt im Abschluss-Snapshot.'}
  foreach($name in @('Year','Notes')){$nodes=@($ref.SelectNodes($name));if($nodes.Count -ne 1 -or $nodes[0].InnerText -cne $record.fields[$name]){throw 'Jahr oder Notiz im Abschluss-Snapshot abweichend.'}}
  $authorLinks=@($final.SelectNodes('/CitaviExchangeData/ReferenceAuthors/OnetoN')|Where-Object {$_.InnerText.Split(';')[0] -ceq $record.referenceId});if($authorLinks.Count -ne 1 -or $authorLinks[0].InnerText.Split(';').Count -ne 2){throw 'Eindeutige Autorzuordnung fehlt.'};$personId=$authorLinks[0].InnerText.Split(';')[1];$personGuid=[guid]::Empty;if(![guid]::TryParse($personId,[ref]$personGuid) -or $personGuid -eq [guid]::Empty){throw 'Ungueltige Personen-ID.'};$people=@($final.SelectNodes('/CitaviExchangeData/Persons/Person[@id="'+$personId+'"]'));if($people.Count -ne 1 -or [string]$people[0].FirstName -cne $record.author.first -or [string]$people[0].LastName -cne $record.author.last){throw 'Autorrolle oder Personenidentitaet abweichend.'}
  $links=@($final.SelectNodes('/CitaviExchangeData/ReferenceCategories/OnetoN')|Where-Object {$_.InnerText.Split(';')[0] -ceq $record.referenceId})
  if($links.Count -ne 1 -or $links[0].InnerText -cne ($record.referenceId+';'+$targets[$record.categoryKey])){throw 'Geplante ausschliessliche Kategoriezuordnung im Snapshot nicht bestaetigt.'}
 }
 $evidence.state='sdk-seed-completed';Persist
 [pscustomobject]@{state=$evidence.state;references=50;pdfInputs=3;remoteVerified=$false;report=$report}
}catch{$evidence.state='stopped-or-unknown';$evidence.error=$_.Exception.Message;Persist;throw}
