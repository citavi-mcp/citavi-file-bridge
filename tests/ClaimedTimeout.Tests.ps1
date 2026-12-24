param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
if($PSVersionTable.PSEdition -eq 'Core'){throw 'Use Windows PowerShell 5.1 for this simulator.'}
$TestDirectory=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($TestDirectory)
if(Test-Path -LiteralPath $TestDirectory){throw 'TestDirectory must be new.'}
[void][IO.Directory]::CreateDirectory($TestDirectory)
$script:n=0
function Check([bool]$condition,[string]$label){if(!$condition){throw $label};$script:n++;'PASS claimed timeout simulator '+$label}
$runtime=Join-Path $TestDirectory 'r'
$config=& (Join-Path $PSScriptRoot '..\scripts\Initialize-CloudBridge.ps1') -CloudProjectId ('h'+('8'*30)) -ProjectName 'CitaviBridgeTest-ClaimedTimeout' -RuntimeDirectory $runtime -EnableCloudTestWrites -ConfirmCloudTestProject
$settings=ConvertFrom-Json ([IO.File]::ReadAllText($config.Settings))
$token=[guid]::NewGuid().ToString('N');$key='synthetic-claimed-timeout-key'
$session=Join-Path $settings.bridgeRoot $token;[void][IO.Directory]::CreateDirectory($session)
$manifest=[xml]'<bridge/>'
foreach($pair in @(@('version','6'),@('attemptProtocol','1'),@('state','open'),@('session',$token),@('directory',$session),@('projectKey',$key),@('projectName',$settings.projectName),@('projectType','DesktopCloud'),@('projectPath',$settings.projectPath))){$manifest.DocumentElement.SetAttribute($pair[0],[string]$pair[1])}
$manifest.Save((Join-Path $session 'manifest.xml'))
$record=Join-Path $TestDirectory 'record.xml'
[IO.File]::WriteAllText($record,'<record type="Book" metadataOnly="true"><field name="Title">Synthetic claimed import</field></record>',[Text.UTF8Encoding]::new($false))
$ready=Join-Path $session 'responder.ready';$release=Join-Path $session 'responder.release';$receipt=Join-Path $session 'claim.json'
# Filesystem responder only: no SDK, HTTP calls, Citavi process or project.
# Release is written only AFTER the real client has timed out and evidence was inspected.
$job=Start-Job -ArgumentList $session,$ready,$release,$receipt -ScriptBlock {
 param($folder,$readyPath,$releasePath,$claimReceipt)
 $ErrorActionPreference='Stop'
 [IO.File]::WriteAllText($readyPath,'ready')
 $end=[DateTime]::UtcNow.AddSeconds(30);$claimed=$null;$command=$null
 while([DateTime]::UtcNow -lt $end -and !$claimed){
  $pending=@(Get-ChildItem -LiteralPath $folder -Filter '*.request.xml')
  if($pending.Count -gt 1){throw 'Simulator saw more than one publication.'}
  if($pending.Count -eq 1){
   $bytes=[IO.File]::ReadAllBytes($pending[0].FullName)
   $doc=[xml]([Text.UTF8Encoding]::new($false,$true).GetString($bytes));$command=$doc.DocumentElement
   if($command.GetAttribute('operation') -cne 'import-record'){throw 'Unexpected simulator operation.'}
   $claimed=Join-Path $folder ($command.GetAttribute('requestId')+'.claimed.xml')
   [IO.File]::Move($pending[0].FullName,$claimed)
   $sha=[Security.Cryptography.SHA256]::Create()
   try{$requestHash=[BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}
   [IO.File]::WriteAllText($claimReceipt,(ConvertTo-Json @{requestId=$command.GetAttribute('requestId');attemptId=$command.GetAttribute('attemptId');sha256=$requestHash;claimUtc=[DateTime]::UtcNow.ToString('o')}),[Text.UTF8Encoding]::new($false))
  }else{Start-Sleep -Milliseconds 10}
 }
 if(!$claimed){throw 'Simulator received no request.'}
 while(!(Test-Path -LiteralPath $releasePath)){
  if([DateTime]::UtcNow -ge $end){throw 'Simulator release was not received.'}
  Start-Sleep -Milliseconds 20
 }
 [xml]$journal='<import state="applied" sdkUploadAttempted="true"/>'
 foreach($name in 'requestId','projectKey','projectPath'){$journal.DocumentElement.SetAttribute($name,$command.GetAttribute($name))}
 $journalPath=Join-Path $folder ($command.GetAttribute('requestId')+'.import.xml');$journal.Save($journalPath+'.tmp');[IO.File]::Move($journalPath+'.tmp',$journalPath)
 [xml]$response='<result ok="true" outcome="sdk-import-completed" remoteVerified="false"/>'
 foreach($name in 'requestId','attemptId','session','projectKey','projectPath'){$response.DocumentElement.SetAttribute($name,$command.GetAttribute($name))}
 $response.DocumentElement.SetAttribute('journal',$journalPath)
 $responsePath=Join-Path $folder ($command.GetAttribute('requestId')+'.response.xml');$response.Save($responsePath+'.tmp');[IO.File]::Move($responsePath+'.tmp',$responsePath)
 # This is a deliberately delayed SIMULATED result, not a live SDK success.
 'synthetic-responder-completed'
}
try{
 $deadline=[DateTime]::UtcNow.AddSeconds(15)
 while(!(Test-Path -LiteralPath $ready)){
  if([DateTime]::UtcNow -ge $deadline -or $job.State -in @('Failed','Completed','Stopped')){throw 'Simulator did not become ready.'}
  Start-Sleep -Milliseconds 30
 }
 $failure=$null;$watch=[Diagnostics.Stopwatch]::StartNew()
 try{$null=& $config.Client -SessionToken $token -ProjectKey $key -Operation import-record -RecordFile $record -TimeoutSeconds 1 -DecisionSeconds 10 -AllowLegacyNonPlanTestProtocol}catch{$failure=$_}
 $watch.Stop()
 Check ($null -ne $failure -and $failure.Exception.Message -match 'Zeitlimit' -and $failure.Exception.Message -match 'Nicht wiederholen' -and $failure.Exception.Message -match 'vor Uebernahme abgebrochen=False') 'claimed client timeout reports unknown execution and explicitly forbids retry'
 Check ((Test-Path -LiteralPath $receipt) -and $watch.Elapsed.TotalSeconds -ge 11) 'client deadline including the thinking time elapsed and durable claim evidence exists'
 $claim=ConvertFrom-Json ([IO.File]::ReadAllText($receipt))
 Check ($claim.requestId -cmatch '^[a-f0-9]{32}$' -and $claim.attemptId -cmatch '^[a-f0-9]{32}$') 'claim receipt retains valid request and attempt identities'
 $claimed=Join-Path $session ($claim.requestId+'.claimed.xml');$response=Join-Path $session ($claim.requestId+'.response.xml');$journal=Join-Path $session ($claim.requestId+'.import.xml')
 Check ((Test-Path -LiteralPath $claimed) -and !(Test-Path -LiteralPath $response) -and !(Test-Path -LiteralPath $journal)) 'claimed request remains durable while late response and journal are absent'
 Check ((Get-FileHash -LiteralPath $claimed -Algorithm SHA256).Hash.ToLowerInvariant() -ceq $claim.sha256) 'claim preserves the originally published command bytes'
 Check (@(Get-ChildItem -LiteralPath $session -Filter '*.request.xml.cancelled').Count -eq 0 -and @(Get-ChildItem -LiteralPath $session -Filter '*.request.xml').Count -eq 0) 'client neither cancels a claimed request nor publishes a replacement'
 [xml]$command=[IO.File]::ReadAllText($claimed)
 Check ([DateTime]::Parse($claim.claimUtc).ToUniversalTime() -lt [DateTime]::Parse($command.command.GetAttribute('expiresUtc')).ToUniversalTime()) 'responder claimed the request before its explicit one-second expiry'
 Check ($command.command.GetAttribute('operation') -ceq 'import-record' -and $command.command.GetAttribute('requestId') -ceq $claim.requestId -and $command.command.GetAttribute('attemptId') -ceq $claim.attemptId -and $command.command.record.field.InnerText -ceq 'Synthetic claimed import') 'one exact import payload and its identities survive timeout'
 $inspector=Join-Path $runtime 'Pruefe-Auftrag.ps1'
 $pending=& $inspector -SessionToken $token -RequestId $claim.requestId
 Check ($pending.control.state -ceq 'pending-or-unknown' -and $pending.control.claimed -and !$pending.control.responsePresent -and !$pending.control.retryAllowed -and !$pending.control.remoteVerified) 'evidence inspection reports claimed work as pending or unknown without retry permission'
 [IO.File]::WriteAllText($release,'client-timeout-observed')
 $completed=Wait-Job $job -Timeout 10
 if(!$completed -or $job.State -cne 'Completed'){$details=@(Receive-Job $job -ErrorAction SilentlyContinue);throw ('Simulator failed after release: '+($details -join '; '))}
 $jobOutput=@(Receive-Job $job)
 Check ($jobOutput.Count -eq 1 -and $jobOutput[0] -ceq 'synthetic-responder-completed') 'the same simulated operation completes once after client timeout'
 Check ((Test-Path -LiteralPath $claimed) -and (Test-Path -LiteralPath $response) -and (Test-Path -LiteralPath $journal)) 'late response and import journal coexist with the original claimed request'
 [xml]$late=[IO.File]::ReadAllText($response);[xml]$lateJournal=[IO.File]::ReadAllText($journal)
 Check ($late.result.GetAttribute('requestId') -ceq $claim.requestId -and $late.result.GetAttribute('attemptId') -ceq $claim.attemptId -and $lateJournal.DocumentElement.GetAttribute('requestId') -ceq $claim.requestId) 'late response and journal belong to the originally timed-out request and attempt'
 $before=@(Get-ChildItem -LiteralPath $session -File | Sort-Object Name | ForEach-Object {$_.Name+'|'+(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash})
 $resolved=& $inspector -SessionToken $token -RequestId $claim.requestId
 Check ($resolved.control.state -ceq 'response-received' -and $resolved.control.responsePresent -and $resolved.control.claimed -and !$resolved.control.retryAllowed -and !$resolved.control.remoteVerified) 'late evidence resolves the original request without sending another import or claiming server verification'
 Check ($resolved.data.responseOk -ceq 'true' -and $resolved.data.outcome -ceq 'sdk-import-completed' -and $resolved.data.journalState -ceq 'applied' -and $resolved.data.sdkUploadAttempted -ceq 'true') 'inspection exposes the delayed simulated result and journal consistently'
 $after=@(Get-ChildItem -LiteralPath $session -File | Sort-Object Name | ForEach-Object {$_.Name+'|'+(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash})
 Check (@(Compare-Object $before $after -CaseSensitive).Count -eq 0) 'inspection preserves all original evidence and creates no new submission'
 Check (@(Get-ChildItem -LiteralPath $session -Filter '*.claimed.xml').Count -eq 1 -and @(Get-ChildItem -LiteralPath $session -Filter '*.response.xml').Count -eq 1 -and @(Get-ChildItem -LiteralPath $session -Filter '*.import.xml').Count -eq 1 -and @(Get-ChildItem -LiteralPath $session -Filter '*.request.xml').Count -eq 0) 'exactly one request is claimed and completed with no duplicate publication'
}finally{
 if($job){if($job.State -notin @('Completed','Failed','Stopped')){Stop-Job $job};Remove-Job $job}
}
'RESULT '+$script:n+' claimed timeout checks passed; filesystem responder simulator only, no Citavi or network'