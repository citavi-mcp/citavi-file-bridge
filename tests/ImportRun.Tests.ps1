param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $TestDirectory){throw 'New test directory required.'};[void][IO.Directory]::CreateDirectory($TestDirectory)
$script:n=0
function Check([bool]$ok,[string]$label){if(!$ok){throw $label};$script:n++;'PASS import run '+$label}
$fake=@'
param([string]$Operation,[string]$RecordFile,[string]$Id,[string]$Field,[int]$TimeoutSeconds)
$ErrorActionPreference='Stop'
$config=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'local-settings.json')))
$statePath=Join-Path $PSScriptRoot 'state.json';$state=ConvertFrom-Json ([IO.File]::ReadAllText($statePath))
function Persist {[IO.File]::WriteAllText($statePath,(ConvertTo-Json $state -Depth 7))}
[IO.File]::AppendAllText((Join-Path $PSScriptRoot 'calls.txt'),$Operation+"`n")
[xml]$reply='<result ok="true" remoteVerified="false"/>';$r=$reply.DocumentElement
$token='a'*32;$session=Join-Path $config.bridgeRoot $token;$request=[guid]::NewGuid().ToString('N')
if($state.mode -eq 'reused-request'){$request='f'*32}
foreach($pair in @(@('session',$token),@('requestId',$request),@('projectPath',$config.projectPath))){$r.SetAttribute($pair[0],$pair[1])}
switch($Operation){
 status {
  $r.SetAttribute('name',$config.projectName);$r.SetAttribute('type','DesktopCloud');$r.SetAttribute('total',[string]@($state.refs).Count);$r.SetAttribute('writes','True');$r.SetAttribute('dirty','False')
  if($state.mode -eq 'dirty'){$r.SetAttribute('dirty','True')}
  $ready=$reply.CreateElement('cloudReadiness');$ready.SetAttribute('pdfImportSupported','true');$ready.SetAttribute('writeAllowed','True');$ready.SetAttribute('unsavedChangesCount','0');[void]$r.AppendChild($ready)
  if($state.mode -eq 'upload-disabled'){$ready.SetAttribute('pdfImportSupported','false')}
 }
 import-record {
  $state.imports++;[xml]$doc=[IO.File]::ReadAllText($RecordFile);$record=$doc.DocumentElement;$title=$record.SelectSingleNode('field[@name="Title"]').InnerText
  $existing=$record.GetAttribute('existingId');$allowed=$record.GetAttribute('allowNewDespite');$parent=$record.SelectSingleNode('parent');$parentId=if($parent){$parent.GetAttribute('id')}else{''}
  $matches=@($state.refs|Where-Object {$_.title -ceq $title -and $_.type -ceq $record.GetAttribute('type') -and $_.parent -ceq $parentId})
  if(!$existing -and $matches.Count -and !$allowed){
   $state.duplicateChecks++;$state.duplicateRequest=$request
   if($state.mode -eq 'negative-snapshot-change'){$state.refs[0].title='Changed during rejected duplicate'}
   Persist
   $message='Moegliche Dublette oder andere Ausgabe; Kandidaten pruefen und exakt bestaetigen: '+$matches[0].id
   if($state.mode -eq 'negative-text-only'){throw $message}
   if($state.mode -eq 'negative-wrong-candidate'){$message='Moegliche Dublette oder andere Ausgabe; Kandidaten pruefen und exakt bestaetigen: '+$state.refs[0].id}
   $r.SetAttribute('ok','false');$errorNode=$reply.CreateElement('error');$errorNode.InnerText=$message;[void]$r.AppendChild($errorNode)
   $response=Join-Path $session ($request+'.response.xml');$reply.Save($response)
   if($state.mode -eq 'negative-journal'){[IO.File]::WriteAllText((Join-Path $session ($request+'.import.xml')),'<import state="unknown-after-sdk-attempt"/>')}
   $failure=[InvalidOperationException]::new($message);$failure.Data['outcome']='failed-or-unknown';$failure.Data['session']=$token;$failure.Data['requestId']=$request;$failure.Data['responsePath']=$response
   throw $failure
  }
  if($allowed){
   if($matches.Count -ne 1 -or $matches[0].id -cne $allowed -or [string]::IsNullOrWhiteSpace($record.GetAttribute('allowNewReason'))){throw 'Mock exact candidate acknowledgement missing'}
   $state.approvedCandidate=$allowed
  }
  if($existing){
   $target=@($state.refs|Where-Object {$_.id -ceq $existing});if($target.Count -ne 1){throw 'Mock existing ID missing'};$target=$target[0]
   if($target.title -cne $title -or $target.type -cne $record.GetAttribute('type') -or $target.parent -cne $parentId){throw 'Mock existing identity mismatch'}
   foreach($fieldNode in $record.SelectNodes('field')){switch($fieldNode.GetAttribute('name')){Title {$actual=$target.title};Year {$actual=$target.year};Notes {$actual=$target.notes};default {throw 'Mock unsupported field'}};if($actual -cne $fieldNode.InnerText){throw 'Mock existing field assertion mismatch'}}
   if($record.HasAttribute('allowNewDespite') -or $record.HasAttribute('allowNewReason')){throw 'Mock invalid existing duplicate override'}
   $state.existingAssertions++
  }else{
   $id='20000000-0000-0000-0000-{0:D12}' -f (@($state.refs).Count+1)
   $target=[pscustomobject]@{id=$id;title=$title;type=$record.GetAttribute('type');parent=$parentId;year=$record.SelectSingleNode('field[@name="Year"]').InnerText;notes=$record.SelectSingleNode('field[@name="Notes"]').InnerText;pdfs=0}
   if($parent){$parents=@($state.refs|Where-Object {$_.id -ceq $parentId});if($parents.Count -ne 1 -or $parents[0].type -cne 'BookEdited' -or $parents[0].title -cne $parent.GetAttribute('expectedTitle') -or $parent.GetAttribute('expectedIsbn') -cne ''){throw 'Mock parent assertions wrong'}}
   $state.refs+=@($target)
  }
  $files=@($record.SelectNodes('file'));$target.pdfs+=$files.Count
  if($state.mode -eq 'unknown-upload' -and $state.imports -eq 2){Persist;throw 'Synthetic unknown after upload start'}
  $r.SetAttribute('referenceId',$target.id);$r.SetAttribute('created',([string](!$existing)));$r.SetAttribute('attached',[string]$files.Count);$r.SetAttribute('verification','cloud-sdk');$r.SetAttribute('metadataAction',$(if($existing){'assertions-only'}else{'created'}))
  if($state.mode -eq 'created-wrong' -and $state.imports -eq 1){$r.SetAttribute('created','False')}
  if($state.mode -eq 'attached-wrong' -and $state.imports -eq 2){$r.SetAttribute('attached','0')}
  if($state.mode -eq 'wrong-session' -and $state.imports -eq 2){$r.SetAttribute('session',('b'*32))}
  if($state.mode -eq 'wrong-action' -and $state.imports -eq 3){$r.SetAttribute('metadataAction','updated')}
  foreach($file in $files){$a=$reply.CreateElement('attachment');$a.SetAttribute('verified','true');$a.SetAttribute('locationId',[guid]::NewGuid().ToString());$a.SetAttribute('sha256',$file.GetAttribute('sha256'));[void]$r.AppendChild($a)}
  if($files.Count -and $state.imports -eq 2){switch($state.mode){'wrong-attachment-hash' {$r.SelectSingleNode('attachment').SetAttribute('sha256',('0'*64))};'bad-location' {$r.SelectSingleNode('attachment').SetAttribute('locationId','not-a-guid')};'unverified-attachment' {$r.SelectSingleNode('attachment').SetAttribute('verified','false')};'missing-attachment' {[void]$r.RemoveChild($r.SelectSingleNode('attachment'))}}}
 }
 get-field {
  $found=@($state.refs|Where-Object {$_.id -ceq $Id});if($found.Count -ne 1){throw 'Mock reference missing'}
  if($Field -ceq 'Title'){$r.InnerText=$found[0].title}elseif($Field -ceq 'ParentReference'){$r.InnerText=$found[0].parent;if($state.mode -eq 'wrong-parent'){$r.InnerText=$state.refs[0].id}}else{throw 'Mock field unsupported'}
 }
 save {$r.SetAttribute('saved','true');if($state.mode -eq 'save-false'){$r.SetAttribute('saved','false')}}
 snapshot {
  $state.snapshots++;[xml]$d='<CitaviExchangeData><References/></CitaviExchangeData>'
  foreach($row in $state.refs){$ref=$d.CreateElement('Reference');$ref.SetAttribute('id',$row.id);foreach($pair in @(@('Title',$row.title),@('Year',$row.year),@('Notes',$row.notes),@('ParentReference',$row.parent))){$node=$d.CreateElement($pair[0]);$node.InnerText=[string]$pair[1];if($state.mode -eq 'wrong-final-snapshot' -and $state.refs.Count -eq 55 -and $row.id.StartsWith('20000000') -and $pair[0] -ceq 'Title'){$node.InnerText='Wrong final title'};[void]$ref.AppendChild($node)};[void]$d.DocumentElement.FirstChild.AppendChild($ref)}
  if($state.mode -eq 'baseline-wrong-id' -and $state.refs.Count -eq 50){$d.DocumentElement.FirstChild.FirstChild.SetAttribute('id',[guid]::NewGuid().ToString())}
  $path=Join-Path $session ('snapshot-'+$state.snapshots+'.xml');$d.Save($path);$r.SetAttribute('file',$path)
 }
 default {throw ('Unexpected mock operation: '+$Operation)}
}
Persist;$reply.OuterXml
'@
function Fixture([string]$name,[string]$mode='normal'){
 $root=Join-Path $TestDirectory $name;$bridge=Join-Path $root 'bridge-data';[void][IO.Directory]::CreateDirectory((Join-Path $bridge ('a'*32)))
 $imports=Join-Path $root 'Fixture\imports';[void][IO.Directory]::CreateDirectory($imports);$pdfs=@()
 for($i=1;$i -le 3;$i++){$name='matrix-{0:D2}.pdf' -f $i;$path=Join-Path $imports $name;[IO.File]::WriteAllText($path,"%PDF-1.4`nSYNTHETIC IMPORT FIXTURE $i`n%%EOF");$pdfs+=@{path=('imports/'+$name);sha256=(Get-FileHash -LiteralPath $path).Hash.ToLowerInvariant()}}
 $settings=@{runtimeDirectory=$root;bridgeRoot=$bridge;projectName='CitaviBridgeTest-Matrix';projectType='DesktopCloud';mode='CloudTestWrites';cloudWritesEnabled=$true;cloudTestProjectConfirmed=$true;projectPath=('cloud:h'+('1'*30));importSourceDirectory=$imports}
 if($mode -eq 'wrong-mode'){$settings.mode='CloudReadOnly'}
 [IO.File]::WriteAllText((Join-Path $root 'local-settings.json'),(ConvertTo-Json $settings),[Text.UTF8Encoding]::new($true))
 [IO.File]::WriteAllText((Join-Path $root 'Fixture\matrix-manifest.json'),(ConvertTo-Json @{schema=1;expectedProjectName='CitaviBridgeTest-Matrix';pdfs=$pdfs} -Depth 5),[Text.UTF8Encoding]::new($true))
 $refs=@();$seed=@();for($i=1;$i -le 50;$i++){$id='10000000-0000-0000-0000-{0:D12}' -f $i;$title='Citavi Matrix {0:D3}' -f $i;$refs+=@{id=$id;title=$title;type='Book';parent='';year='2026';notes='Baseline note';pdfs=0};$seed+=@{referenceId=$id;title=$title}}
 $seedState=if($mode -eq 'seed-not-completed'){'stopped-or-unknown'}else{'sdk-seed-completed'}
 [IO.File]::WriteAllText((Join-Path $root 'Matrix-Anlage.json'),(ConvertTo-Json @{state=$seedState;projectPath=$settings.projectPath;records=$seed;pendingRecord=$null} -Depth 5),[Text.UTF8Encoding]::new($true))
 [IO.File]::WriteAllText((Join-Path $root 'state.json'),(ConvertTo-Json @{mode=$mode;refs=$refs;imports=0;snapshots=0;duplicateChecks=0;duplicateRequest='';approvedCandidate='';existingAssertions=0} -Depth 7))
 foreach($name in @('Importtest.ps1','Snapshot-vergleichen.ps1')){[IO.File]::Copy((Join-Path $PSScriptRoot ('..\scripts\'+$name)),(Join-Path $root $name))}
 [IO.File]::WriteAllText((Join-Path $root 'Bruecke.ps1'),$fake,[Text.UTF8Encoding]::new($true))
 if($mode -eq 'bad-pdf-hash'){[IO.File]::AppendAllText((Join-Path $imports 'matrix-01.pdf'),'CHANGED')}
 return $root
}
$root=Fixture 'normal';$r=& (Join-Path $root 'Importtest.ps1') -ConfirmSyntheticImportTest
$report=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $root 'Importtest.json')));$state=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $root 'state.json')));$calls=@(Get-Content -LiteralPath (Join-Path $root 'calls.txt'))
Check ($r.state -ceq 'sdk-import-test-completed' -and $r.newReferences -eq 5 -and $r.pdfAttachments -eq 2 -and !$r.remoteVerified) 'successful five-title two-PDF run keeps remote verification false'
Check ($state.refs.Count -eq 55 -and @($report.created).Count -eq 5 -and @($report.created.id|Select-Object -Unique).Count -eq 5 -and !$report.pending) 'five distinct new IDs and fifty baseline records retained'
Check ($state.imports -eq 7 -and @($calls|Where-Object {$_ -ceq 'save'}).Count -eq 6 -and @($calls|Where-Object {$_ -ceq 'get-field'}).Count -eq 7) 'seven distinct import cases six saves and readbacks without retry'
Check ($state.existingAssertions -eq 1 -and @($state.refs|Where-Object {$_.pdfs -eq 1}).Count -eq 2) 'existing title receives attachment through assertions-only path'
$child=@($state.refs|Where-Object {$_.type -ceq 'Contribution'});$parent=@($state.refs|Where-Object {$_.type -ceq 'BookEdited'})
Check ($child.Count -eq 1 -and $parent.Count -eq 1 -and $child[0].parent -ceq $parent[0].id) 'contribution uses exact new parent identity'
Check ($report.duplicateRejected -and $report.duplicateUnchanged -and $state.duplicateChecks -eq 1 -and $state.approvedCandidate -ceq $report.created[0].id) 'bound negative response and unchanged snapshot precede exact candidate acknowledgement'
[xml]$negative=[IO.File]::ReadAllText((Join-Path (Join-Path $root ('bridge-data\'+('a'*32))) ($state.duplicateRequest+'.response.xml')))
Check ($negative.result.SelectSingleNode('error') -and !$negative.result.HasAttribute('error')) 'negative response uses real dispatcher child-error format'
$before=$calls.Count;$failed=$false;try{$null=& (Join-Path $root 'Importtest.ps1') -ConfirmSyntheticImportTest}catch{$failed=$true}
Check ($failed -and @(Get-Content -LiteralPath (Join-Path $root 'calls.txt')).Count -eq $before) 'existing result prevents rerun before any client call'
foreach($mode in @('dirty','upload-disabled','wrong-session','reused-request','created-wrong','attached-wrong','save-false','unknown-upload','negative-text-only','negative-wrong-candidate','negative-journal','negative-snapshot-change','wrong-parent','wrong-final-snapshot','baseline-wrong-id','wrong-action','wrong-attachment-hash','bad-location','unverified-attachment','missing-attachment')){
 $root=Fixture $mode $mode;$failed=$false;try{$null=& (Join-Path $root 'Importtest.ps1') -ConfirmSyntheticImportTest}catch{$failed=$true}
 $report=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $root 'Importtest.json')));$state=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $root 'state.json')))
 Check ($failed -and $report.state -ceq 'stopped-or-unknown') ($mode+' stops and preserves honest evidence')
 if($mode -eq 'unknown-upload'){Check ($state.imports -eq 2 -and $report.pending.operation -ceq 'import-record' -and @($report.created).Count -eq 1) 'unknown second upload stays pending with one known new title and no retry'}
 if($mode -like 'negative-*'){Check ($state.imports -eq 6 -and !$state.approvedCandidate) ($mode+' never reaches acknowledged duplicate creation')}
}
foreach($mode in @('wrong-mode','seed-not-completed','bad-pdf-hash')){
 $root=Fixture $mode $mode;$failed=$false;try{$null=& (Join-Path $root 'Importtest.ps1') -ConfirmSyntheticImportTest}catch{$failed=$true}
 Check ($failed -and !(Test-Path -LiteralPath (Join-Path $root 'calls.txt'))) ($mode+' rejected before any client invocation')
}
$root=Fixture 'confirm';$failed=$false;try{$null=& (Join-Path $root 'Importtest.ps1')}catch{$failed=$true}
Check ($failed -and !(Test-Path -LiteralPath (Join-Path $root 'calls.txt'))) 'explicit synthetic confirmation required before invocation'
'RESULT '+$script:n+' import run checks passed; fake file client only'
