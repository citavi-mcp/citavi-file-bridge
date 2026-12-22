[CmdletBinding()]
param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $TestDirectory){throw 'New test directory required.'}
[void][IO.Directory]::CreateDirectory($TestDirectory)
$script:checks=0
function Check([bool]$Value,[string]$Label){if(!$Value){throw ('FAIL '+$Label)};$script:checks++;'PASS upload PDF '+$Label}
function Throws([scriptblock]$Action,[string]$Label){$failed=$false;try{& $Action|Out-Null}catch{$failed=$true};Check $failed $Label}
$generator=Join-Path $PSScriptRoot '..\scripts\New-G4UploadPdf.ps1'
$path=Join-Path $TestDirectory 'G4-Upload-25MiB.pdf'
$result=& $generator -OutputPath $path
Check ($result.state -ceq 'synthetic-pdf-created-not-imported' -and !$result.projectMutationAttempted -and !$result.networkFaultAttempted -and !$result.gatePassed) 'creation truthfully reports no project or network action'
Check ($result.bytes -gt 24MB -and $result.bytes -le 25MB -and $result.imageBytes -eq 24MB) 'file and real image payload satisfy 25 MiB cap'
Check ($result.sha256 -ceq (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()) 'output hash matches exact artifact bytes'
$f=[IO.File]::OpenRead($path)
try{
 function ReadAsciiAt([long]$At,[int]$Count){[void]$f.Seek($At,[IO.SeekOrigin]::Begin);$bytes=New-Object byte[] $Count;$got=$f.Read($bytes,0,$Count);return [Text.Encoding]::ASCII.GetString($bytes,0,$got)}
 Check ((ReadAsciiAt 0 9) -ceq "%PDF-1.4`n") 'PDF header is at byte zero'
 $tail=ReadAsciiAt ($f.Length-400) 400
 Check ($tail -match 'startxref\n([0-9]+)\n%%EOF\n\z') 'EOF and startxref are terminal, not padding after EOF'
 $xref=[long]$Matches[1];$table=ReadAsciiAt $xref 260
 Check ($table.StartsWith("xref`n0 8`n")) 'startxref points to the actual eight-entry table'
 $entries=[regex]::Matches($table,'(?m)^([0-9]{10}) 00000 n $')
 Check ($entries.Count -eq 7) 'all seven in-use object entries present'
 $offsets=@(0L)+@($entries|ForEach-Object {[long]$_.Groups[1].Value})
 foreach($i in 1..7){Check ((ReadAsciiAt $offsets[$i] 8).StartsWith(($i.ToString()+" 0 obj`n"))) ('xref object '+$i+' points to its exact object header')}
 $catalog=ReadAsciiAt $offsets[1] ([int]($offsets[2]-$offsets[1]))
 Check ($catalog -match '/Type /Catalog /Pages 2 0 R' -and $catalog -notmatch '/OpenAction|/AA|/JavaScript|/Names') 'catalog contains no active actions or embedded resources'
 $page=ReadAsciiAt $offsets[3] ([int]($offsets[4]-$offsets[3]))
 Check ($page -match '/Im1 5 0 R' -and $page -match '/Contents 6 0 R' -and $page -notmatch '/Annots|/AcroForm') 'image and text are real page resources without forms'
 $imageHeader=ReadAsciiAt $offsets[5] 220
 Check ($imageHeader -match '/Width 4096 /Height 2048 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Length 25165824 >>\nstream\n') 'image stream declares exact uncompressed RGB payload'
 $start=$offsets[5]+$imageHeader.IndexOf("stream`n")+7
 Check ((ReadAsciiAt ($start+24MB) 19) -ceq "`nendstream`nendobj`n6") 'image payload length ends exactly at object boundary'
 $content=ReadAsciiAt $offsets[6] ([int]($offsets[7]-$offsets[6]))
 Check ($content -match 'G4 upload test - synthetic PDF' -and $content -match '/Im1 Do' -and $content -match 'page 1 of 1') 'readable label and image rendering commands present'
 [void]$f.Seek($start,[IO.SeekOrigin]::Begin);$sample=New-Object byte[] 1048576;[void]$f.Read($sample,0,$sample.Length)
 $compressed=New-Object IO.MemoryStream;$deflate=New-Object IO.Compression.DeflateStream($compressed,[IO.Compression.CompressionMode]::Compress,$true)
 try{$deflate.Write($sample,0,$sample.Length)}finally{$deflate.Dispose()}
 try{Check ($compressed.Length -ge ($sample.Length*0.98)) 'random page sample resists ordinary lossless compression'}finally{$compressed.Dispose()}
}finally{$f.Dispose()}
$beforeHash=$result.sha256
Throws {& $generator -OutputPath $path} 'existing artifact cannot be overwritten'
Check ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() -ceq $beforeHash) 'failed overwrite retains exact original bytes'
Throws {& $generator -OutputPath (Join-Path $TestDirectory 'bad.txt')} 'non-PDF extension rejected'
Check (!(Test-Path -LiteralPath (Join-Path $TestDirectory 'bad.txt'))) 'rejected extension creates no artifact'
Throws {& $generator -OutputPath (Join-Path $TestDirectory 'missing\test.pdf')} 'missing parent directory rejected'
Throws {& $generator -OutputPath '\\example.invalid\share\test.pdf'} 'UNC path rejected before any remote filesystem call'
'RESULT '+$script:checks+' upload PDF checks passed; synthetic files only, no SDK, Citavi or network operations'
