[CmdletBinding()]
param(
 [Parameter(Mandatory)][string]$ArchivePath,
 [Parameter(Mandatory)][string]$SnapshotPath,
 [Parameter(Mandatory)][string]$ProjectName,
 [Parameter(Mandatory)][string]$CloudProjectId,
 [ValidateSet(59,61)][int]$ExpectedReferenceCount=59,
 [ValidateSet(9,11)][int]$ExpectedPdfCount=9,
 [string]$CitaviBin,
 [DateTimeOffset]$Now=[DateTimeOffset]::UtcNow
)
$ErrorActionPreference='Stop'
if(($ExpectedReferenceCount -eq 59 -and $ExpectedPdfCount -ne 9) -or ($ExpectedReferenceCount -eq 61 -and $ExpectedPdfCount -ne 11)){throw 'Nur die gebundenen Matrixprofile59/9 oder61/11 sind zulaessig.'}
if($ProjectName -cne 'CitaviBridgeTest-Matrix' -or $CloudProjectId -cnotmatch '\A[a-z][a-z0-9]{30,60}\z'){throw 'Archivbindung nur fuer die exakt konfigurierte synthetische Cloud-Matrix.'}
function G4BindingHash([string]$Path){return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()}
function G4BindingGuid($Value){
 if($Value -is [byte[]]){if($Value.Length -ne 16){throw 'Ungueltige archivierte GUID.'};return [guid]::new($Value).ToString('D')}
 $parsed=[guid]::Empty
 if($Value -is [DBNull] -or ![guid]::TryParse([string]$Value,[ref]$parsed) -or $parsed -eq [guid]::Empty){throw 'Ungueltige oder leere Titel-/Location-ID.'}
 return $parsed.ToString('D')
}
function G4BindingAddress([string]$Json){
 if($Json.Length -gt 65536){throw 'Zu grosse PDF-Adresse.'};$a=ConvertFrom-Json $Json
 if($a.CacheFilePath -isnot [string] -or $a.UriString -isnot [string]){throw 'Unvollstaendige PDF-Adresse.'}
 return $a
}
function G4BindingCachePath([string]$Path,[string]$Cloud){
 $normalized=$Path;while($normalized.Contains('\\')){$normalized=$normalized.Replace('\\','\')}
 if($normalized -notmatch '(?i)[\\/]ProjectCache[\\/]([a-z][a-z0-9]{30,60})[\\/]Citavi Attachments[\\/]' -or $Matches[1] -cne $Cloud -or [IO.Path]::GetExtension($normalized) -ine '.pdf'){throw 'Archiv-/Snapshot-PDF ist nicht an den erwarteten Cloud-Cache gebunden.'}
 return [IO.Path]::GetFullPath($normalized)
}
function G4BindingReadXml([string]$Path){
 if(!(Test-Path -LiteralPath $Path -PathType Leaf) -or (Get-Item -LiteralPath $Path).Length -gt 67108864){throw 'Gebundener Snapshot fehlt oder ist zu gross.'}
 $settings=New-Object Xml.XmlReaderSettings;$settings.DtdProcessing=[Xml.DtdProcessing]::Prohibit;$settings.XmlResolver=$null;$settings.MaxCharactersInDocument=67108864
 $reader=[Xml.XmlReader]::Create($Path,$settings)
 try{$d=New-Object Xml.XmlDocument;$d.XmlResolver=$null;$d.Load($reader);return ,$d}finally{$reader.Dispose()}
}
$archive=[IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ArchivePath))
$snapshot=[IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($SnapshotPath))
if(!(Test-Path -LiteralPath $archive -PathType Leaf)){throw 'Archiv fehlt.'}
$archiveGuard=[IO.File]::Open($archive,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
$snapshotGuard=$null;$zip=$null;$connection=$null;$temporary=$null;$database=$null
try{
 $snapshotGuard=[IO.File]::Open($snapshot,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
 $archiveHash=G4BindingHash $archive;$snapshotHash=G4BindingHash $snapshot
 $checked=& (Join-Path $PSScriptRoot 'Sicherung-pruefen.ps1') -ArchivePath $archive
 if(!$checked.crcVerified -or !$checked.sqliteHeaderVerified -or $checked.archiveSha256 -cne $archiveHash -or $checked.attachmentCount -ne $ExpectedPdfCount){throw 'Archivintegritaet oder profilgebundene Anhangzahl nicht bestaetigt.'}
 $doc=G4BindingReadXml $snapshot
 if($doc.DocumentElement.get_Name() -cne 'CitaviExchangeData' -or $doc.DocumentElement.NamespaceURI -or $doc.DocumentElement.GetAttribute('ConnectionIdentifier') -cne $CloudProjectId){throw 'Snapshot gehoert nicht zur erwarteten Cloud-Matrix.'}
 $expectedRefs=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
 foreach($node in $doc.SelectNodes('/CitaviExchangeData/References/Reference')){if(!$expectedRefs.Add((G4BindingGuid $node.GetAttribute('id')))){throw 'Doppelte Snapshot-Titel-ID.'}}
 if($expectedRefs.Count -ne $ExpectedReferenceCount){throw 'Archivbindung verlangt exakt die profilgebundene Snapshot-Titelzahl.'}
 $expectedLocations=@{}
 foreach($node in $doc.SelectNodes('/CitaviExchangeData/Locations/Location')){
  $id=G4BindingGuid $node.GetAttribute('id');$ref=G4BindingGuid $node.SelectSingleNode('ReferenceID').InnerText
  if($expectedLocations.ContainsKey($id) -or !$expectedRefs.Contains($ref)){throw 'Doppelte oder fremde Snapshot-PDF-Zuordnung.'}
  $address=G4BindingAddress $node.SelectSingleNode('Address').InnerText
  if($address.LinkedResourceType -ne 2 -or (G4BindingGuid $address.UriString) -cne $id){throw 'Snapshot-PDF ist keine erwartete Cloud-Location.'}
  $cache=G4BindingCachePath $address.CacheFilePath $CloudProjectId
  if(!(Test-Path -LiteralPath $cache -PathType Leaf) -or (Get-Item -LiteralPath $cache).Length -gt 33554432){throw 'Snapshot-Cache-PDF fehlt oder ist zu gross.'}
  $expectedLocations[$id]=@{referenceId=$ref;sha256=(G4BindingHash $cache)}
 }
 if($expectedLocations.Count -ne $ExpectedPdfCount){throw 'Archivbindung verlangt exakt die profilgebundene Snapshot-Locationzahl.'}
 Add-Type -AssemblyName System.IO.Compression
 $archiveGuard.Position=0;$zip=New-Object IO.Compression.ZipArchive($archiveGuard,[IO.Compression.ZipArchiveMode]::Read,$true)
 $infos=@($zip.Entries|Where-Object {$_.FullName.Replace('\','/') -ceq 'ArchiveInfo.json'})
 if($infos.Count -ne 1 -or $infos[0].Length -gt 65536){throw 'Eindeutige begrenzte ArchiveInfo.json fehlt.'}
 $reader=New-Object IO.StreamReader($infos[0].Open(),[Text.UTF8Encoding]::new($false,$true),$true)
 try{$info=ConvertFrom-Json $reader.ReadToEnd()}finally{$reader.Dispose()}
 if($info.OriginalProjectName -cne $ProjectName -or $info.ArchiveDateTime -isnot [string]){throw 'Archivname oder Erstellungszeit gehoeren nicht zur erwarteten Matrix.'}
 $created=[DateTimeOffset]::MinValue
 if(![DateTimeOffset]::TryParse($info.ArchiveDateTime,[Globalization.CultureInfo]::InvariantCulture,[Globalization.DateTimeStyles]::RoundtripKind,[ref]$created)){throw 'Archiv-Erstellungszeit ungueltig.'}
 $created=$created.ToUniversalTime();$age=($Now.ToUniversalTime()-$created).TotalSeconds
 if($age -lt 0 -or $age -gt 7200){throw 'Archiv-Metadatum ist zukuenftig oder aelter als zwei Stunden; mtime allein ist kein Frischebeleg.'}
 $dbEntries=@($zip.Entries|Where-Object {$_.FullName -ceq $checked.database.name})
 if($dbEntries.Count -ne 1 -or $dbEntries[0].Length -gt 33554432){throw 'Archivdatenbank fehlt oder ueberschreitet 32 MiB.'}
 $temporary=Join-Path ([IO.Path]::GetTempPath()) ('citavi-g4-bind-'+[guid]::NewGuid().ToString('N').Substring(0,8));[void][IO.Directory]::CreateDirectory($temporary)
 $database=Join-Path $temporary 'archive.ctv6'
 $input=$dbEntries[0].Open();$output=[IO.File]::Open($database,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
 try{$input.CopyTo($output)}finally{$output.Dispose();$input.Dispose()}
 if((G4BindingHash $database) -cne $checked.database.sha256){throw 'Extrahierte Datenbank stimmt nicht mit dem geprueften Archiv ueberein.'}
 if(!$CitaviBin){$CitaviBin=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Citavi 7\bin'}
 $sqlite=Join-Path $CitaviBin 'System.Data.SQLite.dll';if(!(Test-Path -LiteralPath $sqlite -PathType Leaf)){throw 'Installierte SQLite-Lesebibliothek fehlt.'}
 [void][Reflection.Assembly]::LoadFrom($sqlite)
 $builder=New-Object System.Data.SQLite.SQLiteConnectionStringBuilder;$builder.set_DataSource([string]$database);$builder.set_ReadOnly($true);$builder.set_FailIfMissing($true);$builder.set_Pooling($false);$builder.set_DefaultTimeout(2)
 $connection=[System.Data.SQLite.SQLiteConnection]::new($builder.get_ConnectionString());$connection.Open()
 $query=$connection.CreateCommand();$query.CommandText='PRAGMA query_only=ON;';[void]$query.ExecuteNonQuery();$query.Dispose()
 $query=$connection.CreateCommand();$query.CommandText="SELECT name, sql FROM sqlite_master WHERE type='table' AND name IN ('Reference','Location');";$rows=$query.ExecuteReader();$tables=@{}
 try{while($rows.Read()){$tables[$rows.GetString(0)]=$rows.GetString(1)}}finally{$rows.Dispose();$query.Dispose()}
 if($tables.Count -ne 2 -or $tables.Reference -notmatch '(?i)^CREATE\s+TABLE\s' -or $tables.Location -notmatch '(?i)^CREATE\s+TABLE\s'){throw 'Unbekanntes oder virtuelles Archivschema.'}
 $query=$connection.CreateCommand();$query.CommandText=('SELECT ID FROM Reference LIMIT '+($ExpectedReferenceCount+1)+';');$rows=$query.ExecuteReader();$actualRefs=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
 try{while($rows.Read()){if(!$actualRefs.Add((G4BindingGuid $rows.GetValue(0)))){throw 'Archiv enthaelt doppelte Titel-IDs.'}}}finally{$rows.Dispose();$query.Dispose()}
 if($actualRefs.Count -ne $ExpectedReferenceCount -or !$actualRefs.SetEquals($expectedRefs)){throw 'Archiv-Titel-IDs stimmen nicht exakt mit dem Snapshot ueberein.'}
 $members=@{};foreach($member in $checked.attachments){$members[$member.name]=$member}
 $query=$connection.CreateCommand();$query.CommandText=('SELECT ID, ReferenceID, Address FROM Location LIMIT '+($ExpectedPdfCount+1)+';');$rows=$query.ExecuteReader();$seen=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal);$mapped=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase);$mapping=@()
 try{while($rows.Read()){
  $id=G4BindingGuid $rows.GetValue(0);$ref=G4BindingGuid $rows.GetValue(1)
  if(!$seen.Add($id) -or !$expectedLocations.ContainsKey($id) -or $expectedLocations[$id].referenceId -cne $ref){throw 'Archiv-PDF-ID oder Titelzuordnung stimmt nicht mit dem Snapshot ueberein.'}
  $address=G4BindingAddress $rows.GetString(2);$null=G4BindingCachePath $address.CacheFilePath $CloudProjectId
  if($address.LinkedResourceType -ne 1 -or [IO.Path]::GetFileName($address.UriString) -cne $address.UriString -or [IO.Path]::GetExtension($address.UriString) -ine '.pdf'){throw 'Archiv-PDF-URI ist nicht die erwartete lokale Attachmentdatei.'}
  $memberName='Citavi Attachments/'+$address.UriString
  if(!$members.ContainsKey($memberName) -or !$mapped.Add($memberName) -or $members[$memberName].sha256 -cne $expectedLocations[$id].sha256){throw 'Archiv-PDF fehlt, ist doppelt zugeordnet oder unterscheidet sich vom Snapshot-Cache.'}
  $mapping+=@{locationId=$id;referenceId=$ref;archiveMember=$memberName;sha256=$members[$memberName].sha256}
 }}finally{$rows.Dispose();$query.Dispose()}
 if($seen.Count -ne $ExpectedPdfCount -or $mapped.Count -ne $ExpectedPdfCount){throw 'Nicht alle profilgebundenen Archiv-PDF-Zuordnungen sind belegt.'}
 if((G4BindingHash $archive) -cne $archiveHash -or (G4BindingHash $snapshot) -cne $snapshotHash){throw 'Archiv oder Snapshot waehrend der Bindungspruefung geaendert.'}
 [pscustomobject]@{schema=1;bindingVerified=$true;referenceIdsVerified=$true;attachmentMappingVerified=$true;projectName=$ProjectName;cloudProjectId=$CloudProjectId;cloudIdEvidenceBasis='all-location-cache-paths-and-exact-reference-ids';metadataCloudIdAvailable=$false;archiveSha256=$archiveHash;snapshotSha256=$snapshotHash;archiveCreatedUtc=$created.UtcDateTime.ToString('o');referenceCount=$actualRefs.Count;locationCount=$seen.Count;referenceIds=@($actualRefs|Sort-Object);attachments=$mapping;databaseOpenedReadOnly=$true;projectOpened=$false}
}finally{
 if($connection){$connection.Dispose()};if($zip){$zip.Dispose()};if($snapshotGuard){$snapshotGuard.Dispose()};$archiveGuard.Dispose()
 if($database -and (Test-Path -LiteralPath $database)){[IO.File]::Delete($database)}
 if($temporary -and (Test-Path -LiteralPath $temporary)){try{[IO.Directory]::Delete($temporary,$false)}catch{}}
}
