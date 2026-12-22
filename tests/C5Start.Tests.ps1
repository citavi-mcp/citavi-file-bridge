[CmdletBinding()]
param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $TestDirectory){throw 'Neues Testverzeichnis erforderlich.'};[void][IO.Directory]::CreateDirectory($TestDirectory)
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'));$start=Join-Path $repo 'scripts\Start-C5Matrix.ps1';$script:n=0;$script:index=0
function Check([bool]$v,[string]$s){if(!$v){throw ('FAIL '+$s)};$script:n++;'PASS C5 start '+$s}
function Fixture {
 $script:index++;$root=Join-Path $TestDirectory ('r'+$script:index);[void][IO.Directory]::CreateDirectory($root);foreach($name in @('PLAN.md','FORTSCHRITT.md')){[IO.File]::WriteAllText((Join-Path $root $name),'Synthetic test root')}
 $pdf=Join-Path $root 'source.pdf';[IO.File]::WriteAllText($pdf,"%PDF-1.4`nheader-only synthetic fixture; no PDF validation claim")
 $out=& $start -RootDirectory $root -Action Prepare -PdfFile $pdf
 [IO.File]::WriteAllText((Join-Path $root 'Nachweise\Original-Identitaet.xml'),("<cloudIdentityInspection cloudId='{0}' type='DesktopCloud' readOnlyInspection='true' projectMutationAttempted='false'/>" -f ('x'*31)))
 return @{root=$root;out=$out;cloud=('h'+('1'*30));key='synthetic-key';runtime=(Join-Path $root 'Bruecke\C5')}
}
function Identity($f,[scriptblock]$edit={param($d)}){
 $d=New-Object Xml.XmlDocument;$d.LoadXml('<c5Identity/>');$r=$d.DocumentElement
 foreach($pair in @(@('name','CitaviBridgeTest-C5-Matrix'),@('type','DesktopCloud'),@('cloudId',$f.cloud),@('projectPath',('cloud:'+$f.cloud)),@('projectKey',$f.key),@('permission','Write'),@('references','2'),@('observedUtc',[DateTime]::UtcNow.ToString('o')),@('initialized','true'),@('fixtureReady','true'),@('dirty','false'),@('unsavedChangesCount','0'),@('saveFaulted','false'),@('readOnlyInspection','true'),@('projectMutationAttempted','false'),@('readScope','cloud-sdk-cache'),@('remoteVerified','false'))){$r.SetAttribute($pair[0],$pair[1])}
 & $edit $d;[IO.File]::WriteAllText($f.out.data.identityEvidence,$d.OuterXml,[Text.UTF8Encoding]::new($false))
}
function Archive($f,[int]$hours=0,[string]$name='CitaviBridgeTest-C5-Matrix'){
 Add-Type -AssemblyName System.IO.Compression;$path=Join-Path $f.root 'archive.ctv6archive';$s=[IO.File]::Open($path,[IO.FileMode]::CreateNew);$zip=[IO.Compression.ZipArchive]::new($s,[IO.Compression.ZipArchiveMode]::Create,$false)
 try{foreach($entry in @('Project/Synthetic.ctv6','ArchiveInfo.json')){$e=$zip.CreateEntry($entry,[IO.Compression.CompressionLevel]::NoCompression);$stream=$e.Open();try{$text=if($entry -eq 'ArchiveInfo.json'){ConvertTo-Json -Compress @{OriginalProjectName=$name;ArchiveDateTime=[DateTimeOffset]::UtcNow.AddHours($hours).ToString('o')}}else{"SQLite format 3`0"+('x'*64)};$b=[Text.Encoding]::UTF8.GetBytes($text);$stream.Write($b,0,$b.Length)}finally{$stream.Dispose()}}}finally{$zip.Dispose()};return $path
}
function Reject([scriptblock]$code,[string]$label){$bad=$false;try{& $code|Out-Null}catch{$bad=$true};Check $bad $label}
$f=Fixture
Check ($f.out.control.state -ceq 'offline-start-prepared' -and !$f.out.control.runtimeConfigured -and !(Test-Path -LiteralPath $f.runtime) -and !(Test-Path -LiteralPath $f.out.data.identityEvidence)) 'Prepare only creates dormant starter identity macro and PDF without runtime or identity facts'
Check ((Get-FileHash -LiteralPath (Join-Path $f.root 'source.pdf')).Hash -ceq (Get-FileHash -LiteralPath $f.out.data.pdf).Hash) 'PDF copied exactly and source retained'
$before=@(Get-ChildItem -LiteralPath (Join-Path $f.root 'Bruecke') -File -Recurse|ForEach-Object {(Get-FileHash -LiteralPath $_.FullName).Hash});$out=& $f.out.data.starter;$after=@(Get-ChildItem -LiteralPath (Join-Path $f.root 'Bruecke') -File -Recurse|ForEach-Object {(Get-FileHash -LiteralPath $_.FullName).Hash})
Check ($out.control.state -ceq 'needs-user-identity-inspection' -and @(Compare-Object $before $after).Count -eq 0) 'single generated starter Inspect has no write or live action'
Reject {& $start -RootDirectory $f.root -Action Prepare -PdfFile (Join-Path $f.root 'source.pdf')} 'existing start package not overwritten'
Reject {& $start -RootDirectory $f.root -Action Configure -ArchivePath 'missing'} 'configuration confirmation required'
Reject {& $start -RootDirectory $f.root -Action Configure -ArchivePath 'missing' -ConfirmSyntheticC5Binding -ConfirmedTestCloudId $f.cloud} 'missing real identity receipt blocks configuration'
Identity $f;$archive=Archive $f;$configured=& $f.out.data.starter -Action Configure -ArchivePath $archive -ConfirmSyntheticC5Binding -ConfirmedTestCloudId $f.cloud
Check ($configured.control.state -ceq 'offline-configured-not-started' -and !$configured.control.projectMutationAttempted -and !$configured.control.remoteVerified -and !$configured.control.archiveIdentityMappingVerified) 'explicit cached binding creates only offline test runtime and truthful archive integrity evidence'
$config=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $f.runtime 'local-settings.json')))
Check ($config.mode -ceq 'CloudTestWrites' -and $config.cloudTestProjectConfirmed -eq $true -and $config.projectPath -ceq ('cloud:'+$f.cloud)) 'generated runtime is exact confirmed cloud test never Original mode'
Check (!(Test-Path -LiteralPath (Join-Path $config.bridgeRoot 'testproject-session.xml'))) 'configuration never starts a Citavi macro or session'
$out=& $f.out.data.starter;Check ($out.control.state -ceq 'needs-user-macro-start-and-read-collection') 'Inspect explains next macro action without querying SDK'
Reject {& $f.out.data.starter -Action Configure -ArchivePath $archive -ConfirmSyntheticC5Binding -ConfirmedTestCloudId $f.cloud} 'existing runtime never overwritten'
Reject {& $f.out.data.starter -Action Collect} 'live read collection requires explicit start'
# Exercise Collect solely with a fake endpoint. Re-seal the synthetic fixture metadata,
# not production code; this is not a live cache/server verification.
$session='b'*32;$folder=Join-Path $config.bridgeRoot $session;[void][IO.Directory]::CreateDirectory($folder)
$proc=[Diagnostics.Process]::GetCurrentProcess();$procStart=$proc.StartTime.ToUniversalTime().ToString('o')
$pointer=New-Object Xml.XmlDocument;$pointer.LoadXml('<bridge state="open" implementationVersion="10.1-rc15" planProtocol="1" cloudMode="CloudTestWrites"/>')
foreach($pair in @(@('projectName',$config.projectName),@('projectPath',$config.projectPath),@('projectKey',$f.key),@('session',$session),@('processId',[string]$PID),@('startedUtc',$procStart))){$pointer.DocumentElement.SetAttribute($pair[0],$pair[1])}
$pointer.Save((Join-Path $config.bridgeRoot 'testproject-session.xml'));$pointer.Save((Join-Path $folder 'manifest.xml'))
$stub=@'
param([string]$SessionToken,[string]$ProjectKey,[string]$Operation,[int]$TimeoutSeconds)
$c=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'local-settings.json')));[IO.File]::AppendAllText((Join-Path $PSScriptRoot 'read-calls.log'),$Operation+"`n")
$id=[guid]::NewGuid().ToString('N');$folder=Join-Path $c.bridgeRoot $SessionToken;$d=New-Object Xml.XmlDocument;$d.LoadXml('<result ok="true" readScope="cloud-sdk-cache" remoteVerified="false"/>')
foreach($pair in @(@('requestId',$id),@('session',$SessionToken),@('projectKey',$ProjectKey),@('projectPath',$c.projectPath))){$d.DocumentElement.SetAttribute($pair[0],$pair[1])}
if($Operation -ceq 'status'){$ready=$d.CreateElement('cloudReadiness');$mode=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'fake-checkbox.txt'));if($mode -cne 'missing'){$ready.SetAttribute('writeCheckbox',$mode);[void]$d.DocumentElement.AppendChild($ready)};foreach($pair in @(@('name',$c.projectName),@('type','DesktopCloud'),@('total','2'),@('dirty','False'),@('writes','False'),@('permanentSaveBlocked','false'))){$d.DocumentElement.SetAttribute($pair[0],$pair[1])}}
elseif($Operation -ceq 'snapshot'){
 $x=New-Object Xml.XmlDocument;$x.LoadXml('<CitaviExchangeData><References/><Persons/><ReferenceAuthors/></CitaviExchangeData>')
 for($i=1;$i -le 2;$i++){$r=$x.CreateElement('Reference');$r.SetAttribute('id',('10000000-0000-0000-0000-{0:D12}' -f $i));foreach($pair in @(@('Title',('Citavi Matrix {0:D3}' -f $i)),@('ReferenceType','Book'))){$n=$x.CreateElement($pair[0]);$n.InnerText=$pair[1];[void]$r.AppendChild($n)};[void]$x.SelectSingleNode('/CitaviExchangeData/References').AppendChild($r);$p=$x.CreateElement('Person');$p.SetAttribute('id',('20000000-0000-0000-0000-{0:D12}' -f $i));foreach($pair in @(@('FirstName','Test'),@('LastName',('Matrixperson{0:D2}' -f $i)))){$n=$x.CreateElement($pair[0]);$n.InnerText=$pair[1];[void]$p.AppendChild($n)};[void]$x.SelectSingleNode('/CitaviExchangeData/Persons').AppendChild($p);$l=$x.CreateElement('OnetoN');$l.InnerText=$r.GetAttribute('id')+';'+$p.GetAttribute('id');[void]$x.SelectSingleNode('/CitaviExchangeData/ReferenceAuthors').AppendChild($l)}
 $file=Join-Path $folder ($id+'.snapshot.xml');$x.Save($file);$d.DocumentElement.SetAttribute('file',$file)
}else{throw 'Only readonly fake operations allowed'}
[IO.File]::WriteAllText((Join-Path $folder ($id+'.response.xml')),$d.OuterXml);$d.OuterXml
'@
$client=Join-Path $f.runtime 'Invoke-CitaviBridge.ps1';[IO.File]::WriteAllText($client,$stub,[Text.UTF8Encoding]::new($true));$setupPath=Join-Path $f.runtime 'C5-Einrichtung.json';$setup=ConvertFrom-Json ([IO.File]::ReadAllText($setupPath));foreach($file in $setup.data.files){if($file.file -ieq $client){$file.sha256=(Get-FileHash -LiteralPath $client).Hash.ToLowerInvariant()}};[IO.File]::WriteAllText($setupPath,($setup|ConvertTo-Json -Depth 8))
$fakeMode=Join-Path $f.runtime 'fake-checkbox.txt'
foreach($badCheckbox in @('true','missing')){
 [IO.File]::WriteAllText($fakeMode,$badCheckbox)
 $callsPath=Join-Path $f.runtime 'read-calls.log'
 $before=if(Test-Path -LiteralPath $callsPath){[IO.File]::ReadAllLines($callsPath).Count}else{0}
 Reject {& $f.out.data.starter -Action Collect -ConfirmSyntheticC5Run} ('Collect refuses checkbox '+$badCheckbox)
 $after=[IO.File]::ReadAllLines($callsPath)
 Check ($after.Count -eq $before+1 -and $after[-1] -ceq 'status') ('no snapshot after checkbox '+$badCheckbox)
 Check ((& $f.out.data.starter).control.state -ceq 'stopped-incomplete-read-collection') 'Inspect exposes incomplete Collect'
 [IO.File]::Move((Join-Path $f.runtime 'C5-Sammlung.json'),(Join-Path $f.runtime ('fixture-'+$badCheckbox+'.json')))
}
[IO.File]::Move((Join-Path $f.runtime 'read-calls.log'),(Join-Path $f.runtime 'rejected-read-calls.log'))
[IO.File]::WriteAllText($fakeMode,'false')
$out=& $f.out.data.starter -Action Collect -ConfirmSyntheticC5Run
Check ($out.control.state -ceq 'offline-inputs-prepared-not-sdk-plan' -and !$out.control.projectMutationAttempted -and ([IO.File]::ReadAllLines((Join-Path $f.runtime 'read-calls.log')) -join ',') -ceq 'status,snapshot') 'one confirmed Collect sends only two pinned fake reads and prepares inputs'
$receipt=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $f.runtime 'C5-Sammlung.json')));Check ($receipt.control.state -ceq 'inputs-prepared-not-applied' -and !$receipt.control.remoteVerified -and $receipt.data.operations.Count -eq 2 -and $receipt.control.PSObject.Properties.Name -cnotcontains 'error') 'collection control stays separate from responses and foreign error data'
$count=[IO.File]::ReadAllLines((Join-Path $f.runtime 'read-calls.log')).Count;Reject {& $f.out.data.starter -Action Collect -ConfirmSyntheticC5Run} 'second collection cannot resend';Check ([IO.File]::ReadAllLines((Join-Path $f.runtime 'read-calls.log')).Count -eq $count) 'repeat collection sends no further reads'
$out=& $f.out.data.starter;Check ($out.control.state -ceq 'awaiting-plan' -and !$out.control.gatePassed) 'same starter delegates file-only workflow Inspect after collection'
foreach($mode in @('wrong-name','future','old','dirty','remote-claim')){
 $f=Fixture;Identity $f {param($d)switch($mode){'wrong-name'{$d.c5Identity.SetAttribute('name','Original')};'future'{$d.c5Identity.SetAttribute('observedUtc',[DateTime]::UtcNow.AddHours(1).ToString('o'))};'old'{$d.c5Identity.SetAttribute('observedUtc',[DateTime]::UtcNow.AddHours(-25).ToString('o'))};'dirty'{$d.c5Identity.SetAttribute('dirty','true')};'remote-claim'{$d.c5Identity.SetAttribute('remoteVerified','true')}}};$a=Archive $f;Reject {& $start -RootDirectory $f.root -Action Configure -ArchivePath $a -ConfirmSyntheticC5Binding -ConfirmedTestCloudId $f.cloud} ($mode+' identity blocked');Check (!(Test-Path -LiteralPath $f.runtime)) ($mode+' creates no runtime')
}
foreach($mode in @('wrong-archive-name','old-archive','future-archive')){$f=Fixture;Identity $f;$hours=if($mode -eq 'old-archive'){-25}elseif($mode -eq 'future-archive'){1}else{0};$name=if($mode -eq 'wrong-archive-name'){'Original'}else{'CitaviBridgeTest-C5-Matrix'};$a=Archive $f $hours $name;Reject {& $start -RootDirectory $f.root -Action Configure -ArchivePath $a -ConfirmSyntheticC5Binding -ConfirmedTestCloudId $f.cloud} $mode;Check (!(Test-Path -LiteralPath $f.runtime)) ($mode+' creates no runtime')}
$f=Fixture;Identity $f;$a=Archive $f;Reject {& $start -RootDirectory $f.root -Action Configure -ArchivePath $a -ConfirmSyntheticC5Binding -ConfirmedTestCloudId ('z'*31)} 'independent test ID must match'
$f=Fixture;Identity $f;$o=New-Object Xml.XmlDocument;$o.LoadXml('<cloudIdentityInspection/>');foreach($row in @(@('cloudId',$f.cloud),@('type','DesktopCloud'),@('readOnlyInspection','true'),@('projectMutationAttempted','false'))){$o.DocumentElement.SetAttribute($row[0],$row[1])};$o.Save((Join-Path (Join-Path $f.root 'Nachweise') 'Original-Identitaet.xml'));$a=Archive $f;Reject {& $start -RootDirectory $f.root -Action Configure -ArchivePath $a -ConfirmSyntheticC5Binding -ConfirmedTestCloudId $f.cloud} 'known Original cloud ID blocked despite test label'
foreach($anchor in @('missing','wrong-root','empty-id')){
 $f=Fixture;Identity $f;$a=Archive $f;$original=Join-Path $f.root 'Nachweise\Original-Identitaet.xml'
 if($anchor -ceq 'missing'){[IO.File]::Move($original,$original+'.held')}else{[IO.File]::WriteAllText($original,$(if($anchor -ceq 'wrong-root'){'<wrong/>'}else{'<cloudIdentityInspection/>'}))}
 Reject {& $start -RootDirectory $f.root -Action Configure -ArchivePath $a -ConfirmSyntheticC5Binding -ConfirmedTestCloudId $f.cloud} ('invalid exclusion anchor '+$anchor)
 Check (!(Test-Path -LiteralPath $f.runtime)) ('no configuration with '+$anchor)
}
$f=Fixture;[void][IO.Directory]::CreateDirectory($f.runtime)
Check ((& $start -RootDirectory $f.root -Action Inspect).control.state -ceq 'stopped-partial-configuration') 'Inspect exposes interrupted configuration'
$f=Fixture;[IO.File]::AppendAllText($f.out.data.identityMacro,' ');Reject {& $start -RootDirectory $f.root -Action Inspect} 'changed prepared macro blocked'
$f=Fixture;$code=[IO.File]::ReadAllText($f.out.data.identityMacro)
Check ($code -notmatch '\bSaveAsync\b|CloudProjectManager|\.References\.Add\(|\.Persons\.Add\(|File\.Delete\(|File\.Replace\(') 'identity macro has no SDK write server API or evidence replacement'
# B-P1-6: SourceRows excludes G4 and Python scripts, Inspect reports sourceDrift non-fatally while mutating actions reject drift
$bundleJson=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $f.root 'Bruecke\Diagnose\C5-Start.json')))
$nonC5=@($bundleJson.data.sources|Where-Object {$_.file -like '*G4*' -or $_.file -like '*.py'})
Check ($nonC5.Count -eq 0 -and $bundleJson.data.sources.Count -gt 0) 'B-P1-6 SourceRows contains only C5-relevant files (no G4 or Python)'
$starterCode=[IO.File]::ReadAllText($f.out.data.starter)
Check ($starterCode -like '*ResumeSession*') 'B-P1-2 generated C5-Start.ps1 wrapper supports ResumeSession'
$bundleJson.data.sources[0].sha256='0'*64
[IO.File]::WriteAllText((Join-Path $f.root 'Bruecke\Diagnose\C5-Start.json'),($bundleJson|ConvertTo-Json -Depth 8),[Text.UTF8Encoding]::new($false))
$driftView=& $f.out.data.starter -Action Inspect
Check ($driftView.data.sourceDrift -eq $true -and $driftView.data.sourceDriftFiles.Count -eq 1 -and $driftView.data.sourceDriftFiles[0] -ceq $bundleJson.data.sources[0].file) 'B-P1-6 Inspect reports sourceDrift without aborting'
Reject {& $f.out.data.starter -Action Configure -ArchivePath 'missing' -ConfirmSyntheticC5Binding -ConfirmedTestCloudId $f.cloud} 'B-P1-6 Configure rejects source drift'
# B-P2-8: Collect rejects closed manifest or dead PID BEFORE creating C5-Sammlung.json
$f=Fixture;Identity $f;$a=Archive $f;$null=& $f.out.data.starter -Action Configure -ArchivePath $a -ConfirmSyntheticC5Binding -ConfirmedTestCloudId $f.cloud
$cfg=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $f.runtime 'local-settings.json')))
$sess='b'*32;$sDir=Join-Path $cfg.bridgeRoot $sess;[void][IO.Directory]::CreateDirectory($sDir)
$proc=[Diagnostics.Process]::GetCurrentProcess();$procStart=$proc.StartTime.ToUniversalTime().ToString('o')
$ptr=New-Object Xml.XmlDocument;$ptr.LoadXml('<bridge state="open" implementationVersion="10.1-rc15" planProtocol="1" cloudMode="CloudTestWrites"/>')
foreach($pair in @(@('projectName',$cfg.projectName),@('projectPath',$cfg.projectPath),@('projectKey',$f.key),@('session',$sess),@('processId',[string]$PID),@('startedUtc',$procStart))){$ptr.DocumentElement.SetAttribute($pair[0],$pair[1])}
$ptr.Save((Join-Path $cfg.bridgeRoot 'testproject-session.xml'))
$ptr.DocumentElement.SetAttribute('state','closed');$ptr.Save((Join-Path $sDir 'manifest.xml'))
Reject {& $f.out.data.starter -Action Collect -ConfirmSyntheticC5Run} 'B-P2-8 Collect rejects closed manifest.xml'
Check (!(Test-Path -LiteralPath (Join-Path $f.runtime 'C5-Sammlung.json'))) 'B-P2-8 closed manifest creates no C5-Sammlung.json receipt'
$ptr.DocumentElement.SetAttribute('state','open');$ptr.DocumentElement.SetAttribute('processId','999999');$ptr.Save((Join-Path $cfg.bridgeRoot 'testproject-session.xml'));$ptr.Save((Join-Path $sDir 'manifest.xml'))
Reject {& $f.out.data.starter -Action Collect -ConfirmSyntheticC5Run} 'B-P2-8 Collect rejects dead processId'
Check (!(Test-Path -LiteralPath (Join-Path $f.runtime 'C5-Sammlung.json'))) 'B-P2-8 dead PID creates no C5-Sammlung.json receipt'
$f=Fixture
$args=@('-NoProfile','-File',(Join-Path $repo 'scripts\Invoke-CoreTest.ps1'),'-Main','C5IdentityTests','-Macro',$f.out.data.identityMacro,'-OutputDirectory',(Join-Path $TestDirectory 'identity-core'))
& powershell.exe @args;if($LASTEXITCODE -ne 0){throw 'Identity fact/publication SDK compilation tests failed.'}
Check (!(Test-Path -LiteralPath $f.out.data.identityEvidence)) 'macro Main never executed during compile/pure-facts test'
'RESULT '+$script:n+' C5 start checks; offline configuration and fake readonly endpoint only'
