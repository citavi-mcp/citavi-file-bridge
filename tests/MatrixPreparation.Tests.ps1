param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $TestDirectory){throw 'Test directory must be new.'}
[void][IO.Directory]::CreateDirectory($TestDirectory)
$prepare=Join-Path $PSScriptRoot '..\scripts\Prepare-CloudMatrix.ps1'
$pdfs=@();for($i=1;$i -le 3;$i++){$p=Join-Path $TestDirectory ('source-'+$i+'.pdf');[IO.File]::WriteAllText($p,"%PDF-1.4`nSYNTHETIC FIXTURE $i`n%%EOF",[Text.Encoding]::ASCII);$pdfs+=$p}
$before=@($pdfs|ForEach-Object {(Get-FileHash -LiteralPath $_).Hash})
$script:n=0
function Check([bool]$ok,[string]$name){if(!$ok){throw $name};$script:n++;'PASS matrix preparation '+$name}
$out=Join-Path $TestDirectory ('fixture-'+[char]0x00dc+' test')
$r=& $prepare -OutputDirectory $out -PdfPaths $pdfs
Check ($r.records -eq 50 -and $r.pdfs -eq 3 -and $r.state -ceq 'prepared-only' -and !$r.projectMutationAttempted -and !$r.cloudUploadAttempted) 'honest offline preparation result'
$m=Get-Content -LiteralPath (Join-Path $out 'matrix-manifest.json') -Raw|ConvertFrom-Json
Check (@($m.records).Count -eq 50 -and @($m.pdfs).Count -eq 3 -and $m.expectedProjectName -ceq 'CitaviBridgeTest-Matrix') 'manifest describes synthetic matrix'
$titles=@();$authors=@();$withFiles=0
foreach($item in $m.records){
 $path=Join-Path $out $item.path;[xml]$d=[IO.File]::ReadAllText($path)
 if((Get-FileHash -LiteralPath $path).Hash.ToLowerInvariant() -cne $item.sha256){throw 'Record hash mismatch'}
 if($d.record.type -cne 'Book' -or @($d.record.field).Count -ne 3 -or !$d.record.SelectSingleNode('field[@name="Notes"]')){throw 'Incomplete record'}
 $titles+=$d.record.SelectSingleNode('field[@name="Title"]').InnerText;$authors+=$d.record.author.last
 if($d.record.file){$withFiles++;$source=[string]$d.record.file.source;if(!(Test-Path -LiteralPath $source) -or (Get-FileHash -LiteralPath $source).Hash.ToLowerInvariant() -cne $d.record.file.sha256){throw 'PDF source/hash mismatch'}}
 elseif($d.record.metadataOnly -cne 'true'){throw 'Explicit metadataOnly required without PDF'}
}
Check (@($titles|Select-Object -Unique).Count -eq 50) 'fifty unique titles with notes and verified record hashes'
Check (@($authors|Select-Object -Unique).Count -eq 10) 'ten synthetic people reused'
Check ($withFiles -eq 3) 'exactly three PDF attachment inputs'
[xml]$paths=[IO.File]::ReadAllText((Join-Path $out 'category-paths.xml'))
Check (@($paths.paths.path).Count -eq 3 -and @($paths.paths.path|Where-Object {@($_.segment).Count -ne 2}).Count -eq 0) 'three chapter paths each with two segments'
Check ((Get-FileHash -LiteralPath (Join-Path $out $m.categoryPaths.path)).Hash.ToLowerInvariant() -ceq $m.categoryPaths.sha256) 'category plan hash verified'
$copies=@($m.pdfs|ForEach-Object {(Get-FileHash -LiteralPath (Join-Path $out $_.path)).Hash})
Check (@(Compare-Object $before $copies).Count -eq 0) 'source PDF bytes copied without alteration'
$after=@($pdfs|ForEach-Object {(Get-FileHash -LiteralPath $_).Hash})
Check (@(Compare-Object $before $after).Count -eq 0) 'input files unchanged'
$refused=$false;try{$null=& $prepare -OutputDirectory $out -PdfPaths $pdfs}catch{$refused=$true}
Check $refused 'existing output refused instead of repeated preparation'
$missing=Join-Path $TestDirectory 'missing-output';$refused=$false;try{$null=& $prepare -OutputDirectory $missing -PdfPaths @($pdfs[0],$pdfs[1],(Join-Path $TestDirectory 'absent.pdf'))}catch{$refused=$true}
Check ($refused -and !(Test-Path -LiteralPath $missing)) 'missing source rejected before output creation'
$duplicate=Join-Path $TestDirectory 'duplicate-output';$refused=$false;try{$null=& $prepare -OutputDirectory $duplicate -PdfPaths @($pdfs[0],$pdfs[0],$pdfs[1])}catch{$refused=$true}
Check ($refused -and !(Test-Path -LiteralPath $duplicate)) 'duplicate sources rejected before output creation'
$invalid=Join-Path $TestDirectory 'invalid.pdf';[IO.File]::WriteAllText($invalid,'not a pdf')
$invalidOut=Join-Path $TestDirectory 'invalid-output';$refused=$false;try{$null=& $prepare -OutputDirectory $invalidOut -PdfPaths @($pdfs[0],$pdfs[1],$invalid)}catch{$refused=$true}
Check ($refused -and !(Test-Path -LiteralPath $invalidOut)) 'invalid PDF markers rejected before output creation'
$large=Join-Path $TestDirectory 'large.pdf';$stream=[IO.File]::Open($large,[IO.FileMode]::CreateNew);try{$stream.SetLength(10485761)}finally{$stream.Dispose()}
$largeOut=Join-Path $TestDirectory 'large-output';$refused=$false;try{$null=& $prepare -OutputDirectory $largeOut -PdfPaths @($pdfs[0],$pdfs[1],$large)}catch{$refused=$true}
Check ($refused -and !(Test-Path -LiteralPath $largeOut)) 'oversized PDF rejected before output creation'
$text=[IO.File]::ReadAllText($prepare)
Check ($text -notmatch 'SwissAcademic|Invoke-CitaviBridge|CitaviBridge\.cs|Start-Process|WebClient|HttpClient') 'preparation has no SDK client app or network entrypoint'
'RESULT '+$script:n+' matrix preparation checks passed; files only'
