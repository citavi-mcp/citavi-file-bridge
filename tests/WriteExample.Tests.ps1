param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
$TestDirectory=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($TestDirectory)
if(Test-Path -LiteralPath $TestDirectory){throw 'Write example test directory must be new.'}
[void][IO.Directory]::CreateDirectory($TestDirectory)
$source=Join-Path $PSScriptRoot '..\examples\Schreibtest.ps1'
$script:checks=0;$script:number=0
$stub=@'
[CmdletBinding()]
param([Parameter(Position=0)][string]$Operation,[int]$Limit,[string]$Id,[string]$Field,[string]$ChangesFile,[string]$UndoRequestId)
$ErrorActionPreference='Stop'
$path=Join-Path $PSScriptRoot 'state.json'
$s=Get-Content -LiteralPath $path -Raw -Encoding UTF8|ConvertFrom-Json
$s.operations=@($s.operations)+@($Operation)
$s.arguments=@($s.arguments)+@([pscustomobject]@{Operation=$Operation;Parameters=$PSBoundParameters})
$failed=$Operation -ceq $s.failOperation
if(!$failed){
 if($Operation -ceq 'apply-batch'){
  $s.changesPath=$ChangesFile
  $bytes=[IO.File]::ReadAllBytes($ChangesFile)
  $json=[Text.UTF8Encoding]::new($false,$true).GetString($bytes)
  $s.changesJson=$json;$s.changesBytes=[Convert]::ToBase64String($bytes)
  $change=ConvertFrom-Json $json
  $s.value=[string]$change[0].value
 }
 if($Operation -ceq 'undo'){$s.value=$s.original}
}
$s|ConvertTo-Json -Depth 10|Set-Content -LiteralPath $path -Encoding UTF8
if($failed -and $s.failKind -ceq 'throw'){throw 'synthetic failure; no real request'}
$doc=New-Object Xml.XmlDocument
$r=$doc.CreateElement('result');[void]$doc.AppendChild($r)
$r.SetAttribute('ok',$(if($failed){'false'}else{'true'}))
$r.SetAttribute('session',$(if($s.switchAt -ceq $Operation){'changed-session'}else{'synthetic-session'}))
switch($Operation){
 'status' {foreach($n in @('name','type','writes','dirty')){$r.SetAttribute($n,[string]$s.$n)}}
 'list' {$reference=$doc.CreateElement('reference');$reference.SetAttribute('id',$s.id);[void]$r.AppendChild($reference)}
 'get-field' {$r.InnerText=$s.value;if($s.encoded){$r.SetAttribute('encoding','base64')}}
 'apply-batch' {$r.SetAttribute('requestId',('a'*32))}
}
$doc.OuterXml
'@
function Assert([bool]$condition,[string]$message){if(!$condition){throw $message}}
function Pass([string]$label){$script:checks++;'PASS example '+$label}
function Fixture([hashtable]$overrides=@{}){
 $script:number++;$dir=Join-Path $TestDirectory ('f'+$script:number)
 [void][IO.Directory]::CreateDirectory($dir)
 [IO.File]::WriteAllText((Join-Path $dir 'Schreibtest.ps1'),[IO.File]::ReadAllText($source))
 [IO.File]::WriteAllText((Join-Path $dir 'Bruecke.ps1'),$stub)
 $original='Pr'+[char]0x00FC+'fung '+[char]0x00DC+'berblick & <Titel>'
 $state=@{name='Synthetic';type='DesktopSQLite';writes='true';dirty='false';id='synthetic-title-id';original=$original;value=$original;encoded=$false;operations=@();arguments=@();failOperation='';failKind='';switchAt='';changesJson='';changesBytes='';changesPath=''}
 foreach($n in $overrides.Keys){$state[$n]=$overrides[$n]}
 $state|ConvertTo-Json -Depth 10|Set-Content -LiteralPath (Join-Path $dir 'state.json') -Encoding UTF8
 [pscustomobject]@{Directory=$dir;Script=Join-Path $dir 'Schreibtest.ps1';State=Join-Path $dir 'state.json'}
}
function State($f){Get-Content -LiteralPath $f.State -Raw -Encoding UTF8|ConvertFrom-Json}
function Rejected($f,[string]$expectedSequence,[string]$pattern,[string]$label,[bool]$confirm=$true){
 $failure=$null;$messages=New-Object 'Collections.Generic.List[string]'
 try{& $f.Script -ConfirmSyntheticWriteTest:$confirm|ForEach-Object{[void]$messages.Add([string]$_)}}catch{$failure=$_}
 Assert ($null -ne $failure) ('Expected rejection: '+$label)
 Assert ($failure.Exception.Message -match $pattern) ('Unexpected error for '+$label+': '+$failure.Exception.Message)
 Assert (!(($messages -join "`n") -match 'PASS')) ('False PASS after '+$label)
 $state=State $f
 Assert (($state.operations -join ',') -ceq $expectedSequence) ('Unexpected invocation/retry after '+$label+': '+($state.operations -join ','))
 Pass $label
}

$f=Fixture
Rejected $f '' 'ConfirmSyntheticWriteTest' 'confirmation required before any stub call' $false
foreach($case in @(
 @{Label='wrong project name';Change=@{name='Other'}},
 @{Label='wrong project type';Change=@{type='DesktopCloud'}},
 @{Label='checkbox disabled';Change=@{writes='false'}},
 @{Label='unsaved project';Change=@{dirty='true'}}
)){
 $f=Fixture $case.Change
 Rejected $f 'status' 'gespeichertes Synthetic' ($case.Label+' rejects before mutation')
 $s=State $f;Assert ($s.value -ceq $s.original) ('Field changed after '+$case.Label)
 Assert (@(Get-ChildItem -LiteralPath $f.Directory -Filter 'Test-*.json').Count -eq 0) ('Changes JSON created after '+$case.Label)
}
$f=Fixture @{encoded=$true}
Rejected $f 'status,list,get-field' 'Kodierten Feldwert' 'encoded field rejected before apply'
Assert (@(Get-ChildItem -LiteralPath $f.Directory -Filter 'Test-*.json').Count -eq 0) 'Encoded value produced changes JSON'

$f=Fixture
$output=@(& $f.Script -ConfirmSyntheticWriteTest)
$s=State $f
Assert (($s.operations -join ',') -ceq 'status,list,get-field,apply-batch,get-field,save,undo,save,get-field') 'Success operation sequence differs'
Assert ($s.value -ceq $s.original) 'Success did not restore original title'
Assert (($output -join "`n") -match 'PASS: Title') 'Success lacks human completion message'
Pass 'success follows exact read apply save undo save read sequence and restores title'
$changes=@(ConvertFrom-Json $s.changesJson)
Assert ($s.changesJson.TrimStart().StartsWith('[') -and $changes.Count -eq 1) 'Changes must be one-element JSON array'
Assert ($changes[0].id -ceq $s.id -and $changes[0].field -ceq 'Title' -and $changes[0].expected -ceq $s.original -and $changes[0].value -ceq ($s.original+' [Brueckentest]')) 'Changes JSON lost ID, field, expected or value'
$bytes=[Convert]::FromBase64String($s.changesBytes)
Assert ([Text.UTF8Encoding]::new($false,$true).GetString($bytes) -ceq $s.changesJson) 'Changes JSON is not strict UTF8'
Assert (!($bytes.Length -ge 3 -and $bytes[0] -eq 239 -and $bytes[1] -eq 187 -and $bytes[2] -eq 191)) 'Changes JSON unexpectedly has BOM'
Pass 'one element changes array preserves identifier original value new value and UTF8 characters'
$getCalls=@($s.arguments|Where-Object{$_.Operation -ceq 'get-field'})
Assert ($getCalls.Count -eq 3) 'Expected three get-field checks'
foreach($call in $getCalls){Assert ($call.Parameters.Id -ceq $s.id -and $call.Parameters.Field -ceq 'Title') 'Field check lost ID or field'}
$undo=@($s.arguments|Where-Object{$_.Operation -ceq 'undo'})
Assert ($undo.Count -eq 1 -and $undo[0].Parameters.UndoRequestId -ceq ('a'*32)) 'Undo lost apply request ID'
Assert ($s.arguments[1].Parameters.Limit -eq 1) 'List did not select one test title'
Pass 'read checks and undo use identifiers returned by prior simulated responses'

foreach($operation in @('apply-batch','save','undo')){
 foreach($kind in @('throw','false')){
  $f=Fixture @{failOperation=$operation;failKind=$kind}
  $sequence=switch($operation){'apply-batch' {'status,list,get-field,apply-batch'};'save' {'status,list,get-field,apply-batch,get-field,save'};'undo' {'status,list,get-field,apply-batch,get-field,save,undo'}}
  $pattern=if($kind -eq 'throw'){'synthetic failure'}else{'Antwort pruefen'}
  Rejected $f $sequence $pattern ($operation+' '+$kind+' stops without retry or further mutation')
 }
}
$f=Fixture @{switchAt='apply-batch'}
Rejected $f 'status,list,get-field,apply-batch' 'Sitzung gewechselt' 'session switch aborts without PASS or further mutations'

# Initializers only generate fixture files; generated clients and macros are never run.
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$localInitializer=Join-Path $repo 'scripts\Initialize-Bridge.ps1'
$cloudInitializer=Join-Path $repo 'scripts\Initialize-CloudBridge.ps1'
$project=Join-Path $TestDirectory 'Synthetic.ctv6'
[IO.File]::WriteAllText($project,'synthetic fixture; never opened')
$runtime=Join-Path $TestDirectory 'generated-synthetic'
$null=& $localInitializer -ProjectPath $project -ProjectName 'Synthetic' -RuntimeDirectory $runtime -ConfirmLocalTestCopy
$generated=Join-Path $runtime 'Schreibtest.ps1'
Assert (Test-Path -LiteralPath $generated -PathType Leaf) 'Synthetic initializer omitted prepared example'
Assert ([Convert]::ToBase64String([IO.File]::ReadAllBytes($generated)) -ceq [Convert]::ToBase64String([IO.File]::ReadAllBytes($source))) 'Generated prepared example differs byte for byte'
Pass 'Synthetic name and filename generate byte identical prepared example'
$runtime=Join-Path $TestDirectory 'conflict-synthetic'
[void][IO.Directory]::CreateDirectory($runtime)
$conflict=Join-Path $runtime 'Schreibtest.ps1'
[IO.File]::WriteAllText($conflict,'preserve conflicting example')
$failure=$null
try{$null=& $localInitializer -ProjectPath $project -ProjectName 'Synthetic' -RuntimeDirectory $runtime -ConfirmLocalTestCopy}catch{$failure=$_}
Assert ($null -ne $failure -and $failure.Exception.Message -match 'Abweichender Feldtest') 'Conflicting prepared example not rejected in preflight'
Assert ([IO.File]::ReadAllText($conflict) -ceq 'preserve conflicting example') 'Conflicting prepared example was overwritten'
Assert (@(Get-ChildItem -LiteralPath $runtime -Force).Count -eq 1) 'Prepared example conflict left partial macro clients settings or directories'
Pass 'prepared example conflict preflight preserves existing file without partial runtime'
$runtime=Join-Path $TestDirectory 'other-local-name'
$null=& $localInitializer -ProjectPath $project -ProjectName 'Other' -RuntimeDirectory $runtime -ConfirmLocalTestCopy
Assert (!(Test-Path -LiteralPath (Join-Path $runtime 'Schreibtest.ps1'))) 'Other local project name received prepared write example'
Pass 'other local project name does not generate prepared example'
$otherProject=Join-Path $TestDirectory 'Other.ctv6'
[IO.File]::WriteAllText($otherProject,'synthetic fixture; never opened')
$runtime=Join-Path $TestDirectory 'other-local-file'
$null=& $localInitializer -ProjectPath $otherProject -ProjectName 'Synthetic' -RuntimeDirectory $runtime -ConfirmLocalTestCopy
Assert (!(Test-Path -LiteralPath (Join-Path $runtime 'Schreibtest.ps1'))) 'Other local filename received prepared write example'
Pass 'other local project filename does not generate prepared example'
$runtime=Join-Path $TestDirectory 'cloud-readonly'
$cloud=& $cloudInitializer -CloudProjectId ('h'+('1'*30)) -ProjectName 'Synthetic' -RuntimeDirectory $runtime
Assert (!(Test-Path -LiteralPath (Join-Path $runtime 'Schreibtest.ps1'))) 'Cloud readonly runtime received prepared write example'
$settings=Get-Content -LiteralPath $cloud.Settings -Raw -Encoding UTF8|ConvertFrom-Json
Assert ($settings.mode -ceq 'CloudReadOnly' -and !$settings.cloudWritesEnabled) 'Cloud fixture is not readonly'
Pass 'cloud readonly does not generate prepared example'
'RESULT '+$script:checks+' example checks passed'
