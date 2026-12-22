[CmdletBinding()]
param([string]$RuntimeDirectory,[switch]$ConfirmStopped,[switch]$DiagnosticBuildOnly)
$ErrorActionPreference='Stop'

function Read-G4ArchiveJson([string]$Path){
 $stream=[IO.File]::Open($Path,[IO.FileMode]::Open,[IO.FileAccess]::Read,([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
 try{if($stream.Length -gt 4194304){throw 'Archive evidence exceeds size bound.'};$reader=[IO.StreamReader]::new($stream,[Text.UTF8Encoding]::new($false,$true),$true);try{return ConvertFrom-Json ($reader.ReadToEnd())}finally{$reader.Dispose()}}finally{$stream.Dispose()}
}
function Get-G4ArchiveJobs {return @(Get-Job -ErrorAction Stop)}
function Get-G4ArchiveProcessState([int]$ProcessId,[string]$StartedUtc){
 try{$process=Get-Process -Id $ProcessId -ErrorAction Stop}
 catch{if($_.FullyQualifiedErrorId -like 'NoProcessFoundForGivenId*'){return 'dead'};return 'unknown'}
 try{
  $expected=[DateTimeOffset]::Parse($StartedUtc,[Globalization.CultureInfo]::InvariantCulture).ToUniversalTime()
  if([Math]::Abs(($process.StartTime.ToUniversalTime()-$expected.UtcDateTime).TotalMilliseconds) -le 1){return 'alive'}
  return 'dead' # This PID now belongs to another process; no process is modified.
 }catch{return 'unknown'}
}
function Assert-G4ArchivePath([string]$Path,[string]$Runtime){
 $full=[IO.Path]::GetFullPath($Path);$base=[IO.Path]::GetFullPath($Runtime).TrimEnd('\')
 if($full -ine $base -and !$full.StartsWith($base+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Archive path escapes runtime.'}
 $current=$full
 while($current.Length -ge $base.Length){
  if(Test-Path -LiteralPath $current){if([IO.File]::GetAttributes($current) -band [IO.FileAttributes]::ReparsePoint){throw 'Redirected archive path forbidden.'}}
  if($current -ieq $base){break};$current=[IO.Path]::GetDirectoryName($current)
 }
 return $full
}
function Get-G4ArchiveFiles([string]$Path,[string]$Runtime){
 $full=Assert-G4ArchivePath $Path $Runtime
 if([IO.File]::Exists($full)){return ,$full}
 if(![IO.Directory]::Exists($full)){throw 'Archive source missing.'}
 $files=@();$pending=New-Object 'Collections.Generic.Stack[string]';$pending.Push($full)
 while($pending.Count){
  foreach($entry in [IO.Directory]::EnumerateFileSystemEntries($pending.Pop())){
   $checked=Assert-G4ArchivePath $entry $Runtime
   if([IO.Directory]::Exists($checked)){$pending.Push($checked)}else{$files+=,$checked}
   if($files.Count+$pending.Count -gt 10000){throw 'Too many archive entries.'}
  }
 }
 return $files
}
function Assert-G4ArchiveStopped([string]$Runtime,$Cases,[switch]$AllFaults){
 $jobs=@(Get-G4ArchiveJobs)
 foreach($job in $jobs){if([string]$job.State -cnotin @('Completed','Failed','Stopped')){throw 'A job is active or its state is unknown.'}}
 $faultIds=@()
 foreach($case in $Cases){
  foreach($name in @('client','networkJob','saveClient')){
   $record=$case.$name
   if($null -ne $record -and [string]$record.state -cnotin @('Completed','Failed','Stopped')){throw 'Recorded job is active or unknown.'}
  }
  if($case.faultId){if([string]$case.faultId -cnotmatch '\A[a-f0-9]{32}\z'){throw 'Invalid fault identity.'};$faultIds+=,[string]$case.faultId}
 }
 if($AllFaults){
  $root=Assert-G4ArchivePath (Join-Path $Runtime 'g4-faults') $Runtime
  if(Test-Path -LiteralPath $root){foreach($directory in [IO.Directory]::EnumerateDirectories($root)){$checked=Assert-G4ArchivePath $directory $Runtime;$id=[IO.Path]::GetFileName($checked);if($id -cnotmatch '\A[a-f0-9]{32}\z'){throw 'Unknown fault directory identity.'};$faultIds+=,$id}}
 }
 foreach($fault in @($faultIds|Sort-Object -Unique)){
  $directory=Assert-G4ArchivePath (Join-Path $Runtime ('g4-faults\'+$fault)) $Runtime
  foreach($name in @('lease.json','ready.json','worker-permit.json','worker-ready.json')){
   $path=Assert-G4ArchivePath (Join-Path $directory $name) $Runtime;if(!(Test-Path -LiteralPath $path)){continue}
   $record=Read-G4ArchiveJson $path
   foreach($pair in @(@('controllerId','controllerStartedUtc'),@('processId','processStartedUtc'),@('workerId','workerStartedUtc'),@('watchdogId','watchdogStartedUtc'),@('workerProcessId','workerProcessStartedUtc'),@('watchdogProcessId','watchdogProcessStartedUtc'))){
    $id=$record.($pair[0]);if($null -eq $id){continue}
    $number=0;if(![int]::TryParse([string]$id,[ref]$number) -or $number -le 0){throw 'Invalid recorded process identity.'}
    $started=[string]$record.($pair[1]);$state=Get-G4ArchiveProcessState $number $started
    if($state -ceq 'unknown' -and [string]::IsNullOrWhiteSpace($started) -and $pair[0] -ceq 'controllerId'){
     # Some historical ready receipts repeat controllerId but omit its start.
     # Resolve only via the same immutable fault lease, never via current PID/name.
     $leasePath=Assert-G4ArchivePath (Join-Path $directory 'lease.json') $Runtime
     $lease=Read-G4ArchiveJson $leasePath
     if($lease.controllerId -ne $number -or $lease.controllerStartedUtc -isnot [string] -or [string]::IsNullOrWhiteSpace($lease.controllerStartedUtc)){throw 'Controller lease lacks exact start identity.'}
     foreach($key in @('token','faultId','projectPath','session')){if($record.$key -isnot [string] -or [string]::IsNullOrWhiteSpace($record.$key) -or $record.$key -cne $lease.$key){throw 'Controller receipt is not bound to the same fault lease.'}}
     if($lease.faultId -cne $fault){throw 'Controller fault lease belongs to another directory.'}
     $state=Get-G4ArchiveProcessState $number $lease.controllerStartedUtc
    }
    if($state -cne 'dead'){throw 'A recorded job/watchdog/worker is alive or unverifiable.'}
   }
  }
 }
}
function G4-ArchiveTextHash([string]$Text){$sha=[Security.Cryptography.SHA256]::Create();try{return [BitConverter]::ToString($sha.ComputeHash([Text.UTF8Encoding]::new($false,$true).GetBytes($Text))).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}}
function Assert-G4DiagnosticStopped([string]$Runtime,$Config){
 $bridgeRoot=Assert-G4ArchivePath (Join-Path $Runtime 'bridge-data') $Runtime
 if([IO.Path]::GetFullPath([string]$Config.bridgeRoot).TrimEnd('\') -ine $bridgeRoot){throw 'Diagnostic bridge root mismatch.'}
 $observerPath=Assert-G4ArchivePath (Join-Path $bridgeRoot 'g4-observer.json') $Runtime
 $manifestPath=Assert-G4ArchivePath (Join-Path $bridgeRoot 'testproject-session.xml') $Runtime
 $observer=Read-G4ArchiveJson $observerPath
 $cfg=New-Object Xml.XmlReaderSettings;$cfg.DtdProcessing=[Xml.DtdProcessing]::Prohibit;$cfg.XmlResolver=$null;$cfg.MaxCharactersInDocument=1048576
 $stream=[IO.File]::Open($manifestPath,[IO.FileMode]::Open,[IO.FileAccess]::Read,([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
 try{$reader=[Xml.XmlReader]::Create($stream,$cfg);try{$xml=New-Object Xml.XmlDocument;$xml.XmlResolver=$null;$xml.Load($reader);$manifest=$xml.DocumentElement}finally{$reader.Dispose()}}finally{$stream.Dispose()}
 if($manifest.get_Name() -cne 'bridge' -or $manifest.GetAttribute('state') -cne 'closed' -or $manifest.GetAttribute('version') -cne '6' -or $manifest.GetAttribute('implementationVersion') -cne '9.4' -or $manifest.GetAttribute('projectType') -cne 'DesktopCloud' -or $manifest.GetAttribute('projectName') -cne $Config.projectName -or $manifest.GetAttribute('projectPath') -cne $Config.projectPath -or $manifest.GetAttribute('projectKey') -cne $Config.cloudProjectId -or $manifest.GetAttribute('session') -cnotmatch '\A[a-f0-9]{32}\z'){throw 'A closed matching 9.4 bridge manifest is required.'}
 if($observer.schema -ne 1 -or $observer.ready -isnot [bool] -or $observer.ready -ne $false -or $observer.session -cne $manifest.GetAttribute('session') -or $observer.projectName -cne $Config.projectName -or $observer.projectPath -cne $Config.projectPath){throw 'Stopped matching diagnostic observer required.'}
}
function Invoke-G4DiagnosticBuildArchive([string]$Runtime,$Config){
 $proofPath=Assert-G4ArchivePath (Join-Path $Runtime 'G4-Diagnose-Provenienz.json') $Runtime
 $proof=Read-G4ArchiveJson $proofPath
 if($proof.schema -ne 1 -or $proof.diagnosticBuildId -cnotmatch '\A[a-f0-9]{64}\z' -or $proof.compiled -ne $true -or $proof.baseMacroPreservedAfterRemovingHook -ne $true -or $proof.projectName -cne $Config.projectName -or $proof.projectPath -cne $Config.projectPath -or $proof.coreSha256 -cne '6c396aa23b07c2517d0013598d6b6544cbba32c1f8ecff680065105b4b0c79b8' -or $proof.uploadSha256 -cne '4eb80a259e8ba460143ac7a202f3882927b26f433d94dd0409f982423194e250'){throw 'Only a verified diagnostic build with the frozen 9.4 core/upload may be archived.'}
 $names=@('G4-Sitzung.cs','G4-Sitzung.ps1','G4FaultControl.psm1','G4-Archivbindung.ps1','G4-Diagnose-Provenienz.json')
 $hashes=@{'G4-Sitzung.cs'=$proof.diagnosticMacroTextSha256;'G4-Sitzung.ps1'=$proof.helperTextSha256.controller;'G4FaultControl.psm1'=$proof.helperTextSha256.faultControl;'G4-Archivbindung.ps1'=$proof.helperTextSha256.archiveBinding}
 $entries=@();foreach($name in $names){
  $path=Assert-G4ArchivePath (Join-Path $Runtime $name) $Runtime
  if(![IO.File]::Exists($path)){throw 'Diagnostic source file missing.'}
  if($hashes.ContainsKey($name) -and ($hashes[$name] -cnotmatch '\A[a-f0-9]{64}\z' -or (G4-ArchiveTextHash ([IO.File]::ReadAllText($path))) -cne $hashes[$name])){throw 'Diagnostic file differs from its recorded provenance.'}
  $entries+=,[ordered]@{relativePath=$name;bytes=(Get-Item -LiteralPath $path).Length;sha256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()}
 }
 $archiveRoot=Assert-G4ArchivePath (Join-Path $Runtime 'g4-archive') $Runtime
 $destination=Assert-G4ArchivePath (Join-Path $archiveRoot ('build-'+$proof.diagnosticBuildId)) $Runtime
 if(Test-Path -LiteralPath $destination){throw 'Build archive destination already exists; never replace evidence.'}
 $cases=@();$casesRoot=Join-Path $Runtime 'g4-cases'
 if(Test-Path -LiteralPath $casesRoot){foreach($file in @(Get-G4ArchiveFiles $casesRoot $Runtime)){if([IO.Path]::GetFileName($file) -ceq 'state.json'){$case=Read-G4ArchiveJson $file;if($case.projectPath -cne $Config.projectPath){throw 'Foreign case evidence.'};$cases+=,$case}}}
 $bridgeRoot=Assert-G4ArchivePath (Join-Path $Runtime 'bridge-data') $Runtime
 $bridgeLockPath=Assert-G4ArchivePath (Join-Path $bridgeRoot 'testproject.lock') $Runtime
 $bridgeLock=[IO.File]::Open($bridgeLockPath,[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)
 try{
  Assert-G4DiagnosticStopped $Runtime $Config;Assert-G4ArchiveStopped $Runtime $cases -AllFaults
  foreach($entry in $entries){$path=Assert-G4ArchivePath (Join-Path $Runtime $entry.relativePath) $Runtime;if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() -cne $entry.sha256){throw 'Diagnostic bytes changed during preflight.'}}
  Assert-G4DiagnosticStopped $Runtime $Config;Assert-G4ArchiveStopped $Runtime $cases -AllFaults
  [void][IO.Directory]::CreateDirectory($destination)
  $manifest=[ordered]@{schema=1;state='archive-planned';kind='diagnostic-build';diagnosticBuildId=$proof.diagnosticBuildId;projectPath=$Config.projectPath;archivedUtc=[DateTime]::UtcNow.ToString('o');files=$entries;movedPaths=@();remoteVerified=$false;gatePassed=$false}
  $manifestPath=Join-Path $destination 'archive-manifest.json'
  [IO.File]::WriteAllText($manifestPath,(ConvertTo-Json -InputObject $manifest -Depth 12),[Text.UTF8Encoding]::new($true))
  try{
   foreach($entry in $entries){[IO.File]::Move((Join-Path $Runtime $entry.relativePath),(Join-Path $destination $entry.relativePath));$manifest.movedPaths+=,$entry.relativePath}
   foreach($entry in $entries){if((Get-FileHash -LiteralPath (Join-Path $destination $entry.relativePath) -Algorithm SHA256).Hash.ToLowerInvariant() -cne $entry.sha256){throw 'Moved diagnostic hash mismatch.'}}
   $manifest.state='archived'
  }catch{$manifest.state='archive-incomplete';$manifest.error=$_.Exception.Message;throw}
  finally{[IO.File]::WriteAllText($manifestPath,(ConvertTo-Json -InputObject $manifest -Depth 12),[Text.UTF8Encoding]::new($true))}
  return [pscustomobject]@{state='archived';kind='diagnostic-build';archive=$destination;manifest=$manifestPath;files=$entries.Count;diagnosticBuildId=$proof.diagnosticBuildId;sourceEvidenceModified=$false;remoteVerified=$false;gatePassed=$false}
 }finally{$bridgeLock.Dispose()}
}
function Invoke-G4SessionArchive {
 [CmdletBinding()]
 param([Parameter(Mandatory)][string]$RuntimeDirectory,[switch]$ConfirmStopped,[switch]$DiagnosticBuildOnly)
 if(!$ConfirmStopped){throw 'Explicit confirmation of the stopped attempt is required.'}
 $runtime=[IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($RuntimeDirectory)).TrimEnd('\')
 $null=Assert-G4ArchivePath $runtime $runtime
 $lock=[IO.File]::Open((Join-Path $runtime 'g4-run.lock'),[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)
 try{
  $configPath=Assert-G4ArchivePath (Join-Path $runtime 'local-settings.json') $runtime
  $config=Read-G4ArchiveJson $configPath
  if($config.projectName -cne 'CitaviBridgeTest-Matrix' -or $config.projectType -cne 'DesktopCloud' -or $config.mode -cne 'CloudTestWrites' -or $config.cloudTestProjectConfirmed -ne $true -or $config.cloudWritesEnabled -ne $true -or $config.cloudProjectId -cnotmatch '\A[a-z][a-z0-9]{30,60}\z' -or $config.projectPath -cne ('cloud:'+$config.cloudProjectId) -or [IO.Path]::GetFullPath([string]$config.runtimeDirectory).TrimEnd('\') -ine $runtime){throw 'Only the pinned synthetic matrix is allowed.'}
  if($DiagnosticBuildOnly){return Invoke-G4DiagnosticBuildArchive $runtime $config}
  $planPath=Join-Path $runtime 'g4-session-plan.json';$runPath=Join-Path $runtime 'g4-run.json';$casesPath=Join-Path $runtime 'g4-cases'
  foreach($path in @($planPath,$runPath,$casesPath)){$null=Assert-G4ArchivePath $path $runtime}
  $plan=Read-G4ArchiveJson $planPath;$run=Read-G4ArchiveJson $runPath;$planId=[string]$plan.sessionPlanId
  if($config.projectName -cne 'CitaviBridgeTest-Matrix' -or $config.projectType -cne 'DesktopCloud' -or $config.mode -cne 'CloudTestWrites' -or $config.cloudTestProjectConfirmed -ne $true -or $config.cloudWritesEnabled -ne $true -or $config.cloudProjectId -cnotmatch '\A[a-z][a-z0-9]{30,60}\z' -or $config.projectPath -cne ('cloud:'+$config.cloudProjectId) -or [IO.Path]::GetFullPath([string]$config.runtimeDirectory).TrimEnd('\') -ine $runtime){throw 'Only the pinned synthetic matrix is allowed.'}
  if($plan.schema -ne 1 -or $run.schema -ne 2 -or $planId -cnotmatch '\A[a-f0-9]{32}\z' -or $run.sessionPlanId -cne $planId -or $plan.projectPath -cne $config.projectPath -or $run.projectPath -cne $config.projectPath){throw 'Plan/run project identity mismatch.'}
  $archiveRoot=Assert-G4ArchivePath (Join-Path $runtime 'g4-archive') $runtime
  $destination=Assert-G4ArchivePath (Join-Path $archiveRoot $planId) $runtime
  if(Test-Path -LiteralPath $destination){throw 'Archive destination already exists; never replace evidence.'}
  $sourceNames=@('g4-session-plan.json','g4-run.json','g4-cases')
  if(Test-Path -LiteralPath (Join-Path $runtime 'g4-session-decisions.json')){$sourceNames+=,'g4-session-decisions.json'}
  if(Test-Path -LiteralPath (Join-Path $runtime 'g4-user-dispositions.json')){$sourceNames+=,'g4-user-dispositions.json'}
  if(Test-Path -LiteralPath (Join-Path $runtime 'G4-Start.ctv6archive')){$sourceNames+=,'G4-Start.ctv6archive'}
  $files=@();foreach($name in $sourceNames){$files+=@(Get-G4ArchiveFiles (Join-Path $runtime $name) $runtime)}
  $cases=@();foreach($file in $files){if($file.StartsWith($casesPath+'\',[StringComparison]::OrdinalIgnoreCase) -and [IO.Path]::GetFileName($file) -ceq 'state.json'){$case=Read-G4ArchiveJson $file;if($case.projectPath -cne $config.projectPath){throw 'Foreign case evidence.'};$cases+=,$case}}
  if(!$cases.Count){throw 'No completed or stopped case evidence.'}
  Assert-G4ArchiveStopped $runtime $cases
  $entries=@();foreach($file in @($files|Sort-Object)){$entries+=,[ordered]@{relativePath=$file.Substring($runtime.Length+1).Replace('\','/');bytes=(Get-Item -LiteralPath $file).Length;sha256=(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()}}
  $case1=$null;$case1State=Join-Path $casesPath 'case-1\state.json';$case1Ack=Join-Path $casesPath 'case-1\review-ack.json'
  if(Test-Path -LiteralPath $case1State){
   if(!(Test-Path -LiteralPath $case1Ack)){throw 'Case1 review receipt missing.'}
   $case1=[ordered]@{statePath=(Join-Path $destination 'g4-cases\case-1\state.json');stateSha256=(Get-FileHash -LiteralPath $case1State -Algorithm SHA256).Hash.ToLowerInvariant();reviewAckPath=(Join-Path $destination 'g4-cases\case-1\review-ack.json');reviewAckSha256=(Get-FileHash -LiteralPath $case1Ack -Algorithm SHA256).Hash.ToLowerInvariant()}
  }elseif($plan.priorCase1Evidence){$case1=$plan.priorCase1Evidence}
  # Recheck all source bytes and process/job status immediately before moving.
  foreach($entry in $entries){$file=Join-Path $runtime $entry.relativePath;$null=Assert-G4ArchivePath $file $runtime;if((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant() -cne $entry.sha256){throw 'Archive evidence changed during preflight.'}}
  Assert-G4ArchiveStopped $runtime $cases
  [void][IO.Directory]::CreateDirectory($destination)
  $manifest=[ordered]@{schema=1;state='archive-planned';sessionPlanId=$planId;projectPath=$config.projectPath;archivedUtc=[DateTime]::UtcNow.ToString('o');files=$entries;case1Evidence=$case1;movedPaths=@();remoteVerified=$false;gatePassed=$false}
  $manifestPath=Join-Path $destination 'archive-manifest.json'
  [IO.File]::WriteAllText($manifestPath,(ConvertTo-Json -InputObject $manifest -Depth 12),[Text.UTF8Encoding]::new($true))
  try{
   foreach($name in $sourceNames){
    $source=Join-Path $runtime $name;$target=Join-Path $destination $name
    if([IO.Directory]::Exists($source)){[IO.Directory]::Move($source,$target)}else{[IO.File]::Move($source,$target)}
    $manifest.movedPaths+=,$name
   }
   foreach($entry in $entries){$file=Join-Path $destination $entry.relativePath;if((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant() -cne $entry.sha256){throw 'Moved evidence hash mismatch.'}}
   $manifest.state='archived'
  }catch{$manifest.state='archive-incomplete';$manifest.error=$_.Exception.Message;throw}
  finally{[IO.File]::WriteAllText($manifestPath,(ConvertTo-Json -InputObject $manifest -Depth 12),[Text.UTF8Encoding]::new($true))}
  return [pscustomobject]@{state='archived';archive=$destination;manifest=$manifestPath;files=$entries.Count;case1Evidence=$case1;sourceEvidenceModified=$false;remoteVerified=$false;gatePassed=$false}
 }finally{$lock.Dispose()}
}
if($MyInvocation.InvocationName -ne '.') {Invoke-G4SessionArchive @PSBoundParameters}
