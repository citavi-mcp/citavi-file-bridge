[CmdletBinding()]
param([Parameter(Mandatory)][string]$Before,[Parameter(Mandatory)][string]$After,[string]$ReportPath,[ValidateRange(1,10000)][int]$MaxDifferences=1000,
 [string]$BeforeArchive,[string]$AfterArchive,[ValidateRange(-1,100000)][int]$ExpectedAttachments=-1)
$ErrorActionPreference='Stop'
if([bool]$BeforeArchive -ne [bool]$AfterArchive -or ($ExpectedAttachments -ge 0 -and !$BeforeArchive)){throw 'Fuer Anhangspruefung beide Archive explizit angeben.'}
Add-Type -AssemblyName System.Security
function ReadSnapshot([string]$path){
 $full=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($path)
 if([IO.Path]::GetExtension($full) -ine '.xml' -or !(Test-Path -LiteralPath $full -PathType Leaf) -or (Get-Item -LiteralPath $full).Length -gt 67108864){throw 'XML-Snapshot fehlt oder ueberschreitet 64 MiB.'}
 $cfg=New-Object Xml.XmlReaderSettings;$cfg.DtdProcessing=[Xml.DtdProcessing]::Prohibit;$cfg.XmlResolver=$null;$cfg.MaxCharactersInDocument=67108864
 $reader=[Xml.XmlReader]::Create($full,$cfg)
 try{$d=New-Object Xml.XmlDocument;$d.PreserveWhitespace=$true;$d.XmlResolver=$null;$d.Load($reader)}finally{$reader.Dispose()}
 if($d.DocumentElement.get_Name() -cne 'CitaviExchangeData' -or $d.DocumentElement.NamespaceURI){throw 'Nicht unterstuetzter Snapshottyp oder Namespace.'}
 return ,$d
}
function HashNode($node){
 $d=New-Object Xml.XmlDocument;$d.PreserveWhitespace=$true;[void]$d.AppendChild($d.ImportNode($node,$true))
 $transform=New-Object Security.Cryptography.Xml.XmlDsigC14NTransform;$transform.LoadInput($d);$stream=$transform.GetOutput([IO.Stream]);$hash=[Security.Cryptography.SHA256]::Create()
 try{return [BitConverter]::ToString($hash.ComputeHash($stream)).Replace('-','').ToLowerInvariant()}finally{$hash.Dispose();$stream.Dispose()}
}
function Entries($document){
 $map=New-Object 'Collections.Generic.Dictionary[string,object]' ([StringComparer]::Ordinal)
 foreach($attribute in $document.DocumentElement.Attributes){if($attribute.Name -cnotin @('ConnectionIdentifier','Changeset')){$map.Add('@'+$attribute.Name,[string]$attribute.Value)}}
 foreach($group in $document.DocumentElement.ChildNodes){
  if($group -isnot [Xml.XmlElement] -or $group.get_Name() -ceq 'ProjectUserSettings'){continue}
  $prefix=$group.get_Name();$children=@($group.ChildNodes|Where-Object {$_ -is [Xml.XmlElement]})
  foreach($attribute in $group.Attributes){$map.Add($prefix+'/@'+$attribute.Name,[string]$attribute.Value)}
  if(@($group.ChildNodes|Where-Object {($_.NodeType -eq [Xml.XmlNodeType]::Text -or $_.NodeType -eq [Xml.XmlNodeType]::CDATA) -and ![string]::IsNullOrWhiteSpace($_.Value)}).Count){$map.Add($prefix,$group);continue}
  if(!$children.Count){$map.Add($prefix,$group);continue}
  $index=0
  foreach($child in $children){
   $name=$child.get_Name();$key=$prefix+'/'+$name
   if($child.HasAttribute('id')){$key+='[id='+$child.GetAttribute('id')+']'}
   elseif($name -ceq 'OnetoN'){$key+='[from='+$child.InnerText.Split(';')[0]+']'}
   else{$key+='['+$index+']'}
   if($map.ContainsKey($key)){throw 'Mehrdeutige Snapshot-Entitaet: '+$key}
   $map.Add($key,$child);$index++
  }
 }
 return ,$map
}
function References($document){
 $ids=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
 foreach($r in $document.SelectNodes('/CitaviExchangeData/References/Reference')){if(!$r.GetAttribute('id') -or !$ids.Add($r.GetAttribute('id'))){throw 'Fehlende oder doppelte Titel-ID.'}}
 return ,$ids
}
$left=ReadSnapshot $Before;$right=ReadSnapshot $After;$a=Entries $left;$b=Entries $right
$leftIds=References $left;$rightIds=References $right
$keys=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal);foreach($key in $a.Keys){[void]$keys.Add($key)};foreach($key in $b.Keys){[void]$keys.Add($key)}
$differences=@();$differenceCount=0
foreach($key in $keys){
 $old=$null;$new=$null;$kind=$null
 if(!$a.ContainsKey($key)){$kind='added'}elseif(!$b.ContainsKey($key)){$kind='missing'}
 else{$old=if($a[$key] -is [Xml.XmlNode]){HashNode $a[$key]}else{[string]$a[$key]};$new=if($b[$key] -is [Xml.XmlNode]){HashNode $b[$key]}else{[string]$b[$key]};if($old -cne $new){$kind='changed'}}
 if($kind){$differenceCount++;if($differences.Count -lt $MaxDifferences){$differences+=@{path=$key;kind=$kind;beforeDigest=$old;afterDigest=$new}}}
}
$transport=@()
foreach($attribute in @('ConnectionIdentifier','Changeset')){$old=$left.DocumentElement.GetAttribute($attribute);$new=$right.DocumentElement.GetAttribute($attribute);if($old -cne $new){$transport+=@{path='@'+$attribute;before=$old;after=$new}}}
$old=$left.SelectSingleNode('/CitaviExchangeData/ProjectUserSettings');$new=$right.SelectSingleNode('/CitaviExchangeData/ProjectUserSettings')
$oldHash=if($old){HashNode $old}else{''};$newHash=if($new){HashNode $new}else{''};if($oldHash -cne $newHash){$transport+=@{path='ProjectUserSettings';beforeDigest=$oldHash;afterDigest=$newHash}}
$result=[pscustomobject]@{
 control=[pscustomobject]@{metadataEqual=($differenceCount -eq 0);remoteVerified=$false;pdfBytesVerified=$false;attachmentBytesEqual=$null;attachmentPathsAndBytesEqual=$null;titleAttachmentMappingVerified=$false;restorationVerified=$false;expectedAttachmentCountMatched=$null;differencesTruncated=($differenceCount -gt $differences.Count)}
 data=[pscustomobject]@{beforeReferenceCount=$leftIds.Count;afterReferenceCount=$rightIds.Count;missingReferenceIds=@($leftIds|Where-Object {!$rightIds.Contains($_)});addedReferenceIds=@($rightIds|Where-Object {!$leftIds.Contains($_)});differenceCount=$differenceCount;differences=$differences;transportDifferences=$transport;archives=$null}
}
if($BeforeArchive){
 $checker=Join-Path $PSScriptRoot 'Sicherung-pruefen.ps1'
 $oldArchive=& $checker -ArchivePath $BeforeArchive;$newArchive=& $checker -ArchivePath $AfterArchive
 $oldHashes=New-Object 'Collections.Generic.Dictionary[string,int]' ([StringComparer]::Ordinal);$newHashes=New-Object 'Collections.Generic.Dictionary[string,int]' ([StringComparer]::Ordinal)
 foreach($row in $oldArchive.attachments){$key=$row.sha256+':'+$row.bytes;if(!$oldHashes.ContainsKey($key)){$oldHashes.Add($key,0)};$oldHashes[$key]++}
 foreach($row in $newArchive.attachments){$key=$row.sha256+':'+$row.bytes;if(!$newHashes.ContainsKey($key)){$newHashes.Add($key,0)};$newHashes[$key]++}
 $equal=$oldHashes.Count -eq $newHashes.Count;foreach($key in $oldHashes.Keys){if(!$newHashes.ContainsKey($key) -or $oldHashes[$key] -ne $newHashes[$key]){$equal=$false}}
 $result.control.pdfBytesVerified=$true;$result.control.attachmentBytesEqual=$equal
 $oldPaths=New-Object 'Collections.Generic.Dictionary[string,string]' ([StringComparer]::OrdinalIgnoreCase);$newPaths=New-Object 'Collections.Generic.Dictionary[string,string]' ([StringComparer]::OrdinalIgnoreCase)
 foreach($pair in @(@($oldArchive,$oldPaths),@($newArchive,$newPaths))){foreach($row in $pair[0].attachments){$marker='/Citavi Attachments/';$name='/'+$row.name;$offset=$name.IndexOf($marker,[StringComparison]::OrdinalIgnoreCase);if($offset -lt 0){throw 'Anhangspfad nicht eindeutig bestimmbar.'};$relative=$name.Substring($offset+$marker.Length);if(!$relative -or $pair[1].ContainsKey($relative)){throw 'Doppelter relativer Anhangspfad.'};$pair[1].Add($relative,($row.sha256+':'+$row.bytes))}}
 $pathsEqual=$oldPaths.Count -eq $newPaths.Count;foreach($key in $oldPaths.Keys){if(!$newPaths.ContainsKey($key) -or $newPaths[$key] -cne $oldPaths[$key]){$pathsEqual=$false}}
 $result.control.attachmentPathsAndBytesEqual=$pathsEqual
 $expected=if($ExpectedAttachments -lt 0){$null}else{($oldArchive.attachmentCount -eq $ExpectedAttachments -and $newArchive.attachmentCount -eq $ExpectedAttachments)}
 $result.control.expectedAttachmentCountMatched=$expected
 $result.data.archives=[pscustomobject]@{beforeSha256=$oldArchive.archiveSha256;afterSha256=$newArchive.archiveSha256;beforeAttachments=$oldArchive.attachmentCount;afterAttachments=$newArchive.attachmentCount;comparisonBasis='fresh ZIP CRC and SHA256; byte multiset plus relative attachment paths';databaseIntegrityVerified=$false;mappingLimit='Archive paths and bytes do not independently prove title-to-PDF association; verify each title and PDF in Citavi and Word.'}
}
if($ReportPath){$path=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ReportPath);$bytes=[Text.UTF8Encoding]::new($false,$true).GetBytes((ConvertTo-Json -InputObject $result -Depth 8));$f=[IO.File]::Open($path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None);try{$f.Write($bytes,0,$bytes.Length);$f.Flush($true)}finally{$f.Dispose()}}
$result
