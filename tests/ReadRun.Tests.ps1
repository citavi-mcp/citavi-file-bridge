param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $TestDirectory){throw 'New test directory required.'}
[void][IO.Directory]::CreateDirectory($TestDirectory)
$script:n=0
function Check([bool]$ok,[string]$label){if(!$ok){throw $label};$script:n++;'PASS read run '+$label}
$fake=@'
param([string]$Operation,[int]$Offset=0,[int]$Limit=200,[string]$Id,[string]$Field,[int]$TimeoutSeconds)
$ErrorActionPreference='Stop'
$config=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'local-settings.json') -Raw|ConvertFrom-Json
$statePath=Join-Path $PSScriptRoot 'state.json';$state=Get-Content -LiteralPath $statePath -Raw|ConvertFrom-Json
[IO.File]::AppendAllText((Join-Path $PSScriptRoot 'calls.txt'),$Operation+':'+$Offset+"`n")
$session=Join-Path $config.bridgeRoot ('a'*32);$rid=[guid]::NewGuid().ToString('N')
if($Operation -eq 'save' -and $state.mode -ne 'accept-write'){throw 'Cloud-Prototyp ist ReadOnly; kein Schreibauftrag versandt.'}
[IO.File]::WriteAllText((Join-Path $session ($rid+'.claimed.xml')),'<command/>')
[xml]$reply='<result ok="true"/>';$r=$reply.DocumentElement
foreach($pair in @(@('session',('a'*32)),@('requestId',$rid),@('projectPath',$config.projectPath),@('readScope','cloud-sdk-cache'),@('remoteVerified','false'))){$r.SetAttribute($pair[0],$pair[1])}
switch($Operation){
 status {
  $state.statuses++;$r.SetAttribute('name',$config.projectName);$r.SetAttribute('type','DesktopCloud');$r.SetAttribute('writes','False');$r.SetAttribute('dirty','False');$count=$state.count;if($state.mode -eq 'end-change' -and $state.statuses -gt 1){$count++};$r.SetAttribute('total',[string]$count)
  $ready=$reply.CreateElement('cloudReadiness');foreach($pair in @(@('available','True'),@('initialized','True'),@('readPermission','True'),@('dirty','False'),@('unsavedChangesCount','0'),@('configuredWrites','False'))){$ready.SetAttribute($pair[0],$pair[1])};[void]$r.AppendChild($ready)
  if($state.mode -eq 'dirty'){$r.SetAttribute('dirty','True')}
  if($state.mode -eq 'remote-claim'){$r.SetAttribute('remoteVerified','true')}
 }
 list {
  $r.SetAttribute('total',[string]$state.count);if($state.mode -eq 'page-change' -and $Offset -gt 0){$r.SetAttribute('total',[string]($state.count+1))}
  for($i=$Offset+1;$i -le [Math]::Min($state.count,$Offset+$Limit);$i++){$ref=$reply.CreateElement('reference');$number=$i;if($state.mode -eq 'duplicate' -and $i -eq 3){$number=1};$ref.SetAttribute('id',('00000000-0000-0000-0000-{0:D12}' -f $number));$ref.InnerText='Synthetic '+$i;[void]$r.AppendChild($ref)}
  if($state.mode -eq 'session-change'){$r.SetAttribute('session',('b'*32))}
 }
 get-field {$r.InnerText='Synthetic title'}
 snapshot {
  $state.snapshots++;[xml]$d='<CitaviExchangeData><References/></CitaviExchangeData>'
  for($i=1;$i -le $state.count;$i++){$ref=$d.CreateElement('Reference');$ref.SetAttribute('id',('00000000-0000-0000-0000-{0:D12}' -f $i));$title=$d.CreateElement('Title');$title.InnerText='Synthetic '+$i;if($state.mode -eq 'snapshot-change' -and $state.snapshots -eq 2 -and $i -eq 1){$title.InnerText='Changed'};[void]$ref.AppendChild($title);[void]$d.DocumentElement.FirstChild.AppendChild($ref)}
  $path=Join-Path $session ('snapshot-'+$state.snapshots+'.xml');if($state.mode -eq 'outside-snapshot'){$path=Join-Path $PSScriptRoot 'outside.xml'};$d.Save($path);$r.SetAttribute('file',$path)
 }
 save {$r.SetAttribute('saved','true')}
 default {throw 'Unexpected operation'}
}
[IO.File]::WriteAllText($statePath,(ConvertTo-Json $state));$reply.OuterXml
'@
function Fixture([string]$name,[string]$mode='normal',[int]$count=5){
 $root=Join-Path $TestDirectory $name;$bridge=Join-Path $root 'bridge-data';[void][IO.Directory]::CreateDirectory((Join-Path $bridge ('a'*32)))
 [IO.File]::Copy((Join-Path $PSScriptRoot '..\scripts\Lesetest.ps1'),(Join-Path $root 'Lesetest.ps1'))
 [IO.File]::WriteAllText((Join-Path $root 'Bruecke.ps1'),$fake,[Text.UTF8Encoding]::new($true))
 $config=@{runtimeDirectory=$root;bridgeRoot=$bridge;projectName='Synthetic read';projectType='DesktopCloud';mode='CloudReadOnly';cloudWritesEnabled=$false;projectPath=('cloud:h'+('1'*30))}
 [IO.File]::WriteAllText((Join-Path $root 'local-settings.json'),(ConvertTo-Json $config),[Text.UTF8Encoding]::new($true))
 [IO.File]::WriteAllText((Join-Path $root 'state.json'),(ConvertTo-Json @{mode=$mode;count=$count;statuses=0;snapshots=0}))
 return $root
}
$root=Fixture 'normal';$r=& (Join-Path $root 'Lesetest.ps1') -PageSize 2
$report=Get-Content -LiteralPath (Join-Path $root 'Lesetest.json') -Raw|ConvertFrom-Json
$calls=@(Get-Content -LiteralPath (Join-Path $root 'calls.txt'))
Check ($r.state -ceq 'read-test-passed' -and $r.references -eq 5 -and !$r.remoteVerified -and !$r.userIdentityConfirmed) 'read test passes without claiming identity or remote verification'
Check (@($calls|Where-Object {$_ -like 'list:*'}).Count -eq 3 -and $calls -contains 'list:0' -and $calls -contains 'list:2' -and $calls -contains 'list:4') 'all pages read once with advancing offsets'
Check ($r.probeCount -eq 3 -and @($calls|Where-Object {$_ -like 'get-field:*'}).Count -eq 3) 'first middle last IDs sampled'
Check (@($report.snapshotFiles).Count -eq 2 -and $report.snapshotSha256[0] -ceq $report.snapshotSha256[1] -and $report.snapshotFiles[0] -cne $report.snapshotFiles[1]) 'two distinct semantically matching snapshots checked'
Check ($report.writeProbeRejectedBeforePublication -and @($calls|Where-Object {$_ -like 'save:*'}).Count -eq 1) 'one deliberately blocked save with no publication'
Check (@($report.operations).Count -eq 10 -and $report.listTotalSeconds -ge 0 -and $report.maxListSeconds -ge 0) 'per-call and aggregate listing durations recorded'
$before=$calls.Count;$failed=$false;try{$null=& (Join-Path $root 'Lesetest.ps1')}catch{$failed=$true}
Check ($failed -and @(Get-Content -LiteralPath (Join-Path $root 'calls.txt')).Count -eq $before) 'existing report prevents automatic rerun'
foreach($mode in @('dirty','remote-claim','page-change','duplicate','session-change','snapshot-change','outside-snapshot','end-change','accept-write')){
 $root=Fixture $mode $mode;$failed=$false;try{$null=& (Join-Path $root 'Lesetest.ps1') -PageSize 2}catch{$failed=$true}
 $report=Get-Content -LiteralPath (Join-Path $root 'Lesetest.json') -Raw|ConvertFrom-Json
 Check ($failed -and $report.state -ceq 'stopped') ($mode+' stops with durable local failure evidence')
}
$root=Fixture 'empty' 'normal' 0;$r=& (Join-Path $root 'Lesetest.ps1') -PageSize 2
Check ($r.references -eq 0 -and $r.probeCount -eq 0 -and $r.state -ceq 'read-test-passed') 'empty project handled without inventing sample IDs'
$root=Fixture 'limit';$failed=$false;try{$null=& (Join-Path $root 'Lesetest.ps1') -MaxReferences 2}catch{$failed=$true}
Check ($failed -and @(Get-Content -LiteralPath (Join-Path $root 'calls.txt')).Count -eq 1) 'explicit reference bound stops before list'
'RESULT '+$script:n+' read-run checks passed; fake file client only'
