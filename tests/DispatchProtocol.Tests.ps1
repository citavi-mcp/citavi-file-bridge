param([Parameter(Mandatory)][string]$RuntimeDirectory,[Parameter(Mandatory)][string]$HostOutputDirectory,[string]$CitaviBin)
$ErrorActionPreference='Stop'
if($PSVersionTable.PSEdition -eq 'Core'){throw 'Windows PowerShell 5.1 required for SDK dispatcher integration.'}
$RuntimeDirectory=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($RuntimeDirectory)
$HostOutputDirectory=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($HostOutputDirectory)
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$settings=Get-Content -LiteralPath (Join-Path $RuntimeDirectory 'local-settings.json') -Raw -Encoding UTF8|ConvertFrom-Json
[void][IO.Directory]::CreateDirectory($HostOutputDirectory)
$runnerArgs=@('-NoProfile','-File',(Join-Path $repo 'scripts\Invoke-CoreTest.ps1'),'-Main','DispatchHost','-Macro',(Join-Path $RuntimeDirectory 'CitaviBridge.cs'),'-OutputDirectory',$HostOutputDirectory)
if($CitaviBin){$runnerArgs+=@('-CitaviBin',$CitaviBin)}
# Paths cannot contain double quotes on Windows. Quote every argument for CreateProcess;
# no command shell, expression interpolation or background-job console handles are used.
$argumentLine=($runnerArgs|ForEach-Object {if($_.Contains('"')){throw 'Unexpected quote in test runner argument'};'"'+$_+'"'}) -join ' '
$stdout=Join-Path $HostOutputDirectory 'host-stdout.txt';$stderr=Join-Path $HostOutputDirectory 'host-stderr.txt'
$process=Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') -ArgumentList $argumentLine -WindowStyle Hidden -PassThru -RedirectStandardOutput $stdout -RedirectStandardError $stderr
$null=$process.Handle # Keep the process handle so PS5.1 can retrieve ExitCode after polling HasExited.
try{
 $clock=[Diagnostics.Stopwatch]::StartNew();$ready=Join-Path $HostOutputDirectory 'ready.xml'
 while(!(Test-Path -LiteralPath $ready)){
  if($clock.Elapsed.TotalSeconds -gt 30 -or $process.HasExited){Get-Content -LiteralPath $stderr,$stdout -ErrorAction SilentlyContinue;throw 'SDK dispatcher host not ready'}
  Start-Sleep -Milliseconds 100
 }
 $manifest=[xml][IO.File]::ReadAllText($ready)
 $bound=@{SessionToken=[string]$manifest.bridge.session;ProjectKey=[string]$manifest.bridge.projectKey}
 $client=Join-Path $RuntimeDirectory 'Invoke-CitaviBridge.ps1'
 $status=[xml](& $client @bound -Operation status)
 if($status.result.total -ne '1'){throw 'Unexpected SDK fixture'}
 'PASS E2E actual client receives real SDK dispatcher status'
 $page=[xml](& $client @bound -Operation list -Limit 1);$id=[string]$page.result.reference.id
 $old=[xml](& $client @bound -Operation get-field -Id $id -Field Title)
 if([string]$old.result.InnerText -cne 'Synthetic integration reference'){throw 'SDK read failed'}
 'PASS E2E actual client lists and reads SDK reference'
 $changes=Join-Path $HostOutputDirectory 'change.json'
 $damaged=[xml](& $client @bound -Operation get-field -Id $id -Field CustomField2)
 if($damaged.result.encoding -cne 'base64-utf16le' -or $damaged.result.InnerText -cne 'AQD9/w=='){throw 'Damaged SDK scalar was not transported exactly'}
 'PASS E2E damaged original is read through encoded scalar transport'
 @(@{id=$id;field='CustomField2';expectedBase64Utf16=[string]$damaged.result.InnerText;value='Repaired legacy value'})|ConvertTo-Json|Set-Content -LiteralPath $changes -Encoding UTF8
 $repair=[xml](& $client @bound -Operation apply-batch -ChangesFile $changes)
 $repairRead=[xml](& $client @bound -Operation get-field -Id $id -Field CustomField2)
 if($repairRead.result.InnerText -cne 'Repaired legacy value'){throw 'Legacy repair did not apply'}
 'PASS E2E exact damaged old value can be repaired with a strict new value'
 $refused=$false;try{& $client @bound -Operation undo -UndoRequestId ([string]$repair.result.requestId)}catch{$refused=$_.Exception.Message -match 'darf nicht als neuer Wert'}
 if(!$refused){throw 'Undo reintroduced corrupt old field'}
 'PASS E2E undo refuses to restore invalid original after repair'
 @(@{id=$id;field='Subtitle';expected='';value='Prüfung & <Text>'})|ConvertTo-Json|Set-Content -LiteralPath $changes -Encoding UTF8
 $applied=[xml](& $client @bound -Operation apply-batch -ChangesFile $changes)
 $read=[xml](& $client @bound -Operation get-field -Id $id -Field Subtitle)
 if([string]$read.result.InnerText -cne 'Prüfung & <Text>'){throw 'E2E Unicode mutation failed'}
 'PASS E2E field mutation travels through real client and macro dispatcher'
 $null=& $client @bound -Operation undo -UndoRequestId ([string]$applied.result.requestId)
 $read=[xml](& $client @bound -Operation get-field -Id $id -Field Subtitle)
 if([string]$read.result.InnerText -cne ''){throw 'E2E undo failed'}
 'PASS E2E undo restores exact original value'
 @(@{id=$id;field='Title';expected='WRONG';value='MUST NOT APPLY'})|ConvertTo-Json|Set-Content -LiteralPath $changes -Encoding UTF8
 $rejected=$false;try{& $client @bound -Operation apply-batch -ChangesFile $changes}catch{$rejected=$_.Exception.Message -match 'ALTWERTKONFLIKT'}
 $read=[xml](& $client @bound -Operation get-field -Id $id -Field Title)
 if(!$rejected -or [string]$read.result.InnerText -cne 'Synthetic integration reference'){throw 'E2E conflict changed data'}
 'PASS E2E real dispatcher conflict response preserves SDK data'
 $paths=Join-Path $HostOutputDirectory 'paths.xml';[IO.File]::WriteAllText($paths,'<paths><path key="p"><segment>§ 1 Prüfung</segment></path></paths>',[Text.UTF8Encoding]::new($false))
 $created=[xml](& $client @bound -Operation create-category-paths -CategoryCommandFile $paths)
 $snapshot=[xml](& $client @bound -Operation snapshot);$data=[xml][IO.File]::ReadAllText([string]$snapshot.result.file)
 $category=@($data.CitaviExchangeData.Categories.Category|Where-Object {$_.Name -ceq '§ 1 Prüfung'})
 if($category.Count -ne 1){throw 'E2E category not present'}
 $cid=[string]$category[0].id
 'PASS E2E real dispatcher creates exact SDK category and snapshot'
 $assign=Join-Path $HostOutputDirectory 'assign.xml';[IO.File]::WriteAllText($assign,'<assignments><assignment id="'+$id+'" title="Synthetic integration reference" expectedCategories=""><category id="'+$cid+'"/></assignment></assignments>')
 $null=& $client @bound -Operation assign-categories -CategoryCommandFile $assign
 $cats=[xml](& $client @bound -Operation get-field -Id $id -Field Categories)
 if([string]$cats.result.InnerText -cne $cid){throw 'E2E assignment missing'}
 'PASS E2E real dispatcher assigns SDK category'
 $renames=Join-Path $HostOutputDirectory 'rename.xml';[IO.File]::WriteAllText($renames,'<renames><rename id="'+$cid+'" expectedName="§ 1 Prüfung" newName="§ 1 Geprüft"/></renames>',[Text.UTF8Encoding]::new($false))
 $null=& $client @bound -Operation rename-categories -CategoryCommandFile $renames
 $snapshot=[xml](& $client @bound -Operation snapshot);$data=[xml][IO.File]::ReadAllText([string]$snapshot.result.file)
 if(@($data.CitaviExchangeData.Categories.Category|Where-Object {$_.id -ceq $cid -and $_.Name -ceq '§ 1 Geprüft'}).Count -ne 1){throw 'E2E category rename failed'}
 'PASS E2E category rename retains SDK category ID'
 $pdf=Join-Path $settings.importSourceDirectory 'synthetic.pdf';[IO.File]::WriteAllText($pdf,'%PDF-1.4 synthetic fixture')
 $hash=(Get-FileHash -LiteralPath $pdf -Algorithm SHA256).Hash.ToLowerInvariant()
 $record=Join-Path $HostOutputDirectory 'record.xml';$recordDoc=[xml]'<record type="Book"><field name="Title">Synthetic imported book</field><field name="Year">2026</field><file/></record>'
 $recordDoc.SelectSingleNode('/record/file').SetAttribute('source',$pdf);$recordDoc.SelectSingleNode('/record/file').SetAttribute('sha256',$hash);$recordDoc.Save($record)
 $imported=[xml](& $client @bound -Operation import-record -RecordFile $record)
 if($imported.result.created -ine 'true' -or $imported.result.attached -ne '1'){throw 'E2E PDF import not confirmed'}
 $snapshot=[xml](& $client @bound -Operation snapshot);$data=[xml][IO.File]::ReadAllText([string]$snapshot.result.file)
 if(@($data.CitaviExchangeData.References.Reference|Where-Object {$_.Title -ceq 'Synthetic imported book'}).Count -ne 1){throw 'E2E imported reference not present'}
 if(@(Get-ChildItem -LiteralPath (Join-Path $HostOutputDirectory 'a') -File).Count -ne 1){throw 'E2E attachment copy not present'}
 'PASS E2E PDF import creates SDK reference and tracked attachment'
 $saved=[xml](& $client @bound -Operation save)
 if($saved.result.saved -cne 'true'){throw 'E2E synthetic save not awaited'}
 'PASS E2E save dispatch awaits explicit synthetic storage callback'
}finally{
 [IO.File]::WriteAllText((Join-Path $HostOutputDirectory 'stop'),'stop')
 try{
  if(!$process.WaitForExit(10000)){$process.Kill();throw 'Synthetic SDK dispatcher host did not stop'}
  $process.Refresh()
  if($process.ExitCode -ne 0){Get-Content -LiteralPath $stderr,$stdout -ErrorAction SilentlyContinue;throw ('SDK dispatcher host exited with '+$process.ExitCode)}
  $finished=[xml][IO.File]::ReadAllText((Join-Path $HostOutputDirectory 'finished.xml'))
  if($finished.bridge.state -cne 'closed' -or [int]$finished.bridge.handled -lt 18 -or [int]$finished.bridge.syntheticSaveCalls -ne 1){throw 'SDK dispatcher host completion not verified'}
 }finally{$process.Dispose()}
}
