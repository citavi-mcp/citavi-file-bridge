[CmdletBinding()]
param(
 [Parameter(Mandatory)][string]$RuntimeDirectory,
 [Parameter(Mandatory)][string]$StatusFile,
 [Parameter(Mandatory)][string]$SnapshotResponseFile,
 [Parameter(Mandatory)][string]$PdfFile,
 [switch]$ConfirmSyntheticPreparation
)
$ErrorActionPreference='Stop'
if(!$ConfirmSyntheticPreparation){throw 'Explizite synthetische Offline-Vorbereitung erforderlich.'}
function FullPath([string]$path){
 if([string]::IsNullOrWhiteSpace($path) -or $path.StartsWith('\\') -or $path.StartsWith('//')){throw 'Lokaler Pfad ohne UNC oder Datenstrom erforderlich.'}
 $full=[IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($path))
 if($full.Length -lt 3 -or $full.StartsWith('\\') -or $full.Substring(2).Contains(':')){throw 'Lokaler Pfad ohne UNC oder Datenstrom erforderlich.'}
 return $full
}
$runtime=FullPath $RuntimeDirectory
$output=Join-Path $runtime 'C5-Eingaben'
if(Test-Path -LiteralPath $output){throw 'C5-Eingaben existiert bereits; nicht ueberschreiben oder automatisch wiederholen.'}
function IsWithin([string]$file,[string]$folder){return $file.StartsWith($folder.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)}
function Digest([byte[]]$bytes){$sha=[Security.Cryptography.SHA256]::Create();try{return [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}}
function ReadBounded([string]$file,[long]$maximum){
 $stream=[IO.File]::Open($file,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
 try{if($stream.Length -gt $maximum){throw 'Eingabedatei zu gross.'};$memory=New-Object IO.MemoryStream;$stream.CopyTo($memory);return ,$memory.ToArray()}finally{if($memory){$memory.Dispose()};$stream.Dispose()}
}
function XmlBytes([byte[]]$bytes){
 $options=New-Object Xml.XmlReaderSettings;$options.DtdProcessing=[Xml.DtdProcessing]::Prohibit;$options.XmlResolver=$null;$options.MaxCharactersInDocument=67108864
 $stream=New-Object IO.MemoryStream(,$bytes);$reader=[Xml.XmlReader]::Create($stream,$options)
 try{$d=New-Object Xml.XmlDocument;$d.XmlResolver=$null;$d.PreserveWhitespace=$true;$d.Load($reader);return ,$d}finally{$reader.Dispose();$stream.Dispose()}
}
function GuidD([string]$id){$parsed=[guid]::Empty;if(![guid]::TryParseExact($id,'D',[ref]$parsed) -or $parsed -eq [guid]::Empty -or $id -cne $parsed.ToString('D')){throw 'Nichtkanonische oder leere Objekt-ID.'};return $id}
function Value($node,[string]$name){$nodes=@($node.SelectNodes($name));if($nodes.Count -gt 1){throw 'Mehrdeutiger Snapshotwert.'};if($nodes.Count){return $nodes[0].InnerText};return ''}
$settingsPath=Join-Path $runtime 'local-settings.json';$settingsBytes=ReadBounded $settingsPath 65536
$text=[Text.UTF8Encoding]::new($false,$true).GetString($settingsBytes).TrimStart([char]0xFEFF);$settings=ConvertFrom-Json $text
if($settings.projectType -cne 'DesktopCloud' -or $settings.mode -cne 'CloudTestWrites' -or $settings.cloudWritesEnabled -isnot [bool] -or !$settings.cloudWritesEnabled -or $settings.cloudTestProjectConfirmed -isnot [bool] -or !$settings.cloudTestProjectConfirmed -or $settings.projectName -isnot [string] -or !$settings.projectName.StartsWith('CitaviBridgeTest-C5-',[StringComparison]::Ordinal) -or $settings.cloudProjectId -cnotmatch '\A[a-z][a-z0-9]{30,60}\z' -or $settings.projectPath -cne ('cloud:'+$settings.cloudProjectId) -or $settings.runtimeDirectory -ine $runtime -or $settings.bridgeRoot -ine (Join-Path $runtime 'bridge-data')){throw 'Nur neue, explizit bestaetigte CitaviBridgeTest-C5-Testidentitaet zugelassen; kein Original/Alt-Matrixmodus.'}
$statusPath=FullPath $StatusFile;$snapshotReplyPath=FullPath $SnapshotResponseFile
$statusBytes=ReadBounded $statusPath 524288;$replyBytes=ReadBounded $snapshotReplyPath 524288
$status=(XmlBytes $statusBytes).DocumentElement;$reply=(XmlBytes $replyBytes).DocumentElement
$session=$status.GetAttribute('session');$key=$status.GetAttribute('projectKey')
if($session -cnotmatch '\A[a-f0-9]{32}\z' -or !$key -or $key.Length -gt 200){throw 'Sitzungs-/Projektbindung fehlt.'}
$sessionDirectory=Join-Path $settings.bridgeRoot $session
foreach($entry in @(@{node=$status;path=$statusPath},@{node=$reply;path=$snapshotReplyPath})){
 $node=$entry.node;$id=$node.GetAttribute('requestId')
 if($node.get_Name() -cne 'result' -or $node.NamespaceURI -or $node.GetAttribute('ok') -cne 'true' -or $node.GetAttribute('session') -cne $session -or $node.GetAttribute('projectKey') -cne $key -or $node.GetAttribute('projectPath') -cne $settings.projectPath -or $node.GetAttribute('readScope') -cne 'cloud-sdk-cache' -or $node.GetAttribute('remoteVerified') -cne 'false' -or $id -cnotmatch '\A[a-f0-9]{32}\z' -or $entry.path -ine (Join-Path $sessionDirectory ($id+'.response.xml'))){throw 'Leseantwort ist nicht exakt an Projekt und Sitzung gebunden.'}
}
if($status.GetAttribute('requestId') -ceq $reply.GetAttribute('requestId')){throw 'Getrennte Status-/Snapshotbelege erforderlich.'}
$total=0
if($status.GetAttribute('name') -cne $settings.projectName -or $status.GetAttribute('type') -cne 'DesktopCloud' -or $status.GetAttribute('dirty') -ine 'False' -or $status.GetAttribute('permanentSaveBlocked') -cne 'false' -or ![int]::TryParse($status.GetAttribute('total'),[ref]$total) -or $total -lt 2 -or $total -gt 2000){throw 'Sauberer synthetischer C5-Status mit 2 bis2000Titeln ohne dauerhafte Speichersperre erforderlich.'}
$snapshotPath=FullPath $reply.GetAttribute('file')
if($snapshotPath -ine (Join-Path $sessionDirectory ($reply.GetAttribute('requestId')+'.snapshot.xml'))){throw 'Snapshot ausserhalb seines gebundenen Auftrags.'}
$snapshotBytes=ReadBounded $snapshotPath 67108864;$snapshot=XmlBytes $snapshotBytes
if($snapshot.DocumentElement.get_Name() -cne 'CitaviExchangeData' -or $snapshot.DocumentElement.NamespaceURI -or $snapshot.SelectNodes('/CitaviExchangeData/References/Reference').Count -ne $total -or $snapshot.SelectNodes('/CitaviExchangeData/References').Count -ne 1 -or $snapshot.SelectNodes('/CitaviExchangeData/Persons').Count -ne 1){throw 'Snapshottyp/-titelzahl oder Personenbereich abweichend.'}
$seen=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
foreach($reference in $snapshot.SelectNodes('/CitaviExchangeData/References/Reference')){if(!$seen.Add((GuidD $reference.GetAttribute('id')))){throw 'Doppelte Titel-ID.'}}
$people=@{};foreach($person in $snapshot.SelectNodes('/CitaviExchangeData/Persons/Person')){$id=GuidD $person.GetAttribute('id');if($people.ContainsKey($id)){throw 'Doppelte Personen-ID.'};$people[$id]=$person}
$references=@();$personIds=@()
for($i=1;$i -le 2;$i++){
 $title='Citavi Matrix '+'{0:D3}' -f $i;$matches=@($snapshot.SelectNodes('/CitaviExchangeData/References/Reference')|Where-Object {(Value $_ 'Title') -ceq $title -and (Value $_ 'ReferenceType') -ceq 'Book'})
 if($matches.Count -ne 1){throw 'Eindeutiger synthetischer Basis-Buchtitel fehlt.'};$reference=$matches[0];$references+=,$reference
 $links=@($snapshot.SelectNodes('/CitaviExchangeData/ReferenceAuthors/OnetoN')|Where-Object {$_.InnerText.Split(';')[0] -ceq $reference.GetAttribute('id')})
 if($links.Count -ne 1 -or $links[0].InnerText.Split(';').Count -ne 2){throw 'Genau ein synthetischer Autor je Basistitel erforderlich.'}
 $personId=GuidD $links[0].InnerText.Split(';')[1]
 if(!$people.ContainsKey($personId) -or (Value $people[$personId] 'FirstName') -cne 'Test' -or (Value $people[$personId] 'LastName') -cne ('Matrixperson'+'{0:D2}' -f $i) -or (Value $people[$personId] 'Protected') -iin @('true','1')){throw 'Synthetische Personenidentitaet fehlt oder ist geschuetzt.'};$personIds+=,$personId
}
if($personIds[0] -ceq $personIds[1]){throw 'Zwei verschiedene Testpersonen erforderlich.'}
$pdfPath=FullPath $PdfFile;$imports=FullPath $settings.importSourceDirectory
if(!(IsWithin $pdfPath $imports) -or [IO.Path]::GetExtension($pdfPath) -ine '.pdf'){throw 'Test-PDF muss im gebundenen Importverzeichnis liegen.'}
$pdfBytes=ReadBounded $pdfPath 26214400
if($pdfBytes.Length -lt 8 -or [Text.Encoding]::ASCII.GetString($pdfBytes,0,5) -cne '%PDF-'){throw 'PDF-Header fehlt; keine vollstaendige PDF-Inhaltspruefung behauptet.'}
$pdfHash=Digest $pdfBytes;$packageId=[guid]::NewGuid().ToString('N');$marker=$packageId.Substring(0,8)
$cases=@();$files=@();$utf8=[Text.UTF8Encoding]::new($false,$true)
function Case([string]$id,[string]$operation,[string]$parameter,[string]$file,[string]$undo){return [ordered]@{id=$id;operation=$operation;parameter=$parameter;inputFile=$file;inputSha256=$null;undoOperation=$undo;restoreBeforeNextCase=($undo -ne '');sdkPlanRequired=$true;sdkPlanFile=$null;sdkPlanSha256=$null;nativeRequestId=$null;state='not-started';webObservedUtc=$null;webObservedValue=$null;independentVerificationComplete=$false}}
function ProposalXml([string]$operation){$d=New-Object Xml.XmlDocument;$d.LoadXml('<people/>');$d.DocumentElement.SetAttribute('operation',$operation);$d.DocumentElement.SetAttribute('maximumAffectedReferences','20');return ,$d}
$values=[ordered]@{Volume='12';Number='17. November 2026';OnlineAddress='https://example.org/c5-test';TitleSupplement='Diss. Synthetic 2026';Doi='10.1234/c5synthetic';Isbn='978-3-16-148410-0';AccessDate='17.11.2026'}
$rows=@();foreach($name in $values.Keys){$rows+=@{id=$references[0].GetAttribute('id');field=$name;value=$values[$name]}}
$files+=@{name='Felder.json';bytes=$utf8.GetBytes((ConvertTo-Json -InputObject @($rows) -Depth 5))};$cases+=,(Case 'fields' 'apply-batch' 'ChangesFile' 'Felder.json' 'undo')
$rows=@(@{id=$references[0].GetAttribute('id');field='CitationKey';value=('C5_Matrix_'+$marker)})
$files+=@{name='Schluessel.json';bytes=$utf8.GetBytes((ConvertTo-Json -InputObject @($rows) -Depth 5))};$cases+=,(Case 'citation-key' 'apply-batch' 'ChangesFile' 'Schluessel.json' 'undo')
$rename=ProposalXml 'rename-person';$rename.DocumentElement.SetAttribute('personId',$personIds[0]);$rename.DocumentElement.SetAttribute('FirstName','Test');$rename.DocumentElement.SetAttribute('LastName',('Matrixperson01 '+[char]0x00FC+' '+$marker))
$files+=@{name='Person-Name.xml';bytes=$utf8.GetBytes($rename.OuterXml)};$cases+=,(Case 'rename-person' 'rename-person' 'PersonCommandFile' 'Person-Name.xml' 'undo-persons')
$replace=ProposalXml 'replace-reference-persons';$replace.DocumentElement.SetAttribute('referenceId',$references[0].GetAttribute('id'));$replace.DocumentElement.SetAttribute('role','Authors')
foreach($personId in @($personIds[1],$personIds[0])){$node=$replace.CreateElement('person');$node.SetAttribute('id',$personId);[void]$replace.DocumentElement.AppendChild($node)}
$files+=@{name='Person-Rolle.xml';bytes=$utf8.GetBytes($replace.OuterXml)};$cases+=,(Case 'replace-persons' 'replace-reference-persons' 'PersonCommandFile' 'Person-Rolle.xml' 'undo-persons')
$merge=ProposalXml 'merge-persons';$merge.DocumentElement.SetAttribute('sourceId',$personIds[1]);$merge.DocumentElement.SetAttribute('targetId',$personIds[0])
$files+=@{name='Person-Merge.xml';bytes=$utf8.GetBytes($merge.OuterXml)};$cases+=,(Case 'merge-persons' 'merge-persons' 'PersonCommandFile' 'Person-Merge.xml' 'undo-persons')
$categories=New-Object Xml.XmlDocument;$categories.LoadXml('<paths><path key="c5"><segment/></path></paths>');$categories.SelectSingleNode('/paths/path/segment').InnerText=([string][char]0x00A7)+' 901 C5 Matrix '+$marker
$files+=@{name='Kategorien.xml';bytes=$utf8.GetBytes($categories.OuterXml)};$cases+=,(Case 'category-path' 'create-category-paths' 'CategoryCommandFile' 'Kategorien.xml' '')
$record=New-Object Xml.XmlDocument;$record.LoadXml('<record type="Book"><field name="Title"/><field name="Year">2026</field><file/></record>');$record.SelectSingleNode('/record/field[@name="Title"]').InnerText='Citavi C5 Import '+$packageId
$file=$record.SelectSingleNode('/record/file');$file.SetAttribute('source',$pdfPath);$file.SetAttribute('sha256',$pdfHash)
$files+=@{name='Import.xml';bytes=$utf8.GetBytes($record.OuterXml)};$cases+=,(Case 'pdf-import' 'import-record' 'RecordFile' 'Import.xml' '')
$manifest=[ordered]@{control=[ordered]@{schema=1;state='offline-inputs-prepared-not-sdk-plan';liveStarted=$false;projectMutationAttempted=$false;remoteVerified=$false;independentVerificationComplete=$false};data=[ordered]@{packageId=$packageId;createdUtc=[DateTime]::UtcNow.ToString('o');projectName=$settings.projectName;projectPath=$settings.projectPath;projectKey=$key;session=$session;referenceCount=$total;sourceEvidence=@(@{file=$settingsPath;sha256=(Digest $settingsBytes)},@{file=$statusPath;sha256=(Digest $statusBytes)},@{file=$snapshotReplyPath;sha256=(Digest $replyBytes)},@{file=$snapshotPath;sha256=(Digest $snapshotBytes)});pdf=@{file=$pdfPath;sha256=$pdfHash;headerOnlyChecked=$true};personAffectedReferenceLimit=20;cases=$cases;remainingCases=@('assign-categories-after-fresh-id-read','rename-categories-after-fresh-id-read','restart-stored-checkpoint-comparison');requirements=@('fresh-archive-and-actual-sdk-plan-before-each-apply','review-complete-person-impact-list','manual-checkbox-for-apply-and-save','restore-person-and-field-case-before-next-case','separate-independent-web-observation','new-archive-after-import-before-further-writes');result='not-performed'}}
# Only input preparation: no IPC endpoint, SDK, live macro or process backend.
[void][IO.Directory]::CreateDirectory($output)
function NewFile([string]$name,[byte[]]$bytes){$stream=[IO.File]::Open((Join-Path $output $name),[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None);try{$stream.Write($bytes,0,$bytes.Length);$stream.Flush($true)}finally{$stream.Dispose()}}
foreach($file in $files){NewFile $file.name $file.bytes;foreach($case in $cases){if($case.inputFile -ceq $file.name){$case.inputSha256=Digest $file.bytes}}}
NewFile 'Matrix.json' ($utf8.GetBytes((ConvertTo-Json -InputObject $manifest -Depth 12)))
[pscustomobject]@{control=$manifest.control;data=@{directory=$output;manifest=(Join-Path $output 'Matrix.json');forwardOperations=$cases.Count;liveRequestsSent=0;result='not-performed'}}
