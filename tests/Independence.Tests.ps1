[CmdletBinding()]
param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
# Generation and static inspection only: never run a macro or generated client.
if($PSVersionTable.PSVersion.Major -ne 5 -or $PSVersionTable.PSVersion.Minor -ne 1){throw 'Use Windows PowerShell 5.1 for independence checks.'}
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$testRoot=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($TestDirectory)
if(Test-Path -LiteralPath $testRoot){throw 'TestDirectory muss neu sein.'}
if((Join-Path $testRoot 'l\bridge-data').Length -gt 130){throw 'TestDirectory muss kurz sein.'}
if($testRoot -match '(?i)\b(mcp|python|uv)\b'){throw 'TestDirectory darf keine Abhaengigkeitsnamen enthalten.'}
if($testRoot.StartsWith($repo.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'TestDirectory muss ausserhalb der Quellen liegen.'}
$script:checks=0
$script:labels=@{}
function Pass([string]$label){
 if($script:labels.ContainsKey($label)){throw ('Duplicate independence check: '+$label)}
 $script:labels[$label]=$true;$script:checks++
 'PASS independence '+$label
}
$macroSource=Join-Path $repo 'src\CitaviBridge.cs.in'
$sourceHash=(Get-FileHash -LiteralPath $macroSource -Algorithm SHA256).Hash
$version=ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $repo 'src\core-version.json')))
if($version.version -cne '10.1-rc15' -or $version.scope -cne 'release-candidate-10.1' -or $sourceHash.ToLowerInvariant() -cne $version.coreSha256 -or (Get-FileHash -LiteralPath (Join-Path $repo 'src\CloudAttachmentUpload.cs')).Hash.ToLowerInvariant() -cne $version.uploadSha256 -or (Get-FileHash -LiteralPath (Join-Path $repo 'src\PeopleEdits.cs')).Hash.ToLowerInvariant() -cne $version.peopleSha256 -or (Get-FileHash -LiteralPath (Join-Path $repo 'src\RelationEdits.cs')).Hash.ToLowerInvariant() -cne $version.relationSha256 -or (Get-FileHash -LiteralPath (Join-Path $repo 'src\ReadAndInspect.cs')).Hash.ToLowerInvariant() -cne $version.readInspectSha256 -or (Get-FileHash -LiteralPath (Join-Path $repo 'src\KnowledgeAndPdfEdits.cs')).Hash.ToLowerInvariant() -cne $version.knowledgePdfSha256 -or (Get-FileHash -LiteralPath (Join-Path $repo 'src\OrganizeAndStyleEdits.cs')).Hash.ToLowerInvariant() -cne $version.organizeStyleSha256 -or (Get-FileHash -LiteralPath (Join-Path $repo 'src\WritePlans.cs')).Hash.ToLowerInvariant() -cne $version.plansSha256){throw 'Pinned versioned core/upload/people/relation/readInspect/knowledgePdf/organizeStyle/plans source changed.'}
Pass 'versioned core upload people relation and plans source hashes'
[void][IO.Directory]::CreateDirectory($testRoot)
$dummy=Join-Path $testRoot 'Synthetic.ctv6'
$fixture='SYNTHETIC TEXT FIXTURE - NOT A CITAVI DATABASE'
[IO.File]::WriteAllText($dummy,$fixture)
$fixtureHash=(Get-FileHash -LiteralPath $dummy -Algorithm SHA256).Hash
$sdkBefore=@([AppDomain]::CurrentDomain.GetAssemblies() | Where-Object {$_.GetName().Name -match '^(SwissAcademic|Citavi)'} | ForEach-Object {$_.FullName})
$cloudId='h'+('1'*30)
$probeMatrixXml=Join-Path $testRoot 'probe-matrix-id.xml'
$probeOrigXml=Join-Path $testRoot 'probe-orig-id.xml'
[IO.File]::WriteAllText($probeMatrixXml,('<c5Identity name="CitaviBridgeTest-OriginalProbe" type="DesktopCloud" cloudId="{0}" projectPath="cloud:{0}" permission="Write" readOnlyInspection="true" projectMutationAttempted="false" dirty="false" unsavedChangesCount="0" saveFaulted="false" initialized="true" fixtureReady="true" observedUtc="{1}"/>' -f $cloudId,[DateTime]::UtcNow.AddMinutes(-2).ToString('o')),[Text.UTF8Encoding]::new($false))
[IO.File]::WriteAllText($probeOrigXml,('<cloudIdentityInspection name="Synthetic Original" type="DesktopCloud" cloudId="{0}" readOnlyInspection="true" projectMutationAttempted="false"/>' -f ('x'*31)),[Text.UTF8Encoding]::new($false))
$modes=@(
 @{Name='local';Folder='l';Type='DesktopSQLite';Project='Synthetic';Writes=$false;Original=$false},
 @{Name='cloud read-only';Folder='r';Type='DesktopCloud';Project='Synthetic Cloud';Writes=$false;Original=$false},
 @{Name='cloud test writes';Folder='w';Type='DesktopCloud';Project='CitaviBridgeTest-Synthetic';Writes=$true;Original=$false},
 @{Name='cloud original probe';Folder='o';Type='DesktopCloud';Project='CitaviBridgeTest-OriginalProbe';Writes=$false;Original=$true}
)
foreach($mode in $modes){
 $runtime=Join-Path $testRoot $mode.Folder
 if($mode.Type -ceq 'DesktopSQLite'){
  $generated=& (Join-Path $repo 'scripts\Initialize-Bridge.ps1') -ProjectPath $dummy -ProjectName $mode.Project -RuntimeDirectory $runtime -ConfirmLocalTestCopy
 }elseif($mode.Original){
  $generated=& (Join-Path $repo 'scripts\Initialize-CloudBridge.ps1') -CloudProjectId $cloudId -ProjectName $mode.Project -RuntimeDirectory $runtime -EnableCloudOriginalWrites -ConfirmOriginalProjectName $mode.Project -ConfirmOriginalModeMatrixProbe -MatrixIdentityEvidencePath $probeMatrixXml -OriginalIdentityEvidencePath $probeOrigXml
 }else{
  $generated=& (Join-Path $repo 'scripts\Initialize-CloudBridge.ps1') -CloudProjectId $cloudId -ProjectName $mode.Project -RuntimeDirectory $runtime -EnableCloudTestWrites:$mode.Writes -ConfirmCloudTestProject:$mode.Writes
 }
 $expected=@('CitaviBridge.cs','Invoke-CitaviBridge.ps1','Restore-CitaviBridge.ps1','Bruecke.ps1','Pruefe-Auftrag.ps1','Lesetest.ps1','Snapshot-vergleichen.ps1','Sicherung-pruefen.ps1','Word-Rueckweg-pruefen.ps1','local-settings.json')
 if($mode.Type -ceq 'DesktopSQLite'){$expected+='Schreibtest.ps1'}
 if($mode.Writes){$expected+=@('Matrix-befuellen.ps1','Importtest.ps1','Server-Test-vorbereiten.ps1','C5-Plan.ps1','Pruefe-Planarchiv.ps1')}
 if($mode.Original){$expected+=@('C5-Plan.ps1','Pruefe-Planarchiv.ps1')}
 $actual=@(Get-ChildItem -LiteralPath $runtime -File | ForEach-Object {$_.Name})
 if(@(Compare-Object $expected $actual).Count){throw ('Incomplete standalone runtime: '+$mode.Name)}
 Pass ($mode.Name+' complete standalone files')
 $settings=Get-Content -LiteralPath $generated.Settings -Raw | ConvertFrom-Json
 $expectedPath=if($mode.Type -ceq 'DesktopSQLite'){$dummy}else{'cloud:'+$cloudId}
 if($settings.projectType -cne $mode.Type -or $settings.projectName -cne $mode.Project -or $settings.projectPath -cne $expectedPath -or $settings.cloudWritesEnabled -ne $mode.Writes -or ($mode.Type -ceq 'DesktopCloud' -and $settings.cloudOriginalWritesEnabled -ne $mode.Original) -or $settings.runtimeDirectory -cne $runtime -or $settings.bridgeRoot -cne (Join-Path $runtime 'bridge-data')){throw ('Unexpected standalone configuration: '+$mode.Name)}
 Pass ($mode.Name+' synthetic configuration binding')
 $inspection=New-Object Text.StringBuilder
 foreach($name in $expected){
  $path=Join-Path $runtime $name
  $content=[IO.File]::ReadAllText($path)
  [void]$inspection.AppendLine($content)
  if($name.EndsWith('.ps1')){
   $tokens=$null;$errors=$null
   $ast=[Management.Automation.Language.Parser]::ParseFile($path,[ref]$tokens,[ref]$errors)
   if($errors.Count){throw ('PS5.1 parse failure: '+$mode.Name+'/'+$name+'; '+($errors.Message -join '; '))}
   # Inspect encoded configuration too; never evaluate a generated expression.
   foreach($match in [regex]::Matches($content,"FromBase64String\('([A-Za-z0-9+/=]+)'\)")){
    [void]$inspection.AppendLine([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($match.Groups[1].Value)))
   }
   $builtins=@('Add-Type','ConvertFrom-Json','ConvertTo-Json','ForEach-Object','Get-Item','Join-Path','New-Object','Set-Content','Split-Path','Sort-Object','Start-Sleep','Test-Path','Where-Object','Write-Output','Add-Member','Get-FileHash','Get-ChildItem','Out-Null')
   $functions=@($ast.FindAll({param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst]},$true) | ForEach-Object {$_.Name})
   foreach($command in $ast.FindAll({param($node) $node -is [Management.Automation.Language.CommandAst]},$true)){
    $commandName=$command.GetCommandName()
    if($commandName){
     if($commandName -notin $builtins -and $commandName -notin $functions){throw ('Unexpected external command: '+$mode.Name+'/'+$name+' '+$commandName)}
    }else{
     # A null command name is not proof of safety: inspect every dynamic head.
     $head=$command.CommandElements[0]
     if($head -is [Management.Automation.Language.ScriptBlockExpressionAst]){continue}
     $expression=$head.Extent.Text
     if($expression -cmatch '^\(Join-Path \$(runtime|PSScriptRoot) ''(Invoke|Restore)-CitaviBridge\.ps1''\)$'){continue}
     if($name -ceq 'Schreibtest.ps1' -and $expression -ceq '$b' -and $content.Contains('$b=Join-Path $PSScriptRoot ''Bruecke.ps1''')){continue}
     if($name -cin @('Lesetest.ps1','Matrix-befuellen.ps1','Importtest.ps1','Server-Test-vorbereiten.ps1') -and $expression -ceq '$b' -and $content.Contains('$runtime=[IO.Path]::GetFullPath($PSScriptRoot)') -and $content.Contains('$b=Join-Path $runtime ''Bruecke.ps1''')){continue}
     if($name -ceq 'Snapshot-vergleichen.ps1' -and $expression -ceq '$checker' -and $content.Contains('$checker=Join-Path $PSScriptRoot ''Sicherung-pruefen.ps1''')){continue}
     if($name -ceq 'C5-Plan.ps1' -and $expression -ceq '$client' -and $content.Contains('$runtime=[IO.Path]::GetFullPath($PSScriptRoot)') -and $content.Contains('$client=Join-Path $runtime ''Invoke-CitaviBridge.ps1''')){continue}
     if($name -ceq 'C5-Plan.ps1' -and $expression -ceq '(Join-Path $runtime ''Pruefe-Planarchiv.ps1'')' -and $content.Contains('$runtime=[IO.Path]::GetFullPath($PSScriptRoot)')){continue}
     if($name -ceq 'Pruefe-Planarchiv.ps1' -and $expression -ceq '(Join-Path $PSScriptRoot ''Sicherung-pruefen.ps1'')'){continue}
     if($name -ceq 'Bruecke.ps1' -and $expression -ceq '(Join-Path $runtime ''C5-Plan.ps1'')'){continue}
     if($name -ceq 'Importtest.ps1' -and $expression -ceq '$compare' -and $content.Contains('$compare=Join-Path $runtime ''Snapshot-vergleichen.ps1''')){continue}
     throw ('Unexpected dynamic command: '+$mode.Name+'/'+$name+' '+$expression)
    }
   }
  }
 }
 Pass ($mode.Name+' all generated scripts parse with PS5.1')
 $all=$inspection.ToString()
 if($all -match '(?i)\b(mcp|python|uv)\b'){throw ('Forbidden runtime dependency: '+$mode.Name)}
 Pass ($mode.Name+' no MCP Python or uv references')
 if($all.IndexOf($repo,[StringComparison]::OrdinalIgnoreCase) -ge 0 -or $all -match '(?i)citavi-bridge-mcp|\bSourcePath\b'){throw ('Runtime refers back to sources: '+$mode.Name)}
 Pass ($mode.Name+' no repository or SourcePath dependency')
 $macro=[IO.File]::ReadAllText($generated.Macro)
 $allowedNamespaces=@('System','System.IO','System.Linq','System.Text','System.Xml','System.Collections.Generic','System.Windows.Forms','SwissAcademic.Citavi','SwissAcademic.Citavi.Shell')
 $imports=@([regex]::Matches($macro,'(?m)^using\s+([^;]+);') | ForEach-Object {$_.Groups[1].Value})
 $typeGetTypeCalls=@([regex]::Matches($macro,'Type\s*\.\s*GetType\s*\(([^)]*)\)') | ForEach-Object {$_.Groups[1].Value})
 $badTypeGetType=@($typeGetTypeCalls | Where-Object {$_ -cnotmatch 'PDFNet'})
 if(!$imports.Count -or @($imports | Where-Object {$_ -cnotin $allowedNamespaces}).Count -or $macro -match '(?i)\b(ProcessStartInfo|DllImport)\b|Assembly\s*\.\s*Load|Process\s*\.\s*Start' -or $badTypeGetType.Count){throw ('Unexpected macro dependency or loader: '+$mode.Name)}
 Pass ($mode.Name+' only fixed SDK and PowerShell dependencies')
 if(@(Get-ChildItem -LiteralPath (Join-Path $runtime 'bridge-data') -Force).Count){throw ('Setup created session or request artifacts: '+$mode.Name)}
 Pass ($mode.Name+' generation creates no sessions or requests')
}
if((Get-FileHash -LiteralPath $dummy -Algorithm SHA256).Hash -cne $fixtureHash -or [IO.File]::ReadAllText($dummy) -cne $fixture){throw 'Synthetic text fixture changed.'}
Pass 'synthetic text fixture unchanged'
$sdkAfter=@([AppDomain]::CurrentDomain.GetAssemblies() | Where-Object {$_.GetName().Name -match '^(SwissAcademic|Citavi)'} | ForEach-Object {$_.FullName})
if(($sdkBefore -join "`n") -cne ($sdkAfter -join "`n")){throw 'Initializer loaded Citavi SDK assemblies.'}
Pass 'initializers load no Citavi SDK assemblies'
if((Get-FileHash -LiteralPath $macroSource -Algorithm SHA256).Hash -cne $sourceHash){throw 'Macro template changed during generation.'}
Pass 'generation preserves macro source'
'RESULT '+$script:checks+' independence checks passed'
