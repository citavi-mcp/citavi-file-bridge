[CmdletBinding()]
param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $TestDirectory){throw 'Neues Testverzeichnis erforderlich.'};[void][IO.Directory]::CreateDirectory($TestDirectory)
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'));$helper=Join-Path $repo 'scripts\Prepare-C5Matrix.ps1';$script:n=0;$script:index=0
function Check([bool]$ok,[string]$label){if(!$ok){throw ('FAIL '+$label)};$script:n++;'PASS C5 matrix preparation '+$label}
function WriteXml($d,[string]$file){[IO.File]::WriteAllText($file,$d.OuterXml,[Text.UTF8Encoding]::new($true))}
function Fixture {
 $script:index++;$r=Join-Path $TestDirectory ('r'+$script:index);$cloud='h'+('1'*30);$token='b'*32;$session=Join-Path (Join-Path $r 'bridge-data') $token;$imports=Join-Path $r 'imports';[void][IO.Directory]::CreateDirectory($session);[void][IO.Directory]::CreateDirectory($imports)
 $config=@{runtimeDirectory=$r;bridgeRoot=(Join-Path $r 'bridge-data');importSourceDirectory=$imports;projectName='CitaviBridgeTest-C5-Synthetic';projectType='DesktopCloud';mode='CloudTestWrites';cloudWritesEnabled=$true;cloudTestProjectConfirmed=$true;cloudProjectId=$cloud;projectPath=('cloud:'+$cloud)}
 [IO.File]::WriteAllText((Join-Path $r 'local-settings.json'),($config|ConvertTo-Json),[Text.UTF8Encoding]::new($true))
 $status=New-Object Xml.XmlDocument;$status.LoadXml('<result ok="true" name="CitaviBridgeTest-C5-Synthetic" type="DesktopCloud" total="2" dirty="False" permanentSaveBlocked="false"/>')
 $reply=New-Object Xml.XmlDocument;$reply.LoadXml('<result ok="true"/>');$a='a'*32;$b='c'*32
 foreach($pair in @(@('session',$token),@('projectKey','synthetic-key'),@('projectPath',$config.projectPath),@('readScope','cloud-sdk-cache'),@('remoteVerified','false'))){$status.DocumentElement.SetAttribute($pair[0],$pair[1]);$reply.DocumentElement.SetAttribute($pair[0],$pair[1])}
 $status.DocumentElement.SetAttribute('requestId',$a);$reply.DocumentElement.SetAttribute('requestId',$b)
 $statusPath=Join-Path $session ($a+'.response.xml');$replyPath=Join-Path $session ($b+'.response.xml');$snapshotPath=Join-Path $session ($b+'.snapshot.xml');$reply.DocumentElement.SetAttribute('file',$snapshotPath)
 WriteXml $status $statusPath;WriteXml $reply $replyPath
 $snapshot=New-Object Xml.XmlDocument;$snapshot.LoadXml('<CitaviExchangeData><References/><Persons/><ReferenceAuthors/></CitaviExchangeData>')
 for($i=1;$i -le 2;$i++){
  $ref=$snapshot.CreateElement('Reference');$ref.SetAttribute('id',('10000000-0000-0000-0000-{0:D12}' -f $i));foreach($pair in @(@('Title',('Citavi Matrix {0:D3}' -f $i)),@('ReferenceType','Book'))){$child=$snapshot.CreateElement($pair[0]);$child.InnerText=$pair[1];[void]$ref.AppendChild($child)};[void]$snapshot.SelectSingleNode('/CitaviExchangeData/References').AppendChild($ref)
  $person=$snapshot.CreateElement('Person');$person.SetAttribute('id',('20000000-0000-0000-0000-{0:D12}' -f $i));foreach($pair in @(@('FirstName','Test'),@('LastName',('Matrixperson{0:D2}' -f $i)))){$child=$snapshot.CreateElement($pair[0]);$child.InnerText=$pair[1];[void]$person.AppendChild($child)};[void]$snapshot.SelectSingleNode('/CitaviExchangeData/Persons').AppendChild($person)
  $link=$snapshot.CreateElement('OnetoN');$link.InnerText=$ref.GetAttribute('id')+';'+$person.GetAttribute('id');[void]$snapshot.SelectSingleNode('/CitaviExchangeData/ReferenceAuthors').AppendChild($link)
 };WriteXml $snapshot $snapshotPath
 $pdf=Join-Path $imports 'synthetic.pdf';[IO.File]::WriteAllText($pdf,"%PDF-1.4`nsynthetic header-only fixture; not a valid SDK PDF")
 # Any accidental IPC invocation is a hard failure and leaves a marker.
 [IO.File]::WriteAllText((Join-Path $r 'Bruecke.ps1'),'[IO.File]::WriteAllText((Join-Path $PSScriptRoot ''ipc-called''),''unexpected'');throw ''No live client allowed''')
 return @{RuntimeDirectory=$r;StatusFile=$statusPath;SnapshotResponseFile=$replyPath;PdfFile=$pdf;ConfirmSyntheticPreparation=$true}
}
function Config($f,[scriptblock]$change){$p=Join-Path $f.RuntimeDirectory 'local-settings.json';$d=ConvertFrom-Json ([IO.File]::ReadAllText($p));& $change $d;[IO.File]::WriteAllText($p,($d|ConvertTo-Json),[Text.UTF8Encoding]::new($true))}
function ChangeXml([string]$path,[scriptblock]$change){$d=New-Object Xml.XmlDocument;$d.Load($path);& $change $d;WriteXml $d $path}
function SnapshotPath($f){$d=[xml]([IO.File]::ReadAllText($f.SnapshotResponseFile));return $d.result.file}
function Reject($f,[string]$label){$failed=$false;try{& $helper @f|Out-Null}catch{$failed=$true};Check ($failed -and !(Test-Path -LiteralPath (Join-Path $f.RuntimeDirectory 'C5-Eingaben')) -and !(Test-Path -LiteralPath (Join-Path $f.RuntimeDirectory 'ipc-called'))) ($label+' before outputs and without IPC')}
$f=Fixture;$before=@{};foreach($p in @((Join-Path $f.RuntimeDirectory 'local-settings.json'),$f.StatusFile,$f.SnapshotResponseFile,(SnapshotPath $f),$f.PdfFile)){$before[$p]=(Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash}
$result=& $helper @f;$m=ConvertFrom-Json ([IO.File]::ReadAllText($result.data.manifest))
Check ($result.control.state -ceq 'offline-inputs-prepared-not-sdk-plan' -and !$result.control.liveStarted -and !$result.control.projectMutationAttempted -and !$result.control.remoteVerified -and $result.data.liveRequestsSent -eq 0 -and !(Test-Path -LiteralPath (Join-Path $f.RuntimeDirectory 'ipc-called'))) 'prepares seven proposals without SDK IPC server or live claims'
Check ($m.data.cases.Count -eq 7 -and @($m.data.cases|Where-Object {$_.state -cne 'not-started' -or $_.sdkPlanFile -or $_.sdkPlanSha256 -or $_.webObservedUtc -or $_.independentVerificationComplete}).Count -eq 0) 'all cases honestly unstarted with no fabricated plans hashes or web time'
$inputs=Split-Path $result.data.manifest -Parent
foreach($case in $m.data.cases){Check ((Get-FileHash -LiteralPath (Join-Path $inputs $case.inputFile) -Algorithm SHA256).Hash.ToLowerInvariant() -ceq $case.inputSha256) ('sealed payload '+$case.id)}
$rows=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $inputs 'Felder.json')));Check ($rows.Count -eq 7 -and ($rows.field -join ',') -ceq 'Volume,Number,OnlineAddress,TitleSupplement,Doi,Isbn,AccessDate' -and @($rows|Where-Object {$_.PSObject.Properties.Name -contains 'expected'}).Count -eq 0) 'seven approved scalar fields use fresh SDK planning later instead of stale expected values'
$rows=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $inputs 'Schluessel.json')));Check (@($rows).Count -eq 1 -and $rows.field -ceq 'CitationKey') 'citation key isolated in its own operation'
$people=[xml]([IO.File]::ReadAllText((Join-Path $inputs 'Person-Rolle.xml')));Check ($people.people.role -ceq 'Authors' -and ($people.people.person.id -join ',') -ceq '20000000-0000-0000-0000-000000000002,20000000-0000-0000-0000-000000000001' -and $people.people.maximumAffectedReferences -eq '20') 'person order and explicit impact cap preserved'
$rename=[xml]([IO.File]::ReadAllText((Join-Path $inputs 'Person-Name.xml')));Check ($rename.people.LastName.Contains([string][char]0x00FC)) 'unicode person proposal preserved'
$record=[xml]([IO.File]::ReadAllText((Join-Path $inputs 'Import.xml')));Check ($record.record.file.sha256 -ceq (Get-FileHash -LiteralPath $f.PdfFile -Algorithm SHA256).Hash.ToLowerInvariant() -and $m.data.pdf.headerOnlyChecked -eq $true -and $m.data.cases[-1].id -ceq 'pdf-import') 'PDF bytes pinned and import explicitly last without pretending full PDF validation'
foreach($p in $before.Keys){Check ((Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash -ceq $before[$p]) 'source evidence preserved'}
Check (@($m.data.cases|Where-Object {$_.restoreBeforeNextCase}).Count -eq 5 -and $m.data.remainingCases.Count -eq 3) 'five undo pairs and three later dynamic checks remain explicit'
$manifestHash=(Get-FileHash -LiteralPath $result.data.manifest -Algorithm SHA256).Hash;$rejected=$false;try{& $helper @f|Out-Null}catch{$rejected=$true};Check ($rejected -and (Get-FileHash -LiteralPath $result.data.manifest -Algorithm SHA256).Hash -ceq $manifestHash) 'second preparation refuses overwrite and leaves first package intact'
$f=Fixture;$f.ConfirmSyntheticPreparation=$false;Reject $f 'confirmation missing'
foreach($mode in @('CloudOriginalWrites','CloudReadOnly')){$f=Fixture;Config $f {param($d)$d.mode=$mode};Reject $f $mode}
$f=Fixture;Config $f {param($d)$d.projectName='CitaviBridgeTest-Matrix'};Reject $f 'old fault matrix identity'
$f=Fixture;Config $f {param($d)$d.cloudWritesEnabled='true'};Reject $f 'string truthiness'
$f=Fixture;Config $f {param($d)$d.projectPath='cloud:foreign'};Reject $f 'foreign cloud binding'
$f=Fixture;ChangeXml $f.StatusFile {param($d)$d.result.SetAttribute('dirty','True')};Reject $f 'dirty SDK state'
$f=Fixture;ChangeXml $f.StatusFile {param($d)$d.result.SetAttribute('permanentSaveBlocked','true')};Reject $f 'permanent upload/save hold'
$f=Fixture;ChangeXml $f.StatusFile {param($d)$d.result.RemoveAttribute('permanentSaveBlocked')};Reject $f 'missing C5 hold evidence'
$f=Fixture;ChangeXml $f.StatusFile {param($d)$d.result.SetAttribute('remoteVerified','true')};Reject $f 'invented server verification'
$f=Fixture;ChangeXml $f.SnapshotResponseFile {param($d)$d.result.SetAttribute('projectKey','foreign')};Reject $f 'different response project key'
$f=Fixture;ChangeXml $f.SnapshotResponseFile {param($d)$d.result.SetAttribute('session',('d'*32))};Reject $f 'different response session'
$f=Fixture;$copy=Join-Path $f.RuntimeDirectory 'copied.response.xml';[IO.File]::Copy($f.StatusFile,$copy);$f.StatusFile=$copy;Reject $f 'response outside its request path'
$f=Fixture;ChangeXml $f.SnapshotResponseFile {param($d)$d.result.SetAttribute('file',(Join-Path $f.RuntimeDirectory 'external.xml'))};Reject $f 'snapshot outside request path'
$f=Fixture;ChangeXml $f.StatusFile {param($d)$d.result.SetAttribute('total','3')};Reject $f 'wrong reference count'
$f=Fixture;ChangeXml (SnapshotPath $f) {param($d)$d.SelectSingleNode('/CitaviExchangeData/References/Reference[2]/Title').InnerText='Citavi Matrix 001'};Reject $f 'ambiguous synthetic title'
$f=Fixture;ChangeXml (SnapshotPath $f) {param($d)$d.SelectSingleNode('/CitaviExchangeData/References/Reference[2]').SetAttribute('id','10000000-0000-0000-0000-000000000001')};Reject $f 'duplicate reference IDs'
$f=Fixture;ChangeXml (SnapshotPath $f) {param($d)$d.SelectSingleNode('/CitaviExchangeData/Persons/Person[1]/LastName').InnerText='Unrelated'};Reject $f 'unrelated person'
$f=Fixture;ChangeXml (SnapshotPath $f) {param($d)$n=$d.CreateElement('Protected');$n.InnerText='true';[void]$d.SelectSingleNode('/CitaviExchangeData/Persons/Person[1]').AppendChild($n)};Reject $f 'protected person'
$f=Fixture;ChangeXml (SnapshotPath $f) {param($d)$n=$d.SelectSingleNode('/CitaviExchangeData/ReferenceAuthors/OnetoN[1]');[void]$n.ParentNode.AppendChild($n.CloneNode($true))};Reject $f 'ambiguous author role'
$f=Fixture;$copy=Join-Path $f.RuntimeDirectory 'outside.pdf';[IO.File]::Copy($f.PdfFile,$copy);$f.PdfFile=$copy;Reject $f 'PDF outside import root'
$f=Fixture;[IO.File]::WriteAllText($f.PdfFile,'invalid PDF');Reject $f 'missing PDF header'
$f=Fixture;$stream=[IO.File]::OpenWrite($f.PdfFile);try{$stream.SetLength(26214401)}finally{$stream.Dispose()};Reject $f '25MiB plus one byte'
$f=Fixture;[IO.File]::WriteAllText((SnapshotPath $f),'<!DOCTYPE x [<!ENTITY y "bad">]><CitaviExchangeData/>');Reject $f 'DTD input'
$tokens=$null;$errors=$null;$ast=[Management.Automation.Language.Parser]::ParseFile($helper,[ref]$tokens,[ref]$errors);Check ($errors.Count -eq 0) 'Windows PowerShell parser accepts preparer'
$allowed=@('Join-Path','Test-Path','New-Object','ConvertFrom-Json','ConvertTo-Json','FullPath','IsWithin','Digest','ReadBounded','XmlBytes','GuidD','Value','Where-Object','Case','ProposalXml','NewFile')
$unknown=@($ast.FindAll({param($node)$node -is [Management.Automation.Language.CommandAst]},$true)|Where-Object {$_.GetCommandName() -cnotin $allowed})
Check ($unknown.Count -eq 0 -and [IO.File]::ReadAllText($helper) -notmatch '(?i)Invoke-Expression|Start-Process|Stop-Process|Get-NetAdapter|Enable-NetAdapter|Disable-NetAdapter|Assembly\]::Load|File\]::Delete|Directory\]::Delete') 'only fixed offline preparation commands no dynamic execution or OS backend'
'RESULT '+$script:n+' C5 matrix preparation checks; files only, no Citavi or live bridge'
