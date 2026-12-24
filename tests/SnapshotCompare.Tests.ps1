param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $TestDirectory){throw 'New directory required.'};[void][IO.Directory]::CreateDirectory($TestDirectory)
$tool=Join-Path $PSScriptRoot '..\scripts\Snapshot-vergleichen.ps1';$script:n=0
function Check([bool]$ok,[string]$label){if(!$ok){throw $label};$script:n++;'PASS snapshot compare '+$label}
$base='<CitaviExchangeData Version="7.4" ConnectionIdentifier="old" Changeset="1"><ProjectUserSettings><LastReferenceId>r1</LastReferenceId></ProjectUserSettings><Persons><Person id="p1"><LastName>One</LastName></Person><Person id="p2"><LastName>Two</LastName></Person></Persons><Categories><Category id="c1"><Name>Chapter</Name></Category><Category id="c2"><Name>Other</Name></Category></Categories><References><Reference id="r1"><Title>First</Title><Notes>Note</Notes><Year>2026</Year></Reference><Reference id="r2"><Title>Second</Title></Reference></References><ReferenceAuthors><OnetoN>r1;p1;p2</OnetoN></ReferenceAuthors><ReferenceCategories><OnetoN>r1;c1</OnetoN></ReferenceCategories><Locations><Location id="l1"><Address>source.pdf</Address></Location></Locations></CitaviExchangeData>'
$before=Join-Path $TestDirectory 'before.xml';[IO.File]::WriteAllText($before,$base,[Text.UTF8Encoding]::new($false))
function RunComparison([string]$name,[string]$text){$path=Join-Path $TestDirectory ($name+'.xml');[IO.File]::WriteAllText($path,$text,[Text.UTF8Encoding]::new($false));return & $tool -Before $before -After $path}
$r=RunComparison 'same' $base
Check ($r.control.metadataEqual -and !$r.control.remoteVerified -and !$r.control.pdfBytesVerified -and $r.data.beforeReferenceCount -eq 2) 'identical metadata without remote or PDF byte claims'
$r=RunComparison 'transport' ($base.Replace('ConnectionIdentifier="old"','ConnectionIdentifier="new"').Replace('Changeset="1"','Changeset="8"').Replace('<LastReferenceId>r1</LastReferenceId>','<LastReferenceId>r2</LastReferenceId>'))
Check ($r.control.metadataEqual -and @($r.data.transportDifferences).Count -eq 3) 'connection changeset and UI settings differences explicitly reported separately'
foreach($case in @(@('title','<Title>First</Title>','<Title>Changed</Title>'),@('notes','<Notes>Note</Notes>','<Notes>Changed</Notes>'),@('year','<Year>2026</Year>','<Year>2025</Year>'),@('person','<LastName>One</LastName>','<LastName>Changed</LastName>'),@('category','<Name>Chapter</Name>','<Name>Changed</Name>'),@('link','r1;c1','r1;c2'),@('author-order','r1;p1;p2','r1;p2;p1'),@('attachment','source.pdf','different.pdf'))){
 $r=RunComparison $case[0] ($base.Replace($case[1],$case[2]));Check (!$r.control.metadataEqual -and $r.data.differenceCount -ge 1) ($case[0]+' difference detected')
}
$r=RunComparison 'new-id' ($base.Replace('id="r1"','id="r3"'))
Check (!$r.control.metadataEqual -and $r.data.missingReferenceIds -contains 'r1' -and $r.data.addedReferenceIds -contains 'r3') 'changed reference ID reported as missing and added'
$reordered=$base.Replace('<Reference id="r1"><Title>First</Title><Notes>Note</Notes><Year>2026</Year></Reference><Reference id="r2"><Title>Second</Title></Reference>','<Reference id="r2"><Title>Second</Title></Reference><Reference id="r1"><Title>First</Title><Notes>Note</Notes><Year>2026</Year></Reference>')
$r=RunComparison 'order' $reordered;Check $r.control.metadataEqual 'reference collection order does not change identity comparison'
$r=RunComparison 'attribute-order' ($base.Replace('Version="7.4" ConnectionIdentifier="old" Changeset="1"','Changeset="1" ConnectionIdentifier="old" Version="7.4"'));Check $r.control.metadataEqual 'attribute ordering canonicalized'
$after=Join-Path $TestDirectory 'truncated.xml';[IO.File]::WriteAllText($after,$base.Replace('<Title>First</Title>','<Title>Changed</Title>').Replace('<Title>Second</Title>','<Title>Changed second</Title>'))
$r=& $tool -Before $before -After $after -MaxDifferences 1
Check (!$r.control.metadataEqual -and $r.control.differencesTruncated -and $r.data.differenceCount -eq 2 -and @($r.data.differences).Count -eq 1) 'difference display cap never hides inequality'
$beforeHash=(Get-FileHash -LiteralPath $before).Hash;$afterHash=(Get-FileHash -LiteralPath $after).Hash;$report=Join-Path $TestDirectory 'report.json';$null=& $tool -Before $before -After $after -ReportPath $report
Check ((Get-FileHash -LiteralPath $before).Hash -ceq $beforeHash -and (Get-FileHash -LiteralPath $after).Hash -ceq $afterHash) 'inputs unchanged and report written separately'
$failed=$false;try{$null=& $tool -Before $before -After $after -ReportPath $report}catch{$failed=$true};Check $failed 'existing report not overwritten'
foreach($case in @(@('dtd','<!DOCTYPE CitaviExchangeData [<!ENTITY x "bad">]><CitaviExchangeData>&x;</CitaviExchangeData>'),@('wrong-root','<Project/>'),@('namespace','<CitaviExchangeData xmlns="urn:other"/>'),@('duplicate',$base.Replace('id="r2"','id="r1"')))){
 $path=Join-Path $TestDirectory ($case[0]+'.xml');[IO.File]::WriteAllText($path,$case[1]);$failed=$false;try{$null=& $tool -Before $before -After $path}catch{$failed=$true};Check $failed ($case[0]+' rejected')
}
$r=RunComparison 'mixed' ($base.Replace('<Persons>','<Persons>MEANINGFUL MIXED TEXT'));Check (!$r.control.metadataEqual) 'mixed group text is preserved rather than silently ignored'
$r=RunComparison 'group-attribute' ($base.Replace('<Persons>','<Persons changed="true">'));Check (!$r.control.metadataEqual) 'collection attributes are not silently ignored'
Add-Type -AssemblyName System.IO.Compression
function MakeArchive([string]$name,[string]$pdfName,[string]$payload){
 $path=Join-Path $TestDirectory ($name+'.ctv6archive');$stream=[IO.File]::Open($path,[IO.FileMode]::CreateNew);$zip=[IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Create,$false)
 try{
  $db=$zip.CreateEntry('Synthetic.ctv6');$s=$db.Open();$bytes=[Text.Encoding]::ASCII.GetBytes("SQLite format 3`0SYNTHETIC HEADER ONLY");try{$s.Write($bytes,0,$bytes.Length)}finally{$s.Dispose()}
  if($pdfName){$entry=$zip.CreateEntry('Citavi Attachments/'+$pdfName);$s=$entry.Open();$bytes=[Text.Encoding]::ASCII.GetBytes($payload);try{$s.Write($bytes,0,$bytes.Length)}finally{$s.Dispose()}}
 }finally{$zip.Dispose();$stream.Dispose()};return $path
}
$z1=MakeArchive 'archive-before' 'first.pdf' '%PDF-1.4 synthetic bytes'
$z2=MakeArchive 'archive-same' 'renamed.pdf' '%PDF-1.4 synthetic bytes'
$z3=MakeArchive 'archive-changed' 'first.pdf' '%PDF-1.4 changed bytes'
$z4=MakeArchive 'archive-missing' '' ''
$r=& $tool -Before $before -After $before -BeforeArchive $z1 -AfterArchive $z2 -ExpectedAttachments 1
Check ($r.control.metadataEqual -and $r.control.pdfBytesVerified -and $r.control.attachmentBytesEqual -and $r.control.expectedAttachmentCountMatched -and !$r.control.remoteVerified -and !$r.data.archives.databaseIntegrityVerified) 'fresh archive bytes match despite renamed member without server or database claims'
$r=& $tool -Before $before -After $before -BeforeArchive $z1 -AfterArchive $z3 -ExpectedAttachments 1
Check (!$r.control.attachmentBytesEqual -and $r.control.metadataEqual) 'changed attachment bytes detected independently of unchanged metadata'
$r=& $tool -Before $before -After $before -BeforeArchive $z1 -AfterArchive $z4 -ExpectedAttachments 1
Check (!$r.control.attachmentBytesEqual -and !$r.control.expectedAttachmentCountMatched) 'missing attachment detected with count mismatch'
$r=& $tool -Before $before -After $before -BeforeArchive $z1 -AfterArchive $z2 -ExpectedAttachments 3
Check ($r.control.attachmentBytesEqual -and !$r.control.expectedAttachmentCountMatched) 'equal archives do not satisfy incorrect required attachment count'
$r=& $tool -Before $before -After $before -BeforeArchive $z1 -AfterArchive $z2
Check ($r.control.attachmentBytesEqual -and $null -eq $r.control.expectedAttachmentCountMatched) 'without an expected count no match is claimed'
$failed=$false;try{$null=& $tool -Before $before -After $before -BeforeArchive $z1}catch{$failed=$true};Check $failed 'one-sided archive comparison rejected'
$failed=$false;try{$null=& $tool -Before $before -After $before -ExpectedAttachments 3}catch{$failed=$true};Check $failed 'attachment count cannot be asserted without inspecting archives'
function PairArchive([string]$name,[string]$prefix,[bool]$swapped=$false){
 $path=Join-Path $TestDirectory ($name+'.ctv6archive');$stream=[IO.File]::Open($path,[IO.FileMode]::CreateNew);$zip=[IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Create,$false)
 try{foreach($row in @(@('Synthetic.ctv6',"SQLite format 3`0SYNTHETIC DATABASE HEADER"),@('Citavi Attachments/a.pdf',$(if($swapped){'%PDF-SECOND'}else{'%PDF-FIRST'})),@('Citavi Attachments/b.pdf',$(if($swapped){'%PDF-FIRST'}else{'%PDF-SECOND'})))){$entry=$zip.CreateEntry($prefix+$row[0]);$s=$entry.Open();$bytes=[Text.Encoding]::ASCII.GetBytes($row[1]);try{$s.Write($bytes,0,$bytes.Length)}finally{$s.Dispose()}}}finally{$zip.Dispose();$stream.Dispose()};return $path
}
$pair1=PairArchive 'pair-before' 'OldProject/'
$pair2=PairArchive 'pair-swapped' 'NewProject/' $true
$pair3=PairArchive 'pair-same' 'NewProject/'
$r=& $tool -Before $before -After $before -BeforeArchive $pair1 -AfterArchive $pair2 -ExpectedAttachments 2
Check ($r.control.metadataEqual -and $r.control.attachmentBytesEqual -and $r.control.expectedAttachmentCountMatched -and $r.control.PSObject.Properties['attachmentPathsAndBytesEqual'] -and !$r.control.attachmentPathsAndBytesEqual) 'swapped PDF bytes cannot pass path-bound attachment comparison despite equal byte multiset'
Check (!$r.control.titleAttachmentMappingVerified -and !$r.control.restorationVerified -and $r.control.PSObject.Properties['restorationVerified']) 'archive byte checks never claim full title mapping or restoration'
$r=& $tool -Before $before -After $before -BeforeArchive $pair1 -AfterArchive $pair3 -ExpectedAttachments 2
Check ($r.control.attachmentPathsAndBytesEqual -and $r.control.attachmentBytesEqual) 'outer archive project directory may change while relative attachment paths and bytes match'
$r=& $tool -Before $before -After $before -BeforeArchive $z1 -AfterArchive $z2 -ExpectedAttachments 1
Check ($r.control.attachmentBytesEqual -and !$r.control.attachmentPathsAndBytesEqual) 'renamed attachment remains an unresolved path difference despite equal bytes'
'RESULT '+$script:n+' snapshot comparison checks passed; synthetic XML and ZIP fixtures only'
