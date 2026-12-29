[CmdletBinding()]
param([string]$CitaviBin,[string]$TestRoot,[switch]$C5Only,[switch]$Parallel,[int]$MaxWorkers,[int]$PlanShards)
$ErrorActionPreference='Stop'
# Most suites wait for the disk or for real deadlines, so one process per logical core keeps the machine responsive.
if(!$MaxWorkers){$MaxWorkers=[Math]::Max(2,[Math]::Min(16,[Environment]::ProcessorCount))}
if(!$PlanShards){$PlanShards=12}
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if($TestRoot){$testRoot=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($TestRoot)}
elseif($C5Only){$testRoot=Join-Path $repo ('build\'+[guid]::NewGuid().ToString('N').Substring(0,8))}
else{
 # The independence suite requires a runtime outside the checkout.
 $testRoot=Join-Path ([IO.Path]::GetTempPath()) ('cb-'+[guid]::NewGuid().ToString('N').Substring(0,8))
}
if(Test-Path -LiteralPath $testRoot){throw 'TestRoot muss neu sein.'}
[void][IO.Directory]::CreateDirectory($testRoot)

function Invoke-ParallelPsJobs {
 param([Parameter(Mandatory)][object[]]$Jobs,[Parameter(Mandatory)][string]$LogDir,[int]$Workers)
 $Workers=[Math]::Max(1,[Math]::Min(16,$Workers))
 [void][IO.Directory]::CreateDirectory($LogDir)
 $queue=[System.Collections.Queue]::new()
 foreach($j in $Jobs){$queue.Enqueue($j)}
 $running=[System.Collections.Generic.List[object]]::new()
 $completed=[System.Collections.Generic.List[object]]::new()
 while($queue.Count -gt 0 -or $running.Count -gt 0){
  while($queue.Count -gt 0 -and $running.Count -lt $Workers){
   $j=$queue.Dequeue()
   $outLog=Join-Path $LogDir ($j.Name+'.out.log')
   $errLog=Join-Path $LogDir ($j.Name+'.err.log')
   $quotedArgs=($j.Args|ForEach-Object {
    $s=[string]$_
    if($s -match '[\s"]'){'"'+($s.Replace('"','\"'))+'"'}else{$s}
   }) -join ' '
   $proc=Start-Process -FilePath 'powershell.exe' -ArgumentList $quotedArgs -WindowStyle Hidden -PassThru -RedirectStandardOutput $outLog -RedirectStandardError $errLog
   $null=$proc.Handle
   $running.Add([pscustomobject]@{Job=$j;Proc=$proc;OutLog=$outLog;ErrLog=$errLog;Start=[DateTime]::UtcNow})
  }
  Start-Sleep -Milliseconds 120
  for($i=$running.Count-1;$i -ge 0;$i--){
   $item=$running[$i]
   if($item.Proc.HasExited){
    $item.Proc.WaitForExit()
    $completed.Add([pscustomobject]@{Name=$item.Job.Name;Order=$item.Job.Order;ExitCode=$item.Proc.ExitCode;OutLog=$item.OutLog;ErrLog=$item.ErrLog;Seconds=[Math]::Round(([DateTime]::UtcNow-$item.Start).TotalSeconds,1)})
    $item.Proc.Dispose()
    $running.RemoveAt($i)
   }
  }
 }
 return $completed|Sort-Object Order
}

$workers=[Math]::Max(1,[Math]::Min(16,$MaxWorkers))
$shards=1
if($Parallel){
 $shards=[Math]::Max(1,[Math]::Min(16,$PlanShards))
 if(!$PSBoundParameters.ContainsKey('PlanShards')){$shards=[Math]::Min($shards,$workers)}
}
$jobs=[System.Collections.Generic.List[object]]::new()
# Suites of independent cases. In a parallel run each shard reports its own number of checks, the runner adds them up.
$shardedSuites=[ordered]@{
 G4TerminalCompletion=@{Shards=8;Folder='tc';Result='terminal completion checks passed; all adapter and process functions inert'}
 G4Worker=@{Shards=4;Folder='gw';Result='prewarm checks passed; emitted scripts executed with inert functions only'}
 MatrixSeed=@{Shards=4;Folder='ms';Result='matrix seed checks passed; fake file client only'}
}
$binArgs=@()
if($CitaviBin){$binArgs=@('-CitaviBin',$CitaviBin)}

function Add-TestJob([string]$Name,[string]$Script,[string[]]$Arguments){
 $jobs.Add([pscustomobject]@{Name=$Name;Order=$jobs.Count;Args=@('-NoProfile','-File',$Script)+$Arguments})
}
function Add-ScriptTest([string]$Name,[string]$Directory,[string[]]$Extra=@()){
 $arguments=@()
 if($Directory){$arguments=@('-TestDirectory',(Join-Path $testRoot $Directory))}
 Add-TestJob $Name (Join-Path $repo ('tests\'+$Name+'.Tests.ps1')) ($arguments+$Extra)
}
# C5PlanTests creates synthetic PDFs below its output directory.
$planRoot=Join-Path $testRoot 'runtime\imports'
function Add-SdkTest([string]$Name){
 $outputRoot=if($Name -eq 'C5PlanTests'){$planRoot}else{$testRoot}
 $arguments=@('-Main',$Name,'-Macro',$fixture.Macro,'-OutputDirectory',(Join-Path $outputRoot $Name))+$binArgs
 Add-TestJob $Name $sdkRunner $arguments
}

$projectFile='Example-Test.ctv6'
$projectName='Example''s "Local Test"'
if($C5Only){$projectFile='C5-Synthetic.ctv6';$projectName='C5 Synthetic'}
$dummy=Join-Path $testRoot $projectFile
[IO.File]::WriteAllText($dummy,'SYNTHETIC SETUP FILE - NOT A CITAVI DATABASE')
$initializer=Join-Path $PSScriptRoot 'Initialize-Bridge.ps1'
$runtime=Join-Path $testRoot 'runtime'
$fixture=& $initializer -ProjectPath $dummy -ProjectName $projectName -RuntimeDirectory $runtime -ConfirmLocalTestCopy
$sdkRunner=Join-Path $PSScriptRoot 'Invoke-CoreTest.ps1'
Add-ScriptTest 'Compilation' 'cp' $binArgs
Add-ScriptTest 'BridgeWindow' ''
if(!$C5Only){
 if($Parallel -and $workers -gt 1){
  # The watchdog cases wait for real deadlines. Overlap independent cases without shortening those deadlines.
  foreach($suite in $shardedSuites.GetEnumerator()){
   $count=[Math]::Min($suite.Value.Shards,$workers)
   for($s=0;$s -lt $count;$s++){
    $name=$suite.Key+'-S'+$s
    Add-TestJob $name (Join-Path $repo ('tests\'+$suite.Key+'.Tests.ps1')) @('-TestDirectory',(Join-Path $testRoot ($suite.Value.Folder+$s)),'-ShardIndex',$s,'-ShardCount',$count)
   }
  }
 }else{foreach($suite in $shardedSuites.GetEnumerator()){Add-ScriptTest $suite.Key $suite.Value.Folder}}
 Add-ScriptTest 'G4Session' 'G4Session'
}
$workflowGroups=@('Completion','RestartMismatch','Guards')
if($Parallel -and $workers -gt 1){
 foreach($group in $workflowGroups){
  $name='C5MatrixWorkflow-'+$group
  Add-TestJob $name (Join-Path $repo 'tests\C5MatrixWorkflow.Tests.ps1') @('-TestDirectory',(Join-Path $testRoot ('wf-'+$group)),'-Group',$group)
 }
}else{
 Add-ScriptTest 'C5MatrixWorkflow' 'C5MatrixWorkflow'
}
if($shards -gt 1){
 # All plan shards read this run's executable. Each process owns its SDK state and case directory.
 $planBin=Join-Path $testRoot 'C5PlanTests-bin'
 & powershell.exe -NoProfile -File $sdkRunner -Main C5PlanTests -Macro $fixture.Macro -OutputDirectory $planBin -CompileOnly @binArgs
 if($LASTEXITCODE -ne 0){throw 'Kompilierung von C5PlanTests fehlgeschlagen.'}
 $planExe=Join-Path $planBin 'C5PlanTests.exe'
 foreach($s in 0..($shards-1)){
  $name='C5PlanTests-S'+$s
  $arguments=@('-Main','C5PlanTests','-Macro',$fixture.Macro,'-OutputDirectory',(Join-Path $planRoot $name),'-CompiledExe',$planExe,'-ExtraArgs',"shard:$s/$shards")+$binArgs
  Add-TestJob $name $sdkRunner $arguments
 }
}else{
 Add-SdkTest 'C5PlanTests'
}
Add-SdkTest 'C101ExtendedTests'
Add-SdkTest 'ReviewTests'
Add-SdkTest 'V140Tests'
foreach($name in 'C5OriginalMode','C5ArchiveProof','C5Start','C5MatrixPreparation','C5PlanClient','C101CloudBlock'){
 Add-ScriptTest $name $name
}
foreach($name in 'C5RelationTests','C5SafetyTests','C5PeopleTests','C5FieldTests'){Add-SdkTest $name}

if(!$C5Only){
 # Each protocol suite publishes its own manifest and requests. Give simultaneous runs separate bridge roots.
 $clientRuntime=$runtime
 if($Parallel){
  $clientRuntime=Join-Path $testRoot 'protocol'
  $null=& $initializer -ProjectPath $dummy -ProjectName $projectName -RuntimeDirectory $clientRuntime -ConfirmLocalTestCopy
 }
 Add-TestJob 'ClientProtocol' (Join-Path $repo 'tests\ClientProtocol.Tests.ps1') @('-RuntimeDirectory',$clientRuntime)
 Add-TestJob 'DispatchProtocol' (Join-Path $repo 'tests\DispatchProtocol.Tests.ps1') (@('-RuntimeDirectory',$runtime,'-HostOutputDirectory',(Join-Path $testRoot 'h'))+$binArgs)
 $directories=[ordered]@{
  Initialization='i';CloudInitialization='ci';CloudClient='cc';Invocation='iv';WriteExample='we'
  Independence='in';CategorySnapshot='';ArchiveInspection='ar';MatrixPreparation='mx'
  RequestInspection='ri';ClaimedTimeout='ct';ReadRun='rr';SnapshotCompare='sc'
  ImportRun='ir';WordRecovery='wr';ServerPreparation='sr'
 }
 foreach($suite in $directories.GetEnumerator()){Add-ScriptTest $suite.Key $suite.Value}
 Add-ScriptTest 'IdentityInspection' 'id' $binArgs
 foreach($name in 'G4Observer','G4FaultControl','G4Initialization','G4UploadPdf','G4ArchiveBinding','G4Recovery','G4Prewarm','G4ArchiveSession','G4Decisions','G4PhaseEnd','G4RecoveryCorrection'){
  Add-ScriptTest $name $name
 }
 foreach($name in 'SdkIsolationTests','FieldTests','PdfImportTests','CloudImportTests','MatrixImportTests','ChapterCategoryTests','CategoryRenameTests','LockTests','DispatchTests','CloudPolicyTests'){
  Add-SdkTest $name
 }
 Add-TestJob 'CloudAttachmentPrototype' (Join-Path $PSScriptRoot 'Test-CloudAttachmentPrototype.ps1') (@('-TestDirectory',(Join-Path $testRoot 'a'))+$binArgs)
}

if($Parallel){
 # Longest suites first, small ones fill the gaps at the end. This changes the start order only, the report keeps the original one.
 $longest='G4Session','C5PlanTests-*','C101ExtendedTests','MatrixSeed*','G4FaultControl','G4Worker*','G4TerminalCompletion-*','C5MatrixWorkflow-*',
          'CloudAttachmentPrototype','ImportRun','C5OriginalMode','Compilation','ClientProtocol','DispatchProtocol'
 $scheduled=$jobs | Sort-Object @{Expression={
  $name=$_.Name;$rank=0
  while($rank -lt $longest.Count -and $name -notlike $longest[$rank]){$rank++}
  $rank
 }},Order
 $done=Invoke-ParallelPsJobs -Jobs $scheduled -LogDir (Join-Path $testRoot '_parallel_logs') -Workers $workers
 $planChecks=0
 $workflowChecks=0
 $shardChecks=@{}
 $failures=@()
 foreach($r in $done){
  Write-Verbose ('{0}: {1:N1} s' -f $r.Name,$r.Seconds)
  $isPlanShard=$r.Name -like 'C5PlanTests-S*'
  $isWorkflowGroup=$r.Name -like 'C5MatrixWorkflow-*'
  $sharded=$shardedSuites[($r.Name -replace '-S\d+$','')];$isSuiteShard=$sharded -and $r.Name -match '-S\d+$'
  $summaries=0
  foreach($line in (Get-Content -LiteralPath $r.OutLog)){
   if($isPlanShard -and $line -match '^GROUP '){Write-Verbose $line;continue}
   if($isPlanShard -and $line -match '^C5 PLAN CHECKS=(\d+)$'){
    $planChecks+=[int]$Matches[1];$summaries++
   }elseif($isWorkflowGroup -and $line -match '^RESULT (\d+) C5 workflow checks;'){
    $workflowChecks+=[int]$Matches[1];$summaries++
   }elseif($isSuiteShard -and $line -match ('^RESULT (\d+) '+[regex]::Escape($sharded.Result)+'$')){
    $shardChecks[$sharded.Folder]+=[int]$Matches[1];$summaries++
   }else{$line}
  }
  Get-Content -LiteralPath $r.ErrLog
  if($r.ExitCode -ne 0){$failures+=($r.Name+' (Exit '+$r.ExitCode+')')}
  elseif(($isPlanShard -or $isWorkflowGroup -or $isSuiteShard) -and $summaries -ne 1){$failures+=($r.Name+' (Ergebniszeile fehlt oder ist mehrdeutig)')}
 }
 if($failures.Count){throw ('Offline-Pruefung fehlgeschlagen: '+($failures -join ', '))}
 if($shards -gt 1){"C5 PLAN CHECKS=$planChecks"}
 if($workers -gt 1){"RESULT $workflowChecks C5 workflow checks; explicit fake file endpoints only, no live Citavi"}
 foreach($suite in $shardedSuites.Values){if($shardChecks.ContainsKey($suite.Folder)){"RESULT $($shardChecks[$suite.Folder]) $($suite.Result)"}}
}else{
 foreach($job in $jobs){
  $arguments=$job.Args
  & powershell.exe @arguments
  if($LASTEXITCODE -ne 0){throw ('Offline-Pruefung fehlgeschlagen: '+$job.Name+' (Exit '+$LASTEXITCODE+')')}
 }
}
if($C5Only){'C5-Teilpruefung abgeschlossen; keine Gesamt- oder Live-Abnahme. Ergebnisse: '+$testRoot}
else{'Alle Kern- und Clienttests bestanden. Ergebnisse: '+$testRoot}
