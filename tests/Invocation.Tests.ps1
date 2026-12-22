param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
$TestDirectory=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($TestDirectory)
if(Test-Path -LiteralPath $TestDirectory){throw 'Invocation test directory must be new.'}
[void][IO.Directory]::CreateDirectory($TestDirectory)
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$source=Join-Path $repo 'scripts\Bruecke.ps1'
$script:checks=0
$script:fixtureNumber=0
$token='a'*32
$key='synthetic-project-key'
$stub=@'
[CmdletBinding(PositionalBinding=$false)]
param([string]$Operation,[string]$SessionToken,[string]$ProjectKey,[string]$Id,[string]$Field,[string]$ChangesFile,[string]$RecordFile,[string]$CategoryCommandFile,[string]$UndoRequestId,[int]$Offset,[int]$Limit,[int]$TimeoutSeconds,[string]$OriginalSessionToken,[string]$OriginalRequestId)
$call=[ordered]@{Client=[IO.Path]::GetFileName($PSCommandPath);Parameters=$PSBoundParameters}
[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'call.json'),($call|ConvertTo-Json -Depth 5))
[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'request.marker'),'stub only; no bridge request')
'stub completed'
'@
function Pass([string]$label){$script:checks++;'PASS invocation '+$label}
function Assert([bool]$condition,[string]$message){if(!$condition){throw $message}}
function Fixture {
 $script:fixtureNumber++
 $runtime=Join-Path $TestDirectory ('f'+$script:fixtureNumber)
 $root=Join-Path $runtime 'bridge-data'
 $session=Join-Path $root $token
 [void][IO.Directory]::CreateDirectory($session)
 [IO.File]::WriteAllText((Join-Path $runtime 'Bruecke.ps1'),[IO.File]::ReadAllText($source))
 foreach($client in @('Invoke-CitaviBridge.ps1','Restore-CitaviBridge.ps1')){[IO.File]::WriteAllText((Join-Path $runtime $client),$stub)}
 $config=[ordered]@{protocolVersion=6;projectName='CitaviBridgeTest-Synthetic';projectPath='C:\synthetic\project.ctv6';projectType='DesktopSQLite';bridgeRoot=$root;runtimeDirectory=$runtime}
 $config|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $runtime 'local-settings.json') -Encoding UTF8
 $xml=New-Object Xml.XmlDocument
 $bridge=$xml.CreateElement('bridge');[void]$xml.AppendChild($bridge)
 $attributes=@{version='6';attemptProtocol='1';state='open';projectName=$config.projectName;projectPath=$config.projectPath;projectType=$config.projectType;session=$token;projectKey=$key;processId=[string]$PID;startedUtc=[DateTimeOffset]::UtcNow.ToString('o');directory=$session}
 foreach($name in $attributes.Keys){$bridge.SetAttribute($name,$attributes[$name])}
 $pointer=Join-Path $root 'testproject-session.xml';$live=Join-Path $session 'manifest.xml'
 $xml.Save($pointer);$xml.Save($live)
 [pscustomobject]@{Runtime=$runtime;Launcher=Join-Path $runtime 'Bruecke.ps1';Pointer=$pointer;Live=$live;Config=$config;Settings=Join-Path $runtime 'local-settings.json'}
}
function Change([string]$path,[string]$name,[string]$value){$xml=New-Object Xml.XmlDocument;$xml.Load($path);$xml.DocumentElement.SetAttribute($name,$value);$xml.Save($path)}
function Denied($fixture,[scriptblock]$action,[string]$label,[string]$messagePattern=''){
 $failure=$null
 try{& $action|Out-Null}catch{$failure=$_}
 Assert ($null -ne $failure) ('Expected rejection: '+$label)
 if($messagePattern){Assert ($failure.Exception.Message -match $messagePattern) ('Expected controlled German failure for '+$label+': '+$failure.Exception.Message)}
 foreach($marker in @('call.json','request.marker')){Assert (!(Test-Path -LiteralPath (Join-Path $fixture.Runtime $marker))) ('Client invoked after rejection: '+$label)}
 Pass $label
}
function Forwarded($fixture,[hashtable]$parameters,[string]$client,[string]$label){
 & $fixture.Launcher @parameters|Out-Null
 $call=Get-Content -LiteralPath (Join-Path $fixture.Runtime 'call.json') -Raw|ConvertFrom-Json
 Assert ($call.Client -ceq $client) ('Wrong client: '+$label)
 $expected=@{SessionToken=$token;ProjectKey=$key}
 foreach($name in $parameters.Keys){$expected[$name]=$parameters[$name]}
 if($client -eq 'Restore-CitaviBridge.ps1'){$expected.Remove('Operation')}
 elseif(!$expected.ContainsKey('Operation')){$expected.Operation='status'}
 Assert (@($call.Parameters.PSObject.Properties).Count -eq $expected.Count) ('Unexpected bound parameters: '+$label)
 foreach($name in $expected.Keys){Assert ([string]$call.Parameters.$name -ceq [string]$expected[$name]) ('Lost parameter '+$name+': '+$label)}
 Assert (Test-Path -LiteralPath (Join-Path $fixture.Runtime 'request.marker')) ('Missing stub marker: '+$label)
 Pass $label
}

$f=Fixture
Forwarded $f @{} 'Invoke-CitaviBridge.ps1' 'default status binds explicit session and key only'
foreach($operation in @('status','list','get-field','apply-batch','undo','snapshot','save','import-record','create-category-paths','assign-categories','rename-categories')){
 $f=Fixture
 $arguments=@{Operation=$operation}
 switch($operation){
  'list' {$arguments.Offset=17;$arguments.Limit=123}
  'get-field' {$arguments.Id='synthetic id with spaces';$arguments.Field='Title'}
  'apply-batch' {$arguments.ChangesFile='C:\synthetic files\changes.json'}
  'undo' {$arguments.UndoRequestId='b'*32}
  'import-record' {$arguments.RecordFile='C:\synthetic files\record.json'}
  {$_ -in @('create-category-paths','assign-categories','rename-categories')} {$arguments.CategoryCommandFile='C:\synthetic files\categories.json'}
 }
 $arguments.TimeoutSeconds=119
 Forwarded $f $arguments 'Invoke-CitaviBridge.ps1' ($operation+' preserves operation and named arguments')
}
$f=Fixture
& $f.Launcher list -Offset 0 -Limit 1|Out-Null
$call=Get-Content -LiteralPath (Join-Path $f.Runtime 'call.json') -Raw|ConvertFrom-Json
Assert ($call.Parameters.Operation -ceq 'list' -and $call.Parameters.Offset -eq 0 -and $call.Parameters.Limit -eq 1) 'Positional operation or explicit zero lost'
Pass 'positional operation and explicit zero preserved'
$f=Fixture
Forwarded $f @{Operation='restore';OriginalSessionToken=('b'*32);OriginalRequestId=('c'*32)} 'Restore-CitaviBridge.ps1' 'restore routes original identifiers and current session to fixed restore client'
$f=Fixture
$f.Config.projectType='DesktopCloud';$f.Config.projectPath='cloud:h'+('1'*30)
$f.Config|ConvertTo-Json|Set-Content -LiteralPath $f.Settings -Encoding UTF8
foreach($path in @($f.Pointer,$f.Live)){Change $path 'projectType' $f.Config.projectType;Change $path 'projectPath' $f.Config.projectPath}
Forwarded $f @{Operation='status'} 'Invoke-CitaviBridge.ps1' 'cloud identity binds explicit session and key'
$f=Fixture
$f.Config.projectType='DesktopCloud';$f.Config.projectPath='cloud:h'+('1'*30)
$f.Config|ConvertTo-Json|Set-Content -LiteralPath $f.Settings -Encoding UTF8
foreach($path in @($f.Pointer,$f.Live)){Change $path 'projectType' $f.Config.projectType;Change $path 'projectPath' $f.Config.projectPath.ToUpperInvariant()}
Denied $f {& $f.Launcher status} 'cloud project path comparison is case sensitive' 'Projekt'
$f=Fixture
[IO.File]::Move($f.Settings,($f.Settings+'.test-hidden'))
Denied $f {& $f.Launcher status} 'missing settings rejected before client invocation' 'nicht eingerichtet'

foreach($case in @(
 @{Label='missing pointer';Target='Pointer';Missing=$true;Pattern='Sitzungsdatei'},
 @{Label='missing live manifest';Target='Live';Missing=$true;Pattern='Sitzungsdatei'},
 @{Label='closed pointer';Target='Pointer';Name='state';Value='closed';Pattern='geschlossen'},
 @{Label='closed live manifest';Target='Live';Name='state';Value='closed';Pattern='geschlossen'},
 @{Label='wrong project name';Target='Pointer';Name='projectName';Value='Other';Pattern='Projekt'},
 @{Label='wrong project type';Target='Pointer';Name='projectType';Value='DesktopCloud';Pattern='Projekt'},
 @{Label='wrong project path';Target='Pointer';Name='projectPath';Value='C:\other.ctv6';Pattern='Projekt'},
 @{Label='wrong protocol version';Target='Pointer';Name='version';Value='5';Pattern='Projekt'},
 @{Label='wrong attempt protocol';Target='Pointer';Name='attemptProtocol';Value='2';Pattern='Projekt'},
 @{Label='empty key';Target='Pointer';Name='projectKey';Value='';Pattern='Sitzungsbindung'},
 @{Label='invalid session token';Target='Pointer';Name='session';Value='../escape';Pattern='Sitzungsbindung'},
 @{Label='wrong pointer directory';Target='Pointer';Name='directory';Value='C:\wrong';Pattern='Sitzungsordner'},
 @{Label='wrong live directory';Target='Live';Name='directory';Value='C:\wrong';Pattern='Sitzungsordner'},
 @{Label='live key mismatch';Target='Live';Name='projectKey';Value='other-key';Pattern='Sitzungsbindung'},
 @{Label='live session mismatch';Target='Live';Name='session';Value=('d'*32);Pattern='Sitzungsbindung'},
 @{Label='live timestamp mismatch';Target='Live';Name='startedUtc';Value='2000-01-01T00:00:00Z';Pattern='Sitzungsbindung'},
 @{Label='live PID mismatch';Target='Live';Name='processId';Value='2147483647';Pattern='Sitzungsbindung'},
 @{Label='live project mismatch';Target='Live';Name='projectName';Value='Other';Pattern='Projekt'},
 @{Label='DTD prohibited';Target='Pointer';Dtd=$true;Pattern='Sitzungsdatei'}
)){
 $f=Fixture;$path=$f.($case.Target)
 if($case.Missing){[IO.File]::Move($path,($path+'.test-hidden'))}
 elseif($case.Dtd){[IO.File]::WriteAllText($path,'<!DOCTYPE bridge [<!ENTITY injected "open">]><bridge state="&injected;"/>')}
 else{Change $path $case.Name $case.Value}
 Denied $f {& $f.Launcher status} $case.Label $case.Pattern
}
foreach($case in @(
 @{Label='dead PID';Name='processId';Value='2147483647';Pattern='laeuft'},
 @{Label='reused PID';Name='startedUtc';Value='1900-01-01T00:00:00Z';Pattern='veraltet'},
 @{Label='invalid PID';Name='processId';Value='not-a-number';Pattern='Prozessbindung'},
 @{Label='invalid timestamp';Name='startedUtc';Value='not-a-date';Pattern='Prozessbindung'},
 @{Label='non UTC timestamp';Name='startedUtc';Value='2026-01-01T00:00:00+01:00';Pattern='Prozessbindung'}
)){
 $f=Fixture;foreach($path in @($f.Pointer,$f.Live)){Change $path $case.Name $case.Value}
 Denied $f {& $f.Launcher status} $case.Label $case.Pattern
}
foreach($setting in @('bridgeRoot','runtimeDirectory')){
 $f=Fixture;$f.Config[$setting]='C:\synthetic-relocated';$f.Config|ConvertTo-Json|Set-Content -LiteralPath $f.Settings -Encoding UTF8
 Denied $f {& $f.Launcher status} ('rejects relocated '+$setting) 'verschoben'
}
$f=Fixture
Denied $f {& $f.Launcher status -SessionToken ('b'*32)} 'caller cannot override session token'
$f=Fixture
Denied $f {& $f.Launcher execute-anything} 'free operation rejected'
$f=Fixture
Denied $f {& $f.Launcher restore} 'restore requires original identifiers' 'Restore braucht'
$f=Fixture
Denied $f {& $f.Launcher status -OriginalSessionToken ('b'*32)} 'original identifiers rejected for ordinary operations' 'nur fuer restore'
$f=Fixture
Denied $f {& $f.Launcher restore -OriginalSessionToken ('b'*32) -OriginalRequestId ('c'*32) -TimeoutSeconds 20} 'restore rejects ordinary client arguments' 'gehoert nicht'

$project=Join-Path $TestDirectory 'synthetic.ctv6';[IO.File]::WriteAllText($project,'synthetic fixture only')
foreach($kind in @('local','cloud')){
 $initializer=Join-Path $repo $(if($kind -eq 'local'){'scripts\Initialize-Bridge.ps1'}else{'scripts\Initialize-CloudBridge.ps1'})
 $arguments=if($kind -eq 'local'){@{ProjectPath=$project;ProjectName='CitaviBridgeTest-Synthetic';ConfirmLocalTestCopy=$true}}else{@{CloudProjectId=('h'+('1'*30));ProjectName='CitaviBridgeTest-Synthetic'}}
 $runtime=Join-Path $TestDirectory ($kind+'-conflict');[void][IO.Directory]::CreateDirectory($runtime)
 [IO.File]::WriteAllText((Join-Path $runtime 'Bruecke.ps1'),'preserve conflict')
 $arguments.RuntimeDirectory=$runtime
 $failure=$null;try{& $initializer @arguments|Out-Null}catch{$failure=$_}
 Assert ($null -ne $failure -and $failure.Exception.Message -match 'Kurzbefehl') ($kind+' helper conflict not rejected')
 Assert ([IO.File]::ReadAllText((Join-Path $runtime 'Bruecke.ps1')) -ceq 'preserve conflict') ($kind+' helper conflict overwritten')
 Assert (@(Get-ChildItem -LiteralPath $runtime -Force).Count -eq 1) ($kind+' conflict left partial macro or settings')
 Pass ($kind+' initializer preflights helper conflict before partial output')
 $arguments.RuntimeDirectory=Join-Path $TestDirectory ($kind+'-generated')
 $generated=& $initializer @arguments
 $helper=Join-Path $arguments.RuntimeDirectory 'Bruecke.ps1'
 Assert ([IO.File]::ReadAllText($helper) -ceq [IO.File]::ReadAllText($source)) ($kind+' generated helper differs from source')
 Pass ($kind+' initializer emits exact helper source')
}
'RESULT '+$script:checks+' invocation checks passed'
