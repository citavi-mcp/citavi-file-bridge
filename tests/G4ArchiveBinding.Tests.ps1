[CmdletBinding()]
param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
if($PSVersionTable.PSEdition -ne 'Desktop'){throw 'Windows PowerShell 5.1 required.'}
if(Test-Path -LiteralPath $TestDirectory){throw 'New isolated test directory required.'};[void][IO.Directory]::CreateDirectory($TestDirectory)
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'));$helper=Join-Path $repo 'scripts\G4-Archivbindung.ps1'
$bin=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Citavi 7\bin'
[void][Reflection.Assembly]::LoadFrom((Join-Path $bin 'System.Data.SQLite.dll'));Add-Type -AssemblyName System.IO.Compression
$script:n=0;$script:fixtureIndex=0
function Check([bool]$Value,[string]$Label){if(!$Value){throw ('FAIL '+$Label)};$script:n++;'PASS G4 archive binding '+$Label}
function Reject([scriptblock]$Action,[string]$Label){$failed=$false;try{& $Action|Out-Null}catch{$failed=$true};Check $failed $Label}
function FileHash([string]$Path){return (Get-FileHash -LiteralPath $Path).Hash}
function Sql($Connection,[string]$Text,[hashtable]$Values=@{}){
 $cmd=$Connection.CreateCommand();$cmd.CommandText=$Text
 foreach($key in $Values.Keys){$param=$cmd.CreateParameter();$param.ParameterName=$key;$param.Value=$Values[$key];[void]$cmd.Parameters.Add($param)}
 try{[void]$cmd.ExecuteNonQuery()}finally{$cmd.Dispose()}
}
function Fixture([string]$Mode='good',[int]$ReferenceCount=59,[int]$PdfCount=9){
 $script:fixtureIndex++;$folder=Join-Path $TestDirectory ('f'+$script:fixtureIndex);[void][IO.Directory]::CreateDirectory($folder)
 $cloud='h'+('8'*30);$foreign='j'+('9'*30);$cacheDir=Join-Path $folder ('ProjectCache\'+$cloud+'\Citavi Attachments');[void][IO.Directory]::CreateDirectory($cacheDir)
 $db=Join-Path $folder 'synthetic.ctv6';$connection=New-Object System.Data.SQLite.SQLiteConnection(('Data Source='+$db+';Pooling=False'))
 $connection.Open()
 $snapshot=New-Object Xml.XmlDocument;$snapshot.LoadXml('<CitaviExchangeData><References/><Locations/></CitaviExchangeData>');$snapshot.DocumentElement.SetAttribute('ConnectionIdentifier',$(if($Mode -eq 'wrong-snapshot-cloud'){$foreign}else{$cloud}))
 $refs=@();$files=@();$now=[DateTimeOffset]::UtcNow
 try{
  Sql $connection 'BEGIN TRANSACTION'
  Sql $connection 'CREATE TABLE Reference (ID GUID PRIMARY KEY, Title TEXT); CREATE TABLE Location (ID GUID PRIMARY KEY, ReferenceID GUID, Address TEXT);'
  for($i=0;$i -lt $ReferenceCount;$i++){
   $id=[guid]::NewGuid();$refs+=@($id);$row=$snapshot.CreateElement('Reference');$row.SetAttribute('id',$id.ToString('D'));[void]$snapshot.DocumentElement.SelectSingleNode('References').AppendChild($row)
   $dbId=if($Mode -eq 'foreign-reference-id' -and $i -eq 58){[guid]::NewGuid()}else{$id}
   Sql $connection 'INSERT INTO Reference (ID,Title) VALUES (@id,@title);' @{id=$dbId;title=('Synthetic '+$i)}
  }
  for($i=0;$i -lt $PdfCount;$i++){
   $id=[guid]::NewGuid();$ref=$refs[$i];$cache=Join-Path $cacheDir ($id.ToString('D')+'.pdf');$bytes=[Text.Encoding]::ASCII.GetBytes('%PDF-1.4 SYNTHETIC HASH FIXTURE '+$i);[IO.File]::WriteAllBytes($cache,$bytes)
   $uri='CloudUpload_'+$id.ToString('N')+'.pdf';$files+=@{name=('Citavi Attachments/'+$uri);bytes=$bytes;cache=$cache}
   $row=$snapshot.CreateElement('Location');$row.SetAttribute('id',$id.ToString('D'));$r=$snapshot.CreateElement('ReferenceID');$r.InnerText=$ref.ToString('D');[void]$row.AppendChild($r);$a=$snapshot.CreateElement('Address');$a.InnerText=ConvertTo-Json -Compress @{LinkedResourceType=2;UriString=$id.ToString('D');CacheFilePath=$cache};[void]$row.AppendChild($a);[void]$snapshot.DocumentElement.SelectSingleNode('Locations').AppendChild($row)
   $dbCache=if($Mode -eq 'foreign-cache-cloud' -and $i -eq 8){$cache.Replace($cloud,$foreign)}else{$cache}
   $dbRef=if($Mode -eq 'wrong-location-reference' -and $i -eq 8){$refs[40]}else{$ref}
   $dbUri=if($Mode -eq 'duplicate-location-file' -and $i -eq 8){[IO.Path]::GetFileName($files[0].name)}else{$uri}
   $address=ConvertTo-Json -Compress @{LinkedResourceType=1;UriString=$dbUri;CacheFilePath=$dbCache}
   Sql $connection 'INSERT INTO Location (ID,ReferenceID,Address) VALUES (@id,@ref,@address);' @{id=$id;ref=$dbRef;address=$address}
  }
  Sql $connection 'COMMIT'
 }finally{$connection.Dispose()}
 $snapPath=Join-Path $folder 'baseline.xml';[IO.File]::WriteAllText($snapPath,$snapshot.OuterXml,[Text.UTF8Encoding]::new($true))
 $archive=Join-Path $folder 'G4-Start.ctv6archive';$stream=[IO.File]::Open($archive,[IO.FileMode]::CreateNew,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None);$zip=New-Object IO.Compression.ZipArchive($stream,[IO.Compression.ZipArchiveMode]::Create,$true)
 try{
  $entry=$zip.CreateEntry('synthetic.ctv6');$out=$entry.Open();try{$dbBytes=[IO.File]::ReadAllBytes($db);$out.Write($dbBytes,0,$dbBytes.Length)}finally{$out.Dispose()}
  if($Mode -ne 'missing-archive-info'){
   $date=if($Mode -eq 'old-created-time'){$now.AddHours(-3)}elseif($Mode -eq 'future-created-time'){$now.AddMinutes(1)}else{$now.AddMinutes(-1)}
   $info=ConvertTo-Json -Compress @{OriginalProjectName=$(if($Mode -eq 'foreign-project-name'){'Other Synthetic Matrix'}else{'CitaviBridgeTest-Matrix'});ArchiveDateTime=$date.ToString('o')}
   $entry=$zip.CreateEntry('ArchiveInfo.json');$out=$entry.Open();try{$bytes=[Text.UTF8Encoding]::new($false).GetBytes($info);$out.Write($bytes,0,$bytes.Length)}finally{$out.Dispose()}
  }
  foreach($file in $files){if($Mode -eq 'missing-pdf' -and $file.name -ceq $files[8].name){continue};$entry=$zip.CreateEntry($file.name);$out=$entry.Open();try{$out.Write($file.bytes,0,$file.bytes.Length)}finally{$out.Dispose()}}
 }finally{$zip.Dispose();$stream.Dispose()}
 if($Mode -eq 'changed-cache-pdf'){[IO.File]::AppendAllText($files[8].cache,'CHANGED')}
 $arguments=@{ArchivePath=$archive;SnapshotPath=$snapPath;ProjectName='CitaviBridgeTest-Matrix';CloudProjectId=$cloud;Now=$now;CitaviBin=$bin};if($ReferenceCount -ne 59 -or $PdfCount -ne 9){$arguments.ExpectedReferenceCount=$ReferenceCount;$arguments.ExpectedPdfCount=$PdfCount};return $arguments
}
$f=Fixture;$archiveBefore=FileHash $f.ArchivePath;$snapshotBefore=FileHash $f.SnapshotPath
$result=& $helper @f
Check ($result.bindingVerified -and $result.referenceIdsVerified -and $result.attachmentMappingVerified) 'real SQLite archive binds exact project reference IDs and PDF mappings'
Check ($result.referenceCount -eq 59 -and $result.locationCount -eq 9 -and $result.attachments.Count -eq 9) 'exact 59 titles and nine verified archived PDFs'
Check ($result.databaseOpenedReadOnly -and !$result.projectOpened) 'only bounded extracted SQLite database opened readonly without SDK project'
Check ($result.cloudIdEvidenceBasis -ceq 'all-location-cache-paths-and-exact-reference-ids' -and !$result.metadataCloudIdAvailable) 'cloud identity evidence basis is explicit and does not invent archive metadata'
Check ((FileHash $f.ArchivePath) -ceq $archiveBefore -and (FileHash $f.SnapshotPath) -ceq $snapshotBefore) 'archive and snapshot bytes are unchanged'
foreach($mode in @('foreign-project-name','wrong-snapshot-cloud','foreign-reference-id','foreign-cache-cloud','wrong-location-reference','duplicate-location-file','old-created-time','future-created-time','missing-archive-info','missing-pdf','changed-cache-pdf')){
 $f=Fixture $mode
 Reject {& $helper @f} ($mode+' rejected despite fresh filesystem timestamp')
}
$f=Fixture 'good' 61 11;$archiveBefore=FileHash $f.ArchivePath;$snapshotBefore=FileHash $f.SnapshotPath
$result=& $helper @f
Check ($result.bindingVerified -and $result.referenceCount -eq 61 -and $result.locationCount -eq 11 -and $result.attachments.Count -eq 11 -and $result.databaseOpenedReadOnly -and !$result.projectOpened) 'explicit single-upload profile binds all61 titles and11 PDF locations readonly'
Check ((FileHash $f.ArchivePath) -ceq $archiveBefore -and (FileHash $f.SnapshotPath) -ceq $snapshotBefore) 'single-upload archive and snapshot bytes remain unchanged'
$f.Remove('ExpectedReferenceCount');$f.Remove('ExpectedPdfCount')
Reject {& $helper @f} 'default profile still rejects61 titles and11 PDFs'
$f=Fixture;$f.ExpectedReferenceCount=61;$f.ExpectedPdfCount=11
Reject {& $helper @f} 'single-upload profile rejects old59 and9 fixture'
$f=Fixture;$f.ExpectedReferenceCount=61;$f.ExpectedPdfCount=9
Reject {& $helper @f} 'mixed profile61 and9 rejected'
$f=Fixture 'foreign-reference-id' 61 11
Reject {& $helper @f} 'single-upload profile still rejects foreign archive title identity'
'RESULT '+$script:n+' G4 archive-binding checks passed; synthetic SQLite/ZIP/files only, no Citavi project opened'
