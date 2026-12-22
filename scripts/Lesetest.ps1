[CmdletBinding()]
param([ValidateRange(1,200)][int]$PageSize=200,[ValidateRange(1,50000)][int]$MaxReferences=10000)
$ErrorActionPreference='Stop'
$runtime=[IO.Path]::GetFullPath($PSScriptRoot)
$settings=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $runtime 'local-settings.json'),[Text.UTF8Encoding]::new($false,$true)))
if($settings.runtimeDirectory -ine $runtime -or $settings.bridgeRoot -ine (Join-Path $runtime 'bridge-data') -or
 $settings.projectType -cne 'DesktopCloud' -or $settings.mode -cne 'CloudReadOnly' -or $settings.cloudWritesEnabled -ne $false){throw 'Nur die feste CloudReadOnly-Laufzeit ist fuer diesen Lesetest zugelassen.'}
$b=Join-Path $runtime 'Bruecke.ps1';$reportPath=Join-Path $runtime 'Lesetest.json'
if(Test-Path -LiteralPath $reportPath){throw 'Lesetest.json existiert bereits; vorhandenen Lauf auswerten, nicht automatisch wiederholen.'}
$evidence=[ordered]@{schema=1;state='prepared';utc=[DateTime]::UtcNow.ToString('o');projectName=$settings.projectName;projectPath=$settings.projectPath;session=$null;remoteVerified=$false;userIdentityConfirmed=$false;operations=@();referenceCount=0;probeIds=@();snapshotFiles=@();snapshotSha256=@();listTotalSeconds=0.0;maxListSeconds=0.0;writeProbeRejectedBeforePublication=$false;error=$null}
$seenRequests=New-Object 'Collections.Generic.HashSet[string]'
function Persist {
 $tmp=$reportPath+'.'+[guid]::NewGuid().ToString('N')+'.tmp'
 [IO.File]::WriteAllText($tmp,(ConvertTo-Json -InputObject $evidence -Depth 7),[Text.UTF8Encoding]::new($false,$true))
 if(Test-Path -LiteralPath $reportPath){[IO.File]::Replace($tmp,$reportPath,[NullString]::Value)}else{[IO.File]::Move($tmp,$reportPath)}
}
$reserve=[IO.File]::Open($reportPath,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None);$reserve.Dispose();Persist
function ReadCall([string]$operation,[hashtable]$parameters=@{}) {
 $watch=[Diagnostics.Stopwatch]::StartNew()
 try{$r=[xml](& $b $operation @parameters -TimeoutSeconds 20)}finally{$watch.Stop();$evidence.operations+=@{operation=$operation;seconds=$watch.Elapsed.TotalSeconds}}
 if($r.DocumentElement.get_Name() -cne 'result' -or $r.result.GetAttribute('ok') -cne 'true' -or
  $r.result.GetAttribute('projectPath') -cne $settings.projectPath -or $r.result.GetAttribute('session') -cnotmatch '^[a-f0-9]{32}$' -or
  $r.result.GetAttribute('requestId') -cnotmatch '^[a-f0-9]{32}$' -or !$seenRequests.Add($r.result.GetAttribute('requestId'))){throw 'Ungueltige oder wiederverwendete Antwortbindung.'}
 if($evidence.session -and $r.result.GetAttribute('session') -cne $evidence.session){throw 'Sitzung waehrend des Lesetests gewechselt.'}
 $evidence.session=$r.result.GetAttribute('session')
 if($r.result.GetAttribute('readScope') -cne 'cloud-sdk-cache' -or $r.result.GetAttribute('remoteVerified') -cne 'false'){throw 'SDK-Lesescope nicht bestaetigt.'}
 return ,$r
}
function RequireClean($r) {
 $c=$r.result.SelectSingleNode('cloudReadiness')
 if($r.result.GetAttribute('name') -cne $settings.projectName -or $r.result.GetAttribute('type') -cne 'DesktopCloud' -or
  $r.result.GetAttribute('writes') -ine 'False' -or $r.result.GetAttribute('dirty') -ine 'False' -or !$c -or
  $c.GetAttribute('available') -ine 'True' -or $c.GetAttribute('initialized') -ine 'True' -or $c.GetAttribute('readPermission') -ine 'True' -or
  $c.GetAttribute('dirty') -ine 'False' -or $c.GetAttribute('unsavedChangesCount') -cne '0' -or $c.GetAttribute('configuredWrites') -ine 'False'){throw 'Projekt nicht bereit, nicht sauber oder nicht ausschliesslich lesend.'}
}
function SnapshotDigest([string]$file,$ids) {
 $path=[IO.Path]::GetFullPath($file);$prefix=(Join-Path $settings.bridgeRoot $evidence.session).TrimEnd('\')+'\'
 if(!$path.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)){throw 'Snapshot ausserhalb der gebundenen Sitzung.'}
 $cfg=New-Object Xml.XmlReaderSettings;$cfg.DtdProcessing=[Xml.DtdProcessing]::Prohibit;$cfg.XmlResolver=$null;$cfg.MaxCharactersInDocument=67108864
 $reader=[Xml.XmlReader]::Create($path,$cfg)
 try{$d=New-Object Xml.XmlDocument;$d.PreserveWhitespace=$true;$d.XmlResolver=$null;$d.Load($reader)}finally{$reader.Dispose()}
 if($d.DocumentElement.get_Name() -cne 'CitaviExchangeData'){throw 'Unerwarteter Snapshottyp.'}
 $snapshotIds=New-Object 'Collections.Generic.HashSet[string]'
 foreach($reference in $d.SelectNodes('/CitaviExchangeData/References/Reference')){if(!$snapshotIds.Add($reference.GetAttribute('id'))){throw 'Doppelte Snapshot-ID.'}}
 if(!$snapshotIds.SetEquals($ids)){throw 'Snapshot und vollstaendige Liste enthalten unterschiedliche Titel-IDs.'}
 Add-Type -AssemblyName System.Security
 $transform=New-Object Security.Cryptography.Xml.XmlDsigC14NTransform
 $transform.LoadInput($d);$stream=$transform.GetOutput([IO.Stream]);$sha=[Security.Cryptography.SHA256]::Create()
 try{return [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose();$stream.Dispose()}
}
try {
 $s=ReadCall status;RequireClean $s
 $total=0;if(![int]::TryParse($s.result.GetAttribute('total'),[ref]$total) -or $total -lt 0 -or $total -gt $MaxReferences){throw 'Titelzahl ungueltig oder ausserhalb des Prueflimits.'}
 $evidence.referenceCount=$total;$ids=New-Object 'Collections.Generic.HashSet[string]';$ordered=New-Object 'Collections.Generic.List[string]'
 $offset=0;$listing=[Diagnostics.Stopwatch]::StartNew()
 do {
  $page=ReadCall list @{Offset=$offset;Limit=$PageSize};$rows=@($page.result.SelectNodes('reference'))
  if($page.result.GetAttribute('total') -cne [string]$total -or $rows.Count -gt $PageSize -or ($total -gt $offset -and !$rows.Count)){throw 'Titelzahl oder Paginierung waehrend des Lesens geaendert.'}
  foreach($row in $rows){$id=$row.GetAttribute('id');$parsed=[guid]::Empty;if(![guid]::TryParse($id,[ref]$parsed) -or !$ids.Add($id)){throw 'Ungueltige oder doppelte Titel-ID.'};$ordered.Add($id)}
  $offset+=$rows.Count;if($offset -gt $total){throw 'Liste enthaelt mehr Titel als angekuendigt.'}
 }while($offset -lt $total)
 $listing.Stop();$evidence.listTotalSeconds=$listing.Elapsed.TotalSeconds
 foreach($op in $evidence.operations){if($op.operation -ceq 'list' -and $op.seconds -gt $evidence.maxListSeconds){$evidence.maxListSeconds=$op.seconds}}
 if($total -gt 0){
  $samples=New-Object 'Collections.Generic.HashSet[int]';[void]$samples.Add(0);[void]$samples.Add([int][Math]::Floor(($total-1)/2));[void]$samples.Add($total-1)
  foreach($index in $samples){$null=ReadCall get-field @{Id=$ordered[$index];Field='Title'};$evidence.probeIds+=$ordered[$index]}
 }
 for($i=0;$i -lt 2;$i++){$snapshot=ReadCall snapshot;$file=$snapshot.result.GetAttribute('file');$evidence.snapshotFiles+=$file;$evidence.snapshotSha256+=(SnapshotDigest $file $ids)}
 if($evidence.snapshotFiles[0] -ieq $evidence.snapshotFiles[1] -or $evidence.snapshotSha256[0] -cne $evidence.snapshotSha256[1]){throw 'Snapshots nicht getrennt oder inhaltlich verschieden.'}
 $s=ReadCall status;RequireClean $s;if($s.result.GetAttribute('total') -cne [string]$total){throw 'Titelzahl am Ende geaendert.'}
 $session=Join-Path $settings.bridgeRoot $evidence.session
 $before=@([IO.Directory]::GetFiles($session,'*.request.xml'))+@([IO.Directory]::GetFiles($session,'*.claimed.xml'))
 $denied=$false;try{$null=& $b save -TimeoutSeconds 20}catch{$denied=$_.Exception.Message -ceq 'Cloud-Prototyp ist ReadOnly; kein Schreibauftrag versandt.'}
 $after=@([IO.Directory]::GetFiles($session,'*.request.xml'))+@([IO.Directory]::GetFiles($session,'*.claimed.xml'))
 if(!$denied -or $before.Count -ne $after.Count){throw 'Schreibversuch nicht nachweislich vor Veroeffentlichung abgewiesen.'}
 $evidence.writeProbeRejectedBeforePublication=$true;$evidence.state='read-test-passed';Persist
 [pscustomobject]@{state=$evidence.state;references=$total;probeCount=$evidence.probeIds.Count;snapshotsEqual=$true;remoteVerified=$false;userIdentityConfirmed=$false;report=$reportPath}
}catch{$evidence.state='stopped';$evidence.error=$_.Exception.Message;Persist;throw}
