param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $TestDirectory){throw 'TestDirectory must be new.'}
[void][IO.Directory]::CreateDirectory($TestDirectory)
Add-Type -AssemblyName System.IO.Compression
$check=Join-Path $PSScriptRoot '..\scripts\Sicherung-pruefen.ps1'
$script:n=0
function Pass([string]$name){$script:n++;'PASS archive '+$name}
function Require([bool]$yes,[string]$name){if(!$yes){throw $name};Pass $name}
function Make([string]$name,[string[]]$entries){
 $path=Join-Path $TestDirectory $name
 $f=[IO.File]::Open($path,[IO.FileMode]::CreateNew)
 $zip=[IO.Compression.ZipArchive]::new($f,[IO.Compression.ZipArchiveMode]::Create,$false)
 try{foreach($entry in $entries){$e=$zip.CreateEntry($entry,[IO.Compression.CompressionLevel]::NoCompression);$s=$e.Open();try{
  $text=if($entry.EndsWith('.ctv6',[StringComparison]::OrdinalIgnoreCase)){"SQLite format 3`0"+('x'*64)}else{'ARCHIVE-PAYLOAD-SENTINEL '+$entry}
  $bytes=[Text.Encoding]::UTF8.GetBytes($text);$s.Write($bytes,0,$bytes.Length)
 }finally{$s.Dispose()}}}finally{$zip.Dispose()}
 return $path
}
function Reject([string]$path,[string]$label,[hashtable]$extra=@{}){
 $before=(Get-FileHash -LiteralPath $path).Hash;$caught=$false
 try{$null=& $check -ArchivePath $path @extra}catch{$caught=$true}
 if(!$caught){throw ('Accepted bad archive: '+$label)}
 if((Get-FileHash -LiteralPath $path).Hash -cne $before){throw 'Input archive changed'}
 Pass ($label+' rejected without changing input')
}
$valid=Make 'valid.zip' @('Project/Synthetic.ctv6','Project/Citavi Attachments/a.pdf','Project/Citavi Attachments/b.pdf','Project/Citavi Attachments/c.pdf','extra.xml')
$hash=(Get-FileHash -LiteralPath $valid).Hash
$reportPath=Join-Path $TestDirectory 'report.json'
$r=& $check -ArchivePath $valid -ReportPath $reportPath
Require ($r.attachmentCount -eq 3 -and $r.memberCount -eq 5 -and $r.database.name -ceq 'Project/Synthetic.ctv6') 'one database and three attachments counted'
Require ($r.archiveSha256 -ceq $hash.ToLowerInvariant() -and $r.database.sha256.Length -eq 64 -and @($r.attachments|Where-Object {$_.sha256.Length -ne 64}).Count -eq 0) 'archive database and attachment SHA256 available'
Require ($r.crcVerified -and $r.sqliteHeaderVerified -and !$r.databaseOpened -and !$r.extracted -and !$r.titleCountVerified) 'truthful CRC header only no extraction or database access'
[void](Get-Content -LiteralPath $reportPath -Raw|ConvertFrom-Json)
Require ((Get-FileHash -LiteralPath $valid).Hash -ceq $hash) 'valid archive bytes unchanged'
Reject $valid 'existing report refused' @{ReportPath=$reportPath}
Reject $valid 'report cannot overwrite archive' @{ReportPath=$valid}
Reject (Make 'missing.zip' @('Citavi Attachments/a.pdf')) 'missing database'
Reject (Make 'multiple.zip' @('a.ctv6','b.ctv6')) 'multiple databases'
Reject (Make 'duplicate.zip' @('a.ctv6','A.CTV6')) 'case insensitive duplicate'
Reject (Make 'traversal.zip' @('a.ctv6','../outside.txt')) 'parent traversal'
Reject (Make 'absolute.zip' @('a.ctv6','/outside.txt')) 'absolute member'
Reject (Make 'drive.zip' @('a.ctv6','C:/outside.txt')) 'drive member'
Reject (Make 'dots.zip' @('a.ctv6','dir./file.txt')) 'ambiguous Windows path'
Reject (Make 'slashes.zip' @('a.ctv6','dir/file.pdf','dir\file.pdf')) 'separator normalized duplicate'
Reject $valid 'entry count cap' @{MaxEntries=2}
Reject $valid 'uncompressed byte cap' @{MaxUncompressedBytes=16}
$bad=Join-Path $TestDirectory 'bad-crc.zip'
$bytes=[IO.File]::ReadAllBytes($valid);$text=[Text.Encoding]::ASCII.GetString($bytes);$offset=$text.IndexOf('ARCHIVE-PAYLOAD-SENTINEL',[StringComparison]::Ordinal)
if($offset -lt 0){throw 'CRC corruption fixture not found'};$bytes[$offset]=($bytes[$offset] -bxor 1);[IO.File]::WriteAllBytes($bad,$bytes)
Reject $bad 'stored member CRC corruption'
$bad=Join-Path $TestDirectory 'truncated.zip';$bytes=[IO.File]::ReadAllBytes($valid);[IO.File]::WriteAllBytes($bad,$bytes[0..($bytes.Length-10)])
Reject $bad 'truncated archive'
$bad=Make 'wrong-header.zip' @('a.ctv6');$f=[IO.File]::Open($bad,[IO.FileMode]::Open);$zip=[IO.Compression.ZipArchive]::new($f,[IO.Compression.ZipArchiveMode]::Update,$false)
try{$e=$zip.GetEntry('a.ctv6');$s=$e.Open();try{$s.Position=0;$s.WriteByte(0)}finally{$s.Dispose()}}finally{$zip.Dispose()}
Reject $bad 'non SQLite database header'
$bad=Make 'symlink.zip' @('a.ctv6','link');$f=[IO.File]::Open($bad,[IO.FileMode]::Open);$zip=[IO.Compression.ZipArchive]::new($f,[IO.Compression.ZipArchiveMode]::Update,$false)
try{$zip.GetEntry('link').ExternalAttributes=-1577123840}finally{$zip.Dispose()}
Reject $bad 'symbolic link member'
$bad=Make 'ratio.zip' @('a.ctv6');$f=[IO.File]::Open($bad,[IO.FileMode]::Open);$zip=[IO.Compression.ZipArchive]::new($f,[IO.Compression.ZipArchiveMode]::Update,$false)
try{$e=$zip.CreateEntry('compressible.txt',[IO.Compression.CompressionLevel]::Optimal);$s=$e.Open();try{$bytes=[Text.Encoding]::ASCII.GetBytes(('z'*100000));$s.Write($bytes,0,$bytes.Length)}finally{$s.Dispose()}}finally{$zip.Dispose()}
Reject $bad 'compression ratio cap' @{MaxCompressionRatio=2}
$bad=Join-Path $TestDirectory 'encrypted.zip';$bytes=[IO.File]::ReadAllBytes($valid)
$central=-1;for($i=0;$i -lt $bytes.Length-4;$i++){if([BitConverter]::ToUInt32($bytes,$i) -eq 0x02014b50){$central=$i;break}}
if($central -lt 0){throw 'Missing central directory fixture'};$bytes[$central+8]=$bytes[$central+8] -bor 1;[IO.File]::WriteAllBytes($bad,$bytes)
Reject $bad 'encrypted flag'
$bad=Join-Path $TestDirectory 'zip64.zip';$bytes=[IO.File]::ReadAllBytes($valid);$end=$bytes.Length-22;$bytes[$end+8]=255;$bytes[$end+9]=255;$bytes[$end+10]=255;$bytes[$end+11]=255;[IO.File]::WriteAllBytes($bad,$bytes)
Reject $bad 'ZIP64 marker'
Require (@(Get-ChildItem -LiteralPath $TestDirectory -Directory).Count -eq 0) 'no extracted directories'
'RESULT '+$script:n+' archive inspection checks passed; synthetic ZIPs only'
