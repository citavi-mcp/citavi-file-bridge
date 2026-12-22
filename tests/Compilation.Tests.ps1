param([Parameter(Mandatory)][string]$TestDirectory,[string]$Macro,[string]$CitaviBin)
$ErrorActionPreference='Stop'
if($PSVersionTable.PSEdition -eq 'Core'){throw 'Use Windows PowerShell 5.1 for SDK compilation.'}
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$testRoot=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($TestDirectory)
[void][IO.Directory]::CreateDirectory($testRoot)
if(!$CitaviBin){$CitaviBin=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Citavi 7\bin'}
$refs=@('System.dll','System.Core.dll','System.Xml.dll','System.Windows.Forms.dll','System.Drawing.dll')
$refs+=Join-Path $CitaviBin 'Citavi.exe'
$refs+=@('SwissAcademic.Citavi.dll','SwissAcademic.dll','SwissAcademic.Desktop.dll','SwissAcademic.Controls.dll')|ForEach-Object {Join-Path $CitaviBin $_}
$refs+=[Reflection.Assembly]::Load('netstandard, Version=2.0.0.0, Culture=neutral, PublicKeyToken=cc7b13ffcd2ddd51').Location
function CheckCompilation([string]$source,[string]$label){
 $provider=New-Object Microsoft.CSharp.CSharpCodeProvider
 try{
  $options=New-Object System.CodeDom.Compiler.CompilerParameters
  $options.GenerateExecutable=$false;$options.GenerateInMemory=$false;$options.WarningLevel=4
  $options.OutputAssembly=Join-Path $testRoot ($label+'.dll')
  foreach($ref in $refs){[void]$options.ReferencedAssemblies.Add($ref)}
  $result=$provider.CompileAssemblyFromFile($options,[string[]]@([IO.Path]::GetFullPath($source)))
  $result.Errors|ForEach-Object {$_.ToString()}|Set-Content -LiteralPath (Join-Path $testRoot ($label+'-compiler.txt')) -Encoding UTF8
  if($result.Errors.HasErrors){throw ('Compiler errors: '+$label)}
  if(@($result.Errors|Where-Object {$_.ErrorNumber -in 'CS0162','CS0429'}).Count){throw ('Unreachable-code warning: '+$label)}
  'PASS generated '+$label+' macro compiles without unreachable-code warnings'
 }finally{$provider.Dispose()}
}
if($Macro){CheckCompilation $Macro 'supplied';return}
$dummy=Join-Path $testRoot 'Synthetic.ctv6';[IO.File]::WriteAllText($dummy,'Synthetic setup fixture, not a Citavi database')
$local=& (Join-Path $repo 'scripts\Initialize-Bridge.ps1') -ProjectPath $dummy -ProjectName Synthetic -RuntimeDirectory (Join-Path $testRoot 'l') -ConfirmLocalTestCopy
CheckCompilation $local.Macro 'local'
# The developer fixture stays LocalTest. Compile independent copies with the two
# production mode literals and exercise only their pure guard, never Main.
$template=[IO.File]::ReadAllText($local.Macro)
$marker='public static readonly string LocalMode = "LocalTest";'
if([regex]::Matches($template,[regex]::Escape($marker)).Count -ne 1){throw 'Missing local test mode literal'}
foreach($mode in 'LocalReadOnly','LocalWrites'){
 $source=Join-Path $testRoot ($mode+'.cs')
 [IO.File]::WriteAllText($source,$template.Replace($marker,$marker.Replace('LocalTest',$mode)),[Text.UTF8Encoding]::new($true))
 CheckCompilation $source $mode
 $asm=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $testRoot ($mode+'.dll'))))
 $type=$asm.GetType('CitaviMacro',$true)
 if($type.GetField('LocalMode').GetValue($null) -ne $mode){throw "Wrong local mode: $mode"}
 $guard=$type.GetMethod('LocalReadOnlyBlocks',[Reflection.BindingFlags]'NonPublic,Static')
 foreach($op in 'prepare-person-plan','prepare-relation-plan','prepare-write-plan','apply-write-plan','create-archive','rebaseline-write-state','save','snapshot','list'){
  $blocked=$guard.Invoke($null,[object[]]@($op,($op -eq 'save')))
  if($blocked -ne ($mode -eq 'LocalReadOnly' -and $op -notin 'snapshot','list')){throw "Wrong guard for $mode / $op"}
 }
 "PASS $mode guard (9 operations)"
}
$cloudId='h'+('1'*30)
$read=& (Join-Path $repo 'scripts\Initialize-CloudBridge.ps1') -CloudProjectId $cloudId -ProjectName 'Synthetic Cloud' -RuntimeDirectory (Join-Path $testRoot 'r')
CheckCompilation $read.Macro 'cloud-readonly'
$write=& (Join-Path $repo 'scripts\Initialize-CloudBridge.ps1') -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-Synthetic' -RuntimeDirectory (Join-Path $testRoot 'w') -EnableCloudTestWrites -ConfirmCloudTestProject
CheckCompilation $write.Macro 'cloud-test-writes'
$probeMatrixXml=Join-Path $testRoot 'probe-matrix-id.xml'
$probeOrigXml=Join-Path $testRoot 'probe-orig-id.xml'
[IO.File]::WriteAllText($probeMatrixXml,('<c5Identity name="CitaviBridgeTest-OriginalProbe" type="DesktopCloud" cloudId="{0}" projectPath="cloud:{0}" permission="Write" readOnlyInspection="true" projectMutationAttempted="false" dirty="false" unsavedChangesCount="0" saveFaulted="false" initialized="true" fixtureReady="true" observedUtc="{1}"/>' -f $cloudId,[DateTime]::UtcNow.AddMinutes(-2).ToString('o')),[Text.UTF8Encoding]::new($false))
[IO.File]::WriteAllText($probeOrigXml,('<cloudIdentityInspection name="Synthetic Original" type="DesktopCloud" cloudId="{0}" readOnlyInspection="true" projectMutationAttempted="false"/>' -f ('x'*31)),[Text.UTF8Encoding]::new($false))
$original=& (Join-Path $repo 'scripts\Initialize-CloudBridge.ps1') -CloudProjectId $cloudId -ProjectName 'CitaviBridgeTest-OriginalProbe' -RuntimeDirectory (Join-Path $testRoot 'o') -EnableCloudOriginalWrites -ConfirmOriginalProjectName 'CitaviBridgeTest-OriginalProbe' -ConfirmOriginalModeMatrixProbe -MatrixIdentityEvidencePath $probeMatrixXml -OriginalIdentityEvidencePath $probeOrigXml
CheckCompilation $original.Macro 'cloud-original-writes'
