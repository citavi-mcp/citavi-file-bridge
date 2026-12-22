[CmdletBinding()]
param([Parameter(Mandatory)][string]$OutputDirectory,[Parameter(Mandatory)][ValidateCount(3,3)][string[]]$PdfPaths)
$ErrorActionPreference='Stop'
$output=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
if(Test-Path -LiteralPath $output){throw 'Fixture-Ziel muss neu sein. Teilvorbereitung nicht automatisch wiederholen.'}
$inputs=@();$seen=@{}
foreach($pdf in $PdfPaths){
 $path=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($pdf)
 if(!(Test-Path -LiteralPath $path -PathType Leaf) -or [IO.Path]::GetExtension($path) -ine '.pdf' -or $seen.ContainsKey($path)){throw 'Drei verschiedene vorhandene synthetische PDFs erforderlich.'}
 $seen[$path]=$true
 if((Get-Item -LiteralPath $path).Length -gt 10485760){throw 'Fixture-PDF groesser als 10 MiB.'}
 $bytes=[IO.File]::ReadAllBytes($path)
 if($bytes.Length -lt 10 -or [Text.Encoding]::ASCII.GetString($bytes,0,5) -cne '%PDF-' -or [Text.Encoding]::ASCII.GetString($bytes,[Math]::Max(0,$bytes.Length-1024),[Math]::Min(1024,$bytes.Length)) -notmatch '%%EOF'){throw 'Fixture-PDF ohne PDF-Dateikopf oder EOF-Markierung.'}
 $inputs+=@{bytes=$bytes;sha256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()}
}
# All source validation precedes output creation. These are files only, no SDK/client calls.
[void][IO.Directory]::CreateDirectory($output)
$imports=Join-Path $output 'imports';[void][IO.Directory]::CreateDirectory($imports)
function NewBytes([string]$path,[byte[]]$bytes){$f=[IO.File]::Open($path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None);try{$f.Write($bytes,0,$bytes.Length);$f.Flush($true)}finally{$f.Dispose()}}
function SaveXml($document,[string]$path){$f=[IO.File]::Open($path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None);try{$settings=New-Object Xml.XmlWriterSettings;$settings.Encoding=[Text.UTF8Encoding]::new($false,$true);$settings.Indent=$true;$writer=[Xml.XmlWriter]::Create($f,$settings);try{$document.Save($writer)}finally{$writer.Dispose()}}finally{$f.Dispose()}}
$manifest=[ordered]@{schema=1;state='prepared-only';expectedProjectName='CitaviBridgeTest-Matrix';referenceCount=50;pdfCount=3;projectMutationAttempted=$false;cloudUploadAttempted=$false;records=@();pdfs=@()}
for($i=0;$i -lt 3;$i++){
 $name='matrix-{0:D2}.pdf' -f ($i+1);$path=Join-Path $imports $name
 NewBytes $path $inputs[$i].bytes
 if((Get-FileHash -LiteralPath $path).Hash.ToLowerInvariant() -cne $inputs[$i].sha256){throw 'PDF-Kopie stimmt nicht mit Quelle ueberein.'}
 $manifest.pdfs+=@{path='imports/'+$name;sha256=$inputs[$i].sha256}
}
for($i=1;$i -le 50;$i++){
 $number='{0:D3}' -f $i;$title='Citavi Matrix '+$number
 $d=New-Object Xml.XmlDocument;$d.LoadXml('<record type="Book" />');$record=$d.DocumentElement
 if($i -gt 3){$record.SetAttribute('metadataOnly','true')}
 foreach($pair in @(@('Title',$title),@('Year','2026'),@('Notes',('Synthetische Wiederherstellungspruefung '+$number)))){
  $e=$d.CreateElement('field');$e.SetAttribute('name',$pair[0]);$e.InnerText=$pair[1];[void]$record.AppendChild($e)
 }
 $author=$d.CreateElement('author');$author.SetAttribute('last',('Matrixperson{0:D2}' -f ((($i-1)%10)+1)));$author.SetAttribute('first','Test');[void]$record.AppendChild($author)
 if($i -le 3){$file=$d.CreateElement('file');$file.SetAttribute('source',(Join-Path $imports ('matrix-{0:D2}.pdf' -f $i)));$file.SetAttribute('sha256',$inputs[$i-1].sha256);$file.SetAttribute('notes',('Synthetische Matrix-PDF '+$i));[void]$record.AppendChild($file)}
 $name='record-'+$number+'.xml';$path=Join-Path $output $name;SaveXml $d $path
 $manifest.records+=@{path=$name;title=$title;categoryKey=('p'+((($i-1)%3)+1));sha256=(Get-FileHash -LiteralPath $path).Hash.ToLowerInvariant()}
}
$d=New-Object Xml.XmlDocument;$d.LoadXml('<paths />')
for($i=1;$i -le 3;$i++){$path=$d.CreateElement('path');$path.SetAttribute('key',('p'+$i));foreach($name in @('Matrix Wiederherstellung',(([string][char]0x00a7)+' '+$i+' Matrixkapitel'))){$segment=$d.CreateElement('segment');$segment.InnerText=$name;[void]$path.AppendChild($segment)};[void]$d.DocumentElement.AppendChild($path)}
$categoryFile=Join-Path $output 'category-paths.xml';SaveXml $d $categoryFile
$manifest.categoryPaths=@{path='category-paths.xml';sha256=(Get-FileHash -LiteralPath $categoryFile).Hash.ToLowerInvariant()}
$json=ConvertTo-Json -InputObject $manifest -Depth 6;NewBytes (Join-Path $output 'matrix-manifest.json') ([Text.UTF8Encoding]::new($false,$true).GetBytes($json))
[pscustomobject]@{state='prepared-only';directory=$output;records=50;pdfs=3;categories=3;projectMutationAttempted=$false;cloudUploadAttempted=$false}
