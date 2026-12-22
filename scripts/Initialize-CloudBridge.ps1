[CmdletBinding()]
param(
 [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string]$CloudProjectId,
 [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string]$ProjectName,
 [Parameter(Mandatory)][string]$RuntimeDirectory,
 [string]$ImportSourceDirectory,
 [string]$CategoryRootName='Kapitel nach Zitierstellen',
 [switch]$EnableCloudTestWrites,
 [switch]$ConfirmCloudTestProject,
 [switch]$EnableCloudOriginalWrites,
 [string]$ConfirmOriginalProjectName,
 [string]$AuthorizationFile,
 [string]$EvidenceRoot,
 [switch]$ConfirmOriginalModeMatrixProbe,
 [string]$MatrixIdentityEvidencePath,
 [string]$OriginalIdentityEvidencePath,
 [ValidateRange(1,100)][int]$MaxFieldChanges=50,
 [ValidateRange(1,100)][int]$MaxCategoryActions=25,
 [ValidateRange(1,100)][int]$MaxAffectedReferences=20
)
$ErrorActionPreference='Stop'
function OrdEq([string]$a,[string]$b){return [string]::Equals($a,$b,[StringComparison]::Ordinal)}
function AssertNoReparsePoints([string]$fullPath){
 $root=[IO.Path]::GetPathRoot($fullPath)
 $cur=$fullPath
 while($cur -and $cur.Length -gt $root.Length){
  $attrs=$null
  try{$attrs=[IO.File]::GetAttributes($cur)}catch [IO.FileNotFoundException],[IO.DirectoryNotFoundException]{}
  if($null -ne $attrs -and (($attrs -band [IO.FileAttributes]::ReparsePoint) -ne 0)){throw 'Reparse-Points oder Symlinks sind nicht erlaubt.'}
  $cur=[IO.Path]::GetDirectoryName($cur)
 }
}
function FullLocalPath([string]$path){
 if([string]::IsNullOrWhiteSpace($path) -or $path.StartsWith('\\') -or $path.StartsWith('//')){throw 'Lokaler Pfad ohne UNC oder Datenstrom erforderlich.'}
 $full=[IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($path))
 if($full.Length -lt 3 -or $full.StartsWith('\\') -or $full.Substring(2).Contains(':')){throw 'Lokaler Pfad ohne UNC oder Datenstrom erforderlich.'}
 AssertNoReparsePoints $full
 return $full
}
function AssertUniqueJsonMembers([string]$text){
 $scan=@{Text=$text;Index=0;Depth=0}
 function SkipJsonSpace {while($scan.Index -lt $scan.Text.Length -and " `t`r`n".IndexOf($scan.Text[$scan.Index]) -ge 0){$scan.Index++}}
 function ReadJsonString {
  if($scan.Index -ge $scan.Text.Length -or $scan.Text[$scan.Index] -ne '"'){throw 'JSON-String erwartet.'}
  $scan.Index++;$value=[Text.StringBuilder]::new()
  while($scan.Index -lt $scan.Text.Length){
   $ch=$scan.Text[$scan.Index];$scan.Index++
   if($ch -eq '"'){return $value.ToString()}
   if([int]$ch -lt 32){throw 'Unmaskiertes JSON-Steuerzeichen.'}
   if($ch -ne '\'){[void]$value.Append($ch);continue}
   if($scan.Index -ge $scan.Text.Length){throw 'Unvollstaendiger JSON-Escape.'}
   $escape=$scan.Text[$scan.Index];$scan.Index++
   switch -CaseSensitive ($escape){
    '"' {[void]$value.Append('"')}
    '\' {[void]$value.Append('\')}
    '/' {[void]$value.Append('/')}
    'b' {[void]$value.Append([char]8)}
    'f' {[void]$value.Append([char]12)}
    'n' {[void]$value.Append([char]10)}
    'r' {[void]$value.Append([char]13)}
    't' {[void]$value.Append([char]9)}
    'u' {
     if($scan.Index+4 -gt $scan.Text.Length){throw 'Unvollstaendiger Unicode-Escape.'}
     $hex=$scan.Text.Substring($scan.Index,4)
     if($hex -cnotmatch '\A[0-9a-fA-F]{4}\z'){throw 'Ungueltiger Unicode-Escape.'}
     [void]$value.Append([char][Convert]::ToInt32($hex,16));$scan.Index+=4
    }
    default {throw 'Ungueltiger JSON-Escape.'}
   }
  }
  throw 'Nicht abgeschlossener JSON-String.'
 }
 function ReadJsonValue {
  SkipJsonSpace
  if($scan.Index -ge $scan.Text.Length){throw 'JSON-Wert fehlt.'}
  $ch=$scan.Text[$scan.Index]
  if($ch -eq '"'){$null=ReadJsonString;return}
  if($ch -eq '{' -or $ch -eq '['){
   $scan.Depth++;if($scan.Depth -gt 64){throw 'JSON-Verschachtelung zu tief.'}
   $object=$ch -eq '{';$end=if($object){'}'}else{']'};$scan.Index++;SkipJsonSpace
   $keys=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
   if($scan.Index -lt $scan.Text.Length -and $scan.Text[$scan.Index] -eq $end){$scan.Index++;$scan.Depth--;return}
   while($true){
    if($object){
     SkipJsonSpace;$key=ReadJsonString
     if(!$keys.Add($key)){throw ('Doppeltes oder mehrdeutiges JSON-Mitglied: '+$key)}
     SkipJsonSpace;if($scan.Index -ge $scan.Text.Length -or $scan.Text[$scan.Index] -ne ':'){throw 'JSON-Doppelpunkt fehlt.'};$scan.Index++
    }
    ReadJsonValue;SkipJsonSpace
    if($scan.Index -ge $scan.Text.Length){throw 'Nicht abgeschlossener JSON-Container.'}
    $separator=$scan.Text[$scan.Index];$scan.Index++
    if($separator -eq $end){$scan.Depth--;return}
    if($separator -ne ','){throw 'JSON-Komma fehlt.'}
   }
  }
  $literal=[regex]::Match($scan.Text.Substring($scan.Index),'\A(?:true|false|null|-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?)')
  if(!$literal.Success){throw 'Ungueltiger JSON-Wert.'};$scan.Index+=$literal.Length
 }
 ReadJsonValue;SkipJsonSpace
 if($scan.Index -ne $scan.Text.Length){throw 'Unerwartete Zeichen nach JSON-Wert.'}
}
function ReadBoundedFileBytes([string]$path,[int]$minBytes,[int]$maxBytes,[string]$label){
 if(!(Test-Path -LiteralPath $path -PathType Leaf)){throw ($label+' nicht gefunden.')}
 $stream=[IO.File]::Open($path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
 $mem=$null
 try{
  if($stream.Length -lt $minBytes -or $stream.Length -gt $maxBytes){throw ($label+' leer oder ueberschreitet die zulaessige Groesse.')}
  $mem=New-Object IO.MemoryStream
  $chunkSize=if($maxBytes -lt 8192){$maxBytes+1}else{8192}
  $buffer=New-Object byte[] $chunkSize
  $total=0
  while($true){
   $remaining=($maxBytes + 1) - $total
   if($remaining -le 0){break}
   $toRead=if($remaining -lt $buffer.Length){$remaining}else{$buffer.Length}
   $n=$stream.Read($buffer,0,$toRead)
   if($n -le 0){break}
   $total+=$n
   if($total -gt $maxBytes){throw ($label+' ueberschreitet die zulaessige Groesse.')}
   $mem.Write($buffer,0,$n)
  }
  if($total -lt $minBytes){throw ($label+' ist zu kurz oder leer.')}
  return ,$mem.ToArray()
 }finally{
  if($null -ne $mem){$mem.Dispose()}
  $stream.Dispose()
 }
}
function ReadStrictUtf8Json([string]$path){
 $full=FullLocalPath $path
 if(!(OrdEq ([IO.Path]::GetFileName($full)) 'FREIGABE-ORIGINAL.json')){throw 'Freigabedatei muss exakt FREIGABE-ORIGINAL.json heissen.'}
 $parent=Split-Path -Path $full -Parent
 if([string]::IsNullOrWhiteSpace($parent) -or !(OrdEq (Split-Path -Path $parent -Leaf) 'Nachweise')){throw 'Freigabedatei muss im kanonischen Unterordner Nachweise\FREIGABE-ORIGINAL.json liegen.'}
 $bytes=ReadBoundedFileBytes $full 2 1048576 'Freigabedatei'
 $offset=0
 if($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF){$offset=3}
 try{$text=[Text.UTF8Encoding]::new($false,$true).GetString($bytes,$offset,$bytes.Length-$offset)}
 catch{throw 'Freigabedatei muss strikt UTF-8 sein.'}
 AssertUniqueJsonMembers $text
 return @{FullPath=$full;Data=(ConvertFrom-Json -InputObject $text)}
}
function ReadBoundedXml([string]$path,[string]$label){
 $full=FullLocalPath $path
 $bytes=ReadBoundedFileBytes $full 1 65536 $label
 $xmlSettings=New-Object Xml.XmlReaderSettings
 $xmlSettings.DtdProcessing=[Xml.DtdProcessing]::Prohibit
 $xmlSettings.XmlResolver=$null
 $xmlSettings.MaxCharactersInDocument=65536
 $stream=New-Object IO.MemoryStream(,$bytes)
 $reader=[Xml.XmlReader]::Create($stream,$xmlSettings)
 try{
  $doc=New-Object Xml.XmlDocument
  $doc.XmlResolver=$null
  $doc.Load($reader)
  return ,$doc.DocumentElement
 }finally{
  $reader.Dispose()
  $stream.Dispose()
 }
}
if($CloudProjectId -cnotmatch '\A[a-z][a-z0-9]{30,60}\z'){throw 'CloudProjectId muss eine explizite kleingeschriebene Cloud-ID sein (31 bis 61 Zeichen).'}
if([string]::IsNullOrWhiteSpace($ProjectName)){throw 'Expliziter Cloud-Projektname erforderlich.'}
[void][Xml.XmlConvert]::VerifyXmlChars($ProjectName)
if($EnableCloudOriginalWrites -and ($EnableCloudTestWrites -or $ConfirmCloudTestProject)){throw 'Originalmodus darf nicht mit Testmodus (-EnableCloudTestWrites/-ConfirmCloudTestProject) kombiniert werden.'}
if(!$EnableCloudOriginalWrites -and ($ConfirmOriginalProjectName -or $AuthorizationFile -or $EvidenceRoot -or $ConfirmOriginalModeMatrixProbe -or $MatrixIdentityEvidencePath -or $OriginalIdentityEvidencePath)){throw 'Originalmodus-Parameter erfordern -EnableCloudOriginalWrites.'}
if($EnableCloudTestWrites -and (!$ConfirmCloudTestProject -or !$ProjectName.StartsWith('CitaviBridgeTest-',[StringComparison]::Ordinal))){throw 'Cloud-Schreibprototyp nur fuer explizit bestaetigte Projekte mit Name CitaviBridgeTest-... .'}
if($EnableCloudOriginalWrites){
 if([string]::IsNullOrWhiteSpace($ConfirmOriginalProjectName) -or !(OrdEq $ConfirmOriginalProjectName $ProjectName)){throw 'Originalmodus erfordert -ConfirmOriginalProjectName exakt gleich ProjectName.'}
 $hasAuth=![string]::IsNullOrWhiteSpace($AuthorizationFile)
 if($ConfirmOriginalModeMatrixProbe -and ($hasAuth -or ![string]::IsNullOrWhiteSpace($EvidenceRoot))){throw 'Matrix-Probelauf (-ConfirmOriginalModeMatrixProbe) darf nicht mit -AuthorizationFile oder -EvidenceRoot kombiniert werden.'}
 if(!$ConfirmOriginalModeMatrixProbe -and (![string]::IsNullOrWhiteSpace($MatrixIdentityEvidencePath) -or ![string]::IsNullOrWhiteSpace($OriginalIdentityEvidencePath))){throw '-MatrixIdentityEvidencePath und -OriginalIdentityEvidencePath sind nur zusammen mit -EnableCloudOriginalWrites -ConfirmOriginalModeMatrixProbe erlaubt.'}
 if(!$ConfirmOriginalModeMatrixProbe -and !$hasAuth){throw 'Originalmodus erfordert entweder -AuthorizationFile (FREIGABE-ORIGINAL.json) oder -ConfirmOriginalModeMatrixProbe fuer CitaviBridgeTest-... .'}
 if($ConfirmOriginalModeMatrixProbe){
  if(!$ProjectName.StartsWith('CitaviBridgeTest-',[StringComparison]::Ordinal)){throw 'Originalmodus-Matrixprobe nur fuer Projekte mit Praefix CitaviBridgeTest-... .'}
  if([string]::IsNullOrWhiteSpace($MatrixIdentityEvidencePath) -or [string]::IsNullOrWhiteSpace($OriginalIdentityEvidencePath)){throw 'Originalmodus-Matrixprobe erfordert -MatrixIdentityEvidencePath (c5Identity) und -OriginalIdentityEvidencePath (cloudIdentityInspection).'}
  $matEl=ReadBoundedXml $MatrixIdentityEvidencePath 'Matrix-Identitaetsbeleg'
  if($null -eq $matEl -or !(OrdEq $matEl.get_Name() 'c5Identity') -or ![string]::IsNullOrEmpty($matEl.NamespaceURI) -or
     !(OrdEq $matEl.GetAttribute('type') 'DesktopCloud') -or !(OrdEq $matEl.GetAttribute('readOnlyInspection') 'true') -or
     !(OrdEq $matEl.GetAttribute('projectMutationAttempted') 'false') -or !(OrdEq $matEl.GetAttribute('permission') 'Write') -or
     !(OrdEq $matEl.GetAttribute('dirty') 'false') -or !(OrdEq $matEl.GetAttribute('unsavedChangesCount') '0') -or
     !(OrdEq $matEl.GetAttribute('saveFaulted') 'false') -or !(OrdEq $matEl.GetAttribute('initialized') 'true') -or
     !(OrdEq $matEl.GetAttribute('fixtureReady') 'true') -or !(OrdEq $matEl.GetAttribute('cloudId') $CloudProjectId) -or
     !(OrdEq $matEl.GetAttribute('name') $ProjectName) -or !(OrdEq $matEl.GetAttribute('projectPath') ('cloud:'+$CloudProjectId))){
   throw 'Matrix-Identitaetsbeleg (c5Identity) passt nicht exakt zu CloudProjectId/ProjectName oder ist nicht sauber.'
  }
  $obsRaw=$matEl.GetAttribute('observedUtc')
  $obsUtc=[DateTimeOffset]::MinValue
  if([string]::IsNullOrWhiteSpace($obsRaw) -or $obsRaw -cnotmatch '(?:Z|[+-]00:00)\z' -or ![DateTimeOffset]::TryParse($obsRaw,[Globalization.CultureInfo]::InvariantCulture,[Globalization.DateTimeStyles]::RoundtripKind,[ref]$obsUtc) -or $obsUtc.Offset -ne [TimeSpan]::Zero){
   throw 'Matrix-Identitaetsbeleg: observedUtc muss ein gueltiger UTC-Zeitstempel sein.'
  }
  $nowUtc=[DateTimeOffset]::UtcNow
  if($obsUtc -gt $nowUtc -or ($nowUtc - $obsUtc) -gt [TimeSpan]::FromHours(24)){
   throw 'Matrix-Identitaetsbeleg: observedUtc darf nicht in der Zukunft liegen und hoechstens 24 Stunden alt sein.'
  }
  $origEl=ReadBoundedXml $OriginalIdentityEvidencePath 'Original-Identitaetsbeleg'
  if($null -eq $origEl -or !(OrdEq $origEl.get_Name() 'cloudIdentityInspection') -or ![string]::IsNullOrEmpty($origEl.NamespaceURI) -or
     !(OrdEq $origEl.GetAttribute('type') 'DesktopCloud') -or !(OrdEq $origEl.GetAttribute('readOnlyInspection') 'true') -or
     !(OrdEq $origEl.GetAttribute('projectMutationAttempted') 'false')){
   throw 'Original-Identitaetsbeleg (cloudIdentityInspection) ist ungueltig.'
  }
  $origCloudId=$origEl.GetAttribute('cloudId')
  if($origCloudId -cnotmatch '\A[a-z][a-z0-9]{30,60}\z'){throw 'Original-Identitaetsbeleg: gueltige cloudId fehlt.'}
  if(OrdEq $origCloudId $CloudProjectId){throw 'Original-Cloud-ID ist fuer Matrix-Probelauf gesperrt.'}
  $origName=$origEl.GetAttribute('name')
  if([string]::IsNullOrWhiteSpace($origName)){throw 'Original-Identitaetsbeleg: nicht-leerer Projektname (name) fehlt.'}
  if(OrdEq $origName $ProjectName){throw 'Original-Projektname ist fuer Matrix-Probelauf gesperrt.'}
 }else{
  $authRead=ReadStrictUtf8Json $AuthorizationFile
  $authFull=$authRead.FullPath
  $authParent=Split-Path -Path $authFull -Parent
  $auth=$authRead.Data
  if($null -eq $auth -or ($auth.schemaVersion -isnot [int] -and $auth.schemaVersion -isnot [long]) -or $auth.schemaVersion -ne 1){throw 'Freigabedatei: schemaVersion muss 1 sein.'}
  if($auth.status -isnot [string] -or !(OrdEq $auth.status 'authorized')){throw 'Freigabedatei ist nicht freigegeben (status muss authorized sein).'}
  if($auth.originalWritesAuthorized -isnot [bool] -or !$auth.originalWritesAuthorized){throw 'Freigabedatei: originalWritesAuthorized muss true sein.'}
  if($auth.originalConfigurationAllowed -isnot [bool] -or !$auth.originalConfigurationAllowed){throw 'Freigabedatei: originalConfigurationAllowed muss true sein.'}
  $tp=$auth.targetProject
  if($null -eq $tp -or $tp -isnot [pscustomobject] -or $tp.cloudId -isnot [string] -or !(OrdEq $tp.cloudId $CloudProjectId) -or $tp.projectName -isnot [string] -or !(OrdEq $tp.projectName $ProjectName) -or $tp.projectType -isnot [string] -or !(OrdEq $tp.projectType 'DesktopCloud') -or $tp.projectName.StartsWith('CitaviBridgeTest-',[StringComparison]::Ordinal)){
   throw 'Freigabedatei: targetProject fehlt oder passt nicht exakt zu CloudProjectId/ProjectName/DesktopCloud (kein Testpraefix).'
  }
  if($null -eq $auth.authorization -or $auth.authorization.confirmedAt -isnot [string] -or [string]::IsNullOrWhiteSpace($auth.authorization.confirmedAt)){throw 'Freigabedatei: authorization.confirmedAt fehlt.'}
  if($auth.authorization.confirmedAt -cnotmatch '(?:Z|[+-]00:00)\z'){throw 'Freigabedatei: authorization.confirmedAt muss ein expliziter UTC-Zeitstempel sein.'}
  $confirmedAt=[DateTimeOffset]::MinValue
  if(![DateTimeOffset]::TryParse($auth.authorization.confirmedAt,[Globalization.CultureInfo]::InvariantCulture,[Globalization.DateTimeStyles]::RoundtripKind,[ref]$confirmedAt) -or $confirmedAt.Offset -ne [TimeSpan]::Zero){throw 'Freigabedatei: authorization.confirmedAt ist kein gueltiger UTC-Zeitstempel.'}
  if($confirmedAt -gt [DateTimeOffset]::UtcNow){throw 'Freigabedatei: authorization.confirmedAt darf nicht in der Zukunft liegen.'}
  $expectedStatement='Ich gebe das Schreiben im Originalmodus fuer das Cloud-Projekt "'+$ProjectName+'" ('+$CloudProjectId+') ausdruecklich frei.'
  if($auth.authorization.statement -isnot [string] -or !(OrdEq $auth.authorization.statement $expectedStatement)){throw 'Freigabedatei: authorization.statement stimmt nicht exakt mit dem verbindlichen Freigabewortlaut ueberein.'}
  if(![string]::IsNullOrWhiteSpace($EvidenceRoot)){
   $evRoot=FullLocalPath $EvidenceRoot
   $canonicalAuth=[IO.Path]::GetFullPath((Join-Path (Join-Path $evRoot 'Nachweise') 'FREIGABE-ORIGINAL.json'))
   if(![string]::Equals($authFull,$canonicalAuth,[StringComparison]::OrdinalIgnoreCase) -or !(OrdEq (Split-Path -Path $authParent -Leaf) 'Nachweise') -or !(OrdEq ([IO.Path]::GetFileName($authFull)) 'FREIGABE-ORIGINAL.json')){
    throw 'Freigabedatei muss exakt unter <EvidenceRoot>\Nachweise\FREIGABE-ORIGINAL.json liegen.'
   }
  }else{
   $repoRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
   $repoParent=Split-Path -Path $repoRoot -Parent
   $wsRoot=if(![string]::IsNullOrWhiteSpace($repoParent)){Split-Path -Path $repoParent -Parent}else{$null}
   if([string]::IsNullOrWhiteSpace($wsRoot) -or !(OrdEq (Split-Path -Path $repoParent -Leaf) 'Quellen')){
    throw 'Ohne explizites -EvidenceRoot ist ausschliesslich das Projektlayout <Projektordner>\Quellen\... mit <Projektordner>\Nachweise\FREIGABE-ORIGINAL.json zulaessig.'
   }
   $evRoot=FullLocalPath $wsRoot
   $canonicalWsAuth=[IO.Path]::GetFullPath((Join-Path (Join-Path $evRoot 'Nachweise') 'FREIGABE-ORIGINAL.json'))
   if(!(Test-Path -LiteralPath $canonicalWsAuth -PathType Leaf) -or ![string]::Equals($authFull,$canonicalWsAuth,[StringComparison]::OrdinalIgnoreCase) -or !(OrdEq (Split-Path -Path $authParent -Leaf) 'Nachweise') -or !(OrdEq ([IO.Path]::GetFileName($authFull)) 'FREIGABE-ORIGINAL.json')){
    throw 'Ohne explizites -EvidenceRoot ist ausschliesslich die massgebliche Projekt-Freigabedatei <Projektordner>\Nachweise\FREIGABE-ORIGINAL.json zulaessig.'
   }
  }
  if(!(Test-Path -LiteralPath $evRoot -PathType Container)){throw 'Freigabedatei: EvidenceRoot-Ordner existiert nicht.'}
  $origAnchorPath=Join-Path $authParent 'Original-Identitaet.xml'
  $origAnchorEl=ReadBoundedXml $origAnchorPath 'Original-Identitaetsbeleg (Nachweise\Original-Identitaet.xml)'
  if($null -eq $origAnchorEl -or !(OrdEq $origAnchorEl.get_Name() 'cloudIdentityInspection') -or ![string]::IsNullOrEmpty($origAnchorEl.NamespaceURI) -or
     !(OrdEq $origAnchorEl.GetAttribute('type') 'DesktopCloud') -or !(OrdEq $origAnchorEl.GetAttribute('readOnlyInspection') 'true') -or
     !(OrdEq $origAnchorEl.GetAttribute('projectMutationAttempted') 'false')){
   throw 'Freigabedatei: gueltiger Original-Identitaetsbeleg (Nachweise\Original-Identitaet.xml) erforderlich.'
  }
  $anchorCloudId=$origAnchorEl.GetAttribute('cloudId')
  $anchorName=$origAnchorEl.GetAttribute('name')
  if($anchorCloudId -cnotmatch '\A[a-z][a-z0-9]{30,60}\z' -or [string]::IsNullOrWhiteSpace($anchorName) -or !(OrdEq $anchorCloudId $CloudProjectId) -or !(OrdEq $anchorName $ProjectName)){
   throw 'Freigabedatei: Nachweise\Original-Identitaet.xml stimmt nicht exakt mit CloudProjectId und ProjectName ueberein.'
  }
  $evRootPrefix=$evRoot.TrimEnd('\')+'\'
  if($null -eq $auth.gates){throw 'Freigabedatei: gates fehlen.'}
  $todayUtc=[DateTime]::UtcNow.Date
  $confirmedDateUtc=$confirmedAt.UtcDateTime.Date
  foreach($gateName in @('G1','G2','G3','G4','G5')){
   $gate=$auth.gates.$gateName
   if($null -eq $gate){throw ('Freigabedatei: Tor '+$gateName+' fehlt.')}
   $gateDate=[DateTime]::MinValue
   if($gate.date -isnot [string] -or $gate.date -cnotmatch '\A\d{4}-\d{2}-\d{2}\z' -or ![DateTime]::TryParseExact($gate.date,'yyyy-MM-dd',[Globalization.CultureInfo]::InvariantCulture,[Globalization.DateTimeStyles]::None,[ref]$gateDate)){throw ('Freigabedatei: Tor '+$gateName+' erfordert gueltiges ISO-Datum yyyy-MM-dd.')}
   if($gateDate.Date -gt $todayUtc){throw ('Freigabedatei: Tor '+$gateName+' darf nicht in der Zukunft liegen.')}
   if($gateDate.Date -gt $confirmedDateUtc){throw ('Freigabedatei: Tor '+$gateName+' darf nicht nach authorization.confirmedAt liegen.')}
   $ev=$gate.evidence
   if($null -eq $ev -or $ev.path -isnot [string] -or [string]::IsNullOrWhiteSpace($ev.path) -or $ev.sha256 -isnot [string] -or $ev.sha256 -cnotmatch '\A[a-f0-9]{64}\z'){throw ('Freigabedatei: Tor '+$gateName+' erfordert evidence.path und gueltigen evidence.sha256 (64 Hex-Zeichen).')}
   $relPath=$ev.path
   if($relPath.StartsWith('\') -or $relPath.StartsWith('/') -or $relPath.Contains(':') -or [IO.Path]::IsPathRooted($relPath)){throw ('Freigabedatei: Tor '+$gateName+' evidence.path muss ein relativer Pfad ohne Laufwerk/UNC/ADS sein.')}
   foreach($part in $relPath.Split([char[]]@('\','/'))){if(OrdEq $part '..'){throw ('Freigabedatei: Tor '+$gateName+' evidence.path darf kein .. enthalten.')}}
   $evFull=FullLocalPath (Join-Path $evRoot $relPath)
   if(!$evFull.StartsWith($evRootPrefix,[StringComparison]::OrdinalIgnoreCase)){throw ('Freigabedatei: Tor '+$gateName+' evidence.path verlaesst EvidenceRoot.')}
   if(!(Test-Path -LiteralPath $evFull -PathType Leaf)){throw ('Freigabedatei: Belegdatei fuer Tor '+$gateName+' nicht gefunden.')}
   $actualHash=(Get-FileHash -LiteralPath $evFull -Algorithm SHA256).Hash.ToLowerInvariant()
   if(!(OrdEq $actualHash $ev.sha256)){throw ('Freigabedatei: SHA-256 fuer Tor '+$gateName+' stimmt nicht mit der Belegdatei ueberein.')}
  }
  foreach($gateName in @('G1','G2','G3','G5')){
   $gate=$auth.gates.$gateName
   if($null -eq $gate -or $gate.status -isnot [string] -or !(OrdEq $gate.status 'passed')){throw ('Freigabedatei: Tor '+$gateName+' muss passed sein.')}
  }
  $g4=$auth.gates.G4
  if($null -eq $g4 -or $g4.status -isnot [string] -or (!(OrdEq $g4.status 'passed') -and !(OrdEq $g4.status 'closed-with-documented-exceptions-accepted'))){throw 'Freigabedatei: Tor G4 ist nicht bestanden oder nicht akzeptiert.'}
  if(OrdEq $g4.status 'closed-with-documented-exceptions-accepted'){
   if($g4.riskAcceptanceConfirmed -isnot [bool] -or !$g4.riskAcceptanceConfirmed){throw 'Freigabedatei: G4 erfordert riskAcceptanceConfirmed=true bei akzeptierten Ausnahmen.'}
  }
 }
}
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$runtime=FullLocalPath $RuntimeDirectory
if(!$ImportSourceDirectory){$ImportSourceDirectory=Join-Path $runtime 'imports'}
$imports=FullLocalPath $ImportSourceDirectory
$bridgeRoot=Join-Path $runtime 'bridge-data'
if($bridgeRoot.Length -gt 130){throw 'Laufzeitpfad zu lang fuer das .NET-Framework-Dateiprotokoll: bridge-data darf hoechstens 130 Zeichen haben. Kuerzeren RuntimeDirectory waehlen.'}
$project='cloud:'+$CloudProjectId
function CsLiteral([string]$value){return '@"'+$value.Replace('"','""')+'"'}
function PsLiteral([string]$value){
 $encoded=[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($value))
 return "([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('"+$encoded+"')))"
}
$tokens=@{
 '{{BRIDGE_ROOT_LITERAL}}'=(CsLiteral $bridgeRoot)
 '{{PROJECT_PATH_LITERAL}}'=(CsLiteral $project)
 '{{PROJECT_NAME_LITERAL}}'=(CsLiteral $ProjectName)
 '{{IMPORT_SOURCE_LITERAL}}'=(CsLiteral $imports)
 '{{CATEGORY_ROOT_LITERAL}}'=(CsLiteral $CategoryRootName)
 '{{PROJECT_TYPE_LITERAL}}'=(CsLiteral 'DesktopCloud')
 '{{CLOUD_ID_LITERAL}}'=(CsLiteral $CloudProjectId)
 '{{LOCAL_MODE_LITERAL}}'='""'
 '{{CLOUD_WRITES_LITERAL}}'=$(if($EnableCloudTestWrites){'true'}else{'false'})
 '{{CLOUD_ORIGINAL_WRITES_LITERAL}}'=$(if($EnableCloudOriginalWrites){'true'}else{'false'})
 '{{PLAN_MAX_FIELD_CHANGES}}'=[string]$MaxFieldChanges
 '{{PLAN_MAX_CATEGORY_ACTIONS}}'=[string]$MaxCategoryActions
 '{{PLAN_MAX_AFFECTED_REFERENCES}}'=[string]$MaxAffectedReferences
 '{{BRIDGE_ROOT_PS}}'=(PsLiteral $bridgeRoot)
 '{{PROJECT_PATH_PS}}'=(PsLiteral $project)
 '{{PROJECT_NAME_PS}}'=(PsLiteral $ProjectName)
 '{{PROJECT_TYPE_PS}}'=(PsLiteral 'DesktopCloud')
 '{{CLOUD_WRITES_PS}}'=$(if($EnableCloudTestWrites){'$true'}else{'$false'})
 '{{CLOUD_ORIGINAL_WRITES_PS}}'=$(if($EnableCloudOriginalWrites){'$true'}else{'$false'})
}
$outputs=@()
foreach($name in 'CitaviBridge.cs','Invoke-CitaviBridge.ps1','Restore-CitaviBridge.ps1'){
 $template=Join-Path $repo ('src\'+$name+'.in')
 $text=[IO.File]::ReadAllText($template)
 if($name -ceq 'CitaviBridge.cs'){
  $upload=[IO.File]::ReadAllText((Join-Path $repo 'src\CloudAttachmentUpload.cs'))
  $upload=[regex]::Replace($upload,'(?m)^using [^;]+;\r?\n','')
  $types=@{Task='System.Threading.Tasks.Task';CancellationToken='System.Threading.CancellationToken';Regex='System.Text.RegularExpressions.Regex';SHA256='System.Security.Cryptography.SHA256'}
  $upload=[regex]::Replace($upload,'\b(Task|CancellationToken|Regex|SHA256)\b',[Text.RegularExpressions.MatchEvaluator]{param($match) $types[$match.Value]})
  $text+="`r`n"+$upload
  $people=[IO.File]::ReadAllText((Join-Path $repo 'src\PeopleEdits.cs'))
  $text+="`r`n"+[regex]::Replace($people,'(?m)^using [^;]+;\r?\n','')
  $relations=[IO.File]::ReadAllText((Join-Path $repo 'src\RelationEdits.cs'))
  $text+="`r`n"+[regex]::Replace($relations,'(?m)^using [^;]+;\r?\n','')
  $readInspect=[IO.File]::ReadAllText((Join-Path $repo 'src\ReadAndInspect.cs'))
  $text+="`r`n"+[regex]::Replace($readInspect,'(?m)^using [^;]+;\r?\n','')
  $knowledgePdf=[IO.File]::ReadAllText((Join-Path $repo 'src\KnowledgeAndPdfEdits.cs'))
  $text+="`r`n"+[regex]::Replace($knowledgePdf,'(?m)^using [^;]+;\r?\n','')
  $organizeStyle=[IO.File]::ReadAllText((Join-Path $repo 'src\OrganizeAndStyleEdits.cs'))
  $text+="`r`n"+[regex]::Replace($organizeStyle,'(?m)^using [^;]+;\r?\n','')
  $plans=[IO.File]::ReadAllText((Join-Path $repo 'src\WritePlans.cs'))
  $text+="`r`n"+[regex]::Replace($plans,'(?m)^using [^;]+;\r?\n','')
 }
 foreach($match in [regex]::Matches($text,'\{\{[A-Z_]+\}\}')){if(!$tokens.ContainsKey($match.Value)){throw 'Nicht aufgeloester Konfigurationsplatzhalter.'}}
 $text=[regex]::Replace($text,'\{\{[A-Z_]+\}\}',[Text.RegularExpressions.MatchEvaluator]{param($match) $tokens[$match.Value]})
 if($name.EndsWith('.ps1')){
  $parsedTokens=$null;$parseErrors=$null
  [void][Management.Automation.Language.Parser]::ParseInput($text,[ref]$parsedTokens,[ref]$parseErrors)
  if($parseErrors.Count){throw ('Generiertes PowerShell-Skript ist nicht parsebar: '+$name+'; '+($parseErrors.Message -join '; '))}
 }
 $destination=Join-Path $runtime $name
 if(Test-Path -LiteralPath $destination){
  $old=[IO.File]::ReadAllText($destination)
  if($old -cne $text){throw "Abweichende generierte Datei vorhanden: $destination. Neuen Laufzeitordner waehlen."}
 }
 $outputs+=@{Path=$destination;Text=$text}
}
$launcherPath=Join-Path $runtime 'Bruecke.ps1'
$launcherText=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Bruecke.ps1'))
$launcherTokens=$null;$launcherErrors=$null
[void][Management.Automation.Language.Parser]::ParseInput($launcherText,[ref]$launcherTokens,[ref]$launcherErrors)
if($launcherErrors.Count){throw 'Der Bruecken-Kurzbefehl ist nicht parsebar.'}
if((Test-Path -LiteralPath $launcherPath) -and [IO.File]::ReadAllText($launcherPath) -cne $launcherText){throw 'Abweichender Bruecken-Kurzbefehl vorhanden; neuen Laufzeitordner waehlen.'}
$outputs+=@{Path=$launcherPath;Text=$launcherText}
$inspectorPath=Join-Path $runtime 'Pruefe-Auftrag.ps1'
$inspectorText=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Pruefe-Auftrag.ps1'))
$inspectorTokens=$null;$inspectorErrors=$null
[void][Management.Automation.Language.Parser]::ParseInput($inspectorText,[ref]$inspectorTokens,[ref]$inspectorErrors)
if($inspectorErrors.Count){throw 'Der lesende Auftragspruefer ist nicht parsebar.'}
if((Test-Path -LiteralPath $inspectorPath) -and [IO.File]::ReadAllText($inspectorPath) -cne $inspectorText){throw 'Abweichender Auftragspruefer vorhanden; neuen Laufzeitordner waehlen.'}
$outputs+=@{Path=$inspectorPath;Text=$inspectorText}
$helpers=@('Lesetest.ps1','Snapshot-vergleichen.ps1','Sicherung-pruefen.ps1','Word-Rueckweg-pruefen.ps1')
if($EnableCloudTestWrites){$helpers+=@('Matrix-befuellen.ps1','Importtest.ps1','Server-Test-vorbereiten.ps1','C5-Plan.ps1','Pruefe-Planarchiv.ps1')}
elseif($EnableCloudOriginalWrites){$helpers+=@('C5-Plan.ps1','Pruefe-Planarchiv.ps1')}
foreach($helper in $helpers){
 $path=Join-Path $runtime $helper;$text=[IO.File]::ReadAllText((Join-Path $PSScriptRoot $helper))
 $helperTokens=$null;$helperErrors=$null
 [void][Management.Automation.Language.Parser]::ParseInput($text,[ref]$helperTokens,[ref]$helperErrors)
 if($helperErrors.Count){throw ('Pruefhelfer nicht parsebar: '+$helper)}
 if((Test-Path -LiteralPath $path) -and [IO.File]::ReadAllText($path) -cne $text){throw ('Abweichender Pruefhelfer vorhanden: '+$helper)}
 $outputs+=@{Path=$path;Text=$text}
}
# No Citavi SDK, login, cloud discovery or project mutation takes place here.
foreach($dir in @($runtime,$imports,$bridgeRoot)){[void][IO.Directory]::CreateDirectory($dir)}
foreach($output in $outputs){if(!(Test-Path -LiteralPath $output.Path)){[IO.File]::WriteAllText($output.Path,$output.Text,[Text.UTF8Encoding]::new($true))}}
$mode=if($EnableCloudOriginalWrites){'CloudOriginalWrites'}elseif($EnableCloudTestWrites){'CloudTestWrites'}else{'CloudReadOnly'}
$settings=[ordered]@{protocolVersion=6;projectPath=$project;projectName=$ProjectName;projectType='DesktopCloud';cloudProjectId=$CloudProjectId;cloudWritesEnabled=[bool]$EnableCloudTestWrites;cloudOriginalWritesEnabled=[bool]$EnableCloudOriginalWrites;cloudTestProjectConfirmed=[bool]$ConfirmCloudTestProject;originalModeMatrixProbe=[bool]$ConfirmOriginalModeMatrixProbe;planMaxFieldChanges=$MaxFieldChanges;planMaxCategoryActions=$MaxCategoryActions;planMaxAffectedReferences=$MaxAffectedReferences;runtimeDirectory=$runtime;bridgeRoot=$bridgeRoot;importSourceDirectory=$imports;categoryRootName=$CategoryRootName;mode=$mode}
$settings|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $runtime 'local-settings.json') -Encoding UTF8
[pscustomobject]@{Macro=Join-Path $runtime 'CitaviBridge.cs';Client=Join-Path $runtime 'Invoke-CitaviBridge.ps1';Settings=Join-Path $runtime 'local-settings.json';Manifest=Join-Path $bridgeRoot 'testproject-session.xml';Project=$project;CloudProjectId=$CloudProjectId;CloudWritesEnabled=[bool]$EnableCloudTestWrites;CloudOriginalWritesEnabled=[bool]$EnableCloudOriginalWrites;Mode=$mode}
