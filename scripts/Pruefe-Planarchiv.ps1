[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArchivePath,[string]$PlanFile,[Parameter(Mandatory)][string]$RuntimeDirectory,
 [Parameter(Mandatory)][string]$ReportPath,[switch]$ConfirmTestOnly,[switch]$ConfirmOriginalArchiveBinding,[string]$CheckpointSnapshotFile,[string]$SnapshotFile,[string]$ProjectKey,[string]$CitaviBin,[DateTimeOffset]$Now=[DateTimeOffset]::UtcNow)
$ErrorActionPreference='Stop'
if($PSVersionTable.PSEdition -eq 'Core'){throw 'Nur unter Windows PowerShell5.1.'}
if($ConfirmTestOnly -and $ConfirmOriginalArchiveBinding){throw 'Test- und Original-Archivbindung schliessen sich gegenseitig aus.'}
if(!$ConfirmTestOnly -and !$ConfirmOriginalArchiveBinding){throw 'Explizite Archivbindungs-Bestaetigung (-ConfirmTestOnly oder -ConfirmOriginalArchiveBinding) erforderlich.'}
$hasPlanFile=![string]::IsNullOrWhiteSpace($PlanFile)
$hasSnapshotFile=![string]::IsNullOrWhiteSpace($SnapshotFile)
if($hasPlanFile -eq $hasSnapshotFile){throw 'Genau entweder -PlanFile oder -SnapshotFile erforderlich.'}
if($hasSnapshotFile -and $PSBoundParameters.ContainsKey('CheckpointSnapshotFile')){throw '-SnapshotFile darf nicht mit -CheckpointSnapshotFile kombiniert werden.'}
if($hasSnapshotFile -and [string]::IsNullOrWhiteSpace($ProjectKey)){throw '-SnapshotFile erfordert expliziten -ProjectKey.'}
$runtime=[IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($RuntimeDirectory))
$config=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $runtime 'local-settings.json')))
if($ConfirmTestOnly){
 if($config.projectType -cne 'DesktopCloud' -or $config.mode -cne 'CloudTestWrites' -or $config.cloudWritesEnabled -isnot [bool] -or !$config.cloudWritesEnabled -or ($null -ne $config.cloudOriginalWritesEnabled -and ($config.cloudOriginalWritesEnabled -isnot [bool] -or $config.cloudOriginalWritesEnabled)) -or $config.cloudTestProjectConfirmed -isnot [bool] -or !$config.cloudTestProjectConfirmed -or $config.runtimeDirectory -ine $runtime){throw 'Test-Archivbeleg ausschliesslich fuer gebundenen Cloud-Testmodus.'}
}else{
 if($config.projectType -cne 'DesktopCloud' -or $config.mode -cne 'CloudOriginalWrites' -or $config.cloudOriginalWritesEnabled -isnot [bool] -or !$config.cloudOriginalWritesEnabled -or $config.cloudWritesEnabled -isnot [bool] -or $config.cloudWritesEnabled -or ($null -ne $config.cloudTestProjectConfirmed -and ($config.cloudTestProjectConfirmed -isnot [bool] -or $config.cloudTestProjectConfirmed)) -or $config.runtimeDirectory -ine $runtime){throw 'Original-Archivbeleg ausschliesslich fuer gebundenen Cloud-Originalmodus.'}
}
$cfg=New-Object Xml.XmlReaderSettings;$cfg.DtdProcessing=[Xml.DtdProcessing]::Prohibit;$cfg.XmlResolver=$null;$cfg.MaxCharactersInDocument=67108864
$ProjectName=$config.projectName;$CloudProjectId=$config.cloudProjectId
$useCheckpointSnapshot=$false
if($hasSnapshotFile){
 if($SnapshotFile.StartsWith('\\') -or $SnapshotFile.StartsWith('//')){throw 'SnapshotFile muss ein lokaler Pfad ohne UNC/Datenstrom sein.'}
 $snapPath=[IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($SnapshotFile))
 if($snapPath.Length -lt 3 -or $snapPath.StartsWith('\\') -or $snapPath.Substring(2).Contains(':')){throw 'SnapshotFile muss ein lokaler Pfad ohne UNC/Datenstrom sein.'}
 if(!(Test-Path -LiteralPath $snapPath -PathType Leaf)){throw 'SnapshotFile fehlt.'}
 $sReader=[Xml.XmlReader]::Create($snapPath,$cfg);try{$sDoc=New-Object Xml.XmlDocument;$sDoc.XmlResolver=$null;$sDoc.PreserveWhitespace=$true;$sDoc.Load($sReader)}finally{$sReader.Dispose()}
 $sRoot=$sDoc.DocumentElement
 if($null -eq $sRoot -or $sRoot.get_Name() -cne 'CitaviExchangeData' -or ![string]::IsNullOrEmpty($sRoot.NamespaceURI)){throw 'SnapshotFile muss CitaviExchangeData als Wurzel haben.'}
 $boundProjectKey=$ProjectKey
 $snapshotNode=$sRoot
 $archiveTargetNode=$sRoot
}else{
 $PlanFile=[IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($PlanFile))
 $reader=[Xml.XmlReader]::Create($PlanFile,$cfg);try{$plan=New-Object Xml.XmlDocument;$plan.XmlResolver=$null;$plan.PreserveWhitespace=$true;$plan.Load($reader)}finally{$reader.Dispose()}
 $root=$plan.DocumentElement
 $planVer=$root.GetAttribute('version')
 $planVerOk=$planVer -ceq '10.1-rc15' -or ($PSBoundParameters.ContainsKey('CheckpointSnapshotFile') -and ($planVer -ceq '10.0-rc5' -or $planVer -ceq '10.0-rc6' -or $planVer -ceq '10.0-rc7' -or $planVer -ceq '10.0-rc8' -or $planVer -ceq '10.0-rc9' -or $planVer -ceq '10.0-rc10' -or $planVer -ceq '10.0-rc11' -or $planVer -ceq '10.0-rc12' -or $planVer -ceq '10.0-rc13' -or $planVer -ceq '10.0-rc14' -or $planVer -ceq '10.0-rc15' -or $planVer -ceq '10.0-rc16' -or $planVer -ceq '10.0-rc17' -or $planVer -ceq '10.0-rc18' -or $planVer -ceq '10.0-rc19' -or $planVer -ceq '10.0-rc20' -or $planVer -ceq '10.0-rc21' -or $planVer -ceq '10.0-rc22' -or $planVer -ceq '10.0-rc23' -or $planVer -ceq '10.0-rc24' -or $planVer -ceq '10.0-rc25' -or $planVer -ceq '10.0-rc26' -or $planVer -ceq '10.1-rc1' -or $planVer -ceq '10.1-rc2' -or $planVer -ceq '10.1-rc3' -or $planVer -ceq '10.1-rc4' -or $planVer -ceq '10.1-rc5' -or $planVer -ceq '10.1-rc6' -or $planVer -ceq '10.1-rc7' -or $planVer -ceq '10.1-rc8' -or $planVer -ceq '10.1-rc9' -or $planVer -ceq '10.1-rc10' -or $planVer -ceq '10.1-rc11' -or $planVer -ceq '10.1-rc12' -or $planVer -ceq '10.1-rc13' -or $planVer -ceq '10.1-rc14'))
 if($root.get_Name() -cne 'writePlan' -or !$planVerOk -or $root.GetAttribute('projectPath') -cne $config.projectPath -or $root.GetAttribute('projectName') -cne $config.projectName -or $root.SelectNodes('before/CitaviExchangeData').Count -ne 1){throw 'Planbindung oder Snapshot fehlt.'}
 $boundProjectKey=$root.GetAttribute('projectKey')
 $beforeSnapshotNode=$root.SelectSingleNode('before/CitaviExchangeData')
 $snapshotNode=$beforeSnapshotNode
 $archiveTargetNode=$beforeSnapshotNode
}
if($PSBoundParameters.ContainsKey('CheckpointSnapshotFile')){
 if([string]::IsNullOrWhiteSpace($CheckpointSnapshotFile) -or $CheckpointSnapshotFile.StartsWith('\\') -or $CheckpointSnapshotFile.StartsWith('//')){throw 'CheckpointSnapshotFile muss ein lokaler Pfad ohne UNC/Datenstrom sein.'}
 $cpPath=[IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($CheckpointSnapshotFile))
 if($cpPath.Length -lt 3 -or $cpPath.StartsWith('\\') -or $cpPath.Substring(2).Contains(':')){throw 'CheckpointSnapshotFile muss ein lokaler Pfad ohne UNC/Datenstrom sein.'}
 if(!(Test-Path -LiteralPath $cpPath -PathType Leaf)){throw 'CheckpointSnapshotFile fehlt.'}
 $cpStream=[IO.File]::Open($cpPath,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
 $cpMem=$null
 try{
  if($cpStream.Length -lt 1 -or $cpStream.Length -gt 67108864){throw 'CheckpointSnapshotFile leer oder ueberschreitet 64 MiB.'}
  $cpMem=New-Object IO.MemoryStream
  $cpBuf=New-Object byte[] 65536
  $cpTotal=0L
  while($true){
   $n=$cpStream.Read($cpBuf,0,$cpBuf.Length)
   if($n -le 0){break}
   $cpTotal+=$n
   if($cpTotal -gt 67108864){throw 'CheckpointSnapshotFile ueberschreitet 64 MiB.'}
   $cpMem.Write($cpBuf,0,$n)
  }
  $cpMem.Position=0
  $cpReader=[Xml.XmlReader]::Create($cpMem,$cfg)
  try{$cpDoc=New-Object Xml.XmlDocument;$cpDoc.XmlResolver=$null;$cpDoc.PreserveWhitespace=$true;$cpDoc.Load($cpReader)}finally{$cpReader.Dispose()}
 }finally{
  if($null -ne $cpMem){$cpMem.Dispose()}
  $cpStream.Dispose()
 }
 $cpRoot=$cpDoc.DocumentElement
 if($null -eq $cpRoot -or ![string]::IsNullOrEmpty($cpRoot.NamespaceURI)){throw 'CheckpointSnapshotFile ist ungueltig.'}
 if($cpRoot.get_Name() -ceq 'CitaviExchangeData'){
  $snapshotNode=$cpRoot
 }elseif($cpRoot.get_Name() -ceq 'comparisonPlan'){
  if([string]::IsNullOrWhiteSpace($root.GetAttribute('projectKey')) -or $cpRoot.GetAttribute('projectKey') -cne $root.GetAttribute('projectKey') -or $cpRoot.GetAttribute('projectPath') -cne $config.projectPath -or $cpRoot.SelectNodes('CitaviExchangeData').Count -ne 1){throw 'Checkpoint-ComparisonPlan passt nicht zum gebundenen Projekt oder Snapshot fehlt.'}
  $snapshotNode=$cpRoot.SelectSingleNode('CitaviExchangeData')
  if(![string]::IsNullOrEmpty($snapshotNode.NamespaceURI)){throw 'Checkpoint-Snapshot hat unerwarteten XML-Namespace.'}
 }else{
  throw 'CheckpointSnapshotFile muss CitaviExchangeData oder comparisonPlan als Wurzel haben.'
 }
 if($snapshotNode.HasAttribute('ConnectionIdentifier') -and $snapshotNode.GetAttribute('ConnectionIdentifier') -cne $CloudProjectId){throw 'Checkpoint-Snapshot gehoert nicht zur erwarteten Cloud-ID.'}
 $useCheckpointSnapshot=$true
 # For RAM-only plans (sdkSaveDuringApply="false") with identical reference IDs, Citavi has not saved to Cloud yet,
 # so the pre-save archive reflects plan/before/CitaviExchangeData (pre-mutation types/links) while evidence binds to the checkpoint.
 $beforeIdsCheck=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
 foreach($bn in $beforeSnapshotNode.SelectNodes('References/Reference')){[void]$beforeIdsCheck.Add([string]$bn.GetAttribute('id'))}
 $cpIdsCheck=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
 foreach($cn in $snapshotNode.SelectNodes('References/Reference')){[void]$cpIdsCheck.Add([string]$cn.GetAttribute('id'))}
 if($root.GetAttribute('sdkSaveDuringApply') -ceq 'false' -and $beforeIdsCheck.SetEquals($cpIdsCheck)){
  $archiveTargetNode=$beforeSnapshotNode
 }else{
  $archiveTargetNode=$snapshotNode
 }
}
$ExpectedReferenceCount=$archiveTargetNode.SelectNodes('References/Reference').Count;$totalSnapshotLocations=$archiveTargetNode.SelectNodes('Locations/Location').Count
if($ExpectedReferenceCount -lt 1 -or $ExpectedReferenceCount -gt 100000 -or $totalSnapshotLocations -gt 100000){throw 'Leeres oder zu grosses Projekt fuer eindeutige Archivbindung nicht freigegeben.'}
$report=[IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ReportPath));if(Test-Path -LiteralPath $report){throw 'Archivbeleg darf nicht ersetzt werden.'}
$snapshotTemporary=Join-Path ([IO.Path]::GetTempPath()) ('c5-'+[guid]::NewGuid().ToString('N')+'.xml')
$snapshotDocument=New-Object Xml.XmlDocument;$snapshotDocument.PreserveWhitespace=$true;[void]$snapshotDocument.AppendChild($snapshotDocument.ImportNode($archiveTargetNode,$true))
$snapshotDocument.Save($snapshotTemporary);$SnapshotPath=$snapshotTemporary
try {
$ErrorActionPreference='Stop'
if([string]::IsNullOrWhiteSpace($ProjectName) -or $CloudProjectId -cnotmatch '\A[a-z][a-z0-9]{30,60}\z'){throw 'Archivbindung erfordert expliziten Projektnamen und gueltige Cloud-ID.'}
if($ConfirmTestOnly -and !$ProjectName.StartsWith('CitaviBridgeTest-',[StringComparison]::Ordinal)){throw 'Test-Archivbindung nur fuer die exakt konfigurierte synthetische Cloud-Matrix.'}
if($ConfirmOriginalArchiveBinding -and $config.originalModeMatrixProbe -is [bool] -and $config.originalModeMatrixProbe -and !$ProjectName.StartsWith('CitaviBridgeTest-',[StringComparison]::Ordinal)){throw 'Matrix-Probe-Archivbindung nur fuer CitaviBridgeTest-... .'}
function C5BindingHash([string]$Path){return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()}
function C5BindingGuid($Value){
 if($Value -is [byte[]]){if($Value.Length -ne 16){throw 'Ungueltige archivierte GUID.'};return [guid]::new($Value).ToString('D')}
 $parsed=[guid]::Empty
 if($Value -is [DBNull] -or ![guid]::TryParse([string]$Value,[ref]$parsed) -or $parsed -eq [guid]::Empty){throw 'Ungueltige oder leere Titel-/Location-ID.'}
 return $parsed.ToString('D')
}
function C5BindingParseAddress([string]$Json){
 if($Json.Length -gt 65536){throw 'Zu grosse Location-Adresse.'}
 return (ConvertFrom-Json $Json)
}
function C5BindingCachePath([string]$Path,[string]$Cloud,[string]$SubDir='Citavi Attachments'){
 if([string]::IsNullOrWhiteSpace($Path) -or $Path.StartsWith('\\') -or $Path.StartsWith('//')){throw 'Archiv-/Snapshot-Anhang muss ein lokaler Pfad ohne UNC/Datenstrom sein.'}
 $normalized=$Path;while($normalized.Contains('\\')){$normalized=$normalized.Replace('\\','\')}
 $full=[IO.Path]::GetFullPath($normalized)
 if($full.Length -lt 3 -or $full.StartsWith('\\') -or $full.Substring(2).Contains(':')){throw 'Archiv-/Snapshot-Anhang muss ein lokaler Pfad ohne UNC/Datenstrom sein.'}
 $pattern='(?i)[\\/]ProjectCache[\\/]([a-z][a-z0-9]{30,60})[\\/]'+[regex]::Escape($SubDir)+'[\\/][^\\/]+$'
 if($full -notmatch $pattern -or $Matches[1] -cne $Cloud -or ([IO.Path]::GetExtension($full) -notmatch '(?i)\A\.(pdf|epub|zip)\z')){throw 'Archiv-/Snapshot-Anhang ist nicht an den erwarteten Cloud-Cache oder erlaubte Dateiendung (.pdf/.epub/.zip) gebunden.'}
 return $full
}
function C5BindingCheckMagic([string]$Path){
 $ext=[IO.Path]::GetExtension($Path).ToLowerInvariant()
 $fs=[IO.File]::Open($Path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
 try{
  if($fs.Length -lt 4 -or $fs.Length -gt 268435456){throw 'Snapshot-Cache-Anhang ist leer oder ueberschreitet 256 MiB.'}
  $hdr=New-Object byte[] 5;$read=$fs.Read($hdr,0,5)
  if($ext -ceq '.pdf'){
   if($read -lt 5 -or $hdr[0] -ne 0x25 -or $hdr[1] -ne 0x50 -or $hdr[2] -ne 0x44 -or $hdr[3] -ne 0x46 -or $hdr[4] -ne 0x2D){throw 'Snapshot-Cache-PDF hat keinen gueltigen %PDF--Kopf.'}
  }elseif($ext -ceq '.epub' -or $ext -ceq '.zip'){
   if($read -lt 4 -or $hdr[0] -ne 0x50 -or $hdr[1] -ne 0x4B -or $hdr[2] -ne 0x03 -or $hdr[3] -ne 0x04){throw 'Snapshot-Cache-EPUB/ZIP hat keinen gueltigen ZIP-Kopf.'}
  }else{
   throw 'Unerlaubte Anhang-Endung.'
  }
 }finally{$fs.Dispose()}
}
function C5BindingIsRemotePreviewCache($Address,[string]$Cloud){
 if($null -eq $Address -or !($Address.LinkedResourceType -is [int] -and $Address.LinkedResourceType -eq 5)){return $false}
 if([string]::IsNullOrWhiteSpace([string]$Address.CacheFilePath)){return $true}
 if($Address.CacheFilePath -isnot [string]){return $false}
 try{$null=C5BindingCachePath $Address.CacheFilePath $Cloud 'Remote Attachments';return $true}catch{return $false}
}
function C5BindingReadXml([string]$Path){
 if(!(Test-Path -LiteralPath $Path -PathType Leaf) -or (Get-Item -LiteralPath $Path).Length -gt 67108864){throw 'Gebundener Snapshot fehlt oder ist zu gross.'}
 $settings=New-Object Xml.XmlReaderSettings;$settings.DtdProcessing=[Xml.DtdProcessing]::Prohibit;$settings.XmlResolver=$null;$settings.MaxCharactersInDocument=67108864
 $reader=[Xml.XmlReader]::Create($Path,$settings)
 try{$d=New-Object Xml.XmlDocument;$d.PreserveWhitespace=$true;$d.XmlResolver=$null;$d.Load($reader);return ,$d}finally{$reader.Dispose()}
}
$archive=[IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ArchivePath))
$snapshot=[IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($SnapshotPath))
if(!(Test-Path -LiteralPath $archive -PathType Leaf)){throw 'Archiv fehlt.'}
$archiveGuard=[IO.File]::Open($archive,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
$snapshotGuard=$null;$zip=$null;$connection=$null;$temporary=$null;$database=$null
try{
 $snapshotGuard=[IO.File]::Open($snapshot,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
 $archiveHash=C5BindingHash $archive;$snapshotHash=C5BindingHash $snapshot
 $checked=& (Join-Path $PSScriptRoot 'Sicherung-pruefen.ps1') -ArchivePath $archive
 if(!$checked.crcVerified -or !$checked.sqliteHeaderVerified -or $checked.archiveSha256 -cne $archiveHash){throw 'Archivintegritaet nicht bestaetigt.'}
 $doc=C5BindingReadXml $snapshot
 if($doc.DocumentElement.get_Name() -cne 'CitaviExchangeData' -or $doc.DocumentElement.NamespaceURI -or ((!$useCheckpointSnapshot -or $doc.DocumentElement.HasAttribute('ConnectionIdentifier')) -and $doc.DocumentElement.GetAttribute('ConnectionIdentifier') -cne $CloudProjectId)){throw 'Snapshot gehoert nicht zur erwarteten Cloud-Matrix.'}
 $expectedRefs=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
 $expectedRefTypes=@{}
 foreach($node in $doc.SelectNodes('/CitaviExchangeData/References/Reference')){
  $rid=C5BindingGuid $node.GetAttribute('id')
  if(!$expectedRefs.Add($rid)){throw 'Doppelte Snapshot-Titel-ID.'}
  $rtNodes=$node.SelectNodes('ReferenceType')
  if($rtNodes.Count -gt 1){throw 'Mehrdeutiger ReferenceType im Snapshot.'}
  if($rtNodes.Count -eq 1){$expectedRefTypes[$rid]=[string]$rtNodes[0].InnerText}
 }
 if($expectedRefs.Count -ne $ExpectedReferenceCount){throw 'Archivbindung verlangt exakt die profilgebundene Snapshot-Titelzahl.'}
 if($expectedRefTypes.Count -gt 0 -and $expectedRefTypes.Count -ne $expectedRefs.Count){throw 'Unvollstaendige ReferenceType-Angaben im Snapshot.'}
 $expectedRefLinks=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
 foreach($rrNode in $doc.SelectNodes('/CitaviExchangeData/ReferenceReferences/OnetoN')){
  $parts=([string]$rrNode.InnerText).Split(';')
  if($parts.Length -lt 2){throw 'Ungueltiger ReferenceReferences-Eintrag im Snapshot.'}
  $parentGuid=C5BindingGuid $parts[0]
  if(!$expectedRefs.Contains($parentGuid)){throw 'Fremde Elternwerk-ID in Snapshot ReferenceReferences.'}
  for($pi=1;$pi -lt $parts.Length;$pi++){
   $childGuid=C5BindingGuid $parts[$pi]
   if(!$expectedRefs.Contains($childGuid)){throw 'Fremde Kind-ID in Snapshot ReferenceReferences.'}
   if(!$expectedRefLinks.Add($parentGuid+'|'+$childGuid)){throw 'Doppelte Eltern-Kind-Zuordnung im Snapshot.'}
  }
 }
 $seenSnapshotLocations=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
 $expectedLocations=@{}
 $expectedType5Locations=@{}
 foreach($node in $doc.SelectNodes('/CitaviExchangeData/Locations/Location')){
  $id=C5BindingGuid $node.GetAttribute('id');$refNode=$node.SelectSingleNode('ReferenceID');if(!$refNode){throw 'Fehlende Snapshot-Location-Referenz.'};$ref=C5BindingGuid $refNode.InnerText
  if(!$seenSnapshotLocations.Add($id) -or !$expectedRefs.Contains($ref)){throw 'Doppelte oder fremde Snapshot-Location-Zuordnung.'}
  $addrNode=$node.SelectSingleNode('Address');$addrText=if($addrNode){$addrNode.InnerText}else{''}
  if([string]::IsNullOrWhiteSpace($addrText)){continue}
  $address=C5BindingParseAddress $addrText
  if($address.LinkedResourceType -is [int] -and $address.LinkedResourceType -eq 2){
   if($address.UriString -isnot [string]){throw 'Unvollstaendige Anhangs-Adresse.'}
   if((C5BindingGuid $address.UriString) -cne $id){throw 'Snapshot-Anhang ist keine erwartete Cloud-Location.'}
   if([string]::IsNullOrWhiteSpace([string]$address.CacheFilePath) -or $address.CacheFilePath -isnot [string]){throw 'Ungecachter Cloud-Anhang ohne lokalen CacheFilePath; fuer vollstaendige Inhaltspruefung muessen alle Cloud-Anhaenge in Citavi lokal vorgehalten werden.'}
   $cache=C5BindingCachePath $address.CacheFilePath $CloudProjectId
   if(!(Test-Path -LiteralPath $cache -PathType Leaf)){throw 'Snapshot-Cache-Anhang fehlt lokal.'}
   C5BindingCheckMagic $cache
   $expectedLocations[$id]=@{referenceId=$ref;sha256=(C5BindingHash $cache);ext=[IO.Path]::GetExtension($cache).ToLowerInvariant()}
  }elseif(C5BindingIsRemotePreviewCache $address $CloudProjectId){
   $uriStr=if($null -eq $address.UriString){''}elseif($address.UriString -is [string]){$address.UriString}else{throw 'Ungueltige Typ-5-UriString im Snapshot.'}
   $expectedType5Locations[$id]=@{referenceId=$ref;uriString=$uriStr}
  }elseif(($null -eq $address.LinkedResourceType -or ($address.LinkedResourceType -is [int] -and $address.LinkedResourceType -eq 0)) -and [string]::IsNullOrWhiteSpace([string]$address.CacheFilePath)){
   continue
  }else{
   throw 'Snapshot-Location hat unerwarteten LinkedResourceType oder Dateipfad.'
  }
 }
 $ExpectedPdfCount=$expectedLocations.Count
 $locationAttachments=@()
 foreach($member in $checked.attachments){
  if($member.name -match '(?i)^Citavi Attachments/(Covers|RecycleBin)/'){continue}
  if($member.name -notmatch '(?i)^Citavi Attachments/[^/]+$'){throw ('Unerwarteter Unterpfad in Citavi Attachments: '+$member.name)}
  $locationAttachments+=$member
 }
 if($locationAttachments.Count -ne $ExpectedPdfCount){throw 'Archivintegritaet oder profilgebundene Anhangzahl nicht bestaetigt.'}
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
 if($age -lt 0 -or $age -ge 86400){throw 'Archiv-Metadatum ist zukuenftig oder nicht juenger als 24 Stunden; mtime allein ist kein Frischebeleg.'}
 $dbEntries=@($zip.Entries|Where-Object {$_.FullName -ceq $checked.database.name})
 if($dbEntries.Count -ne 1 -or $dbEntries[0].Length -gt 33554432){throw 'Archivdatenbank fehlt oder ueberschreitet 32 MiB.'}
 $temporary=Join-Path ([IO.Path]::GetTempPath()) ('citavi-c5-bind-'+[guid]::NewGuid().ToString('N').Substring(0,8));[void][IO.Directory]::CreateDirectory($temporary)
 $database=Join-Path $temporary 'archive.ctv6'
 $input=$dbEntries[0].Open();$output=[IO.File]::Open($database,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
 try{$input.CopyTo($output)}finally{$output.Dispose();$input.Dispose()}
 if((C5BindingHash $database) -cne $checked.database.sha256){throw 'Extrahierte Datenbank stimmt nicht mit dem geprueften Archiv ueberein.'}
 if(!$CitaviBin){$CitaviBin=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Citavi 7\bin'}
 $sqlite=Join-Path $CitaviBin 'System.Data.SQLite.dll';if(!(Test-Path -LiteralPath $sqlite -PathType Leaf)){throw 'Installierte SQLite-Lesebibliothek fehlt.'}
 [void][Reflection.Assembly]::LoadFrom($sqlite)
 $builder=New-Object System.Data.SQLite.SQLiteConnectionStringBuilder;$builder.set_DataSource([string]$database);$builder.set_ReadOnly($true);$builder.set_FailIfMissing($true);$builder.set_Pooling($false);$builder.set_DefaultTimeout(2)
 $connection=[System.Data.SQLite.SQLiteConnection]::new($builder.get_ConnectionString());$connection.Open()
 $query=$connection.CreateCommand();$query.CommandText='PRAGMA query_only=ON;';[void]$query.ExecuteNonQuery();$query.Dispose()
 $query=$connection.CreateCommand();$query.CommandText="SELECT name, sql FROM sqlite_master WHERE type='table' AND name IN ('Reference','Location','ReferenceReference');";$rows=$query.ExecuteReader();$tables=@{}
 try{while($rows.Read()){$tables[$rows.GetString(0)]=$rows.GetString(1)}}finally{$rows.Dispose();$query.Dispose()}
 if(!$tables.ContainsKey('Reference') -or !$tables.ContainsKey('Location') -or $tables.Reference -notmatch '(?i)^CREATE\s+TABLE\s' -or $tables.Location -notmatch '(?i)^CREATE\s+TABLE\s'){throw 'Unbekanntes oder virtuelles Archivschema.'}
 if($expectedRefTypes.Count -gt 0){
  $query=$connection.CreateCommand();$query.CommandText='PRAGMA table_info(Reference);';$rows=$query.ExecuteReader();$hasRefTypeCol=$false
  try{while($rows.Read()){if($rows.GetString(1) -ceq 'ReferenceType'){$hasRefTypeCol=$true}}}finally{$rows.Dispose();$query.Dispose()}
  if(!$hasRefTypeCol){throw 'Archiv-Referenztabelle enthaelt keine ReferenceType-Spalte fuer Typabgleich.'}
  $query=$connection.CreateCommand();$query.CommandText=('SELECT ID, ReferenceType FROM Reference LIMIT '+($ExpectedReferenceCount+1)+';');$rows=$query.ExecuteReader();$actualRefs=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
  try{while($rows.Read()){
   $rid=C5BindingGuid $rows.GetValue(0)
   if(!$actualRefs.Add($rid)){throw 'Archiv enthaelt doppelte Titel-IDs.'}
   $rawRt=$rows.GetValue(1);$actualRt=if($rawRt -is [DBNull] -or $null -eq $rawRt){''}else{[string]$rawRt}
   if(!$expectedRefTypes.ContainsKey($rid) -or $expectedRefTypes[$rid] -cne $actualRt){throw ('Archiv-Dokumenttyp weicht vom Snapshot ab fuer Titel '+$rid)}
  }}finally{$rows.Dispose();$query.Dispose()}
 }else{
  $query=$connection.CreateCommand();$query.CommandText=('SELECT ID FROM Reference LIMIT '+($ExpectedReferenceCount+1)+';');$rows=$query.ExecuteReader();$actualRefs=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
  try{while($rows.Read()){if(!$actualRefs.Add((C5BindingGuid $rows.GetValue(0)))){throw 'Archiv enthaelt doppelte Titel-IDs.'}}}finally{$rows.Dispose();$query.Dispose()}
 }
 if($actualRefs.Count -ne $ExpectedReferenceCount -or !$actualRefs.SetEquals($expectedRefs)){throw 'Archiv-Titel-IDs stimmen nicht exakt mit dem Snapshot ueberein.'}
 if($expectedRefLinks.Count -gt 0 -or $tables.ContainsKey('ReferenceReference')){
  if(!$tables.ContainsKey('ReferenceReference') -or $tables.ReferenceReference -notmatch '(?i)^CREATE\s+TABLE\s'){throw 'Archiv-Tabelle ReferenceReference fehlt fuer Eltern-Kind-Abgleich.'}
  $query=$connection.CreateCommand();$query.CommandText='SELECT ParentReferenceID, ChildReferenceID FROM ReferenceReference LIMIT 100001;';$rows=$query.ExecuteReader();$actualRefLinks=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
  try{while($rows.Read()){
   if($actualRefLinks.Count -ge 100000){throw 'Zu viele archivierte Eltern-Kind-Zuordnungen.'}
   $pGuid=C5BindingGuid $rows.GetValue(0);$cGuid=C5BindingGuid $rows.GetValue(1)
   if(!$actualRefs.Contains($pGuid) -or !$actualRefs.Contains($cGuid)){throw 'Fremde Eltern-Kind-Zuordnung im Archiv.'}
   if(!$actualRefLinks.Add($pGuid+'|'+$cGuid)){throw 'Doppelte Eltern-Kind-Zuordnung im Archiv.'}
  }}finally{$rows.Dispose();$query.Dispose()}
  if(!$actualRefLinks.SetEquals($expectedRefLinks)){throw 'Archiv-Eltern-Kind-Zuordnungen stimmen nicht exakt mit dem Snapshot ueberein.'}
 }
 $members=@{};foreach($member in $locationAttachments){$members[$member.name]=$member}
 $query=$connection.CreateCommand();$query.CommandText='SELECT ID, ReferenceID, Address FROM Location LIMIT 100001;';$rows=$query.ExecuteReader();$seenAll=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal);$seen=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal);$seenType5=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal);$mapped=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase);$mapping=@()
 try{while($rows.Read()){
  if($seenAll.Count -ge 100000){throw 'Zu viele archivierte Locations.'}
  $id=C5BindingGuid $rows.GetValue(0);$ref=C5BindingGuid $rows.GetValue(1)
  if(!$seenAll.Add($id) -or !$actualRefs.Contains($ref)){throw 'Doppelte oder fremde Archiv-Location-Zuordnung.'}
  $rawAddr=$rows.GetValue(2);$addrText=if($rawAddr -is [DBNull] -or $null -eq $rawAddr){''}else{[string]$rawAddr}
  if([string]::IsNullOrWhiteSpace($addrText)){
   if($expectedLocations.ContainsKey($id) -or $expectedType5Locations.ContainsKey($id)){throw 'Erwartete Archiv-Location hat keine Adresse.'}
   continue
  }
  $address=C5BindingParseAddress $addrText
  if($address.LinkedResourceType -is [int] -and $address.LinkedResourceType -eq 1){
   if(!$seen.Add($id) -or !$expectedLocations.ContainsKey($id) -or $expectedLocations[$id].referenceId -cne $ref){throw 'Archiv-Anhang-ID oder Titelzuordnung stimmt nicht mit dem Snapshot ueberein.'}
   if($address.UriString -isnot [string] -or [string]::IsNullOrWhiteSpace($address.UriString)){throw 'Unvollstaendige Archiv-Anhangs-Adresse.'}
   if(![string]::IsNullOrWhiteSpace([string]$address.CacheFilePath)){
    if($address.CacheFilePath -isnot [string]){throw 'Unvollstaendige Archiv-Anhangs-Adresse.'}
    $null=C5BindingCachePath $address.CacheFilePath $CloudProjectId
   }
   if([IO.Path]::GetFileName($address.UriString) -cne $address.UriString -or ([IO.Path]::GetExtension($address.UriString) -notmatch '(?i)\A\.(pdf|epub|zip)\z')){throw 'Archiv-Anhang-URI ist keine erwartete lokale Attachmentdatei (.pdf/.epub/.zip).'}
   if([IO.Path]::GetExtension($address.UriString).ToLowerInvariant() -cne $expectedLocations[$id].ext){throw 'Archiv-Anhang-Endung weicht von der lokalen Cache-Endung ab.'}
   $memberName='Citavi Attachments/'+$address.UriString
   if(!$members.ContainsKey($memberName) -or !$mapped.Add($memberName)){throw 'Archiv-Anhang fehlt oder ist doppelt zugeordnet.'}
   if($members[$memberName].sha256 -cne $expectedLocations[$id].sha256){throw 'Archiv-Anhang unterscheidet sich vom Snapshot-Cache.'}
   $mapping+=@{locationId=$id;referenceId=$ref;archiveMember=$memberName;sha256=$members[$memberName].sha256}
  }elseif(C5BindingIsRemotePreviewCache $address $CloudProjectId){
   if($expectedLocations.ContainsKey($id)){throw 'Erwarteter Archiv-Anhang ist kein Dateianhang.'}
   $uriStr=if($null -eq $address.UriString){''}elseif($address.UriString -is [string]){$address.UriString}else{throw 'Ungueltige Typ-5-UriString im Archiv.'}
   if(!$seenType5.Add($id) -or !$expectedType5Locations.ContainsKey($id) -or $expectedType5Locations[$id].referenceId -cne $ref -or $expectedType5Locations[$id].uriString -cne $uriStr){throw 'Archiv-URL-Location (Typ 5) stimmt nicht mit dem Snapshot ueberein.'}
  }elseif(($null -eq $address.LinkedResourceType -or ($address.LinkedResourceType -is [int] -and $address.LinkedResourceType -eq 0)) -and [string]::IsNullOrWhiteSpace([string]$address.CacheFilePath)){
   if($expectedLocations.ContainsKey($id) -or $expectedType5Locations.ContainsKey($id)){throw 'Erwartete Archiv-Location ist kein Dateianhang/URL.'}
   continue
  }else{
   throw 'Archiv-Location hat unerwarteten LinkedResourceType oder Dateipfad.'
  }
 }}finally{$rows.Dispose();$query.Dispose()}
 if($seen.Count -ne $ExpectedPdfCount -or $mapped.Count -ne $ExpectedPdfCount){throw 'Nicht alle profilgebundenen Archiv-PDF-Zuordnungen sind belegt.'}
 if($seenType5.Count -ne $expectedType5Locations.Count){throw 'Nicht alle Typ-5-URL-Locations aus dem Snapshot sind im Archiv vorhanden.'}
 if((C5BindingHash $archive) -cne $archiveHash -or (C5BindingHash $snapshot) -cne $snapshotHash){throw 'Archiv oder Snapshot waehrend der Bindungspruefung geaendert.'}
 $binding=[pscustomobject]@{schema=1;bindingVerified=$true;referenceIdsVerified=$true;attachmentMappingVerified=$true;projectName=$ProjectName;cloudProjectId=$CloudProjectId;cloudIdEvidenceBasis='all-location-cache-paths-and-exact-reference-ids';metadataCloudIdAvailable=$false;archiveSha256=$archiveHash;snapshotSha256=$snapshotHash;archiveCreatedUtc=$created.UtcDateTime.ToString('o');referenceCount=$actualRefs.Count;locationCount=$seen.Count;referenceIds=@($actualRefs|Sort-Object);attachments=$mapping;databaseOpenedReadOnly=$true;projectOpened=$false}
}finally{
 if($connection){$connection.Dispose()};if($zip){$zip.Dispose()};if($snapshotGuard){$snapshotGuard.Dispose()};$archiveGuard.Dispose()
 if($database -and (Test-Path -LiteralPath $database)){[IO.File]::Delete($database)}
 if($temporary -and (Test-Path -LiteralPath $temporary)){try{[IO.Directory]::Delete($temporary,$false)}catch{}}
}

 function C5TextHash([string]$text){$sha=[Security.Cryptography.SHA256]::Create();try{return [BitConverter]::ToString($sha.ComputeHash([Text.UTF8Encoding]::new($false,$true).GetBytes($text))).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}}
 $evidence=New-Object Xml.XmlDocument;$evidence.LoadXml('<archiveEvidence schema="1"><references/></archiveEvidence>');$e=$evidence.DocumentElement
 foreach($pair in @(@('projectKey',$boundProjectKey),@('projectPath',$config.projectPath),@('projectName',$ProjectName),@('archivePath',$archive),@('archiveSha256',$binding.archiveSha256),@('snapshotSha256',(C5TextHash $snapshotNode.OuterXml)),@('archiveCreatedUtc',$binding.archiveCreatedUtc),@('inspectedUtc',$Now.UtcDateTime.ToString('o')),@('referenceCount',[string]$binding.referenceCount),@('attachmentCount',[string]$binding.locationCount),@('referenceIdsVerified','true'),@('attachmentMappingVerified','true'),@('crcVerified','true'))){$e.SetAttribute([string]$pair[0],[string]$pair[1])}
 foreach($id in $binding.referenceIds){$r=$evidence.CreateElement('reference');$r.SetAttribute('id',$id);[void]$e.SelectSingleNode('references').AppendChild($r)}
 $file=[IO.File]::Open($report,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read);try{$writer=[Xml.XmlWriter]::Create($file,[Xml.XmlWriterSettings]::new());try{$evidence.Save($writer)}finally{$writer.Dispose()}}finally{$file.Dispose()}
 $verifiedState=if($ConfirmOriginalArchiveBinding){'original-plan-archive-verified'}else{'test-plan-archive-verified'}
 [pscustomobject]@{state=$verifiedState;report=$report;archiveSha256=$binding.archiveSha256;referenceCount=$binding.referenceCount;attachmentCount=$binding.locationCount;remoteVerified=$false;projectOpened=$false}
}finally{if(Test-Path -LiteralPath $snapshotTemporary){[IO.File]::Delete($snapshotTemporary)}}
