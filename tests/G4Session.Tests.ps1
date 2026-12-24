param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $TestDirectory){throw 'Neues Testverzeichnis erforderlich.'}
[void][IO.Directory]::CreateDirectory($TestDirectory)
. (Join-Path $PSScriptRoot '..\scripts\G4-Sitzung.ps1')
$script:checks=0;$script:fixtureNumber=0
function Check([bool]$Condition,[string]$Label){if(!$Condition){throw ('FAIL '+$Label)};$script:checks++;'PASS G4 session '+$Label}
function Throws([scriptblock]$Body,[string]$Label){$failed=$false;try{& $Body | Out-Null}catch{$failed=$true};Check $failed $Label}
function WriteJson([string]$Path,$Value){[IO.File]::WriteAllText($Path,(ConvertTo-Json -InputObject $Value -Depth 12),[Text.UTF8Encoding]::new($false,$true))}
function ReferenceId([int]$Number){return ('10000000-0000-0000-0000-'+$Number.ToString('D12'))}
function LocationId([int]$Number){return ('20000000-0000-0000-0000-'+$Number.ToString('D12'))}
function Publish-FixtureHeartbeat($f){
 $f.observer.observedUtc=[DateTimeOffset]::UtcNow.ToString('o')
 WriteJson (Join-Path $f.settings.bridgeRoot 'g4-observer.json') $f.observer
}
function NewFixture {
 $script:fixtureNumber++;$runtime=Join-Path $TestDirectory ('f'+$script:fixtureNumber)
 $cloud='m'+('1'*30);$session='a'*32;$start=[DateTime]::SpecifyKind([datetime]'2026-01-01T10:00:00',[DateTimeKind]::Utc)
 [void][IO.Directory]::CreateDirectory((Join-Path $runtime ('bridge-data\'+$session)))
 [void][IO.Directory]::CreateDirectory((Join-Path $runtime 'Fixture\imports'))
 $settings=@{protocolVersion=6;projectName='CitaviBridgeTest-Matrix';projectType='DesktopCloud';mode='CloudTestWrites';cloudWritesEnabled=$true;cloudTestProjectConfirmed=$true;cloudProjectId=$cloud;projectPath=('cloud:'+$cloud);runtimeDirectory=$runtime;bridgeRoot=(Join-Path $runtime 'bridge-data');importSourceDirectory=(Join-Path $runtime 'Fixture\imports')}
 WriteJson (Join-Path $runtime 'local-settings.json') $settings
 foreach($name in @('G4-Sitzung.ps1','G4FaultControl.psm1','G4-Archivbindung.ps1','Snapshot-vergleichen.ps1')){[IO.File]::WriteAllText((Join-Path $runtime $name),[IO.File]::ReadAllText((Join-Path $PSScriptRoot ('..\scripts\'+$name))),[Text.UTF8Encoding]::new($true))}
 [IO.File]::WriteAllText((Join-Path $runtime 'G4-Sitzung.cs'),'synthetic compiled macro fixture')
 WriteJson (Join-Path $runtime 'G4-Diagnose-Provenienz.json') @{schema=1;diagnosticBuildId=('d'*64);compiled=$true;baseMacroPreservedAfterRemovingHook=$true;diagnosticMacroTextSha256=(G4-TextHash 'synthetic compiled macro fixture');helperTextSha256=@{controller=(G4-TextHash ([IO.File]::ReadAllText((Join-Path $runtime 'G4-Sitzung.ps1'))));faultControl=(G4-TextHash ([IO.File]::ReadAllText((Join-Path $runtime 'G4FaultControl.psm1'))));archiveBinding=(G4-TextHash ([IO.File]::ReadAllText((Join-Path $runtime 'G4-Archivbindung.ps1'))))}}
 WriteJson (Join-Path $runtime 'g4-session-decisions.json') @{schema=2;sessionPlanId=('e'*32);maximumPdfMiB=25;notProducibleCases=@(2);notProducibleReasons=@{'2'=@{state='not-producible-accepted';reason='Batch 1,27s; Abschaltung0,88s; keine Kernverzoegerung';batchSeconds=1.27;shutdownSeconds=0.88;coreDelayAllowed=$false}};projectPath=$settings.projectPath;userConfirmed=$true;phaseMissedPolicy='continue-other-cases-no-retry';originalClosedConfirmed=$true;adapterIsOnlyInternetRouteConfirmed=$true;interfaceGuidFormatObserved=$true;adapterInterfaceGuid='30000000-0000-0000-0000-000000000001';acceptedUnverifiedCases=@(7,8,9,15)}

 foreach($file in @('Bruecke.ps1','Sicherung-pruefen.ps1')){[IO.File]::WriteAllText((Join-Path $runtime $file),'throw "Mock must intercept this file"')}
 $observer=@{schema=1;ready=$true;processId=1234;processStartedUtc=$start.ToString('o');observerNonce=('b'*32);diagnosticBuildId=('d'*64);observedUtc=([DateTimeOffset]::UtcNow.ToString('o'));projectPath=$settings.projectPath;projectName=$settings.projectName;shellCount=1;engineProjectCount=1;session=$session;referenceCount=59;pendingUploads=@();closeAttempt=$null;persistenceTrace=@{scope='sdk-events-only';requestCorrelation='not-observed';active=$true;remoteVerified=$false;capacity=32;dropped=0;captureFailures=0;trackedReferences=59;attachedUtc=([DateTimeOffset]::UtcNow.ToString('o'));events=@()}}
 WriteJson (Join-Path $settings.bridgeRoot 'g4-observer.json') $observer
 $status=[xml]('<result ok="true" projectPath="'+$settings.projectPath+'" name="CitaviBridgeTest-Matrix" type="DesktopCloud" session="'+$session+'" total="59" dirty="False" writes="True" remoteVerified="false"><cloudReadiness unsavedChangesCount="0" writeAllowed="True" online="True" connected="True" /></result>')
 $xml='<CitaviExchangeData ConnectionIdentifier="'+$cloud+'"><References>'
 for($i=1;$i -le 59;$i++){$xml+='<Reference id="'+(ReferenceId $i)+'"><Title>Record '+$i+'</Title></Reference>'}
 $xml+='</References><Locations>'
 for($i=1;$i -le 9;$i++){
  $address=ConvertTo-Json -Compress @{LinkedResourceType=2;UriString=(LocationId $i);CacheFilePath=('C:\Synthetic\'+(LocationId $i)+'.pdf')}
  $xml+='<Location id="'+(LocationId $i)+'"><ReferenceID>'+(ReferenceId $i)+'</ReferenceID><Address>'+[Security.SecurityElement]::Escape($address)+'</Address></Location>'
 }
 $xml+='</Locations></CitaviExchangeData>'
 $snapshot=Join-Path $runtime ('bridge-data\'+$session+'\baseline.snapshot.xml');[IO.File]::WriteAllText($snapshot,$xml,[Text.UTF8Encoding]::new($false))
 $reply=New-Object Xml.XmlDocument;$reply.LoadXml('<result ok="true"/>');$reply.DocumentElement.SetAttribute('projectPath',$settings.projectPath);$reply.DocumentElement.SetAttribute('session',$session);$reply.DocumentElement.SetAttribute('file',$snapshot)
 $archive=Join-Path $runtime 'G4-Start.ctv6archive';[IO.File]::WriteAllText($archive,'synthetic mock archive')
 $attachments=@();for($i=1;$i -le 9;$i++){$attachments+=@{name=('a'+$i+'.pdf');bytes=1;sha256=('a'*64)}}
 $checked=@{archivePath=$archive;archiveSha256=(Hash-G4File $archive);attachmentCount=9;attachments=$attachments;crcVerified=$true;sqliteHeaderVerified=$true}
 $pdf=Join-Path $runtime 'Fixture\imports\G4-Timeout.pdf';$f=[IO.File]::Open($pdf,[IO.FileMode]::CreateNew)
 try{$f.SetLength(1048576);$bytes=[Text.Encoding]::ASCII.GetBytes('%PDF-1.4');$f.Write($bytes,0,$bytes.Length)}finally{$f.Dispose()}
 $script:fixture=@{runtime=$runtime;settings=$settings;observer=$observer;status=$status;reply=$reply;snapshot=$snapshot;checked=$checked;calls=@();adapterCalls=0;admin=$true;processes=@([pscustomobject]@{Id=1234;StartTime=$start});adapters=@([pscustomobject]@{Status='Up';AdminStatus='Up';InterfaceGuid='{30000000-0000-0000-0000-000000000001}'})}
 AddPriorCase1 $script:fixture
 return $script:fixture
}
function AddPriorCase1($Fixture){
 $proofPath=Join-Path $Fixture.runtime 'G4-Diagnose-Provenienz.json';$proof=Read-G4Json $proofPath
 $proof|Add-Member NoteProperty coreSha256 '6c396aa23b07c2517d0013598d6b6544cbba32c1f8ecff680065105b4b0c79b8' -Force;$proof|Add-Member NoteProperty uploadSha256 '4eb80a259e8ba460143ac7a202f3882927b26f433d94dd0409f982423194e250' -Force;WriteJson $proofPath $proof
 $oldSession='e'*32;$oldPlan='1'*32;$caseRun='2'*32;$request='3'*32
 $folder=Join-Path $Fixture.settings.bridgeRoot $oldSession;[void][IO.Directory]::CreateDirectory($folder)
 $snapshot=Join-Path $folder 'reviewed.snapshot.xml';[IO.File]::WriteAllText($snapshot,[IO.File]::ReadAllText($Fixture.snapshot))
 $response='<result requestId="'+$request+'" session="'+$oldSession+'" projectPath="'+$Fixture.settings.projectPath+'" projectKey="'+$Fixture.settings.cloudProjectId+'" remoteVerified="false" ok="false"><error>CLOUD_SCHREIBSPERRE: cloud-disconnected</error></result>'
 [IO.File]::WriteAllText((Join-Path $folder ($request+'.response.xml')),$response)
 [IO.File]::WriteAllText((Join-Path $folder 'manifest.xml'),('<bridge version="6" implementationVersion="9.4" session="'+$oldSession+'" projectPath="'+$Fixture.settings.projectPath+'" projectKey="'+$Fixture.settings.cloudProjectId+'" projectName="CitaviBridgeTest-Matrix"/>'))
 $dir=Join-Path $Fixture.runtime 'g4-cases\case-1';[void][IO.Directory]::CreateDirectory($dir)
 WriteJson (Join-Path $dir 'state.json') @{schema=1;caseNumber=1;caseRunId=$caseRun;sessionPlanId=$oldPlan;projectPath=$Fixture.settings.projectPath;session=$oldSession;state='facts-collected-root-review-required';requestId=$request;recoveryEvidence=@{verified=$true};remoteVerified=$false}
 WriteJson (Join-Path $dir 'review-ack.json') @{schema=1;caseNumber=1;caseRunId=$caseRun;sessionPlanId=$oldPlan;projectPath=$Fixture.settings.projectPath;approvedToContinue=$true;caseEvidenceComplete=$true;reviewedSnapshot=$snapshot;reviewedSnapshotSha256=(Hash-G4File $snapshot);remoteVerified=$false}
}
function Invoke-G4Read([string]$Runtime,[string]$Operation){$script:fixture.calls+=@($Operation);if($Operation -ceq 'status'){return ,$script:fixture.status};if($Operation -ceq 'snapshot'){return ,$script:fixture.reply};throw 'Forbidden backend call'}
function Get-G4Archive([string]$Runtime,[string]$Archive){return $script:fixture.checked}
function Get-G4ArchiveBinding([string]$Runtime,[string]$Archive,[string]$Snapshot,$Config,[int]$ExpectedReferenceCount=59,[int]$ExpectedPdfCount=9){$script:fixture.bindingExpectedReferences=$ExpectedReferenceCount;$script:fixture.bindingExpectedPdfs=$ExpectedPdfCount;return @{bindingVerified=$true;referenceIdsVerified=$true;attachmentMappingVerified=$true;archiveSha256=(Hash-G4File $Archive);snapshotSha256=(Hash-G4File $Snapshot);archiveCreatedUtc=[DateTimeOffset]::UtcNow.ToString('o')}}
function Get-G4CitaviProcesses {return $script:fixture.processes}
function Get-G4Adapters {$script:fixture.adapterCalls++;return $script:fixture.adapters}
function Test-G4Admin {return $script:fixture.admin}
function Disable-NetAdapter {throw 'DANGEROUS adapter call reached'}
function Enable-NetAdapter {throw 'DANGEROUS adapter call reached'}
function Stop-Process {throw 'DANGEROUS process call reached'}
function Start-Process {throw 'DANGEROUS process call reached'}

function NewUploadFixture {
 $f=NewFixture
 $f.status.result.SetAttribute('total','61');$f.observer.referenceCount=61;$f.observer.persistenceTrace.trackedReferences=61
 WriteJson (Join-Path $f.settings.bridgeRoot 'g4-observer.json') $f.observer
 $doc=Read-G4Xml $f.snapshot
 foreach($i in @(60,61)){$e=$doc.CreateElement('Reference');$e.SetAttribute('id',(ReferenceId $i));$e.InnerXml='<Title>Record '+$i+'</Title>';[void]$doc.SelectSingleNode('/CitaviExchangeData/References').AppendChild($e)}
 foreach($i in @(10,11)){
  $e=$doc.CreateElement('Location');$e.SetAttribute('id',(LocationId $i));$id=$doc.CreateElement('ReferenceID');$id.InnerText=ReferenceId ($i+50);[void]$e.AppendChild($id)
  $address=$doc.CreateElement('Address');$address.InnerText=ConvertTo-Json -Compress @{LinkedResourceType=2;UriString=(LocationId $i);CacheFilePath=('C:\Synthetic\'+(LocationId $i)+'.pdf')};[void]$e.AppendChild($address);[void]$doc.SelectSingleNode('/CitaviExchangeData/Locations').AppendChild($e)
  $f.checked.attachments+=@{name=('a'+$i+'.pdf');bytes=1;sha256=('a'*64)}
 }
 [IO.File]::WriteAllText($f.snapshot,$doc.OuterXml,[Text.UTF8Encoding]::new($false));$f.checked.attachmentCount=11
 $d=Read-G4Json (Join-Path $f.runtime 'g4-session-decisions.json');$d|Add-Member NoteProperty startCase 11;WriteJson (Join-Path $f.runtime 'g4-session-decisions.json') $d
 [IO.File]::Copy((Join-Path $f.runtime 'Fixture\imports\G4-Timeout.pdf'),(Join-Path $f.runtime 'Fixture\imports\G4-Upload-25MiB.pdf'))
 return $f
}

$fx=NewFixture;$result=Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime
$plan=Read-G4Json $result.plan
Check ($result.state -ceq 'prepared-not-live-verified' -and !$result.readyForLiveRun) 'honest unverified plan instead of readiness claim'
Check (($fx.calls -join ',') -ceq 'status,snapshot') 'preparation dispatches only two fixed readonly operations'
Check (($result.caseOrder -join ',') -ceq '3,4,5,6,11,12') 'six cases in approved order; case2 excluded'
Check ($plan.control.maximumNewReferences -eq 3 -and !$plan.control.projectMutationAttempted -and !$plan.control.adapterMutationAttempted -and !$plan.control.processTerminationAttempted -and !$plan.control.automaticRetryAllowed -and !$plan.control.automaticDeleteAllowed) 'no mutation retry deletion or extra title budget'
Check ($plan.baseline.references -eq 59 -and $plan.baseline.archivePdfCount -eq 9 -and $plan.baseline.archiveTitleCountVerified) '59 and nine-PDF baseline with separate verified archive binding'
Check (@($plan.cases|Where-Object {$_.requestId -or $_.outcome -cne 'not-performed'}).Count -eq 0) 'no invented request IDs or live outcomes'
Check ((@($plan.waiverCandidates|ForEach-Object {$_.case}) -join ',') -ceq '7,8,9,15' -and @($plan.waiverCandidates|Where-Object {$_.accepted}).Count -eq 0) 'four waiver candidates proposed only'
Check (@($plan.cases|Where-Object {$_.import}).Count -eq 3 -and @($plan.cases|Where-Object {$_.import -and (!$_.import.requiresBoundCaseOrder -or !$_.import.requiresExplicitRunConfirmation -or !$_.import.titleTemplate.EndsWith('{caseRunId}'))}).Count -eq 0) 'three bounded PDF intentions with explicit title templates and mandatory bound Run confirmation'
Check (@($plan.operatorFlow|Where-Object {$_.phase -like 'restart-*'}).Count -eq 2 -and ($plan.operatorFlow|Where-Object {$_.phase -ceq 'network'}).interruptions -eq 2) 'one-console flow includes two manual reopenings and two network interruptions'
Check ($plan.cases[4].condition.Contains('SDK-pending') -and $plan.cases[4].condition.Contains('ohne Antwort') -and $plan.cases[4].condition.Contains('phase-missed')) 'upload fault requires real pending task not intent'
$hash=Hash-G4File $result.plan;Throws {Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime} 'existing plan never overwritten';Check ((Hash-G4File $result.plan) -ceq $hash) 'existing plan bytes preserved'
$fx=NewFixture;Throws {Invoke-G4Session -Run -RuntimeDirectory $fx.runtime} 'run without confirmations fails closed';Check (!$fx.calls.Count -and !$fx.adapterCalls) 'missing confirmations precede all backend and adapter calls'
$fx.admin=$false;Throws {Invoke-G4Session -Run -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination} 'unelevated run rejected'
$fx.admin=$true;$badProof=Read-G4Json (Join-Path $fx.runtime 'G4-Diagnose-Provenienz.json');$badProof.helperTextSha256.faultControl='0'*64;WriteJson (Join-Path $fx.runtime 'G4-Diagnose-Provenienz.json') $badProof;Throws {Invoke-G4Session -Run -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination} 'changed helper provenance blocks even with confirmations and elevation';Check (!$fx.calls.Count -and !$fx.adapterCalls) 'unsupported run does not touch backend adapters or processes'
foreach($case in @('original','readonly','foreign-path')){
 $fx=NewFixture
 switch($case){original {$fx.settings.projectName='OriginalProject'};readonly {$fx.settings.mode='CloudReadOnly'};'foreign-path' {$fx.settings.projectPath='cloud:'+('q'+('2'*30))}}
 WriteJson (Join-Path $fx.runtime 'local-settings.json') $fx.settings
 Throws {Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime} ($case+' configuration rejected before backend');Check (!$fx.calls.Count) ($case+' no backend publication')
}
$fx=NewFixture;$fx.status.result.SetAttribute('dirty','True');Throws {Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime} 'dirty SDK baseline rejected'
$fx=NewFixture;$fx.status.result.SetAttribute('total','58');Throws {Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime} 'wrong reference count rejected'
$fx=NewFixture;$fx.observer.observedUtc=[DateTimeOffset]::UtcNow.AddMinutes(-1).ToString('o');WriteJson (Join-Path $fx.settings.bridgeRoot 'g4-observer.json') $fx.observer;Throws {Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime} 'stale observer rejected'
$fx=NewFixture;$fx.observer.processStartedUtc=[DateTimeOffset]::UtcNow.ToString('o');WriteJson (Join-Path $fx.settings.bridgeRoot 'g4-observer.json') $fx.observer;Throws {Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime} 'reused PID rejected via creation time'
$fx=NewFixture;$fx.processes+=@([pscustomobject]@{Id=2345;StartTime=[datetime]::UtcNow});Throws {Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime} 'second Citavi process rejected'
$fx=NewFixture;$fx.observer.engineProjectCount=2;WriteJson (Join-Path $fx.settings.bridgeRoot 'g4-observer.json') $fx.observer;Throws {Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime} 'second loaded engine project rejected'
$fx=NewFixture;$fx.observer.pendingUploads=@(@{isRunningOrPending=$true});WriteJson (Join-Path $fx.settings.bridgeRoot 'g4-observer.json') $fx.observer;Throws {Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime} 'already pending upload rejected'
$fx=NewFixture;$fx.observer.Remove('pendingUploads');WriteJson (Join-Path $fx.settings.bridgeRoot 'g4-observer.json') $fx.observer;Throws {Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime} 'missing pending-upload observation fails closed'
$fx=NewFixture;$fx.observer.shellCount='1';WriteJson (Join-Path $fx.settings.bridgeRoot 'g4-observer.json') $fx.observer;Throws {Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime} 'stringified observer counts rejected'
$fx=NewFixture;$fx.checked.attachmentCount=8;Throws {Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime} 'archive without nine attachments rejected'
$fx=NewFixture;$fx.checked.archiveSha256='0'*64;Throws {Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime} 'archive hash mismatch rejected'
$fx=NewFixture;(Get-Item -LiteralPath (Join-Path $fx.runtime 'G4-Start.ctv6archive')).LastWriteTimeUtc=[datetime]::UtcNow.AddHours(-3);Throws {Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime} 'stale archive rejected'
$fx=NewFixture;$fx.adapters+=@([pscustomobject]@{Status='Up';AdminStatus='Up';InterfaceGuid=[guid]'30000000-0000-0000-0000-000000000002'});Throws {Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime} 'ambiguous enabled adapters rejected'
$fx=NewFixture;$fx.adapters[0].AdminStatus='Down';Throws {Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime} 'originally disabled adapter rejected'
$fx=NewFixture;$result=Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime -AdapterInterfaceGuid '30000000-0000-0000-0000-000000000001';Check ($result.state -ceq 'prepared-not-live-verified') 'explicit stable GUID accepted without adapter mutation'
$fx=NewFixture;$f=[IO.File]::Open((Join-Path $fx.runtime 'Fixture\imports\G4-Timeout.pdf'),[IO.FileMode]::Open);try{$f.SetLength(26214401)}finally{$f.Dispose()};Throws {Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime} 'oversized PDF rejected'
$fx=NewFixture;$xml=[IO.File]::ReadAllText($fx.snapshot).Replace((ReferenceId 59),(ReferenceId 58));[IO.File]::WriteAllText($fx.snapshot,$xml);Throws {Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime} 'duplicate baseline IDs rejected'
$fx=NewFixture;$fx.reply.result.SetAttribute('file',(Join-Path $TestDirectory 'foreign.xml'));Throws {Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime} 'snapshot outside current session rejected'
$source=[IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\scripts\G4-Sitzung.ps1'));$tokens=$null;$errors=$null;[void][Management.Automation.Language.Parser]::ParseInput($source,[ref]$tokens,[ref]$errors);Check (!$errors.Count) 'Windows PowerShell parser accepts controller'
function FixtureFrame {
 return @{runtime=$script:fixture.runtime;config=$script:fixture.settings;observer=[pscustomobject]$script:fixture.observer;session=$script:fixture.observer.session;nonce=$script:fixture.observer.observerNonce;projectPath=$script:fixture.settings.projectPath;projectKey='test-key';approvedSnapshot=$script:fixture.snapshot;folder=(Split-Path -Parent $script:fixture.snapshot)}
}
function OwnCommand([hashtable]$Frame,[string]$Operation,[string]$Marker){
 $id='c'*32;$x=New-Object Xml.XmlDocument;$x.LoadXml('<command/>');$c=$x.DocumentElement
 foreach($pair in @(@('operation',$Operation),@('session',$Frame.session),@('projectPath',$Frame.projectPath),@('projectKey',$Frame.projectKey),@('requestId',$id))){$c.SetAttribute($pair[0],$pair[1])}
 if($Operation -ceq 'import-record'){$n=$x.CreateElement('record');$t=$x.CreateElement('field');$t.SetAttribute('name','Title');$t.InnerText=$Marker;[void]$n.AppendChild($t);[void]$c.AppendChild($n)}
 else{for($i=1;$i -le 2;$i++){$n=$x.CreateElement('change');$n.SetAttribute('id',(ReferenceId $i));$n.SetAttribute('field','CustomField2');$v=$x.CreateElement('value');$v.InnerText=$Marker;[void]$n.AppendChild($v);[void]$c.AppendChild($n)}}
 [IO.File]::WriteAllText((Join-Path $Frame.folder ($id+'.claimed.xml')),$x.OuterXml)
 return $id
}
$fx=NewFixture;$frame=FixtureFrame;$marker='Synthetic trigger proof';$request=OwnCommand $frame apply-batch $marker
$j='<journal state="prepared" requestId="'+$request+'" projectPath="'+$frame.projectPath+'" projectKey="test-key"><change mutation="attempted" verified="true"><after>'+$marker+'</after></change><change mutation="not-started"><after>'+$marker+'</after></change></journal>'
[IO.File]::WriteAllText((Join-Path $frame.folder ($request+'.journal.xml')),$j)
$trigger=Get-G4Trigger $frame $marker batch
Check ($trigger.phase -ceq 'verified-and-not-started' -and $trigger.requestId -ceq $request) 'batch phase requires claimed request verified item and not-started item'
[IO.File]::WriteAllText((Join-Path $frame.folder ($request+'.journal.xml')),$j.Replace('state="prepared"','state="rolling-back"'))
Check ($null -eq (Get-G4Trigger $frame $marker batch)) 'rollback journal cannot masquerade as a partial applying batch'
[IO.File]::WriteAllText((Join-Path $frame.folder ($request+'.journal.xml')),$j)
[IO.File]::WriteAllText((Join-Path $frame.folder ($request+'.response.xml')),'<result/>')
Check ($null -eq (Get-G4Trigger $frame $marker batch)) 'response already present means missed phase'
$fx=NewFixture;$frame=FixtureFrame;$request=OwnCommand $frame import-record $marker;$uploadPath=Join-Path $frame.folder (('d'*32)+'.upload.xml')
$xml='<import requestId="'+$request+'" projectPath="'+$frame.projectPath+'" projectKey="test-key" newReferenceId="'+(ReferenceId 1)+'"><attachment uploadJournal="'+[Security.SecurityElement]::Escape($uploadPath)+'"/></import>'
[IO.File]::WriteAllText((Join-Path $frame.folder ($request+'.import.xml')),$xml)
[IO.File]::WriteAllText($uploadPath,('<cloudAttachmentPrototype referenceId="'+(ReferenceId 1)+'" ownedLocationId="'+(LocationId 1)+'" sdkMutationAttempted="true"/>'))
Check ($null -eq (Get-G4Trigger $frame $marker upload)) 'SDK mutation intent without pending observer cannot trigger a fault'
$fx.observer.pendingUploads=@(@{referenceId=(ReferenceId 1);locationId=(LocationId 1);isRunningOrPending=$true;observedUtc=[DateTimeOffset]::UtcNow.ToString('o')});$fx.observer.observedUtc=[DateTimeOffset]::UtcNow.ToString('o');WriteJson (Join-Path $fx.settings.bridgeRoot 'g4-observer.json') $fx.observer
$trigger=Get-G4Trigger $frame $marker upload
Check ($trigger.phase -ceq 'sdk-task-pending' -and $trigger.locationId -ceq (LocationId 1)) 'owned upload journal plus exact fresh SDK task triggers upload phase'
$fx.observer.pendingUploads[0].locationId=LocationId 2;WriteJson (Join-Path $fx.settings.bridgeRoot 'g4-observer.json') $fx.observer
Check ($null -eq (Get-G4Trigger $frame $marker upload)) 'unrelated pending location cannot trigger a fault'

# Real enumeration-to-open and open-to-claim races: no SDK, no republication.
$script:actualClaimReadXml=${function:Read-G4Xml}
foreach($race in @('before-open','after-read')){
 $fx=NewFixture;$frame=FixtureFrame;$request=OwnCommand $frame apply-batch $marker
 $claimedPath=Join-Path $frame.folder ($request+'.claimed.xml');$requestPath=Join-Path $frame.folder ($request+'.request.xml');[IO.File]::Move($claimedPath,$requestPath)
 $script:claimRaceMode=$race;$script:claimRacePending=$true
 function Read-G4Xml([string]$Path){
  if($script:claimRacePending -and $Path.EndsWith('.request.xml',[StringComparison]::Ordinal)){
   $script:claimRacePending=$false;$target=$Path.Substring(0,$Path.Length-12)+'.claimed.xml'
   if($script:claimRaceMode -ceq 'before-open'){[IO.File]::Move($Path,$target);return & $script:actualClaimReadXml $Path}
   $document=& $script:actualClaimReadXml $Path;[IO.File]::Move($Path,$target);return ,$document
  };return & $script:actualClaimReadXml $Path
 }
 $found=Find-G4OwnedCommand $frame $marker apply-batch
 Check ($found.id -ceq $request -and $found.claimed -and !(Test-Path -LiteralPath $requestPath) -and (Test-Path -LiteralPath $claimedPath)) ($race+' follows exact request-to-claimed rename without resending')
 [IO.File]::WriteAllText((Join-Path $frame.folder ($request+'.response.xml')),'<result/>')
 Check ($null -eq (Get-G4Trigger $frame $marker batch)) ($race+' completed batch remains missed phase with no late fault')
 Set-Item Function:Read-G4Xml -Value $script:actualClaimReadXml
}

# Two different own commands must stop the run; the same command seen twice prefers the claimed file.
$fx=NewFixture;$frame=FixtureFrame;$request=OwnCommand $frame apply-batch $marker
$claimedPath=Join-Path $frame.folder ($request+'.claimed.xml');$text=[IO.File]::ReadAllText($claimedPath)
[IO.File]::WriteAllText((Join-Path $frame.folder ($request+'.request.xml')),$text)
Check ((Find-G4OwnedCommand $frame $marker apply-batch).claimed) 'same command as request and claimed file is one command'
$other='d'*32;[IO.File]::WriteAllText((Join-Path $frame.folder ($other+'.claimed.xml')),$text.Replace($request,$other))
Throws {Find-G4OwnedCommand $frame $marker apply-batch} 'two different own commands stop the run'

# Start at case 2 only with immutable reviewed case-1 provenance; no old request is sent.
$fx=NewFixture;[IO.File]::Move((Join-Path $fx.runtime 'g4-cases\case-1\state.json'),(Join-Path $fx.runtime 'missing-case1.json'));Throws {Invoke-G4Session -Prepare -StartCase 3 -RuntimeDirectory $fx.runtime} 'start3 missing case1 facts rejected'
$fx=NewFixture;AddPriorCase1 $fx;$prepared=Invoke-G4Session -Prepare -StartCase 3 -RuntimeDirectory $fx.runtime;$plan=Read-G4Json $prepared.plan
Check (($prepared.caseOrder -join ',') -ceq '3,4,5,6,11,12' -and $plan.startCase -eq 3) 'explicit start3 contains only six remaining cases'
Check ($plan.sessionPlanId -cne $plan.priorCase1Evidence.sessionPlanId -and !$plan.priorCase1Evidence.remoteVerified -and !$plan.priorCase1Evidence.gatePassed -and $plan.priorCase1Evidence.evidenceComplete) 'prior case facts preserved honestly in a new plan'
Check (($fx.calls -join ',') -ceq 'status,snapshot' -and @($plan.cases|Where-Object {$_.requestId}).Count -eq 0 -and ($plan.operatorFlow|Where-Object {$_.phase -ceq 'network'}).interruptions -eq 2) 'start3 preparation never replays prior request and plans two network interruptions'
foreach($defect in @('foreign-project','unreviewed','snapshot-tamper','wrong-version','changed-core','mutation-journal','wrong-response','missing-response','unconfirmed-recovery')){
 $fx=NewFixture;AddPriorCase1 $fx;$dir=Join-Path $fx.runtime 'g4-cases\case-1';$state=Read-G4Json (Join-Path $dir 'state.json');$ack=Read-G4Json (Join-Path $dir 'review-ack.json');$folder=Join-Path $fx.settings.bridgeRoot $state.session
 switch($defect){
  'foreign-project'{$state.projectPath='cloud:foreign';WriteJson (Join-Path $dir 'state.json') $state}
  'unreviewed'{$ack.caseEvidenceComplete=$false;WriteJson (Join-Path $dir 'review-ack.json') $ack}
  'snapshot-tamper'{[IO.File]::AppendAllText($ack.reviewedSnapshot,' ')}
  'wrong-version'{$f=Join-Path $folder 'manifest.xml';[IO.File]::WriteAllText($f,[IO.File]::ReadAllText($f).Replace('9.4','9.3'))}
  'changed-core'{$p=Join-Path $fx.runtime 'G4-Diagnose-Provenienz.json';$v=Read-G4Json $p;$v.coreSha256='0'*64;WriteJson $p $v}
  'mutation-journal'{[IO.File]::WriteAllText((Join-Path $folder ($state.requestId+'.journal.xml')),'<journal/>')}
  'wrong-response'{$f=Join-Path $folder ($state.requestId+'.response.xml');[IO.File]::WriteAllText($f,[IO.File]::ReadAllText($f).Replace('cloud-disconnected','other'))}
  'missing-response'{[IO.File]::Move((Join-Path $folder ($state.requestId+'.response.xml')),(Join-Path $folder 'moved.xml'))}
  'unconfirmed-recovery'{$state.recoveryEvidence.verified=$false;WriteJson (Join-Path $dir 'state.json') $state}
 }
 Throws {Invoke-G4Session -Prepare -StartCase 3 -RuntimeDirectory $fx.runtime} ('start3 '+$defect+' rejected')
 Check (!(Test-Path -LiteralPath (Join-Path $fx.runtime 'g4-session-plan.json'))) ($defect+' cannot create a plan')
}
Throws {Invoke-G4Session -Prepare -StartCase 4 -RuntimeDirectory $fx.runtime} 'arbitrary case start disallowed'
$fx=NewUploadFixture;$prepared=Invoke-G4Session -Prepare -StartCase 11 -RuntimeDirectory $fx.runtime;$singlePlan=Read-G4Json $prepared.plan
Check (($prepared.caseOrder -join ',') -ceq '11' -and $singlePlan.startCase -eq 11 -and $singlePlan.control.maximumNewReferences -eq 1) 'single-upload preparation permits exactly one case11 and one new reference'
Check ($singlePlan.baseline.references -eq 61 -and $singlePlan.baseline.archivePdfCount -eq 11 -and $fx.bindingExpectedReferences -eq 61 -and $fx.bindingExpectedPdfs -eq 11) 'single-upload archive and snapshot require exact61/11 binding'
Check ($singlePlan.cases[0].import.source.EndsWith('G4-Upload-25MiB.pdf') -and $singlePlan.cases[0].import.sha256 -ceq (Hash-G4File $singlePlan.cases[0].import.source) -and (Test-Path (Join-Path $fx.runtime 'Fixture\imports\G4-Timeout.pdf'))) 'single-upload binds separate PDF without replacing old fixture'
Check ((@($singlePlan.operatorFlow|Where-Object {$_.phase -like 'restart*' -or $_.phase -like 'web-*'}).Count -eq 0) -and $singlePlan.operatorFlow[1].interruptions -eq 1) 'single-upload operator flow has one network interruption and no restart or Web edit'
$fx=NewFixture;Throws {Invoke-G4Session -Prepare -StartCase 11 -RuntimeDirectory $fx.runtime} 'single-upload rejects old59/9 baseline'
$fx=NewUploadFixture;Throws {Invoke-G4Session -Prepare -StartCase 3 -RuntimeDirectory $fx.runtime} 'legacy profile still rejects61/11 baseline'
$fx=NewUploadFixture;$d=Read-G4Json (Join-Path $fx.runtime 'g4-session-decisions.json');$d.startCase=3;WriteJson (Join-Path $fx.runtime 'g4-session-decisions.json') $d;Throws {Invoke-G4Session -Prepare -StartCase 11 -RuntimeDirectory $fx.runtime} 'single-upload rejects decision for legacy profile'
$fx=NewUploadFixture;$fx.checked.attachmentCount=9;Throws {Invoke-G4Session -Prepare -StartCase 11 -RuntimeDirectory $fx.runtime} 'single-upload rejects archive missing new PDF associations'
$fx=NewUploadFixture;$fx.observer.referenceCount=59;WriteJson (Join-Path $fx.settings.bridgeRoot 'g4-observer.json') $fx.observer;Throws {Invoke-G4Session -Prepare -StartCase 11 -RuntimeDirectory $fx.runtime} 'single-upload rejects mismatched tracked observer baseline'


# Integrate the actual pure module validator with a synthetic Process-shaped object.
Import-Module (Join-Path $PSScriptRoot '..\scripts\G4FaultControl.psm1') -Force
$fx=NewFixture
$fx.processes[0]|Add-Member -NotePropertyName ProcessName -NotePropertyValue 'Citavi'
$fx.processes[0]|Add-Member -NotePropertyName Path -NotePropertyValue 'C:\Synthetic\Citavi.exe'
$manifest=New-Object Xml.XmlDocument;$manifest.LoadXml('<bridge/>')
foreach($pair in @(@('state','open'),@('version','6'),@('implementationVersion','9.4'),@('projectType','DesktopCloud'),@('projectName','CitaviBridgeTest-Matrix'),@('projectPath',$fx.settings.projectPath),@('session',$fx.observer.session),@('processId','1234'),@('projectKey','test-key'),@('startedUtc',[DateTimeOffset]::UtcNow.ToString('o')))){$manifest.DocumentElement.SetAttribute($pair[0],$pair[1])}
[IO.File]::WriteAllText((Join-Path $fx.settings.bridgeRoot 'testproject-session.xml'),$manifest.OuterXml)
$actualFrame=Get-G4Frame $fx.runtime $fx.settings.projectPath
Check ($actualFrame -is [hashtable] -and $actualFrame.session -ceq $fx.observer.session) 'actual module validates normalized ProcessName Path StartedUtc without backend or OS mutation'
$fx.processes[0].Path='C:\Synthetic\Other.exe';Throws {Get-G4Frame $fx.runtime $fx.settings.projectPath} 'actual module rejects mismatched executable identity in frame adapter'
$fx=NewUploadFixture
$fx.processes[0]|Add-Member NoteProperty ProcessName 'Citavi';$fx.processes[0]|Add-Member NoteProperty Path 'C:\Synthetic\Citavi.exe'
$manifest=New-Object Xml.XmlDocument;$manifest.LoadXml('<bridge/>')
foreach($pair in @(@('state','open'),@('version','6'),@('implementationVersion','9.4'),@('projectType','DesktopCloud'),@('projectName','CitaviBridgeTest-Matrix'),@('projectPath',$fx.settings.projectPath),@('session',$fx.observer.session),@('processId','1234'),@('projectKey','test-key'),@('startedUtc',[DateTimeOffset]::UtcNow.ToString('o')))){$manifest.DocumentElement.SetAttribute($pair[0],$pair[1])}
[IO.File]::WriteAllText((Join-Path $fx.settings.bridgeRoot 'testproject-session.xml'),$manifest.OuterXml)
$actualFrame=Get-G4Frame $fx.runtime $fx.settings.projectPath 61
Check ($actualFrame.expectedReferenceCount -eq 61 -and $actualFrame.observer.referenceCount -eq 61) 'actual frame adapter validates explicit61 startup references without OS mutation'
Throws {Get-G4Frame $fx.runtime $fx.settings.projectPath 59} 'actual frame adapter explicit59 rejects61 observer'
$fx.observer.referenceCount=62;WriteJson (Join-Path $fx.settings.bridgeRoot 'g4-observer.json') $fx.observer
$actualFrame=Get-G4Frame $fx.runtime $fx.settings.projectPath 62 61
Check ($actualFrame.observer.referenceCount -eq 62 -and $actualFrame.observer.persistenceTrace.trackedReferences -eq 61) 'real frame accepts bound live62 with unchanged tracked startup61'
Throws {Get-G4Frame $fx.runtime $fx.settings.projectPath 61 61} 'real frame rejects unexpected live62 before a61 dispatch'
$fx.observer.persistenceTrace.trackedReferences=59;WriteJson (Join-Path $fx.settings.bridgeRoot 'g4-observer.json') $fx.observer
Throws {Get-G4Frame $fx.runtime $fx.settings.projectPath 62 61} 'single frame rejects wrong tracked startup count'
$fx.observer.referenceCount=63;$fx.observer.persistenceTrace.trackedReferences=61;WriteJson (Join-Path $fx.settings.bridgeRoot 'g4-observer.json') $fx.observer
Throws {Get-G4Frame $fx.runtime $fx.settings.projectPath 62 61} 'single frame rejects live inventory beyond one planned addition'
$fx.observer.referenceCount=61;WriteJson (Join-Path $fx.settings.bridgeRoot 'g4-observer.json') $fx.observer
$boundCount=Get-G4BoundReferenceCount $fx.runtime $fx.snapshot (Hash-G4File $fx.snapshot) $fx.settings.projectPath 11
Check ($boundCount -eq 61) 'live count reader derives exact61 only from hash and project bound snapshot'
Throws {Get-G4BoundReferenceCount $fx.runtime $fx.snapshot ('0'*64) $fx.settings.projectPath 11} 'live count reader rejects changed snapshot hash'
Throws {Get-G4BoundReferenceCount $fx.runtime $fx.snapshot (Hash-G4File $fx.snapshot) ('cloud:q'+('1'*30)) 11} 'live count reader rejects foreign project snapshot'
$fx.observer.referenceCount=60;$fx.observer.persistenceTrace.trackedReferences=59;WriteJson (Join-Path $fx.settings.bridgeRoot 'g4-observer.json') $fx.observer
$actualFrame=Get-G4Frame $fx.runtime $fx.settings.projectPath 60
Check ($actualFrame.observer.referenceCount -eq 60) 'legacy frame accepts exactly reviewed live60 after import'
$fx.observer.referenceCount=62;$fx.observer.persistenceTrace.trackedReferences=62;WriteJson (Join-Path $fx.settings.bridgeRoot 'g4-observer.json') $fx.observer
$actualFrame=Get-G4Frame $fx.runtime $fx.settings.projectPath 62
Check ($actualFrame.observer.referenceCount -eq 62) 'legacy frame accepts exact reviewed live62 after explicit restart and rebind'



# Review regressions exercise real controller readers/validators before flow mocks.
$fx=NewFixture;$path=Join-Path $fx.settings.bridgeRoot 'g4-observer.json'
Check (!(Test-Path -LiteralPath (Join-Path $fx.runtime 'g4-observer.json')) -and (Test-Path -LiteralPath $path)) 'real observer contract uses bridgeRoot only'
$p=Assert-G4RuntimeProvenance $fx.runtime;Check ($p.diagnosticBuildId -ceq ('d'*64)) 'actual runtime hashes validate before execution'
[IO.File]::AppendAllText((Join-Path $fx.runtime 'G4-Sitzung.cs'),' altered');Throws {Assert-G4RuntimeProvenance $fx.runtime} 'changed macro file rejects runtime provenance'
$fx=NewFixture;$prepared=Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime;$plan=Read-G4Json $prepared.plan
$d=Read-G4Json (Join-Path $fx.runtime 'g4-session-decisions.json');$d.userConfirmed=$false;WriteJson (Join-Path $fx.runtime 'g4-session-decisions.json') $d
Throws {Assert-G4Decisions $fx.runtime $plan} 'unconfirmed user phase and waiver choices block live run'
$expected=Get-G4Binding ([pscustomobject]$fx.observer);$changed=Get-G4Binding ([pscustomobject]$fx.observer);$changed.observerNonce='e'*32
Throws {Assert-G4Binding $expected $changed} 'new nonce cannot silently replace initial session binding'
$before=Join-Path $fx.runtime 'approved.xml';[IO.File]::Copy($fx.snapshot,$before)
$doc=Read-G4Xml $fx.snapshot;$doc.SelectSingleNode('/CitaviExchangeData/References/Reference/Title').InnerText='changed without approval';[IO.File]::WriteAllText($fx.snapshot,$doc.OuterXml)
Throws {Assert-G4Baseline $fx.runtime $before $fx.snapshot} 'same title count cannot conceal changed bibliographic baseline'
$web=Wait-G4WebSync (FixtureFrame) (ReferenceId 1) 'changed without approval'
Check $web.observed 'actual Web sync reader sees expected title in exact SDK snapshot before dispatch'
$cycle=[pscustomobject]@{self=$null};$cycle.self=$cycle;$errorRecord=New-Object Management.Automation.ErrorRecord ([Exception]::new('bounded review error')),'review-test',([Management.Automation.ErrorCategory]::InvalidData),$cycle
$plain=Convert-G4JobOutput @($errorRecord,([pscustomobject]@{clientReturned=$true;clientError='';output=@(('X'*400000));requestId='';session=''}))
$json=ConvertTo-Json -InputObject $plain -Depth 20
Check ($json.Length -lt 270000 -and $json.Contains('bounded review error') -and !$json.Contains('self')) 'cyclic ErrorRecords and huge job output become bounded primitive evidence'
$frame=FixtureFrame;$fault='f'*32;$guid=[guid]'30000000-0000-0000-0000-000000000001';$faultDir=Join-Path $fx.runtime ('g4-faults\'+$fault);[void][IO.Directory]::CreateDirectory($faultDir)
$lease=@{schema=2;token=('a'*32);faultId=$fault;adapterGuid=$guid.ToString();projectPath=$frame.projectPath;session=$frame.session}
$receipt=@{schema=2;token=$lease.token;faultId=$fault;adapterGuid=$guid.ToString();projectPath=$frame.projectPath;session=$frame.session;state='recovery-observed';administrativelyRestored=$true;workerExited=$true;workerIdentityVerified=$true;uncertainCimCompletion=$false}
WriteJson (Join-Path $faultDir 'arm.json') @{token=$lease.token};WriteJson (Join-Path $faultDir 'lease.json') $lease;WriteJson (Join-Path $faultDir 'watchdog-result.json') $receipt
Check (Read-G4Recovery $frame $fault $guid).verified 'terminal Watchdog receipt verified independently of job success'
$receipt.token='b'*32;WriteJson (Join-Path $faultDir 'watchdog-result.json') $receipt
Throws {Read-G4Recovery $frame $fault $guid} 'other watchdog token cannot confirm recovery'
$receipt.token=$lease.token;$receipt.state='recovery-unconfirmed';WriteJson (Join-Path $faultDir 'watchdog-result.json') $receipt
Check (!(Read-G4Recovery $frame $fault $guid).verified) 'unconfirmed watchdog state never becomes verified recovery'
Cancel-G4Fault $frame $fault
$cancel=Read-G4Json (Join-Path $faultDir 'cancel.json')
$tokenOnly=Join-Path $fx.runtime 'token-only';[void][IO.Directory]::CreateDirectory($tokenOnly);[IO.File]::Copy((Join-Path $faultDir 'cancel.json'),(Join-Path $tokenOnly 'cancel.json'))
$module=Get-Module G4FaultControl;$workerSource=& $module {Get-G4WorkerWatchdogSource};$pt=$null;$pe=$null;$ast=[Management.Automation.Language.Parser]::ParseInput($workerSource,[ref]$pt,[ref]$pe)
$cancelAst=$ast.Find({param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -ceq 'Cancelled'},$true)
$body=$cancelAst.Body.Extent.Text;$actualCancelled=[scriptblock]::Create($body.Substring(1,$body.Length-2));$dir=$tokenOnly
Check ($cancel.token -ceq $lease.token -and $cancel.projectPath -ceq $lease.projectPath -and $cancel.session -ceq $lease.session -and (& $actualCancelled) -and (Test-Path -LiteralPath (Join-Path $faultDir 'cancel-before-start.json'))) 'timeout durably cancels both prelease and token-bound paths'
Throws {Assert-G4RecoveryAcknowledgement @{approvedToContinue=$true} @{faultId=$fault} $guid} 'general approval cannot replace explicit adapter recovery confirmation'
$recoveryAck=@{adapterStateConfirmed=$true;recoveryConfirmed=$true;pendingFaultResolved=$true;faultId=$fault;adapterInterfaceGuid=$guid.ToString();adapterObservedUtc=[DateTimeOffset]::UtcNow.ToString('o')}
Assert-G4RecoveryAcknowledgement $recoveryAck @{faultId=$fault} $guid;Check $true 'fresh explicit recovery acknowledgement checks actual selected adapter Up'
function Get-Job {[CmdletBinding()]param([int]$Id) return [pscustomobject]@{State='Running'}}
Throws {Assert-G4RecoveryAcknowledgement $recoveryAck @{faultId=$fault;networkJob=@{jobId=1}} $guid} 'explicit adapter ack cannot overtake an active fault job'
Remove-Item Function:Get-Job
$fakeTime=Get-G4Now;$timing=@{caseNumber=2;requestId=('d'*32);recoveryEvidence=@{verified=$true;receipt=@{phaseHit=$false;responseAlreadyPresent=$false;disabledUtc=$fakeTime.UtcDateTime.ToString('o');observedPhaseUtc=$fakeTime.UtcDateTime.ToString('o')}}}
Check (!(Confirm-G4FaultTiming $frame $timing)) 'disabled outside journal or upload phase is not a phase hit'
$timingJournal=Join-Path $frame.folder ($timing.requestId+'.journal.xml');[IO.File]::WriteAllText($timingJournal,'<journal state="prepared"/>');$timing.trigger=@{journal=$timingJournal}
$timing.recoveryEvidence.receipt.phaseHit=$true;Check (Confirm-G4FaultTiming $frame $timing) 'matching post-disable phase timestamps count only with bound recovery'
[IO.File]::WriteAllText($timingJournal,'<journal state="applied"/>');(Get-Item -LiteralPath $timingJournal).LastWriteTimeUtc=$fakeTime.UtcDateTime.AddSeconds(-1)
Check (!(Confirm-G4FaultTiming $frame $timing)) 'terminal journal written before adapter disable cannot count as an in-flight fault'
[IO.File]::WriteAllText($timingJournal,'<journal state="prepared"/>')
$timing.recoveryEvidence.receipt.responseAlreadyPresent=$true;Check (!(Confirm-G4FaultTiming $frame $timing)) 'response predating disabled phase cannot count as fault during processing'

# Every destructive entrypoint below is replaced with a deterministic local simulator.
$script:originalReadJson=${function:Read-G4Json}
function Read-G4Json([string]$Path,[long]$Limit=1048576){
 $result=& $script:originalReadJson $Path $Limit
 if((Split-Path -Leaf $Path) -ceq 'g4-observer.json'){
  $control=Join-Path $script:fixture.settings.bridgeRoot 'g4-control.json'
  if((Test-Path -LiteralPath $control) -and !$script:fixture.rejectClose){$c=& $script:originalReadJson $control 8192;$result.closeAttempt=[pscustomobject]@{controlId=$c.controlId;requestId=$c.requestId;targetLocationId=$c.targetLocationId;state='cancelled-by-formclosing';attempted=$true;formClosingEventObserved=$true;cancelled=$true;disposed=$false}
   if($script:fixture.closeSequence){
    $script:fixture.closeReads++
    $threshold=if($script:fixture.closeSequence -ceq 'late-terminal'){4}else{2}
    if($script:fixture.closeReads -lt $threshold -or $script:fixture.closeSequence -ceq 'never-terminal'){$result.closeAttempt.state='close-attempting';$result.closeAttempt.formClosingEventObserved=$false;$result.closeAttempt.cancelled=$false}
    elseif($script:fixture.closeSequence -ceq 'terminal-rejected'){$result.closeAttempt.state='not-proven-blocked';$result.closeAttempt.cancelled=$false}
    elseif($script:fixture.closeSequence -ceq 'foreign-terminal'){$result.closeAttempt.controlId='f'*32}
   }
  }
 };return $result
}
function Start-G4Backend([string]$Runtime,[string]$Operation,[hashtable]$Arguments){$script:fixture.backendOperations+=@($Operation);$script:fixture.lastBackendTimeout=$Arguments.TimeoutSeconds;if($Operation -ceq 'apply-batch'){$script:fixture.lastBatchTimeout=$Arguments.TimeoutSeconds};$script:fixture.events+=@('backend');return [pscustomobject]@{Id=1;State='Completed';Operation=$Operation}}
function Start-G4Network([hashtable]$Frame,[string]$FaultId,[guid]$AdapterGuid,$Trigger=$null,[switch]$Prewarm,[string]$Marker,[string]$ExpectedPhase,[string]$FaultJobStartedUtc){$script:fixture.networks++;$script:fixture.events+=@('prewarm');return [pscustomobject]@{Id=2;State='Completed'}}
function Wait-G4NetworkReady([hashtable]$Frame,[string]$FaultId,[guid]$AdapterGuid,$Job,[string]$Marker,[string]$Phase){$script:fixture.events+=@('ready');if($script:fixture.readinessMissing){throw 'No readiness'};return @{marker=$Marker;phase=$Phase;lease=@{preGoDeadlineUtc=[DateTimeOffset]::UtcNow.AddSeconds(60).ToString('o')}}}
function Write-G4Go([hashtable]$Frame,$Binding,$Trigger,[string]$FaultJobStartedUtc){$script:fixture.goes++;$script:fixture.lastNetworkTrigger=$Trigger;$script:fixture.events+=@('go');return @{goWrittenUtc=[DateTimeOffset]::UtcNow.UtcDateTime.ToString('o')}}
function Wait-G4Recovery([hashtable]$Frame,[string]$FaultId,[guid]$AdapterGuid){if($script:fixture.phaseMissed){return @{verified=$false;noFaultStarted=$true}};return Read-G4Recovery $Frame $FaultId $AdapterGuid}
function Wait-G4Disabled([hashtable]$Frame,[string]$FaultId,[guid]$AdapterGuid,$FaultJob=$null){$script:fixture.disabledAcks++;return @{event='disabled';faultId=$FaultId;adapterGuid=$AdapterGuid.ToString();routeToCitaviVerified=$false}}
function Invoke-G4Kill([hashtable]$Frame,[string]$FaultId,$Trigger){$script:fixture.kills++;$script:fixture.lastKillTrigger=$Trigger;return @{TerminationAttempted=$true;ProcessId=1234}}
function Wait-G4Job($Job,[int]$Seconds=145){if($Job.Id -eq 1 -and $Job.Operation -ceq 'apply-batch'){$script:fixture.lastBackendWaitSeconds=$Seconds};if($script:fixture.networkMode -ceq 'job-still-running'){return @{state='job-still-running';jobId=1;output=@()}};return @{state='Completed';output=@([pscustomobject]@{clientReturned=$true;clientError=$null;output=@('<result ok="true" requestId="'+('c'*32)+'"/>')})}}
function Wait-G4Trigger([hashtable]$Frame,[string]$Marker,[string]$Kind,$Job){if($script:fixture.phaseMissed){return $null};$proofPath=Join-Path $Frame.folder (('c'*32)+$(if($Kind -ceq 'batch'){'.journal.xml'}else{'.import.xml'}));[IO.File]::WriteAllText($proofPath,'<journal state="prepared"/>');$trigger=@{requestId=('c'*32);phase='synthetic-mocked-phase';journal=$proofPath};if($Kind -ceq 'upload'){$trigger.locationId=LocationId 1;$trigger.referenceId=ReferenceId 1};return $trigger}
$script:actualAcknowledgement=(Get-Item Function:Wait-G4Acknowledgement).ScriptBlock
function New-FixtureReadback([string]$AckPath,$Expected,$Ack){
 if($Expected.caseNumber -notin @(3,11) -or $script:fixture.omitReadback -eq $Expected.caseNumber){return}
 $dir=Split-Path -Parent $AckPath;$statePath=Join-Path $dir 'state.json';$state=Read-G4Json $statePath
 $next=if($Expected.caseNumber -eq 3){4}else{12}
 $receipt=@{schema=1;nextCaseNumber=$next;previousCaseNumber=$Expected.caseNumber;sessionPlanId=$Expected.sessionPlanId;projectPath=$Expected.projectPath;previousCaseRunId=$Expected.caseRunId;source='user-reported-citavi-web';outcome='matches-reviewed-baseline';independentOfSdk=$true;userConfirmed=$true;userStatement='Synthetic web observation, no remote request';reviewAckSha256=(Hash-G4File $AckPath);reviewedSnapshotSha256=$Ack.reviewedSnapshotSha256;observedUtc=([DateTimeOffset]::UtcNow.ToString('o'));referenceInventoryMatches=$true;pdfAssociationsMatch=$true}
 if($Expected.caseNumber -eq 3){
  $request=[guid]::NewGuid().ToString('N');$state|Add-Member -NotePropertyName requestId -NotePropertyValue $request -Force
  $state|Add-Member -NotePropertyName marker -NotePropertyValue 'Synthetic case3 marker' -Force;$inputPath=Join-Path $dir 'changes.json';$state|Add-Member -NotePropertyName input -NotePropertyValue $inputPath -Force;WriteJson $statePath $state
  WriteJson $inputPath @(@{id=(ReferenceId 1);field='CustomField2';expected='';value=$state.marker});$receipt.inputSha256=Hash-G4File $inputPath
  $journal=Join-Path $script:fixture.settings.bridgeRoot ($state.session+'\'+$request+'.journal.xml')
  [IO.File]::WriteAllText($journal,('<journal requestId="'+$request+'" projectKey="'+$script:fixture.settings.cloudProjectId+'" projectPath="'+$Expected.projectPath+'"><change id="'+(ReferenceId 1)+'" field="CustomField2"><before/></change></journal>'));$receipt.journalSha256=Hash-G4File $journal
  $receipt.fields=@(@{referenceId=(ReferenceId 1);field='CustomField2';expected='';observed=''})
 }
 WriteJson (Join-Path $dir ('pre-crash-'+$next+'-readback.json')) $receipt
}
function Wait-G4Acknowledgement([string]$Path,[hashtable]$Expected,[int]$Seconds=1800){
 $script:fixture.ackWaits++
 if($script:fixture.endedSession -and $Expected.caseNumber -eq 11 -and $script:fixture.endedAck -ceq 'none'){return $null}
 $ack=@{schema=1;approvedToContinue=$true;caseEvidenceComplete=$true;unknownOutcomeResolved=($script:fixture.resolveUnknown -eq $true);reviewedSnapshot=$script:fixture.snapshot;reviewedSnapshotSha256=(Hash-G4File $script:fixture.snapshot)}
 if($script:fixture.endedSession -and $Expected.caseNumber -eq 11){$ack.caseEvidenceComplete=($script:fixture.endedAck -ceq 'positive')}
 foreach($key in $Expected.Keys){$ack[$key]=$Expected[$key]}
 if($Expected.caseNumber -in @(3,11)){WriteJson $Path $ack;New-FixtureReadback $Path $Expected $ack}
 if($script:fixture.endedSession -and $Expected.caseNumber -eq 11){return & $script:actualAcknowledgement $Path $Expected 1};return $ack
}
function Find-G4OwnedCommand([hashtable]$Frame,[string]$Marker,[string]$Operation){return @{id=('c'*32)}}
function Read-G4Recovery([hashtable]$Frame,[string]$FaultId,[guid]$AdapterGuid){if($script:fixture.endedPhase){
 $now=Get-G4Now;$request='c'*32;$path=Join-Path $Frame.folder ($request+'.response.xml')
 [IO.File]::WriteAllText($path,('<result requestId="'+$request+'" session="'+$Frame.session+'" projectPath="'+$Frame.projectPath+'" projectKey="'+$Frame.projectKey+'" ok="false"/>'))
 [IO.File]::SetLastWriteTimeUtc($path,$now.AddMilliseconds(-100).UtcDateTime)
 $receipt=@{phaseHit=$false;responseAlreadyPresent=$true;faultDuringPhaseEndedAfter=$true;disabledUtc=$now.AddSeconds(-2).ToString('o');uploadPendingBeforeDisableUtc=$now.AddSeconds(-3).ToString('o');uploadPendingAfterDisableUtc=$now.AddSeconds(-1.5).ToString('o');uploadEndedObservedUtc=$now.AddSeconds(-1).ToString('o');requestResponseObservedUtc=([DateTimeOffset](Get-Item -LiteralPath $path).LastWriteTimeUtc).ToString('o');ownedReferenceId=(ReferenceId 1);ownedLocationId=(LocationId 1)}
 if($script:fixture.endedPhase -ceq 'no-post-pending'){$receipt.uploadPendingAfterDisableUtc=$null}
 return @{verified=$true;state='recovery-observed';receipt=$receipt}
};if($script:fixture.networkMode -ceq 'missing'){throw 'Missing terminal recovery evidence'};return @{verified=($script:fixture.networkMode -cne 'unconfirmed');state='recovery-observed';receipt=@{phaseHit=$true;responseAlreadyPresent=$false;disabledUtc=[DateTimeOffset]::UtcNow.AddMilliseconds(-2).ToString('o');observedPhaseUtc=[DateTimeOffset]::UtcNow.AddMilliseconds(-1).ToString('o')}}}
function Wait-G4WebSync([hashtable]$Frame,[string]$Id,[string]$Expected){return @{observed=(!$script:fixture.webSyncMissing);title=$Expected}}

$script:actualStateWriter=(Get-Item Function:Write-G4State).ScriptBlock
function Write-G4State([string]$Path,$Value){if($Value.caseNumber -eq 11 -and $Value.triggerObservedUtc -and !$Value.goWrittenUtc){$script:fixture.badStateBeforeGo=$true};& $script:actualStateWriter $Path $Value}

foreach($number in @(1,3,4,5,6,11,12)){
 $fx=NewFixture;$fx.backendOperations=@();$fx.networks=0;$fx.kills=0;$fx.disabledAcks=0;$fx.ackWaits=0;$fx.phaseMissed=$false;$frame=FixtureFrame
 if($number -in @(4,12)){$syntheticCheckpoint=Join-Path $fx.runtime 'synthetic-trace-checkpoint.json';WriteJson $syntheticCheckpoint @{synthetic=$true};$frame.preCrashTraceCheckpoint=@{path=$syntheticCheckpoint;sha256=(Hash-G4File $syntheticCheckpoint)}}
 if($number -eq 1){[IO.Directory]::Move((Join-Path $fx.runtime 'g4-cases\case-1'),(Join-Path $fx.runtime 'historical-case1'))}
 $result=Invoke-G4SessionCase $frame $number ('e'*32) ([guid]'30000000-0000-0000-0000-000000000001')
 Check ($result.state -ceq 'facts-collected-root-review-required' -and $result.requiresRootReview -and !$result.gatePassed) ('case '+$number+' simulator collects facts without pass claim')
 $networkExpected=if($number -in @(1,2,3,11)){1}else{0};$killExpected=if($number -in @(4,12)){1}else{0}
 Check ($fx.networks -eq $networkExpected -and $fx.kills -eq $killExpected -and $fx.disabledAcks -eq $networkExpected) ('case '+$number+' dispatches only expected typed fault')
 if($number -in @(4,12)){
  Check ($result.preCrashTraceCheckpoint.sha256 -ceq $frame.preCrashTraceCheckpoint.sha256) ('case '+$number+' retains precrash trace hash in actual result')
  $savedCase=Read-G4Json (Join-Path $fx.runtime ('g4-cases\case-'+$number+'\state.json'))
  Check ($savedCase.preCrashTraceCheckpoint.path -ceq $syntheticCheckpoint -and $savedCase.preCrashTraceCheckpoint.sha256 -ceq (Hash-G4File $syntheticCheckpoint)) ('case '+$number+' durably pins checkpoint in actual case state')
 }
 $expected=if($number -in @(5,11,12)){'import-record'}elseif($number -eq 3){'apply-batch,save'}else{'apply-batch'}
 Check (($fx.backendOperations -join ',') -ceq $expected) ('case '+$number+' publishes planned operations exactly once')
 if($number -in @(1,2,3,11)){Check (($fx.events -join ',').StartsWith('prewarm,ready,')) ('case '+$number+' worker ready before backend publication');Check ($result.faultJobStartedUtc -and $result.goWrittenUtc) ('case '+$number+' carries fault start and go timestamps')}
 if($number -in @(2,11)){Check ($fx.lastNetworkTrigger.requestId -ceq ('c'*32)) ('case '+$number+' passes exact request phase to fault module')}
 if($number -in @(4,12)){Check ($fx.lastKillTrigger.requestId -ceq ('c'*32)) ('case '+$number+' passes exact request phase to process module')}
 if($number -eq 3){Check ($fx.lastBatchTimeout -ge 1 -and $fx.lastBatchTimeout -le 58 -and $fx.lastBackendWaitSeconds -ge 1 -and $fx.lastBackendWaitSeconds -le 58) 'case3 client and wait stay inside immutable pre-Go deadline'}
 if($number -eq 11){Check ($fx.badStateBeforeGo -ne $true) 'go precedes trigger state persistence'}
 if($number -eq 5){Check ($result.closeAttempt.cancelled -and !$result.closeAttempt.disposed -and $result.control.targetLocationId -ceq (LocationId 1)) 'close attempt bound to exact owned location and cancellation evidence'}
 if($number -eq 6){Check ($fx.ackWaits -eq 1 -and $result.webChallenge.referenceId) 'case six pauses for exactly one bound Web edit'}
}
$fx=NewFixture;$fx.backendOperations=@();$fx.networks=0;$fx.kills=0;$fx.disabledAcks=0;$fx.ackWaits=0;$fx.phaseMissed=$true;$frame=FixtureFrame
$result=Invoke-G4SessionCase $frame 11 ('e'*32) ([guid]'30000000-0000-0000-0000-000000000001')
Check ($result.state -ceq 'phase-missed' -and $fx.networks -eq 1 -and !$fx.goes -and $result.noFaultStarted -and $fx.kills -eq 0 -and $fx.backendOperations.Count -eq 1) 'missed phase neither injects a late fault nor retries'

$fx=NewFixture;$fx.backendOperations=@();$fx.networks=0;$fx.kills=0;$fx.disabledAcks=0;$fx.ackWaits=0;$fx.readinessMissing=$true
$result=Invoke-G4SessionCase (FixtureFrame) 11 ('e'*32) ([guid]'30000000-0000-0000-0000-000000000001')
Check ($fx.backendOperations.Count -eq 0 -and !$fx.goes -and !$result.gatePassed) 'prewarm readiness failure publishes no backend request'

$script:realCancel=(Get-Item Function:Cancel-G4Fault).ScriptBlock
function Cancel-G4Fault([hashtable]$Frame,[string]$FaultId){throw [IO.IOException]::new('Simulated cancellation write failure')}
$fx=NewFixture;$fx.backendOperations=@();$fx.networks=0;$fx.kills=0;$fx.disabledAcks=0;$fx.ackWaits=0;$fx.phaseMissed=$true
$result=Invoke-G4SessionCase (FixtureFrame) 11 ('e'*32) ([guid]'30000000-0000-0000-0000-000000000001')
$stored=Read-G4Json (Join-Path $fx.runtime 'g4-cases\case-11\state.json')
Check ($result.state -ceq 'recovery-unconfirmed' -and $result.requiresRecoveryAcknowledgement -and $stored.cancellationError -and $stored.networkJob.state -ceq 'Completed' -and $stored.recoveryEvidence.noFaultStarted) 'cancel IO failure still waits for terminal proof and persists conservative final state'
Set-Item Function:Cancel-G4Fault -Value $script:realCancel
# Missing or unconfirmed network terminal evidence must override apparent job success.
foreach($networkMode in @('unconfirmed','missing','job-still-running')){
 $fx=NewFixture;$fx.backendOperations=@();$fx.networks=0;$fx.kills=0;$fx.disabledAcks=0;$fx.ackWaits=0;$fx.phaseMissed=$false;$fx.networkMode=$networkMode
 [IO.Directory]::Move((Join-Path $fx.runtime 'g4-cases\case-1'),(Join-Path $fx.runtime 'historical-case1'))
 $result=Invoke-G4SessionCase (FixtureFrame) 1 ('e'*32) ([guid]'30000000-0000-0000-0000-000000000001')
 Check ($result.state -ceq 'recovery-unconfirmed' -and $result.requiresRecoveryAcknowledgement) ($networkMode+' fault result blocks progression independently of client result')
}
$fx=NewFixture;$fx.backendOperations=@();$fx.networks=0;$fx.kills=0;$fx.disabledAcks=0;$fx.ackWaits=0;$fx.phaseMissed=$false;$fx.webSyncMissing=$true
$result=Invoke-G4SessionCase (FixtureFrame) 6 ('e'*32) ([guid]'30000000-0000-0000-0000-000000000001')
Check ($result.state -ceq 'web-sync-not-observed' -and $fx.backendOperations.Count -eq 0) 'Web acknowledgement without observed SDK title sends no stale-value batch'
$fx=NewFixture;$fx.backendOperations=@();$fx.networks=0;$fx.kills=0;$fx.disabledAcks=0;$fx.ackWaits=0;$fx.phaseMissed=$false;$fx.rejectClose=$true
$result=Invoke-G4SessionCase (FixtureFrame) 5 ('e'*32) ([guid]'30000000-0000-0000-0000-000000000001')
Check ($result.state -ceq 'control-unanswered-or-rejected' -and !$result.closeAttempt) 'unanswered or rejected close control is explicitly incomplete'

# Real controller polling: an intermediate receipt is not a terminal result.
foreach($closeMode in @('next-terminal','late-terminal','never-terminal','terminal-rejected','foreign-terminal')){
 $fx=NewFixture;$fx.backendOperations=@();$fx.networks=0;$fx.kills=0;$fx.disabledAcks=0;$fx.ackWaits=0;$fx.phaseMissed=$false;$fx.closeSequence=$closeMode;$fx.closeReads=0
 $result=Invoke-G4SessionCase (FixtureFrame) 5 ('e'*32) ([guid]'30000000-0000-0000-0000-000000000001')
 $success=$closeMode -in @('next-terminal','late-terminal')
 Check (($result.state -ceq 'facts-collected-root-review-required') -eq $success) ($closeMode+' intermediate close receipt receives correct terminal classification')
 Check ($fx.closeReads -ge 2 -and ($fx.backendOperations -join ',') -ceq 'import-record') ($closeMode+' polls after intermediate receipt without repeating import')
}


$fx=NewFixture;$fx.backendOperations=@();Throws {Invoke-G4SessionCase (FixtureFrame) 2 ('e'*32) ([guid]'30000000-0000-0000-0000-000000000001')} 'accepted not-producible case2 cannot dispatch directly';Check (!$fx.backendOperations.Count) 'case2 dispatches no batch'

# Exercise the real case finalizer and the real ended-after classifier.
$script:actualSessionCase=(Get-Item Function:Invoke-G4SessionCase).ScriptBlock
foreach($endedMode in @('ordered','no-post-pending')){
 $fx=NewFixture;$fx.backendOperations=@();$fx.networks=0;$fx.kills=0;$fx.disabledAcks=0;$fx.ackWaits=0;$fx.endedPhase=$endedMode
 $result=Invoke-G4SessionCase (FixtureFrame) 11 ('e'*32) ([guid]'30000000-0000-0000-0000-000000000001')
 $stored=Read-G4Json (Join-Path $fx.runtime 'g4-cases\case-11\state.json')
 $expectedState=if($endedMode -ceq 'ordered'){'fault-during-phase-ended-after'}else{'phase-missed'}
 Check ($result.state -ceq $expectedState -and $stored.state -ceq $expectedState -and $result.requiresRootReview -and !$result.gatePassed -and $fx.networks -eq 1 -and $fx.backendOperations.Count -eq 1) ($endedMode+' real case11 finalizer persists reviewed ended-after classification without pass or retry')
}
# Full loop and Resume are simulated too; this small module exposes only inert parameter contracts.
$fx=NewFixture;$prepared=Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime
$stub=@'
function Assert-G4Context {param($Settings,$Manifest,$Observer,$CitaviProcesses,$RuntimeDirectory,$ExpectedProjectPath,$ExpectedSession,$ExpectedObserverNonce)}
function Invoke-G4NetworkLoss {param($ExpectedRequestId,$ExpectedPhase,$ExpectedLocationId) throw 'Fault simulator must intercept'}
function Stop-G4VerifiedCitavi {param($ExpectedRequestId,$ExpectedPhase,$ExpectedLocationId) throw 'Fault simulator must intercept'}
Export-ModuleMember -Function Assert-G4Context,Invoke-G4NetworkLoss,Stop-G4VerifiedCitavi
'@
[IO.File]::WriteAllText((Join-Path $fx.runtime 'G4FaultControl.psm1'),$stub)
$proof=Read-G4Json (Join-Path $fx.runtime 'G4-Diagnose-Provenienz.json');$proof.helperTextSha256.faultControl=G4-TextHash $stub;WriteJson (Join-Path $fx.runtime 'G4-Diagnose-Provenienz.json') $proof
function Get-G4Frame([string]$Runtime,[string]$ExpectedProjectPath,[int]$ExpectedReferenceCount=0,[int]$ExpectedTrackingCount=0){$script:fixture.lastExpectedReferenceCount=$ExpectedReferenceCount;if(!$script:fixture.ContainsKey('frameExpectedCounts')){$script:fixture.frameExpectedCounts=@()};$script:fixture.frameExpectedCounts+=@($ExpectedReferenceCount);$f=FixtureFrame;$f.expectedReferenceCount=$ExpectedReferenceCount;return $f}
function Invoke-G4SessionCase([hashtable]$Frame,[int]$CaseNumber,[string]$SessionPlanId,[guid]$AdapterGuid){
 $script:fixture.simulatedCases+=@($CaseNumber);if($CaseNumber -eq 11 -and $script:fixture.endedSession){return & $script:actualSessionCase $Frame $CaseNumber $SessionPlanId $AdapterGuid};$directory=Join-Path $Frame.runtime ('g4-cases\case-'+$CaseNumber);[void][IO.Directory]::CreateDirectory($directory)
 $state=@{schema=1;caseNumber=$CaseNumber;caseRunId=[guid]::NewGuid().ToString('N');sessionPlanId=$SessionPlanId;projectPath=$Frame.projectPath;session=$Frame.session;state=$(if($script:fixture.caseStates -and $script:fixture.caseStates.ContainsKey($CaseNumber)){$script:fixture.caseStates[$CaseNumber]}else{'facts-collected-root-review-required'});gatePassed=$false;fault=$null;faultId=('f'*32)}
 Write-G4State (Join-Path $directory 'state.json') $state;return [pscustomobject]$state
}
$legacyFixture=$fx
function SingleRunFixture {
 $f=NewUploadFixture;$prepared=Invoke-G4Session -Prepare -StartCase 11 -RuntimeDirectory $f.runtime
 [IO.File]::WriteAllText((Join-Path $f.runtime 'G4FaultControl.psm1'),$stub)
 $proof=Read-G4Json (Join-Path $f.runtime 'G4-Diagnose-Provenienz.json');$proof.helperTextSha256.faultControl=G4-TextHash $stub;WriteJson (Join-Path $f.runtime 'G4-Diagnose-Provenienz.json') $proof
 $f.simulatedCases=@();$f.ackWaits=0;return $f
}
$fx=SingleRunFixture
$singleResult=Invoke-G4Session -Run -StartCase 11 -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions
Check ($singleResult.state -ceq 'single-case-facts-collected-no-gate-release' -and $singleResult.evidenceScope -ceq 'single-case-11' -and $singleResult.nextCaseIndex -eq 1 -and !$singleResult.gatePassed) 'single-upload run finishes one reviewed fact without gate release or process-termination confirmation'
Check (($fx.simulatedCases -join ',') -ceq '11' -and $fx.ackWaits -eq 1 -and ($fx.frameExpectedCounts -join ',') -ceq '61,61,0') 'single-upload run dispatches only case11 with stage-bound frame counts'
$singleResult=Invoke-G4Session -Run -Resume -StartCase 11 -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions
Check ($singleResult.nextCaseIndex -eq 1 -and $fx.simulatedCases.Count -eq 1) 'single-upload completed Resume never repeats import'
foreach($defect in @('default-start','extra-case','foreign-pdf','wrong-pdf-hash','wrong-count','wrong-decision-profile','stale-archive')){
 $fx=SingleRunFixture;$planPath=Join-Path $fx.runtime 'g4-session-plan.json';$singlePlan=Read-G4Json $planPath
 switch($defect){
  'extra-case' {$singlePlan.cases+=@{number=12;action='terminate-during-upload'}}
  'foreign-pdf' {$singlePlan.cases[0].import.source=Join-Path $fx.runtime 'Fixture\imports\G4-Timeout.pdf'}
  'wrong-pdf-hash' {$singlePlan.cases[0].import.sha256='0'*64}
  'wrong-count' {$singlePlan.baseline.references=59}
  'wrong-decision-profile' {$d=Read-G4Json (Join-Path $fx.runtime 'g4-session-decisions.json');$d.startCase=3;WriteJson (Join-Path $fx.runtime 'g4-session-decisions.json') $d}
  'stale-archive' {$singlePlan.baseline.archiveBinding.archiveCreatedUtc=[DateTimeOffset]::UtcNow.AddHours(-3).ToString('o')}
 }
 WriteJson $planPath $singlePlan
 if($defect -ceq 'default-start'){Throws {Invoke-G4Session -Run -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination} 'single-upload requires explicit StartCase11 on Run'}else{Throws {Invoke-G4Session -Run -StartCase 11 -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions} ('single-upload '+$defect+' rejected')}
 Check (!$fx.simulatedCases.Count) ('single-upload '+$defect+' never dispatches any case')
}
foreach($number in @(4,5,6,12)){
 $fx=NewUploadFixture;$fx.backendOperations=@();$fx.networks=0;$fx.kills=0;$frame=FixtureFrame;$frame.startCase=11
 Throws {& $script:actualSessionCase $frame $number ('e'*32) ([guid]'30000000-0000-0000-0000-000000000001')} ('single-upload direct case'+$number+' disallowed')
 Check (!$fx.backendOperations.Count -and !$fx.networks -and !$fx.kills) ('single-upload direct case'+$number+' causes no adapter or process action')
}
foreach($pdfMode in @('bound','foreign-path','changed-hash','foreign-title-template')){
 $fx=NewUploadFixture;$fx.backendOperations=@();$fx.networks=0;$fx.kills=0;$fx.disabledAcks=0;$fx.ackWaits=0;$fx.phaseMissed=$false;$frame=FixtureFrame;$frame.startCase=11
 $frame.expectedPdfPath=Join-Path $fx.runtime 'Fixture\imports\G4-Upload-25MiB.pdf';$frame.expectedPdfHash=Hash-G4File $frame.expectedPdfPath
 $frame.expectedTitleTemplate=if($pdfMode -ceq 'foreign-title-template'){'Foreign {caseRunId}'}else{'Citavi G4 11 {caseRunId}'}
 if($pdfMode -ceq 'foreign-title-template'){Throws {& $script:actualSessionCase $frame 11 ('e'*32) ([guid]'30000000-0000-0000-0000-000000000001')} 'foreign planned title rejected before case publication';Check (!$fx.backendOperations.Count -and !$fx.networks -and !$fx.kills) 'foreign planned title has no adapter or process action';continue}
 if($pdfMode -ceq 'foreign-path'){$frame.expectedPdfPath=Join-Path $fx.runtime 'Fixture\imports\G4-Timeout.pdf'}
 if($pdfMode -ceq 'changed-hash'){$frame.expectedPdfHash='0'*64}
 $result=& $script:actualSessionCase $frame 11 ('e'*32) ([guid]'30000000-0000-0000-0000-000000000001')
 if($pdfMode -ceq 'bound'){
  $record=Read-G4Xml $result.input
  Check ($result.state -ceq 'facts-collected-root-review-required' -and ($fx.backendOperations -join ',') -ceq 'import-record' -and $fx.networks -eq 1 -and !$fx.kills) 'actual single-upload case publishes one import and one network job without process kill'
  Check ($record.DocumentElement.SelectSingleNode('file').GetAttribute('source') -ceq $frame.expectedPdfPath -and $record.DocumentElement.SelectSingleNode('file').GetAttribute('sha256') -ceq $frame.expectedPdfHash) 'actual single-upload record carries separate exact path and checked hash'
 }else{Check (!$fx.backendOperations.Count -and !$fx.networks -and !$fx.kills -and $result.error) ('actual single-upload '+$pdfMode+' rejected before publication or fault')}
}
$fx=$legacyFixture;$script:fixture=$fx;$fx.observer.observedUtc=[DateTimeOffset]::UtcNow.ToString('o');WriteJson (Join-Path $fx.settings.bridgeRoot 'g4-observer.json') $fx.observer
$fx.simulatedCases=@();$fx.ackWaits=0
$runResult=Invoke-G4Session -Run -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination
Check ((@($runResult.notProducibleCases)-join ',') -ceq '2' -and $runResult.notProducibleResults[0].state -ceq 'not-producible-accepted' -and !$runResult.notProducibleResults[0].passed -and (@($runResult.missingRequiredCases)-join ',') -cnotmatch '2') 'case2 separately accepted, never passed or missing'
Check ($runResult.state -ceq 'profile-required-facts-collected-no-gate-release' -and $runResult.evidenceScope -ceq 'selected-profile-cases' -and $runResult.nextCaseIndex -eq 6 -and !$runResult.gatePassed) 'whole session loop completes facts without automatic gate release'
Check (($fx.simulatedCases -join ',') -ceq '3,4,5,6,11,12' -and $fx.ackWaits -eq 6) 'one ordered session pauses for Root review after every case'
$runResult=Invoke-G4Session -Run -Resume -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination
Check ($runResult.nextCaseIndex -eq 6 -and $fx.simulatedCases.Count -eq 6) 'completed Resume never republishes any case'
$statePath=Join-Path $fx.runtime 'g4-run.json';$saved=Read-G4Json $statePath;$saved.nextCaseIndex=5;Write-G4State $statePath $saved
$casePath=Join-Path $fx.runtime 'g4-cases\case-12\state.json';$savedCase=Read-G4Json $casePath;$savedCase.state='dispatching-once';Write-G4State $casePath $savedCase
$runResult=Invoke-G4Session -Run -Resume -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination
Check ($runResult.state -ceq 'interrupted-case-needs-root-review' -and $fx.simulatedCases.Count -eq 6) 'interrupted published case stops Resume rather than resending'

$fx=NewFixture;$prepared=Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime;$fx.simulatedCases=@()
$oldDecision=Read-G4Json (Join-Path $fx.runtime 'g4-session-decisions.json');$oldDecision.schema=1;WriteJson (Join-Path $fx.runtime 'g4-session-decisions.json') $oldDecision
Throws {Invoke-G4Session -Run -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination} 'Run rejects old unbound decision file'
Check (!$fx.simulatedCases.Count) 'old decisions never dispatch a case'

# A general case approval cannot release an unconfirmed network recovery.
$fx=NewFixture;$prepared=Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime;$fx.simulatedCases=@();$fx.ackWaits=0;$fx.caseStates=@{3='recovery-unconfirmed'}
$runResult=Invoke-G4Session -Run -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination
Check ($runResult.state -ceq 'waiting-for-recovery-confirmation' -and $fx.simulatedCases.Count -eq 1 -and $fx.ackWaits -eq 0) 'Run stops before generic case approval on unconfirmed recovery'
WriteJson (Join-Path $fx.runtime 'g4-cases\case-3\review-ack.json') @{approvedToContinue=$true}
$runResult=Invoke-G4Session -Run -Resume -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination
Check ($runResult.state -ceq 'waiting-for-recovery-confirmation' -and $fx.simulatedCases.Count -eq 1) 'generic review ack never bypasses required adapter recovery ack'

# Orphan case folders have an explicit resolution route without any re-publication.
$fx=NewFixture;$prepared=Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime;$fx.simulatedCases=@();$fx.ackWaits=0
$orphan=Join-Path $fx.runtime 'g4-cases\case-3';[void][IO.Directory]::CreateDirectory($orphan)
$runResult=Invoke-G4Session -Run -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination
Check ($runResult.state -ceq 'interrupted-case-needs-root-review' -and !$fx.simulatedCases.Count -and (Test-Path -LiteralPath (Join-Path $orphan 'state.json'))) 'orphan folder becomes resolvable unknown case without sending anything'
$fx.resolveUnknown=$true;WriteJson (Join-Path $orphan 'review-ack.json') @{resolved=$true}
$runResult=Invoke-G4Session -Run -Resume -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination
Check (($fx.simulatedCases -join ',') -ceq '4,5,6,11,12' -and $runResult.state -ceq 'incomplete-required-cases' -and (@($runResult.missingRequiredCases) -join ',') -ceq '3') 'resolved orphan is skipped without replay and remains a named missing required case'

$fx=NewFixture;$prepared=Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime;$fx.simulatedCases=@();$fx.ackWaits=0;$fx.caseStates=@{3='phase-missed'}
$runResult=Invoke-G4Session -Run -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination
Check ($runResult.state -ceq 'incomplete-required-cases' -and (@($runResult.missingRequiredCases) -join ',') -ceq '3') 'final state names missed mandatory cases despite all generic approvals'
$fx=NewFixture;$prepared=Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime;$fx.simulatedCases=@();$fx.ackWaits=0
$plan=Read-G4Json $prepared.plan;$plan.observerNonce='c'*32;WriteJson $prepared.plan $plan
Throws {Invoke-G4Session -Run -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination} 'initial plan nonce cannot silently follow a new observer'
Check (!$fx.simulatedCases.Count) 'session binding mismatch stops before any case is sent'

# Actual archive move + actual Prepare/Run/Resume with the explicitly pinned old proof.
. (Join-Path $PSScriptRoot '..\scripts\Archive-G4Session.ps1')
function Get-G4ArchiveJobs {return @()}
$fx=NewFixture;AddPriorCase1 $fx;$oldPlan='1'*32
WriteJson (Join-Path $fx.runtime 'g4-session-plan.json') @{schema=1;sessionPlanId=$oldPlan;projectName='CitaviBridgeTest-Matrix';projectPath=$fx.settings.projectPath}
WriteJson (Join-Path $fx.runtime 'g4-run.json') @{schema=2;sessionPlanId=$oldPlan;projectPath=$fx.settings.projectPath;state='waiting-for-recovery-confirmation'}
$oldState=Join-Path $fx.runtime 'g4-cases\case-1\state.json';$oldStateHash=Hash-G4File $oldState
$archived=Invoke-G4SessionArchive -RuntimeDirectory $fx.runtime -ConfirmStopped
Check (!(Test-Path -LiteralPath $oldState) -and $archived.case1Evidence.stateSha256 -ceq $oldStateHash -and (Hash-G4File $archived.case1Evidence.statePath) -ceq $oldStateHash) 'archive moves old case1 bytes and yields explicit path/hash'
$oldDecisions=Read-G4Json (Join-Path $archived.archive 'g4-session-decisions.json');$oldDecisions.sessionPlanId='e'*32;WriteJson (Join-Path $fx.runtime 'g4-session-decisions.json') $oldDecisions
[IO.File]::WriteAllText((Join-Path $fx.runtime 'G4-Start.ctv6archive'),'new synthetic archive after old baseline moved');$fx.checked.archiveSha256=Hash-G4File (Join-Path $fx.runtime 'G4-Start.ctv6archive')
$prepared=Invoke-G4Session -Prepare -StartCase 3 -RuntimeDirectory $fx.runtime -PriorCase1StatePath $archived.case1Evidence.statePath -PriorCase1StateSha256 $archived.case1Evidence.stateSha256
$plan=Read-G4Json $prepared.plan
Check ($plan.priorCase1Evidence.statePath -ceq $archived.case1Evidence.statePath -and $plan.priorCase1Evidence.stateSha256 -ceq $oldStateHash) 'start3 pins archived case1 by explicit path and hash'
[IO.File]::WriteAllText((Join-Path $fx.runtime 'G4FaultControl.psm1'),$stub)
$proof=Read-G4Json (Join-Path $fx.runtime 'G4-Diagnose-Provenienz.json');$proof.helperTextSha256.faultControl=G4-TextHash $stub;WriteJson (Join-Path $fx.runtime 'G4-Diagnose-Provenienz.json') $proof
$fx.simulatedCases=@();$fx.ackWaits=0
$runResult=Invoke-G4Session -Run -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination
Check (($fx.simulatedCases -join ',') -ceq '3,4,5,6,11,12' -and !$runResult.gatePassed) 'start3 Run uses archived proof without case1 replay'
$runResult=Invoke-G4Session -Run -Resume -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination
Check ($fx.simulatedCases.Count -eq 6 -and (Hash-G4File $archived.case1Evidence.statePath) -ceq $oldStateHash) 'Resume keeps archived case1 unchanged and sends nothing twice'
[IO.File]::AppendAllText($archived.case1Evidence.statePath,' ')
Throws {Invoke-G4Session -Run -Resume -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination} 'tampered explicit archived proof blocks Resume'

# A fresh start3 plan runs only remaining cases and never publishes the preserved case1 again.
$fx=NewFixture;AddPriorCase1 $fx;$prepared=Invoke-G4Session -Prepare -StartCase 3 -RuntimeDirectory $fx.runtime
[IO.File]::WriteAllText((Join-Path $fx.runtime 'G4FaultControl.psm1'),$stub)
$proof=Read-G4Json (Join-Path $fx.runtime 'G4-Diagnose-Provenienz.json');$proof.helperTextSha256.faultControl=G4-TextHash $stub;WriteJson (Join-Path $fx.runtime 'G4-Diagnose-Provenienz.json') $proof
$fx.simulatedCases=@();$fx.ackWaits=0;$case1StateHash=Hash-G4File (Join-Path $fx.runtime 'g4-cases\case-1\state.json')
$runResult=Invoke-G4Session -Run -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination
Check (($fx.simulatedCases -join ',') -ceq '3,4,5,6,11,12' -and $runResult.nextCaseIndex -eq 6 -and !$runResult.gatePassed) 'start3 Run honors stored six-case profile without case1 dispatch'
Check ((Hash-G4File (Join-Path $fx.runtime 'g4-cases\case-1\state.json')) -ceq $case1StateHash) 'start3 leaves prior case1 state bytes unchanged'
$runResult=Invoke-G4Session -Run -Resume -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination
Check ($fx.simulatedCases.Count -eq 6 -and $runResult.nextCaseIndex -eq 6) 'start3 Resume never republishes completed cases'
$priorAck=Join-Path $fx.runtime 'g4-cases\case-1\review-ack.json';[IO.File]::AppendAllText($priorAck,' ')
Throws {Invoke-G4Session -Run -Resume -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination} 'start3 Resume rejects changed prior case1 evidence even if valid JSON'
Check ($fx.simulatedCases.Count -eq 6) 'changed prior evidence never sends any new case'

$fx=NewFixture;AddPriorCase1 $fx;$prepared=Invoke-G4Session -Prepare -StartCase 3 -RuntimeDirectory $fx.runtime
$plan=Read-G4Json $prepared.plan;$plan.cases=@($plan.cases|Where-Object {$_.number -ne 3});WriteJson $prepared.plan $plan
Throws {Invoke-G4Session -Run -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination} 'start3 rejects missing or reordered required cases'

$fx=NewFixture;AddPriorCase1 $fx;$prepared=Invoke-G4Session -Prepare -StartCase 3 -RuntimeDirectory $fx.runtime
$plan=Read-G4Json $prepared.plan;$first=$plan.cases[0];$plan.cases[0]=$plan.cases[1];$plan.cases[1]=$first;WriteJson $prepared.plan $plan
Throws {Invoke-G4Session -Run -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination} 'start3 rejects reordered case profile'

$fx=NewFixture;AddPriorCase1 $fx;$prepared=Invoke-G4Session -Prepare -StartCase 3 -RuntimeDirectory $fx.runtime
[IO.File]::WriteAllText((Join-Path $fx.runtime 'G4FaultControl.psm1'),$stub)
$proof=Read-G4Json (Join-Path $fx.runtime 'G4-Diagnose-Provenienz.json');$proof.helperTextSha256.faultControl=G4-TextHash $stub;WriteJson (Join-Path $fx.runtime 'G4-Diagnose-Provenienz.json') $proof
$decisionsPath=Join-Path $fx.runtime 'g4-session-decisions.json';$decisions=Read-G4Json $decisionsPath;$decisions.phaseMissedPolicy='stop-no-retry';WriteJson $decisionsPath $decisions
$policyPlan=Read-G4Json $prepared.plan;$policyPlan.decisionsSha256=Hash-G4File $decisionsPath;WriteJson $prepared.plan $policyPlan
$fx.simulatedCases=@();$fx.ackWaits=0;$fx.caseStates=@{3='phase-missed'}
$runResult=Invoke-G4Session -Run -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination
Check ($runResult.state -ceq 'incomplete-required-cases' -and ($fx.simulatedCases -join ',') -ceq '3' -and (@($runResult.missingRequiredCases) -join ',') -ceq '3') 'start3 missed phase stops before case4 under stop-no-retry'
$runResult=Invoke-G4Session -Run -Resume -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination
Check (($fx.simulatedCases -join ',') -ceq '3' -and $runResult.state -ceq 'incomplete-required-cases') 'start3 missed phase Resume neither retries nor advances'

# Run/Resume use the real case11 finalizer; all process/network entrypoints stay inert.
foreach($ackMode in @('negative','positive')){
 $fx=NewFixture;$prepared=Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime
 [IO.File]::WriteAllText((Join-Path $fx.runtime 'G4FaultControl.psm1'),$stub)
 $proof=Read-G4Json (Join-Path $fx.runtime 'G4-Diagnose-Provenienz.json');$proof.helperTextSha256.faultControl=G4-TextHash $stub;WriteJson (Join-Path $fx.runtime 'G4-Diagnose-Provenienz.json') $proof
 $fx.simulatedCases=@();$fx.backendOperations=@();$fx.networks=0;$fx.kills=0;$fx.disabledAcks=0;$fx.ackWaits=0;$fx.endedSession=$true;$fx.endedPhase='ordered';$fx.endedAck='none'
 $runResult=Invoke-G4Session -Run -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination
 Check ($runResult.state -ceq 'waiting-for-root-review' -and $runResult.nextCaseIndex -eq 4 -and ($fx.simulatedCases -join ',') -ceq '3,4,5,6,11' -and !$runResult.gatePassed) ($ackMode+' ended-after waits at case11 without Root acknowledgement')
 $runResult=Invoke-G4Session -Run -Resume -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination
 Check ($runResult.state -ceq 'waiting-for-root-review' -and $fx.simulatedCases.Count -eq 5 -and $fx.backendOperations.Count -eq 1 -and $fx.networks -eq 1) ($ackMode+' no-ack Resume never replays ended case11 or advances')
 $fx.endedAck=$ackMode
 $runResult=Invoke-G4Session -Run -Resume -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination
 $review=Read-G4Json (Join-Path $fx.runtime 'g4-cases\case-11\review-ack.json');$case=Read-G4Json (Join-Path $fx.runtime 'g4-cases\case-11\state.json')
 Check ($review.sessionPlanId -ceq $case.sessionPlanId -and $review.caseRunId -ceq $case.caseRunId -and $review.caseNumber -eq 11 -and $review.projectPath -ceq $case.projectPath) ($ackMode+' acknowledgement is validated against exact ended case identity')
 $entry=@($runResult.results|Where-Object {$_.caseNumber -eq 11})
 if($ackMode -ceq 'negative'){
  Check ($runResult.state -ceq 'incomplete-required-cases' -and (@($runResult.missingRequiredCases)-join ',') -ceq '11' -and $entry.Count -eq 1 -and !$entry[0].evidenceComplete -and !$entry[0].passed) 'negative ended-after Root review keeps case11 missing and never passed'
 }else{
  Check ($runResult.state -ceq 'profile-required-facts-collected-no-gate-release' -and $runResult.evidenceScope -ceq 'selected-profile-cases' -and @($runResult.missingRequiredCases).Count -eq 0 -and $entry.Count -eq 1 -and $entry[0].evidenceComplete -and !$entry[0].passed) 'positive bound ended-after Root review permits facts completion without pass or gate release'
 }
 Check (($fx.simulatedCases -join ',') -ceq '3,4,5,6,11,12' -and !$runResult.gatePassed) ($ackMode+' review continues once to case12 with no gate release')
 $runResult=Invoke-G4Session -Run -Resume -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination
 Check ($fx.simulatedCases.Count -eq 6 -and $fx.backendOperations.Count -eq 1 -and $fx.networks -eq 1 -and $runResult.nextCaseIndex -eq 6 -and !$runResult.gatePassed) ($ackMode+' completed Resume never republishes any case or fault')
}
# Real pre-crash barrier, including durable Run/Resume state; no destructive call is real.
$fx=NewFixture;$prepared=Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime;$fx.simulatedCases=@();$fx.ackWaits=0;$fx.omitReadback=3
$runResult=Invoke-G4Session -Run -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination
Check ($runResult.state -ceq 'waiting-for-cloud-readback' -and $runResult.nextCaseIndex -eq 1 -and ($fx.simulatedCases -join ',') -ceq '3') 'missing independent readback stops before case4'
Check (!(Test-Path -LiteralPath (Join-Path $fx.runtime 'g4-cases\case-4'))) 'blocked crash creates no next case directory or publication'
$runResult=Invoke-G4Session -Run -Resume -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination
Check (($fx.simulatedCases -join ',') -ceq '3' -and $runResult.state -ceq 'waiting-for-cloud-readback') 'Resume cannot bypass missing independent readback'
$fx.omitReadback=0;$previousDir=Join-Path $fx.runtime 'g4-cases\case-3';$ackPath=Join-Path $previousDir 'review-ack.json';$ack=Read-G4Json $ackPath
New-FixtureReadback $ackPath @{caseNumber=3;caseRunId=$ack.caseRunId;sessionPlanId=$ack.sessionPlanId;projectPath=$ack.projectPath} $ack
$receiptPath=Join-Path $previousDir 'pre-crash-4-readback.json';$cleanReceipt=[IO.File]::ReadAllText($receiptPath);$plan=Read-G4Json (Join-Path $fx.runtime 'g4-session-plan.json')
Check ($null -ne (Read-G4PreCrashReadback $fx.runtime $plan $runResult 4)) 'fully bound user Web evidence accepted without remote-server guarantee'
foreach($bad in @('plan','project','case-run','next-case','ack-hash','snapshot-hash','journal-hash','input-hash','source','false-bool','string-bool','statement-null','statement-number','statement-array','statement-object','mismatch','missing-field','duplicate-field','before-cleanup','future','stale')){
 $receipt=ConvertFrom-Json $cleanReceipt
 switch($bad){
  'plan'{$receipt.sessionPlanId='0'*32}
  'project'{$receipt.projectPath='cloud:other'}
  'case-run'{$receipt.previousCaseRunId='0'*32}
  'next-case'{$receipt.nextCaseNumber=12}
  'ack-hash'{$receipt.reviewAckSha256='0'*64}
  'snapshot-hash'{$receipt.reviewedSnapshotSha256='0'*64}
  'journal-hash'{$receipt.journalSha256='0'*64}
  'input-hash'{$receipt.inputSha256='0'*64}
  'source'{$receipt.source='cloud-sdk-cache'}
  'false-bool'{$receipt.independentOfSdk=$false}
  'string-bool'{$receipt.userConfirmed='true'}
  'statement-null'{$receipt.userStatement=$null}
  'statement-number'{$receipt.userStatement=12}
  'statement-array'{$receipt.userStatement=@('yes','checked')}
  'statement-object'{$receipt.userStatement=@{checked=$true}}
  'mismatch'{$receipt.fields[0].observed='resurrected old marker'}
  'missing-field'{$receipt.fields=@()}
  'duplicate-field'{$receipt.fields=@($receipt.fields[0],$receipt.fields[0])}
  'before-cleanup'{$receipt.observedUtc='2020-01-01T00:00:00Z'}
  'future'{$receipt.observedUtc=([DateTimeOffset]::UtcNow.AddHours(1).ToString('o'))}
  'stale'{$receipt.observedUtc=([DateTimeOffset]::UtcNow.AddHours(-1).ToString('o'))}
 }
 WriteJson $receiptPath $receipt
 Throws {Read-G4PreCrashReadback $fx.runtime $plan $runResult 4} ('pre-crash rejects '+$bad)
}
[IO.File]::WriteAllText($receiptPath,$cleanReceipt)
$state=Read-G4Json (Join-Path $previousDir 'state.json');$originalInput=[IO.File]::ReadAllText($state.input)
$planned=@(Read-G4Json $state.input)+@(@{id=(ReferenceId 2);field='CustomField2';expected='';value=$state.marker});WriteJson $state.input $planned
$receipt=ConvertFrom-Json $cleanReceipt;$receipt.inputSha256=Hash-G4File $state.input;WriteJson $receiptPath $receipt
Throws {Read-G4PreCrashReadback $fx.runtime $plan $runResult 4} 'shortened journal cannot hide another originally planned field even with matching input hash'
[IO.File]::WriteAllText($state.input,$originalInput);[IO.File]::WriteAllText($receiptPath,$cleanReceipt)
$originalSnapshot=[IO.File]::ReadAllText($fx.snapshot);$originalAck=[IO.File]::ReadAllText($ackPath);$originalSnapshotHash=$runResult.approvedSnapshotSha256
$dirtySnapshot=Read-G4Xml $fx.snapshot;$first=$dirtySnapshot.SelectSingleNode('/CitaviExchangeData/References/Reference');$markerNode=$dirtySnapshot.CreateElement('CustomField2');$markerNode.InnerText=$state.marker;[void]$first.AppendChild($markerNode);[IO.File]::WriteAllText($fx.snapshot,$dirtySnapshot.OuterXml)
$dirtyAck=ConvertFrom-Json $originalAck;$dirtyAck.reviewedSnapshotSha256=Hash-G4File $fx.snapshot;WriteJson $ackPath $dirtyAck
$dirtyReceipt=ConvertFrom-Json $cleanReceipt;$dirtyReceipt.reviewedSnapshotSha256=$dirtyAck.reviewedSnapshotSha256;$dirtyReceipt.reviewAckSha256=Hash-G4File $ackPath;$dirtyReceipt.fields[0].expected=$state.marker;$dirtyReceipt.fields[0].observed=$state.marker;$dirtyReceipt.observedUtc=[DateTimeOffset]::UtcNow.ToString('o');WriteJson $receiptPath $dirtyReceipt
$runResult.approvedSnapshotSha256=$dirtyAck.reviewedSnapshotSha256
Throws {Read-G4PreCrashReadback $fx.runtime $plan $runResult 4} 'matching Web and SDK marker cannot be called cleaned baseline against journal before'
[IO.File]::WriteAllText($fx.snapshot,$originalSnapshot);[IO.File]::WriteAllText($ackPath,$originalAck);$runResult.approvedSnapshotSha256=$originalSnapshotHash
$receipt=ConvertFrom-Json $cleanReceipt;$receipt.observedUtc=[DateTimeOffset]::UtcNow.ToString('o');WriteJson $receiptPath $receipt
$fx.omitReadback=11
Publish-FixtureHeartbeat $fx
$runResult=Invoke-G4Session -Run -Resume -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination
Check ($runResult.state -ceq 'waiting-for-cloud-readback' -and ($fx.simulatedCases -join ',') -ceq '3,4,5,6,11' -and !(Test-Path -LiteralPath (Join-Path $fx.runtime 'g4-cases\case-12'))) 'valid case3 readback releases once and case12 has its own barrier'
$tracePath=Join-Path $previousDir 'pre-crash-4-sdk-trace.json';$traceHash=Hash-G4File $tracePath;$traceProof=Read-G4Json $tracePath
Check ($traceProof.control.nextCaseNumber -eq 4 -and $traceProof.control.previousCaseRunId -ceq $ack.caseRunId -and !$traceProof.control.remoteVerified -and $traceProof.data.missingEventsDoNotProveNoChanges) 'before crash4 immutable trace is bound to prior cleanup and never claims persistence'
Check ((G4-TextHash $traceProof.data.sourceObserverText) -ceq $traceProof.data.sourceObserverTextSha256 -and (ConvertFrom-Json $traceProof.data.sourceObserverText).session -ceq $traceProof.control.session) 'checkpoint retains exact observer text for independent hash recomputation'
$fx.omitReadback=0;$ackPath=Join-Path $fx.runtime 'g4-cases\case-11\review-ack.json';$ack=Read-G4Json $ackPath
New-FixtureReadback $ackPath @{caseNumber=11;caseRunId=$ack.caseRunId;sessionPlanId=$ack.sessionPlanId;projectPath=$ack.projectPath} $ack
$pdfReceiptPath=Join-Path $fx.runtime 'g4-cases\case-11\pre-crash-12-readback.json';$pdfReceipt=Read-G4Json $pdfReceiptPath;$pdfReceipt.pdfAssociationsMatch='true';WriteJson $pdfReceiptPath $pdfReceipt
Throws {Invoke-G4Session -Run -Resume -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination} 'PDF associations require strict Boolean confirmation before crash12'
Check (($fx.simulatedCases -join ',') -ceq '3,4,5,6,11') 'invalid PDF evidence dispatches no crash12'
$pdfReceipt.pdfAssociationsMatch=$true;WriteJson $pdfReceiptPath $pdfReceipt
Publish-FixtureHeartbeat $fx
$runResult=Invoke-G4Session -Run -Resume -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination
Check (($fx.simulatedCases -join ',') -ceq '3,4,5,6,11,12' -and $runResult.nextCaseIndex -eq 6 -and !$runResult.gatePassed) 'valid PDF inventory evidence releases crash12 once without gate release'
$runResult=Invoke-G4Session -Run -Resume -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination
Check ($fx.simulatedCases.Count -eq 6) 'completed guarded Resume never republishes cases'
Check ((Hash-G4File $tracePath) -ceq $traceHash -and (Test-Path -LiteralPath (Join-Path $fx.runtime 'g4-cases\case-11\pre-crash-12-sdk-trace.json'))) 'completed Resume retains precrash4 trace and independently checkpoints crash12'
$frame=FixtureFrame;$checkpointRun=[pscustomobject]@{approvedSnapshotSha256=$traceProof.data.approvedSnapshotSha256}
$again=Save-G4PersistenceCheckpoint $frame $plan $checkpointRun 4
Check ($again.sha256 -ceq $traceHash) 'existing matching checkpoint is reused byte-for-byte'
$originalCheckpoint=[IO.File]::ReadAllText($tracePath);$changed=Read-G4Json $tracePath;$changed.data.sourceObserverText+=' ';WriteJson $tracePath $changed
Throws {Save-G4PersistenceCheckpoint $frame $plan $checkpointRun 4} 'altered exact observer source is rejected rather than silently rehashed'
[IO.File]::WriteAllText($tracePath,$originalCheckpoint)
$changed=Read-G4Json $tracePath;$changed.data.trace.captureFailures=1;WriteJson $tracePath $changed
Throws {Save-G4PersistenceCheckpoint $frame $plan $checkpointRun 4} 'changed duplicate trace cannot disagree with unchanged exact source text'
[IO.File]::WriteAllText($tracePath,$originalCheckpoint)
$changed=Read-G4Json $tracePath;$source=ConvertFrom-Json $changed.data.sourceObserverText;$source.processId=1235;$changed.data.sourceObserverText=ConvertTo-Json $source -Depth 16;$changed.data.sourceObserverTextSha256=G4-TextHash $changed.data.sourceObserverText;WriteJson $tracePath $changed
Throws {Save-G4PersistenceCheckpoint $frame $plan $checkpointRun 4} 'internally hashed source for foreign process cannot match checkpoint binding'
[IO.File]::WriteAllText($tracePath,$originalCheckpoint)
$changed=Read-G4Json $tracePath;$changed.control.session='0'*32;WriteJson $tracePath $changed
Throws {Save-G4PersistenceCheckpoint $frame $plan $checkpointRun 4} 'foreign existing checkpoint is rejected rather than overwritten'
# New fixture for failed checkpoint preparation: malformed buffers never publish a crash case.
$fx=NewFixture;$prepared=Invoke-G4Session -Prepare -RuntimeDirectory $fx.runtime;$fx.simulatedCases=@();$fx.ackWaits=0;$fx.omitReadback=3
$runResult=Invoke-G4Session -Run -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination
$fx.omitReadback=0;$ackPath=Join-Path $fx.runtime 'g4-cases\case-3\review-ack.json';$ack=Read-G4Json $ackPath
New-FixtureReadback $ackPath @{caseNumber=3;caseRunId=$ack.caseRunId;sessionPlanId=$ack.sessionPlanId;projectPath=$ack.projectPath} $ack
$plan=Read-G4Json (Join-Path $fx.runtime 'g4-session-plan.json');$frame=FixtureFrame;$observerPath=Join-Path $fx.settings.bridgeRoot 'g4-observer.json';$cleanObserver=[IO.File]::ReadAllText($observerPath)
foreach($bad in @('missing-trace','string-active','string-capacity','wrong-session','wrong-nonce','wrong-process','wrong-process-start','stale','foreign-event','request-attribution','boolean-sequence','fractional-sequence','unordered-events','oversize-events','bad-dirty','bad-unsaved','bad-value-kind','bad-map-status','bad-reference','bad-event-time','future-event-time','bad-attached-time','negative-dropped','false-failure-count','zero-targets','inconsistent-dropped','off-ui-values','contradictory-map')){
 $observer=ConvertFrom-Json $cleanObserver;$event=@{session=$frame.session;observerNonce=$frame.nonce;requestId=$null;phase='saving';sequence=1;uiThread=$false;utc=[DateTimeOffset]::UtcNow.ToString('o');referenceId=(ReferenceId 1);valueKind='unavailable';originalValueKind='unavailable';mapStatus='off-ui-thread-sdk-not-read';dirty=$null;entityMatched=$null;originalFieldObserved=$null;unsavedChanges=$null}
 $observer.observedUtc=[DateTimeOffset]::UtcNow.ToString('o')
 switch($bad){
  'missing-trace'{$observer.PSObject.Properties.Remove('persistenceTrace')}
  'string-active'{$observer.persistenceTrace.active='true'}
  'string-capacity'{$observer.persistenceTrace.capacity='32'}
  'wrong-session'{$observer.session='0'*32}
  'wrong-nonce'{$observer.observerNonce='0'*32}
  'wrong-process'{$observer.processId=1235}
  'wrong-process-start'{$observer.processStartedUtc='2026-01-01T10:01:00Z'}
  'stale'{$observer.observedUtc=[DateTimeOffset]::UtcNow.AddSeconds(-4).ToString('o')}
  'foreign-event'{$event.session='0'*32;$observer.persistenceTrace.events=@($event)}
  'request-attribution'{$event.requestId='1'*32;$observer.persistenceTrace.events=@($event)}
  'boolean-sequence'{$event.sequence=$true;$observer.persistenceTrace.events=@($event)}
  'fractional-sequence'{$event.sequence=1.5;$observer.persistenceTrace.events=@($event)}
  'unordered-events'{$observer.persistenceTrace.events=@($event,$event)}
  'oversize-events'{$observer.persistenceTrace.events=@(1..33|ForEach-Object {$event})}
  'bad-dirty'{$event.dirty='false';$observer.persistenceTrace.events=@($event)}
  'bad-unsaved'{$event.unsavedChanges='0';$observer.persistenceTrace.events=@($event)}
  'bad-value-kind'{$event.valueKind='arbitrary';$observer.persistenceTrace.events=@($event)}
  'bad-map-status'{$event.mapStatus='arbitrary';$observer.persistenceTrace.events=@($event)}
  'bad-reference'{$event.referenceId='not-a-guid';$observer.persistenceTrace.events=@($event)}
  'bad-event-time'{$event.utc='not-a-time';$observer.persistenceTrace.events=@($event)}
  'future-event-time'{$event.utc=[DateTimeOffset]::UtcNow.AddMinutes(1).ToString('o');$observer.persistenceTrace.events=@($event)}
  'bad-attached-time'{$observer.persistenceTrace.attachedUtc='not-a-time'}
  'negative-dropped'{$observer.persistenceTrace.dropped=-1}
  'false-failure-count'{$observer.persistenceTrace.captureFailures=$false}
  'zero-targets'{$observer.persistenceTrace.trackedReferences=0}
  'inconsistent-dropped'{$observer.persistenceTrace.dropped=1}
  'off-ui-values'{$event.dirty=$false;$observer.persistenceTrace.events=@($event)}
  'contradictory-map'{$event.uiThread=$true;$event.mapStatus='exact-field-key-observed';$event.originalFieldObserved=$true;$event.entityMatched=$false;$observer.persistenceTrace.events=@($event)}
 }
 WriteJson $observerPath $observer
 Throws {Invoke-G4Session -Run -Resume -RuntimeDirectory $fx.runtime -ConfirmSyntheticSession -ConfirmNetworkInterruptions -ConfirmProcessTermination} ('trace checkpoint rejects '+$bad)
 Check (($fx.simulatedCases -join ',') -ceq '3' -and !(Test-Path -LiteralPath (Join-Path $fx.runtime 'g4-cases\case-4'))) ('invalid trace '+$bad+' never dispatches crash4')
}
[IO.File]::WriteAllText($observerPath,$cleanObserver)
'RESULT '+$script:checks+' G4 session checks passed; all backend process and adapter calls mocked; no fault test executed'
