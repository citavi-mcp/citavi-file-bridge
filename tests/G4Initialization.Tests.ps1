[CmdletBinding()]
param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if(Test-Path -LiteralPath $TestDirectory){throw 'Neues Testverzeichnis erforderlich.'}
[void][IO.Directory]::CreateDirectory($TestDirectory)

# C5 intentionally changes the development core. Verify that the frozen G4
# builder refuses it, then run the historical builder checks against the exact
# reviewed Git objects in a disposable OFFLINE fixture. No Citavi execution.
$developmentCore=Join-Path $repo 'src\CitaviBridge.cs.in'
if((Get-FileHash -LiteralPath $developmentCore).Hash.ToLowerInvariant() -cne '6c396aa23b07c2517d0013598d6b6544cbba32c1f8ecff680065105b4b0c79b8'){
 $probe=Join-Path $TestDirectory 'new'
 $null=& (Join-Path $repo 'scripts\Initialize-CloudBridge.ps1') -CloudProjectId ('a'+('b'*39)) -ProjectName 'CitaviBridgeTest-Matrix' -RuntimeDirectory $probe -EnableCloudTestWrites -ConfirmCloudTestProject
 $rejected=$false;try{& (Join-Path $repo 'scripts\Initialize-G4Session.ps1') -RuntimeDirectory $probe -ConfirmSyntheticSession|Out-Null}catch{if($_.Exception.Message -notlike '*9.4-Kern*'){throw};$rejected=$true}
 if(!$rejected){throw 'Frozen G4 builder accepted unreviewed C5 core.'};'PASS C5 frozen G4 builder rejects development core'
 # The published repository starts later and does not contain the reviewed 9.4 commit. Say so instead of claiming a result.
 $psi=New-Object Diagnostics.ProcessStartInfo;$psi.FileName='git';$psi.Arguments='-C "'+$repo+'" cat-file -e 0d2d716cab9b7f80ab33791cf4ca7fd884828b3c';$psi.UseShellExecute=$false;$psi.CreateNoWindow=$true;$psi.RedirectStandardError=$true
 $process=[Diagnostics.Process]::Start($psi);try{$process.WaitForExit();$historical=$process.ExitCode -eq 0}finally{$process.Dispose()}
 if(!$historical){'SKIP G4 builder checks: reviewed 9.4 commit is not part of this repository';return}
 $frozen=Join-Path $TestDirectory 'f';[void][IO.Directory]::CreateDirectory($frozen)
 foreach($dir in @('src','scripts','tests')){[void][IO.Directory]::CreateDirectory((Join-Path $frozen $dir));Get-ChildItem -LiteralPath (Join-Path $repo $dir) -File|ForEach-Object {Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $frozen ($dir+'\'+$_.Name))}}
 foreach($name in @('src/CitaviBridge.cs.in','src/CloudAttachmentUpload.cs','src/Invoke-CitaviBridge.ps1.in','src/Restore-CitaviBridge.ps1.in','scripts/Initialize-Bridge.ps1','scripts/Initialize-CloudBridge.ps1')){
  $psi=New-Object Diagnostics.ProcessStartInfo;$psi.FileName='git';$psi.Arguments='-C "'+$repo+'" show 0d2d716cab9b7f80ab33791cf4ca7fd884828b3c:'+ $name;$psi.UseShellExecute=$false;$psi.CreateNoWindow=$true;$psi.RedirectStandardOutput=$true;$psi.RedirectStandardError=$true
  $process=[Diagnostics.Process]::Start($psi);$destination=Join-Path $frozen $name
  try{$stream=[IO.File]::Create($destination);try{$process.StandardOutput.BaseStream.CopyTo($stream)}finally{$stream.Dispose()};$process.WaitForExit();if($process.ExitCode -ne 0){throw 'Frozen Git objects unavailable; no legacy result claimed.'}}finally{$process.Dispose()}
 }
 $repo=$frozen
}

$runtime=Join-Path $TestDirectory 'Laufzeit-Umlaut'
$initializer=Join-Path $repo 'scripts\Initialize-G4Session.ps1'
$generated=& (Join-Path $repo 'scripts\Initialize-CloudBridge.ps1') -CloudProjectId ('a'+('b'*39)) -ProjectName 'CitaviBridgeTest-Matrix' -RuntimeDirectory $runtime -EnableCloudTestWrites -ConfirmCloudTestProject
$settingsPath=Join-Path $runtime 'local-settings.json'
$settings=[IO.File]::ReadAllText($settingsPath)
$macroPath=Join-Path $runtime 'CitaviBridge.cs'
$macro=[IO.File]::ReadAllText($macroPath)
$beforeHash=(Get-FileHash -LiteralPath $macroPath).Hash
function Check([bool]$value,[string]$name){if(!$value){throw ('FAIL '+$name)};'PASS G4 builder '+$name}
function Reject([scriptblock]$action,[string]$name){$failed=$false;try{& $action|Out-Null}catch{$failed=$true};Check $failed $name}
Reject {& $initializer -RuntimeDirectory $runtime} 'requires explicit synthetic confirmation'
foreach($change in @(@{name='rejects original name';key='projectName';value='Original Library'},@{name='rejects readonly';key='cloudWritesEnabled';value=$false},@{name='rejects unconfirmed test';key='cloudTestProjectConfirmed';value=$false},@{name='rejects original mode';key='mode';value='Original'},@{name='rejects foreign protocol';key='protocolVersion';value=7},@{name='rejects mismatched cloud id';key='cloudProjectId';value=('c'+('d'*39))})){
 $bad=ConvertFrom-Json $settings;$bad.($change.key)=$change.value
 [IO.File]::WriteAllText($settingsPath,($bad|ConvertTo-Json),[Text.UTF8Encoding]::new($true))
 Reject {& $initializer -RuntimeDirectory $runtime -ConfirmSyntheticSession} $change.name
 [IO.File]::WriteAllText($settingsPath,$settings,[Text.UTF8Encoding]::new($true))
}
[IO.File]::WriteAllText($macroPath,($macro+"`r`n// alien edit"),[Text.UTF8Encoding]::new($true))
Reject {& $initializer -RuntimeDirectory $runtime -ConfirmSyntheticSession} 'rejects altered runtime macro'
[IO.File]::WriteAllText($macroPath,$macro,[Text.UTF8Encoding]::new($true))
$result=& $initializer -RuntimeDirectory $runtime -ConfirmSyntheticSession
Check ($result.compiled -and !$result.macroExecuted) 'compiles without executing SDK macro'
Check ((Get-FileHash -LiteralPath $macroPath).Hash -ceq $beforeHash) 'leaves live macro byte identical'
$proof=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $runtime 'G4-Diagnose-Provenienz.json')))
Check ($proof.baseMacroPreservedAfterRemovingHook -and !$proof.originalWritesAuthorized -and !$proof.networkChanged -and !$proof.processTerminated) 'records preserved core and no live disruption'
foreach($file in 'G4-Sitzung.cs','G4-Sitzung.ps1','G4FaultControl.psm1','G4-Archivbindung.ps1'){Check (Test-Path -LiteralPath (Join-Path $runtime $file)) ('generates '+$file)}
function TextHash([string]$value){$sha=[Security.Cryptography.SHA256]::Create();try{return [BitConverter]::ToString($sha.ComputeHash([Text.UTF8Encoding]::new($false).GetBytes($value))).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}}
$diagnostic=[IO.File]::ReadAllText((Join-Path $runtime 'G4-Sitzung.cs'))
Check ($proof.diagnosticBuildId -cmatch '\A[a-f0-9]{64}\z' -and $diagnostic.Contains('DiagnosticBuildId="'+$proof.diagnosticBuildId+'"') -and !$diagnostic.Contains('{{G4_OBSERVER_BUILD_ID}}')) 'runtime macro and provenance share a concrete noncircular build ID'
Check ((TextHash $diagnostic) -ceq $proof.diagnosticMacroTextSha256) 'diagnostic macro text is exactly bound to provenance'
foreach($pair in @(@{file='G4-Sitzung.ps1';key='controller'},@{file='G4FaultControl.psm1';key='faultControl'},@{file='G4-Archivbindung.ps1';key='archiveBinding'})){
 Check ((TextHash ([IO.File]::ReadAllText((Join-Path $runtime $pair.file)))) -ceq $proof.helperTextSha256.($pair.key)) ('provenance binds exact staged '+$pair.file)
}
Reject {& $initializer -RuntimeDirectory $runtime -ConfirmSyntheticSession} 'does not overwrite prior diagnostic provenance'

# The replacement workflow moves an old closed diagnostic build first. No
# project is opened and the generated macro is never executed in this test.
. (Join-Path $repo 'scripts\Archive-G4Session.ps1')
function Get-G4ArchiveJobs {return @()}
function Get-G4ArchiveProcessState([int]$ProcessId,[string]$StartedUtc){throw 'No fixture fault process should be queried.'}
$config=ConvertFrom-Json $settings;$session='a'*32;$bridgeRoot=Join-Path $runtime 'bridge-data';[void][IO.Directory]::CreateDirectory($bridgeRoot)
$manifest='<bridge version="6" implementationVersion="9.4" state="closed" projectType="DesktopCloud" projectName="CitaviBridgeTest-Matrix" projectPath="'+$config.projectPath+'" projectKey="'+$config.cloudProjectId+'" session="'+$session+'"/>'
[IO.File]::WriteAllText((Join-Path $bridgeRoot 'testproject-session.xml'),$manifest,[Text.UTF8Encoding]::new($true))
[IO.File]::WriteAllText((Join-Path $bridgeRoot 'g4-observer.json'),(ConvertTo-Json @{schema=1;ready=$false;projectName=$config.projectName;projectPath=$config.projectPath;session=$session}),[Text.UTF8Encoding]::new($true))
$oldHashes=@();foreach($name in @('G4-Sitzung.cs','G4-Sitzung.ps1','G4FaultControl.psm1','G4-Archivbindung.ps1','G4-Diagnose-Provenienz.json')){$oldHashes+=@{name=$name;hash=(Get-FileHash -LiteralPath (Join-Path $runtime $name)).Hash}}
$archived=Invoke-G4SessionArchive -RuntimeDirectory $runtime -ConfirmStopped -DiagnosticBuildOnly
Check ($archived.kind -ceq 'diagnostic-build' -and $archived.files -eq 5) 'archives previous diagnostic build by move before rebuilding'
foreach($old in $oldHashes){Check (!(Test-Path -LiteralPath (Join-Path $runtime $old.name)) -and (Get-FileHash -LiteralPath (Join-Path $archived.archive $old.name)).Hash -ceq $old.hash) ('archived old build exact bytes '+$old.name)}
$rebuilt=& $initializer -RuntimeDirectory $runtime -ConfirmSyntheticSession
Check ($rebuilt.compiled -and !$rebuilt.macroExecuted -and $rebuilt.corePreserved) 'normally compiles a fresh diagnostic build after old build was archived'
Check ((Get-FileHash -LiteralPath $macroPath).Hash -ceq $beforeHash) 'archive and rebuild keep frozen base macro byte identical'
foreach($old in $oldHashes){Check ((Get-FileHash -LiteralPath (Join-Path $archived.archive $old.name)).Hash -ceq $old.hash) ('rebuild does not touch archived bytes '+$old.name)}
