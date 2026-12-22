[CmdletBinding()]
param([Parameter(Mandatory)][string]$BeforeDocx,[Parameter(Mandatory)][string]$AfterDocx,
 [Parameter(Mandatory)][string]$BeforeSnapshot,[Parameter(Mandatory)][string]$AfterSnapshot,[string]$ReportPath,[string]$IdentityMapFile)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression
function ReadXmlBytes([byte[]]$bytes){
 $cfg=New-Object Xml.XmlReaderSettings;$cfg.DtdProcessing=[Xml.DtdProcessing]::Prohibit;$cfg.XmlResolver=$null;$cfg.MaxCharactersInDocument=67108864
 $stream=[IO.MemoryStream]::new($bytes,$false);$reader=[Xml.XmlReader]::Create($stream,$cfg)
 try{$d=New-Object Xml.XmlDocument;$d.XmlResolver=$null;$d.Load($reader);return ,$d}finally{$reader.Dispose();$stream.Dispose()}
}
function PathFor([string]$path,[string]$extension,[long]$limit){
 $full=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($path)
 if([IO.Path]::GetExtension($full) -ine $extension -or !(Test-Path -LiteralPath $full -PathType Leaf) -or (Get-Item -LiteralPath $full).Length -gt $limit){throw 'Eingabedatei fehlt, hat falsche Endung oder ist zu gross.'}
 return $full
}
function Hash([byte[]]$bytes){$h=[Security.Cryptography.SHA256]::Create();try{return [BitConverter]::ToString($h.ComputeHash($bytes)).Replace('-','').ToLowerInvariant()}finally{$h.Dispose()}}
function Binding([string]$value){
 # Word stores the cloud binding as a complete property, not just a key.
 if($value -cmatch '\ACloudProjectKey=([a-z][a-z0-9]{30,60}); ProjectName=([^;\r\n]+)\z'){
  if([string]::IsNullOrWhiteSpace($Matches[2])){return $null}
  return 'cloud:'+$Matches[1]
 }
 if($value -cmatch '\A(?:cloud:)?([a-z][a-z0-9]{30,60})\z'){return 'cloud:'+$Matches[1]}
 if($value -match '\A[A-Za-z]:[\\/]' -and [IO.Path]::GetExtension($value) -ieq '.ctv6'){return [IO.Path]::GetFullPath($value).ToUpperInvariant()}
 return $null
}
function Snapshot([string]$path){
 $full=PathFor $path '.xml' 67108864;$bytes=[IO.File]::ReadAllBytes($full);$d=ReadXmlBytes $bytes
 if($d.DocumentElement.get_Name() -cne 'CitaviExchangeData' -or $d.DocumentElement.NamespaceURI){throw 'Unerwarteter Snapshottyp.'}
 $refs=New-Object 'Collections.Generic.Dictionary[string,object]' ([StringComparer]::Ordinal)
 foreach($r in $d.SelectNodes('/CitaviExchangeData/References/Reference')){if(!$r.GetAttribute('id') -or $refs.ContainsKey($r.GetAttribute('id'))){throw 'Fehlende oder doppelte Snapshot-Titel-ID.'};$refs.Add($r.GetAttribute('id'),$r)}
 return @{path=$full;sha256=(Hash $bytes);binding=(Binding $d.DocumentElement.GetAttribute('ConnectionIdentifier'));references=$refs}
}
function OwnFieldNodes($node){
 if($node.NamespaceURI -ceq 'http://schemas.openxmlformats.org/wordprocessingml/2006/main' -and $node.LocalName -cin @('del','moveFrom','p')){return}
 if($node.NamespaceURI -ceq 'http://schemas.openxmlformats.org/wordprocessingml/2006/main' -and $node.LocalName -cin @('instrText','fldSimple')){Write-Output -NoEnumerate $node;return}
 foreach($child in $node.ChildNodes){if($child -is [Xml.XmlElement]){OwnFieldNodes $child}}
}
function ResolveJson($value,$registry){
 $visited=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
 while($value -is [pscustomobject] -and $value.PSObject.Properties['$ref']){
  $key=$value.'$ref';if($key -isnot [string] -or !$visited.Add($key) -or $visited.Count -gt 100 -or !$registry.ContainsKey($key)){throw 'Unaufgeloeste oder zyklische JSON-Referenz.'}
  $value=$registry[$key]
 }
 return $value
}
function PayloadEntries([string]$code){
 $matches=[regex]::Matches($code,'CitaviPlaceholder\{([A-Za-z0-9+/=]+)\}')
 if(([regex]::Matches($code,'CitaviPlaceholder\{')).Count -ne $matches.Count){throw 'Unvollstaendiger Citavi-Feldcode.'}
 foreach($match in $matches){
  $bytes=[Convert]::FromBase64String($match.Groups[1].Value);if($bytes.Length -gt 1048576){throw 'Citavi-Feldpayload zu gross.'}
  $payload=ConvertFrom-Json ([Text.UTF8Encoding]::new($false,$true).GetString($bytes))
  if($payload -isnot [pscustomobject] -or !$payload.PSObject.Properties['Entries'] -or $payload.Entries -isnot [array] -or !$payload.Entries.Count){throw 'Citavi-Payload hat keine auswertbaren Entries.'}
  $registry=New-Object 'Collections.Generic.Dictionary[string,object]' ([StringComparer]::Ordinal)
  $stack=New-Object 'Collections.Generic.Stack[object]';$stack.Push(@{value=$payload;depth=0});$nodes=0
  while($stack.Count){$row=$stack.Pop();$nodes++;if($nodes -gt 50000 -or $row.depth -gt 100){throw 'Citavi-Payloadstruktur zu gross oder tief.'};$v=$row.value
   if($v -is [pscustomobject]){if($v.PSObject.Properties['$id']){$key=$v.'$id';if($key -isnot [string] -or !$key -or $registry.ContainsKey($key)){throw 'Mehrdeutige JSON-Objekt-ID.'};$registry.Add($key,$v)};foreach($property in $v.PSObject.Properties){$stack.Push(@{value=$property.Value;depth=($row.depth+1)})}}
   elseif($v -is [array]){foreach($item in $v){$stack.Push(@{value=$item;depth=($row.depth+1)})}}
  }
  foreach($entry in $payload.Entries){
   if($entry -isnot [pscustomobject]){throw 'Ungueltiger Citavi-Eintrag.'}
   $entry=ResolveJson $entry $registry
   if($entry.ReferenceId -isnot [string] -or !$entry.ReferenceId){throw 'Explizite Word-Titel-ID fehlt; kein stiller Metadaten-Fallback.'}
   $cached=$entry.Reference
   if($null -ne $cached -and $cached -isnot [pscustomobject]){throw 'Ungueltiger Citavi-Referenzcache.'}
   if($cached){$cached=ResolveJson $cached $registry}
   [pscustomobject]@{id=[string]$entry.ReferenceId;cached=$cached}
  }
 }
}
function Word([string]$path,$snapshot,$aliases=$null){
 $full=PathFor $path '.docx' 134217728;$bytes=[IO.File]::ReadAllBytes($full);$stream=[IO.MemoryStream]::new($bytes,$false);$zip=[IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Read,$false)
 $result=@{path=$full;sha256=(Hash $bytes);property8=$null;bindingMatches=$false;citations=@();issues=@()}
 try{
  if($zip.Entries.Count -gt 5000){throw 'Zu viele DOCX-Mitglieder.'};$names=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase);$total=[long]0;$parts=@{}
  foreach($entry in $zip.Entries){
   $name=$entry.FullName
   if(!$names.Add($name) -or $name.Contains('\') -or $name.StartsWith('/') -or $name.Split('/') -contains '..' -or $name.Contains(':') -or (($entry.ExternalAttributes -shr 16) -band 0xf000) -eq 0xa000){throw 'Unsicherer oder mehrdeutiger DOCX-Mitgliedspfad.'}
   $total+=$entry.Length;if($entry.Length -gt 67108864 -or $total -gt 268435456 -or ($entry.Length -gt 0 -and ($entry.CompressedLength -eq 0 -or $entry.Length/[double]$entry.CompressedLength -gt 1000))){throw 'DOCX-Groessenlimit ueberschritten.'}
   if($name -ceq 'docProps/custom.xml' -or $name -cmatch '\Aword/(document|footnotes|endnotes|header[0-9]+|footer[0-9]+)\.xml\z'){
    $input=$entry.Open();$output=New-Object IO.MemoryStream
    try{$buffer=New-Object byte[] 65536;$readTotal=0;while(($read=$input.Read($buffer,0,$buffer.Length)) -gt 0){$readTotal+=$read;if($readTotal -gt 67108864){throw 'Entpacktes XML ueberschreitet Limit.'};$output.Write($buffer,0,$read)};if($readTotal -ne $entry.Length){throw 'DOCX-Mitgliedslaenge stimmt nicht.'};$parts.Add($name,(ReadXmlBytes $output.ToArray()))}finally{$input.Dispose();$output.Dispose()}
   }
  }
  if(!$parts.ContainsKey('word/document.xml')){throw 'Word-Hauptteil fehlt.'}
  if($parts.ContainsKey('docProps/custom.xml')){$custom=$parts['docProps/custom.xml'];$ns=New-Object Xml.XmlNamespaceManager $custom.NameTable;$ns.AddNamespace('c','http://schemas.openxmlformats.org/officeDocument/2006/custom-properties');$properties=@($custom.SelectNodes('/c:Properties/c:property[@name="CitaviDocumentProperty_8"]',$ns));if($properties.Count -gt 1){throw 'Doppelte Citavi-Projektbindung.'};if($properties.Count -eq 1){$result.property8=$properties[0].InnerText}}
  $binding=Binding $result.property8;$result.bindingMatches=($null -ne $binding -and $null -ne $snapshot.binding -and $binding -ceq $snapshot.binding)
  foreach($name in @($parts.Keys|Where-Object {$_ -cne 'docProps/custom.xml'}|Sort-Object)){
   $d=$parts[$name];$ns=New-Object Xml.XmlNamespaceManager $d.NameTable;$ns.AddNamespace('w','http://schemas.openxmlformats.org/wordprocessingml/2006/main')
   $index=0
   foreach($paragraph in $d.SelectNodes('//w:p[not(ancestor::w:del) and not(ancestor::w:moveFrom)]',$ns)){
    $code=New-Object Text.StringBuilder
    foreach($child in $paragraph.ChildNodes){foreach($node in @(OwnFieldNodes $child)){if($node.LocalName -ceq 'instrText'){[void]$code.Append($node.InnerText)}else{[void]$code.Append(' '+$node.GetAttribute('instr','http://schemas.openxmlformats.org/wordprocessingml/2006/main')+' ')}}}
    foreach($citation in @(PayloadEntries $code.ToString())){
     $effectiveId=$citation.id;$aliasUsed=$false
     if(!$snapshot.references.ContainsKey($effectiveId) -and $null -ne $aliases -and $aliases.ContainsKey($effectiveId)){
      $target=$aliases[$effectiveId];$cache=$citation.cached
      if($cache -and $cache.Id -is [string] -and $cache.Id -ceq $target -and $cache.StaticIds -is [array] -and $cache.StaticIds.Count -gt 0){
       $nodes=@($snapshot.references[$target].SelectNodes('StaticIDs'))
       $anchorOk=$nodes.Count -eq 1;$cachedAnchors=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
       foreach($anchor in $cache.StaticIds){$parsed=[guid]::Empty;if($anchor -isnot [string] -or ![guid]::TryParse($anchor,[ref]$parsed) -or $parsed -eq [guid]::Empty -or $anchor -cne $parsed.ToString('D') -or !$cachedAnchors.Add($anchor)){$anchorOk=$false}}
       if($anchorOk){$expectedAnchors=@(ConvertFrom-Json $nodes[0].InnerText | ForEach-Object {$_});$anchorOk=(@($cache.StaticIds|Sort-Object -CaseSensitive) -join ';') -ceq (@($expectedAnchors|Sort-Object -CaseSensitive) -join ';')}
       if($anchorOk){$effectiveId=$target;$aliasUsed=$true}
      }
     }
     $resolved=$snapshot.references.ContainsKey($effectiveId);$result.citations+=@{part=$name;paragraph=$index;id=$effectiveId;originalReferenceId=$citation.id;mappedCachedReferenceUsed=$aliasUsed;resolved=$resolved}
     if(!$resolved){$result.issues+=@{code='unresolved-reference';id=$citation.id;part=$name;paragraph=$index}}
     elseif($citation.cached){
      if($citation.cached.PSObject.Properties['Id'] -and ($citation.cached.Id -isnot [string] -or $citation.cached.Id -cne $effectiveId)){$result.issues+=@{code='cached-reference-id-conflict';id=$citation.id;part=$name;paragraph=$index}}
      foreach($pair in @(@('Title','Title'),@('Year','Year'),@('Edition','Edition'),@('ReferenceType','ReferenceType'),@('Doi','Doi|DOI'),@('Isbn','Isbn|ISBN'))){$p=$citation.cached.PSObject.Properties[$pair[0]];if($p -and $null -ne $p.Value -and ($p.Value -isnot [string] -or $p.Value.Length -gt 0)){$actual=@($snapshot.references[$effectiveId].SelectNodes($pair[1]));if($p.Value -isnot [string] -or $actual.Count -ne 1 -or $actual[0].InnerText -cne $p.Value){$result.issues+=@{code='cached-metadata-conflict';id=$citation.id;field=$pair[0];part=$name;paragraph=$index}}}}}
    };$index++
   }
  }
  return $result
 }finally{$zip.Dispose();$stream.Dispose()}
}
$old=Snapshot $BeforeSnapshot;$new=Snapshot $AfterSnapshot
$referenceMap=New-Object 'Collections.Generic.Dictionary[string,string]' ([StringComparer]::Ordinal)
$mapVerified=$false
if($IdentityMapFile){
 $mapPath=PathFor $IdentityMapFile '.json' 16777216
 $proof=ConvertFrom-Json ([Text.UTF8Encoding]::new($false,$true).GetString([IO.File]::ReadAllBytes($mapPath)))
 if($proof.control.semanticMetadataEqual -isnot [bool] -or !$proof.control.semanticMetadataEqual -or $proof.control.idMappingUnique -isnot [bool] -or !$proof.control.idMappingUnique -or $proof.data.snapshotSha256.before -cne $old.sha256 -or $proof.data.snapshotSha256.after -cne $new.sha256){throw 'ID-Abgleich passt nicht zu den beiden vollstaendigen Snapshots.'}
 $claims=$proof.data.idMaps.References
 if($claims -isnot [pscustomobject] -or @($claims.PSObject.Properties).Count -ne $old.references.Count -or $old.references.Count -ne $new.references.Count){throw 'Unvollstaendiger ID-Abgleich.'}
 $targets=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
 $oldAnchors=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
 $newAnchors=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
 foreach($claim in $claims.PSObject.Properties){
  $oi=$claim.Name;$ni=$claim.Value
  if($ni -isnot [string] -or !$old.references.ContainsKey($oi) -or !$new.references.ContainsKey($ni) -or !$targets.Add($ni)){throw 'Mehrdeutiger oder fremder ID-Abgleich.'}
  $pair=@()
  foreach($side in @(@{node=$old.references[$oi];seen=$oldAnchors},@{node=$new.references[$ni];seen=$newAnchors})){
   $nodes=@($side.node.SelectNodes('StaticIDs'))
   if($nodes.Count -ne 1 -or $nodes[0].InnerText -cnotmatch '^\s*\['){throw 'Eindeutige statische Titelidentitaet fehlt.'}
   $anchors=@(ConvertFrom-Json $nodes[0].InnerText | ForEach-Object { $_ })
   if(!$anchors.Count){throw 'Leere statische Titelidentitaet.'}
   foreach($anchor in $anchors){$parsed=[guid]::Empty;if($anchor -isnot [string] -or ![guid]::TryParse($anchor,[ref]$parsed) -or $parsed -eq [guid]::Empty -or $anchor -cne $parsed.ToString('D') -or !$side.seen.Add($anchor)){throw 'Ungueltige oder doppelte statische Titelidentitaet.'}}
   $pair+=,(@($anchors|Sort-Object -CaseSensitive) -join ';')
  }
  if($pair[0] -cne $pair[1]){throw 'ID-Abgleich verwechselt statische Titelidentitaeten.'}
  $referenceMap.Add($oi,$ni)
 }
 $mapVerified=$true
}else{foreach($id in $old.references.Keys){if($new.references.ContainsKey($id)){$referenceMap.Add($id,$id)}}}
$before=Word $BeforeDocx $old;$after=Word $AfterDocx $new $(if($mapVerified){$referenceMap}else{$null})
$oldSequence=@($before.citations|ForEach-Object {$_.part+'|'+$(if($referenceMap.ContainsKey($_.id)){$referenceMap[$_.id]}else{'unmapped:'+ $_.id})});$newSequence=@($after.citations|ForEach-Object {$_.part+'|'+$_.id})
$sequenceEqual=$oldSequence.Count -eq $newSequence.Count;for($i=0;$i -lt [Math]::Min($oldSequence.Count,$newSequence.Count);$i++){if($oldSequence[$i] -cne $newSequence[$i]){$sequenceEqual=$false}}
$identityChanges=@();$ids=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
foreach($citation in $before.citations){[void]$ids.Add($citation.id)}
foreach($id in $ids){if(!$old.references.ContainsKey($id) -or !$referenceMap.ContainsKey($id)){$identityChanges+=@{id=$id;field='reference-ID'};continue};$newId=$referenceMap[$id];foreach($field in @('Title','Year','Edition','ReferenceType','Doi|DOI','Isbn|ISBN')){$a=@($old.references[$id].SelectNodes($field));$b=@($new.references[$newId].SelectNodes($field));$av=if($a.Count){$a[0].InnerText}else{''};$bv=if($b.Count){$b[0].InnerText}else{''};if($a.Count -gt 1 -or $b.Count -gt 1 -or $av -cne $bv){$identityChanges+=@{id=$id;field=$field}}}}
$ready=$before.bindingMatches -and $after.bindingMatches -and $before.citations.Count -gt 0 -and $sequenceEqual -and !$before.issues.Count -and !$after.issues.Count -and !$identityChanges.Count
$hint=if($ready){'Technischer Vergleich ohne Abweichung. Zitate jetzt in Word sichtbar pruefen; keine automatische Freigabe.'}else{'Word-Bindung oder Zitate nicht vollstaendig bestaetigt. Datenbefunde pruefen; keine Freigabe und keine automatische Reparatur.'}
$result=[pscustomobject]@{control=[pscustomobject]@{readyForHumanVerification=[bool]$ready;referenceIdMapVerified=$mapVerified;beforeBindingMatches=[bool]$before.bindingMatches;afterBindingMatches=[bool]$after.bindingMatches;citationSequencePreserved=[bool]$sequenceEqual;property8Changed=($before.property8 -cne $after.property8);wordRenderedCitationsVerified=$false;remoteVerified=$false;projectMutationAttempted=$false;hint=$hint};data=[pscustomobject]@{beforeCitationCount=$before.citations.Count;afterCitationCount=$after.citations.Count;before=$before;after=$after;beforeSnapshot=@{path=$old.path;sha256=$old.sha256;binding=$old.binding};afterSnapshot=@{path=$new.path;sha256=$new.sha256;binding=$new.binding};identityChanges=$identityChanges}}
if($ReportPath){$path=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ReportPath);$bytes=[Text.UTF8Encoding]::new($false,$true).GetBytes((ConvertTo-Json -InputObject $result -Depth 12));$file=[IO.File]::Open($path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None);try{$file.Write($bytes,0,$bytes.Length);$file.Flush($true)}finally{$file.Dispose()}}
$result
