param([Parameter(Mandatory)][string]$TestDirectory,
 [ValidateRange(0,15)][int]$ShardIndex=0,[ValidateRange(1,16)][int]$ShardCount=1)
if($ShardIndex -ge $ShardCount){throw 'ShardIndex must be smaller than ShardCount.'}
# Every case belongs to exactly one shard. The cases share no state.
$script:case=0
function Mine([string[]]$Cases){foreach($c in $Cases){if($script:case++ % $ShardCount -eq $ShardIndex){$c}}}
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $TestDirectory){throw 'New test directory required.'};[void][IO.Directory]::CreateDirectory($TestDirectory)
$script:n=0
function Check([bool]$ok,[string]$label){if(!$ok){throw $label};$script:n++;'PASS matrix seed '+$label}
$fake=@'
param([string]$Operation,[string]$RecordFile,[string]$CategoryCommandFile,[string]$Id,[string]$Field,[int]$TimeoutSeconds)
$ErrorActionPreference='Stop'
$config=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'local-settings.json') -Raw -Encoding UTF8|ConvertFrom-Json
$statePath=Join-Path $PSScriptRoot 'state.json';$state=Get-Content -LiteralPath $statePath -Raw -Encoding UTF8|ConvertFrom-Json
function PersonId([string]$name){return ('30000000-0000-0000-0000-{0:D12}' -f [int]$name.Substring($name.Length-2))}
[IO.File]::AppendAllText((Join-Path $PSScriptRoot 'calls.txt'),$Operation+"`n")
[xml]$reply='<result ok="true"/>';$r=$reply.DocumentElement;$session=Join-Path $config.bridgeRoot ('a'*32)
foreach($pair in @(@('session',('a'*32)),@('requestId',([guid]::NewGuid().ToString('N'))),@('projectPath',$config.projectPath))){$r.SetAttribute($pair[0],$pair[1])}
switch($Operation){
 status {
  $r.SetAttribute('name',$config.projectName);$r.SetAttribute('type','DesktopCloud');$r.SetAttribute('total',[string]@($state.refs).Count);$r.SetAttribute('writes','True');$r.SetAttribute('dirty','False')
  $ready=$reply.CreateElement('cloudReadiness');$ready.SetAttribute('pdfImportSupported','true');$ready.SetAttribute('writeAllowed','True');$ready.SetAttribute('unsavedChangesCount','0');[void]$r.AppendChild($ready)
  if($state.mode -eq 'deny-writes'){$r.SetAttribute('writes','False')};if($state.mode -eq 'old-upload'){$ready.SetAttribute('pdfImportSupported','false')}
 }
 import-record {
  [xml]$doc=[IO.File]::ReadAllText($RecordFile);$index=@($state.refs).Count+1;$id='00000000-0000-0000-0000-{0:D12}' -f $index
  $state.refs+=@{id=$id;title=$doc.record.SelectSingleNode('field[@name="Title"]').InnerText;year=$doc.record.SelectSingleNode('field[@name="Year"]').InnerText;notes=$doc.record.SelectSingleNode('field[@name="Notes"]').InnerText;person=$doc.record.author.last;category=''}
  if($state.mode -eq 'fail-at-2' -and $index -eq 2){[IO.File]::WriteAllText($statePath,(ConvertTo-Json $state -Depth 6));throw 'Synthetic unknown upload outcome'}
  if($state.mode -eq 'duplicate-id' -and $index -eq 2){$id=$state.refs[0].id}
  if($state.mode -eq 'session-change' -and $index -eq 2){$r.SetAttribute('session',('b'*32))}
  $r.SetAttribute('created','True');$r.SetAttribute('referenceId',$id)
  $files=@($doc.SelectNodes('/record/file'));$r.SetAttribute('attached',[string]$files.Count);$r.SetAttribute('verification','cloud-sdk');$r.SetAttribute('remoteVerified','false');$r.SetAttribute('metadataAction','created')
  foreach($file in $files){$a=$reply.CreateElement('attachment');$a.SetAttribute('verified','true');$a.SetAttribute('sha256',$file.GetAttribute('sha256'));$a.SetAttribute('locationId',[guid]::NewGuid().ToString());[void]$r.AppendChild($a)}
  if($index -eq 1){switch($state.mode){
   'attached-missing' {$r.RemoveAttribute('attached')};'attached-wrong' {$r.SetAttribute('attached','0')};'verification-missing' {$r.RemoveAttribute('verification')};'verification-wrong' {$r.SetAttribute('verification','local')};'remote-claim' {$r.SetAttribute('remoteVerified','true')};'action-wrong' {$r.SetAttribute('metadataAction','updated')}
   'attachment-missing' {[void]$r.RemoveChild($r.SelectSingleNode('attachment'))};'attachment-hash' {$r.SelectSingleNode('attachment').SetAttribute('sha256',('0'*64))};'attachment-location' {$r.SelectSingleNode('attachment').SetAttribute('locationId','not-a-guid')};'attachment-unverified' {$r.SelectSingleNode('attachment').SetAttribute('verified','false')}
  }}
 }
 get-field {$found=@($state.refs|Where-Object {$_.id -ceq $Id});if($found.Count -ne 1){throw 'Mock reference missing'};$r.InnerText=$found[0].title}
 save {$r.SetAttribute('saved','true');if($state.mode -eq 'save-not-confirmed'){$r.SetAttribute('saved','false')}}
 create-category-paths {[xml]$doc=[IO.File]::ReadAllText($CategoryCommandFile);$state.categories=@();for($i=1;$i -le 3;$i++){$p=$reply.CreateElement('path');$p.SetAttribute('key',('p'+$i));$id='10000000-0000-0000-0000-{0:D12}' -f $i;if($state.mode -eq 'category-same-id'){$id='10000000-0000-0000-0000-000000000001'};$p.SetAttribute('id',$id);[void]$r.AppendChild($p);$segments=@($doc.SelectNodes('/paths/path[@key="p'+$i+'"]/segment'));$state.categories+=@{id=$id;name=$segments[-1].InnerText}}}
 assign-categories {[xml]$doc=[IO.File]::ReadAllText($CategoryCommandFile);foreach($assignment in $doc.assignments.assignment){$found=@($state.refs|Where-Object {$_.id -ceq $assignment.id});$found[0].category=[string]$assignment.category.id}}
 snapshot {
  $state.snapshots++;[xml]$d='<CitaviExchangeData><Persons/><References/><ReferenceCategories/><ReferenceAuthors/><Categories/></CitaviExchangeData>'
  foreach($person in @($state.refs|ForEach-Object {$_.person}|Select-Object -Unique)){$p=$d.CreateElement('Person');$p.SetAttribute('id',(PersonId $person));foreach($pair in @(@('FirstName','Test'),@('LastName',[string]$person))){$n=$d.CreateElement($pair[0]);$n.InnerText=$pair[1];[void]$p.AppendChild($n)};[void]$d.DocumentElement.FirstChild.AppendChild($p)}
  if($state.mode -eq 'metadata-present' -and !$state.refs.Count){$p=$d.CreateElement('Person');[void]$d.DocumentElement.FirstChild.AppendChild($p)}
  foreach($row in $state.refs){$ref=$d.CreateElement('Reference');$ref.SetAttribute('id',$row.id);$title=$d.CreateElement('Title');$title.InnerText=$row.title;if($state.mode -eq 'snapshot-mismatch' -and $state.refs.Count -eq 50){$title.InnerText='Wrong title'};[void]$ref.AppendChild($title);[void]$d.SelectSingleNode('/CitaviExchangeData/References').AppendChild($ref)
   foreach($field in @('Year','Notes')){if($field -ceq 'Notes' -and $state.mode -eq 'notes-missing'){continue};$n=$d.CreateElement($field);$n.InnerText=if($field -ceq 'Year'){$row.year}else{$row.notes};if($field -ceq 'Notes' -and $state.mode -eq 'notes-wrong'){$n.InnerText='Wrong notes'};[void]$ref.AppendChild($n)}
   $author=$d.CreateElement('OnetoN');$personId=PersonId $row.person;if($state.mode -eq 'author-wrong'){$personId='30000000-0000-0000-0000-000000000010'};$author.InnerText=$row.id+';'+$personId;[void]$d.SelectSingleNode('/CitaviExchangeData/ReferenceAuthors').AppendChild($author)
   if($row.category){$link=$d.CreateElement('OnetoN');$link.InnerText=$row.id+';'+$row.category;[void]$d.SelectSingleNode('/CitaviExchangeData/ReferenceCategories').AppendChild($link)}
   if($row.category -and $state.mode -eq 'extra-assignment'){$link=$d.CreateElement('OnetoN');$link.InnerText=$row.id+';10000000-0000-0000-0000-000000000003';[void]$d.SelectSingleNode('/CitaviExchangeData/ReferenceCategories').AppendChild($link)}
  }
  foreach($category in $state.categories){if($state.mode -eq 'category-missing-object'){continue};$c=$d.CreateElement('Category');$c.SetAttribute('id',$category.id);$n=$d.CreateElement('Name');$n.InnerText=$category.name;if($state.mode -eq 'category-wrong-name'){$n.InnerText='Wrong category'};[void]$c.AppendChild($n);[void]$d.SelectSingleNode('/CitaviExchangeData/Categories').AppendChild($c)}
  $path=Join-Path $session ('snapshot-'+$state.snapshots+'.xml');$d.Save($path);$r.SetAttribute('file',$path)
 }
 default {throw ('Unexpected mock operation: '+$Operation)}
}
[IO.File]::WriteAllText($statePath,(ConvertTo-Json $state -Depth 6));$reply.OuterXml
'@
function Fixture([string]$name,[string]$mode='normal'){
 $root=Join-Path $TestDirectory $name;$bridge=Join-Path $root 'bridge-data';[void][IO.Directory]::CreateDirectory((Join-Path $bridge ('a'*32)))
 $pdfs=@();for($i=1;$i -le 3;$i++){$p=Join-Path $root ('source-'+$i+'.pdf');[IO.File]::WriteAllText($p,"%PDF-1.4`nFIXTURE $i`n%%EOF");$pdfs+=$p}
 $null=& (Join-Path $PSScriptRoot '..\scripts\Prepare-CloudMatrix.ps1') -OutputDirectory (Join-Path $root 'Fixture') -PdfPaths $pdfs
 [IO.File]::Copy((Join-Path $PSScriptRoot '..\scripts\Matrix-befuellen.ps1'),(Join-Path $root 'Matrix-befuellen.ps1'))
 [IO.File]::WriteAllText((Join-Path $root 'Bruecke.ps1'),$fake,[Text.UTF8Encoding]::new($true))
 [IO.File]::WriteAllText((Join-Path $root 'local-settings.json'),(ConvertTo-Json @{runtimeDirectory=$root;bridgeRoot=$bridge;projectName='CitaviBridgeTest-Matrix';projectType='DesktopCloud';mode='CloudTestWrites';cloudWritesEnabled=$true;cloudTestProjectConfirmed=$true;projectPath=('cloud:h'+('1'*30))}),[Text.UTF8Encoding]::new($true))
 $refs=@();if($mode -eq 'not-empty'){$refs+=@{id='00000000-0000-0000-0000-000000000001';title='Existing';person='Other';category=''}}
 [IO.File]::WriteAllText((Join-Path $root 'state.json'),(ConvertTo-Json @{mode=$mode;refs=$refs;categories=@();snapshots=0} -Depth 6));return $root
}
if(Mine 'normal'){
$root=Fixture 'normal';$r=& (Join-Path $root 'Matrix-befuellen.ps1') -ConfirmSyntheticMatrixSeed
$report=Get-Content -LiteralPath (Join-Path $root 'Matrix-Anlage.json') -Raw|ConvertFrom-Json;$calls=@(Get-Content -LiteralPath (Join-Path $root 'calls.txt'))
Check ($r.state -ceq 'sdk-seed-completed' -and $r.references -eq 50 -and !$r.remoteVerified) 'fifty-record run completes without remote claim'
Check (@($report.records).Count -eq 50 -and @($report.records.referenceId|Select-Object -Unique).Count -eq 50 -and !$report.pendingRecord) 'fifty distinct created IDs journalled'
Check (@($calls|Where-Object {$_ -ceq 'import-record'}).Count -eq 50 -and @($calls|Where-Object {$_ -ceq 'get-field'}).Count -eq 50) 'one import and readback per record without retry'
Check (@($calls|Where-Object {$_ -ceq 'save'}).Count -eq 51 -and @($calls|Where-Object {$_ -ceq 'snapshot'}).Count -eq 2) 'each record and category batch saved with baseline and final snapshot'
Check (@($calls|Where-Object {$_ -ceq 'assign-categories'}).Count -eq 1 -and $report.assignmentRequestId) 'single fifty-title category assignment'
$before=$calls.Count;$failed=$false;try{$null=& (Join-Path $root 'Matrix-befuellen.ps1') -ConfirmSyntheticMatrixSeed}catch{$failed=$true}
Check ($failed -and @(Get-Content -LiteralPath (Join-Path $root 'calls.txt')).Count -eq $before) 'existing seed journal forbids rerun before calls'
}
foreach($mode in (Mine @('deny-writes','old-upload','not-empty','metadata-present','fail-at-2','duplicate-id','session-change','save-not-confirmed','snapshot-mismatch','attached-missing','attached-wrong','verification-missing','verification-wrong','remote-claim','action-wrong','attachment-missing','attachment-hash','attachment-location','attachment-unverified','notes-wrong','notes-missing','author-wrong','category-same-id','category-wrong-name','category-missing-object','extra-assignment'))){
 $root=Fixture $mode $mode;$failed=$false;try{$null=& (Join-Path $root 'Matrix-befuellen.ps1') -ConfirmSyntheticMatrixSeed}catch{$failed=$true}
 $report=Get-Content -LiteralPath (Join-Path $root 'Matrix-Anlage.json') -Raw|ConvertFrom-Json
 Check ($failed -and $report.state -ceq 'stopped-or-unknown') ($mode+' stops and keeps evidence')
 if($mode -eq 'fail-at-2'){$calls=@(Get-Content -LiteralPath (Join-Path $root 'calls.txt'));Check (@($report.records).Count -eq 1 -and $report.pendingRecord -and @($calls|Where-Object {$_ -ceq 'import-record'}).Count -eq 2) 'unknown second import neither retried nor undone'}
}
if(Mine 'input-guards'){
$root=Fixture 'confirm';$failed=$false;try{$null=& (Join-Path $root 'Matrix-befuellen.ps1')}catch{$failed=$true}
Check ($failed -and !(Test-Path -LiteralPath (Join-Path $root 'calls.txt'))) 'explicit confirmation required before client invocation'
$root=Fixture 'hash';[IO.File]::AppendAllText((Join-Path $root 'Fixture\record-001.xml'),' ');$failed=$false;try{$null=& (Join-Path $root 'Matrix-befuellen.ps1') -ConfirmSyntheticMatrixSeed}catch{$failed=$true}
Check ($failed -and !(Test-Path -LiteralPath (Join-Path $root 'calls.txt'))) 'changed input hash rejected before any client call'
$root=Fixture 'duplicate-paths';$file=Join-Path $root 'Fixture\category-paths.xml';[xml]$doc=[IO.File]::ReadAllText($file);$rows=@($doc.SelectNodes('/paths/path'));for($i=1;$i -lt 3;$i++){while($rows[$i].HasChildNodes){[void]$rows[$i].RemoveChild($rows[$i].FirstChild)};foreach($child in $rows[0].ChildNodes){[void]$rows[$i].AppendChild($child.CloneNode($true))}};$doc.Save($file);$manifestFile=Join-Path $root 'Fixture\matrix-manifest.json';$manifest=ConvertFrom-Json ([IO.File]::ReadAllText($manifestFile));$manifest.categoryPaths.sha256=(Get-FileHash -LiteralPath $file).Hash.ToLowerInvariant();[IO.File]::WriteAllText($manifestFile,(ConvertTo-Json $manifest -Depth 7));$failed=$false;try{$null=& (Join-Path $root 'Matrix-befuellen.ps1') -ConfirmSyntheticMatrixSeed}catch{$failed=$true};Check ($failed -and !(Test-Path -LiteralPath (Join-Path $root 'calls.txt'))) 'identical category paths rejected even with valid updated manifest hash'
}
'RESULT '+$script:n+' matrix seed checks passed; fake file client only'
