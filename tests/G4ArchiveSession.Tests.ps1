[CmdletBinding()]
param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $TestDirectory){throw 'New test directory required.'}
[void][IO.Directory]::CreateDirectory($TestDirectory)
. (Join-Path $PSScriptRoot '..\scripts\Archive-G4Session.ps1')
$script:checks=0;$script:fixture=0;$script:jobs=@();$script:processState='dead';$script:selectedProcessId=0
function Check([bool]$Condition,[string]$Name){if(!$Condition){throw ('FAIL '+$Name)};$script:checks++;'PASS G4 archive '+$Name}
function Throws([scriptblock]$Body,[string]$Name){$failed=$false;try{& $Body|Out-Null}catch{$failed=$true};Check $failed $Name}
function WriteJson([string]$Path,$Value){[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Path));[IO.File]::WriteAllText($Path,(ConvertTo-Json -InputObject $Value -Depth 12),[Text.UTF8Encoding]::new($true))}
function Get-G4ArchiveJobs {return $script:jobs}
function Get-G4ArchiveProcessState([int]$ProcessId,[string]$StartedUtc){if(!$script:selectedProcessId -or $script:selectedProcessId -eq $ProcessId){return $script:processState};return 'dead'}
function Fixture {
 $script:fixture++;$script:jobs=@();$script:processState='dead';$script:selectedProcessId=0
 $runtime=Join-Path $TestDirectory ('Umlaut-Pruefung-'+$script:fixture);[void][IO.Directory]::CreateDirectory($runtime)
 $cloud='m'+('1'*30);$id='a'*32;$fault='b'*32;$session='c'*32
 $config=@{projectName='CitaviBridgeTest-Matrix';projectType='DesktopCloud';mode='CloudTestWrites';cloudWritesEnabled=$true;cloudTestProjectConfirmed=$true;cloudProjectId=$cloud;projectPath=('cloud:'+$cloud);runtimeDirectory=$runtime}
 $plan=@{schema=1;sessionPlanId=$id;projectPath=$config.projectPath;priorCase1Evidence=$null}
 $run=@{schema=2;sessionPlanId=$id;projectPath=$config.projectPath;state='waiting-for-recovery-confirmation'}
 $case=@{schema=1;caseNumber=1;caseRunId=('d'*32);sessionPlanId=$id;projectPath=$config.projectPath;state='facts-collected-root-review-required';session=$session;requestId=('e'*32);remoteVerified=$false;faultId=$fault;client=@{state='Completed';jobId=3};networkJob=@{state='Failed';jobId=5};saveClient=$null}
 WriteJson (Join-Path $runtime 'local-settings.json') $config
 WriteJson (Join-Path $runtime 'g4-session-plan.json') $plan;WriteJson (Join-Path $runtime 'g4-run.json') $run
 WriteJson (Join-Path $runtime 'g4-cases\case-1\state.json') $case
 WriteJson (Join-Path $runtime 'g4-cases\case-1\review-ack.json') @{approvedToContinue=$true;caseEvidenceComplete=$true;caseNumber=1;caseRunId=$case.caseRunId;sessionPlanId=$id;projectPath=$config.projectPath}
 [IO.File]::WriteAllText((Join-Path $runtime 'g4-cases\case-1\note.txt'),"Unicode: Pruefung`r`n")
 WriteJson (Join-Path $runtime ('g4-faults\'+$fault+'\lease.json')) @{controllerId=1001;controllerStartedUtc='2026-11-12T10:00:00Z'}
 WriteJson (Join-Path $runtime ('g4-faults\'+$fault+'\ready.json')) @{processId=1002;processStartedUtc='2026-11-12T10:00:01Z'}
 WriteJson (Join-Path $runtime ('g4-faults\'+$fault+'\worker-permit.json')) @{processId=1003;processStartedUtc='2026-11-12T10:00:02Z';watchdogId=1002;watchdogStartedUtc='2026-11-12T10:00:01Z'}
 WriteJson (Join-Path $runtime ('bridge-data\'+$session+'\response.json')) @{unchanged=$true}
 return @{runtime=$runtime;config=$config;plan=$plan;run=$run;case=$case;fault=$fault;session=$session;destination=(Join-Path $runtime ('g4-archive\'+$id))}
}

foreach($attempt in @(1,2)){
 $f=Fixture;$paths=@('g4-session-plan.json','g4-run.json','g4-cases\case-1\state.json','g4-cases\case-1\review-ack.json','g4-cases\case-1\note.txt');$hashes=@{}
 foreach($relative in $paths){$hashes[$relative]=(Get-FileHash -LiteralPath (Join-Path $f.runtime $relative)).Hash}
 $faultFile=Join-Path $f.runtime ('g4-faults\'+$f.fault+'\lease.json');$faultHash=(Get-FileHash -LiteralPath $faultFile).Hash
 $bridgeFile=Join-Path $f.runtime ('bridge-data\'+$f.session+'\response.json');$bridgeHash=(Get-FileHash -LiteralPath $bridgeFile).Hash
 $result=Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped
 Check ($result.state -ceq 'archived' -and !$result.gatePassed -and !$result.remoteVerified -and !$result.sourceEvidenceModified) ('move '+$attempt+' is honest non-pass archive')
 Check (!(Test-Path -LiteralPath (Join-Path $f.runtime 'g4-session-plan.json')) -and !(Test-Path -LiteralPath (Join-Path $f.runtime 'g4-run.json')) -and !(Test-Path -LiteralPath (Join-Path $f.runtime 'g4-cases'))) ('move '+$attempt+' moves all three sources')
 foreach($relative in $paths){Check ((Get-FileHash -LiteralPath (Join-Path $f.destination $relative)).Hash -ceq $hashes[$relative]) ('move '+$attempt+' exact bytes '+$relative)}
 Check ((Get-FileHash -LiteralPath $faultFile).Hash -ceq $faultHash -and (Get-FileHash -LiteralPath $bridgeFile).Hash -ceq $bridgeHash) ('move '+$attempt+' leaves bridge data and faults intact')
 $manifest=Read-G4ArchiveJson $result.manifest
 Check ($manifest.schema -eq 1 -and $manifest.state -ceq 'archived' -and $manifest.files.Count -eq 5 -and ($manifest.movedPaths -join ',') -ceq 'g4-session-plan.json,g4-run.json,g4-cases') ('move '+$attempt+' writes complete hash manifest')
 Check ($manifest.case1Evidence.statePath -ceq (Join-Path $f.destination 'g4-cases\case-1\state.json') -and $manifest.case1Evidence.stateSha256 -ceq $hashes['g4-cases\case-1\state.json'].ToLowerInvariant()) ('move '+$attempt+' exports explicit archived case1 path and hash')
 Check ((Read-G4ArchiveJson (Join-Path $f.destination 'g4-run.json')).state -ceq 'waiting-for-recovery-confirmation') ('move '+$attempt+' preserves raw unresolved run state')
 Throws {Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped} ('move '+$attempt+' never replays or replaces an existing archive')
}

$f=Fixture;Throws {Invoke-G4SessionArchive -RuntimeDirectory $f.runtime} 'confirmation required'
$f=Fixture;$script:jobs=@([pscustomobject]@{State='Running'});Throws {Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped} 'living job blocks before move'
Check ((Test-Path -LiteralPath (Join-Path $f.runtime 'g4-cases')) -and !(Test-Path -LiteralPath $f.destination)) 'living job leaves source and destination unchanged'
$f=Fixture;$script:jobs=@([pscustomobject]@{State='Unknown'});Throws {Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped} 'unknown job blocks'
$f=Fixture;$script:processState='alive';Throws {Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped} 'living recorded watchdog or worker blocks'
$f=Fixture;$script:processState='unknown';Throws {Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped} 'unverifiable process blocks'
foreach($pair in @(@('workerProcessId','workerProcessStartedUtc'),@('watchdogProcessId','watchdogProcessStartedUtc'))){
 foreach($state in @('alive','unknown')){
  $f=Fixture;$faultDir=Join-Path $f.runtime ('g4-faults\'+$f.fault)
  [IO.File]::Move((Join-Path $faultDir 'worker-permit.json'),(Join-Path $faultDir 'worker-permit.saved'))
  $record=@{};$record[$pair[0]]=1004;$record[$pair[1]]='2026-11-12T10:00:04Z';WriteJson (Join-Path $faultDir 'worker-ready.json') $record
  $script:selectedProcessId=1004;$script:processState=$state
  Throws {Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped} ('worker-ready only '+$pair[0]+' '+$state+' blocks')
  Check ((Test-Path -LiteralPath (Join-Path $f.runtime 'g4-cases')) -and !(Test-Path -LiteralPath $f.destination)) ('worker-ready only '+$pair[0]+' '+$state+' does not move evidence')
 }
}
$f=Fixture;$f.case.client.state='job-still-running';WriteJson (Join-Path $f.runtime 'g4-cases\case-1\state.json') $f.case;Throws {Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped} 'recorded nonterminal client blocks across runspaces'
$f=Fixture;$f.config.projectName='Original Library';WriteJson (Join-Path $f.runtime 'local-settings.json') $f.config;Throws {Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped} 'original project forbidden'
$f=Fixture;$f.run.sessionPlanId='f'*32;WriteJson (Join-Path $f.runtime 'g4-run.json') $f.run;Throws {Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped} 'foreign run binding blocks'
$f=Fixture;[void][IO.Directory]::CreateDirectory($f.destination);Throws {Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped} 'existing destination never replaced'
$f=Fixture;$f.case.projectPath='cloud:foreign';WriteJson (Join-Path $f.runtime 'g4-cases\case-1\state.json') $f.case;Throws {Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped} 'foreign case blocks'
$f=Fixture;$held=[IO.File]::Open((Join-Path $f.runtime 'g4-run.lock'),'OpenOrCreate','ReadWrite','None');try{Throws {Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped} 'active run lock blocks'}finally{$held.Dispose()}
$f=Fixture;$decision=Join-Path $f.runtime 'g4-session-decisions.json';WriteJson $decision @{schema=1;priorDecision='unchanged evidence'};$decisionHash=(Get-FileHash -LiteralPath $decision).Hash
$archived=Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped
$manifest=Read-G4ArchiveJson $archived.manifest
Check (!(Test-Path -LiteralPath $decision) -and (Get-FileHash -LiteralPath (Join-Path $archived.archive 'g4-session-decisions.json')).Hash -ceq $decisionHash -and @($manifest.files|Where-Object {$_.relativePath -ceq 'g4-session-decisions.json'}).Count -eq 1) 'prior decision file is moved byte identical and included in hash manifest'

function DiagnosticFixture {
 $f=Fixture;$f.config.bridgeRoot=Join-Path $f.runtime 'bridge-data';WriteJson (Join-Path $f.runtime 'local-settings.json') $f.config
 $texts=@{'G4-Sitzung.cs'='Synthetic diagnostic macro';'G4-Sitzung.ps1'='Synthetic diagnostic controller';'G4FaultControl.psm1'='Synthetic diagnostic module';'G4-Archivbindung.ps1'='Synthetic diagnostic archive binder'}
 foreach($name in $texts.Keys){[IO.File]::WriteAllText((Join-Path $f.runtime $name),$texts[$name],[Text.UTF8Encoding]::new($true))}
 $proof=@{schema=1;diagnosticBuildId=('4'*64);compiled=$true;baseMacroPreservedAfterRemovingHook=$true;projectName=$f.config.projectName;projectPath=$f.config.projectPath;coreSha256='6c396aa23b07c2517d0013598d6b6544cbba32c1f8ecff680065105b4b0c79b8';uploadSha256='4eb80a259e8ba460143ac7a202f3882927b26f433d94dd0409f982423194e250';diagnosticMacroTextSha256=(G4-ArchiveTextHash $texts['G4-Sitzung.cs']);helperTextSha256=@{controller=(G4-ArchiveTextHash $texts['G4-Sitzung.ps1']);faultControl=(G4-ArchiveTextHash $texts['G4FaultControl.psm1']);archiveBinding=(G4-ArchiveTextHash $texts['G4-Archivbindung.ps1'])}}
 WriteJson (Join-Path $f.runtime 'G4-Diagnose-Provenienz.json') $proof
 WriteJson (Join-Path $f.runtime 'bridge-data\g4-observer.json') @{schema=1;ready=$false;projectName=$f.config.projectName;projectPath=$f.config.projectPath;session=$f.session}
 $xml='<bridge state="closed" version="6" implementationVersion="9.4" projectType="DesktopCloud" projectName="'+$f.config.projectName+'" projectPath="'+$f.config.projectPath+'" projectKey="'+$f.config.cloudProjectId+'" session="'+$f.session+'"/>'
 [IO.File]::WriteAllText((Join-Path $f.runtime 'bridge-data\testproject-session.xml'),$xml)
 return $f
}
$f=DiagnosticFixture;$names=@('G4-Sitzung.cs','G4-Sitzung.ps1','G4FaultControl.psm1','G4-Archivbindung.ps1','G4-Diagnose-Provenienz.json');$hashes=@{}
foreach($name in $names){$hashes[$name]=(Get-FileHash -LiteralPath (Join-Path $f.runtime $name)).Hash}
$planHash=(Get-FileHash -LiteralPath (Join-Path $f.runtime 'g4-session-plan.json')).Hash;$caseHash=(Get-FileHash -LiteralPath (Join-Path $f.runtime 'g4-cases\case-1\state.json')).Hash
$build=Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped -DiagnosticBuildOnly
Check ($build.kind -ceq 'diagnostic-build' -and $build.files -eq 5 -and $build.archive -ceq (Join-Path $f.runtime ('g4-archive\build-'+('4'*64))) -and !$build.gatePassed) 'diagnostic build goes to exact build hash destination without a pass claim'
foreach($name in $names){Check (!(Test-Path -LiteralPath (Join-Path $f.runtime $name)) -and (Get-FileHash -LiteralPath (Join-Path $build.archive $name)).Hash -ceq $hashes[$name]) ('diagnostic move preserves exact bytes '+$name)}
Check ((Get-FileHash -LiteralPath (Join-Path $f.runtime 'g4-session-plan.json')).Hash -ceq $planHash -and (Get-FileHash -LiteralPath (Join-Path $f.runtime 'g4-cases\case-1\state.json')).Hash -ceq $caseHash) 'diagnostic-only archive leaves plan run and cases untouched'
$manifest=Read-G4ArchiveJson $build.manifest
Check ($manifest.state -ceq 'archived' -and $manifest.files.Count -eq 5 -and $manifest.movedPaths.Count -eq 5) 'diagnostic archive has complete hash manifest'
foreach($state in @('alive','unknown')){
 $f=DiagnosticFixture;$prior=Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped;$script:processState=$state
 Throws {Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped -DiagnosticBuildOnly} ('diagnostic archive refuses '+$state+' fault process after plan and cases were archived')
 Check (Test-Path -LiteralPath (Join-Path $f.runtime 'G4-Diagnose-Provenienz.json')) ('diagnostic archive '+$state+' refusal preserves artifacts')
}
foreach($defect in @('active-observer','open-manifest','foreign-session','unknown-observer','changed-core','changed-macro','missing-artifact','existing-build-destination')){
 $f=DiagnosticFixture
 switch($defect){
  'active-observer' {$path=Join-Path $f.runtime 'bridge-data\g4-observer.json';$o=Read-G4ArchiveJson $path;$o.ready=$true;WriteJson $path $o}
  'open-manifest' {$path=Join-Path $f.runtime 'bridge-data\testproject-session.xml';[IO.File]::WriteAllText($path,[IO.File]::ReadAllText($path).Replace('state="closed"','state="open"'))}
  'foreign-session' {$path=Join-Path $f.runtime 'bridge-data\g4-observer.json';$o=Read-G4ArchiveJson $path;$o.session='9'*32;WriteJson $path $o}
  'unknown-observer' {$path=Join-Path $f.runtime 'bridge-data\g4-observer.json';$o=Read-G4ArchiveJson $path;$o.ready='false';WriteJson $path $o}
  'changed-core' {$path=Join-Path $f.runtime 'G4-Diagnose-Provenienz.json';$o=Read-G4ArchiveJson $path;$o.coreSha256='0'*64;WriteJson $path $o}
  'changed-macro' {[IO.File]::AppendAllText((Join-Path $f.runtime 'G4-Sitzung.cs'),'changed')}
  'missing-artifact' {[IO.File]::Move((Join-Path $f.runtime 'G4-Sitzung.ps1'),(Join-Path $f.runtime 'G4-Sitzung.saved'))}
  'existing-build-destination' {[void][IO.Directory]::CreateDirectory((Join-Path $f.runtime ('g4-archive\build-'+('4'*64))))}
 }
 Throws {Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped -DiagnosticBuildOnly} ('diagnostic archive rejects '+$defect)
}
$f=DiagnosticFixture;$script:jobs=@([pscustomobject]@{State='Running'});Throws {Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped -DiagnosticBuildOnly} 'diagnostic archive rejects active job'
$f=DiagnosticFixture;$held=[IO.File]::Open((Join-Path $f.runtime 'bridge-data\testproject.lock'),'OpenOrCreate','ReadWrite','None');try{Throws {Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped -DiagnosticBuildOnly} 'diagnostic archive requires bridge lifetime lock released'}finally{$held.Dispose()}
$f=DiagnosticFixture;$held=[IO.File]::Open((Join-Path $f.runtime 'g4-run.lock'),'OpenOrCreate','ReadWrite','None');try{Throws {Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped -DiagnosticBuildOnly} 'diagnostic archive requires run lock released'}finally{$held.Dispose()}
$source=[IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\scripts\Archive-G4Session.ps1'))
Check ($source -notmatch '(?im)\b(Remove-Item|Copy-Item)\b|\[IO\.(?:File|Directory)\]::(?:Delete|Copy)\(') 'archive helper contains no delete or copy operations'
Throws {Assert-G4ArchivePath (Join-Path $TestDirectory '..\outside') (Join-Path $TestDirectory 'runtime')} 'paths outside runtime forbidden'
$f=Fixture;$baselinePath=Join-Path $f.runtime 'G4-Start.ctv6archive';[IO.File]::WriteAllText($baselinePath,'synthetic prior archive bytes');$baselineHash=(Get-FileHash -LiteralPath $baselinePath).Hash
$archived=Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped
Check (!(Test-Path -LiteralPath $baselinePath) -and (Get-FileHash -LiteralPath (Join-Path $archived.archive 'G4-Start.ctv6archive')).Hash -ceq $baselineHash) 'previous baseline archive moves byte-identically instead of overwrite or deletion'
$manifest=Read-G4ArchiveJson $archived.manifest
Check (@($manifest.files|Where-Object {$_.relativePath -ceq 'G4-Start.ctv6archive'}).Count -eq 1) 'previous baseline archive is included in hash manifest'
$f=Fixture;$dispositionPath=Join-Path $f.runtime 'g4-user-dispositions.json';WriteJson $dispositionPath @{schema=1;sessionPlanId=$f.plan.sessionPlanId;state='user-accepted-failure-not-pass'}
$dispositionHash=(Get-FileHash -LiteralPath $dispositionPath).Hash
$archived=Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped
Check (!(Test-Path -LiteralPath $dispositionPath) -and (Get-FileHash -LiteralPath (Join-Path $archived.archive 'g4-user-dispositions.json')).Hash -ceq $dispositionHash) 'user disposition moves unchanged without losing acceptance evidence'
$manifest=Read-G4ArchiveJson $archived.manifest
Check (@($manifest.files|Where-Object {$_.relativePath -ceq 'g4-user-dispositions.json' -and $_.sha256 -ceq $dispositionHash.ToLowerInvariant()}).Count -eq 1) 'user disposition is hash-bound in archive manifest'
# A reused PID is not an active historical controller; its lease start is required.
$script:normalArchiveState=(Get-Item Function:Get-G4ArchiveProcessState).ScriptBlock
function Get-G4ArchiveProcessState([int]$ProcessId,[string]$StartedUtc){
 if($ProcessId -eq 1001){$script:controllerStarts+=@($StartedUtc);if([string]::IsNullOrWhiteSpace($StartedUtc)){return 'unknown'}}
 return & $script:normalArchiveState $ProcessId $StartedUtc
}
foreach($mode in @('bound','foreign-token','missing-start')){
 $f=Fixture;$script:controllerStarts=@();$folder=Join-Path $f.runtime ('g4-faults\'+$f.fault)
 $lease=Read-G4ArchiveJson (Join-Path $folder 'lease.json');$lease|Add-Member NoteProperty token ('1'*32);$lease|Add-Member NoteProperty faultId $f.fault;$lease|Add-Member NoteProperty projectPath $f.config.projectPath;$lease|Add-Member NoteProperty session $f.session
 if($mode -ceq 'missing-start'){$lease.controllerStartedUtc=''}
 WriteJson (Join-Path $folder 'lease.json') $lease
 $ready=Read-G4ArchiveJson (Join-Path $folder 'ready.json');foreach($key in @('token','faultId','projectPath','session')){$ready|Add-Member NoteProperty $key $lease.$key};$ready|Add-Member NoteProperty controllerId 1001
 if($mode -ceq 'foreign-token'){$ready.token='2'*32}
 $readyPath=Join-Path $folder 'ready.json';WriteJson $readyPath $ready;$rawHash=(Get-FileHash -LiteralPath $readyPath).Hash
 if($mode -ceq 'bound'){
  $archived=Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped
  Check ($archived.state -ceq 'archived' -and @($script:controllerStarts|Where-Object {$_ -ceq '2026-11-12T10:00:00Z'}).Count -ge 2) 'reused PID resolves missing ready start only through token-bound fault lease'
  Check ((Get-FileHash -LiteralPath $readyPath).Hash -ceq $rawHash) 'resolving controller identity does not alter raw ready receipt'
 }else{Throws {Invoke-G4SessionArchive -RuntimeDirectory $f.runtime -ConfirmStopped} ($mode+' cannot bypass historical controller identity guard')}
}
Set-Item Function:Get-G4ArchiveProcessState -Value $script:normalArchiveState
'RESULT '+$script:checks+' G4 archive checks passed; process and job queries mocked; only synthetic fixture files moved'
