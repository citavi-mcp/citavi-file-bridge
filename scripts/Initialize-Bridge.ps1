[CmdletBinding()]
param(
 [Parameter(Mandatory)][string]$ProjectPath,
 [string]$ProjectName,
 [string]$RuntimeDirectory,
 [string]$ImportSourceDirectory,
 [string]$CategoryRootName='Kapitel nach Zitierstellen',
 [switch]$ConfirmLocalTestCopy
)
$ErrorActionPreference='Stop'
if(!$ConfirmLocalTestCopy){throw 'Nur fuer eine bewusst ausgewaehlte lokale Projektkopie. -ConfirmLocalTestCopy erforderlich.'}
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$project=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ProjectPath)
if(!(Test-Path -LiteralPath $project -PathType Leaf) -or [IO.Path]::GetExtension($project) -ine '.ctv6'){throw 'Vorhandene lokale .ctv6-Projektkopie erforderlich.'}
if(!$ProjectName){$ProjectName=[IO.Path]::GetFileNameWithoutExtension($project)}
if(!$RuntimeDirectory){$RuntimeDirectory=Join-Path $repo 'runtime'}
$runtime=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($RuntimeDirectory)
if(!$ImportSourceDirectory){$ImportSourceDirectory=Join-Path $runtime 'imports'}
$imports=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ImportSourceDirectory)
$bridgeRoot=Join-Path $runtime 'bridge-data'
if($bridgeRoot.Length -gt 130){throw 'Laufzeitpfad zu lang fuer das .NET-Framework-Dateiprotokoll: bridge-data darf hoechstens 130 Zeichen haben. Kuerzeren RuntimeDirectory waehlen.'}
function CsLiteral([string]$value){return '@"'+$value.Replace('"','""')+'"'}
function PsLiteral([string]$value){
 # Configuration is data, including PowerShell's smart quote characters.
 $encoded=[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($value))
 return "([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('"+$encoded+"')))"
}
$tokens=@{
 '{{BRIDGE_ROOT_LITERAL}}'=(CsLiteral $bridgeRoot)
 '{{PROJECT_PATH_LITERAL}}'=(CsLiteral $project)
 '{{PROJECT_NAME_LITERAL}}'=(CsLiteral $ProjectName)
 '{{IMPORT_SOURCE_LITERAL}}'=(CsLiteral $imports)
 '{{CATEGORY_ROOT_LITERAL}}'=(CsLiteral $CategoryRootName)
 '{{PROJECT_TYPE_LITERAL}}'=(CsLiteral 'DesktopSQLite')
 '{{CLOUD_ID_LITERAL}}'=(CsLiteral '')
 '{{LOCAL_MODE_LITERAL}}'='"LocalTest"'
 '{{CLOUD_WRITES_LITERAL}}'='false'
 '{{CLOUD_ORIGINAL_WRITES_LITERAL}}'='false'
 '{{PLAN_MAX_FIELD_CHANGES}}'='50'
 '{{PLAN_MAX_CATEGORY_ACTIONS}}'='25'
 '{{PLAN_MAX_AFFECTED_REFERENCES}}'='20'
 '{{BRIDGE_ROOT_PS}}'=(PsLiteral $bridgeRoot)
 '{{PROJECT_PATH_PS}}'=(PsLiteral $project)
 '{{PROJECT_NAME_PS}}'=(PsLiteral $ProjectName)
 '{{PROJECT_TYPE_PS}}'=(PsLiteral 'DesktopSQLite')
 '{{CLOUD_WRITES_PS}}'='$false'
 '{{CLOUD_ORIGINAL_WRITES_PS}}'='$false'
}
$outputs=@()
foreach($name in 'CitaviBridge.cs','Invoke-CitaviBridge.ps1','Restore-CitaviBridge.ps1'){
 $template=Join-Path $repo ('src\'+$name+'.in')
 $text=[IO.File]::ReadAllText($template)
 if($name -ceq 'CitaviBridge.cs'){
  $upload=[IO.File]::ReadAllText((Join-Path $repo 'src\CloudAttachmentUpload.cs'))
  $upload=[regex]::Replace($upload,'(?m)^using [^;]+;\r?\n','')
  $types=@{Task='System.Threading.Tasks.Task';CancellationToken='System.Threading.CancellationToken';Regex='System.Text.RegularExpressions.Regex';SHA256='System.Security.Cryptography.SHA256'}
  $upload=[regex]::Replace($upload,'\b(Task|CancellationToken|Regex|SHA256)\b',[Text.RegularExpressions.MatchEvaluator]{param($match) $types[$match.Value]})
  $text+="`r`n"+$upload
  $people=[IO.File]::ReadAllText((Join-Path $repo 'src\PeopleEdits.cs'))
  $text+="`r`n"+[regex]::Replace($people,'(?m)^using [^;]+;\r?\n','')
  $relations=[IO.File]::ReadAllText((Join-Path $repo 'src\RelationEdits.cs'))
  $text+="`r`n"+[regex]::Replace($relations,'(?m)^using [^;]+;\r?\n','')
  $readInspect=[IO.File]::ReadAllText((Join-Path $repo 'src\ReadAndInspect.cs'))
  $text+="`r`n"+[regex]::Replace($readInspect,'(?m)^using [^;]+;\r?\n','')
  $knowledgePdf=[IO.File]::ReadAllText((Join-Path $repo 'src\KnowledgeAndPdfEdits.cs'))
  $text+="`r`n"+[regex]::Replace($knowledgePdf,'(?m)^using [^;]+;\r?\n','')
  $organizeStyle=[IO.File]::ReadAllText((Join-Path $repo 'src\OrganizeAndStyleEdits.cs'))
  $text+="`r`n"+[regex]::Replace($organizeStyle,'(?m)^using [^;]+;\r?\n','')
  $plans=[IO.File]::ReadAllText((Join-Path $repo 'src\WritePlans.cs'))
  $text+="`r`n"+[regex]::Replace($plans,'(?m)^using [^;]+;\r?\n','')
 }
 foreach($match in [regex]::Matches($text,'\{\{[A-Z_]+\}\}')){if(!$tokens.ContainsKey($match.Value)){throw 'Nicht aufgeloester Konfigurationsplatzhalter.'}}
 # Replace template tokens once: configuration text containing a token is literal data.
 $text=[regex]::Replace($text,'\{\{[A-Z_]+\}\}',[Text.RegularExpressions.MatchEvaluator]{param($match) $tokens[$match.Value]})
 if($name.EndsWith('.ps1')){
  $parsedTokens=$null;$parseErrors=$null
  [void][Management.Automation.Language.Parser]::ParseInput($text,[ref]$parsedTokens,[ref]$parseErrors)
  if($parseErrors.Count){throw ('Generiertes PowerShell-Skript ist nicht parsebar: '+$name+'; '+($parseErrors.Message -join '; '))}
 }
 $destination=Join-Path $runtime $name
 if(Test-Path -LiteralPath $destination){
  $old=[IO.File]::ReadAllText($destination)
  if($old -cne $text){throw "Abweichende generierte Datei vorhanden: $destination. Neuen Laufzeitordner waehlen."}
 }
 $outputs+=@{Path=$destination;Text=$text}
}
$launcherPath=Join-Path $runtime 'Bruecke.ps1'
$launcherText=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Bruecke.ps1'))
$launcherTokens=$null;$launcherErrors=$null
[void][Management.Automation.Language.Parser]::ParseInput($launcherText,[ref]$launcherTokens,[ref]$launcherErrors)
if($launcherErrors.Count){throw 'Der Bruecken-Kurzbefehl ist nicht parsebar.'}
if((Test-Path -LiteralPath $launcherPath) -and [IO.File]::ReadAllText($launcherPath) -cne $launcherText){throw 'Abweichender Bruecken-Kurzbefehl vorhanden; neuen Laufzeitordner waehlen.'}
$outputs+=@{Path=$launcherPath;Text=$launcherText}
$inspectorPath=Join-Path $runtime 'Pruefe-Auftrag.ps1'
$inspectorText=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Pruefe-Auftrag.ps1'))
$inspectorTokens=$null;$inspectorErrors=$null
[void][Management.Automation.Language.Parser]::ParseInput($inspectorText,[ref]$inspectorTokens,[ref]$inspectorErrors)
if($inspectorErrors.Count){throw 'Der lesende Auftragspruefer ist nicht parsebar.'}
if((Test-Path -LiteralPath $inspectorPath) -and [IO.File]::ReadAllText($inspectorPath) -cne $inspectorText){throw 'Abweichender Auftragspruefer vorhanden; neuen Laufzeitordner waehlen.'}
$outputs+=@{Path=$inspectorPath;Text=$inspectorText}
foreach($helper in @('Lesetest.ps1','Snapshot-vergleichen.ps1','Sicherung-pruefen.ps1','Word-Rueckweg-pruefen.ps1')){
 $path=Join-Path $runtime $helper;$text=[IO.File]::ReadAllText((Join-Path $PSScriptRoot $helper))
 $helperTokens=$null;$helperErrors=$null
 [void][Management.Automation.Language.Parser]::ParseInput($text,[ref]$helperTokens,[ref]$helperErrors)
 if($helperErrors.Count){throw ('Pruefhelfer nicht parsebar: '+$helper)}
 if((Test-Path -LiteralPath $path) -and [IO.File]::ReadAllText($path) -cne $text){throw ('Abweichender Pruefhelfer vorhanden: '+$helper)}
 $outputs+=@{Path=$path;Text=$text}
}
if($ProjectName -ceq 'Synthetic' -and [IO.Path]::GetFileName($project) -ieq 'Synthetic.ctv6'){
 $testPath=Join-Path $runtime 'Schreibtest.ps1'
 $testText=[IO.File]::ReadAllText((Join-Path $repo 'examples\Schreibtest.ps1'))
 $testTokens=$null;$testErrors=$null
 [void][Management.Automation.Language.Parser]::ParseInput($testText,[ref]$testTokens,[ref]$testErrors)
 if($testErrors.Count){throw 'Der vorbereitete Feldtest ist nicht parsebar.'}
 if((Test-Path -LiteralPath $testPath) -and [IO.File]::ReadAllText($testPath) -cne $testText){throw 'Abweichender Feldtest vorhanden; neuen Laufzeitordner waehlen.'}
 $outputs+=@{Path=$testPath;Text=$testText}
}
# Validate every existing output before creating or writing any runtime files.
foreach($dir in @($runtime,$imports,$bridgeRoot)){[void][IO.Directory]::CreateDirectory($dir)}
foreach($output in $outputs){if(!(Test-Path -LiteralPath $output.Path)){[IO.File]::WriteAllText($output.Path,$output.Text,[Text.UTF8Encoding]::new($true))}}
$settings=[ordered]@{protocolVersion=6;projectPath=$project;projectName=$ProjectName;projectType='DesktopSQLite';cloudProjectId='';cloudWritesEnabled=$false;runtimeDirectory=$runtime;bridgeRoot=$bridgeRoot;importSourceDirectory=$imports;categoryRootName=$CategoryRootName;localTestCopyConfirmed=$true}
$settings|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $runtime 'local-settings.json') -Encoding UTF8
[pscustomobject]@{Macro=Join-Path $runtime 'CitaviBridge.cs';Client=Join-Path $runtime 'Invoke-CitaviBridge.ps1';Settings=Join-Path $runtime 'local-settings.json';Manifest=Join-Path $bridgeRoot 'testproject-session.xml';Project=$project}
