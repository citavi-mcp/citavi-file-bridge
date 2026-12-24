[CmdletBinding()]
param(
 [switch]$Prepare,
 [switch]$Run,
 [string]$RuntimeDirectory=$PSScriptRoot,
 [guid]$AdapterInterfaceGuid=[guid]::Empty,
 [switch]$ConfirmSyntheticSession,
 [switch]$ConfirmNetworkInterruptions,
 [switch]$ConfirmProcessTermination,
 [switch]$Resume,
 [ValidateSet(3,11)][int]$StartCase=3,
 [string]$PriorCase1StatePath,
 [string]$PriorCase1StateSha256
)
$ErrorActionPreference='Stop'

function Read-G4Json([string]$Path,[long]$Limit=1048576){
 for($attempt=0;$attempt -lt 5;$attempt++){
  try{return ConvertFrom-Json (Read-G4SharedText $Path $Limit)}
  catch [IO.IOException]{if($attempt -eq 4){throw};Start-Sleep -Milliseconds 5}
 }
}
function Read-G4Xml([string]$Path){
 for($attempt=0;$attempt -lt 5;$attempt++){
  try{$text=Read-G4SharedText $Path 67108864;break}catch [IO.IOException]{if($attempt -eq 4){throw};Start-Sleep -Milliseconds 5}
 }
 $settings=New-Object Xml.XmlReaderSettings;$settings.DtdProcessing=[Xml.DtdProcessing]::Prohibit;$settings.XmlResolver=$null;$settings.MaxCharactersInDocument=67108864
 $sr=New-Object IO.StringReader($text);try{$reader=[Xml.XmlReader]::Create($sr,$settings);try{$doc=New-Object Xml.XmlDocument;$doc.XmlResolver=$null;$doc.Load($reader);return ,$doc}finally{$reader.Dispose()}}finally{$sr.Dispose()}
}
function Read-G4SharedText([string]$Path,[long]$Limit){
 $stream=[IO.File]::Open($Path,[IO.FileMode]::Open,[IO.FileAccess]::Read,([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
 try{
  if($stream.Length -gt $Limit){throw 'Belegdatei zu gross.'}
  $memory=New-Object IO.MemoryStream;$buffer=New-Object byte[] 8192
  try{while(($n=$stream.Read($buffer,0,$buffer.Length)) -gt 0){if($memory.Length+$n -gt $Limit){throw 'Belegdatei waehrend Lesen zu gross.'};$memory.Write($buffer,0,$n)};return [Text.UTF8Encoding]::new($false,$true).GetString($memory.ToArray()).TrimStart([char]0xfeff)}finally{$memory.Dispose()}
 }finally{$stream.Dispose()}
}
function G4-TextHash([string]$Text){$h=[Security.Cryptography.SHA256]::Create();try{return [BitConverter]::ToString($h.ComputeHash([Text.UTF8Encoding]::new($false,$true).GetBytes($Text))).Replace('-','').ToLowerInvariant()}finally{$h.Dispose()}}
function Assert-G4RuntimeProvenance([string]$Runtime){
 $p=Read-G4Json (Join-Path $Runtime 'G4-Diagnose-Provenienz.json')
 if($p.schema -ne 1 -or $p.diagnosticBuildId -cnotmatch '\A[a-f0-9]{64}\z' -or $p.compiled -ne $true -or $p.baseMacroPreservedAfterRemovingHook -ne $true){throw 'Gueltige kompilierte Diagnoseprovenienz fehlt.'}
 foreach($entry in @(@('G4-Sitzung.ps1',$p.helperTextSha256.controller),@('G4FaultControl.psm1',$p.helperTextSha256.faultControl),@('G4-Sitzung.cs',$p.diagnosticMacroTextSha256),@('G4-Archivbindung.ps1',$p.helperTextSha256.archiveBinding))){if((G4-TextHash ([IO.File]::ReadAllText((Join-Path $Runtime $entry[0])))) -cne $entry[1]){throw ('Laufzeitdatei weicht von Provenienz ab: '+$entry[0])}}
 return $p
}
function Assert-G4Binding($Expected,$Actual){
 foreach($key in @('session','observerNonce','processId')){if([string]$Expected.$key -cne [string]$Actual.$key){throw ('Sitzungsbindung wechselte ohne Freigabe: '+$key)}}
 if((G4-Utc $Expected.processStartedUtc) -ne (G4-Utc $Actual.processStartedUtc)){throw 'Prozessstart wechselte ohne Freigabe.'}
}
function Get-G4Binding($Observer){return [pscustomobject]@{session=$Observer.session;observerNonce=$Observer.observerNonce;processId=$Observer.processId;processStartedUtc=$Observer.processStartedUtc}}
function New-G4DecisionFile([string]$RuntimeDirectory,[guid]$AdapterInterfaceGuid,[switch]$ConfirmSyntheticSession,[switch]$ConfirmOriginalClosed,[switch]$ConfirmAdapterRoute,[ValidateSet(3,11)][int]$StartCase=3){
 if(!$ConfirmSyntheticSession -or !$ConfirmOriginalClosed -or !$ConfirmAdapterRoute -or $AdapterInterfaceGuid -eq [guid]::Empty){throw 'Neue Entscheide brauchen ausdrueckliche Matrix-/Original-geschlossen-/Adapterbestaetigung.'}
 $runtime=[IO.Path]::GetFullPath($RuntimeDirectory).TrimEnd('\');$config=Read-G4Json (Join-Path $runtime 'local-settings.json')
 if($config.projectName -cne 'CitaviBridgeTest-Matrix' -or $config.projectType -cne 'DesktopCloud' -or $config.mode -cne 'CloudTestWrites' -or $config.projectPath -cne ('cloud:'+$config.cloudProjectId) -or $config.runtimeDirectory -ine $runtime){throw 'Nur die gebundene synthetische Matrix ist zulaessig.'}
 $path=Join-Path $runtime 'g4-session-decisions.json';if(Test-Path -LiteralPath $path){throw 'Alte Entscheide zuerst mit dem Versuch archivieren; nicht ueberschreiben.'}
 $d=[ordered]@{schema=2;startCase=$StartCase;sessionPlanId=[guid]::NewGuid().ToString('N');projectPath=$config.projectPath;userConfirmed=$true;phaseMissedPolicy='continue-other-cases-no-retry';originalClosedConfirmed=$true;adapterIsOnlyInternetRouteConfirmed=$true;interfaceGuidFormatObserved=$true;adapterInterfaceGuid=$AdapterInterfaceGuid.ToString('D');acceptedUnverifiedCases=@(7,8,9,15);notProducibleCases=@(2);notProducibleReasons=@{'2'=@{state='not-producible-accepted';reason='Batch lokal 1,27 s; Abschaltung 0,88 s; keine Kernverzoegerung erlaubt.';batchSeconds=1.27;shutdownSeconds=0.88;coreDelayAllowed=$false;decisionDate='2026-11-12'}};maximumPdfMiB=25;decisionBasis='explicit-user-decision-2026-11-12'}
 $bytes=[Text.UTF8Encoding]::new($false,$true).GetBytes((ConvertTo-Json $d -Depth 8));$stream=[IO.File]::Open($path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read)
 try{$stream.Write($bytes,0,$bytes.Length);$stream.Flush($true)}finally{$stream.Dispose()}
 return [pscustomobject]@{state='decisions-created-not-run';file=$path;sessionPlanId=$d.sessionPlanId;notProducibleCases=@(2);maximumPdfMiB=25;phaseMissedPolicy=$d.phaseMissedPolicy;remoteVerified=$false;gatePassed=$false}
}
function Assert-G4Pdf([string]$Path,[int]$MaximumMiB,[string]$ExpectedHash){
 if($MaximumMiB -lt 1 -or $MaximumMiB -gt 25 -or !(Test-Path -LiteralPath $Path -PathType Leaf)){throw 'PDF-Grenze muss zwischen1und25MiB liegen.'}
 $stream=[IO.File]::Open($Path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
 try{
  if($stream.Length -lt 1048576 -or $stream.Length -gt ([long]$MaximumMiB*1048576)){throw 'PDF ausserhalb der freigegebenen1-bis-MaximumMiB-Grenze.'}
  $header=New-Object byte[] 5;if($stream.Read($header,0,5) -ne 5 -or [Text.Encoding]::ASCII.GetString($header) -cne '%PDF-'){throw 'Timeout-Datei hat keinen PDF-Header.'}
  $stream.Position=0;$sha=[Security.Cryptography.SHA256]::Create();try{$hash=[BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}
  if($ExpectedHash -and $hash -cne $ExpectedHash){throw 'PDF-Hash hat sich seit Prepare geaendert.'}
  return @{path=$Path;sha256=$hash;bytes=$stream.Length;maximumMiB=$MaximumMiB}
 }finally{$stream.Dispose()}
}
function Assert-G4Decisions([string]$Runtime,$Plan){
 $d=Read-G4Json (Join-Path $Runtime 'g4-session-decisions.json') 16384
 if($d.schema -ne 2 -or $d.sessionPlanId -cne $Plan.sessionPlanId -or $d.sessionPlanId -cnotmatch '\A[a-f0-9]{32}\z' -or $d.projectPath -cne $Plan.projectPath -or $d.userConfirmed -isnot [bool] -or !$d.userConfirmed -or $d.phaseMissedPolicy -cnotin @('stop-no-retry','continue-other-cases-no-retry') -or $d.originalClosedConfirmed -ne $true -or $d.adapterIsOnlyInternetRouteConfirmed -ne $true -or $d.interfaceGuidFormatObserved -ne $true -or [guid]$d.adapterInterfaceGuid -eq [guid]::Empty -or ($Plan.adapter -and [guid]$d.adapterInterfaceGuid -ne [guid]$Plan.adapter.interfaceGuid) -or (@($d.acceptedUnverifiedCases|Sort-Object) -join ',') -cne '7,8,9,15'){throw 'Nutzerentscheidungen zu verpassten Pflichtphasen, vier ungeprueften Faellen und Startvoraussetzungen fehlen.'}
 if((@($d.notProducibleCases) -join ',') -cne '2' -or $d.notProducibleReasons.'2'.state -cne 'not-producible-accepted' -or [string]::IsNullOrWhiteSpace($d.notProducibleReasons.'2'.reason) -or $d.notProducibleReasons.'2'.batchSeconds -ne 1.27 -or $d.notProducibleReasons.'2'.shutdownSeconds -ne 0.88 -or $d.notProducibleReasons.'2'.coreDelayAllowed -ne $false -or $d.maximumPdfMiB -isnot [int] -or $d.maximumPdfMiB -lt 1 -or $d.maximumPdfMiB -gt 25){throw 'Verbindliche Fall2-/PDF-Entscheidung fehlt.'}
 if($Plan.decisionsSha256 -and (Hash-G4File (Join-Path $Runtime 'g4-session-decisions.json')) -cne $Plan.decisionsSha256){throw 'Entscheidungsdatei nach Prepare geaendert.'}
 $planProfile=if($Plan.PSObject.Properties['startCase']){$Plan.startCase}else{3}
 $decisionProfile=if($d.PSObject.Properties['startCase']){$d.startCase}else{3}
 if($planProfile -isnot [int] -or $planProfile -notin @(3,11) -or $decisionProfile -isnot [int] -or $decisionProfile -ne $planProfile -or ($planProfile -eq 11 -and !$d.PSObject.Properties['startCase'])){throw 'Nutzerentscheidung gehoert zu anderem Startprofil.'}
 return $d
}
function Get-G4ArchiveBinding([string]$Runtime,[string]$Archive,[string]$Snapshot,$Config,[ValidateSet(59,61)][int]$ExpectedReferenceCount=59,[ValidateSet(9,11)][int]$ExpectedPdfCount=9){return & (Join-Path $Runtime 'G4-Archivbindung.ps1') -ArchivePath $Archive -SnapshotPath $Snapshot -ProjectName $Config.projectName -CloudProjectId $Config.cloudProjectId -ExpectedReferenceCount $ExpectedReferenceCount -ExpectedPdfCount $ExpectedPdfCount}
function Assert-G4Baseline([string]$Runtime,[string]$Expected,[string]$Current){
 $check=& (Join-Path $Runtime 'Snapshot-vergleichen.ps1') -Before $Expected -After $Current
 if(!$check.control.metadataEqual -or (Read-G4Xml $Expected).DocumentElement.GetAttribute('ConnectionIdentifier') -cne (Read-G4Xml $Current).DocumentElement.GetAttribute('ConnectionIdentifier')){throw 'Zustand weicht von zuletzt gepruefter Baseline ab.'}
}
function Convert-G4JobOutput($Values){
 $out=@();$budget=262144
 foreach($value in @($Values)){
  if($out.Count -ge 64){$out+=@{kind='truncated';message='Mehr als 64 Jobausgaben'};break}
  if($value -and $value.PSObject.Properties['clientReturned']){
   $strings=@();foreach($text in @($value.output)){if($strings.Count -ge 32 -or $budget -le 0){break};$plain=[string]$text;$plain=$plain.Substring(0,[Math]::Min($plain.Length,[Math]::Min(65536,$budget)));$budget-=$plain.Length;$strings+=@($plain)}
   $errorText=[string]$value.clientError;$errorText=$errorText.Substring(0,[Math]::Min(4096,$errorText.Length))
   $out+=@{clientReturned=($value.clientReturned -eq $true);clientError=$errorText;requestId=[string]$value.requestId;session=[string]$value.session;output=$strings}
  }else{
   $message=if($value -is [Management.Automation.ErrorRecord]){[string]$value.Exception.Message}else{[string]$value};$message=$message.Substring(0,[Math]::Min($message.Length,[Math]::Min(4096,$budget)));$budget-=$message.Length
   $out+=@{kind='job-message';message=$message}
  }
  if($budget -le 0){$out+=@{kind='truncated';message='Jobausgabe begrenzt'};break}
 }
 return ,$out
}
function Read-G4Recovery([hashtable]$Frame,[string]$FaultId,[guid]$AdapterGuid){
 $dir=Join-Path $Frame.runtime ('g4-faults\'+$FaultId)
 $lease=Read-G4Json (Join-Path $dir 'lease.json') 32768;$result=Read-G4Json (Join-Path $dir 'watchdog-result.json') 65536
 if($lease.schema -ne 2 -or $lease.token -cnotmatch '\A[a-f0-9]{32}\z' -or $lease.faultId -cne $FaultId -or $lease.projectPath -cne $Frame.projectPath -or $lease.session -cne $Frame.session -or [guid]$lease.adapterGuid -ne $AdapterGuid -or $result.token -cne $lease.token -or $result.faultId -cne $FaultId -or $result.projectPath -cne $Frame.projectPath -or $result.session -cne $Frame.session -or [guid]$result.adapterGuid -ne $AdapterGuid){throw 'Recoverybeleg gehoert nicht zu diesem Auftrag/Adapter.'}
 $armPath=Join-Path $dir 'arm.json';$armed=Test-Path -LiteralPath $armPath
 if($armed -and (Read-G4Json $armPath 8192).token -cne $lease.token){throw 'Fremde Arm-Identitaet.'}
 $verified=$armed -and $result.state -ceq 'recovery-observed' -and $result.administrativelyRestored -eq $true -and $result.workerExited -eq $true -and $result.workerIdentityVerified -eq $true -and $result.uncertainCimCompletion -eq $false
 $goPath=Join-Path $dir 'go.json';$goExists=Test-Path -LiteralPath $goPath;$invoked=Test-Path -LiteralPath (Join-Path $dir 'disable-invoked.json')
 $safeFlags=$result.disableInvoked -is [bool] -and !$result.disableInvoked -and $result.networkFaultAttempted -is [bool] -and !$result.networkFaultAttempted -and $result.restoreAttempted -is [bool] -and !$result.restoreAttempted
 $noFault=!$armed -and !$goExists -and !$invoked -and $safeFlags -and $result.state -ceq 'not-armed-no-fault' -and (($result.workerCreated -is [bool] -and !$result.workerCreated) -or ($result.workerExited -eq $true -and $result.workerIdentityVerified -eq $true))
 if($armed -and $goExists -and !$invoked -and $safeFlags -and $result.state -ceq 'no-disable-invoked' -and $result.goIssued -eq $true -and $result.workerExited -eq $true -and $result.workerIdentityVerified -eq $true){
  $go=Read-G4Json $goPath 8192;$finishedPath=Join-Path $dir 'disable-finished.json';$permitPath=Join-Path $dir 'worker-permit.json'
  if($go.token -cne $lease.token){throw 'Fremde Go-Identitaet.'}
  if((Test-Path -LiteralPath $finishedPath) -and (Test-Path -LiteralPath $permitPath)){
   $finished=Read-G4Json $finishedPath 8192;$permit=Read-G4Json $permitPath 8192
   $noFault=$finished.token -ceq $lease.token -and $permit.token -ceq $lease.token -and $finished.processId -eq $permit.processId -and $permit.processId -gt 0 -and $finished.disableAttempted -is [bool] -and !$finished.disableAttempted
  }
 }
 if($noFault){$verified=$false}
 return @{verified=$verified;noFaultStarted=[bool]$noFault;receipt=$result;faultId=$FaultId;adapterGuid=$AdapterGuid.ToString('D');state=$(if($noFault){'phase-missed'}elseif($verified){'recovery-observed'}else{'recovery-unconfirmed'})}
}
function Get-G4WatchdogAlive($Ready){
 if(!$Ready.processStartedUtc -or $Ready.processId -isnot [int] -or $Ready.processId -le 0){return $null}
 try{$process=Get-Process -Id $Ready.processId -ErrorAction Stop;return $process.StartTime.ToUniversalTime().Ticks -eq (G4-Utc $Ready.processStartedUtc).UtcDateTime.Ticks}
 catch [Microsoft.PowerShell.Commands.ProcessCommandException]{return $false}
 catch{return $null}
}
function Wait-G4Recovery([hashtable]$Frame,[string]$FaultId,[guid]$AdapterGuid){
 $dir=Join-Path $Frame.runtime ('g4-faults\'+$FaultId);$leasePath=Join-Path $dir 'lease.json';$receipt=Join-Path $dir 'watchdog-result.json'
 if(!(Test-Path -LiteralPath $leasePath)){return @{verified=$false;noFaultStarted=$true;state='phase-missed';reason='no-lease'}}
 $lease=Read-G4Json $leasePath 32768
 if($lease.schema -ne 2 -or $lease.faultId -cne $FaultId -or $lease.projectPath -cne $Frame.projectPath -or $lease.session -cne $Frame.session -or [guid]$lease.adapterGuid -ne $AdapterGuid -or $lease.token -cnotmatch '\A[a-f0-9]{32}\z' -or $lease.seconds -lt 5 -or $lease.seconds -gt 30){throw 'Ungueltige Lease beim Warten auf terminalen Beleg.'}
 $created=if($lease.createdUtc){G4-Utc $lease.createdUtc}else{G4-Utc $lease.controllerStartedUtc}
 $limit=$created.AddSeconds([int]$lease.seconds+80)
 $deadline=if($lease.terminalDeadlineUtc){G4-Utc $lease.terminalDeadlineUtc}else{$limit}
 if($deadline -le $created -or $deadline -gt $limit -or ($created-(Get-G4Now)).TotalSeconds -gt 1){throw 'Ungebundene Watchdogfrist.'}
 while(!(Test-Path -LiteralPath $receipt)){
  if((Get-G4Now) -ge $deadline){break}
  $readyPath=Join-Path $dir 'ready.json'
  if(Test-Path -LiteralPath $readyPath){
   $ready=Read-G4Json $readyPath 8192
   if($ready.token -cne $lease.token -or [guid]$ready.adapterGuid -ne $AdapterGuid -or $ready.controllerId -ne $lease.controllerId){throw 'Fremde Watchdog-Bereitschaft.'}
   $alive=Get-G4WatchdogAlive $ready
   if($alive -is [bool] -and !$alive){break}
  }
  Start-Sleep -Milliseconds 50
 }
 if(Test-Path -LiteralPath $receipt){return Read-G4Recovery $Frame $FaultId $AdapterGuid}
 return @{verified=$false;noFaultStarted=$false;state='recovery-unconfirmed';reason='terminal-receipt-absent';faultId=$FaultId;adapterGuid=$AdapterGuid.ToString('D')}
}
function Cancel-G4Fault([hashtable]$Frame,[string]$FaultId){
 $dir=Join-Path $Frame.runtime ('g4-faults\'+$FaultId);[void][IO.Directory]::CreateDirectory($dir)
 Write-G4State (Join-Path $dir 'cancel-before-start.json') @{schema=1;faultId=$FaultId;projectPath=$Frame.projectPath;session=$Frame.session}
 $lease=Join-Path $dir 'lease.json'
 if(Test-Path -LiteralPath $lease){$l=Read-G4Json $lease 32768;if($l.faultId -cne $FaultId -or $l.projectPath -cne $Frame.projectPath -or $l.session -cne $Frame.session){throw 'Abbruchbeleg passt nicht zur Sitzung.'};Write-G4State (Join-Path $dir 'cancel.json') @{schema=1;token=$l.token;faultId=$FaultId;projectPath=$Frame.projectPath;session=$Frame.session}}
}
function Assert-G4RecoveryAcknowledgement($Ack,$Result,[guid]$AdapterGuid){
 if($Result.networkJob -and $Result.networkJob.jobId){$pending=Get-Job -Id $Result.networkJob.jobId -ErrorAction SilentlyContinue;if($pending -and $pending.State -notin @('Completed','Failed','Stopped')){throw 'Stoerungsjob noch aktiv; Recoveryquittung kann ihn nicht ueberholen.'}}
 if($Ack.adapterStateConfirmed -isnot [bool] -or !$Ack.adapterStateConfirmed -or $Ack.recoveryConfirmed -isnot [bool] -or !$Ack.recoveryConfirmed -or $Ack.pendingFaultResolved -isnot [bool] -or !$Ack.pendingFaultResolved -or $Ack.faultId -cne $Result.faultId -or [guid]$Ack.adapterInterfaceGuid -ne $AdapterGuid){throw 'Eigene Recoveryquittung mit geklaertem Adapterzustand fehlt.'}
 $age=((Get-G4Now)-(G4-Utc $Ack.adapterObservedUtc)).TotalSeconds;if($age -lt 0 -or $age -gt 30){throw 'Adapterbestätigung nicht frisch.'}
 $selected=@(Get-G4Adapters|Where-Object {[guid]$_.InterfaceGuid -eq $AdapterGuid})
 if($selected.Count -ne 1 -or $selected[0].Status -cne 'Up'){throw 'Bestaetigter Adapter ist nicht eindeutig eingeschaltet.'}
}
function Confirm-G4FaultTiming([hashtable]$Frame,$State){
 if(!$State.recoveryEvidence -or !$State.recoveryEvidence.verified){return $false}
 $r=$State.recoveryEvidence.receipt
 if($State.caseNumber -notin @(2,11)){return $true}
 if($r.phaseHit -isnot [bool] -or !$r.phaseHit -or $r.responseAlreadyPresent -ne $false -or !$r.disabledUtc -or !$r.observedPhaseUtc){return $false}
 $disabled=G4-Utc $r.disabledUtc;$phase=G4-Utc $r.observedPhaseUtc
 if($phase -lt $disabled -or ($phase-$disabled).TotalSeconds -gt 3){return $false}
 $response=Join-Path $Frame.folder ($State.requestId+'.response.xml')
 if((Test-Path -LiteralPath $response) -and (Get-Item -LiteralPath $response).LastWriteTimeUtc -lt $disabled.UtcDateTime){return $false}
 $journal=[IO.Path]::GetFullPath([string]$State.trigger.journal)
 $expectedName=$State.requestId+$(if($State.caseNumber -eq 2){'.journal.xml'}else{'.import.xml'})
 if([IO.Path]::GetDirectoryName($journal) -ine $Frame.folder -or [IO.Path]::GetFileName($journal) -cne $expectedName -or !(Test-Path -LiteralPath $journal)){return $false}
 $current=(Read-G4Xml $journal).DocumentElement
 if($current.GetAttribute('state') -cne 'prepared' -and (Get-Item -LiteralPath $journal).LastWriteTimeUtc -lt $disabled.UtcDateTime){return $false}
 return $true
}
function Confirm-G4PhaseEndedAfter([hashtable]$Frame,$State){
 if($State.caseNumber -ne 11 -or !$State.recoveryEvidence.verified){return $false}
 $r=$State.recoveryEvidence.receipt
 if($r.faultDuringPhaseEndedAfter -isnot [bool] -or !$r.faultDuringPhaseEndedAfter -or $r.ownedReferenceId -cne $State.trigger.referenceId -or $r.ownedLocationId -cne $State.trigger.locationId){return $false}
 try{
  $disabled=G4-Utc $r.disabledUtc;$pre=G4-Utc $r.uploadPendingBeforeDisableUtc;$post=G4-Utc $r.uploadPendingAfterDisableUtc;$ended=G4-Utc $r.uploadEndedObservedUtc
  if($pre -gt $disabled -or ($disabled-$pre).TotalSeconds -gt 3 -or $post -lt $disabled -or ($post-$disabled).TotalSeconds -gt 3 -or $ended -lt $post -or $ended -gt (Get-G4Now)){return $false}
  $path=Join-Path $Frame.folder ($State.requestId+'.response.xml');if(!(Test-Path -LiteralPath $path)){return $false}
  $response=(Read-G4Xml $path).DocumentElement
  if($response.get_Name() -cne 'result' -or $response.GetAttribute('requestId') -cne $State.requestId -or $response.GetAttribute('session') -cne $Frame.session -or $response.GetAttribute('projectPath') -cne $Frame.projectPath -or $response.GetAttribute('projectKey') -cne $Frame.projectKey){return $false}
  $written=[DateTimeOffset]((Get-Item -LiteralPath $path).LastWriteTimeUtc)
  if($written -le $disabled -or !$r.requestResponseObservedUtc -or (G4-Utc $r.requestResponseObservedUtc) -ne $written){return $false}
  return $true
 }catch{return $false}
}
function Wait-G4WebSync([hashtable]$Frame,[string]$Id,[string]$Expected){
 $clock=[Diagnostics.Stopwatch]::StartNew()
 while($clock.Elapsed.TotalSeconds -lt 30){
  $reply=Invoke-G4Read $Frame.runtime snapshot
  if($reply.result.GetAttribute('ok') -cne 'true' -or $reply.result.GetAttribute('session') -cne $Frame.session -or $reply.result.GetAttribute('projectPath') -cne $Frame.projectPath){throw 'Web-Syncruecklese falsche Sitzung.'}
  $path=[IO.Path]::GetFullPath($reply.result.GetAttribute('file'));if(!$path.StartsWith($Frame.folder.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Web-Syncsnapshot ausserhalb Sitzung.'}
  $doc=Read-G4Xml $path;$reference=@($doc.SelectNodes('/CitaviExchangeData/References/Reference')|Where-Object {$_.GetAttribute('id') -ceq $Id})
  if($reference.Count -eq 1 -and $reference[0].SelectSingleNode('Title') -and $reference[0].SelectSingleNode('Title').InnerText -ceq $Expected){return @{observed=$true;snapshot=$path;title=$Expected;observedUtc=(Get-G4Now).UtcDateTime.ToString('o')}}
  Start-Sleep -Milliseconds 250
 };return @{observed=$false}
}

function Hash-G4File([string]$Path){return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()}
function Get-G4Now {return [DateTimeOffset]::UtcNow}
function Get-G4CitaviProcesses {return @(Get-Process -Name Citavi -ErrorAction SilentlyContinue)}
function Get-G4Adapters {return @(Get-NetAdapter -Physical -ErrorAction Stop)}
function Test-G4Admin {
 $identity=[Security.Principal.WindowsIdentity]::GetCurrent()
 try{return ([Security.Principal.WindowsPrincipal]::new($identity)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)}finally{$identity.Dispose()}
}
function Invoke-G4Read([string]$Runtime,[string]$Operation){
 if($Operation -cnotin @('status','snapshot')){throw 'Vorbereitung erlaubt nur status und snapshot.'}
 return [xml](& (Join-Path $Runtime 'Bruecke.ps1') $Operation -TimeoutSeconds 20)
}
function Get-G4Archive([string]$Runtime,[string]$Archive){return & (Join-Path $Runtime 'Sicherung-pruefen.ps1') -ArchivePath $Archive}
function G4-Utc([object]$Value){
 $parsed=[DateTimeOffset]::MinValue
 if($Value -isnot [string] -or ![DateTimeOffset]::TryParse($Value,[Globalization.CultureInfo]::InvariantCulture,[Globalization.DateTimeStyles]::RoundtripKind,[ref]$parsed)){throw 'UTC-Zeit fehlt oder ist ungueltig.'}
 return $parsed.ToUniversalTime()
}
function Assert-G4Observer($Observer,[string]$Project,[string]$Session,[ValidateSet(59,61)][int]$ExpectedReferenceCount=59){
 if($Observer.schema -isnot [int] -or $Observer.schema -ne 1 -or $Observer.ready -isnot [bool] -or !$Observer.ready -or $Observer.projectPath -cne $Project -or $Observer.projectName -cne 'CitaviBridgeTest-Matrix' -or $Observer.session -cne $Session -or $Observer.shellCount -isnot [int] -or $Observer.shellCount -ne 1 -or $Observer.engineProjectCount -isnot [int] -or $Observer.engineProjectCount -ne 1 -or $Observer.referenceCount -isnot [int] -or $Observer.referenceCount -ne $ExpectedReferenceCount -or $Observer.pendingUploads -isnot [array] -or $Observer.observerNonce -isnot [string] -or $Observer.observerNonce -cnotmatch '\A[a-f0-9]{32}\z' -or $Observer.processId -isnot [int] -or $Observer.processId -le 0){throw 'Beobachterbindung ungueltig; nur eine synthetische Matrix ist zugelassen.'}
 $now=Get-G4Now;$observed=G4-Utc $Observer.observedUtc
 if(($now-$observed).TotalSeconds -lt -1 -or ($now-$observed).TotalSeconds -gt 5){throw 'Beobachterbeleg ist veraltet oder liegt in der Zukunft.'}
 if(@($Observer.pendingUploads|Where-Object {$_.isRunningOrPending -ne $false}).Count){throw 'Vorbereitungsbaseline darf keinen laufenden oder unbekannten Upload enthalten.'}
 $processes=@(Get-G4CitaviProcesses)
 if($processes.Count -ne 1 -or $processes[0].Id -ne $Observer.processId){throw 'Genau der gebundene Citavi-Prozess muss allein laufen.'}
 $start=G4-Utc $Observer.processStartedUtc
 if($start.UtcDateTime.Ticks -ne $processes[0].StartTime.ToUniversalTime().Ticks){throw 'Prozessstart stimmt nicht; moegliche PID-Wiederverwendung.'}
}
# Reuse only reviewed facts for case 1; never reuse an old request for dispatch.
function Read-G4PriorCase1([string]$Runtime,$Config,$Provenance,[string]$StatePath,[string]$StateSha256){
 if($Provenance.coreSha256 -cne '6c396aa23b07c2517d0013598d6b6544cbba32c1f8ecff680065105b4b0c79b8' -or $Provenance.uploadSha256 -cne '4eb80a259e8ba460143ac7a202f3882927b26f433d94dd0409f982423194e250'){throw 'Fall 1 braucht denselben eingefrorenen 9.4-Produktionskern.'}
 $default=Join-Path $Runtime 'g4-cases\case-1\state.json'
 if($StatePath){
  $statePath=[IO.Path]::GetFullPath($StatePath);$prefix=[IO.Path]::GetFullPath((Join-Path $Runtime 'g4-archive')).TrimEnd('\')+'\'
  $relative=if($statePath.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)){$statePath.Substring($prefix.Length)}else{''}
  if($statePath -ine $default -and $relative -cnotmatch '\A[a-f0-9]{32}\\g4-cases\\case-1\\state\.json\z'){throw 'Fall1-Beleg liegt nicht im gebundenen Lauf/Archiv.'}
  if($StateSha256 -cnotmatch '\A[a-f0-9]{64}\z' -or (Hash-G4File $statePath) -cne $StateSha256){throw 'Expliziter Fall1-Pfad/Hash stimmt nicht.'}
 }else{if($StateSha256){throw 'Fall1-Hash ohne Pfad.'};$statePath=$default}
 $cursor=[IO.FileInfo]::new($statePath)
 while($cursor -and $cursor.FullName -ine [IO.Path]::GetFullPath($Runtime)){if($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Umgeleiteter Fall1-Beleg.'};$cursor=if($cursor -is [IO.FileInfo]){$cursor.Directory}else{$cursor.Parent}}
 $ackPath=Join-Path ([IO.Path]::GetDirectoryName($statePath)) 'review-ack.json'
 $state=Read-G4Json $statePath;$ack=Read-G4Json $ackPath
 if($state.schema -ne 1 -or $state.caseNumber -ne 1 -or $state.state -cne 'facts-collected-root-review-required' -or $state.projectPath -cne $Config.projectPath -or $state.session -cnotmatch '\A[a-f0-9]{32}\z' -or $state.sessionPlanId -cnotmatch '\A[a-f0-9]{32}\z' -or $state.caseRunId -cnotmatch '\A[a-f0-9]{32}\z' -or $state.requestId -cnotmatch '\A[a-f0-9]{32}\z' -or $state.remoteVerified -ne $false -or $state.recoveryEvidence.verified -ne $true){throw 'Gepruefter Fall-1-Zustand desselben Projekts fehlt.'}
 if($ack.schema -ne 1 -or $ack.caseNumber -ne 1 -or $ack.approvedToContinue -ne $true -or $ack.caseEvidenceComplete -ne $true -or $ack.caseRunId -cne $state.caseRunId -or $ack.sessionPlanId -cne $state.sessionPlanId -or $ack.projectPath -cne $Config.projectPath -or $ack.remoteVerified -ne $false){throw 'Passende vollstaendige Fall-1-Reviewquittung fehlt.'}
 $folder=Join-Path $Config.bridgeRoot $state.session
 $responsePath=Join-Path $folder ($state.requestId+'.response.xml');$manifestPath=Join-Path $folder 'manifest.xml'
 $snapshotPath=[IO.Path]::GetFullPath([string]$ack.reviewedSnapshot)
 if(!$snapshotPath.StartsWith(([IO.Path]::GetFullPath($folder).TrimEnd('\')+'\'),[StringComparison]::OrdinalIgnoreCase) -or (Hash-G4File $snapshotPath) -cne $ack.reviewedSnapshotSha256){throw 'Fall-1-Snapshotbindung fehlt oder wurde geaendert.'}
 $manifest=(Read-G4Xml $manifestPath).DocumentElement;$response=(Read-G4Xml $responsePath).DocumentElement;$snapshot=(Read-G4Xml $snapshotPath).DocumentElement
 if($manifest.get_Name() -cne 'bridge' -or $manifest.GetAttribute('implementationVersion') -cne '9.4' -or $manifest.GetAttribute('version') -cne '6' -or $manifest.GetAttribute('session') -cne $state.session -or $manifest.GetAttribute('projectPath') -cne $Config.projectPath -or $manifest.GetAttribute('projectKey') -cne $Config.cloudProjectId -or $manifest.GetAttribute('projectName') -cne $Config.projectName){throw 'Fall-1-Manifest gehoert nicht zum gleichen 9.4-Testprojekt.'}
 if($response.get_Name() -cne 'result' -or $response.GetAttribute('ok') -cne 'false' -or $response.GetAttribute('requestId') -cne $state.requestId -or $response.GetAttribute('session') -cne $state.session -or $response.GetAttribute('projectPath') -cne $Config.projectPath -or $response.GetAttribute('projectKey') -cne $Config.cloudProjectId -or $response.GetAttribute('remoteVerified') -cne 'false' -or !$response.SelectSingleNode('error') -or $response.SelectSingleNode('error').InnerText -cne 'CLOUD_SCHREIBSPERRE: cloud-disconnected' -or $response.HasAttribute('journal') -or (Test-Path -LiteralPath (Join-Path $folder ($state.requestId+'.journal.xml')))){throw 'Fall-1-Antwort belegt keine unveraendernde Netzabweisung.'}
 if($snapshot.get_Name() -cne 'CitaviExchangeData' -or $snapshot.GetAttribute('ConnectionIdentifier') -cne $Config.cloudProjectId -or $snapshot.SelectNodes('References/Reference').Count -ne 59 -or $snapshot.SelectNodes('Locations/Location').Count -ne 9){throw 'Fall-1-Snapshot gehoert nicht zum Ausgangsbestand.'}
 return [pscustomobject][ordered]@{schema=1;caseNumber=1;projectPath=$Config.projectPath;sessionPlanId=$state.sessionPlanId;caseRunId=$state.caseRunId;session=$state.session;requestId=$state.requestId;implementationVersion='9.4';coreSha256=$Provenance.coreSha256;uploadSha256=$Provenance.uploadSha256;statePath=$statePath;stateSha256=(Hash-G4File $statePath);reviewAckSha256=(Hash-G4File $ackPath);responseSha256=(Hash-G4File $responsePath);manifestSha256=(Hash-G4File $manifestPath);reviewedSnapshot=$snapshotPath;reviewedSnapshotSha256=(Hash-G4File $snapshotPath);evidenceComplete=$true;remoteVerified=$false;gatePassed=$false}
}
function Invoke-G4Session {
 [CmdletBinding()]
 param([switch]$Prepare,[switch]$Run,[string]$RuntimeDirectory=$PSScriptRoot,[guid]$AdapterInterfaceGuid=[guid]::Empty,
       [switch]$ConfirmSyntheticSession,[switch]$ConfirmNetworkInterruptions,[switch]$ConfirmProcessTermination,[switch]$Resume,[ValidateSet(3,11)][int]$StartCase=3,[string]$PriorCase1StatePath,[string]$PriorCase1StateSha256)
 if([bool]$Prepare -eq [bool]$Run){throw 'Genau -Prepare oder -Run angeben.'}
 if($Run){
  if(!$ConfirmSyntheticSession -or !$ConfirmNetworkInterruptions -or ($StartCase -eq 3 -and !$ConfirmProcessTermination)){throw 'Run braucht Matrix-/Netzbestaetigung und im Mehrfallprofil die Prozessbestaetigung.'}
  if(!(Test-G4Admin)){throw 'Run verlangt eine erhoehte Windows-PowerShell.'}
  return Invoke-G4Run -RuntimeDirectory $RuntimeDirectory -Resume:$Resume -StartCase $StartCase -PriorCase1StatePath $PriorCase1StatePath -PriorCase1StateSha256 $PriorCase1StateSha256
 }
 $runtime=[IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($RuntimeDirectory)).TrimEnd('\')
 $plan=Join-Path $runtime 'g4-session-plan.json'
 if(Test-Path -LiteralPath $plan){throw 'Sitzungsplan existiert bereits: auswerten, nicht automatisch wiederholen.'}
 $expectedReferences=if($StartCase -eq 11){61}else{59};$expectedPdfs=if($StartCase -eq 11){11}else{9}
 $configPath=Join-Path $runtime 'local-settings.json';$config=Read-G4Json $configPath;$configHash=Hash-G4File $configPath
 if($config.protocolVersion -ne 6 -or $config.projectName -cne 'CitaviBridgeTest-Matrix' -or $config.projectType -cne 'DesktopCloud' -or $config.mode -cne 'CloudTestWrites' -or $config.cloudWritesEnabled -isnot [bool] -or !$config.cloudWritesEnabled -or $config.cloudTestProjectConfirmed -isnot [bool] -or !$config.cloudTestProjectConfirmed -or $config.cloudProjectId -isnot [string] -or $config.cloudProjectId -cnotmatch '\A[a-z][a-z0-9]{30,60}\z' -or $config.projectPath -cne ('cloud:'+$config.cloudProjectId) -or ![String]::Equals($config.runtimeDirectory,$runtime,[StringComparison]::OrdinalIgnoreCase) -or ![String]::Equals($config.bridgeRoot,(Join-Path $runtime 'bridge-data'),[StringComparison]::OrdinalIgnoreCase) -or ![String]::Equals($config.importSourceDirectory,(Join-Path $runtime 'Fixture\imports'),[StringComparison]::OrdinalIgnoreCase)){throw 'Nur die exakt konfigurierte synthetische Cloud-Testmatrix ist zugelassen.'}
 foreach($entry in @('Bruecke.ps1','Sicherung-pruefen.ps1','G4-Archivbindung.ps1')){if(!(Test-Path -LiteralPath (Join-Path $runtime $entry) -PathType Leaf)){throw ('Voraussetzung fehlt: '+$entry)}}
 $status=Invoke-G4Read $runtime status;$s=$status.DocumentElement;$cloud=$s.SelectSingleNode('cloudReadiness')
 if($s.get_Name() -cne 'result' -or $s.GetAttribute('ok') -cne 'true' -or $s.GetAttribute('projectPath') -cne $config.projectPath -or $s.GetAttribute('name') -cne $config.projectName -or $s.GetAttribute('type') -cne 'DesktopCloud' -or $s.GetAttribute('session') -cnotmatch '\A[a-f0-9]{32}\z' -or $s.GetAttribute('total') -cne [string]$expectedReferences -or $s.GetAttribute('dirty') -ine 'False' -or $s.GetAttribute('writes') -ine 'True' -or !$cloud -or $cloud.GetAttribute('unsavedChangesCount') -cne '0' -or $cloud.GetAttribute('writeAllowed') -ine 'True' -or $cloud.GetAttribute('online') -ine 'True' -or $cloud.GetAttribute('connected') -ine 'True' -or $s.GetAttribute('remoteVerified') -cne 'false'){throw ('Saubere online Testmatrix mit genau '+$expectedReferences+' Titeln und Schreibfreigabe erforderlich.')}
 $provenance=Assert-G4RuntimeProvenance $runtime
 $priorCase1=$null;if($StartCase -in @(3,11)){$priorCase1=Read-G4PriorCase1 $runtime $config $provenance $PriorCase1StatePath $PriorCase1StateSha256}
 $session=$s.GetAttribute('session')
 $observer=Read-G4Json (Join-Path $config.bridgeRoot 'g4-observer.json') 65536;Assert-G4Observer $observer $config.projectPath $session $expectedReferences
 if($observer.diagnosticBuildId -cne $provenance.diagnosticBuildId){throw 'Ausgefuehrter Beobachter passt nicht zum Diagnosemakro.'}
 $snapshotReply=Invoke-G4Read $runtime snapshot;$reply=$snapshotReply.DocumentElement
 if($reply.get_Name() -cne 'result' -or $reply.GetAttribute('ok') -cne 'true' -or $reply.GetAttribute('projectPath') -cne $config.projectPath -or $reply.GetAttribute('session') -cne $session){throw 'Snapshotantwort gehoert nicht zur Sitzung.'}
 $snapshot=[IO.Path]::GetFullPath($reply.GetAttribute('file'));$prefix=(Join-Path $config.bridgeRoot $session).TrimEnd('\')+'\'
 if(!$snapshot.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)){throw 'Snapshot liegt ausserhalb der gebundenen Sitzung.'}
 $doc=Read-G4Xml $snapshot
 if($doc.DocumentElement.get_Name() -cne 'CitaviExchangeData' -or $doc.DocumentElement.NamespaceURI -or $doc.DocumentElement.GetAttribute('ConnectionIdentifier') -cne $config.cloudProjectId -or $doc.SelectNodes('/CitaviExchangeData/References/Reference').Count -ne $expectedReferences -or $doc.SelectNodes('/CitaviExchangeData/Locations/Location').Count -ne $expectedPdfs){throw ('Baseline braucht exakt '+$expectedReferences+' Titel und '+$expectedPdfs+' PDF-Verknuepfungen.')}
 $referenceIds=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal);$locationIds=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
 foreach($reference in $doc.SelectNodes('/CitaviExchangeData/References/Reference')){$id=[guid]::Empty;if(![guid]::TryParse($reference.GetAttribute('id'),[ref]$id) -or $id -eq [guid]::Empty -or !$referenceIds.Add($reference.GetAttribute('id'))){throw 'Titel-IDs fehlen oder sind doppelt.'}}
 foreach($location in $doc.SelectNodes('/CitaviExchangeData/Locations/Location')){
  $id=[guid]::Empty
  if(![guid]::TryParse($location.GetAttribute('id'),[ref]$id) -or $id -eq [guid]::Empty -or !$locationIds.Add($location.GetAttribute('id')) -or !$location.SelectSingleNode('ReferenceID') -or !$referenceIds.Contains($location.SelectSingleNode('ReferenceID').InnerText) -or !$location.SelectSingleNode('Address')){throw 'PDF-Verknuepfung fehlt, ist doppelt oder verweist auf fremden Titel.'}
  $address=ConvertFrom-Json $location.SelectSingleNode('Address').InnerText
  if($address.LinkedResourceType -ne 2 -or $address.UriString -cne $location.GetAttribute('id') -or $address.CacheFilePath -isnot [string] -or [IO.Path]::GetExtension($address.CacheFilePath) -ine '.pdf'){throw 'Cloud-PDF-Adresse im Snapshot nicht bestaetigt.'}
 }
 $archive=Join-Path $runtime 'G4-Start.ctv6archive'
 if(!(Test-Path -LiteralPath $archive -PathType Leaf)){throw 'Frisches G4-Start.ctv6archive mit Anhaengen fehlt.'}
 $age=((Get-G4Now).UtcDateTime-(Get-Item -LiteralPath $archive).LastWriteTimeUtc).TotalSeconds
 if($age -lt -5 -or $age -gt 7200){throw 'Ausgangsarchiv ist nicht frisch (hoechstens zwei Stunden).'}
 $archiveHash=Hash-G4File $archive;$checked=Get-G4Archive $runtime $archive
 if($checked.attachmentCount -ne $expectedPdfs -or @($checked.attachments).Count -ne $expectedPdfs -or !$checked.crcVerified -or !$checked.sqliteHeaderVerified -or $checked.archiveSha256 -cne $archiveHash -or ![String]::Equals($checked.archivePath,$archive,[StringComparison]::OrdinalIgnoreCase)){throw 'Archivpruefung oder profilgebundene Anhangzahl nicht bestaetigt.'}
 $binding=Get-G4ArchiveBinding $runtime $archive $snapshot $config $expectedReferences $expectedPdfs
 if($binding.bindingVerified -ne $true -or $binding.referenceIdsVerified -ne $true -or $binding.attachmentMappingVerified -ne $true -or $binding.archiveSha256 -cne $archiveHash -or $binding.snapshotSha256 -cne (Hash-G4File $snapshot)){throw 'Archiv ist nicht an Projekt, Titel und PDF-Zuordnungen gebunden.'}
 $metadataAge=((Get-G4Now)-(G4-Utc $binding.archiveCreatedUtc)).TotalSeconds;if($metadataAge -lt 0 -or $metadataAge -gt 7200){throw 'Archivinhalt nicht frisch; Dateizeit allein reicht nicht.'}
 $decisionFile=Read-G4Json (Join-Path $runtime 'g4-session-decisions.json');$sessionId=[string]$decisionFile.sessionPlanId
 $decisions=Assert-G4Decisions $runtime ([pscustomobject]@{projectPath=$config.projectPath;sessionPlanId=$sessionId;startCase=$StartCase})
 if(Test-Path -LiteralPath (Join-Path $runtime ('g4-archive\'+$sessionId))){throw 'Entscheidung gehoert bereits zu einem archivierten Plan.'}
 $decisionsHash=Hash-G4File (Join-Path $runtime 'g4-session-decisions.json')
 $pdf=Join-Path $runtime $(if($StartCase -eq 11){'Fixture\imports\G4-Upload-25MiB.pdf'}else{'Fixture\imports\G4-Timeout.pdf'});$pdfInfo=Assert-G4Pdf $pdf $decisions.maximumPdfMiB ''; $pdfHash=$pdfInfo.sha256
 $adapters=@(Get-G4Adapters|Where-Object {$_.Status -eq 'Up' -and ([string]$_.AdminStatus -in @('Up','1'))})
 if($AdapterInterfaceGuid -ne [guid]::Empty){$adapters=@($adapters|Where-Object {[guid]$_.InterfaceGuid -eq $AdapterInterfaceGuid})}
 if($adapters.Count -ne 1 -or [guid]$adapters[0].InterfaceGuid -eq [guid]::Empty){throw 'Genau einen urspruenglich eingeschalteten physischen Adapter per InterfaceGuid auswaehlen.'}
 $cases=@(
  @{number=1;condition='Netz vor Auftrag trennen; abgewiesen, kein Auftrag angenommen';action='network-before-batch'},
  @{number=2;condition='Eigener angenommener Batch: mindestens eine verifizierte und eine nicht begonnene Aenderung; dann Netz trennen. Sonst phase-missed';action='network-during-batch'},
  @{number=3;condition='Feldauftrag bestaetigt, noch kein save: Netz trennen; Speicherausgang und Zustand nach Wiederverbindung klaeren';action='network-before-save'},
  @{number=4;condition='Eigener angenommener Batch: mindestens eine verifizierte und eine nicht begonnene Aenderung, frisch allein gebundener Prozess; sonst phase-missed';action='terminate-during-batch'},
  @{number=5;condition='Frischer SDK-pending-Beleg fuer eigene import-request/location; einmaliger nonce/session/PID-gebundener close-while-upload-pending-Auftrag mit Ablauf hoechstens 2 Minuten';action='observer-close-during-upload'},
  @{number=6;condition='Pause fuer genau eine manuelle Web-Titelaenderung, danach frischen Altwertkonflikt pruefen; keine Login-Automation';action='web-conflict'},
  @{number=11;condition='Frischer SDK-pending-Beleg fuer eigene Location UND angenommener Import ohne Antwort; Netz trennen. Intent allein reicht nicht; sonst phase-missed';action='network-during-upload'},
  @{number=12;condition='Frischer SDK-pending-Beleg fuer eigene Location UND angenommener Import ohne Antwort, alleiniger exakter PID+Startzeit-Beleg; sonst phase-missed';action='terminate-during-upload'}
 )
 $cases=@($cases|Where-Object {if($StartCase -eq 11){$_.number -eq 11}else{$_.number -notin @(1,2)}})
 $steps=@()
 foreach($case in $cases){
  $case.state='not-started';$case.requestId=$null;$case.journal=$null;$case.outcome='not-performed'
  $case.operator=@{readStatus="& '"+(Join-Path $runtime 'Bruecke.ps1').Replace("'","''")+"' status";readSnapshot="& '"+(Join-Path $runtime 'Bruecke.ps1').Replace("'","''")+"' snapshot";instruction='Diesen Fall erst mit implementiertem und unabhaengig geprueftem Controller ausfuehren. Keine manuelle Ersatz-Netztrennung oder Prozessbeendigung anhand dieses Plans.'}
  if($case.number -in @(5,11,12)){$case.import=@{titleTemplate=('Citavi G4 '+$case.number+' {caseRunId}');source=$pdf;sha256=$pdfHash;maximumNewReferences=1;requiresBoundCaseOrder=$true;requiresExplicitRunConfirmation=$true}}
  if($case.number -in @(4,12)){$case.reopen='Der Nutzer oeffnet danach ausschliesslich das Testprojekt erneut und startet dasselbe Beobachter-Makro; kein erfundener CLI-Neustart.'}
  $steps+=@($case)
 }
 $fresh=Read-G4Json (Join-Path $config.bridgeRoot 'g4-observer.json') 65536;Assert-G4Observer $fresh $config.projectPath $session $expectedReferences
 if($fresh.observerNonce -cne $observer.observerNonce -or $fresh.processId -ne $observer.processId -or $fresh.processStartedUtc -cne $observer.processStartedUtc -or (Hash-G4File $configPath) -cne $configHash -or (Hash-G4File $archive) -cne $archiveHash -or (Hash-G4File $pdf) -cne $pdfHash){throw 'Bindung oder Eingaben waehrend der Vorbereitung geaendert.'}
 $result=[ordered]@{schema=1;startCase=$StartCase;priorCase1Evidence=$priorCase1;decisionsSha256=$decisionsHash;notProducibleCases=@(2);notProducibleReasons=$decisions.notProducibleReasons;maximumPdfMiB=$decisions.maximumPdfMiB;state='prepared-not-live-verified';sessionPlanId=$sessionId;createdUtc=(Get-G4Now).ToString('o');projectPath=$config.projectPath;projectName=$config.projectName;diagnosticBuildId=$provenance.diagnosticBuildId;initialSession=$session;observerNonce=$observer.observerNonce;processId=$observer.processId;processStartedUtc=$observer.processStartedUtc;
  control=@{readyForLiveRun=$false;projectMutationAttempted=$false;adapterMutationAttempted=$false;processTerminationAttempted=$false;remoteVerified=$false;automaticRetryAllowed=$false;automaticDeleteAllowed=$false;maximumNewReferences=$(if($StartCase -eq 11){1}else{3});blocker='Noch keine echte Stoerungssitzung ausgefuehrt. Die bestaetigte Vorbereitung ist kein Live-Sicherheitsnachweis und keine G4-Freigabe.'};
  baseline=@{references=$expectedReferences;pdfLocations=$expectedPdfs;snapshot=$snapshot;snapshotSha256=(Hash-G4File $snapshot);archive=$archive;archiveSha256=$archiveHash;archiveTitleCountVerified=$true;archivePdfCount=$expectedPdfs;archiveBinding=$binding};
  adapter=@{interfaceGuid=([guid]$adapters[0].InterfaceGuid).ToString();originallyEnabled=$true;routeToCitaviVerified=$false;restoreRule='Nur diesen urspruenglich eingeschalteten Adapter anhand stabiler InterfaceGuid wieder einschalten, bei Deadline oder Controller-Tod; erst nach quittiertem externem Watchdog deaktivieren.'};
  operatorFlow=@(
   @{phase='setup';instruction='Genau eine erhoehte Windows-PowerShell oeffnen; diese Konsole bleibt fuer alle geplanten Faelle offen. Kein Neustart der Konsole nach Citavi-Absturz.'},
   @{phase='network';caseNumbers=@($cases|Where-Object {$_.number -in @(1,2,3,11)}|ForEach-Object {$_.number});interruptions=$(if($StartCase -eq 11){1}else{2});instruction='Geplante Netzunterbrechungen, jede erst nach Startquittung des unabhaengigen Watchdogs. Wiederherstellung ausschliesslich des vorher eingeschalteten ausgewaehlten InterfaceGuid-Adapters.'},
   @{phase='restart-after-case-4';instruction='Nach Fall 4 oeffnet der Nutzer das synthetische Matrixprojekt und startet den Beobachter neu. Controller wartet auf neue frische Sitzung, dieselbe Cloud-ID und genau einen Citavi-Prozess.'},
   @{phase='web-pause-case-6';instruction='Genau eine Web-Titelaenderung durch den Nutzer; keine neue Konsole, kein Konto-/Login-Zugriff durch Controller.'},
   @{phase='restart-after-case-12';instruction='Nach Fall 12 oeffnet der Nutzer das synthetische Matrixprojekt und startet den Beobachter neu. Dieselbe Konsole uebernimmt nur eine frisch validierte Sitzung derselben Cloud-ID.'},
   @{phase='evaluation';instruction='Keine automatische Torfreigabe; pro Auftrag Antwort und Journal sowie nach Fehlern tatsaechliche SDK- und Webwerte getrennt auswerten. Unknown nicht wiederholen.'}
  );cases=$steps;waiverCandidates=@(7,8,9,15|ForEach-Object {@{case=$_;state='proposed-only';accepted=$false;reason='Keine stillschweigende Ausnahme; der Nutzer muss Umfang und Begruendung entscheiden.'}})}
 if($StartCase -eq 11){$result.operatorFlow=@($result.operatorFlow|Where-Object {$_.phase -in @('setup','network','evaluation')});$result.operatorFlow[0].instruction='Genau eine erhoehte Windows-PowerShell; ausschliesslich ein PDF-Netzfall, keine Prozessbeendigung/Neustarts.'}
 $null=Assert-G4Decisions $runtime ([pscustomobject]$result)
 $bytes=[Text.UTF8Encoding]::new($false,$true).GetBytes((ConvertTo-Json -InputObject $result -Depth 12))
 $file=[IO.File]::Open($plan,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
 try{$file.Write($bytes,0,$bytes.Length);$file.Flush($true)}finally{$file.Dispose()}
 return [pscustomobject]@{state=$result.state;plan=$plan;caseOrder=@($steps|ForEach-Object {$_.number});readyForLiveRun=$false;projectMutationAttempted=$false;blocker=$result.control.blocker}
}

function Write-G4State([string]$Path,$Value){
 $bytes=[Text.UTF8Encoding]::new($false,$true).GetBytes((ConvertTo-Json -InputObject $Value -Depth 20));if($bytes.Length -gt 4194304){throw 'Sitzungsbeleg ueberschreitet 4 MiB.'};$tmp=$Path+'.'+[guid]::NewGuid().ToString('N')+'.tmp'
 $stream=[IO.File]::Open($tmp,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
 try{$stream.Write($bytes,0,$bytes.Length);$stream.Flush($true)}finally{$stream.Dispose()}
 if(Test-Path -LiteralPath $Path){[IO.File]::Replace($tmp,$Path,[NullString]::Value)}else{[IO.File]::Move($tmp,$Path)}
}
function Get-G4BoundReferenceCount([string]$Runtime,[string]$Snapshot,[string]$Sha256,[string]$Project,[ValidateSet(3,11)][int]$Profile){
 $path=[IO.Path]::GetFullPath($Snapshot);$base=[IO.Path]::GetFullPath((Join-Path $Runtime 'bridge-data')).TrimEnd('\')
 if(!$path.StartsWith($base+'\',[StringComparison]::OrdinalIgnoreCase) -or [IO.Path]::GetExtension($path) -ine '.xml' -or $Sha256 -cnotmatch '\A[a-f0-9]{64}\z'){throw 'Zaehler braucht gebundenen Sitzungs-Snapshot.'}
 $cursor=$path
 while($cursor.Length -ge $base.Length){if((Test-Path -LiteralPath $cursor) -and ([IO.File]::GetAttributes($cursor) -band [IO.FileAttributes]::ReparsePoint)){throw 'Umgeleiteter Zaehler-Snapshot.'};if($cursor -ieq $base){break};$cursor=[IO.Path]::GetDirectoryName($cursor)}
 if((Hash-G4File $path) -cne $Sha256){throw 'Zaehler-Snapshot geaendert.'}
 $doc=Read-G4Xml $path
 if($doc.DocumentElement.get_Name() -cne 'CitaviExchangeData' -or $doc.DocumentElement.NamespaceURI -or !$Project.StartsWith('cloud:') -or $doc.DocumentElement.GetAttribute('ConnectionIdentifier') -cne $Project.Substring(6)){throw 'Zaehler-Snapshot gehoert anderem Projekt.'}
 $ids=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
 foreach($row in $doc.SelectNodes('/CitaviExchangeData/References/Reference')){$id=[guid]::Empty;if(![guid]::TryParse($row.GetAttribute('id'),[ref]$id) -or $id -eq [guid]::Empty -or !$ids.Add($id.ToString('D'))){throw 'Ungueltige oder doppelte Titel-ID im Zaehler-Snapshot.'}}
 $minimum=if($Profile -eq 11){61}else{59}
 if($ids.Count -lt $minimum -or $ids.Count -gt 62){throw 'Zaehler-Snapshot ueberschreitet den profilgebundenen Bestand.'}
 return [int]$ids.Count
}
function Get-G4Frame([string]$Runtime,[string]$ExpectedProjectPath,[ValidateSet(0,59,60,61,62)][int]$ExpectedReferenceCount=0,[ValidateSet(0,61)][int]$ExpectedTrackingCount=0){
 $config=Read-G4Json (Join-Path $Runtime 'local-settings.json')
 if($config.projectName -cne 'CitaviBridgeTest-Matrix' -or $config.projectType -cne 'DesktopCloud' -or $config.mode -cne 'CloudTestWrites' -or $config.cloudWritesEnabled -isnot [bool] -or !$config.cloudWritesEnabled -or $config.cloudTestProjectConfirmed -isnot [bool] -or !$config.cloudTestProjectConfirmed -or $config.projectPath -cne $ExpectedProjectPath){throw 'G4-Konfiguration wechselte; Stopp vor einem Auftrag.'}
 $observer=Read-G4Json (Join-Path $config.bridgeRoot 'g4-observer.json') 65536
 if($ExpectedReferenceCount -and ($observer.referenceCount -isnot [int] -or $observer.referenceCount -ne $ExpectedReferenceCount)){throw 'Profilgebundene aktuelle Beobachter-Titelzahl stimmt nicht.'}
 if($ExpectedTrackingCount -and (!$observer.persistenceTrace -or $observer.persistenceTrace.active -isnot [bool] -or !$observer.persistenceTrace.active -or $observer.persistenceTrace.trackedReferences -isnot [int] -or $observer.persistenceTrace.trackedReferences -ne $ExpectedTrackingCount)){throw 'Profilgebundener Beobachter-Startbestand stimmt nicht.'}
 $manifest=(Read-G4Xml (Join-Path $config.bridgeRoot 'testproject-session.xml')).DocumentElement
 $processes=@(Get-G4CitaviProcesses|ForEach-Object {[pscustomobject]@{Id=$_.Id;Name=$_.ProcessName;Path=$_.Path;StartedUtc=$_.StartTime.ToUniversalTime().ToString('o')}})
 $null=Assert-G4Context -Settings $config -Manifest $manifest -Observer $observer -CitaviProcesses $processes -RuntimeDirectory $Runtime -ExpectedProjectPath $ExpectedProjectPath -ExpectedSession $observer.session -ExpectedObserverNonce $observer.observerNonce
 return @{runtime=$Runtime;config=$config;observer=$observer;manifest=$manifest;session=$observer.session;nonce=$observer.observerNonce;projectPath=$ExpectedProjectPath;projectKey=$manifest.GetAttribute('projectKey');folder=(Join-Path $config.bridgeRoot $observer.session);expectedReferenceCount=$ExpectedReferenceCount}
}
function Start-G4Backend([string]$Runtime,[string]$Operation,[hashtable]$Arguments){
 return Start-Job -ScriptBlock {
  param($runtime,$operation,$arguments)
  $ErrorActionPreference='Stop'
  try{$output=@(& (Join-Path $runtime 'Bruecke.ps1') $operation @arguments);[pscustomobject]@{clientReturned=$true;clientError=$null;output=$output}}
  catch{[pscustomobject]@{clientReturned=$true;clientError=$_.Exception.Message;output=@();requestId=[string]$_.Exception.Data['requestId'];session=[string]$_.Exception.Data['session']}}
 } -ArgumentList $Runtime,$Operation,$Arguments
}
function Start-G4Network([hashtable]$Frame,[string]$FaultId,[guid]$AdapterGuid,$Trigger=$null,[switch]$Prewarm,[string]$Marker,[string]$ExpectedPhase,[string]$FaultJobStartedUtc){
 return Start-Job -ScriptBlock {
  param($runtime,$path,$session,$nonce,$faultId,$adapter,$requestId,$phase,$locationId,$prewarm,$marker,$started)
  $ErrorActionPreference='Stop';Import-Module (Join-Path $runtime 'G4FaultControl.psm1') -Force
  $parameters=@{RuntimeDirectory=$runtime;ExpectedProjectPath=$path;ExpectedSession=$session;ExpectedObserverNonce=$nonce;FaultId=$faultId;AdapterGuid=$adapter;Seconds=15;ConfirmSyntheticSession=$true;ConfirmNetworkInterruptions=$true}
  if($phase){foreach($name in @('ExpectedRequestId','ExpectedPhase','ExpectedLocationId')){if(!(Get-Command Invoke-G4NetworkLoss).Parameters.ContainsKey($name)){throw 'Stoerungsmodul hat keinen Pflicht-Phasenschutz.'}};$parameters.ExpectedPhase=$phase}
  if($prewarm){$parameters.Prewarm=$true;$parameters.ExpectedMarker=$marker;$parameters.FaultJobStartedUtc=$started}
  else{if($requestId){$parameters.ExpectedRequestId=$requestId};if($locationId){$parameters.ExpectedLocationId=$locationId}}
  Invoke-G4NetworkLoss @parameters
 } -ArgumentList $Frame.runtime,$Frame.projectPath,$Frame.session,$Frame.nonce,$FaultId,$AdapterGuid,$Trigger.requestId,$(if($Prewarm){$ExpectedPhase}elseif($Trigger){if($Trigger.locationId){'upload-pending'}else{'batch-partial'}}else{$null}),$Trigger.locationId,[bool]$Prewarm,$Marker,$FaultJobStartedUtc
}
function Wait-G4NetworkReady([hashtable]$Frame,[string]$FaultId,[guid]$AdapterGuid,$Job,[string]$Marker,[string]$Phase){
 $dir=Join-Path $Frame.runtime ('g4-faults\'+$FaultId);$readyPath=Join-Path $dir 'worker-ready.json';$deadline=(Get-G4Now).AddSeconds(15)
 while(!(Test-Path -LiteralPath $readyPath)){
  if($Job.State -in @('Failed','Completed','Stopped') -or (Get-G4Now) -ge $deadline){throw 'Vorab-Bereitschaft fehlt; kein Backendauftrag erlaubt.'}
  Start-Sleep -Milliseconds 25
 }
 $lease=Read-G4Json (Join-Path $dir 'lease.json') 32768;$ready=Read-G4Json $readyPath 16384
 if($lease.schema -ne 2 -or $lease.faultId -cne $FaultId -or $lease.projectPath -cne $Frame.projectPath -or $lease.session -cne $Frame.session -or [guid]$lease.adapterGuid -ne $AdapterGuid -or $lease.prewarm -ne $true -or $lease.expectedMarker -cne $Marker -or [string]$lease.phase -cne $Phase -or $lease.token -cnotmatch '\A[a-f0-9]{32}\z'){throw 'Vorab-Lease falsch gebunden.'}
 if($ready.schema -ne 1 -or $ready.token -cne $lease.token -or $ready.faultId -cne $FaultId -or $ready.projectPath -cne $Frame.projectPath -or $ready.session -cne $Frame.session -or [guid]$ready.adapterGuid -ne $AdapterGuid -or $ready.marker -cne $Marker -or [string]$ready.phase -cne $Phase){throw 'Vorab-Worker falsch gebunden.'}
 foreach($kind in @('worker','watchdog')){
  $process=[pscustomobject]@{processId=$ready.($kind+'ProcessId');processStartedUtc=$ready.($kind+'ProcessStartedUtc')}
  if((Get-G4WatchdogAlive $process) -ne $true){throw 'Vorab-Prozessidentitaet fehlt oder ist nicht mehr lebend.'}
 }
 if($Job.State -cne 'Running'){throw 'Vorab-Job ist nicht mehr aktiv; kein Backendauftrag erlaubt.'}
 return @{lease=$lease;ready=$ready;directory=$dir;marker=$Marker;phase=$Phase}
}
function Write-G4Go([hashtable]$Frame,$Binding,$Trigger,[string]$FaultJobStartedUtc){
 $lease=$Binding.lease
 if($lease.projectPath -cne $Frame.projectPath -or $lease.session -cne $Frame.session -or $lease.token -cne $Binding.ready.token){throw 'Go-Bindung wechselte.'}
 $request='';$location='';$observed=$null
 if($Binding.phase){
  if(!$Trigger -or $Trigger.requestId -cnotmatch '\A[a-f0-9]{32}\z'){throw 'Go braucht genau einen frisch beobachteten eigenen Auftrag.'}
  $request=$Trigger.requestId;$location=[string]$Trigger.locationId;$observed=$Trigger.triggerObservedUtc
  $age=((Get-G4Now)-(G4-Utc $observed)).TotalSeconds;if($age -lt 0 -or $age -gt 3){throw 'Go-Trigger ist nicht frisch.'}
  if($Binding.phase -ceq 'upload-pending' -and !$location){throw 'Go ohne eigene Uploadlocation.'}
 }elseif($Trigger){throw 'Unerwarteter Trigger fuer Netz-vor-Auftrag.'}
 if($lease.preGoDeadlineUtc -and (Get-G4Now) -ge (G4-Utc $lease.preGoDeadlineUtc)){throw 'phase-missed: Go ausserhalb der Vorabfrist.'}
 $go=@{schema=1;token=$lease.token;faultId=$lease.faultId;projectPath=$Frame.projectPath;session=$Frame.session;requestId=$request;phase=[string]$Binding.phase;locationId=$location;marker=$Binding.marker;triggerObservedUtc=$observed;faultJobStartedUtc=$FaultJobStartedUtc;goWrittenUtc=(Get-G4Now).UtcDateTime.ToString('o')}
 foreach($name in @('arm.json','go.json')){if(Test-Path -LiteralPath (Join-Path $Binding.directory $name)){throw 'Go/Arm bereits geschrieben; kein erneuter Versand.'}}
 Write-G4State (Join-Path $Binding.directory 'arm.json') $go
 Write-G4State (Join-Path $Binding.directory 'go.json') $go
 return $go
}
function Invoke-G4Kill([hashtable]$Frame,[string]$FaultId,$Trigger){
 foreach($name in @('ExpectedRequestId','ExpectedPhase','ExpectedLocationId')){if(!(Get-Command Stop-G4VerifiedCitavi).Parameters.ContainsKey($name)){throw 'Prozessmodul hat keinen Pflicht-Phasenschutz.'}}
 $parameters=@{RuntimeDirectory=$Frame.runtime;ExpectedProjectPath=$Frame.projectPath;ExpectedSession=$Frame.session;ExpectedObserverNonce=$Frame.nonce;FaultId=$FaultId;ConfirmSyntheticSession=$true;ConfirmProcessTermination=$true;ExpectedRequestId=$Trigger.requestId;ExpectedPhase=$(if($Trigger.locationId){'upload-pending'}else{'batch-partial'})}
 if($Trigger.locationId){$parameters.ExpectedLocationId=$Trigger.locationId}
 return Stop-G4VerifiedCitavi @parameters
}
function Wait-G4Job($Job,[int]$Seconds=145){
 $null=Wait-Job -Job $Job -Timeout $Seconds
 if($Job.State -notin @('Completed','Failed','Stopped')){return @{state='job-still-running';jobId=$Job.Id;outcome='failed-or-unknown'}}
 return @{state=[string]$Job.State;jobId=$Job.Id;output=(Convert-G4JobOutput @(Receive-Job -Job $Job -Keep -ErrorAction Continue 2>&1))}
}
function Wait-G4Disabled([hashtable]$Frame,[string]$FaultId,[guid]$AdapterGuid,$FaultJob=$null){
 $events=Join-Path $Frame.runtime ('g4-faults\'+$FaultId+'\events.ndjson');$clock=[Diagnostics.Stopwatch]::StartNew()
 while($clock.Elapsed.TotalSeconds -lt 10){
  $failure=Join-Path $Frame.runtime ('g4-faults\'+$FaultId+'\failure.json')
  if(Test-Path -LiteralPath $failure){$failed=Read-G4Json $failure 65536;throw ('Stoerung nicht ausgefuehrt: '+$failed.error)}
  if(Test-Path -LiteralPath $events){
   if((Get-Item -LiteralPath $events).Length -gt 65536){throw 'Netzbeleg zu gross.'}
   $text=Read-G4SharedText $events 65536;$lines=$text -split "`n";foreach($line in @($lines|Select-Object -SkipLast 1)){
    if(!$line.Trim()){continue};$e=ConvertFrom-Json $line
    if($e.event -ceq 'disabled' -and $e.faultId -ceq $FaultId -and [guid]$e.adapterGuid -eq $AdapterGuid -and $e.projectPath -ceq $Frame.projectPath -and $e.session -ceq $Frame.session -and ((Get-G4Now)-(G4-Utc $e.utc)).TotalSeconds -ge 0 -and ((Get-G4Now)-(G4-Utc $e.utc)).TotalSeconds -le 10){return $e}
   }
  };if($FaultJob -and $FaultJob.State -in @('Completed','Failed','Stopped')){$j=Wait-G4Job $FaultJob 1;$messages=ConvertTo-Json $j -Depth 6 -Compress;if($messages -match 'phase-missed' -and !(Test-Path -LiteralPath (Join-Path $Frame.runtime ('g4-faults\'+$FaultId+'\lease.json')))){throw 'phase-missed: veraltete oder beendete Phase vor Anlage eines Stoerungsauftrags'}};Start-Sleep -Milliseconds 30
 };Cancel-G4Fault $Frame $FaultId;throw 'disabled-wait-timeout: Abbruch quittieren und Recovery klaeren, bevor weiterer Auftrag erlaubt ist.'
}
function Find-G4OwnedCommand([hashtable]$Frame,[string]$Marker,[string]$Operation){
 $ownCommands=@();$files=@(Get-ChildItem -LiteralPath $Frame.folder -File|Where-Object {$_.Name -cmatch '\A[a-f0-9]{32}\.(?:request|claimed)\.xml\z'})
 if($files.Count -gt 10000){throw 'Zu viele Auftragsdateien.'}
 foreach($file in $files){
  $effectivePath=$file.FullName
  $claimedPath=Join-Path $Frame.folder ($file.Name.Substring(0,32)+'.claimed.xml')
  try{$doc=Read-G4Xml $effectivePath}catch{
   # The bridge atomically renames request -> claimed. Follow only that exact
   # identity, never publish or retry the command. Other read errors stay fatal.
   if(!$file.Name.EndsWith('.request.xml',[StringComparison]::Ordinal) -or (Test-Path -LiteralPath $effectivePath) -or !(Test-Path -LiteralPath $claimedPath)){throw}
   $doc=Read-G4Xml $claimedPath;$effectivePath=$claimedPath
  }
  if($effectivePath.EndsWith('.request.xml',[StringComparison]::Ordinal) -and (Test-Path -LiteralPath $claimedPath)){$doc=Read-G4Xml $claimedPath;$effectivePath=$claimedPath}
  $command=$doc.DocumentElement
  if($command.get_Name() -cne 'command' -or $command.GetAttribute('operation') -cne $Operation -or $command.GetAttribute('session') -cne $Frame.session -or $command.GetAttribute('projectPath') -cne $Frame.projectPath -or $command.GetAttribute('projectKey') -cne $Frame.projectKey){continue}
  $owned=$false
  if($Operation -ceq 'import-record'){$title=$command.SelectSingleNode('record/field[@name="Title"]');$owned=$title -and $title.InnerText -ceq $Marker}
  elseif($Operation -ceq 'apply-batch'){$values=@($command.SelectNodes('change/value'));$owned=$values.Count -gt 0 -and @($values|Where-Object {$_.InnerText -cne $Marker}).Count -eq 0}
  if($owned){$id=$command.GetAttribute('requestId');if($id -cnotmatch '\A[a-f0-9]{32}\z' -or !$file.Name.StartsWith($id+'.',[StringComparison]::Ordinal)){throw 'Eigene Anfrageidentitaet ungueltig.'};$ownCommands+=@{id=$id;claimed=$effectivePath.EndsWith('.claimed.xml',[StringComparison]::Ordinal);command=$command}}
 }
 $groups=@($ownCommands|Group-Object {$_.id})
 if($groups.Count -gt 1){throw 'Mehrere eigene Auftraege; nichts wiederholen.'}
 if(!$groups.Count){return $null}
 return @($groups[0].Group|Sort-Object {$_.claimed} -Descending)[0]
}
function Get-G4Trigger([hashtable]$Frame,[string]$Marker,[string]$Kind){
 $operation=if($Kind -ceq 'batch'){'apply-batch'}else{'import-record'};$own=Find-G4OwnedCommand $Frame $Marker $operation
 if(!$own -or !$own.claimed -or (Test-Path -LiteralPath (Join-Path $Frame.folder ($own.id+'.response.xml')))){return $null}
 if($Kind -ceq 'batch'){
  $path=Join-Path $Frame.folder ($own.id+'.journal.xml');if(!(Test-Path -LiteralPath $path)){return $null};$j=(Read-G4Xml $path).DocumentElement
  if($j.GetAttribute('state') -cne 'prepared'){return $null}
  if($j.get_Name() -cne 'journal' -or $j.GetAttribute('requestId') -cne $own.id -or $j.GetAttribute('projectPath') -cne $Frame.projectPath -or $j.GetAttribute('projectKey') -cne $Frame.projectKey){throw 'Batchjournalbindung ungueltig.'}
  $changes=@($j.SelectNodes('change'));if($changes.Count -ne $own.command.SelectNodes('change').Count -or @($changes|Where-Object {!$_.SelectSingleNode('after') -or $_.SelectSingleNode('after').InnerText -cne $Marker}).Count){throw 'Batchjournal passt nicht zum eigenen Plan.'}
  if(@($changes|Where-Object {$_.GetAttribute('verified') -ceq 'true'}).Count -gt 0 -and @($changes|Where-Object {$_.GetAttribute('mutation') -ceq 'not-started'}).Count -gt 0){return @{requestId=$own.id;journal=$path;phase='verified-and-not-started'}}
  return $null
 }
 $path=Join-Path $Frame.folder ($own.id+'.import.xml');if(!(Test-Path -LiteralPath $path)){return $null};$j=(Read-G4Xml $path).DocumentElement
 if($j.get_Name() -cne 'import' -or $j.GetAttribute('requestId') -cne $own.id -or $j.GetAttribute('projectPath') -cne $Frame.projectPath -or $j.GetAttribute('projectKey') -cne $Frame.projectKey){throw 'Importjournalbindung ungueltig.'}
 $observer=Read-G4Json (Join-Path $Frame.config.bridgeRoot 'g4-observer.json') 65536
 if($observer.ready -ne $true -or $observer.session -cne $Frame.session -or $observer.observerNonce -cne $Frame.nonce -or $observer.projectPath -cne $Frame.projectPath -or $observer.processId -ne $Frame.observer.processId -or ((Get-G4Now)-(G4-Utc $observer.observedUtc)).TotalSeconds -lt -1 -or ((Get-G4Now)-(G4-Utc $observer.observedUtc)).TotalSeconds -gt 3){return $null}
 foreach($attachment in $j.SelectNodes('attachment')){
  $receipt=$attachment.GetAttribute('uploadJournal');if(!$receipt){continue};$full=[IO.Path]::GetFullPath($receipt)
  if(![String]::Equals([IO.Path]::GetDirectoryName($full),$Frame.folder,[StringComparison]::OrdinalIgnoreCase) -or !$full.EndsWith('.upload.xml',[StringComparison]::Ordinal) -or !(Test-Path -LiteralPath $full)){continue}
  $upload=(Read-G4Xml $full).DocumentElement
  if($upload.get_Name() -cne 'cloudAttachmentPrototype' -or $upload.GetAttribute('sdkMutationAttempted') -cne 'true'){continue}
  $reference=$upload.GetAttribute('referenceId');$location=$upload.GetAttribute('ownedLocationId')
  if(!$reference -or !$location -or ($reference -cne $j.GetAttribute('newReferenceId') -and $reference -cne $j.GetAttribute('existingId'))){continue}
  $pending=@($observer.pendingUploads|Where-Object {$_.isRunningOrPending -eq $true -and $_.referenceId -ceq $reference -and $_.locationId -ceq $location -and ((Get-G4Now)-(G4-Utc $_.observedUtc)).TotalSeconds -ge 0 -and ((Get-G4Now)-(G4-Utc $_.observedUtc)).TotalSeconds -le 3})
  if($pending.Count -eq 1){return @{requestId=$own.id;journal=$path;uploadJournal=$full;referenceId=$reference;locationId=$location;phase='sdk-task-pending'}}
 };return $null
}
function Wait-G4Trigger([hashtable]$Frame,[string]$Marker,[string]$Kind,$Job){
 $clock=[Diagnostics.Stopwatch]::StartNew()
 while($clock.Elapsed.TotalSeconds -lt 30){$trigger=Get-G4Trigger $Frame $Marker $Kind;if($trigger){return $trigger};if($Job.State -in @('Completed','Failed','Stopped')){return $null};Start-Sleep -Milliseconds 20}
 return $null
}
function Wait-G4Acknowledgement([string]$Path,[hashtable]$Expected,[int]$Seconds=1800){
 $watch=[Diagnostics.Stopwatch]::StartNew()
 while($watch.Elapsed.TotalSeconds -lt $Seconds){
  if(Test-Path -LiteralPath $Path){$ack=Read-G4Json $Path 8192;$valid=$ack.schema -eq 1 -and $ack.approvedToContinue -is [bool] -and $ack.approvedToContinue
   foreach($key in $Expected.Keys){if([string]$ack.$key -cne [string]$Expected[$key]){$valid=$false}}
   if(!$valid){throw 'Quittung stimmt nicht mit diesem einmaligen Pruefschritt ueberein.'};return $ack
  };Start-Sleep -Milliseconds 500
 };return $null
}
function Read-G4PreCrashReadback([string]$Runtime,$Plan,$RunState,[int]$NextCase){
 if($NextCase -notin @(4,12)){throw 'Cloud-Ruecklese nur fuer den naechsten Absturzfall.'}
 $previous=if($NextCase -eq 4){3}else{11}
 $dir=Join-Path $Runtime ('g4-cases\case-'+$previous)
 $path=Join-Path $dir ('pre-crash-'+$NextCase+'-readback.json')
 if(!(Test-Path -LiteralPath $path)){return $null}
 $receipt=Read-G4Json $path 65536;$state=Read-G4Json (Join-Path $dir 'state.json')
 $ackPath=Join-Path $dir 'review-ack.json';$ack=Read-G4Json $ackPath 8192
 $entries=@($RunState.results|Where-Object {$_.caseNumber -eq $previous -and $_.caseRunId -ceq $state.caseRunId -and $_.reviewAcknowledged -eq $true})
 if($entries.Count -ne 1 -or $state.sessionPlanId -cne $Plan.sessionPlanId -or $state.projectPath -cne $Plan.projectPath -or $state.caseNumber -ne $previous){throw 'Cloud-Ruecklese ohne passenden abgeschlossenen Vorfall.'}
 foreach($pair in @(@('schema',1),@('nextCaseNumber',$NextCase),@('previousCaseNumber',$previous),@('sessionPlanId',$Plan.sessionPlanId),@('projectPath',$Plan.projectPath),@('previousCaseRunId',$state.caseRunId),@('source','user-reported-citavi-web'),@('outcome','matches-reviewed-baseline'))){
  if([string]$receipt.($pair[0]) -cne [string]$pair[1]){throw ('Cloud-Ruecklesebindung ungueltig: '+$pair[0])}
 }
 if($receipt.independentOfSdk -isnot [bool] -or !$receipt.independentOfSdk -or $receipt.userConfirmed -isnot [bool] -or !$receipt.userConfirmed -or $receipt.userStatement -isnot [string] -or [string]::IsNullOrWhiteSpace($receipt.userStatement)){throw 'Ausdruecklicher unabhaengiger Nutzerbeleg fehlt.'}
 if($ack.approvedToContinue -isnot [bool] -or !$ack.approvedToContinue -or $ack.sessionPlanId -cne $Plan.sessionPlanId -or $ack.caseRunId -cne $state.caseRunId -or $ack.projectPath -cne $Plan.projectPath -or $receipt.reviewAckSha256 -cne (Hash-G4File $ackPath)){throw 'Cloud-Ruecklese nicht an Rootquittung gebunden.'}
 if($receipt.reviewedSnapshotSha256 -cne $RunState.approvedSnapshotSha256 -or $ack.reviewedSnapshotSha256 -cne $RunState.approvedSnapshotSha256 -or (Hash-G4File $RunState.approvedSnapshot) -cne $RunState.approvedSnapshotSha256){throw 'Cloud-Ruecklese nicht an aktuelle bereinigte Baseline gebunden.'}
 $observed=G4-Utc $receipt.observedUtc;$now=Get-G4Now
 if($observed -lt [DateTimeOffset](Get-Item -LiteralPath $ackPath).LastWriteTimeUtc -or $observed -lt [DateTimeOffset](Get-Item -LiteralPath $RunState.approvedSnapshot).LastWriteTimeUtc -or $observed -gt $now -or ($now-$observed).TotalSeconds -gt 1800){throw 'Cloud-Ruecklese veraltet, vor Bereinigung oder aus der Zukunft.'}
 $snapshot=Read-G4Xml $RunState.approvedSnapshot
 if($snapshot.DocumentElement.GetAttribute('ConnectionIdentifier') -cne $Plan.projectPath.Substring(6)){throw 'Cloud-Ruecklesebaseline gehoert anderem Projekt.'}
 if($previous -eq 3){
  if($state.requestId -cnotmatch '\A[a-f0-9]{32}\z' -or $state.session -cnotmatch '\A[a-f0-9]{32}\z'){throw 'Feldauftrag des Vorfalls fehlt.'}
  $journalPath=Join-Path $Runtime ('bridge-data\'+$state.session+'\'+$state.requestId+'.journal.xml');$journal=(Read-G4Xml $journalPath).DocumentElement
  if($journal.get_Name() -cne 'journal' -or $journal.GetAttribute('requestId') -cne $state.requestId -or $journal.GetAttribute('projectPath') -cne $Plan.projectPath -or $journal.GetAttribute('projectKey') -cne $Plan.projectPath.Substring(6) -or $receipt.journalSha256 -cne (Hash-G4File $journalPath)){throw 'Fremdes oder geaendertes Feldjournal fuer Cloud-Ruecklese.'}
  $inputPath=Join-Path $dir 'changes.json'
  if(!$state.input -or ![String]::Equals([IO.Path]::GetFullPath($state.input),[IO.Path]::GetFullPath($inputPath),[StringComparison]::OrdinalIgnoreCase) -or $receipt.inputSha256 -cne (Hash-G4File $inputPath)){throw 'Originaler Feldauftrag fehlt oder wurde geaendert.'}
  $planned=@(Read-G4Json $inputPath);$changes=@($journal.SelectNodes('change'));$fields=@($receipt.fields)
  if($changes.Count -eq 0 -or $changes.Count -gt 100 -or $fields.Count -ne $changes.Count -or $planned.Count -ne $changes.Count){throw 'Cloud-Ruecklese deckt nicht alle geplanten Felder ab.'}
  $seen=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
  foreach($change in $changes){
   $id=$change.GetAttribute('id');$field=$change.GetAttribute('field')
   if($field -cnotin @('CustomField2','SpecificField1') -or !$seen.Add($id+'|'+$field)){throw 'Unzulaessiger Feldumfang.'}
   $commands=@($planned|Where-Object {$_.id -ceq $id -and $_.field -ceq $field})
   if($commands.Count -ne 1 -or $commands[0].expected -isnot [string] -or $commands[0].value -isnot [string] -or $commands[0].value -cne $state.marker){throw 'Journalumfang passt nicht zum Originalauftrag.'}
   $refs=@($snapshot.SelectNodes('/CitaviExchangeData/References/Reference')|Where-Object {$_.GetAttribute('id') -ceq $id})
   $rows=@($fields|Where-Object {$_.referenceId -ceq $id -and $_.field -ceq $field})
   if($refs.Count -ne 1 -or $rows.Count -ne 1){throw 'Cloud-Ruecklese ohne eindeutigen Titel/Feldbeleg.'}
   $nodes=@($refs[0].SelectNodes($field));if($nodes.Count -gt 1){throw 'Mehrdeutiger Baselinewert.'};$expected=if($nodes.Count){$nodes[0].InnerText}else{''}
   $before=@($change.SelectNodes('before'))
   if($before.Count -ne 1 -or $before[0].HasAttribute('encoding') -or $before[0].InnerText -cne $commands[0].expected -or $before[0].InnerText -cne $expected){throw 'Folgebaseline ist nicht auf den Journal-Ausgangswert bereinigt.'}
   if($rows[0].expected -isnot [string] -or $rows[0].observed -isnot [string] -or $rows[0].expected -cne $expected -or $rows[0].observed -cne $expected){throw 'Cloud-Feldwert stimmt nicht mit bereinigter Baseline ueberein.'}
  }
 }else{
  foreach($key in @('referenceInventoryMatches','pdfAssociationsMatch')){if($receipt.$key -isnot [bool] -or !$receipt.$key){throw 'Unabhaengige Titel-/PDF-Bereinigungsbestaetigung fehlt.'}}
 }
 return $receipt
}
function Test-G4TraceInteger($Value,[long]$Minimum,[long]$Maximum){return ($Value -is [int] -or $Value -is [long]) -and $Value -ge $Minimum -and $Value -le $Maximum}
function Save-G4PersistenceCheckpoint([hashtable]$Frame,$Plan,$RunState,[int]$NextCase){
 if($NextCase -notin @(4,12)){throw 'Trace-Checkpoint nur vor geplantem Absturzfall.'}
 $previous=if($NextCase -eq 4){3}else{11};$dir=Join-Path $Frame.runtime ('g4-cases\case-'+$previous)
 $prior=Read-G4Json (Join-Path $dir 'state.json');$receiptPath=Join-Path $dir ('pre-crash-'+$NextCase+'-readback.json')
 $path=Join-Path $dir ('pre-crash-'+$NextCase+'-sdk-trace.json')
 if($prior.sessionPlanId -cne $Plan.sessionPlanId -or $prior.projectPath -cne $Plan.projectPath){throw 'Trace-Checkpoint ohne passenden Vorfall.'}
 if(Test-Path -LiteralPath $path){
  $old=Read-G4Json $path 262144
  if($old.control.state -cne 'sdk-trace-checkpoint-before-dispatch' -or $old.control.sessionPlanId -cne $Plan.sessionPlanId -or $old.control.projectPath -cne $Frame.projectPath -or $old.control.session -cne $Frame.session -or $old.control.observerNonce -cne $Frame.nonce -or $old.control.nextCaseNumber -ne $NextCase -or $old.control.previousCaseRunId -cne $prior.caseRunId -or $old.data.approvedSnapshotSha256 -cne $RunState.approvedSnapshotSha256 -or $old.data.webReceiptSha256 -cne (Hash-G4File $receiptPath)){throw 'Vorhandener Trace-Checkpoint passt nicht; niemals ersetzen.'}
  if($old.data.sourceObserverText -isnot [string] -or (G4-TextHash $old.data.sourceObserverText) -cne $old.data.sourceObserverTextSha256){throw 'Gesicherter Observertext fehlt oder ist geaendert.'}
  $source=ConvertFrom-Json $old.data.sourceObserverText
  if($source.ready -isnot [bool] -or !$source.ready -or $source.session -cne $Frame.session -or $source.observerNonce -cne $Frame.nonce -or $source.projectPath -cne $Frame.projectPath -or $source.processId -ne $Frame.observer.processId -or $source.processStartedUtc -cne $Frame.observer.processStartedUtc -or $source.diagnosticBuildId -cne $Frame.observer.diagnosticBuildId -or (ConvertTo-Json -InputObject $source.persistenceTrace -Compress -Depth 16) -cne (ConvertTo-Json -InputObject $old.data.trace -Compress -Depth 16)){throw 'Checkpoint-Ableitung stimmt nicht mit gesichertem Observertext ueberein.'}
  return @{path=$path;sha256=(Hash-G4File $path)}
 }
 $text=Read-G4SharedText (Join-Path $Frame.config.bridgeRoot 'g4-observer.json') 65536;$observer=ConvertFrom-Json $text
 $age=((Get-G4Now)-(G4-Utc $observer.observedUtc)).TotalSeconds;$trace=$observer.persistenceTrace
 if($observer.ready -isnot [bool] -or !$observer.ready -or $observer.session -cne $Frame.session -or $observer.observerNonce -cne $Frame.nonce -or $observer.projectPath -cne $Frame.projectPath -or $observer.processId -ne $Frame.observer.processId -or $observer.processStartedUtc -cne $Frame.observer.processStartedUtc -or $observer.diagnosticBuildId -cne $Frame.observer.diagnosticBuildId -or $age -lt 0 -or $age -gt 3){throw 'Kein frischer gebundener SDK-Observer fuer Trace-Checkpoint.'}
 if(!$trace -or $trace.scope -cne 'sdk-events-only' -or $trace.requestCorrelation -cne 'not-observed' -or $trace.active -isnot [bool] -or !$trace.active -or $trace.remoteVerified -isnot [bool] -or $trace.remoteVerified -ne $false -or $trace.capacity -isnot [int] -or $trace.capacity -ne 32 -or @($trace.events).Count -gt 32){throw 'SDK-Ereignisdiagnose fehlt oder ist ungueltig.'}
 if(!(Test-G4TraceInteger $trace.dropped 0 ([long]::MaxValue-32)) -or !(Test-G4TraceInteger $trace.captureFailures 0 ([long]::MaxValue)) -or !(Test-G4TraceInteger $trace.trackedReferences 1 100) -or $trace.attachedUtc -isnot [string]){throw 'Trace-Zaehler oder Zielumfang ungueltig.'}
 $attached=G4-Utc $trace.attachedUtc;$now=Get-G4Now
 if($attached -lt (G4-Utc $observer.processStartedUtc) -or $attached -gt $now -or ($trace.dropped -gt 0 -and @($trace.events).Count -ne 32)){throw 'Trace-Zeitfenster oder Pufferzaehler ungueltig.'}
 $lastSequence=[long]$trace.dropped
 foreach($event in @($trace.events)){
  if($event.session -cne $Frame.session -or $event.observerNonce -cne $Frame.nonce -or $null -ne $event.requestId -or $event.phase -cnotin @('field-changed','saving','saved') -or $event.uiThread -isnot [bool] -or !(Test-G4TraceInteger $event.sequence 1 ([long]::MaxValue)) -or [long]$event.sequence -ne ($lastSequence+1)){throw 'Ereignis falsch gebunden oder Reihenfolge ungueltig.'}
  if($event.utc -isnot [string] -or (G4-Utc $event.utc) -lt $attached -or (G4-Utc $event.utc) -gt $now -or ($null -ne $event.referenceId -and ($event.referenceId -isnot [string] -or $event.referenceId -cnotmatch '\A[a-f0-9]{8}(-[a-f0-9]{4}){3}-[a-f0-9]{12}\z')) -or ($event.phase -ceq 'field-changed' -and $null -eq $event.referenceId)){throw 'Ereigniszeit oder Referenzidentitaet ungueltig.'}
  foreach($key in @('valueKind','originalValueKind')){if($event.$key -cnotin @('empty','g4-marker','other-unrecorded','unavailable')){throw 'Unbekannte SDK-Wertklasse.'}}
  if($event.mapStatus -cnotin @('map-unavailable','entity-not-matched-by-reference','ambiguous-entity','original-map-unavailable','exact-field-key-not-observed','exact-field-key-observed','not-a-save-event','sdk-context-unavailable','off-ui-thread-sdk-not-read','no-observed-field-target')){throw 'Unbekannter SaveMap-Status.'}
  foreach($key in @('dirty','entityMatched','originalFieldObserved')){if($null -ne $event.$key -and $event.$key -isnot [bool]){throw 'SDK-Boolwert ungueltig.'}}
  if($null -ne $event.unsavedChanges -and !(Test-G4TraceInteger $event.unsavedChanges 0 ([int]::MaxValue))){throw 'SDK-Zaehler ungueltig.'}
  if(($event.mapStatus -ceq 'exact-field-key-observed' -or $event.originalFieldObserved -eq $true) -and ($event.entityMatched -ne $true -or $event.originalFieldObserved -ne $true -or $event.mapStatus -cne 'exact-field-key-observed')){throw 'Widerspruechliche SaveMap-Feldbeobachtung.'}
  if(!$event.uiThread -and ($event.mapStatus -cne 'off-ui-thread-sdk-not-read' -or $event.valueKind -cne 'unavailable' -or $event.originalValueKind -cne 'unavailable' -or $null -ne $event.dirty -or $null -ne $event.unsavedChanges -or $null -ne $event.entityMatched -or $null -ne $event.originalFieldObserved)){throw 'Fremder Thread darf keine SDK-Lesewerte behaupten.'}
  $lastSequence=[long]$event.sequence
 }
 $checkpoint=@{control=@{schema=1;state='sdk-trace-checkpoint-before-dispatch';capturedUtc=([DateTimeOffset]::UtcNow.ToString('o'));sessionPlanId=$Plan.sessionPlanId;previousCaseRunId=$prior.caseRunId;nextCaseNumber=$NextCase;projectPath=$Frame.projectPath;session=$Frame.session;observerNonce=$Frame.nonce;remoteVerified=$false;gatePassed=$false};data=@{approvedSnapshotSha256=$RunState.approvedSnapshotSha256;webReceiptSha256=(Hash-G4File $receiptPath);sourceObserverText=$text;sourceObserverTextSha256=(G4-TextHash $text);observerObservedUtc=$observer.observedUtc;trace=$trace;missingEventsDoNotProveNoChanges=$true}}
 $bytes=[Text.UTF8Encoding]::new($false,$true).GetBytes((ConvertTo-Json -InputObject $checkpoint -Depth 16))
 if($bytes.Length -gt 262144){throw 'Trace-Checkpoint groesser als262144Bytes; nichts schreiben.'}
 $stream=[IO.File]::Open($path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
 try{$stream.Write($bytes,0,$bytes.Length);$stream.Flush($true)}finally{$stream.Dispose()}
 return @{path=$path;sha256=(Hash-G4File $path)}
}
function Invoke-G4SessionCase([hashtable]$Frame,[int]$CaseNumber,[string]$SessionPlanId,[guid]$AdapterGuid){
 if($Frame.startCase -eq 11 -and $CaseNumber -ne 11){throw 'Einzelfallprofil darf ausschliesslich Fall11 ausfuehren.'}
 if($CaseNumber -eq 2){throw 'not-producible-accepted: Fall2 darf nicht ausgefuehrt werden.'}
 if($CaseNumber -notin @(1,3,4,5,6,11,12) -or $SessionPlanId -cnotmatch '\A[a-f0-9]{32}\z'){throw 'Unzulaessiger G4-Fall.'}
 if($Frame.config.projectName -cne 'CitaviBridgeTest-Matrix' -or $Frame.config.mode -cne 'CloudTestWrites' -or $Frame.config.cloudWritesEnabled -ne $true -or $Frame.projectPath -cne $Frame.config.projectPath){throw 'Fall ist nicht an die synthetische Matrix gebunden.'}
 $directory=Join-Path $Frame.runtime ('g4-cases\case-'+$CaseNumber)
 if(Test-Path -LiteralPath $directory){throw 'Fallverzeichnis existiert; Auftrag nicht erneut senden.'}
 [void][IO.Directory]::CreateDirectory($directory)
 $caseId=[guid]::NewGuid().ToString('N');$marker='Citavi G4 '+$CaseNumber+' '+$caseId;if($Frame.expectedTitleTemplate -and $Frame.expectedTitleTemplate.Replace('{caseRunId}',$caseId) -cne $marker){throw 'Importtitel weicht vom gebundenen Plantemplate ab.'};$report=Join-Path $directory 'state.json'
 $state=[ordered]@{schema=1;caseNumber=$CaseNumber;caseRunId=$caseId;sessionPlanId=$SessionPlanId;projectPath=$Frame.projectPath;session=$Frame.session;preCrashTraceCheckpoint=$Frame.preCrashTraceCheckpoint;state='preparing';marker=$marker;requestId=$null;trigger=$null;triggerObservedUtc=$null;faultJobStartedUtc=$null;goWrittenUtc=$null;faultId=$null;fault=$null;client=$null;saveClient=$null;closeAttempt=$null;error=$null;remoteVerified=$false;requiresRootReview=$true;gatePassed=$false;plannedMutation=$true;actualMutationNotYetEvaluated=$true}
 Write-G4State $report $state
 $faultJob=$null;$job=$null;$networkBinding=$null
 try{
  $status=Invoke-G4Read $Frame.runtime status
  if($status.result.GetAttribute('ok') -cne 'true' -or $status.result.GetAttribute('name') -cne 'CitaviBridgeTest-Matrix' -or $status.result.GetAttribute('type') -cne 'DesktopCloud' -or $status.result.GetAttribute('projectPath') -cne $Frame.projectPath -or $status.result.GetAttribute('session') -cne $Frame.session -or $status.result.GetAttribute('dirty') -ine 'False' -or $status.result.GetAttribute('writes') -ine 'True'){throw 'Vor neuem Fall muss Root den sauberen Zustand bestaetigen.'}
  $snapshot=Invoke-G4Read $Frame.runtime snapshot;$snapshotPath=[IO.Path]::GetFullPath($snapshot.result.GetAttribute('file'))
  if($snapshot.result.GetAttribute('ok') -cne 'true' -or $snapshot.result.GetAttribute('session') -cne $Frame.session -or $snapshot.result.GetAttribute('projectPath') -cne $Frame.projectPath -or !$snapshotPath.StartsWith($Frame.folder.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Frischer Fall-Snapshot ungueltig.'}
  $doc=Read-G4Xml $snapshotPath;$refs=@($doc.SelectNodes('/CitaviExchangeData/References/Reference')|Sort-Object { $_.GetAttribute('id') })
  if($refs.Count -lt 59 -or $refs.Count -gt 62){throw 'Unerwartete Titelzahl vor Stoerung.'}
  if($Frame.startCase -eq 11 -and $refs.Count -ne 61){throw 'Einzelfall braucht genau61 Ausgangstitel.'}
  if(!$Frame.approvedSnapshot){throw 'Gepruefte Baseline fehlt.'};Assert-G4Baseline $Frame.runtime $Frame.approvedSnapshot $snapshotPath
  if($CaseNumber -in @(5,11,12)){
   $profile=if($Frame.startCase){$Frame.startCase}else{3}
   if($profile -notin @(3,11) -or ($profile -eq 11 -and $CaseNumber -ne 11)){throw 'Einzelfallprofil darf ausschliesslich Fall11 ausfuehren.'}
   $d=Assert-G4Decisions $Frame.runtime ([pscustomobject]@{projectPath=$Frame.projectPath;sessionPlanId=$SessionPlanId;decisionsSha256=$Frame.decisionsSha256;startCase=$profile});$pdf=Join-Path $Frame.runtime $(if($profile -eq 11){'Fixture\imports\G4-Upload-25MiB.pdf'}else{'Fixture\imports\G4-Timeout.pdf'})
   if($Frame.expectedPdfPath -and ![String]::Equals([IO.Path]::GetFullPath($Frame.expectedPdfPath),[IO.Path]::GetFullPath($pdf),[StringComparison]::OrdinalIgnoreCase)){throw 'PDF-Pfad passt nicht zum gebundenen Startprofil.'}
   if($profile -eq 11 -and (!$Frame.expectedPdfPath -or $Frame.expectedPdfHash -cnotmatch '\A[a-f0-9]{64}\z')){throw 'Einzelfall braucht gebundenen PDF-Pfad und Hash.'};$pdfInfo=Assert-G4Pdf $pdf $d.maximumPdfMiB $Frame.expectedPdfHash
   $record=New-Object Xml.XmlDocument;$record.LoadXml('<record type="Book"/>');$title=$record.CreateElement('field');$title.SetAttribute('name','Title');$title.InnerText=$marker;[void]$record.DocumentElement.AppendChild($title)
   $file=$record.CreateElement('file');$file.SetAttribute('source',$pdf);$file.SetAttribute('sha256',$pdfInfo.sha256);$file.SetAttribute('notes',$marker);[void]$record.DocumentElement.AppendChild($file)
   $input=Join-Path $directory 'record.xml';[IO.File]::WriteAllText($input,$record.OuterXml,[Text.UTF8Encoding]::new($false));$operation='import-record';$arguments=@{RecordFile=$input;TimeoutSeconds=120}
  }else{
   $changes=@();$targets=if($CaseNumber -in @(2,4)){@($refs|Select-Object -First 50)}else{@($refs[0])}
   $fields=if($CaseNumber -in @(2,4)){@('CustomField2','SpecificField1')}elseif($CaseNumber -eq 6){@('Title')}else{@('CustomField2')}
   foreach($reference in $targets){foreach($field in $fields){$nodes=@($reference.SelectNodes($field));if($nodes.Count -gt 1){throw 'Mehrdeutiger Feldaltwert.'};$old=if($nodes.Count){$nodes[0].InnerText}else{''};$changes+=@{id=$reference.GetAttribute('id');field=$field;expected=$old;value=$marker}}}
   if($changes.Count -lt 1 -or $changes.Count -gt 100){throw 'Feldobergrenze verletzt.'};$input=Join-Path $directory 'changes.json';Write-G4State $input $changes;$operation='apply-batch';$arguments=@{ChangesFile=$input;TimeoutSeconds=120}
   if($CaseNumber -eq 6){
    $state.state='waiting-for-one-web-edit';$state.webChallenge=@{referenceId=$changes[0].id;oldTitle=$changes[0].expected;requiredDifferentTitle=('Web G4 '+$caseId);acknowledgement=(Join-Path $directory 'web-edit-ack.json')};Write-G4State $report $state
    Write-Host 'Fall 6: genau eine Titelaenderung in Citavi Web; danach Root die Aenderung bestaetigen lassen. Keine neue Konsole oeffnen.'
    Write-Host ('Alter Datentitel: '+$state.webChallenge.oldTitle)
    Write-Host ('Neuer Testtitel: '+$state.webChallenge.requiredDifferentTitle)
    Write-Host ('Titel-ID: '+$state.webChallenge.referenceId)
    $ack=Wait-G4Acknowledgement $state.webChallenge.acknowledgement @{sessionPlanId=$SessionPlanId;caseRunId=$caseId;caseNumber=6;referenceId=$changes[0].id;projectPath=$Frame.projectPath}
    if(!$ack){$state.state='waiting-for-web-edit-timeout';Write-G4State $report $state;return [pscustomobject]$state}
    $state.webSync=Wait-G4WebSync $Frame $state.webChallenge.referenceId $state.webChallenge.requiredDifferentTitle
    if(!$state.webSync.observed){$state.state='web-sync-not-observed';Write-G4State $report $state;return [pscustomobject]$state}
   }
  }
  $state.state='dispatching-once';$state.input=$input;Write-G4State $report $state
  if($CaseNumber -in @(1,2,3,11)){
   $state.faultId=[guid]::NewGuid().ToString('N');$state.faultJobStartedUtc=(Get-G4Now).UtcDateTime.ToString('o');Write-G4State $report $state
   $phase=if($CaseNumber -eq 2){'batch-partial'}elseif($CaseNumber -eq 11){'upload-pending'}else{''}
   $faultJob=Start-G4Network $Frame $state.faultId $AdapterGuid -Prewarm -Marker $marker -ExpectedPhase $phase -FaultJobStartedUtc $state.faultJobStartedUtc
   $networkBinding=Wait-G4NetworkReady $Frame $state.faultId $AdapterGuid $faultJob $marker $phase
  }
  if($CaseNumber -eq 1){$go=Write-G4Go $Frame $networkBinding $null $state.faultJobStartedUtc;$state.goWrittenUtc=$go.goWrittenUtc;Write-G4State $report $state;$state.fault=Wait-G4Disabled $Frame $state.faultId $AdapterGuid $faultJob;Write-G4State $report $state}
  if($CaseNumber -eq 3){$budget=[int][Math]::Floor(((G4-Utc $networkBinding.lease.preGoDeadlineUtc)-(Get-G4Now)).TotalSeconds)-2;if($budget -lt 1){throw 'phase-missed: pre-Go deadline before dispatch'};$arguments.TimeoutSeconds=[Math]::Min([int]$arguments.TimeoutSeconds,$budget)}
  $job=Start-G4Backend $Frame.runtime $operation $arguments
  if($CaseNumber -in @(2,4,5,11,12)){
   $kind=if($CaseNumber -in @(2,4)){'batch'}else{'upload'};$trigger=Wait-G4Trigger $Frame $marker $kind $job
   if(!$trigger){if($faultJob){Cancel-G4Fault $Frame $state.faultId};$state.state='phase-missed';$state.client=Wait-G4Job $job;Write-G4State $report $state;throw 'phase-missed: no trigger; prewarmed fault cancelled'}
   $state.triggerObservedUtc=(Get-G4Now).UtcDateTime.ToString('o');$trigger.triggerObservedUtc=$state.triggerObservedUtc;$state.trigger=$trigger;$state.requestId=$trigger.requestId;if($CaseNumber -ne 11){Write-G4State $report $state}
   switch($CaseNumber){
    {$_ -in @(2,11)} {$go=Write-G4Go $Frame $networkBinding $trigger $state.faultJobStartedUtc;$state.goWrittenUtc=$go.goWrittenUtc;Write-G4State $report $state;$state.fault=Wait-G4Disabled $Frame $state.faultId $AdapterGuid $faultJob}
    {$_ -in @(4,12)} {$state.faultId=[guid]::NewGuid().ToString('N');Write-G4State $report $state;$state.fault=Invoke-G4Kill $Frame $state.faultId $trigger}
    5 {
     $controlId=[guid]::NewGuid().ToString('N');$control=@{schema=1;action='close-while-upload-pending';observerNonce=$Frame.nonce;session=$Frame.session;projectPath=$Frame.projectPath;processId=$Frame.observer.processId;controlId=$controlId;requestId=$trigger.requestId;targetLocationId=$trigger.locationId;expiresUtc=(Get-G4Now).AddSeconds(30).UtcDateTime.ToString('o')}
     Write-G4State (Join-Path $Frame.config.bridgeRoot 'g4-control.json') $control;$state.control=$control
     $clock=[Diagnostics.Stopwatch]::StartNew();while($clock.Elapsed.TotalSeconds -lt 5){$observed=Read-G4Json (Join-Path $Frame.config.bridgeRoot 'g4-observer.json') 65536;if($observed.closeAttempt -and $observed.closeAttempt.controlId -ceq $controlId){$state.closeAttempt=$observed.closeAttempt;if($state.closeAttempt.state -cne 'close-attempting'){break}};Start-Sleep -Milliseconds 30}
    }
   };Write-G4State $report $state
   if($CaseNumber -eq 5 -and (!$state.closeAttempt -or $state.closeAttempt.state -cne 'cancelled-by-formclosing' -or $state.closeAttempt.formClosingEventObserved -ne $true -or $state.closeAttempt.cancelled -ne $true -or $state.closeAttempt.disposed -ne $false)){throw 'control-unanswered-or-rejected: kein passender bestaetigter Schliessschutz'}
  }
  if($CaseNumber -eq 3){$remaining=[int][Math]::Floor(((G4-Utc $networkBinding.lease.preGoDeadlineUtc)-(Get-G4Now)).TotalSeconds)-2;if($remaining -lt 1){throw 'phase-missed: pre-Go deadline after dispatch'};$state.client=Wait-G4Job $job $remaining;if($state.client.state -ceq 'job-still-running'){throw 'backend-still-running-before-go: unbekannten Ausgang klaeren'}}else{$state.client=Wait-G4Job $job}
  if($CaseNumber -eq 3){
   $output=@($state.client.output|Where-Object {$_.clientReturned -eq $true})
   if($output.Count -ne 1 -or $output[0].clientError){throw 'Feldauftrag vor save nicht bestaetigt; keine Netztrennung.'}
   $xml=[xml]($output[0].output -join '');if($xml.result.GetAttribute('ok') -cne 'true'){throw 'Feldauftrag vor save abgelehnt.'}
   $state.requestId=$xml.result.GetAttribute('requestId');$go=Write-G4Go $Frame $networkBinding $null $state.faultJobStartedUtc;$state.goWrittenUtc=$go.goWrittenUtc;Write-G4State $report $state
   $state.fault=Wait-G4Disabled $Frame $state.faultId $AdapterGuid $faultJob
   $saveJob=Start-G4Backend $Frame.runtime save @{TimeoutSeconds=20};$state.saveClient=Wait-G4Job $saveJob
  }
  if(!$state.requestId){$owned=Find-G4OwnedCommand $Frame $marker $operation;if($owned){$state.requestId=$owned.id}}
  $state.state='facts-collected-root-review-required'
 }catch{$state.state=if($_.Exception.Message -match 'phase-missed'){'phase-missed'}elseif($_.Exception.Message -match 'control-unanswered-or-rejected'){'control-unanswered-or-rejected'}else{'stopped-root-review-required'};$state.error=$_.Exception.Message}
 finally{
  if($faultJob){
   if(!$state.goWrittenUtc){try{Cancel-G4Fault $Frame $state.faultId}catch{$state.cancellationError=$_.Exception.Message}}
   $state.networkJob=Wait-G4Job $faultJob 75
   try{
    $state.recoveryEvidence=Wait-G4Recovery $Frame $state.faultId $AdapterGuid
    if($state.cancellationError){throw 'Abbruchbeleg nicht schreibbar; terminalen Beleg separat pruefen.'}
    if($state.recoveryEvidence.receipt -and $state.recoveryEvidence.receipt.PSObject.Properties['goToDisabledMilliseconds']){$state.goToDisabledMilliseconds=$state.recoveryEvidence.receipt.goToDisabledMilliseconds}
    if($state.networkJob.state -ceq 'job-still-running'){throw 'Stoerungsjob noch aktiv; kein terminaler Abschluss.'}
    if($state.recoveryEvidence.noFaultStarted){$state.state='phase-missed';$state.noFaultStarted=$true;$state.requiresRecoveryAcknowledgement=$false}
    elseif(!$state.recoveryEvidence.verified){throw 'Keine abgeschlossene bestaetigte Recovery.'}
    elseif(Confirm-G4PhaseEndedAfter $Frame $state){$state.state='fault-during-phase-ended-after';$state.requiresRootReview=$true}
    elseif(!(Confirm-G4FaultTiming $Frame $state)){$state.state='phase-missed';$state.error='Netztrennung nicht waehrend der belegten eigenen Phase beobachtet.'}
   }catch{$state.state='recovery-unconfirmed';$state.requiresRecoveryAcknowledgement=$true;$state.recoveryError=$_.Exception.Message}
  }
  if($job -and !$state.client){if($CaseNumber -eq 3){$state.client=Wait-G4Job $job 1}else{$state.client=Wait-G4Job $job}}
  Write-G4State $report $state
 }
 return [pscustomobject]$state
}
function Invoke-G4Run([string]$RuntimeDirectory,[switch]$Resume,[ValidateSet(3,11)][int]$StartCase=3,[string]$PriorCase1StatePath,[string]$PriorCase1StateSha256){
 $runtime=[IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($RuntimeDirectory)).TrimEnd('\')
 $provenance=Assert-G4RuntimeProvenance $runtime
 Import-Module (Join-Path $runtime 'G4FaultControl.psm1') -Force
 foreach($entry in @('Invoke-G4NetworkLoss','Stop-G4VerifiedCitavi')){foreach($name in @('ExpectedRequestId','ExpectedPhase','ExpectedLocationId')){if(!(Get-Command $entry).Parameters.ContainsKey($name)){throw 'Unmittelbarer Phasenschutz fehlt.'}}}
 $planPath=Join-Path $runtime 'g4-session-plan.json'
 if(!(Test-Path -LiteralPath $planPath)){if($Resume){throw 'Kein Sitzungsplan zum Fortsetzen.'};$null=Invoke-G4Session -Prepare -RuntimeDirectory $runtime -StartCase $StartCase -PriorCase1StatePath $PriorCase1StatePath -PriorCase1StateSha256 $PriorCase1StateSha256}
 $plan=Read-G4Json $planPath
 $profile=$plan.startCase;$order=if($profile -eq 11){'11'}else{'3,4,5,6,11,12'};$expectedReferences=if($profile -eq 11){61}else{59};$expectedPdfs=if($profile -eq 11){11}else{9};$trackingCount=if($profile -eq 11){61}else{0}
 if($profile -isnot [int] -or $profile -notin @(3,11) -or $profile -ne $StartCase -or $plan.baseline.references -ne $expectedReferences -or $plan.baseline.pdfLocations -ne $expectedPdfs -or $plan.baseline.archivePdfCount -ne $expectedPdfs -or $plan.schema -ne 1 -or $plan.projectName -cne 'CitaviBridgeTest-Matrix' -or $plan.sessionPlanId -cnotmatch '\A[a-f0-9]{32}\z' -or $plan.diagnosticBuildId -cne $provenance.diagnosticBuildId -or (@($plan.cases|ForEach-Object {$_.number}) -join ',') -cne $order -or (@($plan.notProducibleCases) -join ',') -cne '2'){throw 'G4-Sitzungsplan oder Buildbindung ungueltig.'}
 if($profile -eq 11){
  $single=@($plan.cases);$expectedPdf=Join-Path $runtime 'Fixture\imports\G4-Upload-25MiB.pdf'
  if($single.Count -ne 1 -or $single[0].action -cne 'network-during-upload' -or $single[0].import.maximumNewReferences -ne 1 -or $plan.control.maximumNewReferences -ne 1 -or ![String]::Equals([IO.Path]::GetFullPath([string]$single[0].import.source),$expectedPdf,[StringComparison]::OrdinalIgnoreCase) -or $single[0].import.sha256 -cnotmatch '\A[a-f0-9]{64}\z'){throw 'Einzelfallplan weicht vom ausschliesslich gebundenen PDF-Netzfall ab.'}
  $null=Assert-G4Pdf $expectedPdf $plan.maximumPdfMiB $single[0].import.sha256
 }
 $config=Read-G4Json (Join-Path $runtime 'local-settings.json');$prior=Read-G4PriorCase1 $runtime $config $provenance $plan.priorCase1Evidence.statePath $plan.priorCase1Evidence.stateSha256
 if((ConvertTo-Json $prior -Compress -Depth 6) -cne (ConvertTo-Json $plan.priorCase1Evidence -Compress -Depth 6) -or $prior.sessionPlanId -ceq $plan.sessionPlanId){throw 'Fall1-Provenienz fehlt oder wurde geaendert.'}
 $decisions=Assert-G4Decisions $runtime $plan
 $runPath=Join-Path $runtime 'g4-run.json';$lock=[IO.File]::Open((Join-Path $runtime 'g4-run.lock'),[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)
 try{
  if(Test-Path -LiteralPath $runPath){
   if(!$Resume){throw 'Lauf existiert; nur Resume, niemals erneut senden.'}
   $run=Read-G4Json $runPath
   if($run.schema -ne 2 -or $run.sessionPlanId -cne $plan.sessionPlanId -or $run.projectPath -cne $plan.projectPath -or $run.diagnosticBuildId -cne $provenance.diagnosticBuildId){throw 'Fortsetzung gehoert zu anderem Projekt/Plan/Build.'}
  }else{
   if($Resume){throw 'Kein Lauf zum Fortsetzen.'}
   if((Hash-G4File $plan.baseline.archive) -cne $plan.baseline.archiveSha256 -or (Hash-G4File $plan.baseline.snapshot) -cne $plan.baseline.snapshotSha256){throw 'Ausgangsbelege geaendert.'}
   $age=((Get-G4Now)-(G4-Utc $plan.baseline.archiveBinding.archiveCreatedUtc)).TotalSeconds;if($age -lt 0 -or $age -gt 7200){throw 'Archivinhalt nicht mehr frisch.'}
   $initial=Get-G4Frame $runtime $plan.projectPath $expectedReferences $trackingCount
   Assert-G4Binding ([pscustomobject]@{session=$plan.initialSession;observerNonce=$plan.observerNonce;processId=$plan.processId;processStartedUtc=$plan.processStartedUtc}) $initial.observer
   if($initial.observer.diagnosticBuildId -cne $provenance.diagnosticBuildId -or $initial.observer.referenceCount -ne $expectedReferences -or @($initial.observer.pendingUploads).Count -gt 0){throw 'Ausgefuehrtes Diagnosemakro oder Ausgangsbestand passt nicht.'}
   $run=[pscustomobject]@{schema=2;sessionPlanId=$plan.sessionPlanId;projectPath=$plan.projectPath;diagnosticBuildId=$provenance.diagnosticBuildId;state='running';nextCaseIndex=0;results=@();missingRequiredCases=@();notProducibleCases=@(2);notProducibleResults=@(@{caseNumber=2;state='not-producible-accepted';passed=$false;reason=$decisions.notProducibleReasons.'2'});binding=(Get-G4Binding $initial.observer);approvedSnapshot=$plan.baseline.snapshot;approvedSnapshotSha256=$plan.baseline.snapshotSha256;gatePassed=$false;remoteVerified=$false}
   Write-G4State $runPath $run
  }
  if($decisions.phaseMissedPolicy -ceq 'stop-no-retry' -and @($run.missingRequiredCases).Count){$run.state='incomplete-required-cases';Write-G4State $runPath $run;return $run}
  if($plan.adapter.originallyEnabled -ne $true){throw 'Adapter war nicht urspruenglich eingeschaltet.'}
  $adapterGuid=[guid]$plan.adapter.interfaceGuid;$adapterText=$adapterGuid.ToString('D')
  Write-Host ('$g4Adapter=@(Get-NetAdapter -IncludeHidden | Where-Object { [guid]$_.InterfaceGuid -eq [guid]'''+$adapterText+''' }); if($g4Adapter.Count -eq 1){$g4Adapter[0] | Enable-NetAdapter -Confirm:$false}else{throw ''Adapter nicht eindeutig''}')
  for($index=[int]$run.nextCaseIndex;$index -lt $plan.cases.Count;$index++){
   $number=[int]$plan.cases[$index].number;$dir=Join-Path $runtime ('g4-cases\case-'+$number);$casePath=Join-Path $dir 'state.json'
   if((Test-Path -LiteralPath $dir) -and !(Test-Path -LiteralPath $casePath)){
    # The publication boundary is unknown: never create or replay that case.
    $result=[pscustomobject]@{schema=1;caseNumber=$number;caseRunId=[guid]::NewGuid().ToString('N');sessionPlanId=$plan.sessionPlanId;projectPath=$plan.projectPath;session=$run.binding.session;state='orphaned-case-unknown';fault=$null;requestId=$null;gatePassed=$false;requiresRootReview=$true}
    Write-G4State $casePath $result
   }elseif(Test-Path -LiteralPath $casePath){$result=Read-G4Json $casePath}
   else{
    if($number -in @(4,12)){
     $readback=Read-G4PreCrashReadback $runtime $plan $run $number
     if(!$readback){$run.state='waiting-for-cloud-readback';$run.nextCaseIndex=$index;Write-G4State $runPath $run;return $run}
    }
    $boundCount=Get-G4BoundReferenceCount $runtime $run.approvedSnapshot $run.approvedSnapshotSha256 $plan.projectPath $profile
    $frame=Get-G4Frame $runtime $plan.projectPath $boundCount $trackingCount
    Assert-G4Binding $run.binding $frame.observer
    if($frame.observer.diagnosticBuildId -cne $run.diagnosticBuildId){throw 'Beobachter meldet anderen Diagnosebuild.'}
    if((Hash-G4File $run.approvedSnapshot) -cne $run.approvedSnapshotSha256){throw 'Gepruefte Baseline wurde geaendert.'}
    $frame.approvedSnapshot=$run.approvedSnapshot;$frame.startCase=$profile;$frame.decisionsSha256=$plan.decisionsSha256;$import=@($plan.cases|Where-Object {$_.number -eq $number});if($import.Count -eq 1 -and $import[0].import){$frame.expectedPdfHash=$import[0].import.sha256;$frame.expectedPdfPath=$import[0].import.source;$frame.expectedTitleTemplate=$import[0].import.titleTemplate}
    if($number -in @(4,12)){$frame.preCrashTraceCheckpoint=Save-G4PersistenceCheckpoint $frame $plan $run $number}
    $result=Invoke-G4SessionCase $frame $number $plan.sessionPlanId $adapterGuid
   }
   if($result.sessionPlanId -cne $plan.sessionPlanId -or $result.projectPath -cne $plan.projectPath -or $result.caseNumber -ne $number){throw 'Falscher Fallbeleg.'}
   $expected=@{sessionPlanId=$plan.sessionPlanId;caseRunId=$result.caseRunId;caseNumber=$number;projectPath=$plan.projectPath}
   $run.nextCaseIndex=$index
   if($result.state -ceq 'recovery-unconfirmed' -or $result.requiresRecoveryAcknowledgement -eq $true){
    $run.state='waiting-for-recovery-confirmation';Write-G4State $runPath $run
    $path=Join-Path $dir 'recovery-ack.json';if(!(Test-Path -LiteralPath $path)){return $run}
    $recoveryAck=Wait-G4Acknowledgement $path $expected 1
    Assert-G4RecoveryAcknowledgement $recoveryAck $result $adapterGuid
   }
   $interrupted=$result.client.state -ceq 'job-still-running' -or $result.state -in @('preparing','dispatching-once','waiting-for-one-web-edit','waiting-for-web-edit-timeout','orphaned-case-unknown')
   $ackPath=Join-Path $dir 'review-ack.json'
   if($interrupted -and !(Test-Path -LiteralPath $ackPath)){$run.state='interrupted-case-needs-root-review';Write-G4State $runPath $run;return $run}
   $run.state='waiting-for-root-review';Write-G4State $runPath $run
   Write-Host ('Fall '+$number+': '+$result.state+'. Belege pruefen; keine Wiederholung.')
   $ack=Wait-G4Acknowledgement $ackPath $expected
   if(!$ack){return $run}
   if($interrupted -and $ack.unknownOutcomeResolved -ne $true){throw 'Unterbrochener Fall braucht eigene Ausgangsklaerung, keine erneute Ausfuehrung.'}
   $frame=Get-G4Frame $runtime $plan.projectPath 0 $trackingCount
   if($frame.observer.diagnosticBuildId -cne $run.diagnosticBuildId){throw 'Beobachterbuild nach Fall gewechselt.'}
   if($number -in @(4,12) -and $result.fault -and $result.fault.TerminationAttempted){
    if($frame.session -ceq $result.session -or (G4-Utc $frame.observer.processStartedUtc) -eq (G4-Utc $run.binding.processStartedUtc)){throw 'Nach echtem Absturz fehlen neue Sitzung und neuer Prozess.'}
   }else{
    try{Assert-G4Binding $run.binding $frame.observer}catch{
     if($ack.sessionRebindApproved -ne $true){throw}
     Assert-G4Binding $ack.newBinding $frame.observer
    }
   }
   $reviewed=[IO.Path]::GetFullPath([string]$ack.reviewedSnapshot)
   if(!$reviewed.StartsWith($frame.folder.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) -or (Hash-G4File $reviewed) -cne $ack.reviewedSnapshotSha256){throw 'Quittung enthaelt keine gueltige gepruefte Folgebaseline.'}
   $reviewedDoc=Read-G4Xml $reviewed
   if($reviewedDoc.DocumentElement.GetAttribute('ConnectionIdentifier') -cne $frame.config.cloudProjectId){throw 'Folgebaseline gehoert zu anderem Projekt.'}
   $reviewedCount=Get-G4BoundReferenceCount $runtime $reviewed $ack.reviewedSnapshotSha256 $plan.projectPath $profile
   if($frame.observer.referenceCount -isnot [int] -or $frame.observer.referenceCount -ne $reviewedCount){throw 'Aktueller Beobachterbestand passt nicht zur geprueften Folgebaseline.'}
   $complete=$result.state -in @('facts-collected-root-review-required','fault-during-phase-ended-after') -and $ack.caseEvidenceComplete -is [bool] -and $ack.caseEvidenceComplete
   if(!$complete){$run.missingRequiredCases=@(@($run.missingRequiredCases)+$number|Sort-Object -Unique)}
   $run.results+=@{caseNumber=$number;caseRunId=$result.caseRunId;state=$result.state;evidenceComplete=$complete;reviewAcknowledged=$true;passed=$false}
   $run.binding=Get-G4Binding $frame.observer;$run.approvedSnapshot=$reviewed;$run.approvedSnapshotSha256=$ack.reviewedSnapshotSha256;$run.nextCaseIndex=$index+1
   $run.state=if(!$complete -and $decisions.phaseMissedPolicy -ceq 'stop-no-retry'){'incomplete-required-cases'}else{'running'}
   Write-G4State $runPath $run;if($run.state -ceq 'incomplete-required-cases'){return $run}
  }
  $run|Add-Member -MemberType NoteProperty -Name evidenceScope -Value $(if($profile -eq 11){'single-case-11'}else{'selected-profile-cases'}) -Force
  $run.state=if(@($run.missingRequiredCases).Count){'incomplete-required-cases'}elseif($profile -eq 11){'single-case-facts-collected-no-gate-release'}else{'profile-required-facts-collected-no-gate-release'}
  Write-G4State $runPath $run;return $run
 }finally{$lock.Dispose()}
}

if($MyInvocation.InvocationName -ne '.') {Invoke-G4Session @PSBoundParameters}
