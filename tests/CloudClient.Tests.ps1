param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
$TestDirectory=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($TestDirectory)
[void][IO.Directory]::CreateDirectory($TestDirectory)
$initializer=Join-Path $PSScriptRoot '..\scripts\Initialize-CloudBridge.ps1'
$cloudId='h'+('2'*30)
function StartFixture($configuration){
 $settings=Get-Content -LiteralPath $configuration.Settings -Raw -Encoding UTF8|ConvertFrom-Json
 $token=[guid]::NewGuid().ToString('N');$key='synthetic-cloud-session-key';$session=Join-Path $settings.bridgeRoot $token;[void][IO.Directory]::CreateDirectory($session)
 $manifest=[xml]'<bridge/>'
 foreach($pair in @(@('version','6'),@('attemptProtocol','1'),@('state','open'),@('session',$token),@('directory',$session),@('projectKey',$key),@('projectName',$settings.projectName),@('projectType','DesktopCloud'),@('projectPath',$settings.projectPath))){$manifest.DocumentElement.SetAttribute($pair[0],[string]$pair[1])}
 $manifest.Save((Join-Path $session 'manifest.xml'))
 $job=Start-Job -ArgumentList $session -ScriptBlock {
  param($folder);$end=[DateTime]::UtcNow.AddSeconds(600)
  while([DateTime]::UtcNow -lt $end){
   foreach($file in Get-ChildItem -LiteralPath $folder -Filter '*.request.xml'){
    $c=([xml][IO.File]::ReadAllText($file.FullName)).DocumentElement
    [IO.File]::Copy($file.FullName,(Join-Path $folder ($c.GetAttribute('requestId')+'.capture.xml')))
    [IO.File]::Move($file.FullName,$file.FullName+'.claimed')
    $response=[xml]'<result ok="true" type="DesktopCloud"/>'
    foreach($name in 'requestId','attemptId','session','projectKey','projectPath'){$response.DocumentElement.SetAttribute($name,$c.GetAttribute($name))}
    $temp=Join-Path $folder ($c.GetAttribute('requestId')+'.response.xml.tmp');$response.Save($temp);[IO.File]::Move($temp,$temp.Replace('.tmp',''))
   }
   Start-Sleep -Milliseconds 50
  }
 }
 [pscustomobject]@{Settings=$settings;Session=$session;Token=$token;Key=$key;Manifest=$manifest;Job=$job;Client=$configuration.Client;Restore=Join-Path (Split-Path $configuration.Client -Parent) 'Restore-CitaviBridge.ps1'}
}
function RejectBeforeSend($fixture,[scriptblock]$action,[string]$label){
 $before=@(Get-ChildItem -LiteralPath $fixture.Session -Filter '*.capture.xml').Count
 $rejected=$false;try{& $action}catch{$rejected=$true}
 if(!$rejected -or @(Get-ChildItem -LiteralPath $fixture.Session -Filter '*.capture.xml').Count -ne $before -or @(Get-ChildItem -LiteralPath $fixture.Session -Filter '*.request.xml').Count){throw ('Expected pre-send rejection: '+$label)}
 'PASS '+$label
}
$readConfig=& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic cloud original' -RuntimeDirectory (Join-Path $TestDirectory 'r')
$read=StartFixture $readConfig
try{
 $reply=[xml](& $read.Client -SessionToken $read.Token -ProjectKey $read.Key -Operation status)
 $capture=[xml][IO.File]::ReadAllText((Join-Path $read.Session ($reply.result.requestId+'.capture.xml')))
 if($capture.command.projectType -cne 'DesktopCloud' -or $capture.command.projectPath -cne ('cloud:'+$cloudId)){throw 'Cloud identity not sent exactly'}
 'PASS cloud client sends exact cloud ID and type in envelope'
 $snapshot=[xml](& $read.Client -SessionToken $read.Token -ProjectKey $read.Key -Operation snapshot)
 'PASS cloud readonly client permits snapshot request'
 RejectBeforeSend $read {& $read.Client -SessionToken $read.Token -ProjectKey $read.Key -Operation save} 'cloud readonly client blocks save before send'
 RejectBeforeSend $read {& $read.Client -SessionToken $read.Token -ProjectKey $read.Key -Operation apply-batch} 'cloud readonly client blocks fields before reading payload'
 RejectBeforeSend $read {& $read.Client -SessionToken $read.Token -ProjectKey $read.Key -Operation import-record} 'cloud readonly client blocks PDF import before reading payload'
 RejectBeforeSend $read {& $read.Restore -SessionToken $read.Token -ProjectKey $read.Key -OriginalSessionToken ([guid]::NewGuid().ToString('N')) -OriginalRequestId ([guid]::NewGuid().ToString('N'))} 'cloud readonly restore blocks before reading journal'
 RejectBeforeSend $read {& $read.Client -SessionToken $read.Token -ProjectKey $read.Key -Operation status -AllowLegacyNonPlanTestProtocol} 'P2-5 cloud readonly client forbids AllowLegacyNonPlanTestProtocol'
 RejectBeforeSend $read {& $read.Restore -SessionToken $read.Token -ProjectKey $read.Key -OriginalSessionToken ([guid]::NewGuid().ToString('N')) -OriginalRequestId ([guid]::NewGuid().ToString('N')) -AllowLegacyNonPlanTestProtocol} 'P2-5 cloud readonly restore forbids AllowLegacyNonPlanTestProtocol'
 $read.Manifest.DocumentElement.SetAttribute('projectType','DesktopSQLite');$read.Manifest.Save((Join-Path $read.Session 'manifest.xml'))
 RejectBeforeSend $read {& $read.Client -SessionToken $read.Token -ProjectKey $read.Key -Operation status} 'cloud client rejects local project manifest'
 $read.Manifest.DocumentElement.SetAttribute('projectType','DesktopCloud');$read.Manifest.DocumentElement.SetAttribute('projectPath',('cloud:'+$cloudId.ToUpperInvariant()));$read.Manifest.Save((Join-Path $read.Session 'manifest.xml'))
 RejectBeforeSend $read {& $read.Client -SessionToken $read.Token -ProjectKey $read.Key -Operation status} 'cloud ID comparison is ordinal and case-sensitive'
 $read.Manifest.DocumentElement.SetAttribute('projectPath',('cloud:h'+('3'*30)));$read.Manifest.Save((Join-Path $read.Session 'manifest.xml'))
 RejectBeforeSend $read {& $read.Client -SessionToken $read.Token -ProjectKey $read.Key -Operation status} 'same cloud name with another ID cannot rebind client'
}finally{Stop-Job $read.Job;Remove-Job $read.Job}
$writeConfig=& $initializer -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-Synthetic' -RuntimeDirectory (Join-Path $TestDirectory 'w') -EnableCloudTestWrites -ConfirmCloudTestProject
$write=StartFixture $writeConfig
try{
 # P2-5: CloudTestWrites fails closed without planProtocol=1 and cloudMode=CloudTestWrites unless -AllowLegacyNonPlanTestProtocol is set
 RejectBeforeSend $write {& $write.Client -SessionToken $write.Token -ProjectKey $write.Key -Operation status} 'P2-5 cloud test client rejects missing planProtocol/cloudMode without legacy switch'
 RejectBeforeSend $write {& $write.Client -SessionToken $write.Token -ProjectKey $write.Key -Operation save} 'P2-5 cloud test client rejects direct save without legacy switch'
 $write.Manifest.DocumentElement.SetAttribute('planProtocol','1');$write.Manifest.Save((Join-Path $write.Session 'manifest.xml'))
 RejectBeforeSend $write {& $write.Client -SessionToken $write.Token -ProjectKey $write.Key -Operation status} 'P2-5 cloud test client rejects missing cloudMode attribute'
 foreach($wrongMode in @('CloudOriginalWrites','CloudReadOnly','LocalTest')){
  $write.Manifest.DocumentElement.SetAttribute('cloudMode',$wrongMode);$write.Manifest.Save((Join-Path $write.Session 'manifest.xml'))
  RejectBeforeSend $write {& $write.Client -SessionToken $write.Token -ProjectKey $write.Key -Operation status} ('P2-5 cloud test client rejects wrong cloudMode='+$wrongMode)
 }
 $write.Manifest.DocumentElement.SetAttribute('cloudMode','CloudTestWrites');$write.Manifest.Save((Join-Path $write.Session 'manifest.xml'))
 $st=[xml](& $write.Client -SessionToken $write.Token -ProjectKey $write.Key -Operation status)
 if($st.result.ok -cne 'true'){throw 'Cloud test status with planProtocol=1 and cloudMode=CloudTestWrites failed'}
 'PASS P2-5 cloud test client accepts status with planProtocol=1 and cloudMode=CloudTestWrites'
 RejectBeforeSend $write {& $write.Client -SessionToken $write.Token -ProjectKey $write.Key -Operation apply-batch} 'P2-5 cloud test client blocks direct apply-batch without legacy switch'
 RejectBeforeSend $write {& $write.Client -SessionToken $write.Token -ProjectKey $write.Key -Operation import-record} 'P2-5 cloud test client blocks direct import-record without legacy switch'
 RejectBeforeSend $write {& $write.Client -SessionToken $write.Token -ProjectKey $write.Key -Operation save} 'P2-5 cloud test client blocks save without PlanSha256'
 $write.Manifest.DocumentElement.RemoveAttribute('planProtocol');$write.Manifest.DocumentElement.RemoveAttribute('cloudMode');$write.Manifest.Save((Join-Path $write.Session 'manifest.xml'))
 # P2-5: Restore-CitaviBridge blocks CloudTestWrites by default even when planProtocol is missing from manifest
 $restoreBefore=@(Get-ChildItem -LiteralPath $write.Session -Filter 'restore-*.json').Count
 $planMsg=$null;try{& $write.Restore -SessionToken $write.Token -ProjectKey $write.Key -OriginalSessionToken ([guid]::NewGuid().ToString('N')) -OriginalRequestId ([guid]::NewGuid().ToString('N'))}catch{$planMsg=$_.Exception.Message}
 if(!$planMsg -or $planMsg -notmatch 'Bruecke\.ps1 plan -TargetOperation undo' -or @(Get-ChildItem -LiteralPath $write.Session -Filter 'restore-*.json').Count -ne $restoreBefore){throw 'P2-5 cloud test restore was not blocked by default when planProtocol absent'}
 'PASS P2-5 cloud test restore blocked by default even without manifest planProtocol'
 # Explicit -AllowLegacyNonPlanTestProtocol allows legacy simulator calls in CloudTestWrites, but STILL rejects non-CloudTestWrites cloudMode attributes
 foreach($badLegacyMode in @('CloudOriginalWrites','CloudReadOnly','LocalTest','')){
  $write.Manifest.DocumentElement.SetAttribute('cloudMode',$badLegacyMode);$write.Manifest.Save((Join-Path $write.Session 'manifest.xml'))
  RejectBeforeSend $write {& $write.Client -SessionToken $write.Token -ProjectKey $write.Key -Operation status -AllowLegacyNonPlanTestProtocol} ('P2-5 legacy switch rejects status when manifest cloudMode='+$badLegacyMode)
  RejectBeforeSend $write {& $write.Client -SessionToken $write.Token -ProjectKey $write.Key -Operation save -AllowLegacyNonPlanTestProtocol} ('P2-5 legacy switch rejects save when manifest cloudMode='+$badLegacyMode)
 }
 $write.Manifest.DocumentElement.SetAttribute('cloudMode','CloudTestWrites');$write.Manifest.Save((Join-Path $write.Session 'manifest.xml'))
 $legacyStatus=[xml](& $write.Client -SessionToken $write.Token -ProjectKey $write.Key -Operation status -AllowLegacyNonPlanTestProtocol)
 if($legacyStatus.result.ok -cne 'true'){throw 'Cloud test legacy status with cloudMode=CloudTestWrites failed'}
 'PASS P2-5 legacy switch accepts manifest with matching cloudMode=CloudTestWrites'
 $write.Manifest.DocumentElement.RemoveAttribute('cloudMode');$write.Manifest.Save((Join-Path $write.Session 'manifest.xml'))
 $saved=[xml](& $write.Client -SessionToken $write.Token -ProjectKey $write.Key -Operation save -AllowLegacyNonPlanTestProtocol)
 $capture=[xml][IO.File]::ReadAllText((Join-Path $write.Session ($saved.result.requestId+'.capture.xml')))
 if($capture.command.operation -cne 'save' -or $capture.command.projectType -cne 'DesktopCloud'){throw 'Cloud test-only save envelope incorrect'}
 'PASS explicitly confirmed cloud test client with -AllowLegacyNonPlanTestProtocol can dispatch legacy write operation to simulator'
 RejectBeforeSend $write {& $write.Client -SessionToken $write.Token -ProjectKey $write.Key -Operation import-record -AllowLegacyNonPlanTestProtocol} 'cloud test client rejects missing import payload before send'
 $recordFile=Join-Path $TestDirectory 'record.xml'
 [IO.File]::WriteAllText($recordFile,'<record type="Book" metadataOnly="true"><field name="Title">Synthetic cloud input</field></record>',[Text.UTF8Encoding]::new($false))
 $import=[xml](& $write.Client -SessionToken $write.Token -ProjectKey $write.Key -Operation import-record -RecordFile $recordFile -AllowLegacyNonPlanTestProtocol)
 $capture=[xml][IO.File]::ReadAllText((Join-Path $write.Session ($import.result.requestId+'.capture.xml')))
 if($capture.command.operation -cne 'import-record' -or $capture.command.record.type -cne 'Book' -or $capture.command.record.field.InnerText -cne 'Synthetic cloud input'){throw 'Cloud test import payload not preserved'}
 'PASS explicitly confirmed cloud test client with -AllowLegacyNonPlanTestProtocol dispatches one exact import to simulator'
 # A-P2-3: Cloud plan mode blocks Restore-CitaviBridge before writing any restore-*.json file
 $write.Manifest.DocumentElement.SetAttribute('planProtocol','1');$write.Manifest.DocumentElement.SetAttribute('cloudMode','CloudTestWrites');$write.Manifest.Save((Join-Path $write.Session 'manifest.xml'))
 $restoreBefore=@(Get-ChildItem -LiteralPath $write.Session -Filter 'restore-*.json').Count
 $planMsg=$null;try{& $write.Restore -SessionToken $write.Token -ProjectKey $write.Key -OriginalSessionToken ([guid]::NewGuid().ToString('N')) -OriginalRequestId ([guid]::NewGuid().ToString('N'))}catch{$planMsg=$_.Exception.Message}
 if(!$planMsg -or $planMsg -notmatch 'Bruecke\.ps1 plan -TargetOperation undo' -or @(Get-ChildItem -LiteralPath $write.Session -Filter 'restore-*.json').Count -ne $restoreBefore){throw 'Cloud plan mode restore was not blocked cleanly before writing files'}
 'PASS A-P2-3 cloud plan mode restore rejected before writing any file with undo plan guidance'
}finally{Stop-Job $write.Job;Remove-Job $write.Job}
