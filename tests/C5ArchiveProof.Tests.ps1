[CmdletBinding()]
param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
if($PSVersionTable.PSEdition -ne 'Desktop'){throw 'Windows PowerShell5.1 erforderlich.'}
if(Test-Path -LiteralPath $TestDirectory){throw 'Neues Testverzeichnis erforderlich.'};[void][IO.Directory]::CreateDirectory($TestDirectory)
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'));$helper=Join-Path $repo 'scripts\Pruefe-Planarchiv.ps1'
$bin=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Citavi 7\bin';[void][Reflection.Assembly]::LoadFrom((Join-Path $bin 'System.Data.SQLite.dll'));Add-Type -AssemblyName System.IO.Compression;Add-Type -AssemblyName System.IO.Compression.FileSystem
# Reuse only the existing synthetic fixture builders; never execute the G4 suite.
$tokens=$null;$errors=$null;$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'G4ArchiveBinding.Tests.ps1'),[ref]$tokens,[ref]$errors)
if($errors.Count){throw 'Fixturequelle nicht parsebar.'}
foreach($name in @('Sql','FileHash','Fixture')){$function=$ast.FindAll({param($node)$node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -ceq $name},$true);if($function.Count -ne 1){throw 'Fixturefunktion nicht eindeutig.'};. ([scriptblock]::Create($function[0].Extent.Text))}
$script:n=0;$script:fixtureIndex=0
function Check([bool]$value,[string]$label){if(!$value){throw ('FAIL '+$label)};$script:n++;'PASS C5 archive '+$label}
function Reject([scriptblock]$action,[string]$label){$failed=$false;try{& $action|Out-Null}catch{$failed=$true};Check $failed $label}
function Bound([string]$mode='good',[int]$refs=59,[int]$pdfs=9){
 $f=Fixture $mode $refs $pdfs;$directory=Split-Path $f.ArchivePath -Parent
 $config=@{projectType='DesktopCloud';mode='CloudTestWrites';cloudWritesEnabled=$true;cloudTestProjectConfirmed=$true;runtimeDirectory=$directory;projectName=$f.ProjectName;projectPath=('cloud:'+$f.CloudProjectId);cloudProjectId=$f.CloudProjectId}
 [IO.File]::WriteAllText((Join-Path $directory 'local-settings.json'),($config|ConvertTo-Json),[Text.UTF8Encoding]::new($true))
 $snapshot=New-Object Xml.XmlDocument;$snapshot.PreserveWhitespace=$true;$snapshot.Load($f.SnapshotPath)
 $plan=New-Object Xml.XmlDocument;$plan.PreserveWhitespace=$true;$plan.LoadXml('<writePlan schema="1" version="10.1-rc15"><before/></writePlan>');$r=$plan.DocumentElement;$r.SetAttribute('projectKey',$f.CloudProjectId);$r.SetAttribute('projectPath',$config.projectPath);$r.SetAttribute('projectName',$config.projectName);[void]$r.SelectSingleNode('before').AppendChild($plan.ImportNode($snapshot.DocumentElement,$true))
 $file=Join-Path $directory 'write-plan.xml';$plan.Save($file)
 return @{ArchivePath=$f.ArchivePath;PlanFile=$file;RuntimeDirectory=$directory;ReportPath=(Join-Path $directory 'evidence.xml');ConfirmTestOnly=$true;CitaviBin=$bin;Now=$f.Now}
}
$f=Bound 'good' 2 1;$before=FileHash $f.ArchivePath;$result=& $helper @f
$proof=New-Object Xml.XmlDocument;$proof.Load($f.ReportPath)
Check ($result.state -ceq 'test-plan-archive-verified' -and $result.referenceCount -eq 2 -and $result.attachmentCount -eq 1) 'real ZIP SQLite and cache mapping verify generic non-G4 counts'
Check ($proof.DocumentElement.GetAttribute('referenceIdsVerified') -ceq 'true' -and $proof.SelectNodes('/archiveEvidence/references/reference').Count -eq 2) 'proof contains exact bounded reference IDs'
Check ((FileHash $f.ArchivePath) -ceq $before -and !$result.projectOpened -and !$result.remoteVerified) 'archive unchanged no SDK project or server claim'
Reject {& $helper @f} 'proof file cannot be overwritten'
foreach($mode in @('foreign-project-name','wrong-snapshot-cloud','foreign-reference-id','foreign-cache-cloud','wrong-location-reference','duplicate-location-file','future-created-time','missing-archive-info','missing-pdf','changed-cache-pdf')){
 $f=Bound $mode;Reject {& $helper @f} ($mode+' rejected by real archive reader')
 Check (!(Test-Path -LiteralPath $f.ReportPath)) ($mode+' creates no successful proof')
}
$f=Bound 'old-created-time';$result=& $helper @f;Check ($result.state -ceq 'test-plan-archive-verified') 'three-hour archive accepted under explicit24h policy unlike G4 two-hour policy'
$f=Bound;$zip=[IO.Compression.ZipFile]::Open($f.ArchivePath,[IO.Compression.ZipArchiveMode]::Update)
try{$entry=$zip.GetEntry('ArchiveInfo.json');$entry.Delete();$entry=$zip.CreateEntry('ArchiveInfo.json');$writer=New-Object IO.StreamWriter($entry.Open());try{$writer.Write((ConvertTo-Json -Compress @{OriginalProjectName='CitaviBridgeTest-Matrix';ArchiveDateTime=$f.Now.AddHours(-25).ToString('o')}))}finally{$writer.Dispose()}}finally{$zip.Dispose()}
Reject {& $helper @f} '25-hour archive rejected despite current filesystem timestamp'
$f=Bound;$f.ConfirmTestOnly=$false;Reject {& $helper @f} 'explicit test-only confirmation required'
$f=Bound;$config=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $f.RuntimeDirectory 'local-settings.json')));$config.mode='CloudReadOnly';$config.cloudWritesEnabled=$false;[IO.File]::WriteAllText((Join-Path $f.RuntimeDirectory 'local-settings.json'),($config|ConvertTo-Json),[Text.UTF8Encoding]::new($true));Reject {& $helper @f} 'readonly or Original configuration never gets C5 proof'
$f=Bound;$config=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $f.RuntimeDirectory 'local-settings.json')));$config.cloudTestProjectConfirmed='true';[IO.File]::WriteAllText((Join-Path $f.RuntimeDirectory 'local-settings.json'),($config|ConvertTo-Json),[Text.UTF8Encoding]::new($true));Reject {& $helper @f} 'non-bool cloudTestProjectConfirmed string rejected'
# B-P1-1: Non-file locations (LinkedResourceType 5 URL/DOI, 0 library/call number, empty Address) in Snapshot and SQLite
function AddNonFileLocations([hashtable]$bound,[array]$snapLocs,[array]$dbLocs){
 $plan=New-Object Xml.XmlDocument;$plan.PreserveWhitespace=$true;$plan.Load($bound.PlanFile)
 $locParent=$plan.SelectSingleNode('/writePlan/before/CitaviExchangeData/Locations')
 foreach($item in $snapLocs){
  $loc=$plan.CreateElement('Location');$loc.SetAttribute('id',$item.id)
  $rn=$plan.CreateElement('ReferenceID');$rn.InnerText=$item.ref;[void]$loc.AppendChild($rn)
  if($null -ne $item.address){$an=$plan.CreateElement('Address');$an.InnerText=$item.address;[void]$loc.AppendChild($an)}
  [void]$locParent.AppendChild($loc)
 }
 $plan.Save($bound.PlanFile)
 $tmpDir=Join-Path (Split-Path $bound.ArchivePath -Parent) ('editdb-'+[guid]::NewGuid().ToString('N').Substring(0,6));[void][IO.Directory]::CreateDirectory($tmpDir)
 $dbPath=Join-Path $tmpDir 'synthetic.ctv6'
 $zip=[IO.Compression.ZipFile]::Open($bound.ArchivePath,[IO.Compression.ZipArchiveMode]::Update)
 try{
  $dbEntry=$zip.GetEntry('synthetic.ctv6')
  [IO.Compression.ZipFileExtensions]::ExtractToFile($dbEntry,$dbPath,$true)
  $conn=New-Object System.Data.SQLite.SQLiteConnection(('Data Source='+$dbPath+';Pooling=False'))
  $conn.Open()
  try{
   foreach($item in $dbLocs){
    $addrVal=if($null -eq $item.address){[DBNull]::Value}else{$item.address}
    Sql $conn 'INSERT INTO Location (ID,ReferenceID,Address) VALUES (@id,@ref,@address);' @{id=[guid]$item.id;ref=[guid]$item.ref;address=$addrVal}
   }
  }finally{$conn.Dispose()}
  $dbEntry.Delete();$newEntry=$zip.CreateEntry('synthetic.ctv6')
  $out=$newEntry.Open();try{$bytes=[IO.File]::ReadAllBytes($dbPath);$out.Write($bytes,0,$bytes.Length)}finally{$out.Dispose()}
 }finally{$zip.Dispose()}
}
$f=Bound 'good' 2 0
$planDoc=New-Object Xml.XmlDocument;$planDoc.Load($f.PlanFile);$ref0=$planDoc.SelectSingleNode('/writePlan/before/CitaviExchangeData/References/Reference[1]').GetAttribute('id')
$urlId=[guid]::NewGuid().ToString('D');$libId=[guid]::NewGuid().ToString('D')
$urlAddr=ConvertTo-Json -Compress @{LinkedResourceType=5;UriString='https://example.org/c5-test'}
$libAddr=ConvertTo-Json -Compress @{LinkedResourceType=0;UriString='Signatur 42'}
AddNonFileLocations $f @(@{id=$urlId;ref=$ref0;address=$urlAddr},@{id=$libId;ref=$ref0;address=$libAddr}) @(@{id=$urlId;ref=$ref0;address=$urlAddr},@{id=$libId;ref=$ref0;address=$null})
$result=& $helper @f
Check ($result.state -ceq 'test-plan-archive-verified' -and $result.referenceCount -eq 2 -and $result.attachmentCount -eq 0) 'B-P1-1 accepts URL LinkedResourceType=5 and library LinkedResourceType=0 with zero PDFs'
$f=Bound 'good' 2 1
$planDoc=New-Object Xml.XmlDocument;$planDoc.Load($f.PlanFile);$ref0=$planDoc.SelectSingleNode('/writePlan/before/CitaviExchangeData/References/Reference[1]').GetAttribute('id')
$extraLocs=@();for($k=0;$k -lt 3;$k++){$extraLocs+=@{id=[guid]::NewGuid().ToString('D');ref=$ref0;address=$urlAddr}}
AddNonFileLocations $f $extraLocs $extraLocs
$result=& $helper @f
Check ($result.state -ceq 'test-plan-archive-verified' -and $result.referenceCount -eq 2 -and $result.attachmentCount -eq 1) 'B-P1-1 verifies PDF attachment alongside multiple URL locations without SQLite LIMIT truncation'
$f=Bound 'good' 2 0
$foreignRef=[guid]::NewGuid().ToString('D')
AddNonFileLocations $f @(@{id=[guid]::NewGuid().ToString('D');ref=$foreignRef;address=$urlAddr}) @()
Reject {& $helper @f} 'B-P1-1 rejects snapshot non-file location with foreign ReferenceID'
$f=Bound 'good' 2 0
$planDoc=New-Object Xml.XmlDocument;$planDoc.Load($f.PlanFile);$ref0=$planDoc.SelectSingleNode('/writePlan/before/CitaviExchangeData/References/Reference[1]').GetAttribute('id')
AddNonFileLocations $f @() @(@{id=[guid]::NewGuid().ToString('D');ref=$foreignRef;address=$urlAddr})
Reject {& $helper @f} 'B-P1-1 rejects archive SQLite non-file location with foreign ReferenceID'
$f=Bound 'good' 2 0
$planDoc=New-Object Xml.XmlDocument;$planDoc.Load($f.PlanFile);$ref0=$planDoc.SelectSingleNode('/writePlan/before/CitaviExchangeData/References/Reference[1]').GetAttribute('id')
$urlWithCache=ConvertTo-Json -Compress @{LinkedResourceType=5;UriString='https://example.org/x';CacheFilePath='C:\evil.pdf'}
AddNonFileLocations $f @(@{id=[guid]::NewGuid().ToString('D');ref=$ref0;address=$urlWithCache}) @()
Reject {& $helper @f} 'B-P1-1 rejects non-file LinkedResourceType=5 carrying a CacheFilePath'
# B-P2-3: Path traversal, UNC, and ADS in CacheFilePath
foreach($badKind in @('traversal','unc','ads')){
 $f=Bound 'good' 2 1
 $planDoc=New-Object Xml.XmlDocument;$planDoc.PreserveWhitespace=$true;$planDoc.Load($f.PlanFile)
 $addrNode=$planDoc.SelectSingleNode('/writePlan/before/CitaviExchangeData/Locations/Location[1]/Address')
 $addrObj=ConvertFrom-Json $addrNode.InnerText
 $cloud='h'+('8'*30)
 if($badKind -ceq 'traversal'){$addrObj.CacheFilePath="C:\Temp\ProjectCache\$cloud\Citavi Attachments\..\..\outside.pdf"}
 elseif($badKind -ceq 'unc'){$addrObj.CacheFilePath="\\server\share\ProjectCache\$cloud\Citavi Attachments\test.pdf"}
 else{$addrObj.CacheFilePath=$addrObj.CacheFilePath+':stream'}
 $addrNode.InnerText=ConvertTo-Json -Compress $addrObj;$planDoc.Save($f.PlanFile)
 Reject {& $helper @f} ('B-P2-3 rejects '+$badKind+' CacheFilePath before regex')
}
# P1-A (rc3): -CheckpointSnapshotFile verifies N+1 post-apply archive (both CitaviExchangeData and comparisonPlan) and rejects stale N archive
function AddRefToArchive([string]$archivePath,[string]$newRefId){
 $tmpDir=Join-Path (Split-Path $archivePath -Parent) ('addref-'+[guid]::NewGuid().ToString('N').Substring(0,6));[void][IO.Directory]::CreateDirectory($tmpDir)
 $dbPath=Join-Path $tmpDir 'synthetic.ctv6'
 $zip=[IO.Compression.ZipFile]::Open($archivePath,[IO.Compression.ZipArchiveMode]::Update)
 try{
  $dbEntry=$zip.GetEntry('synthetic.ctv6')
  [IO.Compression.ZipFileExtensions]::ExtractToFile($dbEntry,$dbPath,$true)
  $conn=New-Object System.Data.SQLite.SQLiteConnection(('Data Source='+$dbPath+';Pooling=False'))
  $conn.Open()
  try{Sql $conn 'INSERT INTO Reference (ID) VALUES (@id);' @{id=[guid]$newRefId}}finally{$conn.Dispose()}
  $dbEntry.Delete();$newEntry=$zip.CreateEntry('synthetic.ctv6')
  $out=$newEntry.Open();try{$bytes=[IO.File]::ReadAllBytes($dbPath);$out.Write($bytes,0,$bytes.Length)}finally{$out.Dispose()}
 }finally{$zip.Dispose()}
}
function ShaText([string]$text){$s=[Security.Cryptography.SHA256]::Create();try{return [BitConverter]::ToString($s.ComputeHash([Text.UTF8Encoding]::new($false,$true).GetBytes($text))).Replace('-','').ToLowerInvariant()}finally{$s.Dispose()}}
$f=Bound 'good' 2 1
$staleArchive=Join-Path $f.RuntimeDirectory 'stale-n.ctv6archive'
[IO.File]::Copy($f.ArchivePath,$staleArchive)
$newRefId=[guid]::NewGuid().ToString('D')
AddRefToArchive $f.ArchivePath $newRefId
$planDoc=New-Object Xml.XmlDocument;$planDoc.PreserveWhitespace=$true;$planDoc.Load($f.PlanFile)
$cpSnap=New-Object Xml.XmlDocument;$cpSnap.PreserveWhitespace=$true;$cpSnap.LoadXml($planDoc.SelectSingleNode('/writePlan/before/CitaviExchangeData').OuterXml)
$newRefEl=$cpSnap.CreateElement('Reference');$newRefEl.SetAttribute('id',$newRefId);[void]$cpSnap.SelectSingleNode('/CitaviExchangeData/References').AppendChild($newRefEl)
$cpDirectFile=Join-Path $f.RuntimeDirectory 'checkpoint-direct.xml';$cpSnap.Save($cpDirectFile)
$resDirect=& $helper @f -CheckpointSnapshotFile $cpDirectFile
$evDirect=New-Object Xml.XmlDocument;$evDirect.Load($f.ReportPath)
Check ($resDirect.state -ceq 'test-plan-archive-verified' -and $resDirect.referenceCount -eq 3 -and $resDirect.attachmentCount -eq 1 -and $evDirect.DocumentElement.GetAttribute('snapshotSha256') -ceq (ShaText $cpSnap.DocumentElement.OuterXml) -and $evDirect.SelectNodes('/archiveEvidence/references/reference').Count -eq 3) 'P1-A CheckpointSnapshotFile direct CitaviExchangeData verifies N+1 archive and hashes post-apply snapshot'
$cpPlanDoc=New-Object Xml.XmlDocument;$cpPlanDoc.PreserveWhitespace=$true;$cpPlanDoc.LoadXml('<comparisonPlan/>')
$cpPlanDoc.DocumentElement.SetAttribute('id','cp-plan-1')
$cpPlanDoc.DocumentElement.SetAttribute('projectKey',$planDoc.DocumentElement.GetAttribute('projectKey'))
$cpPlanDoc.DocumentElement.SetAttribute('projectPath',$planDoc.DocumentElement.GetAttribute('projectPath'))
[void]$cpPlanDoc.DocumentElement.AppendChild($cpPlanDoc.ImportNode($cpSnap.DocumentElement,$true))
$cpPlanFile=Join-Path $f.RuntimeDirectory 'checkpoint-plan.xml';$cpPlanDoc.Save($cpPlanFile)
$f2=@{};foreach($k in $f.Keys){$f2[$k]=$f[$k]};$f2.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-cp-plan.xml'
$resPlan=& $helper @f2 -CheckpointSnapshotFile $cpPlanFile
$evPlan=New-Object Xml.XmlDocument;$evPlan.Load($f2.ReportPath)
Check ($resPlan.state -ceq 'test-plan-archive-verified' -and $resPlan.referenceCount -eq 3 -and $evPlan.DocumentElement.GetAttribute('snapshotSha256') -ceq (ShaText $cpPlanDoc.SelectSingleNode('/comparisonPlan/CitaviExchangeData').OuterXml)) 'P1-A CheckpointSnapshotFile comparisonPlan verifies N+1 archive'
$fStale=@{};foreach($k in $f.Keys){$fStale[$k]=$f[$k]};$fStale.ArchivePath=$staleArchive;$fStale.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-stale.xml'
Reject {& $helper @fStale -CheckpointSnapshotFile $cpDirectFile} 'P1-A rejects stale N archive against N+1 CheckpointSnapshotFile'
Check (!(Test-Path -LiteralPath $fStale.ReportPath)) 'P1-A stale N archive creates no proof'
$cpNoConn=New-Object Xml.XmlDocument;$cpNoConn.PreserveWhitespace=$true;$cpNoConn.LoadXml($cpSnap.OuterXml);$cpNoConn.DocumentElement.RemoveAttribute('ConnectionIdentifier')
$cpNoConnFile=Join-Path $f.RuntimeDirectory 'checkpoint-noconn.xml';$cpNoConn.Save($cpNoConnFile)
$fNoConn=@{};foreach($k in $f.Keys){$fNoConn[$k]=$f[$k]};$fNoConn.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-noconn.xml'
$resNoConn=& $helper @fNoConn -CheckpointSnapshotFile $cpNoConnFile
Check ($resNoConn.state -ceq 'test-plan-archive-verified' -and $resNoConn.referenceCount -eq 3) 'P1-A CheckpointSnapshotFile accepts omitted ConnectionIdentifier'
$cpWrongConn=New-Object Xml.XmlDocument;$cpWrongConn.PreserveWhitespace=$true;$cpWrongConn.LoadXml($cpSnap.OuterXml);$cpWrongConn.DocumentElement.SetAttribute('ConnectionIdentifier',('z'*31))
$cpWrongConnFile=Join-Path $f.RuntimeDirectory 'checkpoint-wrongconn.xml';$cpWrongConn.Save($cpWrongConnFile)
$fWrongConn=@{};foreach($k in $f.Keys){$fWrongConn[$k]=$f[$k]};$fWrongConn.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-wrongconn.xml'
Reject {& $helper @fWrongConn -CheckpointSnapshotFile $cpWrongConnFile} 'P1-A rejects CheckpointSnapshotFile with foreign ConnectionIdentifier'
$cpWrongKey=New-Object Xml.XmlDocument;$cpWrongKey.PreserveWhitespace=$true;$cpWrongKey.LoadXml($cpPlanDoc.OuterXml);$cpWrongKey.DocumentElement.SetAttribute('projectKey','foreign-key')
$cpWrongKeyFile=Join-Path $f.RuntimeDirectory 'checkpoint-wrongkey.xml';$cpWrongKey.Save($cpWrongKeyFile)
$fWrongKey=@{};foreach($k in $f.Keys){$fWrongKey[$k]=$f[$k]};$fWrongKey.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-wrongkey.xml'
Reject {& $helper @fWrongKey -CheckpointSnapshotFile $cpWrongKeyFile} 'P1-A rejects comparisonPlan with foreign projectKey'
$cpDtdFile=Join-Path $f.RuntimeDirectory 'checkpoint-dtd.xml';[IO.File]::WriteAllText($cpDtdFile,'<!DOCTYPE CitaviExchangeData [<!ENTITY a "1">]><CitaviExchangeData/>',[Text.UTF8Encoding]::new($false))
$fDtd=@{};foreach($k in $f.Keys){$fDtd[$k]=$f[$k]};$fDtd.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-dtd.xml'
Reject {& $helper @fDtd -CheckpointSnapshotFile $cpDtdFile} 'P1-A rejects DTD in CheckpointSnapshotFile'
$rc5PlanDoc=New-Object Xml.XmlDocument;$rc5PlanDoc.PreserveWhitespace=$true;$rc5PlanDoc.Load($f.PlanFile)
$rc5PlanDoc.DocumentElement.SetAttribute('version','10.0-rc5')
$rc5PlanFile=Join-Path $f.RuntimeDirectory 'plan-rc5.xml';$rc5PlanDoc.Save($rc5PlanFile)
$fRc5Pre=@{};foreach($k in $f.Keys){$fRc5Pre[$k]=$f[$k]};$fRc5Pre.ArchivePath=$staleArchive;$fRc5Pre.PlanFile=$rc5PlanFile;$fRc5Pre.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc5-pre.xml'
Reject {& $helper @fRc5Pre} 'RC7 rejects 10.0-rc5 plan without CheckpointSnapshotFile'
$fRc5Post=@{};foreach($k in $f.Keys){$fRc5Post[$k]=$f[$k]};$fRc5Post.PlanFile=$rc5PlanFile;$fRc5Post.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc5-post.xml'
$resRc5Post=& $helper @fRc5Post -CheckpointSnapshotFile $cpDirectFile
Check ($resRc5Post.state -ceq 'test-plan-archive-verified' -and $resRc5Post.referenceCount -eq 3) 'RC7 accepts pending 10.0-rc5 plan with CheckpointSnapshotFile for post-apply save archive'
$rc6PlanDoc=New-Object Xml.XmlDocument;$rc6PlanDoc.PreserveWhitespace=$true;$rc6PlanDoc.Load($f.PlanFile)
$rc6PlanDoc.DocumentElement.SetAttribute('version','10.0-rc6')
$rc6PlanFile=Join-Path $f.RuntimeDirectory 'plan-rc6.xml';$rc6PlanDoc.Save($rc6PlanFile)
$fRc6Pre=@{};foreach($k in $f.Keys){$fRc6Pre[$k]=$f[$k]};$fRc6Pre.ArchivePath=$staleArchive;$fRc6Pre.PlanFile=$rc6PlanFile;$fRc6Pre.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc6-pre.xml'
Reject {& $helper @fRc6Pre} 'RC7 rejects 10.0-rc6 plan without CheckpointSnapshotFile'
$rc6Post=@{};foreach($k in $f.Keys){$rc6Post[$k]=$f[$k]};$rc6Post.PlanFile=$rc6PlanFile;$rc6Post.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc6-post.xml'
$resRc6Post=& $helper @rc6Post -CheckpointSnapshotFile $cpDirectFile
Check ($resRc6Post.state -ceq 'test-plan-archive-verified' -and $resRc6Post.referenceCount -eq 3) 'RC8 accepts pending 10.0-rc6 plan with CheckpointSnapshotFile for post-apply save archive'
$rc7PlanDoc=New-Object Xml.XmlDocument;$rc7PlanDoc.PreserveWhitespace=$true;$rc7PlanDoc.Load($f.PlanFile)
$rc7PlanDoc.DocumentElement.SetAttribute('version','10.0-rc7')
$rc7PlanFile=Join-Path $f.RuntimeDirectory 'plan-rc7.xml';$rc7PlanDoc.Save($rc7PlanFile)
$fRc7Pre=@{};foreach($k in $f.Keys){$fRc7Pre[$k]=$f[$k]};$fRc7Pre.ArchivePath=$staleArchive;$fRc7Pre.PlanFile=$rc7PlanFile;$fRc7Pre.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc7-pre.xml'
Reject {& $helper @fRc7Pre} 'RC8 rejects 10.0-rc7 plan without CheckpointSnapshotFile'
$fRc7Post=@{};foreach($k in $f.Keys){$fRc7Post[$k]=$f[$k]};$fRc7Post.PlanFile=$rc7PlanFile;$fRc7Post.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc7-post.xml'
$resRc7Post=& $helper @fRc7Post -CheckpointSnapshotFile $cpDirectFile
Check ($resRc7Post.state -ceq 'test-plan-archive-verified' -and $resRc7Post.referenceCount -eq 3) 'RC8 accepts pending 10.0-rc7 plan with CheckpointSnapshotFile for post-apply save archive'
$rc8PlanDoc=New-Object Xml.XmlDocument;$rc8PlanDoc.PreserveWhitespace=$true;$rc8PlanDoc.Load($f.PlanFile)
$rc8PlanDoc.DocumentElement.SetAttribute('version','10.0-rc8')
$rc8PlanFile=Join-Path $f.RuntimeDirectory 'plan-rc8.xml';$rc8PlanDoc.Save($rc8PlanFile)
$fRc8Pre=@{};foreach($k in $f.Keys){$fRc8Pre[$k]=$f[$k]};$fRc8Pre.ArchivePath=$staleArchive;$fRc8Pre.PlanFile=$rc8PlanFile;$fRc8Pre.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc8-pre.xml'
Reject {& $helper @fRc8Pre} 'RC9 rejects 10.0-rc8 plan without CheckpointSnapshotFile'
$fRc8Post=@{};foreach($k in $f.Keys){$fRc8Post[$k]=$f[$k]};$fRc8Post.PlanFile=$rc8PlanFile;$fRc8Post.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc8-post.xml'
$resRc8Post=& $helper @fRc8Post -CheckpointSnapshotFile $cpDirectFile
Check ($resRc8Post.state -ceq 'test-plan-archive-verified' -and $resRc8Post.referenceCount -eq 3) 'RC9 accepts pending 10.0-rc8 plan with CheckpointSnapshotFile for post-apply save archive'
$rc9PlanDoc=New-Object Xml.XmlDocument;$rc9PlanDoc.PreserveWhitespace=$true;$rc9PlanDoc.Load($f.PlanFile)
$rc9PlanDoc.DocumentElement.SetAttribute('version','10.0-rc9')
$rc9PlanFile=Join-Path $f.RuntimeDirectory 'plan-rc9.xml';$rc9PlanDoc.Save($rc9PlanFile)
$fRc9Pre=@{};foreach($k in $f.Keys){$fRc9Pre[$k]=$f[$k]};$fRc9Pre.ArchivePath=$staleArchive;$fRc9Pre.PlanFile=$rc9PlanFile;$fRc9Pre.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc9-pre.xml'
Reject {& $helper @fRc9Pre} 'RC10 rejects 10.0-rc9 plan without CheckpointSnapshotFile'
$fRc9Post=@{};foreach($k in $f.Keys){$fRc9Post[$k]=$f[$k]};$fRc9Post.PlanFile=$rc9PlanFile;$fRc9Post.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc9-post.xml'
$resRc9Post=& $helper @fRc9Post -CheckpointSnapshotFile $cpDirectFile
Check ($resRc9Post.state -ceq 'test-plan-archive-verified' -and $resRc9Post.referenceCount -eq 3) 'RC10 accepts pending 10.0-rc9 plan with CheckpointSnapshotFile for post-apply save archive'
$rc10PlanDoc=New-Object Xml.XmlDocument;$rc10PlanDoc.PreserveWhitespace=$true;$rc10PlanDoc.Load($f.PlanFile)
$rc10PlanDoc.DocumentElement.SetAttribute('version','10.0-rc10')
$rc10PlanFile=Join-Path $f.RuntimeDirectory 'plan-rc10.xml';$rc10PlanDoc.Save($rc10PlanFile)
$fRc10Pre=@{};foreach($k in $f.Keys){$fRc10Pre[$k]=$f[$k]};$fRc10Pre.ArchivePath=$staleArchive;$fRc10Pre.PlanFile=$rc10PlanFile;$fRc10Pre.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc10-pre.xml'
Reject {& $helper @fRc10Pre} 'RC11 rejects 10.0-rc10 plan without CheckpointSnapshotFile'
$fRc10Post=@{};foreach($k in $f.Keys){$fRc10Post[$k]=$f[$k]};$fRc10Post.PlanFile=$rc10PlanFile;$fRc10Post.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc10-post.xml'
$resRc10Post=& $helper @fRc10Post -CheckpointSnapshotFile $cpDirectFile
Check ($resRc10Post.state -ceq 'test-plan-archive-verified' -and $resRc10Post.referenceCount -eq 3) 'RC11 accepts pending 10.0-rc10 plan with CheckpointSnapshotFile for post-apply save archive'
$rc11PlanDoc=New-Object Xml.XmlDocument;$rc11PlanDoc.PreserveWhitespace=$true;$rc11PlanDoc.Load($f.PlanFile)
$rc11PlanDoc.DocumentElement.SetAttribute('version','10.0-rc11')
$rc11PlanFile=Join-Path $f.RuntimeDirectory 'plan-rc11.xml';$rc11PlanDoc.Save($rc11PlanFile)
$fRc11Pre=@{};foreach($k in $f.Keys){$fRc11Pre[$k]=$f[$k]};$fRc11Pre.ArchivePath=$staleArchive;$fRc11Pre.PlanFile=$rc11PlanFile;$fRc11Pre.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc11-pre.xml'
Reject {& $helper @fRc11Pre} 'RC12 rejects 10.0-rc11 plan without CheckpointSnapshotFile'
$fRc11Post=@{};foreach($k in $f.Keys){$fRc11Post[$k]=$f[$k]};$fRc11Post.PlanFile=$rc11PlanFile;$fRc11Post.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc11-post.xml'
$resRc11Post=& $helper @fRc11Post -CheckpointSnapshotFile $cpDirectFile
Check ($resRc11Post.state -ceq 'test-plan-archive-verified' -and $resRc11Post.referenceCount -eq 3) 'RC12 accepts pending 10.0-rc11 plan with CheckpointSnapshotFile for post-apply save archive'
$rc12PlanDoc=New-Object Xml.XmlDocument;$rc12PlanDoc.PreserveWhitespace=$true;$rc12PlanDoc.Load($f.PlanFile)
$rc12PlanDoc.DocumentElement.SetAttribute('version','10.0-rc12')
$rc12PlanFile=Join-Path $f.RuntimeDirectory 'plan-rc12.xml';$rc12PlanDoc.Save($rc12PlanFile)
$fRc12Pre=@{};foreach($k in $f.Keys){$fRc12Pre[$k]=$f[$k]};$fRc12Pre.ArchivePath=$staleArchive;$fRc12Pre.PlanFile=$rc12PlanFile;$fRc12Pre.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc12-pre.xml'
Reject {& $helper @fRc12Pre} 'RC13 rejects 10.0-rc12 plan without CheckpointSnapshotFile'
$fRc12Post=@{};foreach($k in $f.Keys){$fRc12Post[$k]=$f[$k]};$fRc12Post.PlanFile=$rc12PlanFile;$fRc12Post.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc12-post.xml'
$resRc12Post=& $helper @fRc12Post -CheckpointSnapshotFile $cpDirectFile
Check ($resRc12Post.state -ceq 'test-plan-archive-verified' -and $resRc12Post.referenceCount -eq 3) 'RC13 accepts pending 10.0-rc12 plan with CheckpointSnapshotFile for post-apply save archive'
$rc13PlanDoc=New-Object Xml.XmlDocument;$rc13PlanDoc.PreserveWhitespace=$true;$rc13PlanDoc.Load($f.PlanFile)
$rc13PlanDoc.DocumentElement.SetAttribute('version','10.0-rc13')
$rc13PlanFile=Join-Path $f.RuntimeDirectory 'plan-rc13.xml';$rc13PlanDoc.Save($rc13PlanFile)
$fRc13Pre=@{};foreach($k in $f.Keys){$fRc13Pre[$k]=$f[$k]};$fRc13Pre.ArchivePath=$staleArchive;$fRc13Pre.PlanFile=$rc13PlanFile;$fRc13Pre.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc13-pre.xml'
Reject {& $helper @fRc13Pre} 'RC14 rejects 10.0-rc13 plan without CheckpointSnapshotFile'
$fRc13Post=@{};foreach($k in $f.Keys){$fRc13Post[$k]=$f[$k]};$fRc13Post.PlanFile=$rc13PlanFile;$fRc13Post.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc13-post.xml'
$resRc13Post=& $helper @fRc13Post -CheckpointSnapshotFile $cpDirectFile
Check ($resRc13Post.state -ceq 'test-plan-archive-verified' -and $resRc13Post.referenceCount -eq 3) 'RC14 accepts pending 10.0-rc13 plan with CheckpointSnapshotFile for post-apply save archive'
$rc14PlanDoc=New-Object Xml.XmlDocument;$rc14PlanDoc.PreserveWhitespace=$true;$rc14PlanDoc.Load($f.PlanFile)
$rc14PlanDoc.DocumentElement.SetAttribute('version','10.0-rc14')
$rc14PlanFile=Join-Path $f.RuntimeDirectory 'plan-rc14.xml';$rc14PlanDoc.Save($rc14PlanFile)
$fRc14Pre=@{};foreach($k in $f.Keys){$fRc14Pre[$k]=$f[$k]};$fRc14Pre.ArchivePath=$staleArchive;$fRc14Pre.PlanFile=$rc14PlanFile;$fRc14Pre.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc14-pre.xml'
Reject {& $helper @fRc14Pre} 'RC15 rejects 10.0-rc14 plan without CheckpointSnapshotFile'
$fRc14Post=@{};foreach($k in $f.Keys){$fRc14Post[$k]=$f[$k]};$fRc14Post.PlanFile=$rc14PlanFile;$fRc14Post.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc14-post.xml'
$resRc14Post=& $helper @fRc14Post -CheckpointSnapshotFile $cpDirectFile
Check ($resRc14Post.state -ceq 'test-plan-archive-verified' -and $resRc14Post.referenceCount -eq 3) 'RC15 accepts pending 10.0-rc14 plan with CheckpointSnapshotFile for post-apply save archive'
$rc15PlanDoc=New-Object Xml.XmlDocument;$rc15PlanDoc.PreserveWhitespace=$true;$rc15PlanDoc.Load($f.PlanFile)
$rc15PlanDoc.DocumentElement.SetAttribute('version','10.0-rc15')
$rc15PlanFile=Join-Path $f.RuntimeDirectory 'plan-rc15.xml';$rc15PlanDoc.Save($rc15PlanFile)
$fRc15Pre=@{};foreach($k in $f.Keys){$fRc15Pre[$k]=$f[$k]};$fRc15Pre.ArchivePath=$staleArchive;$fRc15Pre.PlanFile=$rc15PlanFile;$fRc15Pre.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc15-pre.xml'
Reject {& $helper @fRc15Pre} 'RC16 rejects 10.0-rc15 plan without CheckpointSnapshotFile'
$fRc15Post=@{};foreach($k in $f.Keys){$fRc15Post[$k]=$f[$k]};$fRc15Post.PlanFile=$rc15PlanFile;$fRc15Post.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc15-post.xml'
$resRc15Post=& $helper @fRc15Post -CheckpointSnapshotFile $cpDirectFile
Check ($resRc15Post.state -ceq 'test-plan-archive-verified' -and $resRc15Post.referenceCount -eq 3) 'RC16 accepts pending 10.0-rc15 plan with CheckpointSnapshotFile for post-apply save archive'
$rc16PlanDoc=New-Object Xml.XmlDocument;$rc16PlanDoc.PreserveWhitespace=$true;$rc16PlanDoc.Load($f.PlanFile)
$rc16PlanDoc.DocumentElement.SetAttribute('version','10.0-rc16')
$rc16PlanFile=Join-Path $f.RuntimeDirectory 'plan-rc16.xml';$rc16PlanDoc.Save($rc16PlanFile)
$fRc16Pre=@{};foreach($k in $f.Keys){$fRc16Pre[$k]=$f[$k]};$fRc16Pre.ArchivePath=$staleArchive;$fRc16Pre.PlanFile=$rc16PlanFile;$fRc16Pre.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc16-pre.xml'
Reject {& $helper @fRc16Pre} 'RC17 rejects 10.0-rc16 plan without CheckpointSnapshotFile'
$fRc16Post=@{};foreach($k in $f.Keys){$fRc16Post[$k]=$f[$k]};$fRc16Post.PlanFile=$rc16PlanFile;$fRc16Post.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc16-post.xml'
$resRc16Post=& $helper @fRc16Post -CheckpointSnapshotFile $cpDirectFile
Check ($resRc16Post.state -ceq 'test-plan-archive-verified' -and $resRc16Post.referenceCount -eq 3) 'RC17 accepts pending 10.0-rc16 plan with CheckpointSnapshotFile for post-apply save archive'
$rc17PlanDoc=New-Object Xml.XmlDocument;$rc17PlanDoc.PreserveWhitespace=$true;$rc17PlanDoc.Load($f.PlanFile)
$rc17PlanDoc.DocumentElement.SetAttribute('version','10.0-rc17')
$rc17PlanFile=Join-Path $f.RuntimeDirectory 'plan-rc17.xml';$rc17PlanDoc.Save($rc17PlanFile)
$fRc17Pre=@{};foreach($k in $f.Keys){$fRc17Pre[$k]=$f[$k]};$fRc17Pre.ArchivePath=$staleArchive;$fRc17Pre.PlanFile=$rc17PlanFile;$fRc17Pre.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc17-pre.xml'
Reject {& $helper @fRc17Pre} 'RC18 rejects 10.0-rc17 plan without CheckpointSnapshotFile'
$fRc17Post=@{};foreach($k in $f.Keys){$fRc17Post[$k]=$f[$k]};$fRc17Post.PlanFile=$rc17PlanFile;$fRc17Post.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc17-post.xml'
$resRc17Post=& $helper @fRc17Post -CheckpointSnapshotFile $cpDirectFile
Check ($resRc17Post.state -ceq 'test-plan-archive-verified' -and $resRc17Post.referenceCount -eq 3) 'RC18 accepts pending 10.0-rc17 plan with CheckpointSnapshotFile for post-apply save archive'
$rc18PlanDoc=New-Object Xml.XmlDocument;$rc18PlanDoc.PreserveWhitespace=$true;$rc18PlanDoc.Load($f.PlanFile)
$rc18PlanDoc.DocumentElement.SetAttribute('version','10.0-rc18')
$rc18PlanFile=Join-Path $f.RuntimeDirectory 'plan-rc18.xml';$rc18PlanDoc.Save($rc18PlanFile)
$fRc18Pre=@{};foreach($k in $f.Keys){$fRc18Pre[$k]=$f[$k]};$fRc18Pre.ArchivePath=$staleArchive;$fRc18Pre.PlanFile=$rc18PlanFile;$fRc18Pre.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc18-pre.xml'
Reject {& $helper @fRc18Pre} 'RC19 rejects 10.0-rc18 plan without CheckpointSnapshotFile'
$fRc18Post=@{};foreach($k in $f.Keys){$fRc18Post[$k]=$f[$k]};$fRc18Post.PlanFile=$rc18PlanFile;$fRc18Post.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc18-post.xml'
$resRc18Post=& $helper @fRc18Post -CheckpointSnapshotFile $cpDirectFile
Check ($resRc18Post.state -ceq 'test-plan-archive-verified' -and $resRc18Post.referenceCount -eq 3) 'RC19 accepts pending 10.0-rc18 plan with CheckpointSnapshotFile for post-apply save archive'
$rc19PlanDoc=New-Object Xml.XmlDocument;$rc19PlanDoc.PreserveWhitespace=$true;$rc19PlanDoc.Load($f.PlanFile)
$rc19PlanDoc.DocumentElement.SetAttribute('version','10.0-rc19')
$rc19PlanFile=Join-Path $f.RuntimeDirectory 'plan-rc19.xml';$rc19PlanDoc.Save($rc19PlanFile)
$fRc19Pre=@{};foreach($k in $f.Keys){$fRc19Pre[$k]=$f[$k]};$fRc19Pre.ArchivePath=$staleArchive;$fRc19Pre.PlanFile=$rc19PlanFile;$fRc19Pre.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc19-pre.xml'
Reject {& $helper @fRc19Pre} 'RC20 rejects 10.0-rc19 plan without CheckpointSnapshotFile'
$fRc19Post=@{};foreach($k in $f.Keys){$fRc19Post[$k]=$f[$k]};$fRc19Post.PlanFile=$rc19PlanFile;$fRc19Post.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc19-post.xml'
$resRc19Post=& $helper @fRc19Post -CheckpointSnapshotFile $cpDirectFile
Check ($resRc19Post.state -ceq 'test-plan-archive-verified' -and $resRc19Post.referenceCount -eq 3) 'RC20 accepts pending 10.0-rc19 plan with CheckpointSnapshotFile for post-apply save archive'
# RC22: Pending 10.0-rc21 plan upgrade check + strict attachment/type5/ReferenceType/ReferenceReference hardening
$rc21PlanDoc=New-Object Xml.XmlDocument;$rc21PlanDoc.PreserveWhitespace=$true;$rc21PlanDoc.Load($f.PlanFile)
$rc21PlanDoc.DocumentElement.SetAttribute('version','10.0-rc21')
$rc21PlanFile=Join-Path $f.RuntimeDirectory 'plan-rc21.xml';$rc21PlanDoc.Save($rc21PlanFile)
$fRc21Pre=@{};foreach($k in $f.Keys){$fRc21Pre[$k]=$f[$k]};$fRc21Pre.ArchivePath=$staleArchive;$fRc21Pre.PlanFile=$rc21PlanFile;$fRc21Pre.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc21-pre.xml'
Reject {& $helper @fRc21Pre} 'RC22 rejects 10.0-rc21 plan without CheckpointSnapshotFile'
$fRc21Post=@{};foreach($k in $f.Keys){$fRc21Post[$k]=$f[$k]};$fRc21Post.PlanFile=$rc21PlanFile;$fRc21Post.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc21-post.xml'
$resRc21Post=& $helper @fRc21Post -CheckpointSnapshotFile $cpDirectFile
Check ($resRc21Post.state -ceq 'test-plan-archive-verified' -and $resRc21Post.referenceCount -eq 3) 'RC22 accepts pending 10.0-rc21 plan with CheckpointSnapshotFile for post-apply save archive'

# RC22-1: Uncached cloud attachment (no CacheFilePath) MUST be rejected fail-closed!
$fUnc=Bound 'good' 2 1
$zip=[IO.Compression.ZipFile]::Open($fUnc.ArchivePath,[IO.Compression.ZipArchiveMode]::Update)
try{$ee=$zip.CreateEntry('Citavi Attachments/book2.epub');$os=$ee.Open();try{$b=[byte[]](0x50,0x4B,0x03,0x04,0x14,0x00,0x00,0x00);$os.Write($b,0,$b.Length)}finally{$os.Dispose()}}finally{$zip.Dispose()}
$planDoc=New-Object Xml.XmlDocument;$planDoc.PreserveWhitespace=$true;$planDoc.Load($fUnc.PlanFile)
$ref0=$planDoc.SelectSingleNode('/writePlan/before/CitaviExchangeData/References/Reference[1]').GetAttribute('id')
$uncachedId=[guid]::NewGuid().ToString('D')
$snapUncached=ConvertTo-Json -Compress @{LinkedResourceType=2;UriString=$uncachedId;LinkedResourceStatus=8}
$dbUncached=ConvertTo-Json -Compress @{LinkedResourceType=1;UriString='book2.epub';LinkedResourceStatus=8}
AddNonFileLocations $fUnc @(@{id=$uncachedId;ref=$ref0;address=$snapUncached}) @(@{id=$uncachedId;ref=$ref0;address=$dbUncached})
Reject {& $helper @fUnc} 'RC22 rejects uncached cloud attachment without local CacheFilePath fail-closed'

# RC22-2: Cached .epub with real PK\x03\x04 magic bytes + Covers/ subdir accepted; fake magic bytes & .exe rejected!
$fReal=Bound 'good' 2 1
$cloud='h'+('8'*30)
$epubId=[guid]::NewGuid().ToString('D')
$epubCache=Join-Path $fReal.RuntimeDirectory ("ProjectCache\$cloud\Citavi Attachments\$epubId.epub")
$epubBytes=[byte[]](0x50,0x4B,0x03,0x04,0x14,0x00,0x00,0x00,0x65,0x70,0x75,0x62)
[IO.File]::WriteAllBytes($epubCache,$epubBytes)
$zip=[IO.Compression.ZipFile]::Open($fReal.ArchivePath,[IO.Compression.ZipArchiveMode]::Update)
try{
 $ce=$zip.CreateEntry('Citavi Attachments/Covers/cover1.jpg');$os=$ce.Open();try{$b=[Text.Encoding]::ASCII.GetBytes('FAKEJPG');$os.Write($b,0,$b.Length)}finally{$os.Dispose()}
 $ee=$zip.CreateEntry('Citavi Attachments/book2.epub');$os=$ee.Open();try{$os.Write($epubBytes,0,$epubBytes.Length)}finally{$os.Dispose()}
}finally{$zip.Dispose()}
$planDoc=New-Object Xml.XmlDocument;$planDoc.PreserveWhitespace=$true;$planDoc.Load($fReal.PlanFile)
$ref0=$planDoc.SelectSingleNode('/writePlan/before/CitaviExchangeData/References/Reference[1]').GetAttribute('id')
$snapEpub=ConvertTo-Json -Compress @{LinkedResourceType=2;UriString=$epubId;CacheFilePath=$epubCache;LinkedResourceStatus=8}
$dbEpub=ConvertTo-Json -Compress @{LinkedResourceType=1;UriString='book2.epub';CacheFilePath=$epubCache;LinkedResourceStatus=8}
AddNonFileLocations $fReal @(@{id=$epubId;ref=$ref0;address=$snapEpub}) @(@{id=$epubId;ref=$ref0;address=$dbEpub})
$resReal=& $helper @fReal
Check ($resReal.state -ceq 'test-plan-archive-verified' -and $resReal.referenceCount -eq 2 -and $resReal.attachmentCount -eq 2) 'RC22 verifies Covers/ subdir and cached .epub with valid ZIP magic bytes and SHA-256'

$fFakeMagic=Bound 'good' 2 1
$fakeId=[guid]::NewGuid().ToString('D')
$fakeCache=Join-Path $fFakeMagic.RuntimeDirectory ("ProjectCache\$cloud\Citavi Attachments\$fakeId.epub")
$fakeBytes=[Text.Encoding]::ASCII.GetBytes('FAKEEPUB')
[IO.File]::WriteAllBytes($fakeCache,$fakeBytes)
$zip=[IO.Compression.ZipFile]::Open($fFakeMagic.ArchivePath,[IO.Compression.ZipArchiveMode]::Update)
try{$ee=$zip.CreateEntry('Citavi Attachments/fake.epub');$os=$ee.Open();try{$os.Write($fakeBytes,0,$fakeBytes.Length)}finally{$os.Dispose()}}finally{$zip.Dispose()}
$planDoc=New-Object Xml.XmlDocument;$planDoc.PreserveWhitespace=$true;$planDoc.Load($fFakeMagic.PlanFile)
$ref0=$planDoc.SelectSingleNode('/writePlan/before/CitaviExchangeData/References/Reference[1]').GetAttribute('id')
AddNonFileLocations $fFakeMagic @(@{id=$fakeId;ref=$ref0;address=(ConvertTo-Json -Compress @{LinkedResourceType=2;UriString=$fakeId;CacheFilePath=$fakeCache})}) @(@{id=$fakeId;ref=$ref0;address=(ConvertTo-Json -Compress @{LinkedResourceType=1;UriString='fake.epub';CacheFilePath=$fakeCache})})
Reject {& $helper @fFakeMagic} 'RC22 rejects cached .epub with invalid magic bytes (FAKEEPUB)'

$fBadExt=Bound 'good' 2 1
$exeId=[guid]::NewGuid().ToString('D')
$exeCache=Join-Path $fBadExt.RuntimeDirectory ("ProjectCache\$cloud\Citavi Attachments\$exeId.exe")
[IO.File]::WriteAllBytes($exeCache,$epubBytes)
$zip=[IO.Compression.ZipFile]::Open($fBadExt.ArchivePath,[IO.Compression.ZipArchiveMode]::Update)
try{$ee=$zip.CreateEntry('Citavi Attachments/bad.exe');$os=$ee.Open();try{$os.Write($epubBytes,0,$epubBytes.Length)}finally{$os.Dispose()}}finally{$zip.Dispose()}
$planDoc=New-Object Xml.XmlDocument;$planDoc.PreserveWhitespace=$true;$planDoc.Load($fBadExt.PlanFile)
$ref0=$planDoc.SelectSingleNode('/writePlan/before/CitaviExchangeData/References/Reference[1]').GetAttribute('id')
AddNonFileLocations $fBadExt @(@{id=$exeId;ref=$ref0;address=(ConvertTo-Json -Compress @{LinkedResourceType=2;UriString=$exeId;CacheFilePath=$exeCache})}) @(@{id=$exeId;ref=$ref0;address=(ConvertTo-Json -Compress @{LinkedResourceType=1;UriString='bad.exe';CacheFilePath=$exeCache})})
Reject {& $helper @fBadExt} 'RC22 rejects disallowed attachment extension .exe'

$fBadSub=Bound 'good' 2 1
$zip=[IO.Compression.ZipFile]::Open($fBadSub.ArchivePath,[IO.Compression.ZipArchiveMode]::Update)
try{$be=$zip.CreateEntry('Citavi Attachments/EvilSub/extra.pdf');$os=$be.Open();try{$b=[Text.Encoding]::ASCII.GetBytes('%PDF-1.4');$os.Write($b,0,$b.Length)}finally{$os.Dispose()}}finally{$zip.Dispose()}
Reject {& $helper @fBadSub} 'unexpected subdirectory under Citavi Attachments rejected'

# RC22-3: LinkedResourceType=5 URL/DOI + Remote Attachments verified 1:1 (missing/wrong URL/wrong ReferenceID rejected!)
$fRem=Bound 'good' 2 1
$planDoc=New-Object Xml.XmlDocument;$planDoc.PreserveWhitespace=$true;$planDoc.Load($fRem.PlanFile)
$ref0=$planDoc.SelectSingleNode('/writePlan/before/CitaviExchangeData/References/Reference[1]').GetAttribute('id')
$ref1=$planDoc.SelectSingleNode('/writePlan/before/CitaviExchangeData/References/Reference[2]').GetAttribute('id')
$remId=[guid]::NewGuid().ToString('D')
$remAddr=ConvertTo-Json -Compress @{LinkedResourceType=5;UriString='https://example.org/doc.pdf';CacheFilePath="C:\Temp\ProjectCache\$cloud\Remote Attachments\$remId.pdf"}
AddNonFileLocations $fRem @(@{id=$remId;ref=$ref0;address=$remAddr}) @(@{id=$remId;ref=$ref0;address=$remAddr})
$resRem=& $helper @fRem
Check ($resRem.state -ceq 'test-plan-archive-verified' -and $resRem.attachmentCount -eq 1) 'LinkedResourceType=5 with project-bound Remote Attachments preview cache accepted when matched 1:1'

$fRemMiss=Bound 'good' 2 1
$planDoc=New-Object Xml.XmlDocument;$planDoc.PreserveWhitespace=$true;$planDoc.Load($fRemMiss.PlanFile)
$ref0=$planDoc.SelectSingleNode('/writePlan/before/CitaviExchangeData/References/Reference[1]').GetAttribute('id')
$remId2=[guid]::NewGuid().ToString('D')
$remAddr2=ConvertTo-Json -Compress @{LinkedResourceType=5;UriString='https://example.org/doc.pdf';CacheFilePath="C:\Temp\ProjectCache\$cloud\Remote Attachments\$remId2.pdf"}
AddNonFileLocations $fRemMiss @(@{id=$remId2;ref=$ref0;address=$remAddr2}) @()
Reject {& $helper @fRemMiss} 'RC22 rejects missing LinkedResourceType=5 URL in archive SQLite'

$fRemUri=Bound 'good' 2 1
$planDoc=New-Object Xml.XmlDocument;$planDoc.PreserveWhitespace=$true;$planDoc.Load($fRemUri.PlanFile)
$ref0=$planDoc.SelectSingleNode('/writePlan/before/CitaviExchangeData/References/Reference[1]').GetAttribute('id')
$remId3=[guid]::NewGuid().ToString('D')
$remAddrSnap=ConvertTo-Json -Compress @{LinkedResourceType=5;UriString='https://example.org/original.pdf'}
$remAddrDb=ConvertTo-Json -Compress @{LinkedResourceType=5;UriString='https://example.org/tampered.pdf'}
AddNonFileLocations $fRemUri @(@{id=$remId3;ref=$ref0;address=$remAddrSnap}) @(@{id=$remId3;ref=$ref0;address=$remAddrDb})
Reject {& $helper @fRemUri} 'RC22 rejects altered UriString on LinkedResourceType=5 in archive SQLite'

$fRemRef=Bound 'good' 2 1
$planDoc=New-Object Xml.XmlDocument;$planDoc.PreserveWhitespace=$true;$planDoc.Load($fRemRef.PlanFile)
$ref0=$planDoc.SelectSingleNode('/writePlan/before/CitaviExchangeData/References/Reference[1]').GetAttribute('id')
$ref1=$planDoc.SelectSingleNode('/writePlan/before/CitaviExchangeData/References/Reference[2]').GetAttribute('id')
$remId4=[guid]::NewGuid().ToString('D')
AddNonFileLocations $fRemRef @(@{id=$remId4;ref=$ref0;address=$remAddrSnap}) @(@{id=$remId4;ref=$ref1;address=$remAddrSnap})
Reject {& $helper @fRemRef} 'RC22 rejects remapped ReferenceID on LinkedResourceType=5 in archive SQLite'

# RC22-4: ReferenceType & ReferenceReference SQLite match verified (stale types or parent-child links rejected!)
function SetupRefTypesAndLinks([hashtable]$bound,[string]$snapType0,[string]$snapType1,[string]$dbType0,[string]$dbType1,[bool]$snapLinked,[bool]$dbLinked){
 $pd=New-Object Xml.XmlDocument;$pd.PreserveWhitespace=$true;$pd.Load($bound.PlanFile)
 $r0=$pd.SelectSingleNode('/writePlan/before/CitaviExchangeData/References/Reference[1]')
 $r1=$pd.SelectSingleNode('/writePlan/before/CitaviExchangeData/References/Reference[2]')
 $id0=$r0.GetAttribute('id');$id1=$r1.GetAttribute('id')
 $rt0=$pd.CreateElement('ReferenceType');$rt0.InnerText=$snapType0;[void]$r0.AppendChild($rt0)
 $rt1=$pd.CreateElement('ReferenceType');$rt1.InnerText=$snapType1;[void]$r1.AppendChild($rt1)
 if($snapLinked){
  $rrs=$pd.CreateElement('ReferenceReferences');$o=$pd.CreateElement('OnetoN');$o.InnerText="$id0;$id1";[void]$rrs.AppendChild($o)
  [void]$pd.SelectSingleNode('/writePlan/before/CitaviExchangeData').AppendChild($rrs)
 }
 $pd.Save($bound.PlanFile)
 $tmpDir=Join-Path (Split-Path $bound.ArchivePath -Parent) ('rtdb-'+[guid]::NewGuid().ToString('N').Substring(0,6));[void][IO.Directory]::CreateDirectory($tmpDir)
 $dbPath=Join-Path $tmpDir 'synthetic.ctv6'
 $zip=[IO.Compression.ZipFile]::Open($bound.ArchivePath,[IO.Compression.ZipArchiveMode]::Update)
 try{
  $dbEntry=$zip.GetEntry('synthetic.ctv6')
  [IO.Compression.ZipFileExtensions]::ExtractToFile($dbEntry,$dbPath,$true)
  $conn=New-Object System.Data.SQLite.SQLiteConnection(('Data Source='+$dbPath+';Pooling=False'))
  $conn.Open()
  try{
   Sql $conn 'ALTER TABLE Reference ADD COLUMN ReferenceType TEXT;'
   Sql $conn 'UPDATE Reference SET ReferenceType=@rt WHERE ID=@id;' @{rt=$dbType0;id=[guid]$id0}
   Sql $conn 'UPDATE Reference SET ReferenceType=@rt WHERE ID=@id;' @{rt=$dbType1;id=[guid]$id1}
   Sql $conn 'CREATE TABLE ReferenceReference (ParentReferenceID GUID, ChildReferenceID GUID);'
   if($dbLinked){Sql $conn 'INSERT INTO ReferenceReference (ParentReferenceID,ChildReferenceID) VALUES (@p,@c);' @{p=[guid]$id0;c=[guid]$id1}}
  }finally{$conn.Dispose()}
  $dbEntry.Delete();$newEntry=$zip.CreateEntry('synthetic.ctv6')
  $out=$newEntry.Open();try{$bytes=[IO.File]::ReadAllBytes($dbPath);$out.Write($bytes,0,$bytes.Length)}finally{$out.Dispose()}
 }finally{$zip.Dispose()}
}
$fRtOk=Bound 'good' 2 1
SetupRefTypesAndLinks $fRtOk 'BookEdited' 'Contribution' 'BookEdited' 'Contribution' $true $true
$resRtOk=& $helper @fRtOk
Check ($resRtOk.state -ceq 'test-plan-archive-verified') 'RC22 verifies matching ReferenceType and ReferenceReference in archive SQLite'

$fRtBad=Bound 'good' 2 1
SetupRefTypesAndLinks $fRtBad 'LegalCommentary' 'ContributionInLegalCommentary' 'BookEdited' 'Contribution' $true $true
Reject {& $helper @fRtBad} 'RC22 rejects archive with matching IDs but stale ReferenceType'

$fLinkBad=Bound 'good' 2 1
SetupRefTypesAndLinks $fLinkBad 'BookEdited' 'Contribution' 'BookEdited' 'Contribution' $true $false
Reject {& $helper @fLinkBad} 'RC22 rejects archive with missing ReferenceReference parent-child link'

# RC23-1: Pending 10.0-rc22 plan upgrade check
$rc22PlanDoc=New-Object Xml.XmlDocument;$rc22PlanDoc.PreserveWhitespace=$true;$rc22PlanDoc.Load($f.PlanFile)
$rc22PlanDoc.DocumentElement.SetAttribute('version','10.0-rc22')
$rc22PlanFile=Join-Path $f.RuntimeDirectory 'plan-rc22.xml';$rc22PlanDoc.Save($rc22PlanFile)
$fRc22Pre=@{};foreach($k in $f.Keys){$fRc22Pre[$k]=$f[$k]};$fRc22Pre.ArchivePath=$staleArchive;$fRc22Pre.PlanFile=$rc22PlanFile;$fRc22Pre.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc22-pre.xml'
Reject {& $helper @fRc22Pre} 'RC23 rejects 10.0-rc22 plan without CheckpointSnapshotFile'
$fRc22Post=@{};foreach($k in $f.Keys){$fRc22Post[$k]=$f[$k]};$fRc22Post.PlanFile=$rc22PlanFile;$fRc22Post.ReportPath=Join-Path $f.RuntimeDirectory 'evidence-rc22-post.xml'
$resRc22Post=& $helper @fRc22Post -CheckpointSnapshotFile $cpDirectFile
Check ($resRc22Post.state -ceq 'test-plan-archive-verified' -and $resRc22Post.referenceCount -eq 3) 'RC23 accepts pending 10.0-rc22 plan with CheckpointSnapshotFile for post-apply save archive'

# RC23-2: RAM-only plan (sdkSaveDuringApply="false", e.g. convert-commentary) verifies pre-mutation archive against plan/before while binding evidence to converted CheckpointSnapshotFile!
$fRamOk=Bound 'good' 2 1
SetupRefTypesAndLinks $fRamOk 'BookEdited' 'Contribution' 'BookEdited' 'Contribution' $true $true
$pdRam=New-Object Xml.XmlDocument;$pdRam.PreserveWhitespace=$true;$pdRam.Load($fRamOk.PlanFile)
$pdRam.DocumentElement.SetAttribute('sdkSaveDuringApply','false')
$pdRam.Save($fRamOk.PlanFile)
$cpRamDoc=New-Object Xml.XmlDocument;$cpRamDoc.PreserveWhitespace=$true
[void]$cpRamDoc.AppendChild($cpRamDoc.ImportNode($pdRam.SelectSingleNode('/writePlan/before/CitaviExchangeData'),$true))
$cpRamDoc.SelectSingleNode('/CitaviExchangeData/References/Reference[1]/ReferenceType').InnerText='LegalCommentary'
$cpRamDoc.SelectSingleNode('/CitaviExchangeData/References/Reference[2]/ReferenceType').InnerText='ContributionInLegalCommentary'
$cpRamFile=Join-Path $fRamOk.RuntimeDirectory 'ram-checkpoint.xml';$cpRamDoc.Save($cpRamFile)
$resRamOk=& $helper @fRamOk -CheckpointSnapshotFile $cpRamFile
$ramEv=New-Object Xml.XmlDocument;$ramEv.Load($fRamOk.ReportPath)
$shaObj=[Security.Cryptography.SHA256]::Create()
$expectedCpHash=[BitConverter]::ToString($shaObj.ComputeHash([Text.UTF8Encoding]::new($false,$true).GetBytes($cpRamDoc.DocumentElement.OuterXml))).Replace('-','').ToLowerInvariant()
$shaObj.Dispose()
Check ($resRamOk.state -ceq 'test-plan-archive-verified' -and $ramEv.DocumentElement.GetAttribute('snapshotSha256') -ceq $expectedCpHash) 'RC23 verifies pre-mutation archive for sdkSaveDuringApply=false plan while binding evidence to converted CheckpointSnapshotFile'

$fRamBad=Bound 'good' 2 1
SetupRefTypesAndLinks $fRamBad 'BookEdited' 'Contribution' 'CollectedWorks' 'Contribution' $true $true
$pdRamBad=New-Object Xml.XmlDocument;$pdRamBad.PreserveWhitespace=$true;$pdRamBad.Load($fRamBad.PlanFile)
$pdRamBad.DocumentElement.SetAttribute('sdkSaveDuringApply','false')
$pdRamBad.Save($fRamBad.PlanFile)
$cpRamBadDoc=New-Object Xml.XmlDocument;$cpRamBadDoc.PreserveWhitespace=$true
[void]$cpRamBadDoc.AppendChild($cpRamBadDoc.ImportNode($pdRamBad.SelectSingleNode('/writePlan/before/CitaviExchangeData'),$true))
$cpRamBadDoc.SelectSingleNode('/CitaviExchangeData/References/Reference[1]/ReferenceType').InnerText='LegalCommentary'
$cpRamBadFile=Join-Path $fRamBad.RuntimeDirectory 'ram-bad-checkpoint.xml';$cpRamBadDoc.Save($cpRamBadFile)
Reject {& $helper @fRamBad -CheckpointSnapshotFile $cpRamBadFile} 'RC23 rejects mismatched pre-mutation archive (CollectedWorks vs BookEdited) even on sdkSaveDuringApply=false save'

# RC23-3: Mismatched extension between local cache (.epub) and archive URI (.zip) rejected even with identical bytes!
$fExtMis=Bound 'good' 2 1
$extMisId=[guid]::NewGuid().ToString('D')
$extMisCache=Join-Path $fExtMis.RuntimeDirectory ("ProjectCache\$cloud\Citavi Attachments\$extMisId.epub")
[IO.File]::WriteAllBytes($extMisCache,$epubBytes)
$zip=[IO.Compression.ZipFile]::Open($fExtMis.ArchivePath,[IO.Compression.ZipArchiveMode]::Update)
try{$ee=$zip.CreateEntry('Citavi Attachments/mismatch.zip');$os=$ee.Open();try{$os.Write($epubBytes,0,$epubBytes.Length)}finally{$os.Dispose()}}finally{$zip.Dispose()}
$planDoc=New-Object Xml.XmlDocument;$planDoc.PreserveWhitespace=$true;$planDoc.Load($fExtMis.PlanFile)
$ref0=$planDoc.SelectSingleNode('/writePlan/before/CitaviExchangeData/References/Reference[1]').GetAttribute('id')
AddNonFileLocations $fExtMis @(@{id=$extMisId;ref=$ref0;address=(ConvertTo-Json -Compress @{LinkedResourceType=2;UriString=$extMisId;CacheFilePath=$extMisCache})}) @(@{id=$extMisId;ref=$ref0;address=(ConvertTo-Json -Compress @{LinkedResourceType=1;UriString='mismatch.zip';CacheFilePath=$extMisCache})})
Reject {& $helper @fExtMis} 'RC23 rejects cache-vs-archive extension mismatch (.epub vs .zip) despite identical bytes'
# P2-3 (10.1-rc3): Exact 24h boundary (age == 86400s rejected, age == 86399s accepted)
$f24Eq=Bound 'good' 2 1
$zip=[IO.Compression.ZipFile]::Open($f24Eq.ArchivePath,[IO.Compression.ZipArchiveMode]::Update)
try{$entry=$zip.GetEntry('ArchiveInfo.json');$entry.Delete();$entry=$zip.CreateEntry('ArchiveInfo.json');$writer=New-Object IO.StreamWriter($entry.Open());try{$writer.Write((ConvertTo-Json -Compress @{OriginalProjectName='CitaviBridgeTest-Matrix';ArchiveDateTime=$f24Eq.Now.AddHours(-24).ToString('o')}))}finally{$writer.Dispose()}}finally{$zip.Dispose()}
Reject {& $helper @f24Eq} 'P2-3 exact 24h archive rejected (strictly < 24h)'
$f24Ok=Bound 'good' 2 1
$zip=[IO.Compression.ZipFile]::Open($f24Ok.ArchivePath,[IO.Compression.ZipArchiveMode]::Update)
try{$entry=$zip.GetEntry('ArchiveInfo.json');$entry.Delete();$entry=$zip.CreateEntry('ArchiveInfo.json');$writer=New-Object IO.StreamWriter($entry.Open());try{$writer.Write((ConvertTo-Json -Compress @{OriginalProjectName='CitaviBridgeTest-Matrix';ArchiveDateTime=$f24Ok.Now.AddSeconds(-86399).ToString('o')}))}finally{$writer.Dispose()}}finally{$zip.Dispose()}
$res24Ok=& $helper @f24Ok
Check ($res24Ok.state -ceq 'test-plan-archive-verified') 'P2-3 23h59m59s archive accepted (< 24h)'
'RESULT '+$script:n+' C5 real archive-proof checks; synthetic ZIP/SQLite/cache only, no Citavi project opened'
