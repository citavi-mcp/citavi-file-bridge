[CmdletBinding()]
param(
 [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{32}$')][string]$SessionToken,
 [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{32}$')][string]$RequestId
)
$ErrorActionPreference='Stop'
# Inspect durable evidence only. Never invoke a client, retry, save or mutate Citavi.
$runtime=[IO.Path]::GetFullPath($PSScriptRoot)
$settings=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $runtime 'local-settings.json'),[Text.UTF8Encoding]::new($false,$true)))
$bridge=Join-Path $runtime 'bridge-data'
if($settings.runtimeDirectory -ine $runtime -or $settings.bridgeRoot -ine $bridge -or $settings.projectType -cnotin @('DesktopSQLite','DesktopCloud')){throw 'Laufzeitbindung stimmt nicht.'}
$session=Join-Path $bridge $SessionToken
function ReadXml([string]$path){
 $cfg=New-Object Xml.XmlReaderSettings;$cfg.DtdProcessing=[Xml.DtdProcessing]::Prohibit;$cfg.XmlResolver=$null;$cfg.MaxCharactersInDocument=1048576
 $stream=[IO.File]::Open($path,[IO.FileMode]::Open,[IO.FileAccess]::Read,([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
 try{$reader=[Xml.XmlReader]::Create($stream,$cfg);try{$d=New-Object Xml.XmlDocument;$d.XmlResolver=$null;$d.Load($reader);return ,$d}finally{$reader.Dispose()}}finally{$stream.Dispose()}
}
function SamePath([string]$left,[string]$right){if($settings.projectType -ceq 'DesktopCloud'){return [String]::Equals($left,$right,[StringComparison]::Ordinal)};return [String]::Equals($left,$right,[StringComparison]::OrdinalIgnoreCase)}
$m=(ReadXml (Join-Path $session 'manifest.xml')).DocumentElement
if($m.get_Name() -cne 'bridge' -or $m.GetAttribute('version') -cne '6' -or $m.GetAttribute('attemptProtocol') -cne '1' -or
 $m.GetAttribute('session') -cne $SessionToken -or $m.GetAttribute('directory') -ine $session -or
 $m.GetAttribute('projectName') -cne $settings.projectName -or $m.GetAttribute('projectType') -cne $settings.projectType -or
 !(SamePath $m.GetAttribute('projectPath') $settings.projectPath)){throw 'Sitzungsmanifest passt nicht zur festen Laufzeitbindung.'}
$request=Join-Path $session ($RequestId+'.request.xml');$claimed=Join-Path $session ($RequestId+'.claimed.xml')
$response=Join-Path $session ($RequestId+'.response.xml');$journal=Join-Path $session ($RequestId+'.import.xml')
$control=[ordered]@{session=$SessionToken;requestId=$RequestId;state='no-evidence-found';retryAllowed=$false;remoteVerified=$false;responsePresent=$false;published=(Test-Path -LiteralPath $request);claimed=(Test-Path -LiteralPath $claimed)}
$data=[ordered]@{responseOk=$null;outcome=$null;journalState=$null;sdkUploadAttempted=$null;error=$null}
if($control.published -or $control.claimed){$control.state='pending-or-unknown'}
if(Test-Path -LiteralPath $response){
 $r=(ReadXml $response).DocumentElement
 if($r.get_Name() -cne 'result' -or $r.GetAttribute('session') -cne $SessionToken -or $r.GetAttribute('requestId') -cne $RequestId -or
  $r.GetAttribute('projectKey') -cne $m.GetAttribute('projectKey') -or !(SamePath $r.GetAttribute('projectPath') $settings.projectPath) -or $r.GetAttribute('ok') -cnotin @('true','false')){throw 'Antwortbindung stimmt nicht.'}
 $control.responsePresent=$true;$control.state='response-received';$data.responseOk=$r.GetAttribute('ok');$data.outcome=$r.GetAttribute('outcome')
 if($r.SelectSingleNode('error')){$data.error=$r.SelectSingleNode('error').InnerText}
}
if(Test-Path -LiteralPath $journal){
 $j=(ReadXml $journal).DocumentElement
 if($j.get_Name() -cne 'import' -or $j.GetAttribute('requestId') -cne $RequestId -or $j.GetAttribute('projectKey') -cne $m.GetAttribute('projectKey') -or !(SamePath $j.GetAttribute('projectPath') $settings.projectPath)){throw 'Importjournalbindung stimmt nicht.'}
 $data.journalState=$j.GetAttribute('state');$data.sdkUploadAttempted=$j.GetAttribute('sdkUploadAttempted')
 if(!$control.responsePresent -and !$control.published -and !$control.claimed){$control.state='journal-only-unknown'}
}
[pscustomobject]@{control=[pscustomobject]$control;data=[pscustomobject]$data}
