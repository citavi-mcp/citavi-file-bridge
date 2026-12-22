# Preparation helper. Importing this module never changes network or processes.
Set-StrictMode -Version 2
$ErrorActionPreference='Stop'
$script:G4ModulePath=$PSCommandPath

function Value($Object,[string]$Name) {
 if($Object -is [Xml.XmlElement]){return $Object.GetAttribute($Name)}
 if($Object -is [Collections.IDictionary]){return $Object[$Name]}
 $p=$Object.PSObject.Properties[$Name];if($null -eq $p){return $null};return $p.Value
}
function NGuid([string]$Text) {return $Text -cmatch '\A[a-f0-9]{32}\z' -and $Text -cne ('0'*32)}
function Utc([string]$Text) {
 if([string]::IsNullOrWhiteSpace($Text)){throw 'Missing UTC timestamp.'}
 return [DateTimeOffset]::Parse($Text,[Globalization.CultureInfo]::InvariantCulture).ToUniversalTime()
}
function Assert-G4Context {
 [CmdletBinding()]
 param([Parameter(Mandatory)]$Settings,[Parameter(Mandatory)]$Manifest,[Parameter(Mandatory)]$Observer,
  [Parameter(Mandatory)][object[]]$CitaviProcesses,[Parameter(Mandatory)][string]$RuntimeDirectory,
  [Parameter(Mandatory)][string]$ExpectedProjectPath,[Parameter(Mandatory)][string]$ExpectedSession,
  [Parameter(Mandatory)][string]$ExpectedObserverNonce,[DateTimeOffset]$Now=[DateTimeOffset]::UtcNow)
 if(!(NGuid $ExpectedSession) -or !(NGuid $ExpectedObserverNonce)){throw 'Invalid expected session/observer identity.'}
 $runtime=[IO.Path]::GetFullPath($RuntimeDirectory).TrimEnd('\')
 $id=[string](Value $Settings 'cloudProjectId');$path='cloud:'+$id
 if($id -cnotmatch '\A[a-z][a-z0-9]{30,60}\z' -or $ExpectedProjectPath -cne $path -or
  (Value $Settings 'projectName') -cne 'CitaviBridgeTest-Matrix' -or (Value $Settings 'projectType') -cne 'DesktopCloud' -or
  (Value $Settings 'projectPath') -cne $path -or (Value $Settings 'mode') -cne 'CloudTestWrites' -or
  (Value $Settings 'cloudWritesEnabled') -isnot [bool] -or !(Value $Settings 'cloudWritesEnabled') -or
  (Value $Settings 'cloudTestProjectConfirmed') -isnot [bool] -or !(Value $Settings 'cloudTestProjectConfirmed') -or
  [IO.Path]::GetFullPath([string](Value $Settings 'runtimeDirectory')).TrimEnd('\') -ine $runtime){throw 'Only the exactly pinned synthetic CloudTestWrites matrix is allowed.'}
 foreach($source in @($Manifest,$Observer)) {
  if((Value $source 'projectName') -cne 'CitaviBridgeTest-Matrix' -or (Value $source 'projectPath') -cne $path -or
   (Value $source 'session') -cne $ExpectedSession){throw 'Project/session identity mismatch.'}
 }
 if((Value $Manifest 'state') -cne 'open' -or (Value $Manifest 'version') -cne '6' -or
  (Value $Manifest 'projectType') -cne 'DesktopCloud' -or (Value $Manifest 'implementationVersion') -cne '9.4'){throw 'A live supported test bridge is required.'}
 if((Value $Observer 'ready') -isnot [bool] -or !(Value $Observer 'ready') -or
  (Value $Observer 'observerNonce') -cne $ExpectedObserverNonce -or
  (Value $Observer 'shellCount') -ne 1 -or (Value $Observer 'engineProjectCount') -ne 1){throw 'Exactly one verified test project is required.'}
 $seen=Utc ([string](Value $Observer 'observedUtc'));$age=($Now.ToUniversalTime()-$seen).TotalSeconds
 if($age -lt 0 -or $age -gt 3){throw 'Observer evidence is stale or future dated.'}
 if($CitaviProcesses.Count -ne 1){throw 'Exactly one Citavi process is required.'}
 $proc=$CitaviProcesses[0];$pidValue=[int](Value $proc 'Id')
 if($pidValue -le 0 -or $pidValue -ne [int](Value $Manifest 'processId') -or
  $pidValue -ne [int](Value $Observer 'processId') -or (Value $proc 'Name') -ine 'Citavi' -or
  [IO.Path]::GetFileName([string](Value $proc 'Path')) -ine 'Citavi.exe'){throw 'Citavi process identity mismatch.'}
 $started=Utc ([string](Value $proc 'StartedUtc'));$observedStart=Utc ([string](Value $Observer 'processStartedUtc'))
 if([Math]::Abs(($started-$observedStart).TotalMilliseconds) -gt 1 -or $started -gt (Utc ([string](Value $Manifest 'startedUtc')))){
  throw 'Process start identity mismatch (possible reused PID).'
 }
 return [pscustomobject]@{RuntimeDirectory=$runtime;ProjectPath=$path;Session=$ExpectedSession;ObserverNonce=$ExpectedObserverNonce;
  ProcessId=$pidValue;ProcessStartedUtc=$started.ToString('o');ObserverObservedUtc=$seen.ToString('o');ExecutablePath=[string](Value $proc 'Path')}
}
function Read-G4SharedBytes([string]$Path,[int]$Limit) {
 for($attempt=0;$attempt -lt 5;$attempt++){
  try{
   # Preserve IOException identity across replace gaps; Get-Item can instead
   # wrap the same missing path as a non-IO PowerShell provider error.
   if([IO.File]::GetAttributes($Path) -band [IO.FileAttributes]::ReparsePoint){throw [Security.SecurityException]::new('Redirected evidence is not allowed.')}
   $stream=[IO.File]::Open($Path,[IO.FileMode]::Open,[IO.FileAccess]::Read,([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
   try{
    if($stream.Length -gt $Limit){throw [IO.InvalidDataException]::new('Evidence grew beyond size bound.')}
    $bytes=New-Object byte[] ([int]$stream.Length);$offset=0
    while($offset -lt $bytes.Length){$count=$stream.Read($bytes,$offset,$bytes.Length-$offset);if($count -le 0){throw [IO.IOException]::new('Evidence changed while being read.')};$offset+=$count}
    return ,$bytes
   }finally{$stream.Dispose()}
  }catch [IO.IOException]{if($attempt -eq 4){throw};Start-Sleep -Milliseconds 5}
 }
}
function Read-G4Json([string]$Path) {
 $text=[Text.UTF8Encoding]::new($false,$true).GetString((Read-G4SharedBytes $Path 1048576))
 if($text.Length -gt 0 -and $text[0] -eq [char]0xfeff){$text=$text.Substring(1)}
 return ConvertFrom-Json $text
}
function Get-G4Context([string]$RuntimeDirectory,[string]$ExpectedProjectPath,[string]$ExpectedSession,[string]$ExpectedObserverNonce) {
 $runtime=[IO.Path]::GetFullPath($RuntimeDirectory)
 $settings=Read-G4Json (Join-Path $runtime 'local-settings.json')
 $observer=Read-G4Json (Join-Path $runtime 'bridge-data\g4-observer.json')
 $manifest=Read-G4Xml (Join-Path $runtime 'bridge-data\testproject-session.xml')
 $processes=@(Get-Process -Name Citavi -ErrorAction SilentlyContinue | ForEach-Object {
  [pscustomobject]@{Id=$_.Id;Name=$_.ProcessName;Path=$_.Path;StartedUtc=$_.StartTime.ToUniversalTime().ToString('o')}
 })
 Assert-G4Context -Settings $settings -Manifest $manifest -Observer $observer -CitaviProcesses $processes -RuntimeDirectory $runtime -ExpectedProjectPath $ExpectedProjectPath -ExpectedSession $ExpectedSession -ExpectedObserverNonce $ExpectedObserverNonce
}
function Same-G4Context($A,$B) {
 foreach($name in 'ProjectPath','Session','ObserverNonce','ProcessId','ProcessStartedUtc','RuntimeDirectory'){
  if((Value $A $name) -cne (Value $B $name)){throw 'Context changed before fault injection.'}
 }
}
function Require-G4Admin {
 $identity=[Security.Principal.WindowsIdentity]::GetCurrent()
 $principal=New-Object Security.Principal.WindowsPrincipal $identity
 if(!$principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){throw 'An elevated local session is required.'}
}
function New-G4Run([string]$Runtime,[string]$FaultId) {
 if(!(NGuid $FaultId)){throw 'A fresh fault ID is required.'}
 $root=Join-Path $Runtime 'g4-faults';[void][IO.Directory]::CreateDirectory($root)
 $path=Join-Path $root $FaultId
 if(Test-Path -LiteralPath $path){if(Test-Path -LiteralPath (Join-Path $path 'cancel-before-start.json')){throw 'phase-missed: fault cancelled before start'};throw 'Fault ID already used; inspect evidence instead of retrying.'}
 [void][IO.Directory]::CreateDirectory($path);return $path
}
function Write-G4Json([string]$Path,$Data) {
 $bytes=[Text.UTF8Encoding]::new($false,$true).GetBytes((ConvertTo-Json -InputObject $Data -Depth 8))
 $f=[IO.File]::Open($Path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read)
 try{$f.Write($bytes,0,$bytes.Length);$f.Flush($true)}finally{$f.Dispose()}
}
function Adapter-ByGuid([string]$Guid) {
 $items=@(Get-NetAdapter -IncludeHidden -ErrorAction Stop | Where-Object {[guid]$_.InterfaceGuid -eq [guid]$Guid})
 if($items.Count -ne 1){throw 'Selected stable adapter GUID is not unique.'};return $items[0]
}
function Get-G4RecoveryCommand([guid]$AdapterGuid) {
 return '$g4Adapter=@(Get-NetAdapter -IncludeHidden | Where-Object { [guid]$_.InterfaceGuid -eq [guid]'''+$AdapterGuid.ToString('D')+''' }); if($g4Adapter.Count -eq 1){$g4Adapter[0] | Enable-NetAdapter -Confirm:$false}else{throw ''Adapter nicht eindeutig''}'
}
function Get-G4FaultContext([string]$Runtime,[string]$Project,[string]$Session,[string]$Nonce,[string]$Phase) {
 try{return Get-G4Context $Runtime $Project $Session $Nonce}
 catch{if($Phase -and $_.Exception.Message -match 'Observer evidence is stale or future dated'){throw ('phase-missed: '+$_.Exception.Message)};throw}
}
function Assert-G4StartNotCancelled([string]$Run,[string]$Project,[string]$Session,[string]$FaultId) {
 $path=Join-Path $Run 'cancel-before-start.json'
 if(Test-Path -LiteralPath $path){
  $cancel=Read-G4Json $path
  if($cancel.schema -ne 1 -or $cancel.faultId -cne $FaultId -or $cancel.projectPath -cne $Project -or $cancel.session -cne $Session){throw 'Cancellation identity mismatch.'}
  throw 'phase-missed: fault cancelled before start'
 }
}
function Invoke-G4NetworkLoss {
 [CmdletBinding()]
 param([Parameter(Mandatory)][string]$RuntimeDirectory,[Parameter(Mandatory)][string]$ExpectedProjectPath,
  [Parameter(Mandatory)][string]$ExpectedSession,[Parameter(Mandatory)][string]$ExpectedObserverNonce,
  [Parameter(Mandatory)][string]$FaultId,[Parameter(Mandatory)][guid]$AdapterGuid,
  [ValidateRange(5,30)][int]$Seconds=15,[switch]$ConfirmSyntheticSession,[switch]$ConfirmNetworkInterruptions,
  [string]$ExpectedRequestId,[ValidateSet('batch-partial','upload-pending')][string]$ExpectedPhase,[string]$ExpectedLocationId,[switch]$Prewarm,[string]$ExpectedMarker,[string]$FaultJobStartedUtc)
 if(!$ConfirmSyntheticSession -or !$ConfirmNetworkInterruptions){throw 'Explicit synthetic-session and network-interruption confirmations required.'}
 if($Prewarm){if([string]::IsNullOrWhiteSpace($ExpectedMarker) -or $ExpectedMarker.Length -gt 512){throw 'A unique expected marker is required before prewarming'};return Invoke-G4WorkerNetwork $RuntimeDirectory $ExpectedProjectPath $ExpectedSession $ExpectedObserverNonce $FaultId $AdapterGuid $Seconds $ExpectedRequestId $ExpectedPhase $ExpectedLocationId $true $ExpectedMarker $FaultJobStartedUtc}
 return Invoke-G4WorkerNetwork $RuntimeDirectory $ExpectedProjectPath $ExpectedSession $ExpectedObserverNonce $FaultId $AdapterGuid $Seconds $ExpectedRequestId $ExpectedPhase $ExpectedLocationId
}
function Stop-G4ProcessCore($Ops) {
 $first=& $Ops.Context
 Same-G4Context $first (& $Ops.Context)
 & $Ops.Stop $first.ProcessId $first.ProcessStartedUtc
 return [pscustomobject]@{TerminationAttempted=$true;ProcessId=$first.ProcessId;RemoteVerified=$false}
}
function Read-G4Xml([string]$Path) {
 $bytes=Read-G4SharedBytes $Path 4194304
 $cfg=New-Object Xml.XmlReaderSettings;$cfg.DtdProcessing=[Xml.DtdProcessing]::Prohibit;$cfg.XmlResolver=$null;$cfg.MaxCharactersInDocument=4194304
 $stream=[IO.MemoryStream]::new($bytes,$false)
 try{$reader=[Xml.XmlReader]::Create($stream,$cfg);try{$d=New-Object Xml.XmlDocument;$d.XmlResolver=$null;$d.Load($reader);return $d.DocumentElement}finally{$reader.Dispose()}}finally{$stream.Dispose()}
}
function Assert-G4Phase([string]$Runtime,[string]$Project,[string]$Session,[string]$Request,[string]$Phase,[string]$Location,$BoundContext=$null) {
 if(!$Phase){if($Request -or $Location){throw 'phase-missed: incomplete boundary binding'};return}
 if(!(NGuid $Request) -or $Phase -cnotin @('batch-partial','upload-pending')){throw 'phase-missed: invalid boundary binding'}
 $folder=Join-Path $Runtime ('bridge-data\'+$Session)
 $response=Join-Path $folder ($Request+'.response.xml')
 if(Test-Path -LiteralPath $response){throw 'phase-missed: request already completed'}
 $cmd=Read-G4Xml (Join-Path $folder ($Request+'.claimed.xml'))
 $op=if($Phase -ceq 'batch-partial'){'apply-batch'}else{'import-record'}
 if($cmd.GetAttribute('requestId') -cne $Request -or $cmd.GetAttribute('session') -cne $Session -or $cmd.GetAttribute('projectPath') -cne $Project -or $cmd.GetAttribute('operation') -cne $op){throw 'phase-missed: claimed request identity'}
 $key=$cmd.GetAttribute('projectKey');if(!$key -or $Project -cne ('cloud:'+$key)){throw 'phase-missed: cloud project key'}
 if($Phase -ceq 'batch-partial'){
  $j=Read-G4Xml (Join-Path $folder ($Request+'.journal.xml'))
  if($j.Name -cne 'journal' -or $j.GetAttribute('state') -cne 'prepared' -or $j.GetAttribute('requestId') -cne $Request -or $j.GetAttribute('projectPath') -cne $Project -or $j.GetAttribute('projectKey') -cne $key){throw 'phase-missed: journal identity'}
  $changes=@($j.SelectNodes('change'))
  if($changes.Count -ne $cmd.SelectNodes('change').Count -or @($changes|Where-Object {$_.GetAttribute('verified') -ceq 'true'}).Count -lt 1 -or @($changes|Where-Object {$_.GetAttribute('mutation') -ceq 'not-started'}).Count -lt 1){throw 'phase-missed: batch no longer partial'}
  $planned=@($cmd.SelectNodes('change'))
  for($i=0;$i -lt $changes.Count;$i++){
   $actual=$changes[$i];$intent=$planned[$i]
   if($actual.GetAttribute('id') -cne $intent.GetAttribute('id') -or $actual.GetAttribute('field') -cne $intent.GetAttribute('field') -or !$actual.SelectSingleNode('after') -or !$intent.SelectSingleNode('value') -or $actual.SelectSingleNode('after').InnerText -cne $intent.SelectSingleNode('value').InnerText){throw 'phase-missed: journal differs from claimed plan'}
   if($actual.GetAttribute('verified') -ceq 'true' -and (!$actual.SelectSingleNode('actual') -or $actual.SelectSingleNode('actual').InnerText -cne $actual.SelectSingleNode('after').InnerText)){throw 'phase-missed: unverified actual value'}
  }
 }else{
  $locationGuid=[guid]::Empty;if(![guid]::TryParseExact($Location,'D',[ref]$locationGuid) -or $locationGuid -eq [guid]::Empty){throw 'phase-missed: location binding'}
  $j=Read-G4Xml (Join-Path $folder ($Request+'.import.xml'))
  if($j.Name -cne 'import' -or $j.GetAttribute('requestId') -cne $Request -or $j.GetAttribute('projectPath') -cne $Project -or $j.GetAttribute('projectKey') -cne $key){throw 'phase-missed: import identity'}
  $matched=$false;$observer=Read-G4Json (Join-Path $Runtime 'bridge-data\g4-observer.json')
  # Bind the exact newly read buffer, not a preceding observer read.
  if(!$BoundContext -or $BoundContext.ProjectPath -cne $Project -or $BoundContext.Session -cne $Session -or !(NGuid $BoundContext.ObserverNonce)){throw 'phase-missed: missing bound observer context'}
  if($observer.schema -ne 1 -or $observer.ready -isnot [bool] -or !$observer.ready -or $observer.projectName -cne 'CitaviBridgeTest-Matrix' -or $observer.projectPath -cne $Project -or $observer.session -cne $Session -or $observer.observerNonce -cne $BoundContext.ObserverNonce -or $observer.processId -ne $BoundContext.ProcessId -or (Utc ([string]$observer.processStartedUtc)) -ne (Utc ([string]$BoundContext.ProcessStartedUtc)) -or $observer.shellCount -ne 1 -or $observer.engineProjectCount -ne 1){throw 'phase-missed: exact pending observer buffer changed identity'}
  $observerAge=([DateTimeOffset]::UtcNow-(Utc ([string]$observer.observedUtc))).TotalSeconds
  if($observerAge -lt 0 -or $observerAge -gt 3){throw 'phase-missed: pending observer buffer stale or future dated'}
  foreach($attachment in $j.SelectNodes('attachment')){
   $receipt=$attachment.GetAttribute('uploadJournal');if(!$receipt){continue};$full=[IO.Path]::GetFullPath($receipt)
   if([IO.Path]::GetDirectoryName($full) -ine [IO.Path]::GetFullPath($folder) -or [IO.Path]::GetFileName($full) -cnotmatch '\A[a-f0-9]{32}\.upload\.xml\z'){throw 'phase-missed: foreign upload receipt'}
   $upload=Read-G4Xml $full
   if($upload.Name -cne 'cloudAttachmentPrototype' -or $upload.GetAttribute('sdkMutationAttempted') -cne 'true' -or $upload.GetAttribute('ownedLocationId') -cne $Location){continue}
   $reference=$upload.GetAttribute('referenceId')
   if(!$reference -or ($reference -cne $j.GetAttribute('newReferenceId') -and $reference -cne $j.GetAttribute('existingId'))){throw 'phase-missed: foreign upload reference'}
   foreach($pending in @($observer.pendingUploads)){
    $age=([DateTimeOffset]::UtcNow-(Utc ([string]$pending.observedUtc))).TotalSeconds
    if($pending.isRunningOrPending -is [bool] -and $pending.isRunningOrPending -and $pending.referenceId -ceq $reference -and $pending.locationId -ceq $Location -and $age -ge 0 -and $age -le 3){$matched=$true}
   }
  }
  if(!$matched){throw 'phase-missed: no fresh SDK pending evidence for owned upload'}
 }
 if(Test-Path -LiteralPath $response){throw 'phase-missed: request completed during validation'}
}
function Get-G4RecoveryDecision([bool]$WorkerExited,[bool]$WorkerIdentityVerified,[bool]$TimedOut,[bool]$ControllerAlive,[string]$AdapterStatus,[double]$StableUpSeconds,[int]$UpCount) {
 if(!$WorkerIdentityVerified){return 'recovery-unconfirmed'}
 if(!$WorkerExited -and ($TimedOut -or !$ControllerAlive)){return 'terminate-owned-worker'}
 if(!$WorkerExited){return 'wait-worker'}
 if($AdapterStatus -cne 'Up'){return 'enable-and-observe'}
 if($StableUpSeconds -lt 2 -or $UpCount -lt 3){return 'observe-enabled'}
 return 'recovery-observed'
}
function Test-G4TerminalDisableReceipt($Lease,$Finished,$Started,$Invoked,$Permit,[int]$WorkerId,[string]$WorkerStartedUtc,[DateTimeOffset]$Deadline,[DateTimeOffset]$FileWriteUtc,[string]$ExpectedGoUtc){
 try{
  if(!$Finished -or !$Started -or !$Invoked -or !$Permit -or $WorkerId -le 0){return $false}
  foreach($record in @($Finished,$Started,$Invoked,$Permit)){if($record.token -isnot [string] -or $record.token -cne $Lease.token -or ($record.processId -isnot [int] -and $record.processId -isnot [long]) -or $record.processId -ne $WorkerId){return $false}}
  if($Finished.outcome -isnot [string] -or $Finished.outcome -cne 'disable-completed' -or $Finished.disableAttempted -isnot [bool] -or !$Finished.disableAttempted -or $Finished.error -or ($null -ne $Finished.error -and $Finished.error -isnot [string])){return $false}
  foreach($stamp in @($Started.processStartedUtc,$Permit.processStartedUtc,$Started.utc,$Invoked.utc,$Finished.disabledUtc,$Finished.utc)){if($stamp -isnot [string]){return $false}}
  $workerStart=[DateTimeOffset]::Parse($WorkerStartedUtc).ToUniversalTime()
  foreach($record in @($Started,$Permit)){if([Math]::Abs(([DateTimeOffset]::Parse($record.processStartedUtc).ToUniversalTime()-$workerStart).TotalMilliseconds) -gt 1){return $false}}
  $start=[DateTimeOffset]::Parse($Started.utc).ToUniversalTime();$invoke=[DateTimeOffset]::Parse($Invoked.utc).ToUniversalTime();$disabled=[DateTimeOffset]::Parse($Finished.disabledUtc).ToUniversalTime();$finish=[DateTimeOffset]::Parse($Finished.utc).ToUniversalTime()
  if($start -lt $workerStart -or $invoke -lt $start -or $disabled -lt $invoke -or $finish -lt $disabled -or $finish -gt $Deadline -or $FileWriteUtc -lt $finish -or $FileWriteUtc -gt $Deadline){return $false}
  if($ExpectedGoUtc){$go=[DateTimeOffset]::Parse($ExpectedGoUtc).ToUniversalTime();if($Finished.goWrittenUtc -cne $ExpectedGoUtc -or $start -lt $go -or [Math]::Abs(($Deadline-$go).TotalSeconds-6) -gt 0.001){return $false}}
  return $true
 }catch{return $false}
}
function Get-G4WorkerWatchdogSource {
 # Worker and watchdog run as independent OS processes from an immutable run
 # copy. This mitigates late Disable completion; CIM timeout remains explicitly
 # recovery-unconfirmed even after repeated enabled observations.
 $decision=(Get-Command Get-G4RecoveryDecision -CommandType Function).Definition
 $recovery=(Get-Command Get-G4RecoveryCommand -CommandType Function).Definition
 $terminal=(Get-Command Test-G4TerminalDisableReceipt -CommandType Function).Definition
 $source=@'
param([Parameter(Mandatory)][string]$LeasePath,[switch]$Worker)
Set-StrictMode -Version 2
$ErrorActionPreference='Stop'
$lease=ConvertFrom-Json ([IO.File]::ReadAllText($LeasePath));$dir=[IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($LeasePath))
function Json([string]$name,$data){$p=Join-Path $dir $name;$tmp=$p+'.'+[guid]::NewGuid().ToString('N')+'.tmp';$bytes=[Text.UTF8Encoding]::new($false).GetBytes((ConvertTo-Json -Depth 8 $data));$f=[IO.File]::Open($tmp,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read);try{$f.Write($bytes,0,$bytes.Length);$f.Flush($true)}finally{$f.Dispose()};[IO.File]::Move($tmp,$p)}
function Event([string]$name){$line=ConvertTo-Json -Compress @{event=$name;utc=$(if($name -ceq 'disabled' -and $disabledUtc){$disabledUtc}else{[DateTime]::UtcNow.ToString('o')});phaseHit=$phaseHit;observedPhaseUtc=$observedPhaseUtc;responseAlreadyPresent=$responseAlreadyPresent;faultId=$lease.faultId;adapterGuid=$lease.adapterGuid;projectPath=$lease.projectPath;session=$lease.session};$bytes=[Text.UTF8Encoding]::new($false).GetBytes($line+"`n");$f=[IO.File]::Open((Join-Path $dir 'events.ndjson'),[IO.FileMode]::Append,[IO.FileAccess]::Write,[IO.FileShare]::Read);try{$f.Write($bytes,0,$bytes.Length);$f.Flush($true)}finally{$f.Dispose()}}
function Adapter {$all=@(Get-NetAdapter -IncludeHidden -ErrorAction Stop|Where-Object {[guid]$_.InterfaceGuid -eq [guid]$lease.adapterGuid});if($all.Count -ne 1){throw 'Adapter identity unavailable'};return $all[0]}
function Alive([int]$id,[string]$start){$p=Get-Process -Id $id -ErrorAction SilentlyContinue;if(!$p){return $false};return [Math]::Abs(($p.StartTime.ToUniversalTime()-[DateTime]::Parse($start).ToUniversalTime()).TotalMilliseconds) -le 1}
$prewarm=$null -ne $lease.PSObject.Properties['prewarm'] -and $lease.prewarm -eq $true
$boundaryModule=$null;$triggerObservedUtc=$null;$goWrittenUtc=$null;$goToDisabledMilliseconds=$null
$faultJobStartedUtc=if($lease.PSObject.Properties['faultJobStartedUtc']){$lease.faultJobStartedUtc}else{$null}
$faultDuringPhaseEndedAfter=$false;$uploadPendingBeforeDisableUtc=$null;$uploadPendingAfterDisableUtc=$null;$uploadEndedObservedUtc=$null;$requestResponseObservedUtc=$null;$ownedReferenceId=$null;$ownedLocationId=$null
function ReadUploadBuffer {
 if(!$lease.PSObject.Properties['phase'] -or $lease.phase -cne 'upload-pending' -or !$lease.PSObject.Properties['citaviProcessId'] -or !$lease.PSObject.Properties['citaviProcessStartedUtc']){return $null}
 try{
  $path=Join-Path $lease.runtime 'bridge-data\g4-observer.json';$stream=[IO.File]::Open($path,[IO.FileMode]::Open,[IO.FileAccess]::Read,([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
  try{if($stream.Length -gt 1048576){return $null};$reader=[IO.StreamReader]::new($stream,[Text.UTF8Encoding]::new($false,$true));try{$o=ConvertFrom-Json $reader.ReadToEnd()}finally{$reader.Dispose()}}finally{$stream.Dispose()}
  if($o.schema -ne 1 -or $o.ready -isnot [bool] -or !$o.ready -or $o.projectName -cne 'CitaviBridgeTest-Matrix' -or $o.projectPath -cne $lease.projectPath -or $o.session -cne $lease.session -or $o.observerNonce -cne $lease.observerNonce -or $o.processId -ne $lease.citaviProcessId -or [DateTimeOffset]::Parse($o.processStartedUtc) -ne [DateTimeOffset]::Parse($lease.citaviProcessStartedUtc) -or $o.shellCount -ne 1 -or $o.engineProjectCount -ne 1 -or !$o.PSObject.Properties['pendingUploads']){return $null}
  if($o.pendingUploads -isnot [array]){return $null}
  $bufferUtc=[DateTimeOffset]::Parse($o.observedUtc).ToUniversalTime();$age=([DateTimeOffset]::UtcNow-$bufferUtc).TotalSeconds;if($age -lt 0 -or $age -gt 3){return $null}
  $locationItems=@($o.pendingUploads|Where-Object {$_.locationId -ceq $lease.locationId})
  if($locationItems.Count -gt 1){return $null}
  foreach($item in $locationItems){
   if($item.isRunningOrPending -isnot [bool] -or $item.referenceId -isnot [string] -or !$item.referenceId -or ($ownedReferenceId -and $item.referenceId -cne $ownedReferenceId)){return $null}
  }
  $matches=@($locationItems|Where-Object {$_.isRunningOrPending})
  if($matches.Count -gt 1){return $null}
  if($matches.Count -eq 1){
   $pending=$matches[0];$pendingUtc=[DateTimeOffset]::Parse($pending.observedUtc).ToUniversalTime();$pendingAge=([DateTimeOffset]::UtcNow-$pendingUtc).TotalSeconds
   if(!$pending.referenceId -or $pendingAge -lt 0 -or $pendingAge -gt 3 -or $pendingUtc -gt $bufferUtc){return $null}
   return @{pending=$true;referenceId=[string]$pending.referenceId;locationId=[string]$pending.locationId;pendingUtc=$pendingUtc.UtcDateTime.ToString('o');bufferUtc=$bufferUtc.UtcDateTime.ToString('o')}
  }
  return @{pending=$false;locationId=[string]$lease.locationId;bufferUtc=$bufferUtc.UtcDateTime.ToString('o')}
 }catch{return $null}
}
function ObserveUploadCompletion {
 if(!$lease.PSObject.Properties['phase'] -or $lease.phase -cne 'upload-pending' -or !$disabledUtc -or !$uploadPendingBeforeDisableUtc -or !$ownedReferenceId -or !$ownedLocationId){return}
 $sample=ReadUploadBuffer;if(!$sample){return}
 $disabledTime=[DateTimeOffset]::Parse($disabledUtc).ToUniversalTime()
 if($sample.pending){
  if($sample.referenceId -ceq $ownedReferenceId -and $sample.locationId -ceq $ownedLocationId -and [DateTimeOffset]::Parse($sample.pendingUtc) -ge $disabledTime -and [DateTimeOffset]::Parse($sample.bufferUtc) -ge $disabledTime){Set-Variable -Scope 1 -Name uploadPendingAfterDisableUtc -Value $sample.pendingUtc}
  return
 }
 if(!$uploadPendingAfterDisableUtc -or $sample.locationId -cne $ownedLocationId -or [DateTimeOffset]::Parse($sample.bufferUtc) -le [DateTimeOffset]::Parse($uploadPendingAfterDisableUtc)){return}
 Set-Variable -Scope 1 -Name uploadEndedObservedUtc -Value $sample.bufferUtc
 $response=Join-Path $lease.runtime ('bridge-data\'+$lease.session+'\'+$lease.requestId+'.response.xml')
 if(!(Test-Path -LiteralPath $response)){return}
 try{
  $cfg=[Xml.XmlReaderSettings]::new();$cfg.DtdProcessing=[Xml.DtdProcessing]::Prohibit;$cfg.XmlResolver=$null;$cfg.MaxCharactersInDocument=4194304
  $reader=[Xml.XmlReader]::Create($response,$cfg);$responseDoc=[Xml.XmlDocument]::new();$responseDoc.XmlResolver=$null
  try{$responseDoc.Load($reader)}finally{$reader.Dispose()};$node=$responseDoc.DocumentElement
  if($node.Name -cne 'result' -or $node.GetAttribute('requestId') -cne $lease.requestId -or $node.GetAttribute('session') -cne $lease.session -or $node.GetAttribute('projectPath') -cne $lease.projectPath -or $node.GetAttribute('projectKey') -cne $lease.projectPath.Substring(6)){return}
  Set-Variable -Scope 1 -Name requestResponseObservedUtc -Value (Get-Item -LiteralPath $response).LastWriteTimeUtc.ToString('o')
 }catch{return}
 $beforeTime=[DateTimeOffset]::Parse($uploadPendingBeforeDisableUtc).ToUniversalTime();$afterTime=[DateTimeOffset]::Parse($uploadPendingAfterDisableUtc).ToUniversalTime();$endTime=[DateTimeOffset]::Parse($uploadEndedObservedUtc).ToUniversalTime()
 Set-Variable -Scope 1 -Name faultDuringPhaseEndedAfter -Value ($beforeTime -le $disabledTime -and $afterTime -ge $disabledTime -and $endTime -gt $afterTime -and $requestResponseObservedUtc -and [DateTimeOffset]::Parse($requestResponseObservedUtc) -gt $disabledTime)
}

function LoadBoundaryModule {
 $hash=(Get-FileHash -LiteralPath $lease.modulePath -Algorithm SHA256).Hash;if($hash -cne $lease.moduleSha256){throw 'Module provenance changed'}
 $script:boundaryModule=Import-Module $lease.modulePath -PassThru
}
function Boundary {
 $hash=(Get-FileHash -LiteralPath $lease.modulePath -Algorithm SHA256).Hash;if($hash -cne $lease.moduleSha256 -or !$script:boundaryModule){throw 'Module provenance changed or not loaded'}
 & $script:boundaryModule {param($l,$warm)
  $c=Get-G4Context $l.runtime $l.projectPath $l.session $l.observerNonce
  Assert-G4Phase $l.runtime $l.projectPath $l.session $l.requestId $l.phase $l.locationId $c
  if($warm -and $l.phase){
   $cmd=Read-G4Xml (Join-Path $l.runtime ('bridge-data\'+$l.session+'\'+$l.requestId+'.claimed.xml'))
   if($l.phase -ceq 'batch-partial'){$values=@($cmd.SelectNodes('change/value'))}else{$values=@($cmd.SelectNodes('record/field[@name="Title"]'))}
   if(!$values.Count -or @($values|Where-Object {$_.InnerText -cne $l.expectedMarker}).Count){throw 'phase-missed: request marker differs from prepared worker'}
  }
 } $lease $prewarm
}
function ReadGo {
 $go=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $dir 'go.json')))
 $arm=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $dir 'arm.json')))
 if($go.schema -ne 1 -or $go.token -cne $lease.token -or $go.faultId -cne $lease.faultId -or $go.projectPath -cne $lease.projectPath -or $go.session -cne $lease.session -or $go.marker -cne $lease.expectedMarker -or $go.phase -cne $lease.phase){throw 'phase-missed: foreign go binding'}
 foreach($key in @('token','faultId','projectPath','session','requestId','phase','locationId','marker','goWrittenUtc','faultJobStartedUtc','triggerObservedUtc')){if([string]$arm.$key -cne [string]$go.$key){throw 'phase-missed: arm/go binding differs'}}
 if($lease.phase){if($go.requestId -cnotmatch '\A[a-f0-9]{32}\z'){throw 'phase-missed: missing request in go'}}elseif($go.requestId -or $go.locationId){throw 'phase-missed: unexpected request in no-phase go'}
 $written=[DateTimeOffset]::Parse($go.goWrittenUtc).ToUniversalTime();$age=([DateTimeOffset]::UtcNow-$written).TotalSeconds
 if($age -lt 0 -or $age -gt 3 -or $written -lt [DateTimeOffset]::Parse($lease.createdUtc).ToUniversalTime() -or $written -gt [DateTimeOffset]::Parse($lease.preGoDeadlineUtc).ToUniversalTime() -or $go.faultJobStartedUtc -cne $lease.faultJobStartedUtc){throw 'phase-missed: stale go'}
 if($lease.phase -and (!$go.triggerObservedUtc -or [DateTimeOffset]::Parse($go.triggerObservedUtc).ToUniversalTime() -gt $written)){throw 'phase-missed: trigger timestamp missing or after go'}
 return $go
}
function Decision {__DECISION__}
function RecoveryCommand {__RECOVERY__}
function TerminalDisableReceipt {__TERMINAL__}
function Cancelled {
 foreach($name in @('cancel-before-start.json','cancel.json')){
  $path=Join-Path $dir $name;if(!(Test-Path -LiteralPath $path)){continue}
  $c=ConvertFrom-Json ([IO.File]::ReadAllText($path))
  if($c.schema -ne 1 -or $c.faultId -cne $lease.faultId -or $c.projectPath -cne $lease.projectPath -or $c.session -cne $lease.session -or ($name -ceq 'cancel.json' -and $c.token -cne $lease.token)){throw 'Cancellation identity mismatch'}
  return $true
 }
 return $false
}
if($lease.schema -ne 2 -or $lease.token -cnotmatch '\A[a-f0-9]{32}\z' -or $lease.faultId -cnotmatch '\A[a-f0-9]{32}\z' -or $lease.seconds -lt 5 -or $lease.seconds -gt 30 -or [guid]$lease.adapterGuid -eq [guid]::Empty){throw 'Invalid immutable worker lease'}
if($Worker){
 $outcome='not-started';$errorText=$null;$disableAttempted=$false;$phaseHit=$null;$phaseError=$null;$observedPhaseUtc=$null;$disabledUtc=$null;$responseAlreadyPresent=$false
 try{
  if(Cancelled){throw 'phase-missed: fault cancelled before worker start'}
  $end=[DateTime]::UtcNow.AddSeconds(2);$permitPath=Join-Path $dir 'worker-permit.json'
  while(!(Test-Path -LiteralPath $permitPath)){if([DateTime]::UtcNow -ge $end){throw 'No worker permit'};Start-Sleep -Milliseconds 20}
  $permit=ConvertFrom-Json ([IO.File]::ReadAllText($permitPath));$self=Get-Process -Id $PID
  if($permit.token -cne $lease.token -or $permit.processId -ne $PID -or !(Alive $PID $permit.processStartedUtc) -or !(Alive $permit.watchdogId $permit.watchdogStartedUtc)){throw 'Worker/watchdog identity mismatch'}
  LoadBoundaryModule
  if($prewarm){
   Import-Module NetAdapter -ErrorAction Stop
   $a=Adapter;if([string]$a.Status -cne 'Up'){throw 'Originally UP adapter changed before worker readiness'}
   if([DateTimeOffset]::UtcNow -ge [DateTimeOffset]::Parse($lease.workerReadyDeadlineUtc)){throw 'Prepared worker readiness deadline elapsed'}
   Json 'worker-ready.json' @{schema=1;token=$lease.token;faultId=$lease.faultId;projectPath=$lease.projectPath;session=$lease.session;adapterGuid=$lease.adapterGuid;marker=$lease.expectedMarker;phase=$lease.phase;workerProcessId=$PID;workerProcessStartedUtc=$self.StartTime.ToUniversalTime().ToString('o');watchdogProcessId=$permit.watchdogId;watchdogProcessStartedUtc=$permit.watchdogStartedUtc;readyUtc=[DateTime]::UtcNow.ToString('o')}
   $preGoEnd=[DateTimeOffset]::Parse($lease.preGoDeadlineUtc).UtcDateTime
   while(!(Test-Path -LiteralPath (Join-Path $dir 'go.json'))){if(Cancelled){throw 'phase-missed: fault cancelled before go'};if(!(Alive $lease.controllerId $lease.controllerStartedUtc) -or !(Alive $permit.watchdogId $permit.watchdogStartedUtc)){throw 'Controller or watchdog absent before go'};if([DateTime]::UtcNow -ge $preGoEnd){throw 'No go before prepared-worker deadline'};Start-Sleep -Milliseconds 20}
   $go=ReadGo;$lease.requestId=$go.requestId;$lease.locationId=$go.locationId;$triggerObservedUtc=$go.triggerObservedUtc;$goWrittenUtc=$go.goWrittenUtc
   $latestDisable=[DateTimeOffset]::Parse($goWrittenUtc).UtcDateTime.AddSeconds(4)
  }else{$latestDisable=[DateTime]::Parse($permit.latestDisableUtc).ToUniversalTime()}
  if([DateTime]::UtcNow -ge $latestDisable){throw 'Worker start deadline elapsed'}
  $a=Adapter;if([string]$a.Status -cne 'Up'){throw 'Originally UP adapter changed before disable'}
  if([DateTime]::UtcNow -ge $latestDisable){throw 'Boundary missed disable deadline'}
  Json 'disable-start.json' @{token=$lease.token;processId=$PID;processStartedUtc=$self.StartTime.ToUniversalTime().ToString('o');utc=[DateTime]::UtcNow.ToString('o')}
  # Last operation before Disable is fresh identity plus typed phase validation.
  if($prewarm -and (!(Alive $lease.controllerId $lease.controllerStartedUtc) -or !(Alive $permit.watchdogId $permit.watchdogStartedUtc))){throw 'Controller or watchdog absent before boundary'}
  Boundary
  if($lease.phase -ceq 'upload-pending'){
   $pending=ReadUploadBuffer
   if($pending -and $pending.pending){$uploadPendingBeforeDisableUtc=$pending.pendingUtc;$ownedReferenceId=$pending.referenceId;$ownedLocationId=$pending.locationId}
  }
  if(Cancelled){throw 'phase-missed: fault cancelled before disable'}
  if([DateTime]::UtcNow -ge $latestDisable){throw 'Boundary missed disable deadline'}
  # Durable intent is conservative: an invoked CIM call can outlive a thrown
  # error or its worker process. Never call that a harmless missed phase.
  Json 'disable-invoked.json' @{token=$lease.token;processId=$PID;utc=[DateTime]::UtcNow.ToString('o')}
  $disableAttempted=$true
  $a|Disable-NetAdapter -Confirm:$false -ErrorAction Stop
  $after=Adapter;if([string]$after.Status -cne 'Disabled'){throw 'Disable not observed'}
  $disabledUtc=[DateTime]::UtcNow.ToString('o');if($goWrittenUtc){$goToDisabledMilliseconds=([DateTimeOffset]::Parse($disabledUtc)-[DateTimeOffset]::Parse($goWrittenUtc)).TotalMilliseconds}
  if($lease.phase){
   $observedPhaseUtc=[DateTime]::UtcNow.ToString('o')
   $responseAlreadyPresent=Test-Path -LiteralPath (Join-Path $lease.runtime ('bridge-data\'+$lease.session+'\'+$lease.requestId+'.response.xml'))
   try{Boundary;$phaseHit=$true}catch{$phaseHit=$false;$phaseError=$_.Exception.Message}
   ObserveUploadCompletion
  }
  $outcome='disable-completed'
 }catch{$outcome='worker-failed';$errorText=$_.Exception.Message}
 finally{Json 'disable-finished.json' @{triggerObservedUtc=$triggerObservedUtc;faultJobStartedUtc=$faultJobStartedUtc;goWrittenUtc=$goWrittenUtc;goToDisabledMilliseconds=$goToDisabledMilliseconds;faultDuringPhaseEndedAfter=$faultDuringPhaseEndedAfter;uploadPendingBeforeDisableUtc=$uploadPendingBeforeDisableUtc;uploadPendingAfterDisableUtc=$uploadPendingAfterDisableUtc;uploadEndedObservedUtc=$uploadEndedObservedUtc;requestResponseObservedUtc=$requestResponseObservedUtc;ownedReferenceId=$ownedReferenceId;ownedLocationId=$ownedLocationId;token=$lease.token;processId=$PID;outcome=$outcome;disableAttempted=$disableAttempted;phaseHit=$phaseHit;phaseError=$phaseError;observedPhaseUtc=$observedPhaseUtc;disabledUtc=$disabledUtc;responseAlreadyPresent=$responseAlreadyPresent;error=$errorText;utc=[DateTime]::UtcNow.ToString('o')}}
 return
}
$child=$null;$childStarted=$null;$originalUp=$false;$workerExited=$false;$identityVerified=$true;$uncertain=$false;$disabled=$false;$disableConfirmed=$false;$why='not-armed';$errorText=$null;$upSince=$null;$upCount=0;$observed=$false;$phaseHit=$null;$observedPhaseUtc=$null;$disabledUtc=$null;$responseAlreadyPresent=$false;$finished=$null;$terminalCompletionAccepted=$false;$workerStopDecisionUtc=$null;$workerStopDecisionBasis=$null
try{
 if(Cancelled){throw 'phase-missed: fault cancelled before watchdog start'}
 if(!(Alive $lease.controllerId $lease.controllerStartedUtc)){throw 'Controller is absent'}
 $a=Adapter;if([string]$a.Status -cne 'Up'){throw 'Adapter was not originally UP'};$originalUp=$true
 $self=Get-Process -Id $PID
 Json 'ready.json' @{token=$lease.token;processId=$PID;processStartedUtc=$self.StartTime.ToUniversalTime().ToString('o');controllerId=$lease.controllerId;adapterGuid=$lease.adapterGuid;originalStatus='Up';protocol=2;faultId=$lease.faultId;projectPath=$lease.projectPath;session=$lease.session}
 $armPath=Join-Path $dir 'arm.json';$armUntil=[DateTime]::UtcNow.AddSeconds(8)
 while(!$prewarm -and !(Test-Path -LiteralPath $armPath)){if(Cancelled){throw 'phase-missed: fault cancelled before arm'};if([DateTime]::UtcNow -ge $armUntil -or !(Alive $lease.controllerId $lease.controllerStartedUtc)){throw 'Not armed by live controller'};Start-Sleep -Milliseconds 20}
 if(Cancelled){throw 'phase-missed: fault cancelled before worker creation'}
 if(!$prewarm){$arm=ConvertFrom-Json ([IO.File]::ReadAllText($armPath));if($arm.token -cne $lease.token){throw 'Arm token mismatch'}}
 $exe=Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
 $child=Start-Process -FilePath $exe -ArgumentList @('-NoProfile','-NonInteractive','-File',('"'+$PSCommandPath+'"'),'-LeasePath',('"'+$LeasePath+'"'),'-Worker') -WindowStyle Hidden -PassThru
 $childStarted=$child.StartTime.ToUniversalTime().ToString('o');$self=Get-Process -Id $PID;$workerDeadline=if($prewarm){[DateTimeOffset]::Parse($lease.preGoDeadlineUtc).UtcDateTime}else{[DateTime]::UtcNow.AddSeconds(6)}
 Json 'worker-permit.json' @{token=$lease.token;processId=$child.Id;processStartedUtc=$childStarted;watchdogId=$PID;watchdogStartedUtc=$self.StartTime.ToUniversalTime().ToString('o');latestDisableUtc=[DateTime]::UtcNow.AddSeconds(4).ToString('o')}
 $why='worker-running'
 while($true){
  if($prewarm -and !$goWrittenUtc -and (Test-Path -LiteralPath (Join-Path $dir 'go.json'))){
   $go=ReadGo;$lease.requestId=$go.requestId;$lease.locationId=$go.locationId;$triggerObservedUtc=$go.triggerObservedUtc;$goWrittenUtc=$go.goWrittenUtc;$workerDeadline=[DateTimeOffset]::Parse($goWrittenUtc).UtcDateTime.AddSeconds(6)
  }
  $child.Refresh();$workerExited=$child.HasExited
  if($workerExited){break}
  if(!(Alive $child.Id $childStarted)){$identityVerified=$false;$uncertain=$true;throw 'Worker identity became unverified'}
  $deadlineReached=[DateTime]::UtcNow -ge $workerDeadline
  $controllerMissing=!$deadlineReached -and !(Alive $lease.controllerId $lease.controllerStartedUtc)
  if($deadlineReached -or $controllerMissing){
   $workerStopDecisionUtc=[DateTime]::UtcNow.ToString('o');$workerStopDecisionBasis=if($deadlineReached){'deadline-reached'}else{'controller-not-alive'}
   # A flushed, atomically published completion can precede process teardown.
   # Validate the finished CIM operation before classifying the owned process
   # timeout. Missing/late/foreign evidence retains the conservative path.
   $finishPath=Join-Path $dir 'disable-finished.json'
   if(Test-Path -LiteralPath $finishPath){try{
    $paths=@($finishPath,(Join-Path $dir 'disable-start.json'),(Join-Path $dir 'disable-invoked.json'),(Join-Path $dir 'worker-permit.json'))
    if(@($paths|Where-Object {!(Test-Path -LiteralPath $_) -or (Get-Item -LiteralPath $_).Length -gt 32768}).Count -eq 0){
     $candidate=ConvertFrom-Json ([IO.File]::ReadAllText($finishPath));$startReceipt=ConvertFrom-Json ([IO.File]::ReadAllText($paths[1]));$invokeReceipt=ConvertFrom-Json ([IO.File]::ReadAllText($paths[2]));$permitReceipt=ConvertFrom-Json ([IO.File]::ReadAllText($paths[3]))
     if(TerminalDisableReceipt $lease $candidate $startReceipt $invokeReceipt $permitReceipt $child.Id $childStarted ([DateTimeOffset]$workerDeadline) ([DateTimeOffset](Get-Item -LiteralPath $finishPath).LastWriteTimeUtc) $goWrittenUtc){$finished=$candidate;$terminalCompletionAccepted=$true}
    }
   }catch{}}
   $uncertain=!$terminalCompletionAccepted;$why=if($terminalCompletionAccepted){'worker-teardown-after-terminal-completion'}else{'worker-timeout-or-controller-death'}
   # Only the exact independently spawned worker object is eligible. Reused PID
   # or unknown identity is never killed, and never becomes a success result.
   $child.Refresh();if($terminalCompletionAccepted -and $child.HasExited){$workerExited=$true;break}
   if(!(Alive $child.Id $childStarted)){$identityVerified=$false;throw 'Owned worker identity lost'}
   $child.Kill();if(!$child.WaitForExit(2000)){throw 'Owned worker termination unconfirmed'};$workerExited=$true;break
  }
  Start-Sleep -Milliseconds 30
 }
 $finishedPath=Join-Path $dir 'disable-finished.json'
 if(!$uncertain -and (Test-Path -LiteralPath $finishedPath)){
  if(!$finished){$finished=ConvertFrom-Json ([IO.File]::ReadAllText($finishedPath))}
  foreach($field in @('triggerObservedUtc','faultJobStartedUtc','goWrittenUtc','goToDisabledMilliseconds','faultDuringPhaseEndedAfter','uploadPendingBeforeDisableUtc','uploadPendingAfterDisableUtc','uploadEndedObservedUtc','requestResponseObservedUtc','ownedReferenceId','ownedLocationId')){if($finished.PSObject.Properties[$field]){Set-Variable -Name $field -Value $finished.$field}}
  if($finished.token -ceq $lease.token -and $finished.processId -eq $child.Id -and $finished.outcome -ceq 'disable-completed' -and [string](Adapter).Status -ceq 'Disabled'){
   $disabled=$true;$disableConfirmed=$true;$phaseHit=$finished.phaseHit;$observedPhaseUtc=$finished.observedPhaseUtc;$disabledUtc=$finished.disabledUtc;$responseAlreadyPresent=$finished.responseAlreadyPresent;Event 'disabled';$why='fault-duration';$until=[DateTime]::UtcNow.AddSeconds($lease.seconds)
   while([DateTime]::UtcNow -lt $until){ObserveUploadCompletion;if(Cancelled){$why='cancelled';break};if(!(Alive $lease.controllerId $lease.controllerStartedUtc)){$why='controller-dead';break};Start-Sleep -Milliseconds 50}
  }else{$why='phase-missed-or-worker-failed';$errorText=$finished.error;if((Test-Path -LiteralPath (Join-Path $dir 'disable-invoked.json')) -or $finished.disableAttempted){$uncertain=$true;$why='disable-invoked-without-confirmed-completion'}}
 }elseif(!$uncertain){$uncertain=$true;$why='worker-finish-unconfirmed'}
}catch{$errorText=$_.Exception.Message;$why='recovery-required'}
finally{
 # No deadline-only exit while a verified worker can still complete Disable.
 if($child -and !$workerExited){
  $uncertain=$true
  try{$child.Refresh();if(!$child.HasExited){if(!(Alive $child.Id $childStarted)){$identityVerified=$false;throw 'Worker identity unavailable'};$child.Kill();if(!$child.WaitForExit(2000)){throw 'Worker still running'}};$workerExited=$true}catch{$errorText=$_.Exception.Message}
 }
 # No worker and no durable permission/invocation means no fault could start.
 # Do not manufacture a recovery attempt or wait through a recovery grace.
 $disableInvoked=Test-Path -LiteralPath (Join-Path $dir 'disable-invoked.json')
 if($finished -and $finished.PSObject.Properties['disableAttempted'] -and $finished.disableAttempted){$disableInvoked=$true}
 $noWorker=$null -eq $child -and !(Test-Path -LiteralPath (Join-Path $dir 'worker-permit.json')) -and !$disableInvoked
 $goIssued=(Test-Path -LiteralPath (Join-Path $dir 'arm.json')) -and (Test-Path -LiteralPath (Join-Path $dir 'go.json'))
 $finishedNoDisable=$finished -and $child -and $finished.PSObject.Properties['token'] -and $finished.PSObject.Properties['processId'] -and $finished.token -ceq $lease.token -and $finished.processId -eq $child.Id -and $finished.PSObject.Properties['disableAttempted'] -and $finished.disableAttempted -is [bool] -and !$finished.disableAttempted
 $safeWorker=$prewarm -and $child -and $workerExited -and $identityVerified -and !$disableInvoked -and (!$goIssued -or $finishedNoDisable)
 if($goIssued -and !$disableInvoked -and !$finishedNoDisable){$uncertain=$true}
 if($noWorker -or $safeWorker){
  $adapterUp=$false
  try{$adapterUp=[string](Adapter).Status -ceq 'Up'}catch{$errorText=$_.Exception.Message}
  $state=if(!$adapterUp){'recovery-unconfirmed'}elseif($goIssued){'no-disable-invoked'}else{'not-armed-no-fault'}
  Json 'watchdog-result.json' @{triggerObservedUtc=$triggerObservedUtc;faultJobStartedUtc=$faultJobStartedUtc;goWrittenUtc=$goWrittenUtc;goToDisabledMilliseconds=$goToDisabledMilliseconds;faultDuringPhaseEndedAfter=$faultDuringPhaseEndedAfter;uploadPendingBeforeDisableUtc=$uploadPendingBeforeDisableUtc;uploadPendingAfterDisableUtc=$uploadPendingAfterDisableUtc;uploadEndedObservedUtc=$uploadEndedObservedUtc;requestResponseObservedUtc=$requestResponseObservedUtc;ownedReferenceId=$ownedReferenceId;ownedLocationId=$ownedLocationId;schema=2;goIssued=$goIssued;token=$lease.token;faultId=$lease.faultId;projectPath=$lease.projectPath;session=$lease.session;state=$state;adapterGuid=$lease.adapterGuid;workerCreated=($null -ne $child);terminalCompletionAccepted=$terminalCompletionAccepted;workerStopDecisionUtc=$workerStopDecisionUtc;workerStopDecisionBasis=$workerStopDecisionBasis;disableInvoked=$false;networkFaultAttempted=$false;restoreAttempted=$false;administrativelyRestored=$false;enabledObserved=$adapterUp;workerExited=$true;workerIdentityVerified=$true;uncertainCimCompletion=$false;phaseHit=$null;observedPhaseUtc=$null;disabledUtc=$null;responseAlreadyPresent=$false;reason=$why;error=$errorText;manualRecoveryCommand=(RecoveryCommand ([guid]$lease.adapterGuid));completedUtc=[DateTime]::UtcNow.ToString('o');remoteVerified=$false}
 }else{

 if(!$disableConfirmed -and (Test-Path -LiteralPath (Join-Path $dir 'disable-invoked.json'))){$uncertain=$true}
 if($originalUp){
  $recoveryEnd=[DateTime]::UtcNow.AddSeconds(12)
  do{
   try{
    $a=Adapter
    # Reapply enable after every late disabled observation, including the first
    # observation after the independent worker has definitively exited.
    if([string]$a.Status -cne 'Up'){$a|Enable-NetAdapter -Confirm:$false -ErrorAction Stop;$upSince=$null;$upCount=0}
    else{if(!$upSince){$upSince=[DateTime]::UtcNow};$upCount++}
    $stable=if($upSince){([DateTime]::UtcNow-$upSince).TotalSeconds}else{0}
    $decision=Decision $workerExited $identityVerified $false $true ([string]$a.Status) $stable $upCount
    if($decision -ceq 'recovery-observed'){$observed=$true;if(!$uncertain){break}}
   }catch{$errorText=$_.Exception.Message;$upSince=$null;$upCount=0}
   Start-Sleep -Milliseconds 150
  }while([DateTime]::UtcNow -lt $recoveryEnd)
 }
 $ok=$originalUp -and $observed -and $workerExited -and $identityVerified -and !$uncertain
 $state=if($ok){'recovery-observed'}else{'recovery-unconfirmed'}
 if($originalUp){try{Event 'restore-attempted'}catch{}}
 $recoveryCommand=RecoveryCommand ([guid]$lease.adapterGuid)
 Json 'watchdog-result.json' @{triggerObservedUtc=$triggerObservedUtc;faultJobStartedUtc=$faultJobStartedUtc;goWrittenUtc=$goWrittenUtc;goToDisabledMilliseconds=$goToDisabledMilliseconds;faultDuringPhaseEndedAfter=$faultDuringPhaseEndedAfter;uploadPendingBeforeDisableUtc=$uploadPendingBeforeDisableUtc;uploadPendingAfterDisableUtc=$uploadPendingAfterDisableUtc;uploadEndedObservedUtc=$uploadEndedObservedUtc;requestResponseObservedUtc=$requestResponseObservedUtc;ownedReferenceId=$ownedReferenceId;ownedLocationId=$ownedLocationId;schema=2;goIssued=$goIssued;token=$lease.token;faultId=$lease.faultId;projectPath=$lease.projectPath;session=$lease.session;phaseHit=$phaseHit;observedPhaseUtc=$observedPhaseUtc;disabledUtc=$disabledUtc;responseAlreadyPresent=$responseAlreadyPresent;state=$state;adapterGuid=$lease.adapterGuid;workerCreated=($null -ne $child);terminalCompletionAccepted=$terminalCompletionAccepted;workerStopDecisionUtc=$workerStopDecisionUtc;workerStopDecisionBasis=$workerStopDecisionBasis;disableInvoked=$disableInvoked;restoreAttempted=$originalUp;administrativelyRestored=$ok;enabledObserved=$observed;workerExited=$workerExited;workerIdentityVerified=$identityVerified;uncertainCimCompletion=$uncertain;networkFaultAttempted=$disabled;reason=$why;error=$errorText;manualRecoveryCommand=$recoveryCommand;completedUtc=[DateTime]::UtcNow.ToString('o');remoteVerified=$false}
 }
}
'@
 return $source.Replace('__DECISION__',$decision).Replace('__RECOVERY__',$recovery).Replace('__TERMINAL__',$terminal)
}
function Invoke-G4WorkerNetwork([string]$Runtime,[string]$Project,[string]$Session,[string]$Nonce,[string]$FaultId,[guid]$AdapterGuid,[int]$Seconds,[string]$Request,[string]$Phase,[string]$Location,[bool]$Prewarm=$false,[string]$Marker,[string]$FaultJobStartedUtc) {
 Require-G4Admin
 $context=Get-G4FaultContext $Runtime $Project $Session $Nonce $Phase
 if(!$Prewarm){Assert-G4Phase $Runtime $Project $Session $Request $Phase $Location $context}elseif($Request -or $Location){throw 'Prepared worker cannot bind a request before go'}
 $adapter=Adapter-ByGuid $AdapterGuid.ToString('D');if([string]$adapter.Status -cne 'Up'){throw 'Only an originally UP adapter may be interrupted'}
 $run=New-G4Run $Runtime $FaultId
 Assert-G4StartNotCancelled $run $Project $Session $FaultId
 $moduleCopy=Join-Path $run 'fault-module.psm1';[IO.File]::Copy($script:G4ModulePath,$moduleCopy,$false)
 $sourcePath=Join-Path $run 'worker-watchdog.ps1';[IO.File]::WriteAllText($sourcePath,(Get-G4WorkerWatchdogSource),[Text.UTF8Encoding]::new($true))
 $token=[guid]::NewGuid().ToString('N');$controller=Get-Process -Id $PID
 $created=[DateTimeOffset]::UtcNow;if(!$FaultJobStartedUtc){$FaultJobStartedUtc=$created.ToString('o')}
 $lease=@{schema=2;createdUtc=$created.ToString('o');workerReadyDeadlineUtc=$created.AddSeconds(20).ToString('o');preGoDeadlineUtc=$created.AddSeconds(60).ToString('o');terminalDeadlineUtc=$created.AddSeconds($Seconds+80).ToString('o');prewarm=$Prewarm;expectedMarker=$Marker;faultJobStartedUtc=$FaultJobStartedUtc;token=$token;faultId=$FaultId;adapterGuid=$AdapterGuid.ToString('D');seconds=$Seconds;controllerId=$PID;controllerStartedUtc=$controller.StartTime.ToUniversalTime().ToString('o');runtime=$Runtime;projectPath=$Project;session=$Session;observerNonce=$Nonce;citaviProcessId=$context.ProcessId;citaviProcessStartedUtc=$context.ProcessStartedUtc;requestId=$Request;phase=$Phase;locationId=$Location;modulePath=$moduleCopy;moduleSha256=(Get-FileHash -LiteralPath $moduleCopy -Algorithm SHA256).Hash}
 $leasePath=Join-Path $run 'lease.json';Write-G4Json $leasePath $lease
 $exe=Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
 $watchdog=Start-Process -FilePath $exe -ArgumentList @('-NoProfile','-NonInteractive','-File',('"'+$sourcePath+'"'),'-LeasePath',('"'+$leasePath+'"')) -WindowStyle Hidden -PassThru
 $armed=$false
 try{
  $until=[DateTime]::UtcNow.AddSeconds(5);$readyPath=Join-Path $run 'ready.json'
  while(!(Test-Path -LiteralPath $readyPath)){$watchdog.Refresh();if($watchdog.HasExited -or [DateTime]::UtcNow -ge $until){throw 'Watchdog readiness missing; no disable armed'};Start-Sleep -Milliseconds 25}
  $ready=Read-G4Json $readyPath;$watchdog.Refresh()
  if($watchdog.HasExited -or $ready.token -cne $token -or $ready.protocol -ne 2 -or $ready.processId -ne $watchdog.Id -or $ready.controllerId -ne $PID -or $ready.adapterGuid -cne $AdapterGuid.ToString('D')){throw 'Watchdog readiness identity mismatch'}
  Assert-G4StartNotCancelled $run $Project $Session $FaultId
  if($Prewarm){
   $workerReady=Join-Path $run 'worker-ready.json';$readyEnd=[DateTimeOffset]::Parse($lease.workerReadyDeadlineUtc).UtcDateTime
   while(!(Test-Path -LiteralPath $workerReady)){$watchdog.Refresh();if($watchdog.HasExited -or [DateTime]::UtcNow -ge $readyEnd){throw 'Prepared worker readiness missing; no request dispatched'};Start-Sleep -Milliseconds 25}
   $wr=Read-G4Json $workerReady
   if($wr.token -cne $token -or $wr.marker -cne $Marker -or $wr.phase -cne $Phase -or $wr.watchdogProcessId -ne $watchdog.Id -or $wr.projectPath -cne $Project -or $wr.session -cne $Session -or $wr.faultId -cne $FaultId){throw 'Prepared worker identity mismatch'}
  }else{
   Same-G4Context $context (Get-G4FaultContext $Runtime $Project $Session $Nonce $Phase)
   Assert-G4Phase $Runtime $Project $Session $Request $Phase $Location $context
   Write-G4Json (Join-Path $run 'arm.json') @{token=$token;armedUtc=[DateTime]::UtcNow.ToString('o')};$armed=$true
  }
  $until=[DateTimeOffset]::Parse($lease.terminalDeadlineUtc).UtcDateTime;$resultPath=Join-Path $run 'watchdog-result.json'
  while(!(Test-Path -LiteralPath $resultPath)){if([DateTime]::UtcNow -ge $until){throw 'Recovery-unconfirmed: watchdog result absent; perform manual adapter recovery'};Start-Sleep -Milliseconds 50}
  $result=Read-G4Json $resultPath
  if($result.token -ceq $token -and $result.state -cin @('not-armed-no-fault','no-disable-invoked') -and $result.disableInvoked -eq $false -and $result.networkFaultAttempted -eq $false -and $result.restoreAttempted -eq $false){throw 'phase-missed: prepared worker did not invoke disable'}
  if($result.token -cne $token -or $result.adapterGuid -cne $AdapterGuid.ToString('D') -or $result.state -cne 'recovery-observed' -or !$result.administrativelyRestored){throw ('Recovery-unconfirmed: block session. '+$result.manualRecoveryCommand)}
  if($Phase -and $result.phaseHit -ne $true){throw 'phase-missed: target phase no longer active when disabled was observed'}
  if(!$result.networkFaultAttempted){throw ('phase-missed: worker did not observe disable. '+$result.error)}
  $out=[pscustomobject]@{NetworkFaultAttempted=$true;AdministrativelyRestored=$true;OriginalStatus='Up';RemoteVerified=$false;RecoveryEvidence='worker-exit-and-repeated-up-observations';Run=$run}
  Write-G4Json (Join-Path $run 'result.json') $out;return $out
 }catch{
  Write-G4Json (Join-Path $run 'failure.json') @{state='fault-action-failed';error=$_.Exception.Message;remoteVerified=$false;faultId=$FaultId;armed=($armed -or (Test-Path -LiteralPath (Join-Path $run 'arm.json')));manualRecoveryCommand=(Get-G4RecoveryCommand $AdapterGuid)}
  throw
 }
}
function Stop-G4VerifiedCitavi {
 [CmdletBinding()]
 param([Parameter(Mandatory)][string]$RuntimeDirectory,[Parameter(Mandatory)][string]$ExpectedProjectPath,
  [Parameter(Mandatory)][string]$ExpectedSession,[Parameter(Mandatory)][string]$ExpectedObserverNonce,
  [Parameter(Mandatory)][string]$FaultId,[switch]$ConfirmSyntheticSession,[switch]$ConfirmProcessTermination,
  [string]$ExpectedRequestId,[ValidateSet('batch-partial','upload-pending')][string]$ExpectedPhase,[string]$ExpectedLocationId)
 if(!$ConfirmSyntheticSession -or !$ConfirmProcessTermination){throw 'Explicit synthetic-session and process-termination confirmations required.'}
 if(!(NGuid $ExpectedRequestId) -or $ExpectedPhase -cnotin @('batch-partial','upload-pending')){throw 'An exact pending request and typed phase are required before any process action.'}
 $context={Get-G4FaultContext $RuntimeDirectory $ExpectedProjectPath $ExpectedSession $ExpectedObserverNonce $ExpectedPhase}
 $checked=& $context;$run=New-G4Run $checked.RuntimeDirectory $FaultId
 $ops=@{Context=$context;Stop={param($id,$started)
  $fresh=& $context
  if($fresh.ProcessId -ne $id -or $fresh.ProcessStartedUtc -cne $started){throw 'Context changed at termination boundary'}
  Assert-G4Phase $RuntimeDirectory $ExpectedProjectPath $ExpectedSession $ExpectedRequestId $ExpectedPhase $ExpectedLocationId $fresh
  $process=Get-Process -Id $id -ErrorAction Stop
  if($process.ProcessName -ine 'Citavi' -or [Math]::Abs(($process.StartTime.ToUniversalTime()-(Utc $started).UtcDateTime).TotalMilliseconds) -gt 1){throw 'Process changed immediately before termination.'}
  $process|Stop-Process -Force -ErrorAction Stop
 }}
 $result=Stop-G4ProcessCore $ops
 Write-G4Json (Join-Path $run 'result.json') $result
 return $result
}
Export-ModuleMember -Function Assert-G4Context,Invoke-G4NetworkLoss,Stop-G4VerifiedCitavi
