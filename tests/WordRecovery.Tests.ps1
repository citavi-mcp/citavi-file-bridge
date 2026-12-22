param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $TestDirectory){throw 'New test directory required.'};[void][IO.Directory]::CreateDirectory($TestDirectory)
Add-Type -AssemblyName System.IO.Compression
$tool=Join-Path $PSScriptRoot '..\scripts\Word-Rueckweg-pruefen.ps1';$script:n=0;$script:hashes=@{}
function Check([bool]$ok,[string]$label){if(!$ok){throw $label};$script:n++;'PASS word recovery '+$label}
function Track([string]$path){$script:hashes[$path]=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash;return $path}
$cloudOld='h'+('1'*30);$cloudNew='j'+('2'*30);$id1='10000000-0000-0000-0000-000000000001';$id2='10000000-0000-0000-0000-000000000002';$missing='10000000-0000-0000-0000-000000000003'
$w='http://schemas.openxmlformats.org/wordprocessingml/2006/main'
function XmlText([string]$value){return [Security.SecurityElement]::Escape($value)}
function JsonCode($payload){$json=ConvertTo-Json -InputObject $payload -Depth 15 -Compress;$base64=[Convert]::ToBase64String([Text.UTF8Encoding]::new($false,$true).GetBytes($json));return ' ADDIN CitaviPlaceholder{'+$base64+'} '}
function Citation([string[]]$ids,[string]$format='normal',$cached=$null){
 $entries=@();foreach($id in $ids){$entry=@{ReferenceId=$id};if($cached){$entry.Reference=$cached};$entries+=@($entry)}
 $code=JsonCode @{Entries=$entries}
 if($format -eq 'simple'){return '<w:p><w:fldSimple w:instr="'+(XmlText $code)+'"/></w:p>'}
 if($format -eq 'split'){$half=[int][Math]::Floor($code.Length/2);return '<w:p><w:r><w:instrText>'+ (XmlText $code.Substring(0,$half))+'</w:instrText></w:r><w:r><w:instrText>'+(XmlText $code.Substring($half))+'</w:instrText></w:r></w:p>'}
 return '<w:p><w:r><w:instrText>'+(XmlText $code)+'</w:instrText></w:r></w:p>'
}
function FieldCode([string]$code){return '<w:p><w:r><w:instrText>'+(XmlText $code)+'</w:instrText></w:r></w:p>'}
function PropertyXml([string]$binding,[bool]$duplicate=$false){
 $p='<property name="CitaviDocumentProperty_8" pid="2" fmtid="{00000000-0000-0000-0000-000000000000}"><vt:lpwstr>'+(XmlText $binding)+'</vt:lpwstr></property>'
 if($duplicate){$p+=$p}
 return '<Properties xmlns="http://schemas.openxmlformats.org/officeDocument/2006/custom-properties" xmlns:vt="http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes">'+$p+'</Properties>'
}
function Zip([string]$name,$entries){
 $path=Join-Path $TestDirectory ($name+'.docx');$stream=[IO.File]::Open($path,[IO.FileMode]::CreateNew);$zip=[IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Create,$false)
 try{foreach($row in $entries){$entry=$zip.CreateEntry($row.name,[IO.Compression.CompressionLevel]::NoCompression);$f=$entry.Open();try{if($null -ne $row.bytes){[byte[]]$bytes=$row.bytes}else{[byte[]]$bytes=[Text.UTF8Encoding]::new($false,$true).GetBytes([string]$row.text)};$f.Write($bytes,0,$bytes.Length)}finally{$f.Dispose()}}}finally{$zip.Dispose();$stream.Dispose()}
 return Track $path
}
function Docx([string]$name,[string]$paragraphs,[string]$binding=$cloudNew,[hashtable]$parts=@{},[bool]$duplicateProperty=$false){
 $entries=@(@{name='word/document.xml';text=('<w:document xmlns:w="'+$w+'"><w:body>'+$paragraphs+'</w:body></w:document>')})
 if($binding){$entries+=@{name='docProps/custom.xml';text=(PropertyXml $binding $duplicateProperty)}}
 foreach($part in $parts.Keys){$entries+=@{name=$part;text=('<w:root xmlns:w="'+$w+'">'+$parts[$part]+'</w:root>')}}
 return Zip $name $entries
}
$snapshotBase='<CitaviExchangeData ConnectionIdentifier="BINDING"><References><Reference id="'+$id1+'"><StaticIDs>["20000000-0000-0000-0000-000000000001"]</StaticIDs><Title>One</Title><Year>2026</Year><Edition>2</Edition><ReferenceType>Book</ReferenceType><Doi>10.1000/one</Doi><Isbn>9780000000001</Isbn></Reference><Reference id="'+$id2+'"><StaticIDs>["20000000-0000-0000-0000-000000000002"]</StaticIDs><Title>Two</Title><Year>2026</Year><ReferenceType>Book</ReferenceType></Reference></References></CitaviExchangeData>'
function Snapshot([string]$name,[string]$binding=$cloudNew,[string]$text=''){
 $path=Join-Path $TestDirectory ($name+'.xml');if(!$text){$text=$snapshotBase.Replace('BINDING',(XmlText $binding))};[IO.File]::WriteAllText($path,$text,[Text.UTF8Encoding]::new($false,$true));return Track $path
}
$oldSnapshot=Snapshot 'before' $cloudOld;$newSnapshot=Snapshot 'after';$before=Docx 'before' (Citation @($id1,$id2)) $cloudOld;$after=Docx 'after' (Citation @($id1,$id2)) ('cloud:'+$cloudNew)
function Run([string]$doc=$after,[string]$snapshot=$newSnapshot){return & $tool -BeforeDocx $before -AfterDocx $doc -BeforeSnapshot $oldSnapshot -AfterSnapshot $snapshot}
$r=Run
Check ($r.control.readyForHumanVerification -and $r.control.beforeBindingMatches -and $r.control.afterBindingMatches -and $r.control.property8Changed -and !$r.control.wordRenderedCitationsVerified -and !$r.control.remoteVerified -and !$r.control.projectMutationAttempted) 'matching changed cloud binding permits human verification without rendered or remote claims'
$same=Docx 'same' (Citation @($id1,$id2)) $cloudOld;$r=& $tool -BeforeDocx $before -AfterDocx $same -BeforeSnapshot $oldSnapshot -AfterSnapshot $oldSnapshot
Check ($r.control.readyForHumanVerification -and !$r.control.property8Changed) 'unchanged binding and citation sequence remain valid'
$doc=Docx 'word-cloud-property' (Citation @($id1,$id2)) ('CloudProjectKey='+$cloudNew+'; ProjectName=Matrix test');$r=Run $doc
Check ($r.control.readyForHumanVerification -and $r.control.afterBindingMatches) 'actual Word cloud property format resolves exact project key'
foreach($case in @(
 @('property-wrong-key',('CloudProjectKey='+$cloudOld+'; ProjectName=Matrix test')),
 @('property-duplicate-key',('CloudProjectKey='+$cloudNew+'; ProjectName=Matrix test; CloudProjectKey='+$cloudOld)),
 @('property-empty-name',('CloudProjectKey='+$cloudNew+'; ProjectName=   ')),
 @('property-prefix',('junk CloudProjectKey='+$cloudNew+'; ProjectName=Matrix test')),
 @('property-suffix',('CloudProjectKey='+$cloudNew+'; ProjectName=Matrix test; junk')),
 @('property-newline',('CloudProjectKey='+$cloudNew+'; ProjectName=Matrix'+"`n"+'test')),
 @('property-upper-key',('CloudProjectKey='+$cloudNew.ToUpperInvariant()+'; ProjectName=Matrix test'))
)){$doc=Docx $case[0] (Citation @($id1,$id2)) $case[1];$r=Run $doc;Check (!$r.control.readyForHumanVerification -and !$r.control.afterBindingMatches) ($case[0]+' fails closed')}
foreach($case in @(@('deleted',@($id1)),@('extra',@($id1,$id2,$id1)),@('reordered',@($id2,$id1)))){$doc=Docx $case[0] (Citation $case[1]);$r=Run $doc;Check (!$r.control.readyForHumanVerification -and !$r.control.citationSequencePreserved) ($case[0]+' citation sequence prevents readiness')}
foreach($field in @('Title','Year','Edition','ReferenceType','Doi','Isbn')){
 $text=$snapshotBase.Replace('BINDING',$cloudNew);switch($field){Title {$text=$text.Replace('<Title>One</Title>','<Title>Other</Title>')};Year {$text=$text.Replace('<Year>2026</Year>','<Year>2025</Year>')};Edition {$text=$text.Replace('<Edition>2</Edition>','<Edition>3</Edition>')};ReferenceType {$text=$text.Replace('<ReferenceType>Book</ReferenceType>','<ReferenceType>BookEdited</ReferenceType>')};Doi {$text=$text.Replace('10.1000/one','10.1000/changed')};Isbn {$text=$text.Replace('9780000000001','9780000000002')}}
 $snap=Snapshot ('changed-'+$field) $cloudNew $text;$r=Run $after $snap;Check (!$r.control.readyForHumanVerification -and @($r.data.identityChanges|Where-Object {$_.id -ceq $id1}).Count -gt 0) ($field+' identity change detected despite preserved ID')
}
$doc=Docx 'unresolved' (Citation @($id1,$missing));$r=Run $doc;Check (!$r.control.readyForHumanVerification -and @($r.data.after.issues|Where-Object {$_.code -ceq 'unresolved-reference'}).Count -eq 1) 'unresolved title ID blocks readiness'
$doc=Docx 'cache-conflict' (Citation @($id1,$id2) 'normal' @{Title='Wrong cached title'});$r=Run $doc;Check (!$r.control.readyForHumanVerification -and @($r.data.after.issues|Where-Object {$_.code -ceq 'cached-metadata-conflict'}).Count -gt 0) 'cached title conflicts are reported'
$withoutTitle=Snapshot 'missing-title' $cloudNew ($snapshotBase.Replace('BINDING',$cloudNew).Replace('<Title>One</Title>',''))
$doc=Docx 'cache-field-missing' (Citation @($id1,$id2) 'normal' @{Title='One'});$r=Run $doc $withoutTitle;Check (!$r.control.readyForHumanVerification -and @($r.data.after.issues|Where-Object {$_.code -ceq 'cached-metadata-conflict'}).Count -gt 0) 'cached nonempty field missing from snapshot is a conflict'
$doc=Docx 'cache-nonstring' (Citation @($id1,$id2) 'normal' @{Title=7});$r=Run $doc;Check (!$r.control.readyForHumanVerification -and @($r.data.after.issues).Count -gt 0) 'nonstring cache identity cannot imply readiness'
foreach($case in @(@('cache-zero',0),@('cache-false',$false))){$doc=Docx $case[0] (Citation @($id1,$id2) 'normal' @{Title=$case[1]});$r=Run $doc;Check (!$r.control.readyForHumanVerification -and @($r.data.after.issues).Count -gt 0) ($case[0]+' is invalid data rather than an empty string')}
$doc=Docx 'cache-doi-conflict' (Citation @($id1,$id2) 'normal' @{Doi='10.1000/conflict'});$r=Run $doc;Check (!$r.control.readyForHumanVerification -and @($r.data.after.issues).Count -gt 0) 'cached DOI conflict detected'
$aliasSnapshot=Snapshot 'upper-alias' $cloudNew ($snapshotBase.Replace('BINDING',$cloudNew).Replace('<Doi>','<DOI>').Replace('</Doi>','</DOI>').Replace('<Isbn>','<ISBN>').Replace('</Isbn>','</ISBN>'));$r=Run $after $aliasSnapshot
Check $r.control.readyForHumanVerification 'DOI and ISBN spelling aliases preserve identical identity'
$ambiguous=Snapshot 'ambiguous-alias' $cloudNew ($snapshotBase.Replace('BINDING',$cloudNew).Replace('<Doi>10.1000/one</Doi>','<Doi>10.1000/one</Doi><DOI>10.1000/other</DOI>'));$r=Run $after $ambiguous
Check (!$r.control.readyForHumanVerification) 'multiple DOI identity aliases fail closed'
$doc=Docx 'split' ((Citation @($id1) 'split')+(Citation @($id2) 'simple'));$r=Run $doc;Check ($r.control.readyForHumanVerification -and @($r.data.after.citations).Count -eq 2) 'split instrText and fldSimple payloads both parsed'
$parts=@{'word/footnotes.xml'=(Citation @($id1));'word/endnotes.xml'=(Citation @($id2));'word/header1.xml'=(Citation @($id1));'word/footer1.xml'=(Citation @($id2))}
$docOld=Docx 'parts-before' (Citation @($id1)) $cloudOld $parts;$docNew=Docx 'parts-after' (Citation @($id1)) $cloudNew $parts
$r=& $tool -BeforeDocx $docOld -AfterDocx $docNew -BeforeSnapshot $oldSnapshot -AfterSnapshot $newSnapshot
Check ($r.control.readyForHumanVerification -and @($r.data.after.citations).Count -eq 5 -and @($r.data.after.citations.part|Select-Object -Unique).Count -eq 5) 'footnotes endnotes headers and footers are included'
$deleted='<w:del>'+(Citation @($missing))+'</w:del><w:moveFrom>'+(Citation @($missing))+'</w:moveFrom>'
$doc=Docx 'revisions' ((Citation @($id1,$id2))+$deleted);$r=Run $doc;Check ($r.control.readyForHumanVerification -and @($r.data.after.citations).Count -eq 2) 'deleted and moveFrom paragraphs do not create live citations'
$cached=@{'$id'='ref-one';Title='One'};$payload=@{Entries=@(@{'$id'='entry-one';ReferenceId=$id1;Reference=$cached},@{'$ref'='entry-one'})}
$refBefore=Docx 'json-ref-before' (FieldCode (JsonCode $payload)) $cloudOld;$refAfter=Docx 'json-ref-after' (FieldCode (JsonCode $payload)) $cloudNew
$r=& $tool -BeforeDocx $refBefore -AfterDocx $refAfter -BeforeSnapshot $oldSnapshot -AfterSnapshot $newSnapshot
Check ($r.control.readyForHumanVerification -and @($r.data.after.citations).Count -eq 2) 'JSON entry id and ref resolve with preserved citation multiplicity'
$payload=@{Cache=@{'$id'='cache';Title='One'};Entries=@(@{ReferenceId=$id1;Reference=@{'$ref'='cache'}},@{ReferenceId=$id2})};$doc=Docx 'cache-ref' (FieldCode (JsonCode $payload));$r=Run $doc
Check $r.control.readyForHumanVerification 'JSON cache ref resolves from registry outside Entries'
$chain=@{Cache=@{'$id'='first';'$ref'='second'};CacheTarget=@{'$id'='second';Title='One'};Entries=@(@{ReferenceId=$id1;Reference=@{'$ref'='first'}},@{ReferenceId=$id2})};$doc=Docx 'cache-chain' (FieldCode (JsonCode $chain));$r=Run $doc
Check $r.control.readyForHumanVerification 'valid multi-hop cache reference chain resolves'
$cycle=@{Cache=@{'$id'='self';'$ref'='self'};Entries=@(@{ReferenceId=$id1;Reference=@{'$ref'='self'}})};$doc=Docx 'cache-cycle' (FieldCode (JsonCode $cycle));$failed=$false;try{$null=Run $doc}catch{$failed=$true};Check $failed 'self-referencing cache cycle rejected'
foreach($case in @(@('dangling-entry',@{Entries=@(@{'$ref'='missing'})}),@('dangling-cache',@{Entries=@(@{ReferenceId=$id1;Reference=@{'$ref'='missing'}})}),@('duplicate-json-id',@{Extra=@{'$id'='same'};Entries=@(@{'$id'='same';ReferenceId=$id1})}))){$doc=Docx $case[0] (FieldCode (JsonCode $case[1]));$failed=$false;try{$null=Run $doc}catch{$failed=$true};Check $failed ($case[0]+' fails closed')}
foreach($case in @(@('bad-base64',' ADDIN CitaviPlaceholder{!INVALID!} '),@('bad-json',(' ADDIN CitaviPlaceholder{'+[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes('{bad json'))+'} ')),@('no-id',(JsonCode @{Entries=@(@{Reference=@{Title='One'}})})))){$doc=Docx $case[0] (FieldCode $case[1]);$failed=$false;try{$null=Run $doc}catch{$failed=$true};Check $failed ($case[0]+' rejected without metadata fallback')}
foreach($case in @(@('binding-missing',''),@('binding-wrong',('k'+('3'*30))))){$doc=Docx $case[0] (Citation @($id1,$id2)) $case[1];$r=Run $doc;Check (!$r.control.readyForHumanVerification -and !$r.control.afterBindingMatches) ($case[0]+' cannot be ready')}
$doc=Docx 'no-citations' '<w:p><w:r><w:t>No citations</w:t></w:r></w:p>';$r=& $tool -BeforeDocx $doc -AfterDocx $doc -BeforeSnapshot $newSnapshot -AfterSnapshot $newSnapshot
Check (!$r.control.readyForHumanVerification -and @($r.data.before.citations).Count -eq 0) 'empty citation sets never imply readiness'
$doc=Docx 'duplicate-property' (Citation @($id1,$id2)) $cloudNew @{} $true;$failed=$false;try{$null=Run $doc}catch{$failed=$true};Check $failed 'duplicate project property rejected'
$entries=@(@{name='word/document.xml';text=('<w:document xmlns:w="'+$w+'"><w:body/></w:document>')},@{name='word/document.xml';text='<duplicate/>'});$doc=Zip 'duplicate-member' $entries;$failed=$false;try{$null=Run $doc}catch{$failed=$true};Check $failed 'duplicate ZIP member rejected'
$entries=@(@{name='word/document.xml';text=('<w:document xmlns:w="'+$w+'"><w:body/></w:document>')},@{name='../escape.xml';text='<escape/>'});$doc=Zip 'traversal' $entries;$failed=$false;try{$null=Run $doc}catch{$failed=$true};Check $failed 'ZIP traversal rejected without extraction'
$doctype='<!DOCTYPE x [<!ENTITY x "bad">]><w:document xmlns:w="'+$w+'"><w:body>&x;</w:body></w:document>'
foreach($encoding in @('utf8','utf16')){$bytes=if($encoding -eq 'utf16'){[Text.Encoding]::Unicode.GetPreamble()+[Text.Encoding]::Unicode.GetBytes('<?xml version="1.0" encoding="utf-16"?>'+$doctype)}else{[Text.Encoding]::UTF8.GetBytes($doctype)};$doc=Zip ('dtd-'+$encoding) @(@{name='word/document.xml';bytes=$bytes});$failed=$false;try{$null=Run $doc}catch{$failed=$true};Check $failed ($encoding+' DOCX XML DTD rejected')}
$snapshotDtd=Join-Path $TestDirectory 'snapshot-dtd.xml';[IO.File]::WriteAllText($snapshotDtd,'<!DOCTYPE CitaviExchangeData [<!ENTITY x "bad">]><CitaviExchangeData>&x;</CitaviExchangeData>');$snapshotDtd=Track $snapshotDtd;$failed=$false;try{$null=Run $after $snapshotDtd}catch{$failed=$true};Check $failed 'snapshot DTD rejected'
$snapshotDtd16=Join-Path $TestDirectory 'snapshot-dtd16.xml';[IO.File]::WriteAllText($snapshotDtd16,'<?xml version="1.0" encoding="utf-16"?><!DOCTYPE CitaviExchangeData [<!ENTITY x "bad">]><CitaviExchangeData>&x;</CitaviExchangeData>',[Text.Encoding]::Unicode);$snapshotDtd16=Track $snapshotDtd16;$failed=$false;try{$null=Run $after $snapshotDtd16}catch{$failed=$true};Check $failed 'UTF16 snapshot DTD rejected'
$snap=Snapshot 'duplicate-ref' $cloudNew ($snapshotBase.Replace('BINDING',$cloudNew).Replace($id2,$id1));$failed=$false;try{$null=Run $after $snap}catch{$failed=$true};Check $failed 'duplicate snapshot IDs rejected'
$entries=@();for($i=0;$i -le 5000;$i++){$entries+=@{name=('empty-'+$i+'.xml');text=''}};$doc=Zip 'member-limit' $entries;$failed=$false;try{$null=Run $doc}catch{$failed=$true};Check $failed 'ZIP member count limit enforced'
$large=Join-Path $TestDirectory 'oversize.docx';$f=[IO.File]::Open($large,[IO.FileMode]::CreateNew);try{$f.SetLength(134217729)}finally{$f.Dispose()};$failed=$false;try{$null=Run $large}catch{$failed=$true};Check $failed 'DOCX input size limit enforced before ZIP parsing'
$report=Join-Path $TestDirectory 'report.json';$null=& $tool -BeforeDocx $before -AfterDocx $after -BeforeSnapshot $oldSnapshot -AfterSnapshot $newSnapshot -ReportPath $report
$failed=$false;try{$null=& $tool -BeforeDocx $before -AfterDocx $after -BeforeSnapshot $oldSnapshot -AfterSnapshot $newSnapshot -ReportPath $report}catch{$failed=$true};Check ($failed -and (Test-Path -LiteralPath $report)) 'report CreateNew prevents overwriting previous result'
$new1='30000000-0000-0000-0000-000000000001';$new2='30000000-0000-0000-0000-000000000002'
$mappedText=$snapshotBase.Replace('BINDING',$cloudNew).Replace($id1,$new1).Replace($id2,$new2)
$mappedSnapshot=Snapshot 'mapped' $cloudNew $mappedText
$mappedDoc=Docx 'mapped' (Citation @($new1,$new2)) $cloudNew
function WriteMap([string]$name,[string]$snapshot=$mappedSnapshot,[string]$mode='valid',[string]$beforeProofSnapshot=$oldSnapshot){
 $refs=@{};$refs[$id1]=$new1;$refs[$id2]=$new2
 $proof=@{control=@{semanticMetadataEqual=$true;idMappingUnique=$true};data=@{snapshotSha256=@{before=(Get-FileHash -LiteralPath $beforeProofSnapshot -Algorithm SHA256).Hash.ToLowerInvariant();after=(Get-FileHash -LiteralPath $snapshot -Algorithm SHA256).Hash.ToLowerInvariant()};idMaps=@{References=$refs}}}
 switch($mode){
  'wrong-hash' {$proof.data.snapshotSha256.before='0'*64}
  'incomplete' {$refs.Remove($id2)}
  'duplicate-target' {$refs[$id2]=$new1}
  'swapped' {$refs[$id1]=$new2;$refs[$id2]=$new1}
  'string-control' {$proof.control.semanticMetadataEqual='true'}
 }
 $path=Join-Path $TestDirectory ($name+'.json');[IO.File]::WriteAllText($path,(ConvertTo-Json -InputObject $proof -Depth 8),[Text.UTF8Encoding]::new($false,$true));return Track $path
}
$validMap=WriteMap 'valid-map'
function MappedRun([string]$map=$validMap,[string]$doc=$mappedDoc,[string]$snapshot=$mappedSnapshot){return & $tool -BeforeDocx $before -AfterDocx $doc -BeforeSnapshot $oldSnapshot -AfterSnapshot $snapshot -IdentityMapFile $map}
$r=MappedRun;Check ($r.control.readyForHumanVerification -and $r.control.referenceIdMapVerified -and $r.control.citationSequencePreserved -and !$r.control.wordRenderedCitationsVerified -and !$r.control.remoteVerified) 'new IDs pass only with hash-bound map and independently matching StaticIDs'
$r=& $tool -BeforeDocx $before -AfterDocx $mappedDoc -BeforeSnapshot $oldSnapshot -AfterSnapshot $mappedSnapshot
Check (!$r.control.readyForHumanVerification -and !$r.control.referenceIdMapVerified) 'new IDs without explicit identity proof remain blocked'
foreach($mode in @('wrong-hash','incomplete','duplicate-target','swapped','string-control')){
 $map=WriteMap ('invalid-'+$mode) $mappedSnapshot $mode;$failed=$false;try{$null=MappedRun $map}catch{$failed=$true};Check $failed ($mode+' identity proof rejected')
}
$changedMapped=Snapshot 'mapped-year-conflict' $cloudNew ($mappedText.Replace('<Year>2026</Year>','<Year>2025</Year>'))
$changedMap=WriteMap 'year-map' $changedMapped;$r=MappedRun $changedMap $mappedDoc $changedMapped
Check (!$r.control.readyForHumanVerification -and $r.data.identityChanges.Count -gt 0) 'mapped ID cannot conceal changed bibliographic fields'
$wrongOrder=Docx 'mapped-wrong-order' (Citation @($new2,$new1)) $cloudNew;$r=MappedRun $validMap $wrongOrder
Check (!$r.control.readyForHumanVerification -and !$r.control.citationSequencePreserved) 'mapped citations retain order requirements'
$missingAnchors=Snapshot 'mapped-no-static' $cloudNew ($mappedText.Replace('<StaticIDs>["20000000-0000-0000-0000-000000000001"]</StaticIDs>',''))
$missingMap=WriteMap 'missing-anchor-map' $missingAnchors;$failed=$false;try{$null=MappedRun $missingMap $mappedDoc $missingAnchors}catch{$failed=$true};Check $failed 'map cannot substitute for missing StaticIDs'
foreach($format in @('uppercase','braces')){
 $anchor='abcdef00-0000-0000-0000-000000000001';$alias=if($format -eq 'uppercase'){$anchor.ToUpperInvariant()}else{'{'+$anchor+'}'}
 $oldAlt=Snapshot ('alias-old-'+$format) $cloudOld ($snapshotBase.Replace('BINDING',$cloudOld).Replace('20000000-0000-0000-0000-000000000001',$anchor).Replace('20000000-0000-0000-0000-000000000002',$alias))
 $newAlt=Snapshot ('alias-new-'+$format) $cloudNew ($mappedText.Replace('20000000-0000-0000-0000-000000000001',$anchor).Replace('20000000-0000-0000-0000-000000000002',$alias))
 $map=WriteMap ('alias-proof-'+$format) $newAlt 'valid' $oldAlt
 $failed=$false;try{$null=& $tool -BeforeDocx $before -AfterDocx $mappedDoc -BeforeSnapshot $oldAlt -AfterSnapshot $newAlt -IdentityMapFile $map}catch{$failed=$true}
 Check $failed ($format+' GUID alias cannot fake globally unique StaticIDs')
}
function AliasDoc([string]$name,[string]$mode='valid'){
 $c1=@{Id=$new1;StaticIds=@('20000000-0000-0000-0000-000000000001');Title='One'}
 $c2=@{Id=$new2;StaticIds=@('20000000-0000-0000-0000-000000000002');Title='Two'}
 $entries=@(@{ReferenceId=$id1;Reference=$c1},@{ReferenceId=$id2;Reference=$c2})
 switch($mode){
  'missing-static' {$c1.Remove('StaticIds')}
  'wrong-static' {$c1.StaticIds=$c2.StaticIds}
  'wrong-id' {$c1.Id=$new2}
  'wrong-title' {$c1.Title='Wrong title'}
  'duplicate-static' {$c1.StaticIds=@($c1.StaticIds[0],$c1.StaticIds[0])}
  'noncanonical-static' {$c1.StaticIds=@('{20000000-0000-0000-0000-000000000001}')}
  'wrong-current-id' {$entries[0].ReferenceId=$new1;$c1.Id=$new2}
 }
 return Docx $name (FieldCode (JsonCode @{Entries=$entries})) $cloudNew
}
$aliasDoc=AliasDoc 'alias-valid';$r=MappedRun $validMap $aliasDoc
Check ($r.control.readyForHumanVerification -and @($r.data.after.citations|Where-Object {$_.mappedCachedReferenceUsed}).Count -eq 2 -and $r.data.after.citations[0].originalReferenceId -ceq $id1 -and $r.data.after.citations[0].id -ceq $new1) 'Word retained ReferenceId resolves only through explicit map plus cached current ID and StaticIds'
$r=& $tool -BeforeDocx $before -AfterDocx $aliasDoc -BeforeSnapshot $oldSnapshot -AfterSnapshot $mappedSnapshot
Check (!$r.control.readyForHumanVerification) 'cached current ID alone cannot resolve retained ReferenceId without explicit map'
foreach($mode in @('missing-static','wrong-static','wrong-id','wrong-title','duplicate-static','noncanonical-static','wrong-current-id')){
 $doc=AliasDoc ('alias-'+$mode) $mode;$r=MappedRun $validMap $doc
 Check (!$r.control.readyForHumanVerification -and $r.data.after.issues.Count -gt 0) ($mode+' cached alias blocks readiness')
}
$changed=@();foreach($path in $script:hashes.Keys){if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -cne $script:hashes[$path]){$changed+=$path}}
Check (!$changed.Count) 'all tracked synthetic DOCX and snapshot input hashes remain unchanged'
'RESULT '+$script:n+' word recovery checks passed; synthetic DOCX ZIP and XML fixtures only'
