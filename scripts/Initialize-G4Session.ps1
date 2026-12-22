[CmdletBinding()]
param([Parameter(Mandatory)][string]$RuntimeDirectory,[switch]$ConfirmSyntheticSession)
$ErrorActionPreference='Stop'
if(!$ConfirmSyntheticSession){throw 'Explizite Bestaetigung der synthetischen G4-Sitzung erforderlich.'}
if($PSVersionTable.PSEdition -eq 'Core'){throw 'Windows PowerShell 5.1 erforderlich.'}
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$runtime=[IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($RuntimeDirectory)).TrimEnd('\')
if($runtime.StartsWith($repo.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) -or $runtime -ieq $repo){throw 'Private Laufzeit muss ausserhalb des Repositorys liegen.'}
function HashBytes([byte[]]$bytes){$sha=[Security.Cryptography.SHA256]::Create();try{return [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}}
function HashText([string]$text){return HashBytes ([Text.UTF8Encoding]::new($false,$true).GetBytes($text))}
function Cs([string]$text){return '@"'+$text.Replace('"','""')+'"'}
$configPath=Join-Path $runtime 'local-settings.json'
$config=ConvertFrom-Json ([IO.File]::ReadAllText($configPath))
if($config.projectName -cne 'CitaviBridgeTest-Matrix' -or $config.projectType -cne 'DesktopCloud' -or $config.mode -cne 'CloudTestWrites' -or $config.cloudWritesEnabled -isnot [bool] -or !$config.cloudWritesEnabled -or $config.cloudTestProjectConfirmed -isnot [bool] -or !$config.cloudTestProjectConfirmed -or $config.protocolVersion -ne 6){throw 'Nur die feste bestaetigte Cloud-Testmatrix ist zugelassen.'}
if($config.cloudProjectId -cnotmatch '\A[a-z][a-z0-9]{30,60}\z' -or $config.projectPath -cne ('cloud:'+$config.cloudProjectId) -or $config.runtimeDirectory -ine $runtime -or $config.bridgeRoot -ine (Join-Path $runtime 'bridge-data') -or $config.bridgeRoot.Length -gt 130){throw 'Laufzeit-/Cloud-Bindung inkonsistent.'}
$coreFile=Join-Path $repo 'src\CitaviBridge.cs.in';$uploadFile=Join-Path $repo 'src\CloudAttachmentUpload.cs';$observerFile=Join-Path $repo 'src\G4SessionObserver.cs'
$coreHash=(Get-FileHash -LiteralPath $coreFile -Algorithm SHA256).Hash.ToLowerInvariant()
$uploadHash=(Get-FileHash -LiteralPath $uploadFile -Algorithm SHA256).Hash.ToLowerInvariant()
if($coreHash -cne '6c396aa23b07c2517d0013598d6b6544cbba32c1f8ecff680065105b4b0c79b8' -or $uploadHash -cne '4eb80a259e8ba460143ac7a202f3882927b26f433d94dd0409f982423194e250'){throw 'G4-Bauer ist an den geprueften 9.4-Kern gebunden; neuer Stand muss separat geprueft werden.'}
$expected=[IO.File]::ReadAllText($coreFile)
$tokens=@{
 '{{BRIDGE_ROOT_LITERAL}}'=(Cs $config.bridgeRoot)
 '{{PROJECT_PATH_LITERAL}}'=(Cs $config.projectPath)
 '{{PROJECT_NAME_LITERAL}}'=(Cs $config.projectName)
 '{{IMPORT_SOURCE_LITERAL}}'=(Cs $config.importSourceDirectory)
 '{{CATEGORY_ROOT_LITERAL}}'=(Cs $config.categoryRootName)
 '{{PROJECT_TYPE_LITERAL}}'=(Cs 'DesktopCloud')
 '{{CLOUD_ID_LITERAL}}'=(Cs $config.cloudProjectId)
 '{{LOCAL_MODE_LITERAL}}'='""'
 '{{CLOUD_WRITES_LITERAL}}'='true'
}
foreach($match in [regex]::Matches($expected,'\{\{[A-Z_]+\}\}')){if(!$tokens.ContainsKey($match.Value)){throw 'Unbekannter Kernplatzhalter.'}}
$expected=[regex]::Replace($expected,'\{\{[A-Z_]+\}\}',[Text.RegularExpressions.MatchEvaluator]{param($m)$tokens[$m.Value]})
$upload=[regex]::Replace([IO.File]::ReadAllText($uploadFile),'(?m)^using [^;]+;\r?\n','')
$types=@{Task='System.Threading.Tasks.Task';CancellationToken='System.Threading.CancellationToken';Regex='System.Text.RegularExpressions.Regex';SHA256='System.Security.Cryptography.SHA256'}
$upload=[regex]::Replace($upload,'\b(Task|CancellationToken|Regex|SHA256)\b',[Text.RegularExpressions.MatchEvaluator]{param($m)$types[$m.Value]})
$expected+="`r`n"+$upload
$base=[IO.File]::ReadAllText((Join-Path $runtime 'CitaviBridge.cs'))
if($base -cne $expected){throw 'Laufzeitmakro weicht vom unveraendert erzeugten Kern ab; nichts instrumentieren.'}
$entry='public static void Main() {';$hook="`r`n        G4SessionObserver.Attach();"
if(([regex]::Matches($base,[regex]::Escape($entry))).Count -ne 1 -or $base.Contains('G4SessionObserver')){throw 'Nicht eindeutiger oder bereits instrumentierter Einstieg.'}
$observed=$base.Replace($entry,$entry+$hook)
if($observed.Replace($entry+$hook,$entry) -cne $base){throw 'Diagnose-Hook nicht verlustfrei rueckpruefbar.'}
$observer=[IO.File]::ReadAllText($observerFile)
$sources=@{'G4-Sitzung.ps1'=(Join-Path $repo 'scripts\G4-Sitzung.ps1');'G4FaultControl.psm1'=(Join-Path $repo 'scripts\G4FaultControl.psm1');'G4-Archivbindung.ps1'=(Join-Path $repo 'scripts\G4-Archivbindung.ps1')}
$sourceTexts=@{};$identityParts=@('g4-diagnostic-v2',(HashText $base),(HashText $observer))
foreach($name in @($sources.Keys|Sort-Object)){$sourceTexts[$name]=[IO.File]::ReadAllText($sources[$name]);$identityParts+=($name+'='+(HashText $sourceTexts[$name]))}
$buildId=HashText ($identityParts -join "`n")
$marker='{{G4_OBSERVER_BUILD_ID}}'
if(([regex]::Matches($observer,[regex]::Escape($marker))).Count -ne 1){throw 'Eindeutige Diagnose-Build-ID im Beobachter fehlt.'}
$observer=$observer.Replace($marker,$buildId)
$macro=$observed+"`r`n"+[regex]::Replace($observer,'(?m)^using [^;]+;\r?\n','')
$outputs=@(@{path=(Join-Path $runtime 'G4-Sitzung.cs');text=$macro})
foreach($name in $sources.Keys){
 $text=$sourceTexts[$name];$parsed=$null;$errors=$null
 [void][Management.Automation.Language.Parser]::ParseInput($text,[ref]$parsed,[ref]$errors)
 if($errors.Count){throw ('Nicht parsebarer G4-Helfer: '+$name)}
 $outputs+=@{path=(Join-Path $runtime $name);text=$text}
}
foreach($o in $outputs){if((Test-Path -LiteralPath $o.path) -and [IO.File]::ReadAllText($o.path) -cne $o.text){throw ('Abweichende G4-Datei vorhanden: '+$o.path+'; laufende Sitzung nicht ueberschreiben. Alten Diagnosebuild zuerst mit Archive-G4Session.ps1 -DiagnosticBuildOnly -ConfirmStopped verschieben; nichts loeschen.')}}
$provenancePath=Join-Path $runtime 'G4-Diagnose-Provenienz.json'
if(Test-Path -LiteralPath $provenancePath){throw 'Vorhandene Diagnoseprovenienz erst auswerten; nicht ersetzen. Alten Diagnosebuild zuerst mit Archive-G4Session.ps1 -DiagnosticBuildOnly -ConfirmStopped verschieben; nichts loeschen.'}
$stage=Join-Path ([IO.Path]::GetTempPath()) ('citavi-g4-compile-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($stage)
$stageMacro=Join-Path $stage 'Observed.cs';[IO.File]::WriteAllText($stageMacro,$macro,[Text.UTF8Encoding]::new($true))
# Compilation creates no Citavi project, performs no request and does not execute the macro.
$compile=@(& (Join-Path $repo 'tests\Compilation.Tests.ps1') -TestDirectory (Join-Path $stage 'c') -Macro $stageMacro)
if(($compile -join "`n") -notmatch 'PASS generated supplied macro compiles without unreachable-code warnings'){throw 'Diagnosemakro nicht bestaetigt kompiliert.'}
foreach($name in $sources.Keys){if([IO.File]::ReadAllText($sources[$name]) -cne $sourceTexts[$name]){throw 'Helferquelle waehrend Diagnoseerzeugung geaendert; nichts bereitstellen.'}}
foreach($o in $outputs){if(!(Test-Path -LiteralPath $o.path)){[IO.File]::WriteAllText($o.path,$o.text,[Text.UTF8Encoding]::new($true))}}
$provenance=[ordered]@{schema=1;state='diagnostic-generated-not-run';diagnosticBuildId=$buildId;projectPath=$config.projectPath;projectName=$config.projectName;coreSha256=$coreHash;uploadSha256=$uploadHash;baseMacroTextSha256=(HashText $base);baseMacroPreservedAfterRemovingHook=$true;hook='G4SessionObserver.Attach();';observerSha256=(Get-FileHash -LiteralPath $observerFile -Algorithm SHA256).Hash.ToLowerInvariant();diagnosticMacroTextSha256=(HashText $macro);compiled=$true;macroExecuted=$false;networkChanged=$false;processTerminated=$false;originalWritesAuthorized=$false;helperTextSha256=@{controller=(HashText $sourceTexts['G4-Sitzung.ps1']);faultControl=(HashText $sourceTexts['G4FaultControl.psm1']);archiveBinding=(HashText $sourceTexts['G4-Archivbindung.ps1'])};sessionExecutionReadiness='Separate controller preflight and explicit session confirmations required.'}
[IO.File]::WriteAllText($provenancePath,(ConvertTo-Json -InputObject $provenance -Depth 6),[Text.UTF8Encoding]::new($false))
[pscustomobject]@{diagnosticBuildId=$buildId;state=$provenance.state;macro=(Join-Path $runtime 'G4-Sitzung.cs');entry=(Join-Path $runtime 'G4-Sitzung.ps1');compiled=$true;corePreserved=$true;macroExecuted=$false}
