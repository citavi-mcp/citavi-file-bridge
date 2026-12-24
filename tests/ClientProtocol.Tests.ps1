param([Parameter(Mandatory)][string]$RuntimeDirectory)
$ErrorActionPreference='Stop'
$settings=Get-Content -LiteralPath (Join-Path $RuntimeDirectory 'local-settings.json') -Raw -Encoding UTF8|ConvertFrom-Json
$token=[guid]::NewGuid().ToString('N');$key='synthetic-test-project-key'
$session=Join-Path $settings.bridgeRoot $token;[void][IO.Directory]::CreateDirectory($session)
$manifest=[xml]'<bridge/>'
foreach($pair in @(@('version','6'),@('state','open'),@('session',$token),@('directory',$session),@('projectKey',$key),@('projectName',$settings.projectName),@('projectType','DesktopSQLite'),@('projectPath',$settings.projectPath))){$manifest.DocumentElement.SetAttribute($pair[0],[string]$pair[1])}
$manifest.DocumentElement.SetAttribute('attemptProtocol','1')
$manifest.DocumentElement.SetAttribute('peopleProtocol','1')
$manifest.DocumentElement.SetAttribute('planProtocol','1')
$manifest.Save((Join-Path $session 'manifest.xml'))
$record=Join-Path $session 'record.xml';[IO.File]::WriteAllText($record,'<record type="Book" metadataOnly="true"><field name="Title">Synthetic &amp; test</field></record>')
$paths=Join-Path $session 'paths.xml';[IO.File]::WriteAllText($paths,'<paths><path key="p0"><segment>Chapter</segment></path></paths>')
$assign=Join-Path $session 'assign.xml';[IO.File]::WriteAllText($assign,'<assignments><assignment id="test" title="Synthetic" expectedCategories=""><category id="cat"/></assignment></assignments>')
$rename=Join-Path $session 'rename.xml';[IO.File]::WriteAllText($rename,'<renames><rename id="cat" expectedName="Old" newName="New"/></renames>')
$changes=Join-Path $session 'changes.json';[IO.File]::WriteAllText($changes,'[{"id":"test","field":"Title","expected":"Old","value":"New"}]')
$peopleSpec=Join-Path $session 'people.xml';[IO.File]::WriteAllText($peopleSpec,'<people operation="rename-person" maximumAffectedReferences="10" personId="00000000-0000-0000-0000-000000000001" FirstName="Synthetic &amp; test" LastName="Müller"/>',[Text.UTF8Encoding]::new($true))
$peoplePlan=Join-Path $session 'person-plan.xml';[IO.File]::WriteAllText($peoplePlan,'<personPlan schema="1" operation="rename-person"><empty></empty><short /></personPlan>',[Text.UTF8Encoding]::new($true))
$job=Start-Job -ArgumentList $session -ScriptBlock {
 param($folder)
 $ErrorActionPreference='Stop'
 $limit=[DateTime]::UtcNow.AddSeconds(50)
 while([DateTime]::UtcNow -lt $limit){
  foreach($file in Get-ChildItem -LiteralPath $folder -Filter '*.request.xml'){
   $requestDoc=$null;$c=$null
   try{
    $requestDoc=[xml]([IO.File]::ReadAllText($file.FullName));$c=$requestDoc.DocumentElement
    if($c.get_Name() -cne 'command' -or $file.Name -cne ($c.GetAttribute('requestId')+'.request.xml')){continue}
   }catch{continue}
   [IO.File]::Copy($file.FullName,(Join-Path $folder ($c.requestId+'.capture.xml')))
   [IO.File]::Move($file.FullName,$file.FullName+'.claimed')
   $response=[xml]'<result ok="true"/>'
   # Real status replies have a name attribute, which shadows XmlElement.Name in PowerShell.
   if($c.GetAttribute('operation') -eq 'status'){$response.DocumentElement.SetAttribute('name','Synthetic Project')}
   foreach($name in 'requestId','attemptId','session','projectKey','projectPath'){$response.DocumentElement.SetAttribute($name,$c.GetAttribute($name))}
   if($c.GetAttribute('field') -eq 'test-duplicate'){
    $response.DocumentElement.SetAttribute('attemptId','older-attempt');$old=Join-Path $folder ($c.GetAttribute('requestId')+'.response.xml');$response.Save($old)
    $response.DocumentElement.SetAttribute('attemptId',$c.GetAttribute('attemptId'));$response.DocumentElement.SetAttribute('ok','false');$response.DocumentElement.SetAttribute('outcome','not-executed-duplicate')
    $response.Save((Join-Path $folder ($c.GetAttribute('attemptId')+'.duplicate-result.xml')))
    continue
   }
   if($c.GetAttribute('field') -eq 'test-error'){
    $response.DocumentElement.SetAttribute('ok','false')
    [void]$response.DocumentElement.AppendChild($response.CreateElement('error'));$response.result.error='Synthetic mutation failure'
   }
   if($c.GetAttribute('field') -in @('test-declined','test-declined-late')){
    $response.DocumentElement.SetAttribute('ok','false');$response.DocumentElement.SetAttribute('errorCode','user-declined')
    $response.DocumentElement.SetAttribute('mutationAttempted',$(if($c.GetAttribute('field') -eq 'test-declined'){'false'}else{'true'}))
   }
   if($c.GetAttribute('field') -eq 'test-invalid-response'){
    $response.LoadXml($response.OuterXml.Replace('<result','<unexpected').Replace('</result>','</unexpected>'))
   }
   if($c.GetAttribute('field') -eq 'test-line-endings'){$response.DocumentElement.InnerText="Zeile 1`r`nZeile 2`rZeile 3"}
   $temp=Join-Path $folder ($c.requestId+'.response.xml.tmp');$writerSettings=[Xml.XmlWriterSettings]::new();$writerSettings.NewLineHandling=[Xml.NewLineHandling]::Entitize
   $writer=[Xml.XmlWriter]::Create($temp,$writerSettings);try{$response.Save($writer)}finally{$writer.Dispose()};[IO.File]::Move($temp,$temp.Replace('.tmp',''))
  }
  Start-Sleep -Milliseconds 60
 }
}
try{
 $client=Join-Path $RuntimeDirectory 'Invoke-CitaviBridge.ps1'
 $manifest.DocumentElement.RemoveAttribute('attemptProtocol');$manifest.Save((Join-Path $session 'manifest.xml'))
 $incompatible=$false;try{& $client -SessionToken $token -ProjectKey $key -Operation status}catch{$incompatible=$_.Exception.Message -match 'nichts versandt'}
 if(!$incompatible -or @(Get-ChildItem -LiteralPath $session -Filter '*.capture.xml').Count){throw 'Old macro was not rejected before sending'}
 'PASS old macro capability rejected before request publication'
 $manifest.DocumentElement.SetAttribute('attemptProtocol','1');$manifest.Save((Join-Path $session 'manifest.xml'))
 foreach($case in @(
  @{Operation='status';Node='';Args=@{}},
  @{Operation='import-record';Node='record';Args=@{RecordFile=$record}},
  @{Operation='create-category-paths';Node='path';Args=@{CategoryCommandFile=$paths}},
  @{Operation='assign-categories';Node='assignment';Args=@{CategoryCommandFile=$assign}},
  @{Operation='rename-categories';Node='rename';Args=@{CategoryCommandFile=$rename}},
  @{Operation='apply-batch';Node='change';Args=@{ChangesFile=$changes}},
  @{Operation='prepare-person-plan';Node='people';Args=@{PersonCommandFile=$peopleSpec}},
  @{Operation='rename-person';Node='personPlan';Args=@{PersonCommandFile=$peoplePlan;PlanSha256=('a'*64)}},
  @{Operation='replace-reference-persons';Node='personPlan';Args=@{PersonCommandFile=$peoplePlan;PlanSha256=('a'*64)}},
  @{Operation='merge-persons';Node='personPlan';Args=@{PersonCommandFile=$peoplePlan;PlanSha256=('a'*64)}},
  @{Operation='undo-persons';Node='';Args=@{UndoRequestId=('c'*32);OriginalSessionToken=('d'*32)}}
 )){
  $extra=$case.Args;$reply=[xml](& $client -SessionToken $token -ProjectKey $key -Operation $case.Operation @extra -TimeoutSeconds 15)
  $capture=[xml](Get-Content -LiteralPath (Join-Path $session ($reply.result.requestId+'.capture.xml')) -Raw -Encoding UTF8)
  if($case.Node -and !$capture.DocumentElement.SelectSingleNode($case.Node)){throw ('Client hat Nutzlast nicht serialisiert: '+$case.Operation)}
  if($case.Operation -eq 'import-record' -and $capture.command.record.field.InnerText -cne 'Synthetic & test'){throw 'XML-Text nicht korrekt uebernommen.'}
  if($capture.command.projectKey -cne $key -or $capture.command.projectPath -ine $settings.projectPath){throw 'Clientidentitaet falsch.'}
  if($case.Operation -ceq 'prepare-person-plan' -and ($capture.command.people.GetAttribute('FirstName') -cne 'Synthetic & test' -or $capture.command.people.GetAttribute('LastName') -cne 'Müller')){throw 'Personendaten nicht exakt serialisiert.'}
  if($case.Operation -in @('rename-person','replace-reference-persons','merge-persons') -and $capture.command.GetAttribute('planSha256') -cne ('a'*64)){throw 'Personen-Planhash fehlt.'}
  if($case.Operation -ceq 'rename-person'){
   $rawCap=New-Object Xml.XmlDocument;$rawCap.PreserveWhitespace=$true;$rawCap.Load((Join-Path $session ($reply.result.requestId+'.capture.xml')))
   if($rawCap.SelectSingleNode('/command/personPlan').OuterXml -cne [IO.File]::ReadAllText($peoplePlan)){throw 'A-P2-2 personPlan IsEmpty/OuterXml changed during embedding.'}
  }
  if($case.Operation -ceq 'undo-persons' -and ($capture.command.GetAttribute('originalSessionToken') -cne ('d'*32) -or $capture.command.GetAttribute('undoRequestId') -cne ('c'*32))){throw 'Originalsitzung/Undo-ID nicht exakt serialisiert.'}
  'PASS client payload '+$case.Operation
 }
 $planFile=Join-Path $session 'write-plan.xml';[IO.File]::WriteAllText($planFile,'<writePlan schema="1"><command><change><expected></expected><value>12</value></change></command><short /></writePlan>')
 $proofFile=Join-Path $session 'archive-proof.xml';[IO.File]::WriteAllText($proofFile,'<archiveEvidence schema="1"/>')
 foreach($case in @(
  @{Operation='prepare-write-plan';Node='proposal/change';Args=@{TargetOperation='apply-batch';ChangesFile=$changes}},
  @{Operation='prepare-write-plan';Node='proposal/people';Args=@{TargetOperation='rename-person';PersonCommandFile=$peopleSpec}},
  @{Operation='apply-write-plan';Node='writePlan';Args=@{PlanFile=$planFile;PlanSha256=('e'*64);ArchiveEvidenceFile=$proofFile}},
  @{Operation='compare-write-state';Node='';Args=@{}}
 )){
  $extra=$case.Args;$reply=[xml](& $client -SessionToken $token -ProjectKey $key -Operation $case.Operation @extra -TimeoutSeconds 15)
  $capture=[xml]([IO.File]::ReadAllText((Join-Path $session ($reply.result.requestId+'.capture.xml'))))
  if($case.Node -and !$capture.DocumentElement.SelectSingleNode($case.Node)){throw 'Missing plan wire payload'}
  if($case.Operation -eq 'prepare-write-plan' -and $capture.command.proposal.operation -cne $extra.TargetOperation){throw 'Changed proposal operation'}
  if($case.Operation -eq 'apply-write-plan' -and (!$capture.command.archiveEvidence -or $capture.command.planSha256 -cne ('e'*64))){throw 'Missing bound plan evidence'}
  if($case.Operation -eq 'apply-write-plan' -and $capture.SelectSingleNode('/command/writePlan').OuterXml -cne [IO.File]::ReadAllText($planFile)){throw 'Plan serialization changed an explicit empty value.'}
  'PASS client plan wire '+$case.Operation+' '+$case.Node
 }
 $wireCount=@(Get-ChildItem -LiteralPath $session -Filter '*.capture.xml').Count
 $manifest.DocumentElement.RemoveAttribute('planProtocol');$manifest.Save((Join-Path $session 'manifest.xml'))
 $rejected=$false;try{& $client -SessionToken $token -ProjectKey $key -Operation compare-write-state}catch{$rejected=$_.Exception.Message -match 'nichts versandt'}
 if(!$rejected -or @(Get-ChildItem -LiteralPath $session -Filter '*.capture.xml').Count -ne $wireCount){throw 'Old plan capability sent request'}
 'PASS client rejects unsupported plan capability before publication'
 $manifest.DocumentElement.SetAttribute('planProtocol','1');$manifest.Save((Join-Path $session 'manifest.xml'))
 $captureCount=@(Get-ChildItem -LiteralPath $session -Filter '*.capture.xml').Count
 $rejectPeople=$false;try{& $client -SessionToken $token -ProjectKey $key -Operation rename-person -PersonCommandFile $peoplePlan}catch{$rejectPeople=$true}
 if(!$rejectPeople -or @(Get-ChildItem -LiteralPath $session -Filter '*.capture.xml').Count -ne $captureCount){throw 'Personenauftrag ohne Hash wurde veroeffentlicht.'};'PASS client rejects missing person plan hash before publication'
 $manifest.DocumentElement.RemoveAttribute('peopleProtocol');$manifest.Save((Join-Path $session 'manifest.xml'))
 $rejectPeople=$false;try{& $client -SessionToken $token -ProjectKey $key -Operation prepare-person-plan -PersonCommandFile $peopleSpec}catch{$rejectPeople=$_.Exception.Message -match 'nichts versandt'}
 if(!$rejectPeople -or @(Get-ChildItem -LiteralPath $session -Filter '*.capture.xml').Count -ne $captureCount){throw 'Personenauftrag an alten Kern wurde veroeffentlicht.'};'PASS client rejects unsupported people capability before publication'
 $manifest.DocumentElement.SetAttribute('peopleProtocol','1');$manifest.Save((Join-Path $session 'manifest.xml'))
 Push-Location -LiteralPath $session
 try{
  $relativeReply=[xml](& $client -SessionToken $token -ProjectKey $key -Operation import-record -RecordFile '.\record.xml')
  $relativeCapture=[xml](Get-Content -LiteralPath (Join-Path $session ($relativeReply.result.requestId+'.capture.xml')) -Raw -Encoding UTF8)
  if($relativeCapture.command.record.field.InnerText -cne 'Synthetic & test'){throw 'Relative record path falsch.'}
  'PASS client resolves relative import path from PowerShell location'
  $relativeReply=[xml](& $client -SessionToken $token -ProjectKey $key -Operation create-category-paths -CategoryCommandFile '.\paths.xml')
  $relativeCapture=[xml](Get-Content -LiteralPath (Join-Path $session ($relativeReply.result.requestId+'.capture.xml')) -Raw -Encoding UTF8)
  if(!$relativeCapture.command.path){throw 'Relative category path falsch.'}
  'PASS client resolves relative category path from PowerShell location'
 }finally{Pop-Location}
 $rejected=$false;try{& $client -SessionToken $token -ProjectKey 'wrong-key' -Operation status}catch{$rejected=$true}
 if(!$rejected){throw 'Falscher Projekt-Key nicht abgewiesen.'}
 'PASS client rejects wrong project key'
 $failure=$null
 try{& $client -SessionToken $token -ProjectKey $key -Operation get-field -Id test -Field test-error}catch{$failure=$_}
 if(!$failure -or $failure.Exception.Message -notmatch 'Aenderungszustand separat pruefen' -or $failure.Exception.Message -match 'abgewiesen' -or !$failure.Exception.Data['requestId']){throw 'Fehlerantwort verschleiert moegliche Teilaenderung.'}
 'PASS failure preserves request identity and warns of partial mutation'
 $declined=$null;try{& $client -SessionToken $token -ProjectKey $key -Operation get-field -Id test -Field test-declined}catch{$declined=$_}
 if(!$declined -or $declined.Exception.Data['outcome'] -cne 'rejected-before-mutation' -or $declined.Exception.Message -notmatch 'nichts ge.ndert' -or !$declined.Exception.Data['requestId']){throw 'Ein Nein im Fenster muss als nicht ausgefuehrt gemeldet werden.'}
 $late=$null;try{& $client -SessionToken $token -ProjectKey $key -Operation get-field -Id test -Field test-declined-late}catch{$late=$_}
 if(!$late -or $late.Exception.Data['outcome'] -cne 'failed-or-unknown'){throw 'Ein Nein nach einer Aenderung darf nie als nicht ausgefuehrt gelten.'}
 'PASS client reports a no in the window as not executed'
 $rejected=$false
 try{& $client -SessionToken $token -ProjectKey $key -Operation get-field -Id test -Field test-invalid-response}catch{$rejected=$_.Exception.Message -match 'Antwortidentitaet'}
 if(!$rejected){throw 'Falsches Antwort-Wurzelelement akzeptiert.'}
 'PASS client rejects wrong response root'
 $duplicate=$null;try{& $client -SessionToken $token -ProjectKey $key -Operation get-field -Id test -Field test-duplicate -TimeoutSeconds 2}catch{$duplicate=$_}
 if(!$duplicate -or $duplicate.Exception.Data['outcome'] -cne 'not-executed-duplicate' -or $duplicate.Exception.Message -match 'Zeitlimit'){throw 'Duplikat meldet faelschlich unbekannte Ausfuehrung'}
 'PASS duplicate receipt gives unambiguous nonexecution without stale success'
 $dtd=Join-Path $session 'dtd-record.xml';[IO.File]::WriteAllText($dtd,'<!DOCTYPE record [<!ENTITY unsafe "test">]><record>&unsafe;</record>')
 $rejected=$false;try{& $client -SessionToken $token -ProjectKey $key -Operation import-record -RecordFile $dtd}catch{$rejected=$true}
 if(!$rejected){throw 'DTD im Import akzeptiert.'}
 'PASS client rejects DTD import before sending'
 $malformed=Join-Path $session (([guid]::NewGuid().ToString('N'))+'.request.xml')
 [IO.File]::WriteAllText($malformed,'<command')
 try{
  $cleanReply=[xml](& $client -SessionToken $token -ProjectKey $key -Operation status)
  Start-Sleep -Milliseconds 150
  if($cleanReply.result.ok -cne 'true' -or !(Test-Path -LiteralPath $malformed) -or (Test-Path -LiteralPath ($malformed+'.claimed'))){throw 'Malformed simulator input reused stale command state'}
  'PASS simulator ignores malformed input without reusing previous request identity'
 }finally{if(Test-Path -LiteralPath $malformed){[IO.File]::Delete($malformed)}}
 # Claude CR-01/02: reject before writing any request, not after simulator processing.
 function ExpectRejectedChange([string]$path,[string]$label){
  $count=@(Get-ChildItem -LiteralPath $session -Filter '*.capture.xml').Count
  $rejected=$false;try{& $client -SessionToken $token -ProjectKey $key -Operation apply-batch -ChangesFile $path}catch{$rejected=$true}
  if(!$rejected -or @(Get-ChildItem -LiteralPath $session -Filter '*.capture.xml').Count -ne $count -or @(Get-ChildItem -LiteralPath $session -Filter '*.request.xml').Count){throw ('Invalid change was sent: '+$label)}
  'PASS '+$label
 }
 $encoded=Join-Path $session 'encoded.json'
 $umlaut='Rechtspr'+[char]0xFC+'fung'
 $valid='[{"id":"test","field":"Subtitle","expected":"","value":"'+$umlaut+'"}]'
 [IO.File]::WriteAllBytes($encoded,[Text.Encoding]::GetEncoding(1252).GetBytes($valid))
 ExpectRejectedChange $encoded 'client rejects ANSI changes without replacement'
 [IO.File]::WriteAllText($encoded,$valid,[Text.Encoding]::Unicode)
 ExpectRejectedChange $encoded 'client rejects UTF16 changes explicitly'
 foreach($withBom in @($false,$true)){
  [IO.File]::WriteAllText($encoded,$valid,[Text.UTF8Encoding]::new($withBom,$true))
  $unicodeReply=[xml](& $client -SessionToken $token -ProjectKey $key -Operation apply-batch -ChangesFile $encoded)
  $unicodeCapture=[xml]([IO.File]::ReadAllText((Join-Path $session ($unicodeReply.result.requestId+'.capture.xml'))))
  if($unicodeCapture.command.change.value -cne $umlaut){throw 'UTF8 value corrupted'}
  'PASS client preserves UTF8 text BOM='+$withBom
 }
 foreach($property in 'id','field','expected','value'){
  foreach($literal in 'null','2026','true','["part"]','{"n":2}'){
   $row='{"id":"test","field":"Subtitle","expected":"","value":"New"}'
   $row=[regex]::Replace($row,'"'+$property+'":"[^"]*"','"'+$property+'":'+$literal)
   [IO.File]::WriteAllText($encoded,'['+$row+']',[Text.UTF8Encoding]::new($false))
   ExpectRejectedChange $encoded ('client rejects nonstring '+$property+' '+$literal)
  }
 }
 foreach($bad in @([string][char]0xFFFD,[string][char]1,'   ')){
  $badJson=@(@{id='test';field='Subtitle';expected='';value=$bad})|ConvertTo-Json
  [IO.File]::WriteAllText($encoded,$badJson,[Text.UTF8Encoding]::new($false))
  ExpectRejectedChange $encoded ('client rejects damaged/control/whitespace value U+'+([int][char]$bad[0]).ToString('X4'))
 }
 $lineValue=" A`r`nB`tC "
 $exactJson=@(@{id='test';field='Subtitle';expected='';value=$lineValue})|ConvertTo-Json
 [IO.File]::WriteAllText($encoded,$exactJson,[Text.UTF8Encoding]::new($false))
 $lineReply=[xml](& $client -SessionToken $token -ProjectKey $key -Operation apply-batch -ChangesFile $encoded)
 $lineCapture=New-Object Xml.XmlDocument;$lineCapture.PreserveWhitespace=$true
 $lineCapture.Load((Join-Path $session ($lineReply.result.requestId+'.capture.xml')))
 if($lineCapture.DocumentElement.SelectSingleNode('change/value').InnerText -cne $lineValue){throw 'Line endings or boundary spaces changed'}
 'PASS client preserves CRLF tabs and boundary spaces'
 foreach($damagedOld in @([string][char]0xFFFD,[string][char]1,'   ')){
  $row=@(@{id='test';field='CustomField2';expected=$damagedOld;value='Repaired'})|ConvertTo-Json
  [IO.File]::WriteAllText($encoded,$row,[Text.UTF8Encoding]::new($false))
  $repairReply=[xml](& $client -SessionToken $token -ProjectKey $key -Operation apply-batch -ChangesFile $encoded)
  $repairCapture=[xml]([IO.File]::ReadAllText((Join-Path $session ($repairReply.result.requestId+'.capture.xml'))))
  if($repairCapture.command.change.expected.encoding -cne 'base64-utf16le' -or $repairCapture.command.change.expected.InnerText -cne [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($damagedOld))){throw 'Beschadigter Altwert nicht verlustfrei kodiert'}
  'PASS damaged expected value encoded exactly U+'+([int][char]$damagedOld[0]).ToString('X4')
 }
 $row=@(@{id='test';field='CustomField2';expectedBase64Utf16='AQD9/w==';value='Repaired'})|ConvertTo-Json
 [IO.File]::WriteAllText($encoded,$row,[Text.UTF8Encoding]::new($false))
 $explicitRepair=[xml](& $client -SessionToken $token -ProjectKey $key -Operation apply-batch -ChangesFile $encoded)
 $explicitCapture=[xml]([IO.File]::ReadAllText((Join-Path $session ($explicitRepair.result.requestId+'.capture.xml'))))
 if($explicitCapture.command.change.expected.InnerText -cne 'AQD9/w=='){throw 'Expliziter Altwert geaendert'}
 'PASS explicit base64 old-value transport accepted without new-value bypass'
 foreach($badEncoding in 'AQ==','not base64','AQ A='){
  $row=@(@{id='test';field='CustomField2';expectedBase64Utf16=$badEncoding;value='Repaired'})|ConvertTo-Json
  [IO.File]::WriteAllText($encoded,$row,[Text.UTF8Encoding]::new($false));ExpectRejectedChange $encoded ('client rejects malformed or noncanonical encoded old value '+$badEncoding)
 }
 $sourceToken=[guid]::NewGuid().ToString('N');$sourceFolder=Join-Path $settings.bridgeRoot $sourceToken;[void][IO.Directory]::CreateDirectory($sourceFolder)
 $sourceId=[guid]::NewGuid().ToString('N');$journalPath=Join-Path $sourceFolder ($sourceId+'.journal.xml')
 $journal=[xml]'<journal state="applied"><change id="test" field="Title" verified="true"><after>New</after><actual>New</actual></change></journal>'
 foreach($pair in @(@('projectKey',$key),@('projectName',$settings.projectName),@('projectPath',$settings.projectPath),@('requestId',$sourceId))){$journal.DocumentElement.SetAttribute($pair[0],[string]$pair[1])}
 $journal.Save($journalPath)
 $restore=Join-Path $RuntimeDirectory 'Restore-CitaviBridge.ps1'
 $rejected=$false;try{& $restore -SessionToken $token -ProjectKey $key -OriginalSessionToken $sourceToken -OriginalRequestId $sourceId}catch{$rejected=$_.Exception.Message -match 'Journalwert'}
 if(!$rejected){throw 'Restore akzeptiert fehlenden before-Wert.'}
 'PASS restore rejects missing original field value'
 $before=$journal.CreateElement('before');$before.InnerText='Old';[void]$journal.journal.change.AppendChild($before);$journal.Save($journalPath)
 $restored=[xml](& $restore -SessionToken $token -ProjectKey $key -OriginalSessionToken $sourceToken -OriginalRequestId $sourceId)
 $capture=[xml](Get-Content -LiteralPath (Join-Path $session ($restored.result.requestId+'.capture.xml')) -Raw -Encoding UTF8)
 if($capture.command.change.expected -cne 'New' -or $capture.command.change.value -cne 'Old'){throw 'Restore-Gegenauftrag falsch.'}
 'PASS restore serializes verified compensation'
 $before.InnerText='';[IO.File]::WriteAllText($journalPath,$journal.OuterXml,[Text.UTF8Encoding]::new($false))
 $emptyRestored=[xml](& $restore -SessionToken $token -ProjectKey $key -OriginalSessionToken $sourceToken -OriginalRequestId $sourceId)
 $emptyCapture=[xml]([IO.File]::ReadAllText((Join-Path $session ($emptyRestored.result.requestId+'.capture.xml'))))
 if($emptyCapture.command.change.value -cne ''){throw 'Truly empty original field was not restored'}
 'PASS restore preserves genuinely empty original field'
 $before.InnerText="`r`n  ";$journal.Save($journalPath)
 $rejected=$false;try{& $restore -SessionToken $token -ProjectKey $key -OriginalSessionToken $sourceToken -OriginalRequestId $sourceId}catch{$rejected=$_.Exception.Message -match 'Whitespace-Journalwert'}
 if(!$rejected){throw 'Ambiguous old indented journal accepted'}
 'PASS restore rejects ambiguous indented legacy empty value'
 $before.SetAttribute('encoding','base64-utf16le');$before.InnerText='TQBpAHQAIABVAG0AbABhAHUAdAA=';[IO.File]::WriteAllText($journalPath,$journal.OuterXml,[Text.UTF8Encoding]::new($false))
 $decodedRestore=[xml](& $restore -SessionToken $token -ProjectKey $key -OriginalSessionToken $sourceToken -OriginalRequestId $sourceId)
 $decodedCapture=[xml]([IO.File]::ReadAllText((Join-Path $session ($decodedRestore.result.requestId+'.capture.xml'))))
 if($decodedCapture.command.change.value -cne 'Mit Umlaut'){throw 'Gueltiger kodierter Journalwert falsch wiederhergestellt'}
 'PASS restore decodes valid original value before strict new-value validation'
 $before.InnerText='AQD9/w==';[IO.File]::WriteAllText($journalPath,$journal.OuterXml,[Text.UTF8Encoding]::new($false))
 $rejected=$false;try{& $restore -SessionToken $token -ProjectKey $key -OriginalSessionToken $sourceToken -OriginalRequestId $sourceId}catch{$rejected=$_.Exception.Message -match 'darf nicht neu geschrieben'}
 if(!$rejected){throw 'Restore schrieb beschaedigten kodierten Originalwert neu'}
 'PASS restore refuses to reintroduce damaged original as new value'
 $before.RemoveAttribute('encoding');$before.InnerText='Valid original'
 foreach($name in 'after','actual'){$node=$journal.SelectSingleNode('/journal/change/'+$name);$node.SetAttribute('encoding','base64-utf16le');$node.InnerText='AQD9/w=='}
 [IO.File]::WriteAllText($journalPath,$journal.OuterXml,[Text.UTF8Encoding]::new($false))
 $legacyRepair=[xml](& $restore -SessionToken $token -ProjectKey $key -OriginalSessionToken $sourceToken -OriginalRequestId $sourceId)
 $legacyCapture=[xml]([IO.File]::ReadAllText((Join-Path $session ($legacyRepair.result.requestId+'.capture.xml'))))
 if($legacyCapture.command.change.expected.encoding -cne 'base64-utf16le' -or $legacyCapture.command.change.expected.InnerText -cne 'AQD9/w==' -or $legacyCapture.command.change.value -cne 'Valid original'){throw 'Restore konnte gueltiges Original nicht gegen beschaedigten Istwert transportieren'}
 'PASS restore repairs damaged current value while restoring a valid original'
 # A-P2-3: CitationKey journal rejected in Restore with hint to undo and no restore-*.json written
 $ckId=[guid]::NewGuid().ToString('N');$ckJournalPath=Join-Path $sourceFolder ($ckId+'.journal.xml')
 $ckJournal=[xml]'<journal state="applied"><change id="test" field="CitationKey" verified="true"><before>OldKey</before><after>NewKey</after><actual>NewKey</actual></change></journal>'
 foreach($pair in @(@('projectKey',$key),@('projectName',$settings.projectName),@('projectPath',$settings.projectPath),@('requestId',$ckId))){$ckJournal.DocumentElement.SetAttribute($pair[0],[string]$pair[1])}
 $ckJournal.Save($ckJournalPath)
 $restoreCountBefore=@(Get-ChildItem -LiteralPath $session -Filter 'restore-*.json').Count
 $ckMsg=$null;try{& $restore -SessionToken $token -ProjectKey $key -OriginalSessionToken $sourceToken -OriginalRequestId $ckId}catch{$ckMsg=$_.Exception.Message}
 if(!$ckMsg -or $ckMsg -notmatch 'undo' -or @(Get-ChildItem -LiteralPath $session -Filter 'restore-*.json').Count -ne $restoreCountBefore){throw 'A-P2-3 CitationKey journal was not rejected cleanly before writing restore file'}
 'PASS A-P2-3 restore rejects CitationKey journal with undo guidance and no file written'
 # B-P3-1: Closed manifest produces clear German error without publishing request; A-P2-2: save removed from TargetOperation
 $saveTargetRejected=$false;try{& $client -SessionToken $token -ProjectKey $key -Operation prepare-write-plan -TargetOperation save}catch{$saveTargetRejected=$true}
 if(!$saveTargetRejected){throw 'A-P2-2 TargetOperation save was not rejected'}
 'PASS A-P2-2 TargetOperation save rejected'
 $closedCount=@(Get-ChildItem -LiteralPath $session -Filter '*.capture.xml').Count
 $manifest.DocumentElement.SetAttribute('state','closed');$manifest.Save((Join-Path $session 'manifest.xml'))
 $closedMsg=$null;try{& $client -SessionToken $token -ProjectKey $key -Operation status}catch{$closedMsg=$_.Exception.Message}
 $manifest.DocumentElement.SetAttribute('state','open');$manifest.Save((Join-Path $session 'manifest.xml'))
 if(!$closedMsg -or $closedMsg -notmatch 'geschlossen' -or @(Get-ChildItem -LiteralPath $session -Filter '*.capture.xml').Count -ne $closedCount){throw 'B-P3-1 closed manifest did not produce clear German closed-session error'}
 'PASS B-P3-1 closed session produces clear German error before publication'
 $duplicateCase=0
 foreach($duplicate in @(
  '{"id":"test","field":"Title","expected":"Old","value":"A","value":"B"}',
  '{"id":"test","field":"Title","expected":"Old","expected":"Other","value":"B"}',
  '{"id":"test","field":"Title","expected":"Old","value":"A","Value":"B"}',
  '{"id":"test","field":"Title","expected":"Old","value":"A","va\u006cue":"B"}',
  '{"id":"test","field":"Title","expected":"Old","value":"A","extra":{"x":1,"x":2}}'
 )){
  [IO.File]::WriteAllText($encoded,'['+$duplicate+']',[Text.UTF8Encoding]::new($false))
  $duplicateCase++;ExpectRejectedChange $encoded ('V91-04 ambiguous JSON rejected before send case '+$duplicateCase)
 }
 $cr=[xml](& $client -SessionToken $token -ProjectKey $key -Operation get-field -Id test -Field test-line-endings)
 if($cr.result.InnerText -cne "Zeile 1`r`nZeile 2`rZeile 3"){throw 'Client output lost CR/CRLF on reparsing'}
 'PASS V91-05 reparsed client output preserves CRLF and standalone CR'
 Stop-Job -Job $job
 $timeout=$null;try{& $client -SessionToken $token -ProjectKey $key -Operation status -TimeoutSeconds 1}catch{$timeout=$_}
 if(!$timeout -or $timeout.Exception.Message -notmatch 'vor Uebernahme abgebrochen=True' -or @(Get-ChildItem -LiteralPath $session -Filter '*.request.xml.cancelled').Count -ne 1){throw 'Unbeanspruchter Auftrag nach Timeout nicht eindeutig abgebrochen.'}
 'PASS unclaimed timeout cancels pending request'
 $probe=[IO.FileStream]::new((Join-Path $session 'client.lock'),[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None);$probe.Dispose()
 'PASS client lock released after timeout' 
}finally{Stop-Job -Job $job;Remove-Job -Job $job}
