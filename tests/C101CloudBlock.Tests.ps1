param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
$TestDirectory=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($TestDirectory)
[void][IO.Directory]::CreateDirectory($TestDirectory)
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$initializer=Join-Path $repo 'scripts\Initialize-CloudBridge.ps1'
$cloudId='h'+('9'*30)

$all15=@(
 'create-knowledge-item','update-knowledge-item','add-pdf-highlight','undo-knowledge',
 'reorder-categories','reorder-organizer','add-subheading','set-citation-style',
 'assign-groups','assign-keywords','add-reference-link','add-task',
 'update-task','add-saved-search','undo-organize'
)

function New-SessionDir($config,[string]$cloudMode){
 $settings=Get-Content -LiteralPath $config.Settings -Raw -Encoding UTF8|ConvertFrom-Json
 $token=[guid]::NewGuid().ToString('N');$key='synthetic-cloud-block-key'
 $session=Join-Path $settings.bridgeRoot $token
 [void][IO.Directory]::CreateDirectory($session)
 $manifest=[xml]'<bridge/>'
 foreach($pair in @(
  @('version','6'),@('attemptProtocol','1'),@('planProtocol','1'),
  @('extendedReadProtocol','1'),@('knowledgeProtocol','1'),@('organizeProtocol','1'),
  @('peopleProtocol','1'),@('relationsProtocol','1'),@('cloudMode',$cloudMode),
  @('state','open'),@('session',$token),@('directory',$session),
  @('projectKey',$key),@('projectName',$settings.projectName),
  @('projectType','DesktopCloud'),@('projectPath',$settings.projectPath)
 )){$manifest.DocumentElement.SetAttribute($pair[0],[string]$pair[1])}
 $manifest.Save((Join-Path $session 'manifest.xml'))
 [pscustomobject]@{Settings=$settings;Session=$session;Token=$token;Key=$key;Client=$config.Client}
}

$dummyKnowledgeXml=Join-Path $TestDirectory 'dummy-knowledge.xml'
[IO.File]::WriteAllText($dummyKnowledgeXml,'<knowledge><item referenceId="00000000-0000-0000-0000-000000000001" type="DirectQuotation"><text>x</text></item></knowledge>',[Text.UTF8Encoding]::new($false))
$dummyOrganizeXml=Join-Path $TestDirectory 'dummy-organize.xml'
[IO.File]::WriteAllText($dummyOrganizeXml,'<organize><citationStyle expectedStyleId="a" targetStyleId="b"/></organize>',[Text.UTF8Encoding]::new($false))

function Assert-PreSendBlocked($fx,[string]$op,[string]$modeLabel){
 $rejected=$false;$err=''
 $params=@{SessionToken=$fx.Token;ProjectKey=$fx.Key;Operation=$op}
 if($op -in @('create-knowledge-item','update-knowledge-item','add-pdf-highlight')){$params['KnowledgeCommandFile']=$dummyKnowledgeXml}
 elseif($op -in @('reorder-categories','reorder-organizer','add-subheading','set-citation-style','assign-groups','assign-keywords','add-reference-link','add-task','update-task','add-saved-search')){$params['OrganizeCommandFile']=$dummyOrganizeXml}
 elseif($op -in @('undo-knowledge','undo-organize')){$params['UndoRequestId']='00000000000000000000000000000001'}
 try{
  $null=& $fx.Client @params
 }catch{
  $rejected=$true;$err=$_.Exception.Message
 }
 $sent=@(Get-ChildItem -LiteralPath $fx.Session -Filter '*.request.xml' -ErrorAction SilentlyContinue).Count
 if(!$rejected -or $sent -ne 0){
  throw ('Expected client pre-send rejection for '+$modeLabel+' direct op '+$op+' (rejected='+$rejected+', sent='+$sent+')')
 }
 # P2-1: Assert the SPECIFIC mode/direct-write block reason (never a missing protocol flag or missing payload!)
 if($err -match 'Protokoll fehlt|fehlt\.|Wurzelelement'){
  throw ('Wrong rejection reason for '+$modeLabel+' direct op '+$op+' (must hit direct-write/ReadOnly block, not protocol/payload error): '+$err)
 }
 if($modeLabel -ceq 'CloudReadOnly'){
  if($err -notmatch 'ReadOnly'){throw ('Expected ReadOnly rejection for '+$op+', got: '+$err)}
 }elseif($modeLabel -ceq 'CloudTestWrites'){
  if($err -notmatch 'Direktauftrag im Cloud-Testmodus gesperrt'){throw ('Expected CloudTestWrites direct-op block for '+$op+', got: '+$err)}
 }elseif($modeLabel -ceq 'CloudOriginalWrites'){
  if($err -notmatch 'Direktauftrag im Originalmodus gesperrt'){throw ('Expected CloudOriginalWrites direct-op block for '+$op+', got: '+$err)}
 }
 'PASS '+$modeLabel+' client blocks direct '+$op+' before send ('+$err+')'
}

$checks=0

# 1. CloudReadOnly
$roCfg=& $initializer -CloudProjectId $cloudId -ProjectName 'Synthetic Cloud ReadOnly' -RuntimeDirectory (Join-Path $TestDirectory 'ro')
$ro=New-SessionDir $roCfg 'CloudReadOnly'
foreach($op in $all15){
 Assert-PreSendBlocked $ro $op 'CloudReadOnly'
 $checks++
}

# 2. CloudTestWrites
$twCfg=& $initializer -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-BlockCheck' -RuntimeDirectory (Join-Path $TestDirectory 'tw') -EnableCloudTestWrites -ConfirmCloudTestProject
$tw=New-SessionDir $twCfg 'CloudTestWrites'
foreach($op in $all15){
 Assert-PreSendBlocked $tw $op 'CloudTestWrites'
 $checks++
}

# 3. CloudOriginalWrites
$probeMatrixXml=Join-Path $TestDirectory 'probe-matrix-id.xml'
$probeOrigXml=Join-Path $TestDirectory 'probe-orig-id.xml'
[IO.File]::WriteAllText($probeMatrixXml,('<c5Identity name="CitaviBridgeTest-OrigBlockCheck" type="DesktopCloud" cloudId="{0}" projectPath="cloud:{0}" permission="Write" readOnlyInspection="true" projectMutationAttempted="false" dirty="false" unsavedChangesCount="0" saveFaulted="false" initialized="true" fixtureReady="true" observedUtc="{1}"/>' -f $cloudId,[DateTime]::UtcNow.AddMinutes(-2).ToString('o')),[Text.UTF8Encoding]::new($false))
[IO.File]::WriteAllText($probeOrigXml,('<cloudIdentityInspection name="Synthetic Original" type="DesktopCloud" cloudId="{0}" readOnlyInspection="true" projectMutationAttempted="false"/>' -f ('x'*31)),[Text.UTF8Encoding]::new($false))
$owCfg=& $initializer -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-OrigBlockCheck' -RuntimeDirectory (Join-Path $TestDirectory 'ow') -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'CitaviBridgeTest-OrigBlockCheck' -ConfirmOriginalModeMatrixProbe -MatrixIdentityEvidencePath $probeMatrixXml -OriginalIdentityEvidencePath $probeOrigXml
$ow=New-SessionDir $owCfg 'CloudOriginalWrites'
foreach($op in $all15){
 Assert-PreSendBlocked $ow $op 'CloudOriginalWrites'
 $checks++
}

'RESULT '+$checks+' C101 cloud direct-write client block checks passed'
