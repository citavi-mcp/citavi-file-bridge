param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $TestDirectory){throw 'New directory required.'};[void][IO.Directory]::CreateDirectory($TestDirectory)
$script:n=0
function Check([bool]$ok,[string]$label){if(!$ok){throw $label};$script:n++;'PASS server preparation '+$label}
$fake=@'
param([string]$Operation,[int]$TimeoutSeconds)
$ErrorActionPreference='Stop'
$settings=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'local-settings.json')))
$mode=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'mode.txt'))
[IO.File]::AppendAllText((Join-Path $PSScriptRoot 'calls.txt'),$Operation+"`n")
[xml]$d='<result ok="true" remoteVerified="false" readScope="cloud-sdk-cache"/>';$r=$d.DocumentElement
$session='a'*32;$request=[guid]::NewGuid().ToString('N');$key='synthetic-key'
if($Operation -eq 'snapshot' -and $mode -eq 'session-change'){$session='b'*32};if($Operation -eq 'snapshot' -and $mode -eq 'key-change'){$key='other-key'};if($mode -eq 'reused-request'){$request='c'*32}
foreach($p in @(@('projectPath',$settings.projectPath),@('session',$session),@('requestId',$request),@('projectKey',$key))){$r.SetAttribute($p[0],$p[1])}
if($mode -eq 'wrong-project'){$r.SetAttribute('projectPath',('cloud:j'+('2'*30)))};if($mode -eq 'remote-claim'){$r.SetAttribute('remoteVerified','true')}
switch($Operation){
 status {$r.SetAttribute('name','CitaviBridgeTest-Matrix');$r.SetAttribute('type','DesktopCloud');$r.SetAttribute('total','50');$r.SetAttribute('dirty','False');$r.SetAttribute('writes','False');$c=$d.CreateElement('cloudReadiness');foreach($p in @(@('available','True'),@('initialized','True'),@('readPermission','True'),@('configuredWrites','True'),@('dirty','False'),@('unsavedChangesCount','0'))){$c.SetAttribute($p[0],$p[1])};[void]$r.AppendChild($c)
  switch($mode){'wrong-name' {$r.SetAttribute('name','Another Test')};'dirty' {$r.SetAttribute('dirty','True')};'unsaved' {$c.SetAttribute('unsavedChangesCount','1')};'uninitialized' {$c.SetAttribute('initialized','False')};'not-configured' {$c.SetAttribute('configuredWrites','False')};'count-mismatch' {$r.SetAttribute('total','49')};'fifty-five' {$r.SetAttribute('total','55')}}
 }
 snapshot {
  if($mode -eq 'snapshot-unknown'){throw 'Synthetic unknown read result'}
  [xml]$s='<CitaviExchangeData><References/><Categories/><ReferenceCategories/></CitaviExchangeData>'
  $max=if($mode -eq 'fifty-five'){55}else{50};for($i=1;$i -le $max;$i++){$id='10000000-0000-0000-0000-{0:D12}' -f $i;$ref=$s.CreateElement('Reference');if($mode -eq 'missing-seed-title' -and $i -eq 50){$id=[guid]::NewGuid().ToString()};$ref.SetAttribute('id',$id);$t=$s.CreateElement('Title');$t.InnerText='Citavi Matrix {0:D3}' -f $i;if($mode -eq 'wrong-title' -and $i -eq 1){$t.InnerText='Wrong title'};[void]$ref.AppendChild($t);[void]$s.SelectSingleNode('/CitaviExchangeData/References').AppendChild($ref)
   $link=$s.CreateElement('OnetoN');$cat=(($i-1)%3)+1;if($mode -eq 'category-same-id'){$cat=1};$link.InnerText=$id+';'+('20000000-0000-0000-0000-{0:D12}' -f $cat);[void]$s.SelectSingleNode('/CitaviExchangeData/ReferenceCategories').AppendChild($link)
  }
  for($i=1;$i -le 3;$i++){if($mode -eq 'category-missing' -and $i -eq 2){continue};$c=$s.CreateElement('Category');$c.SetAttribute('id',('20000000-0000-0000-0000-{0:D12}' -f $i));$name=$s.CreateElement('Name');$name.InnerText='Chapter '+$i;[void]$c.AppendChild($name);[void]$s.SelectSingleNode('/CitaviExchangeData/Categories').AppendChild($c);if($mode -eq 'duplicate-category' -and $i -eq 1){[void]$s.SelectSingleNode('/CitaviExchangeData/Categories').AppendChild($c.CloneNode($true))}}
  $folder=Join-Path $settings.bridgeRoot ('a'*32);$path=Join-Path $folder 'snapshot.xml';if($mode -eq 'snapshot-outside'){$path=Join-Path $PSScriptRoot 'outside.xml'};$s.Save($path);$r.SetAttribute('file',$path)
 }
 default {throw ('Unexpected write or other operation: '+$Operation)}
}
$d.OuterXml
'@
function Fixture([string]$name,[string]$mode='normal'){
 $root=Join-Path $TestDirectory $name;$bridge=Join-Path $root 'bridge-data';$imports=Join-Path $root 'Fixture\imports';[void][IO.Directory]::CreateDirectory((Join-Path $bridge ('a'*32)));[void][IO.Directory]::CreateDirectory($imports)
 $settings=@{runtimeDirectory=$root;bridgeRoot=$bridge;importSourceDirectory=$imports;projectName='CitaviBridgeTest-Matrix';projectType='DesktopCloud';mode='CloudTestWrites';cloudWritesEnabled=$true;cloudTestProjectConfirmed=$true;projectPath=('cloud:h'+('1'*30))};if($mode -eq 'original-readonly'){$settings.projectName='Private Original';$settings.mode='CloudReadOnly';$settings.cloudWritesEnabled=$false}
 [IO.File]::WriteAllText((Join-Path $root 'local-settings.json'),(ConvertTo-Json $settings),[Text.UTF8Encoding]::new($true))
 $records=@();for($i=1;$i -le 50;$i++){$row=@{referenceId=('10000000-0000-0000-0000-{0:D12}' -f $i);title=('Citavi Matrix {0:D3}' -f $i);categoryKey=('p'+((($i-1)%3)+1));attachments=@()};if($i -le 3){$path=Join-Path $imports ('source-'+$i+'.pdf');[IO.File]::WriteAllText($path,"%PDF-1.4`nSynthetic $i`n%%EOF");$sha=(Get-FileHash -LiteralPath $path).Hash.ToLowerInvariant();$row.attachments=@(@{locationId=('30000000-0000-0000-0000-{0:D12}' -f $i);sha256=$sha});[xml]$d='<record><file/></record>';$d.SelectSingleNode('/record/file').SetAttribute('source',$path);$d.SelectSingleNode('/record/file').SetAttribute('sha256',$sha);$d.Save((Join-Path $root ('Fixture\record-{0:D3}.xml' -f $i)))};$records+=@($row)}
 if($mode -eq 'duplicate-seed-id'){$records[1].referenceId=$records[0].referenceId};if($mode -eq 'bad-location'){$records[0].attachments[0].locationId='not-a-guid'};if($mode -eq 'path-title'){$records[0].title='Citavi Matrix ..\outside'};if($mode -eq 'missing-proof'){$records[0].attachments=@()}
 [IO.File]::WriteAllText((Join-Path $root 'Matrix-Anlage.json'),(ConvertTo-Json @{state='sdk-seed-completed';projectPath=$settings.projectPath;records=$records;pendingRecord=$null} -Depth 7),[Text.UTF8Encoding]::new($true))
 [IO.File]::WriteAllText((Join-Path $root 'mode.txt'),$mode);[IO.File]::WriteAllText((Join-Path $root 'Bruecke.ps1'),$fake,[Text.UTF8Encoding]::new($true));[IO.File]::Copy((Join-Path $PSScriptRoot '..\scripts\Server-Test-vorbereiten.ps1'),(Join-Path $root 'Server-Test-vorbereiten.ps1'))
 if($mode -eq 'bad-source-hash'){[IO.File]::AppendAllText((Join-Path $imports 'source-1.pdf'),'CHANGED')};return $root
}
$root=Fixture 'normal';$before=@{};foreach($file in Get-ChildItem -LiteralPath $root -Recurse -File){$before[$file.FullName]=(Get-FileHash -LiteralPath $file.FullName).Hash}
$r=& (Join-Path $root 'Server-Test-vorbereiten.ps1');$report=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $root 'Server-Test.json')));$dir=Join-Path $root 'Server-Test-Daten';$changes=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $dir 'Felder.json')));[xml]$renames=[IO.File]::ReadAllText((Join-Path $dir 'Kategorien.xml'));$web=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $dir 'Web-Pruefung.json')))
Check ($r.control.state -ceq 'test-inputs-prepared' -and !$r.control.projectMutationAttempted -and !$r.control.remoteVerified -and !$r.control.independentVerificationComplete) 'preparation cannot claim mutation server verification or completion'
Check (@(Get-Content -LiteralPath (Join-Path $root 'calls.txt')).Count -eq 2 -and (Get-Content -LiteralPath (Join-Path $root 'calls.txt'))[0] -ceq 'status' -and (Get-Content -LiteralPath (Join-Path $root 'calls.txt'))[1] -ceq 'snapshot') 'exactly one status and snapshot without write dispatch'
Check (@($changes).Count -eq 3 -and @($changes|Where-Object {$_.field -cne 'CustomField2' -or $_.expected -cne ''}).Count -eq 0 -and @($changes.value|Select-Object -Unique).Count -eq 3) 'three explicit field old values and distinct test markers'
Check ($renames.SelectNodes('/renames/rename').Count -eq 3 -and @($renames.renames.rename.id|Select-Object -Unique).Count -eq 3 -and $renames.renames.rename[0].expectedName -ceq 'Chapter 1') 'three bound category rename assertions'
Check ($web.control.state -ceq 'not-performed' -and !$web.control.independentVerificationComplete -and !$web.control.remoteVerified -and !$web.data.citaviRestartConfirmed -and @($web.data.checks).Count -eq 3 -and @($web.data.checks|Where-Object {$_.fieldObservedInWeb -or $_.categoryObservedInWeb -or $_.pdfOpenedInWeb -or $_.downloadedBytesMatched}).Count -eq 0) 'three manual web PDF and restart confirmations remain unperformed'
$bad=@();foreach($file in $report.outputs){if((Get-FileHash -LiteralPath $file.path).Hash.ToLowerInvariant() -cne $file.sha256){$bad+=$file.path}};Check (!$bad.Count -and @($report.outputs).Count -eq 3) 'all three output hashes match generated files'
$changed=@();foreach($path in $before.Keys){if((Get-FileHash -LiteralPath $path).Hash -cne $before[$path]){$changed+=$path}};Check (!$changed.Count) 'all preexisting input bytes unchanged'
$failed=$false;try{$null=& (Join-Path $root 'Server-Test-vorbereiten.ps1')}catch{$failed=$true};Check ($failed -and @(Get-Content -LiteralPath (Join-Path $root 'calls.txt')).Count -eq 2) 'existing preparation never repeats published reads'
foreach($mode in @('wrong-name','dirty','unsaved','uninitialized','not-configured','count-mismatch','wrong-project','remote-claim','session-change','key-change','reused-request','missing-seed-title','wrong-title','category-same-id','category-missing','duplicate-category','snapshot-unknown','snapshot-outside','bad-source-hash')){
 $root=Fixture $mode $mode;$failed=$false;try{$null=& (Join-Path $root 'Server-Test-vorbereiten.ps1')}catch{$failed=$true};$report=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $root 'Server-Test.json')))
 Check ($failed -and $report.state -ceq 'preparation-stopped-no-write-dispatched' -and !$report.projectMutationAttempted -and @((Get-Content -LiteralPath (Join-Path $root 'calls.txt'))|Where-Object {$_ -cnotin @('status','snapshot')}).Count -eq 0) ($mode+' stops with no write or remote claim')
}
foreach($mode in @('original-readonly','duplicate-seed-id','bad-location','path-title','missing-proof')){$root=Fixture $mode $mode;$failed=$false;try{$null=& (Join-Path $root 'Server-Test-vorbereiten.ps1')}catch{$failed=$true};Check ($failed -and !(Test-Path -LiteralPath (Join-Path $root 'calls.txt'))) ($mode+' blocked before any client invocation')}
$root=Fixture ('unicode-'+[char]0x00dc+" apostrophe's");$r=& (Join-Path $root 'Server-Test-vorbereiten.ps1');Check ($r.control.state -ceq 'test-inputs-prepared' -and (Test-Path -LiteralPath (Join-Path $root 'Server-Test-Daten\Felder.json'))) 'Unicode spaces and apostrophe runtime paths remain data'
$root=Fixture 'fifty-five' 'fifty-five';$r=& (Join-Path $root 'Server-Test-vorbereiten.ps1');$web=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $root 'Server-Test-Daten\Web-Pruefung.json')));Check ($r.control.state -ceq 'test-inputs-prepared' -and $web.data.referenceCount -eq 55 -and @($web.data.checks).Count -eq 3) 'fifty-five-title checkpoint still selects exactly three original PDF test records'
'RESULT '+$script:n+' server preparation checks passed; fake file client and synthetic data only'
