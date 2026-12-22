param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
$TestDirectory=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($TestDirectory)
[void][IO.Directory]::CreateDirectory($TestDirectory)
$initializer=Join-Path $PSScriptRoot '..\scripts\Initialize-CloudBridge.ps1'
$id='h'+('1'*30)
function Reject([scriptblock]$action,[string]$label){$rejected=$false;try{& $action}catch{$rejected=$true};if(!$rejected){throw ('Expected rejection: '+$label)};'PASS '+$label}
$read=& $initializer -CloudProjectId $id -ProjectName 'Synthetic cloud original' -RuntimeDirectory (Join-Path $TestDirectory 'r')
$settings=Get-Content -LiteralPath $read.Settings -Raw -Encoding UTF8|ConvertFrom-Json
if($settings.projectType -cne 'DesktopCloud' -or $settings.projectPath -cne ('cloud:'+$id) -or $settings.cloudProjectId -cne $id -or $settings.cloudWritesEnabled){throw 'Wrong read-only cloud binding'}
if(@(Get-ChildItem -LiteralPath $TestDirectory -Filter '*.ctv6' -Recurse).Count){throw 'Cloud initializer unexpectedly created local project'}
'PASS cloud initialization binds explicit ID without local project file and defaults readonly'
$macro=[IO.File]::ReadAllText($read.Macro)
if($macro -notmatch 'AllowedProjectType\s*=\s*@"DesktopCloud"' -or $macro -notmatch ('AllowedCloudId\s*=\s*@"'+$id+'"') -or $macro -notmatch 'CloudWritesEnabled\s*=\s*false'){throw 'Cloud C# type ID or read-only constants missing'}
'PASS cloud generated macro contains exact type ID and readonly constants'
foreach($script in @($read.Client,(Join-Path (Split-Path $read.Client -Parent) 'Restore-CitaviBridge.ps1'))){$tokens=$null;$errors=$null;[void][Management.Automation.Language.Parser]::ParseFile($script,[ref]$tokens,[ref]$errors);if($errors.Count){throw 'Generated cloud script did not parse'}}
'PASS cloud generated client and restore parse'
Reject {& $initializer -CloudProjectId $id.ToUpperInvariant() -ProjectName 'Synthetic' -RuntimeDirectory (Join-Path $TestDirectory 'bad-upper')} 'cloud rejects upper-case ID instead of normalizing identity'
Reject {& $initializer -CloudProjectId 'h123' -ProjectName 'Synthetic' -RuntimeDirectory (Join-Path $TestDirectory 'bad-short')} 'cloud rejects malformed or missing-length ID'
Reject {& $initializer -CloudProjectId ($id+"`n") -ProjectName 'Synthetic' -RuntimeDirectory (Join-Path $TestDirectory 'bad-lf')} 'cloud rejects trailing newline in project ID'
Reject {& $initializer -CloudProjectId $id -ProjectName 'CitaviBridgeTest-Synthetic' -RuntimeDirectory (Join-Path $TestDirectory 'bad-confirm') -EnableCloudTestWrites} 'cloud test writes require explicit confirmation'
Reject {& $initializer -CloudProjectId $id -ProjectName 'Original' -RuntimeDirectory (Join-Path $TestDirectory 'bad-name') -EnableCloudTestWrites -ConfirmCloudTestProject} 'cloud original name cannot enable prototype writes'
Reject {& $initializer -CloudProjectId $id -ProjectName 'citavibridgetest-lowercase' -RuntimeDirectory (Join-Path $TestDirectory 'bad-case') -EnableCloudTestWrites -ConfirmCloudTestProject} 'cloud writable test prefix is exact and case-sensitive'
$write=& $initializer -CloudProjectId $id -ProjectName 'CitaviBridgeTest-Synthetic' -RuntimeDirectory (Join-Path $TestDirectory 'w') -EnableCloudTestWrites -ConfirmCloudTestProject
$settings=Get-Content -LiteralPath $write.Settings -Raw -Encoding UTF8|ConvertFrom-Json
if(!$settings.cloudWritesEnabled -or !$settings.cloudTestProjectConfirmed -or $settings.mode -cne 'CloudTestWrites'){throw 'Cloud test-write confirmation lost'}
if([IO.File]::ReadAllText($write.Macro) -notmatch 'CloudWritesEnabled\s*=\s*true'){throw 'Cloud C# test-write constant missing'}
'PASS cloud test write configuration requires name ID and confirmation'
$quote=[char]0x2019;$name='Cloud'+$quote+'+$(Write-Output INJECTED)+'+$quote
$odd=& $initializer -CloudProjectId $id -ProjectName $name -RuntimeDirectory (Join-Path $TestDirectory 'q')
$tokens=$null;$errors=$null;$ast=[Management.Automation.Language.Parser]::ParseFile($odd.Client,[ref]$tokens,[ref]$errors)
if($errors.Count -or @($ast.FindAll({param($n)$n -is [Management.Automation.Language.CommandAst] -and $n.GetCommandName() -eq 'Write-Output'},$true)).Count){throw 'Cloud name became script code'}
'PASS cloud typographic quotes and command-like name remain data'
$conflict=Join-Path $TestDirectory 'conflict';[void][IO.Directory]::CreateDirectory($conflict);[IO.File]::WriteAllText((Join-Path $conflict 'Invoke-CitaviBridge.ps1'),'preserve')
Reject {& $initializer -CloudProjectId $id -ProjectName 'Synthetic' -RuntimeDirectory $conflict} 'cloud initialization rejects conflicting runtime before partial files'
if((Test-Path -LiteralPath (Join-Path $conflict 'CitaviBridge.cs')) -or [IO.File]::ReadAllText((Join-Path $conflict 'Invoke-CitaviBridge.ps1')) -cne 'preserve'){throw 'Conflict changed runtime files'}
Reject {& $initializer -CloudProjectId $id -ProjectName 'Synthetic' -RuntimeDirectory (Join-Path $TestDirectory ('x'*140))} 'cloud initialization enforces bounded runtime path'
Reject {& $initializer -CloudProjectId $id -ProjectName 'Synthetic' -RuntimeDirectory '\\server\share\bridge'} 'cloud initialization rejects UNC runtime path'
Reject {& $initializer -CloudProjectId $id -ProjectName 'Synthetic' -RuntimeDirectory ((Join-Path $TestDirectory 'ads')+':stream')} 'cloud initialization rejects ADS runtime path'
