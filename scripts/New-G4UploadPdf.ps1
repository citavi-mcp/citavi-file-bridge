[CmdletBinding()]
param([Parameter(Mandatory)][string]$OutputPath)
$ErrorActionPreference='Stop'

# The image is real uncompressed page content. Its random RGB samples resist
# ordinary lossless compression; size after Citavi rewriting is not guaranteed.
$path=[IO.Path]::GetFullPath($OutputPath)
if($path.StartsWith('\\') -or [IO.Path]::GetExtension($path) -ine '.pdf' -or $path.Substring(2).Contains(':')){throw 'Local .pdf output path required.'}
$parent=[IO.Path]::GetDirectoryName($path)
if(![IO.Directory]::Exists($parent)){throw 'Output parent directory must already exist.'}
$inspect=$parent
while($inspect){
 if([IO.File]::GetAttributes($inspect) -band [IO.FileAttributes]::ReparsePoint){throw 'Redirected output parent forbidden.'}
 $next=[IO.Path]::GetDirectoryName($inspect);if($next -ceq $inspect){break};$inspect=$next
}
$imageLength=4096*2048*3
$pixels=New-Object byte[] $imageLength
$rng=[Security.Cryptography.RandomNumberGenerator]::Create()
try{$rng.GetBytes($pixels)}finally{$rng.Dispose()}
$stream=[IO.File]::Open($path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
try{
 $ascii=[Text.Encoding]::ASCII
 function WriteAscii([string]$Text){$b=$ascii.GetBytes($Text);$stream.Write($b,0,$b.Length)}
 $offsets=New-Object 'Collections.Generic.List[long]';$offsets.Add(0)
 function BeginObject([int]$Id){$offsets.Add($stream.Position);WriteAscii ($Id.ToString([Globalization.CultureInfo]::InvariantCulture)+" 0 obj`n")}
 WriteAscii "%PDF-1.4`n% G4 synthetic upload fixture`n"
 BeginObject 1;WriteAscii "<< /Type /Catalog /Pages 2 0 R >>`nendobj`n"
 BeginObject 2;WriteAscii "<< /Type /Pages /Kids [3 0 R] /Count 1 >>`nendobj`n"
 BeginObject 3;WriteAscii "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R >> /XObject << /Im1 5 0 R >> >> /Contents 6 0 R >>`nendobj`n"
 BeginObject 4;WriteAscii "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>`nendobj`n"
 BeginObject 5;WriteAscii ("<< /Type /XObject /Subtype /Image /Width 4096 /Height 2048 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Length "+$imageLength.ToString([Globalization.CultureInfo]::InvariantCulture)+" >>`nstream`n")
 $stream.Write($pixels,0,$pixels.Length);WriteAscii "`nendstream`nendobj`n"
 $content="0.12 0.20 0.31 rg`nBT /F1 22 Tf 48 774 Td (G4 upload test - synthetic PDF) Tj ET`n0.2 0.2 0.2 rg`nBT /F1 11 Tf 48 746 Td (Only synthetic data. No project content or personal information.) Tj ET`nBT /F1 11 Tf 48 726 Td (24 MiB of uncompressed RGB page content; file stays below 25 MiB.) Tj ET`nq 499 0 0 249.5 48 432 cm /Im1 Do Q`nBT /F1 10 Tf 48 402 Td (Visible random raster for the bounded cloud-upload interruption test.) Tj ET`nBT /F1 10 Tf 48 382 Td (No scripts, attachments, forms or external resources.) Tj ET`nBT /F1 9 Tf 48 48 Td (Synthetic test fixture - page 1 of 1) Tj ET`n"
 BeginObject 6;WriteAscii ("<< /Length "+$ascii.GetByteCount($content).ToString([Globalization.CultureInfo]::InvariantCulture)+" >>`nstream`n");WriteAscii $content;WriteAscii "endstream`nendobj`n"
 BeginObject 7;WriteAscii "<< /Title (G4 upload synthetic test fixture) /Creator (Standalone file bridge fixture generator) >>`nendobj`n"
 $xref=$stream.Position;WriteAscii "xref`n0 8`n0000000000 65535 f `n"
 for($i=1;$i -le 7;$i++){WriteAscii ($offsets[$i].ToString('D10',[Globalization.CultureInfo]::InvariantCulture)+" 00000 n `n")}
 WriteAscii ("trailer`n<< /Size 8 /Root 1 0 R /Info 7 0 R >>`nstartxref`n"+$xref.ToString([Globalization.CultureInfo]::InvariantCulture)+"`n%%EOF`n")
 if($stream.Length -le 24MB -or $stream.Length -gt 25MB){throw 'Generated PDF outside the declared 24-to-25 MiB interval; partial artifact retained for inspection.'}
 $stream.Flush($true)
}finally{$stream.Dispose()}
$info=Get-Item -LiteralPath $path
[pscustomobject]@{state='synthetic-pdf-created-not-imported';file=$path;bytes=$info.Length;sha256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant();pageCount=1;imageBytes=$imageLength;maximumBytes=25MB;projectMutationAttempted=$false;networkFaultAttempted=$false;remoteVerified=$false;gatePassed=$false}
