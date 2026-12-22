param([Parameter(Mandatory)][string]$TestDirectory,[string]$CitaviBin)
$ErrorActionPreference='Stop'
if($PSVersionTable.PSEdition -eq 'Core'){throw 'Use Windows PowerShell 5.1 for identity inspection compilation.'}
$TestDirectory=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($TestDirectory)
if(Test-Path -LiteralPath $TestDirectory){throw 'Identity inspection test directory must be new.'}
[void][IO.Directory]::CreateDirectory($TestDirectory)
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$source=[IO.File]::ReadAllText((Join-Path $repo 'src\CloudIdentityInspection.cs.in'))
$script:checks=0
function Assert([bool]$condition,[string]$message){if(!$condition){throw $message}}
function Pass([string]$label){$script:checks++;'PASS identity '+$label}
function Require([string]$pattern,[string]$label){Assert ([regex]::IsMatch($source,$pattern)) ('Missing static contract: '+$label);Pass ('static '+$label)}

Require 'project==null\|\|project\.IsDisposed\|\|project\.ProjectType!=ProjectType\.DesktopCloud\|\|\s*!String\.Equals\(project\.Name,ExpectedName,StringComparison\.Ordinal\)' 'already open exact cloud type and case sensitive expected name gate'
Require 'info==null\|\|!info\.Success\|\|!Regex\.IsMatch\(info\.ConnectionIdentifier\?\?"",@"\\A\[a-z\]\[a-z0-9\]\{30,60\}\\z"\)\|\|\s*!String\.Equals\(configuration\.ConnectionIdentifier,info\.ConnectionIdentifier,StringComparison\.Ordinal\)' 'initialized lowercase cloud ID and exact configuration identity gate'
Require 'permission!="Read"&&permission!="Write"\)throw' 'confirmed SDK read permission gate'
Require 'if\(project\.IsDirty\|\|project\.UnsavedChangesCount!=0\|\|project\.IsSaveFaulted\)\s*throw' 'clean synchronized project gate before reading count'
Require 'if\(Program\.ActiveProjectShell==null\|\|!Object\.ReferenceEquals\(project,Program\.ActiveProjectShell\.Project\)\|\|\s*project\.IsDisposed\|\|project\.IsDirty\|\|project\.UnsavedChangesCount!=0\|\|project\.IsSaveFaulted\|\|project\.References\.Count!=count\)\s*throw' 'same open project clean state and stable count rechecked after read'
Require 'SetAttribute\("readScope","cloud-sdk-cache"\);root\.SetAttribute\("remoteVerified","false"\)' 'cache scope never claims remote verification'
Require 'SetAttribute\("readOnlyInspection","true"\);root\.SetAttribute\("projectMutationAttempted","false"\)' 'evidence explicitly labels readonly and no attempted project mutation'
Require 'SetAttribute\("initialized",info\.Success\.ToString\(\)\);root\.SetAttribute\("dirty","false"\);\s*root\.SetAttribute\("unsavedChangesCount","0"\);root\.SetAttribute\("saveFaulted","false"\)' 'evidence records initialized clean synchronized state'
foreach($attribute in @('name','type','cloudId','projectKey','references','permission','processId','utc')){Assert ($source.Contains('SetAttribute("'+$attribute+'",')) ('Identity evidence omits '+$attribute)}
Pass 'static identity evidence includes name type ID key count permission process and UTC time'
$readIndex=$source.IndexOf('int count=project.References.Count;')
$preIndex=$source.IndexOf('if(project.IsDirty||')
$postIndex=$source.IndexOf('if(Program.ActiveProjectShell==null||')
$writeIndex=$source.IndexOf('string temporary=EvidenceFile+')
Assert ($preIndex -ge 0 -and $preIndex -lt $readIndex -and $readIndex -lt $postIndex -and $postIndex -lt $writeIndex) 'Clean gates do not enclose read before evidence publication'
Pass 'static state checks enclose read and precede all evidence writes'
Assert ($source -notmatch '(?i)\b(?:project|configuration|info|shell)\s*\.\s*(?:Save\w*|Open\w*|Load\w*|Close\w*|Dispose|Delete\w*|Create\w*|Add\w*|Remove\w*|Update\w*|Set\w*)\s*\(') 'Mutating project or configuration method detected'
Assert ($source -notmatch '(?i)\b(?:References|Locations|Categories|Persons|Attachments)\s*\.\s*(?:Add\w*|Remove\w*|Clear|Delete\w*|Insert\w*|Update\w*)\s*\(') 'Mutating SDK collection method detected'
Assert ($source -notmatch '(?i)\b(?:project|configuration|info|shell)\s*\.\s*\w+\s*=(?!=)') 'SDK property assignment detected'
Pass 'static no mutating SDK methods collection calls or property assignments'
Assert ($source -notmatch '(?i)\b(?:HttpClient|WebClient|HttpWebRequest|CloudProjectManager|CloudProjectLoader|ServerProject|LoadProject|OpenProject|DownloadProject|Upload|Synchronize|SynchronizationManager)\b') 'Direct server access or project loader detected'
Pass 'static no network client server loader or synchronization API'
$placeholders=@([regex]::Matches($source,'\{\{[A-Z_]+\}\}')|ForEach-Object{$_.Value})
Assert ($placeholders.Count -eq 2 -and $placeholders -contains '{{PROJECT_NAME_LITERAL}}' -and $placeholders -contains '{{EVIDENCE_FILE_LITERAL}}') 'Unexpected identity template configuration inputs'
Assert ($source -notmatch '(?i)(?:[A-Z]:\\|\\\\|/[U]sers/|/[h]ome/|\.ctv6\b|\bcloud:[a-z0-9]+)') 'Template contains concrete local project output path or cloud ID'
Assert ($source -notmatch '\b[a-z][a-z0-9]{30,60}\b') 'Template contains a concrete cloud identifier'
Assert ($source -match 'const string ExpectedName=\{\{PROJECT_NAME_LITERAL\}\};' -and $source -match 'const string EvidenceFile=\{\{EVIDENCE_FILE_LITERAL\}\};') 'Name or evidence path is not supplied entirely through template data'
Pass 'static only placeholder name and evidence path with no concrete project IDs or paths'
Require 'FileMode\.CreateNew,FileAccess\.Write,FileShare\.Read.*\n.*new UTF8Encoding\(false,true\)' 'evidence uses exclusive new temporary file and strict UTF8'

# Compile the generated macro against installed SDK references without loading or executing it.
$name='Synthetic '+[char]0x00DC+'berblick "quote" {{EVIDENCE_FILE_LITERAL}}'
$evidence=Join-Path $TestDirectory 'evidence.xml'
function CsLiteral([string]$value){'@"'+$value.Replace('"','""')+'"'}
$values=@{'{{PROJECT_NAME_LITERAL}}'=(CsLiteral $name);'{{EVIDENCE_FILE_LITERAL}}'=(CsLiteral $evidence)}
$generated=[regex]::Replace($source,'\{\{[A-Z_]+\}\}',[Text.RegularExpressions.MatchEvaluator]{param($match)$values[$match.Value]})
Assert ($generated.Contains('const string ExpectedName='+(CsLiteral $name)+';')) 'Unicode quoted name did not remain exact literal data'
Assert ($generated.Contains('const string EvidenceFile='+(CsLiteral $evidence)+';')) 'Synthetic evidence path did not remain exact literal data'
Pass 'static generation preserves Unicode quotes and token shaped text as literal name data'
$macro=Join-Path $TestDirectory 'IdentityInspection.cs'
[IO.File]::WriteAllText($macro,$generated,[Text.UTF8Encoding]::new($true))
$compileDirectory=Join-Path $TestDirectory 'compile'
$output=@(& (Join-Path $PSScriptRoot 'Compilation.Tests.ps1') -TestDirectory $compileDirectory -Macro $macro -CitaviBin $CitaviBin)
Assert (($output -join "`n") -match 'PASS generated supplied macro compiles without unreachable-code warnings') 'Supplied identity macro compile did not report success'
Assert (Test-Path -LiteralPath (Join-Path $compileDirectory 'supplied.dll') -PathType Leaf) 'Compiled identity assembly missing'
Assert (!(Test-Path -LiteralPath $evidence)) 'Evidence file appeared during compile-only test'
Pass 'compile supplied identity macro against SDK without executing macro or producing evidence'
'RESULT '+$script:checks+' identity inspection checks passed'
