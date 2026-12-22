[CmdletBinding()]
param(
 [Parameter(Mandatory)][string]$RuntimeDirectory,
 [ValidateSet('Inspect','Plan','Apply','Save','Observe','RestartCompare','ResumeSession')][string]$Action='Inspect',
 [string]$ManifestSha256,[string]$ApprovedPlanSha256,[string]$ArchivePath,[string]$ArchiveEvidenceFile,
 [ValidateSet("matched","missing","different","not-checked")][string]$ObservationOutcome,[string]$ObservedPlanSha256,[string]$Observation,[string]$ObservedAtUtc,[string]$NewSessionToken,
 [switch]$ConfirmSyntheticC5Run
)
$ErrorActionPreference='Stop'
$Action=@{Inspect='Inspect';Plan='Plan';Apply='Apply';Save='Save';Observe='Observe';RestartCompare='RestartCompare';ResumeSession='ResumeSession'}[$Action]
function Full([string]$p){
 if([string]::IsNullOrWhiteSpace($p) -or $p.StartsWith('\\') -or $p.StartsWith('//')){throw 'Lokaler Pfad ohne UNC oder Datenstrom erforderlich.'}
 $f=[IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($p))
 if($f.Length -lt 3 -or $f.StartsWith('\\') -or $f.Substring(2).Contains(':')){throw 'Lokaler Pfad ohne UNC oder Datenstrom erforderlich.'}
 return $f
}
function Bytes([string]$p,[long]$max=8388608){$s=[IO.File]::Open($p,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read);try{if($s.Length -gt $max){throw 'Dateigrenze ueberschritten.'};$m=New-Object IO.MemoryStream;$s.CopyTo($m);return ,$m.ToArray()}finally{if($m){$m.Dispose()};$s.Dispose()}}
function Hash([byte[]]$b){$h=[Security.Cryptography.SHA256]::Create();try{return [BitConverter]::ToString($h.ComputeHash($b)).Replace('-','').ToLowerInvariant()}finally{$h.Dispose()}}
function Json([byte[]]$b){return ConvertFrom-Json ([Text.UTF8Encoding]::new($false,$true).GetString($b).TrimStart([char]0xFEFF))}
function Xml([byte[]]$b){$o=New-Object Xml.XmlReaderSettings;$o.DtdProcessing=[Xml.DtdProcessing]::Prohibit;$o.XmlResolver=$null;$o.MaxCharactersInDocument=67108864;$s=New-Object IO.MemoryStream(,$b);$r=[Xml.XmlReader]::Create($s,$o);try{$d=New-Object Xml.XmlDocument;$d.PreserveWhitespace=$true;$d.XmlResolver=$null;$d.Load($r);return ,$d}finally{$r.Dispose();$s.Dispose()}}
function GuidId([string]$id){$g=[guid]::Empty;if(![guid]::TryParseExact($id,'D',[ref]$g) -or $g -eq [guid]::Empty -or $g.ToString('D') -cne $id){throw 'Ungueltige Objekt-ID.'};return $id}
function Text($node,[string]$tag){$n=@($node.SelectNodes($tag));if($n.Count -gt 1){throw 'Mehrdeutiger Snapshotwert.'};if($n.Count){return $n[0].InnerText};return ''}
function NewFile([string]$p,[byte[]]$b){$s=[IO.File]::Open($p,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None);try{$s.Write($b,0,$b.Length);$s.Flush($true)}finally{$s.Dispose()}}
function ReplaceFile([string]$source,[string]$destination){
 $replaced=$false
 try{
  for($attempt=0;$attempt -lt 5;$attempt++){
   try{
    if(Test-Path -LiteralPath $destination){[IO.File]::Replace($source,$destination,[NullString]::Value)}else{[IO.File]::Move($source,$destination)}
    $replaced=$true;break
   }catch [IO.IOException],[UnauthorizedAccessException]{
    if($attempt -eq 4){throw}
    Start-Sleep -Milliseconds (50*($attempt+1))
   }
  }
 }finally{
  if(!$replaced -and (Test-Path -LiteralPath $source)){Remove-Item -LiteralPath $source -Force -ErrorAction SilentlyContinue}
 }
}
$utf8=[Text.UTF8Encoding]::new($false,$true);$runtime=Full $RuntimeDirectory;$inputs=Join-Path $runtime 'C5-Eingaben';$work=Join-Path $inputs 'C5-Lauf'
$configPath=Join-Path $runtime 'local-settings.json';$configBytes=Bytes $configPath 65536;$config=Json $configBytes
if($config.mode -cne 'CloudTestWrites' -or $config.projectType -cne 'DesktopCloud' -or $config.cloudWritesEnabled -isnot [bool] -or !$config.cloudWritesEnabled -or ($null -ne $config.cloudOriginalWritesEnabled -and ($config.cloudOriginalWritesEnabled -isnot [bool] -or $config.cloudOriginalWritesEnabled)) -or $config.cloudTestProjectConfirmed -isnot [bool] -or !$config.cloudTestProjectConfirmed -or $config.projectName -isnot [string] -or !$config.projectName.StartsWith('CitaviBridgeTest-C5-',[StringComparison]::Ordinal) -or $config.cloudProjectId -cnotmatch '\A[a-z][a-z0-9]{30,60}\z' -or $config.projectPath -cne ('cloud:'+$config.cloudProjectId) -or $config.runtimeDirectory -ine $runtime -or $config.bridgeRoot -ine (Join-Path $runtime 'bridge-data')){throw 'Ausschliesslich fest gebundener bestaetigter C5-Testmodus; kein Original.'}
$manifestBytes=Bytes (Join-Path $inputs 'Matrix.json');$manifestHash=Hash $manifestBytes;$package=Json $manifestBytes;$data=$package.data
if($ManifestSha256 -and $ManifestSha256 -cne $manifestHash){throw 'Eingabemanifest-Hash abweichend; nichts versandt.'}
if($package.control.schema -ne 1 -or $package.control.state -cne 'offline-inputs-prepared-not-sdk-plan' -or $package.control.liveStarted -isnot [bool] -or $package.control.liveStarted -or $package.control.projectMutationAttempted -isnot [bool] -or $package.control.projectMutationAttempted -or $data.packageId -cnotmatch '\A[a-f0-9]{32}\z' -or $data.session -cnotmatch '\A[a-f0-9]{32}\z' -or !$data.projectKey -or $data.projectName -cne $config.projectName -or $data.projectPath -cne $config.projectPath -or $data.referenceCount -lt 2 -or $data.referenceCount -gt 2000){throw 'Unveraendertes gebundenes Offline-Eingabepaket erforderlich.'}
$definitions=@(@('fields','apply-batch','ChangesFile','Felder.json','undo'),@('citation-key','apply-batch','ChangesFile','Schluessel.json','undo'),@('rename-person','rename-person','PersonCommandFile','Person-Name.xml','undo-persons'),@('replace-persons','replace-reference-persons','PersonCommandFile','Person-Rolle.xml','undo-persons'),@('merge-persons','merge-persons','PersonCommandFile','Person-Merge.xml','undo-persons'),@('category-path','create-category-paths','CategoryCommandFile','Kategorien.xml',''),@('pdf-import','import-record','RecordFile','Import.xml',''))
if(@($data.cases).Count -ne $definitions.Count){throw 'Feste sieben Eingabefaelle erforderlich.'}
for($i=0;$i -lt $definitions.Count;$i++){$c=$data.cases[$i];$def=$definitions[$i];if($c.id -cne $def[0] -or $c.operation -cne $def[1] -or $c.parameter -cne $def[2] -or $c.inputFile -cne $def[3] -or $c.undoOperation -cne $def[4] -or $c.state -cne 'not-started' -or $c.sdkPlanFile -or $c.sdkPlanSha256 -or $c.inputSha256 -cnotmatch '\A[a-f0-9]{64}\z' -or (Hash (Bytes (Join-Path $inputs $def[3]))) -cne $c.inputSha256){throw 'Faelle oder Eingabebytes veraendert; nichts versandt.'}}
$configEvidence=@($data.sourceEvidence|Where-Object {$_.file -ieq $configPath});if($configEvidence.Count -ne 1 -or $configEvidence[0].sha256 -cne (Hash $configBytes)){throw 'Laufzeitkonfiguration weicht vom vorbereiteten Paket ab.'}
if(@($data.sourceEvidence).Count -ne 4){throw 'Genau vier gebundene Ursprungsbelege erforderlich.'}
$sourceSession=(Join-Path $config.bridgeRoot $data.session).TrimEnd('\')+'\'
for($i=0;$i -lt 4;$i++){$source=$data.sourceEvidence[$i];$path=Full $source.file
 $name=[IO.Path]::GetFileName($path);$suffix=if($i -eq 3){'snapshot'}else{'response'}
 if(($i -eq 0 -and $path -ine $configPath) -or ($i -gt 0 -and ($path -ine (Join-Path $sourceSession $name) -or $name -cnotmatch ('\A[a-f0-9]{32}\.'+$suffix+'\.xml\z')))){throw 'Ursprungsbeleg ausserhalb der festen Paketbindung.'}
 if((Hash (Bytes $path 67108864)) -cne $source.sha256){throw 'Ursprungsbeleg veraendert; nichts versandt.'}
}
$sequence=@('fields','citation-key','rename-person','replace-persons','merge-persons','category-path','category-assign','category-rename','pdf-import')
$state=[pscustomobject]@{index=0;phase='awaiting-plan';kind='forward';session=$data.session;activePlan=$null;forwardNativeId=$null;forwardSession=$null;savedUtc=$null;observations=@();completed=@();dynamicInputs=@();pending=$false;mutationAttempted=$false;writePermission=$false;lastOperation=$null;lastResponseId=$null;lastResponse=$null;error=$null}
$script:sequenceNumber=-1;$script:previousHash='';$script:requests=New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
$script:lastActivePhase='awaiting-plan';$script:stoppedCleanStatusOnly=$false;$script:stoppedCleanReadOnlyPlan=$false;$script:lastStatusResponse=$null
function ReadState {
 if(!(Test-Path -LiteralPath $work)){return}
 $files=@(Get-ChildItem -LiteralPath $work -File -Filter 'event-*.json'|Sort-Object Name)
 if($files.Count -gt 512){throw 'Ereignisgrenze ueberschritten.'}
 if(!$files.Count){throw 'Unvollstaendige Ablaufanlage; nur auswerten, nicht wiederholen.'}
 $previous='';$number=0;$prevState=$null;$lastNonPendingMutation=$false
 foreach($f in $files){if($f.Name -cne ('event-{0:D4}.json' -f $number)){throw 'Luecke im Ablaufbeleg.'};$b=Bytes $f.FullName;$e=Json $b
  if($e.schema -ne 1 -or $e.sequence -ne $number -or $e.previousSha256 -cne $previous -or $e.manifestSha256 -cne $manifestHash -or $e.packageId -cne $data.packageId -or $e.projectKey -cne $data.projectKey -or $e.projectPath -cne $data.projectPath){throw 'Ablaufbelegkette oder Projektbindung abweichend.'}
  if($e.completedResponseId){if($e.completedResponseId -cnotmatch '\A[a-f0-9]{32}\z' -or !$script:requests.Add($e.completedResponseId)){throw 'Antwort-ID wiederverwendet.'};$proof=$e.state.lastResponse
   if(!$proof -or $proof.requestId -cne $e.completedResponseId -or $proof.session -cnotmatch '\A[a-f0-9]{32}\z' -or (Full $proof.file) -ine (Join-Path (Join-Path $config.bridgeRoot $proof.session) ($proof.requestId+'.response.xml')) -or (Hash (Bytes $proof.file)) -cne $proof.sha256){throw 'Urspruengliche Antwort fehlt oder wurde veraendert.'}
  }
  if($e.state.phase -cne 'stopped-failed-or-unknown'){
   $script:lastActivePhase=$e.state.phase;$script:stoppedCleanStatusOnly=$false;$script:stoppedCleanReadOnlyPlan=$false
   if(!$e.state.pending){$lastNonPendingMutation=[bool]$e.state.mutationAttempted}
  }else{
   $script:stoppedCleanStatusOnly=($e.state.lastOperation -ceq 'status' -and $prevState -and $prevState.lastOperation -ceq 'status' -and ([bool]$e.state.mutationAttempted -eq $lastNonPendingMutation) -and $script:lastActivePhase -cin @('awaiting-plan','planned','awaiting-save','awaiting-observation'))
   $script:stoppedCleanReadOnlyPlan=($e.state.lastOperation -ceq 'plan' -and $prevState -and $prevState.lastOperation -ceq 'plan' -and ([bool]$e.state.mutationAttempted -eq $lastNonPendingMutation) -and $script:lastActivePhase -ceq 'awaiting-plan')
  }
  $prevState=$e.state;$previous=Hash $b;$script:state=$e.state;$number++
 }
 $pointer=$utf8.GetString((Bytes (Join-Path $work 'latest.txt') 256));if($pointer -cne (($number-1).ToString()+'|'+$previous)){throw 'Unvollstaendiger oder veraenderter letzter Ablaufbeleg.'}
 $script:sequenceNumber=$number-1;$script:previousHash=$previous
 if($state.index -lt 0 -or $state.index -gt 9 -or $state.kind -cnotin @('forward','undo') -or $state.phase -cnotin @('awaiting-plan','planned','awaiting-save','awaiting-observation','awaiting-restart-comparison','workflow-recorded-unreviewed','stopped-failed-or-unknown') -or $state.session -cnotmatch '\A[a-f0-9]{32}\z' -or $state.pending -isnot [bool]){throw 'Ablaufzustand ungueltig.'}
}
function IsCleanReadOnlyPlanRefusal([string]$token,[string]$errorMessage){
 if([string]::IsNullOrWhiteSpace($errorMessage)){return $false}
 $m=[regex]::Match($errorMessage,'Auftrag=([a-f0-9]{32});')
 if(!$m.Success){return $false}
 $reqId=$m.Groups[1].Value
 $dir=Join-Path $config.bridgeRoot $token
 $respPath=Join-Path $dir ($reqId+'.response.xml')
 $claimedPath=Join-Path $dir ($reqId+'.claimed.xml')
 if(!(Test-Path -LiteralPath $respPath -PathType Leaf) -or !(Test-Path -LiteralPath $claimedPath -PathType Leaf)){return $false}
 if((Test-Path -LiteralPath (Join-Path $dir ($reqId+'.write-plan.xml'))) -or (Test-Path -LiteralPath (Join-Path $dir ($reqId+'.journal.xml')))){return $false}
 try{
  $c=(Xml (Bytes $claimedPath 65536)).DocumentElement
  $r=(Xml (Bytes $respPath 65536)).DocumentElement
  return ($c.get_Name() -ceq 'command' -and $c.GetAttribute('operation') -ceq 'prepare-write-plan' -and $c.GetAttribute('session') -ceq $token -and $r.get_Name() -ceq 'result' -and $r.GetAttribute('ok') -ceq 'false' -and $r.GetAttribute('session') -ceq $token -and $r.GetAttribute('projectKey') -ceq $data.projectKey -and $r.GetAttribute('projectPath') -ceq $data.projectPath -and $r.GetAttribute('permanentSaveBlocked') -ceq 'false')
 }catch{return $false}
}
function Persist([string]$completedId='') {
 $number=$script:sequenceNumber+1;if($number -gt 511){throw 'Ereignisgrenze ueberschritten.'}
 $event=[ordered]@{schema=1;sequence=$number;previousSha256=$script:previousHash;manifestSha256=$manifestHash;packageId=$data.packageId;projectKey=$data.projectKey;projectPath=$data.projectPath;recordedUtc=[DateTime]::UtcNow.ToString('o');completedResponseId=$completedId;state=$state}
 $b=$utf8.GetBytes((ConvertTo-Json -InputObject $event -Depth 16));NewFile (Join-Path $work ('event-{0:D4}.json' -f $number)) $b;$digest=Hash $b
 $pointer=Join-Path $work 'latest.txt';$temp=Join-Path $work ([guid]::NewGuid().ToString('N')+'.tmp');NewFile $temp ($utf8.GetBytes($number.ToString()+'|'+$digest));ReplaceFile $temp $pointer
 $script:sequenceNumber=$number;$script:previousHash=$digest
}
function IsSessionManifestClosed([string]$token){
 $manifestPath=Join-Path (Join-Path $config.bridgeRoot $token) 'manifest.xml'
 if(!(Test-Path -LiteralPath $manifestPath -PathType Leaf)){return $false}
 try{
  $m=(Xml (Bytes $manifestPath 65536)).DocumentElement
  return ($m.get_Name() -ceq 'bridge' -and $m.GetAttribute('session') -ceq $token -and $m.GetAttribute('state') -ceq 'closed')
 }catch{return $false}
}
function AssertSessionReady([string]$token){
 $sessionDir=Join-Path $config.bridgeRoot $token
 $manifestPath=Join-Path $sessionDir 'manifest.xml'
 if(!(Test-Path -LiteralPath $manifestPath -PathType Leaf)){
  $clientScript=Join-Path $runtime 'Invoke-CitaviBridge.ps1'
  $isRealClient=(Test-Path -LiteralPath $clientScript -PathType Leaf) -and ([IO.File]::ReadAllText($clientScript).Contains('manifest.xml'))
  if($isRealClient){throw 'Die gebundene Brueckensitzung (manifest.xml) fehlt. Starte das Makro neu und wechsle explizit mit -Action ResumeSession -NewSessionToken <neue-Sitzung>; nichts versandt.'}
  return
 }
 $m=(Xml (Bytes $manifestPath 65536)).DocumentElement
 if($m.get_Name() -cne 'bridge' -or $m.GetAttribute('session') -cne $token -or $m.GetAttribute('projectKey') -cne $data.projectKey -or $m.GetAttribute('projectName') -cne $config.projectName -or $m.GetAttribute('projectPath') -cne $config.projectPath){
  throw 'Die lokale Sitzungsdatei (manifest.xml) passt nicht zum gebundenen C5-Projekt; nichts versandt.'
 }
 if($m.GetAttribute('state') -cne 'open'){
  throw ('Die gebundene Brueckensitzung ist geschlossen (state='+$m.GetAttribute('state')+'). Starte das Makro neu und wechsle explizit mit -Action ResumeSession -NewSessionToken <neue-Sitzung>; nichts versandt.')
 }
 $pidText=$m.GetAttribute('processId')
 if($pidText){
  $procId=0;$stamp=[DateTimeOffset]::MinValue
  if(![int]::TryParse($pidText,[ref]$procId) -or $procId -le 0 -or ![DateTimeOffset]::TryParse($m.GetAttribute('startedUtc'),[Globalization.CultureInfo]::InvariantCulture,[Globalization.DateTimeStyles]::RoundtripKind,[ref]$stamp) -or $stamp.Offset -ne [TimeSpan]::Zero){
   throw 'Die Prozessbindung in manifest.xml ist ungueltig. Starte das Makro neu und wechsle mit -Action ResumeSession -NewSessionToken <neue-Sitzung>; nichts versandt.'
  }
  $proc=$null
  try{
   try{$proc=[Diagnostics.Process]::GetProcessById($procId)}
   catch [ArgumentException]{throw 'Citavi laeuft fuer die gebundene Sitzung nicht mehr. Starte das Makro neu und wechsle mit -Action ResumeSession -NewSessionToken <neue-Sitzung>; nichts versandt.'}
   if($proc.HasExited){throw 'Der Citavi-Prozess der gebundenen Sitzung wurde beendet. Starte das Makro neu und wechsle mit -Action ResumeSession -NewSessionToken <neue-Sitzung>; nichts versandt.'}
   try{$birth=$proc.StartTime.ToUniversalTime()}catch{throw 'Der Citavi-Prozess der gebundenen Sitzung laesst sich nicht pruefen. Starte das Makro neu und wechsle mit -Action ResumeSession -NewSessionToken <neue-Sitzung>; nichts versandt.'}
   if($birth -gt $stamp.UtcDateTime){throw 'Die gebundene Sitzung ist veraltet (Prozessnummer neu vergeben). Starte das Makro neu und wechsle mit -Action ResumeSession -NewSessionToken <neue-Sitzung>; nichts versandt.'}
  }finally{if($null -ne $proc){$proc.Dispose()}}
 }
}
function DetectOpenSession {
 $pointerPath=Join-Path $config.bridgeRoot 'testproject-session.xml'
 if(!(Test-Path -LiteralPath $pointerPath -PathType Leaf)){return $null}
 try{
  $p=(Xml (Bytes $pointerPath 65536)).DocumentElement
  if($p.get_Name() -cne 'bridge' -or $p.GetAttribute('state') -cne 'open' -or $p.GetAttribute('projectName') -cne $config.projectName -or $p.GetAttribute('projectPath') -cne $config.projectPath -or $p.GetAttribute('projectKey') -cne $data.projectKey){return $null}
  $tok=$p.GetAttribute('session')
  if($tok -cnotmatch '\A[a-f0-9]{32}\z' -or $tok -ceq $state.session){return $null}
  return $tok
 }catch{return $null}
}
function View {
 $case=if($state.index -lt 9){$sequence[$state.index]}else{'restart-comparison'}
 $hints=@{'awaiting-plan'='Plan erstellen und vollstaendige Aenderungen pruefen.';'planned'='Schreibfreigabe manuell einschalten; Apply mit geprueftem Planhash und Archiv.';'awaiting-save'='Schreibfreigabe manuell einschalten; separat Save ausfuehren.';'awaiting-observation'='In Citavi Web pruefen; Beobachtung und tatsaechlichen UTC-Zeitpunkt erfassen.';'awaiting-restart-comparison'='Nur nach ausdruecklichem Start Makro neu starten; neue Sitzung explizit vergleichen.';'workflow-recorded-unreviewed'='Belege auswerten; kein Tor oder Original freigegeben.';'stopped-failed-or-unknown'='Stopp. Belege auswerten; nicht wiederholen.'}
 if($state.phase -ceq 'planned' -and $state.activePlan.sdkSaveDuringApply){$hints['planned']='Apply umfasst einen internen SDK-Save fuer den PDF-Upload. Danach separater Abschluss-Save.'}
 $resumableStatusStop=($state.phase -ceq 'stopped-failed-or-unknown' -and $script:stoppedCleanStatusOnly -and (IsSessionManifestClosed $state.session))
 $resumablePlanStop=($state.phase -ceq 'stopped-failed-or-unknown' -and $script:stoppedCleanReadOnlyPlan -and (IsCleanReadOnlyPlanRefusal $state.session $(if($state.error){$state.error.message}else{''})))
 $resumableStop=($resumableStatusStop -or $resumablePlanStop)
 $detectedOpenSession=DetectOpenSession
 $nextAction=if($resumableStop){'ResumeSession'}elseif($state.pending){'inspect-only'}else{switch($state.phase){'awaiting-plan'{'Plan'}'planned'{'Apply'}'awaiting-save'{'Save'}'awaiting-observation'{'Observe'}'awaiting-restart-comparison'{'RestartCompare'}'workflow-recorded-unreviewed'{'review-evidence'}default{'inspect-only'}}}
 $hint=if($resumablePlanStop){'Rein lesende Planvorbereitung sauber abgewiesen (keine Projektmutation). Nach Behebung und Makro-Neustart mit -Action ResumeSession -NewSessionToken <neue-Sitzung> fortsetzen.'}elseif($resumableStatusStop){'Pre-Dispatch-Status-Abbruch bei geschlossener Sitzung; nicht wiederholen. Nach Makro-Neustart mit -Action ResumeSession -NewSessionToken <neue-Sitzung> fortsetzen.'}elseif($state.pending){'Offener Anfrageausgang. Belege auswerten; nicht wiederholen.'}else{$hints[$state.phase]}
 if($detectedOpenSession){
  if($state.phase -ceq 'awaiting-restart-comparison'){$hint+=(' Neue offene Sitzung erkannt: '+$detectedOpenSession+' (explizit vergleichen mit -Action RestartCompare -NewSessionToken '+$detectedOpenSession+').')}
  elseif($resumableStop -or (!$state.pending -and $state.phase -cin @('awaiting-plan','planned','awaiting-save','awaiting-observation'))){$hint+=(' Neue offene Sitzung erkannt: '+$detectedOpenSession+' (explizit wechseln mit -Action ResumeSession -NewSessionToken '+$detectedOpenSession+').')}
 }
 [pscustomobject]@{control=@{state=$state.phase;case=$case;direction=$state.kind;pending=$state.pending;projectMutationAttempted=$state.mutationAttempted;remoteVerified=$false;gatePassed=$false;independentVerificationComplete=$false;hint=$hint};data=@{manifestSha256=$manifestHash;session=$state.session;nextAction=$nextAction;detectedOpenSession=$detectedOpenSession;plan=$state.activePlan;savedUtc=$state.savedUtc;lastResponse=$state.lastResponse;dynamicInputs=$state.dynamicInputs;observations=$state.observations;completed=$state.completed;error=$state.error;result='unreviewed';ledger=$work}}
}
function Call([string]$operation,[hashtable]$arguments=@{},[string]$token=$state.session){
 $state.pending=$true;$state.lastOperation=$operation;if($operation -cin @('anwenden','save')){$state.mutationAttempted=$true};Persist
 $arguments.SessionToken=$token;$arguments.ProjectKey=$data.projectKey;$arguments.TimeoutSeconds=if($operation -cin @('anwenden','save')){120}else{20}
 if($operation -cin @('plan','anwenden','abgleichen')){$arguments.Action=$operation;$entry=Join-Path $runtime 'C5-Plan.ps1'}else{$arguments.Operation=$operation;$entry=Join-Path $runtime 'Invoke-CitaviBridge.ps1'}
 $raw=& $entry @arguments;$r=(Xml ($utf8.GetBytes(($raw -join "`n")))).DocumentElement
 if($r.get_Name() -cne 'result' -or $r.NamespaceURI -or $r.GetAttribute('ok') -cne 'true' -or $r.GetAttribute('session') -cne $token -or $r.GetAttribute('projectKey') -cne $data.projectKey -or $r.GetAttribute('projectPath') -cne $data.projectPath -or $r.GetAttribute('readScope') -cne 'cloud-sdk-cache' -or $r.GetAttribute('remoteVerified') -cne 'false' -or $r.GetAttribute('requestId') -cnotmatch '\A[a-f0-9]{32}\z' -or $script:requests.Contains($r.GetAttribute('requestId'))){throw 'Anfrageausgang oder Antwortbindung unklar; nicht wiederholen.'}
 $file=Join-Path (Join-Path $config.bridgeRoot $token) ($r.GetAttribute('requestId')+'.response.xml');$bytes=Bytes $file;$disk=Xml $bytes
 if((Hash ($utf8.GetBytes($disk.DocumentElement.OuterXml))) -cne (Hash ($utf8.GetBytes($r.OuterXml)))){throw 'Rueckgabe stimmt nicht mit unveraenderter Antwortdatei ueberein.'}
 $state.lastResponse=[pscustomobject]@{file=$file;sha256=(Hash $bytes);requestId=$r.GetAttribute('requestId');session=$token;operation=$operation};return ,$r
}
function Finish($r){$state.pending=$false;$state.lastResponseId=$r.GetAttribute('requestId');[void]$script:requests.Add($state.lastResponseId);Persist $state.lastResponseId}
function Status([bool]$write,[string]$token=$state.session,[switch]$AllowInitialBinding,[string]$phaseForCheck=$state.phase,[switch]$DeferFinish){
 $r=Call status @{} $token;$expected=[int]$data.referenceCount;if($state.index -eq 8 -and $phaseForCheck -cin @('awaiting-save','awaiting-observation')){$expected++};if($state.index -eq 9){$expected++}
 if($r.GetAttribute('name') -cne $config.projectName -or $r.GetAttribute('type') -cne 'DesktopCloud' -or $r.GetAttribute('total') -cne $expected.ToString() -or $r.GetAttribute('permanentSaveBlocked') -cne 'false' -or ($phaseForCheck -cne 'awaiting-save' -and $r.GetAttribute('dirty') -ine 'False')){throw 'Teststatus, Speichersperre oder Titelzahl unpassend.'};$state.writePermission=($r.GetAttribute('writes') -ieq 'True');$readiness=$r.SelectSingleNode('cloudReadiness');$initial=$AllowInitialBinding -and $r.GetAttribute('initialPlanBinding') -ceq 'true' -and $r.GetAttribute('comparisonRequired') -ceq 'true' -and $r.GetAttribute('safetyPlanId') -ceq '' -and $readiness -and $readiness.GetAttribute('writeCheckbox') -ieq 'True' -and $readiness.GetAttribute('writeBlockReason') -ceq 'cloud-safety-initial-plan-binding' -and $readiness.GetAttribute('writeAllowed') -ieq 'False';$script:lastStatusResponse=$r;if(!$DeferFinish){Finish $r};return (!$write -or $state.writePermission -or $initial)
}
function DynamicCategory([string]$case){
 $r=Call snapshot;Finish $r
 $path=Full $r.GetAttribute('file');if($path -ine (Join-Path (Join-Path $config.bridgeRoot $state.session) ($r.GetAttribute('requestId')+'.snapshot.xml'))){throw 'Snapshot liegt ausserhalb seines Auftrags.'};$snapshot=Xml (Bytes $path 67108864)
 if($snapshot.DocumentElement.get_Name() -cne 'CitaviExchangeData' -or $snapshot.DocumentElement.NamespaceURI){throw 'Unerwarteter Snapshottyp.'}
 $paths=Xml (Bytes (Join-Path $inputs 'Kategorien.xml'));$name=$paths.SelectSingleNode('/paths/path/segment').InnerText
 $roots=@($snapshot.SelectNodes('/CitaviExchangeData/Categories/Category')|Where-Object {(Text $_ 'Name') -ceq $config.categoryRootName});$leaves=@($snapshot.SelectNodes('/CitaviExchangeData/Categories/Category')|Where-Object {(Text $_ 'Name') -ceq $name})
 if(!$config.categoryRootName -or $roots.Count -ne 1 -or $leaves.Count -ne 1){throw 'Neue Kategorie oder Wurzel fehlt/ist mehrdeutig.'};$rootId=GuidId $roots[0].GetAttribute('id');$leafId=GuidId $leaves[0].GetAttribute('id')
 $parent=@($snapshot.SelectNodes('/CitaviExchangeData/CategoryCategories/OnetoN')|Where-Object {$parts=$_.InnerText.Split(';');$parts.Count -gt 1 -and $parts[1..($parts.Count-1)] -ccontains $leafId});if($parent.Count -ne 1 -or $parent[0].InnerText.Split(';')[0] -cne $rootId){throw 'Neue Kategorie nicht exakt unter der gebundenen Wurzel.'}
 $d=New-Object Xml.XmlDocument
 if($case -ceq 'category-assign'){
  $rows=Json (Bytes (Join-Path $inputs 'Felder.json'));$id=GuidId $rows[0].id;$reference=@($snapshot.SelectNodes('/CitaviExchangeData/References/Reference')|Where-Object {$_.GetAttribute('id') -ceq $id});if($reference.Count -ne 1 -or (Text $reference[0] 'Title') -cne 'Citavi Matrix 001'){throw 'Synthetischer Zuordnungstitel unklar.'}
  $ids=New-Object 'Collections.Generic.List[string]';foreach($link in $snapshot.SelectNodes('/CitaviExchangeData/ReferenceCategories/OnetoN')){$parts=$link.InnerText.Split(';');if($parts[0] -ceq $id){if($parts.Count -lt 2){throw 'Leere Kategorieverknuepfung.'};foreach($part in $parts[1..($parts.Count-1)]){$category=GuidId $part;if($ids.Contains($category)){throw 'Doppelte Kategorieverknuepfung.'};$ids.Add($category)}}}
  $d.LoadXml('<assignments><assignment><category/></assignment></assignments>');$a=$d.SelectSingleNode('/assignments/assignment');$a.SetAttribute('id',$id);$a.SetAttribute('title','Citavi Matrix 001');$a.SetAttribute('expectedCategories',[string]::Join(',',$ids));$a.SelectSingleNode('category').SetAttribute('id',$leafId)
 }else{$d.LoadXml('<renames><rename/></renames>');$a=$d.SelectSingleNode('/renames/rename');$a.SetAttribute('id',$leafId);$a.SetAttribute('expectedName',$name);$a.SetAttribute('newName',($name+' geprueft'))}
 $file=Join-Path $work ([guid]::NewGuid().ToString('N')+'.categories.xml');$bytes=$utf8.GetBytes($d.OuterXml);NewFile $file $bytes;$state.dynamicInputs+=,[pscustomobject]@{case=$case;file=$file;sha256=(Hash $bytes);snapshotFile=$path;snapshotSha256=(Hash (Bytes $path 67108864));requestId=$r.GetAttribute('requestId')};Persist;return $file
}
if($Action -ceq 'Inspect'){ReadState;View;return}
if(!$ConfirmSyntheticC5Run -or $ManifestSha256 -cnotmatch '\A[a-f0-9]{64}\z'){throw 'Expliziter C5-Teststart und exakter Eingabemanifest-Hash erforderlich; nichts versandt.'}
$lock=$null
try{
 $lock=[IO.File]::Open((Join-Path $inputs 'workflow.lock'),[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None);ReadState
 if($Action -ceq 'ResumeSession'){
  $canResumeActive=(!$state.pending -and $state.phase -cin @('awaiting-plan','planned','awaiting-save','awaiting-observation'))
  $canResumeStop=($state.phase -ceq 'stopped-failed-or-unknown' -and (($script:stoppedCleanStatusOnly -and (IsSessionManifestClosed $state.session)) -or ($script:stoppedCleanReadOnlyPlan -and (IsCleanReadOnlyPlanRefusal $state.session $(if($state.error){$state.error.message}else{''})))))
  if(!$canResumeActive -and !$canResumeStop){throw 'ResumeSession ist fuer diesen Ablaufzustand nicht zulaessig; Belege auswerten, nicht wiederholen.'}
  if($NewSessionToken -cnotmatch '\A[a-f0-9]{32}\z' -or $NewSessionToken -ceq $state.session){throw 'Explizite neue Brueckensitzung (32 Hex-Zeichen) erforderlich; kein automatischer Wechsel.'}
 }else{
  if($state.pending -or $state.phase -ceq 'stopped-failed-or-unknown'){throw 'Offener/unklarer Auftrag bleibt gesperrt; Belege auswerten, nicht wiederholen.'}
  $required=@{Plan='awaiting-plan';Apply='planned';Save='awaiting-save';Observe='awaiting-observation';RestartCompare='awaiting-restart-comparison'}
  if($state.phase -cne $required[$Action]){throw 'Aktion passt nicht zum gespeicherten Schritt; nichts versandt.'}
 }
 if($Action -ceq 'Apply' -and ($ApprovedPlanSha256 -cne $state.activePlan.sha256 -or !$ArchivePath -or ![IO.File]::Exists((Full $ArchivePath)))){throw 'Gepruefter Planhash und vorhandenes Archiv erforderlich; nichts versandt.'}
 if($Action -ceq 'Observe'){$observed=[DateTime]::MinValue;if(!$ObservationOutcome -or $ObservedPlanSha256 -cne $state.activePlan.sha256 -or [string]::IsNullOrWhiteSpace($Observation) -or $Observation.Length -gt 8192 -or ![DateTime]::TryParse($ObservedAtUtc,[Globalization.CultureInfo]::InvariantCulture,[Globalization.DateTimeStyles]::RoundtripKind,[ref]$observed) -or $observed.Kind -ne [DateTimeKind]::Utc -or $observed -gt [DateTime]::UtcNow -or $observed -lt [DateTime]::Parse($state.savedUtc,[Globalization.CultureInfo]::InvariantCulture,[Globalization.DateTimeStyles]::RoundtripKind)){throw 'Tatsaechlicher Beobachtungszeitpunkt nach dem Save und nichtleere Nutzerbeobachtung erforderlich.'}}
 if($Action -ceq 'RestartCompare' -and ($NewSessionToken -cnotmatch '\A[a-f0-9]{32}\z' -or $NewSessionToken -ceq $state.session)){throw 'Explizite neue Brueckensitzung erforderlich; kein automatischer Wechsel.'}
 if($Action -cin @('Apply','Save')){$plan=Xml (Bytes $state.activePlan.file 67108864);if((Hash ($utf8.GetBytes($plan.DocumentElement.OuterXml))) -cne $state.activePlan.sha256){throw 'Gespeicherter SDK-Plan veraendert; nichts versandt.'}}
 if($Action -cin @('Plan','Apply','Save','RestartCompare','ResumeSession')){
  $targetToken=if($Action -cin @('RestartCompare','ResumeSession')){$NewSessionToken}else{$state.session}
  AssertSessionReady $targetToken
 }
 $case=if($state.index -lt 9){$sequence[$state.index]}else{''}
 $applyArchiveEvidenceFile=$null
 if($Action -ceq 'Apply' -and (Test-Path -LiteralPath (Join-Path $runtime 'Pruefe-Planarchiv.ps1') -PathType Leaf)){
  $sessionDir=Join-Path $config.bridgeRoot $state.session
  if(!(Test-Path -LiteralPath $sessionDir -PathType Container)){throw 'Sitzungsordner fehlt; nichts versandt.'}
  $evidenceReport=Join-Path $sessionDir ([guid]::NewGuid().ToString('N')+'.archive-evidence.xml')
  $verified=& (Join-Path $runtime 'Pruefe-Planarchiv.ps1') -ArchivePath (Full $ArchivePath) -PlanFile $state.activePlan.file -RuntimeDirectory $runtime -ReportPath $evidenceReport -ConfirmTestOnly
  if($verified.state -cne 'test-plan-archive-verified' -or $verified.report -cne $evidenceReport){throw 'Archivbindung nicht bestaetigt; nichts versandt.'}
  $applyArchiveEvidenceFile=$evidenceReport
 }
 $saveArchiveEvidenceFile=$null
 if($Action -ceq 'Save'){
  if($case -ceq 'pdf-import' -and !$ArchivePath -and !$ArchiveEvidenceFile){throw 'Fuer Save nach Neuimport (N -> N+1) ist ein frisches Nachher-Archiv (-ArchivePath oder -ArchiveEvidenceFile) erforderlich.'}
  if($ArchiveEvidenceFile){
   $sessionDir=[IO.Path]::GetFullPath((Join-Path $config.bridgeRoot $state.session))
   $evPath=Full $ArchiveEvidenceFile
   if(!$evPath.StartsWith($sessionDir.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) -or !$evPath.EndsWith('.archive-evidence.xml',[StringComparison]::OrdinalIgnoreCase) -or !(Test-Path -LiteralPath $evPath -PathType Leaf)){throw 'Nachher-Archivbeleg liegt ausserhalb der Sitzung oder fehlt; nichts versandt.'}
   $ev=(Xml (Bytes $evPath 67108864)).DocumentElement
   if($ev.get_Name() -cne 'archiveEvidence' -or $ev.NamespaceURI -or $ev.GetAttribute('projectKey') -cne $data.projectKey -or $ev.GetAttribute('projectPath') -cne $config.projectPath -or $ev.GetAttribute('projectName') -cne $config.projectName -or $ev.GetAttribute('referenceIdsVerified') -cne 'true' -or $ev.GetAttribute('attachmentMappingVerified') -cne 'true' -or $ev.GetAttribute('crcVerified') -cne 'true'){throw 'Nachher-Archivbeleg passt nicht zu Projekt oder Pruefkriterien; nichts versandt.'}
   if($ArchivePath -and $ev.GetAttribute('archivePath') -ine (Full $ArchivePath)){throw 'Nachher-Archivbeleg gehoert zu einem anderen Archivpfad; nichts versandt.'}
   if(!$ArchivePath){
    $evArch=$ev.GetAttribute('archivePath')
    if([string]::IsNullOrWhiteSpace($evArch)){throw 'Nachher-Archivbeleg enthaelt keinen archivePath; nichts versandt.'}
    $ArchivePath=$evArch
   }
  }
  if($ArchivePath){
   if(![IO.File]::Exists((Full $ArchivePath))){throw 'Vorhandenes Nachher-Archiv erforderlich; nichts versandt.'}
   $sessionDir=Join-Path $config.bridgeRoot $state.session
   if(!(Test-Path -LiteralPath $sessionDir -PathType Container)){throw 'Sitzungsordner fehlt; nichts versandt.'}
   $cpFile=if($state.activePlan.PSObject.Properties.Name -ccontains 'checkpointFile'){$state.activePlan.checkpointFile}else{$null}
   if([string]::IsNullOrWhiteSpace($cpFile) -or !(Test-Path -LiteralPath (Full $cpFile) -PathType Leaf)){throw 'Gespeicherter Nachher-Checkpoint (checkpointFile aus Apply) fehlt fuer die Nachher-Archivpruefung; nichts versandt.'}
   $archVerifier=Join-Path $runtime 'Pruefe-Planarchiv.ps1'
   if(!(Test-Path -LiteralPath $archVerifier -PathType Leaf)){throw 'Pruefe-Planarchiv.ps1 fehlt fuer die Nachher-Archivpruefung; nichts versandt.'}
   $evidenceReport=Join-Path $sessionDir ([guid]::NewGuid().ToString('N')+'.archive-evidence.xml')
   $verified=& $archVerifier -ArchivePath (Full $ArchivePath) -PlanFile $state.activePlan.file -CheckpointSnapshotFile (Full $cpFile) -RuntimeDirectory $runtime -ReportPath $evidenceReport -ConfirmTestOnly
   if($verified.state -cne 'test-plan-archive-verified' -or $verified.report -cne $evidenceReport){throw 'Nachher-Archivbindung nicht bestaetigt; nichts versandt.'}
   $saveArchiveEvidenceFile=$evidenceReport
  }
 }
 if(!(Test-Path -LiteralPath $work)){[void][IO.Directory]::CreateDirectory($work);Persist}
 try{
  $entry=@($data.cases|Where-Object {$_.id -ceq $case})
  if($Action -ceq 'Plan'){
   [void](Status $false);$arguments=@{}
   if($state.kind -ceq 'undo'){$arguments.TargetOperation=$entry[0].undoOperation;$arguments.UndoRequestId=$state.forwardNativeId;$arguments.OriginalSessionToken=$state.forwardSession}
   elseif($case -cin @('category-assign','category-rename')){$arguments.TargetOperation=if($case -ceq 'category-assign'){'assign-categories'}else{'rename-categories'};$arguments.CategoryCommandFile=DynamicCategory $case}
   else{$arguments.TargetOperation=$entry[0].operation;$arguments[$entry[0].parameter]=Join-Path $inputs $entry[0].inputFile}
   $r=Call plan $arguments;$file=Full $r.GetAttribute('planFile');$hash=$r.GetAttribute('planSha256');if($file -ine (Join-Path (Join-Path $config.bridgeRoot $state.session) ($r.GetAttribute('requestId')+'.write-plan.xml'))){throw 'SDK-Planpfad nicht an Anfrage gebunden.'};$plan=Xml (Bytes $file 67108864);$p=$plan.DocumentElement
   if($p.get_Name() -cne 'writePlan' -or $p.NamespaceURI -or $p.GetAttribute('schema') -cne '1' -or $p.GetAttribute('version') -cne '10.1-rc15' -or $p.GetAttribute('originSession') -cne $state.session -or $p.GetAttribute('preparationRequestId') -cne $r.GetAttribute('requestId') -or $p.GetAttribute('sdkSaveDuringApply') -cne $(if($case -ceq 'pdf-import'){'true'}else{'false'}) -or $p.GetAttribute('projectKey') -cne $data.projectKey -or $p.GetAttribute('projectPath') -cne $data.projectPath -or $p.GetAttribute('projectName') -cne $data.projectName -or $p.SelectNodes('before/CitaviExchangeData').Count -ne 1 -or $p.SelectNodes('command').Count -ne 1 -or $p.SelectSingleNode('command').GetAttribute('operation') -cne $arguments.TargetOperation -or $hash -cnotmatch '\A[a-f0-9]{64}\z' -or (Hash ($utf8.GetBytes($p.OuterXml))) -cne $hash){throw 'SDK-Planinhalt oder Hash ungueltig.'}
   $native=$p.SelectSingleNode('command').GetAttribute('requestId');if($native -cnotmatch '\A[a-f0-9]{32}\z'){throw 'Native Plan-ID fehlt.'};$state.activePlan=[pscustomobject]@{file=$file;sha256=$hash;nativeRequestId=$native;sdkSaveDuringApply=($p.GetAttribute('sdkSaveDuringApply') -ceq 'true');sdkUploadSaveCount=0;checkpointFile=$null};$state.phase='planned';Finish $r
  }elseif($Action -ceq 'Apply'){
   if(!(Status $true -AllowInitialBinding)){View;return}
   $applyArgs=@{PlanFile=$state.activePlan.file;PlanSha256=$state.activePlan.sha256;ArchivePath=(Full $ArchivePath)}
   if($applyArchiveEvidenceFile){$applyArgs.ArchiveEvidenceFile=$applyArchiveEvidenceFile}
   $r=Call anwenden $applyArgs
   $expectedState=if($state.activePlan.sdkSaveDuringApply){'plan-completed-sdk-upload-saved-final-save-required'}else{'plan-completed-sdk-not-saved'}
   $uploadCountRaw=$r.GetAttribute('sdkUploadSaveCount');$uploadCount=0
   if($state.activePlan.sdkSaveDuringApply){
    if($uploadCountRaw -cne '1'){throw 'Genau ein interner PDF-Save fuer diesen Matrixfall erforderlich.'}
    $uploadCount=1
   }else{
    if($uploadCountRaw -cnotin @('','0')){throw 'Unerwarteter interner Upload-Save bei Nicht-Import-Plan.'}
    $uploadCount=0
   }
   if($r.GetAttribute('state') -cne $expectedState -or $r.GetAttribute('planSha256') -cne $state.activePlan.sha256 -or $r.GetAttribute('nativeRequestId') -cne $state.activePlan.nativeRequestId){throw 'Plananwendung nicht eindeutig SDK-seitig abgeschlossen.'}
   $cpAttr=$r.GetAttribute('checkpointFile');$cpStored=if(![string]::IsNullOrWhiteSpace($cpAttr)){Full $cpAttr}else{$null}
   if($state.activePlan.PSObject.Properties.Name -ccontains 'checkpointFile'){$state.activePlan.checkpointFile=$cpStored}else{$state.activePlan|Add-Member NoteProperty checkpointFile $cpStored}
   if($state.kind -ceq 'forward'){$state.forwardNativeId=$r.GetAttribute('nativeRequestId');$state.forwardSession=$state.session};$state.activePlan.sdkUploadSaveCount=$uploadCount;$state.phase='awaiting-save';Finish $r
  }elseif($Action -ceq 'Save'){
   if(!(Status $true)){View;return}
   $saveArgs=@{PlanSha256=$state.activePlan.sha256}
   if($saveArchiveEvidenceFile){$saveArgs.ArchiveEvidenceFile=$saveArchiveEvidenceFile}
   $r=Call save $saveArgs;if($r.GetAttribute('saved') -cne 'true'){throw 'Save nicht bestaetigt.'};$state.savedUtc=[DateTime]::UtcNow.ToString('o');$state.phase='awaiting-observation';Finish $r
  }elseif($Action -ceq 'Observe'){
   $state.observations+=,[pscustomobject]@{case=$case;direction=$state.kind;planSha256=$ObservedPlanSha256;outcome=$ObservationOutcome;observedAtUtc=$observed.ToString('o');recordedUtc=[DateTime]::UtcNow.ToString('o');text=$Observation;source='operator-reported-unreviewed';remoteVerified=$false}
   if($ObservationOutcome -cne 'matched'){Persist;View;return}
   if($state.kind -ceq 'forward' -and $entry.Count -eq 1 -and $entry[0].undoOperation){$state.kind='undo';$state.phase='awaiting-plan'}else{$state.completed+=,$case;$state.index++;$state.kind='forward';$state.phase=if($state.index -eq 9){'awaiting-restart-comparison'}else{'awaiting-plan'};$state.forwardNativeId=$null;$state.forwardSession=$null};$state.activePlan=$null;Persist
  }elseif($Action -ceq 'ResumeSession'){
   $effectivePhase=if($state.phase -ceq 'stopped-failed-or-unknown'){$script:lastActivePhase}else{$state.phase}
   [void](Status $false $NewSessionToken -phaseForCheck $effectivePhase -DeferFinish)
   $sr=$script:lastStatusResponse
   $needsCompare=($sr.GetAttribute('comparisonRequired') -ceq 'true' -and $sr.GetAttribute('safetyPlanId') -cne '')
   if($needsCompare){
    Finish $sr
    $r=Call abgleichen @{} $NewSessionToken
    if($r.GetAttribute('state') -cne 'stored-plan-checkpoint-matched'){throw 'Gespeicherter Planstand nach Sitzungswechsel nicht bestaetigt.'}
    $state.session=$NewSessionToken;$state.error=$null
    if($effectivePhase -ceq 'planned'){$state.activePlan=$null;$state.phase='awaiting-plan'}else{$state.phase=$effectivePhase}
    Finish $r
   }else{
    $state.session=$NewSessionToken;$state.error=$null
    if($effectivePhase -ceq 'planned'){$state.activePlan=$null;$state.phase='awaiting-plan'}else{$state.phase=$effectivePhase}
    Finish $sr
   }
  }else{
   [void](Status $false $NewSessionToken);$r=Call abgleichen @{} $NewSessionToken;if($r.GetAttribute('state') -cne 'stored-plan-checkpoint-matched'){throw 'Gespeicherter Planstand nach Neustart nicht bestaetigt.'};$state.session=$NewSessionToken;$state.phase='workflow-recorded-unreviewed';Finish $r
  }
 }catch{$state.error=[pscustomobject]@{message=$_.Exception.Message;recordedUtc=[DateTime]::UtcNow.ToString('o')};$state.phase='stopped-failed-or-unknown';Persist;throw}
 View
}finally{if($lock){$lock.Dispose()}}
