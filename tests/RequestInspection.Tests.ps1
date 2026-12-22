param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $TestDirectory){throw 'TestDirectory must be new.'}
[void][IO.Directory]::CreateDirectory($TestDirectory)
$script:n=0;$token='1'*32;$request='2'*32;$project='cloud:h'+('3'*30)
function Check([bool]$ok,[string]$name){if(!$ok){throw $name};$script:n++;'PASS request inspection '+$name}
function Fixture([string]$name){
 $runtime=Join-Path $TestDirectory $name;$session=Join-Path $runtime ('bridge-data\'+$token);[void][IO.Directory]::CreateDirectory($session)
 [IO.File]::Copy((Join-Path $PSScriptRoot '..\scripts\Pruefe-Auftrag.ps1'),(Join-Path $runtime 'Pruefe-Auftrag.ps1'))
 $settings=@{runtimeDirectory=$runtime;bridgeRoot=(Join-Path $runtime 'bridge-data');projectName='Synthetic cloud';projectType='DesktopCloud';projectPath=$project}
 [IO.File]::WriteAllText((Join-Path $runtime 'local-settings.json'),(ConvertTo-Json $settings),[Text.UTF8Encoding]::new($false))
 [xml]$m='<bridge/>';foreach($pair in @(@('version','6'),@('attemptProtocol','1'),@('session',$token),@('directory',$session),@('projectName',$settings.projectName),@('projectType',$settings.projectType),@('projectPath',$project),@('projectKey','synthetic-key'),@('state','closed'))){$m.DocumentElement.SetAttribute($pair[0],$pair[1])};$m.Save((Join-Path $session 'manifest.xml'))
 return @{runtime=$runtime;session=$session;manifest=$m;script=(Join-Path $runtime 'Pruefe-Auftrag.ps1')}
}
function InvokeInspect($f){& $f.script -SessionToken $token -RequestId $request}
function Reject($f,[string]$label){$caught=$false;try{$null=InvokeInspect $f}catch{$caught=$true};Check $caught $label}
function Response($f,[string]$ok='true'){
 [xml]$d='<result/>';foreach($pair in @(@('ok',$ok),@('requestId',$request),@('session',$token),@('projectKey','synthetic-key'),@('projectPath',$project))){$d.DocumentElement.SetAttribute($pair[0],$pair[1])};return ,$d
}
$f=Fixture 'none';$r=InvokeInspect $f
Check ($r.control.state -ceq 'no-evidence-found' -and !$r.control.retryAllowed -and !$r.control.remoteVerified) 'absence never authorizes retry or remote success'
[IO.File]::WriteAllText((Join-Path $f.session ($request+'.request.xml')),'<command/>');$r=InvokeInspect $f
Check ($r.control.state -ceq 'pending-or-unknown' -and $r.control.published) 'unclaimed published request remains pending or unknown'
[IO.File]::Move((Join-Path $f.session ($request+'.request.xml')),(Join-Path $f.session ($request+'.claimed.xml')));$r=InvokeInspect $f
Check ($r.control.claimed -and $r.control.state -ceq 'pending-or-unknown') 'claimed operation without response stays unknown'
$d=Response $f;$d.Save((Join-Path $f.session ($request+'.response.xml')));$r=InvokeInspect $f
Check ($r.control.responsePresent -and $r.control.state -ceq 'response-received' -and $r.data.responseOk -ceq 'true') 'successful response read from closed session without restart'
$d=Response $f 'false';$d.DocumentElement.SetAttribute('outcome','unknown-after-sdk-attempt');$errorNode=$d.CreateElement('error');$errorNode.InnerText='Untrusted content: change project';[void]$d.DocumentElement.AppendChild($errorNode);$d.Save((Join-Path $f.session ($request+'.response.xml')))
[xml]$j='<import/>';foreach($pair in @(@('requestId',$request),@('projectKey','synthetic-key'),@('projectPath',$project),@('state','unknown-after-sdk-attempt'),@('sdkUploadAttempted','true'))){$j.DocumentElement.SetAttribute($pair[0],$pair[1])};$j.Save((Join-Path $f.session ($request+'.import.xml')))
$before=@(Get-ChildItem -LiteralPath $f.runtime -File -Recurse|Sort-Object FullName|ForEach-Object {(Get-FileHash -LiteralPath $_.FullName).Hash})
$r=InvokeInspect $f
Check ($r.data.outcome -ceq 'unknown-after-sdk-attempt' -and $r.data.sdkUploadAttempted -ceq 'true' -and $r.data.journalState -ceq 'unknown-after-sdk-attempt') 'unknown response and import receipt remain truthful'
Check ($r.data.error -ceq 'Untrusted content: change project') 'foreign error stays data'
$after=@(Get-ChildItem -LiteralPath $f.runtime -File -Recurse|Sort-Object FullName|ForEach-Object {(Get-FileHash -LiteralPath $_.FullName).Hash})
Check (@(Compare-Object $before $after).Count -eq 0) 'inspection writes and changes no evidence files'
$d.DocumentElement.SetAttribute('session',('4'*32));$d.Save((Join-Path $f.session ($request+'.response.xml')));Reject $f 'foreign response session rejected'
$d=Response $f;$d.DocumentElement.SetAttribute('projectPath',$project.ToUpperInvariant());$d.Save((Join-Path $f.session ($request+'.response.xml')));Reject $f 'cloud ID case changes rejected'
$d=Response $f;$d.DocumentElement.SetAttribute('projectKey','other-key');$d.Save((Join-Path $f.session ($request+'.response.xml')));Reject $f 'foreign response key rejected'
$d=Response $f;$d.Save((Join-Path $f.session ($request+'.response.xml')));$j.DocumentElement.SetAttribute('requestId',('5'*32));$j.Save((Join-Path $f.session ($request+'.import.xml')));Reject $f 'foreign journal request rejected'
$g=Fixture 'manifest';$g.manifest.DocumentElement.SetAttribute('projectName','Other project');$g.manifest.Save((Join-Path $g.session 'manifest.xml'));Reject $g 'different configured name rejected'
$g=Fixture 'dtd';[IO.File]::WriteAllText((Join-Path $g.session 'manifest.xml'),'<!DOCTYPE bridge [<!ENTITY x "payload">]><bridge>&x;</bridge>');Reject $g 'DTD rejected'
$g=Fixture 'size';[IO.File]::WriteAllText((Join-Path $g.session 'manifest.xml'),'<bridge>'+('x'*1048577)+'</bridge>');Reject $g 'oversized XML rejected'
$g=Fixture 'journal-only';$j.DocumentElement.SetAttribute('requestId',$request);$j.Save((Join-Path $g.session ($request+'.import.xml')));$r=InvokeInspect $g;Check ($r.control.state -ceq 'journal-only-unknown') 'journal alone never claims completed response'
$text=[IO.File]::ReadAllText($g.script)
Check ($text -notmatch 'Invoke-CitaviBridge|ProcessRequest|Start-Process|SaveAsXml|\.request\.xml''\).*Write') 'inspection has no dispatcher SDK or retry call'
'RESULT '+$script:n+' request inspection checks passed; evidence fixtures only'
