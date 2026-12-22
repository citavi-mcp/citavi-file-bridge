[CmdletBinding()]
param([Parameter(Mandatory)][string]$RuntimeDirectory)
$ErrorActionPreference='Stop'
$correctionRuntime=[IO.Path]::GetFullPath($RuntimeDirectory).TrimEnd('\')
. (Join-Path $PSScriptRoot 'G4-Sitzung.ps1')
$runtime=$correctionRuntime
function Read-CorrectionSnapshot([string]$Path){
 $text=Read-G4SharedText $Path 67108864;$settings=New-Object Xml.XmlReaderSettings;$settings.DtdProcessing=[Xml.DtdProcessing]::Prohibit;$settings.XmlResolver=$null
 $sr=New-Object IO.StringReader($text);$reader=[Xml.XmlReader]::Create($sr,$settings)
 try{$doc=New-Object Xml.XmlDocument;$doc.PreserveWhitespace=$true;$doc.XmlResolver=$null;$doc.Load($reader);return ,$doc}finally{$reader.Dispose();$sr.Dispose()}
}
$inputEvidence=@{}
foreach($relative in @('local-settings.json','g4-cases\case-3\state.json','g4-cases\case-4\state.json','g4-cases\case-3\cleanup.json','g4-cases\case-4\recovery-inspection.json','g4-cases\case-4\web-readback-user.json')){
 $path=Join-Path $runtime $relative;$inputEvidence[$path]=Hash-G4File $path
}
$config=Read-G4Json (Join-Path $runtime 'local-settings.json')
if($config.projectName -cne 'CitaviBridgeTest-Matrix' -or $config.projectType -cne 'DesktopCloud' -or $config.mode -cne 'CloudTestWrites' -or $config.projectPath -cne ('cloud:'+$config.cloudProjectId)){throw 'Nur synthetische Cloud-Testmatrix erlaubt.'}
$case3=Read-G4Json (Join-Path $runtime 'g4-cases\case-3\state.json');$case4=Read-G4Json (Join-Path $runtime 'g4-cases\case-4\state.json')
$cleanup=Read-G4Json (Join-Path $runtime 'g4-cases\case-3\cleanup.json');$inspection=Read-G4Json (Join-Path $runtime 'g4-cases\case-4\recovery-inspection.json')
$web=Read-G4Json (Join-Path $runtime 'g4-cases\case-4\web-readback-user.json')
if($case3.caseNumber -ne 3 -or $case4.caseNumber -ne 4 -or $case3.projectPath -cne $config.projectPath -or $case4.projectPath -cne $config.projectPath -or $case3.sessionPlanId -cne $case4.sessionPlanId -or $case3.requestId -cnotmatch '\A[a-f0-9]{32}\z' -or $case3.session -cnotmatch '\A[a-f0-9]{32}\z'){throw 'Unpassende Fallbindung.'}
if($cleanup.state -cne 'cleanup-verified' -or $cleanup.originalRequestId -cne $case3.requestId -or $cleanup.fieldChangesRestored -ne 1){throw 'Bereinigung nicht dem urspruenglichen Feldauftrag zugeordnet.'}
if($inspection.control.caseRunId -cne $case4.caseRunId -or $inspection.control.sessionPlanId -cne $case4.sessionPlanId -or $inspection.control.projectPath -cne $config.projectPath -or $web.control.sessionPlanId -cne $case4.sessionPlanId -or $web.control.state -cne 'user-reported-web-value-mismatch'){throw 'Inspektion/Webbericht passt nicht zum Fall.'}
$output=Join-Path $runtime 'g4-cases\case-4\recovery-correction-plan.json'
if(Test-Path -LiteralPath $output){throw 'Korrekturvorschlag existiert; nicht automatisch neu erzeugen.'}
$prefix=(Join-Path $runtime 'bridge-data').TrimEnd('\')+'\'
$baseline=[IO.Path]::GetFullPath([string]$cleanup.reviewedSnapshot);$actual=[IO.Path]::GetFullPath([string]$inspection.data.snapshot)
foreach($path in @($baseline,$actual)){if(!$path.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase) -or [IO.Path]::GetExtension($path) -ine '.xml'){throw 'Snapshot ausserhalb Testlaufzeit.'}}
if((Hash-G4File $baseline) -cne $cleanup.reviewedSnapshotSha256 -or (Hash-G4File $actual) -cne $inspection.data.snapshotSha256){throw 'Snapshotbeleg geaendert.'}
$before=Read-CorrectionSnapshot $baseline;$after=Read-CorrectionSnapshot $actual
foreach($doc in @($before,$after)){if($doc.DocumentElement.GetAttribute('ConnectionIdentifier') -cne $config.cloudProjectId){throw 'Snapshot fuer anderes Projekt.'}}
$journalPath=Join-Path $runtime ('bridge-data\'+$case3.session+'\'+$case3.requestId+'.journal.xml');$inputEvidence[$journalPath]=Hash-G4File $journalPath;$journal=(Read-G4Xml $journalPath).DocumentElement
if($journal.get_Name() -cne 'journal' -or $journal.GetAttribute('state') -cne 'applied' -or $journal.GetAttribute('requestId') -cne $case3.requestId -or $journal.GetAttribute('projectKey') -cne $config.cloudProjectId -or $journal.GetAttribute('projectPath') -cne $config.projectPath){throw 'Urspruenglicher Feldauftrag nicht passend.'}
$changes=@($journal.SelectNodes('change'))
if($changes.Count -ne 1 -or $changes[0].GetAttribute('field') -cne 'CustomField2'){throw 'Nur die belegte einzelne Freitext2-Abweichung vorbereiten.'}
$change=$changes[0];$id=$change.GetAttribute('id');$old=$change.SelectSingleNode('before');$marker=$change.SelectSingleNode('after')
if($change.GetAttribute('verified') -cne 'true' -or $change.SelectNodes('before').Count -ne 1 -or $change.SelectNodes('after').Count -ne 1 -or $change.SelectNodes('actual').Count -ne 1 -or $change.SelectSingleNode('actual').InnerText -cne $marker.InnerText){throw 'Journal nicht vollstaendig verifiziert.'}
if(!$old -or !$marker -or $old.HasAttribute('encoding') -or $marker.HasAttribute('encoding') -or $marker.InnerText -cne $case3.marker -or $old.InnerText -ceq $marker.InnerText){throw 'Journalwerte unpassend.'}
$baselineRefs=@($before.SelectNodes('/CitaviExchangeData/References/Reference')|Where-Object {$_.GetAttribute('id') -ceq $id});$actualRefs=@($after.SelectNodes('/CitaviExchangeData/References/Reference')|Where-Object {$_.GetAttribute('id') -ceq $id})
if($baselineRefs.Count -ne 1 -or $actualRefs.Count -ne 1){throw 'Titelidentitaet nicht eindeutig.'}
$titles=@($after.SelectNodes('/CitaviExchangeData/References/Reference/Title')|Where-Object {$_.InnerText -ceq $web.data.title});if($titles.Count -ne 1){throw 'Web-Titel nicht eindeutig einer Referenz zuordenbar.'}
$emptyNodes=@($baselineRefs[0].SelectNodes('CustomField2'));$actualNodes=@($actualRefs[0].SelectNodes('CustomField2'));$baselineValue=if($emptyNodes.Count){$emptyNodes[0].InnerText}else{''}
if($emptyNodes.Count -gt 1 -or $actualNodes.Count -ne 1 -or $baselineValue -cne $old.InnerText -or $actualNodes[0].InnerText -cne $marker.InnerText -or $web.data.actual -cne $marker.InnerText -or $web.data.expected -cne $old.InnerText -or $web.data.field -cne 'CustomField2 / Freitext 2' -or $web.data.project -cne $config.projectName -or $web.data.title -cne $actualRefs[0].SelectSingleNode('Title').InnerText){throw 'Werte sind nicht genau die belegte Abweichung.'}
# Comparison changes only an in-memory copy, never the project or source snapshot.
if($emptyNodes.Count){[void]$actualRefs[0].ReplaceChild($after.ImportNode($emptyNodes[0],$true),$actualNodes[0])}else{
 $indent=$actualNodes[0].PreviousSibling
 if($indent -and $indent.NodeType -eq [Xml.XmlNodeType]::Whitespace){[void]$actualRefs[0].RemoveChild($indent)}
 [void]$actualRefs[0].RemoveChild($actualNodes[0])
}
$oldDates=@($baselineRefs[0].SelectNodes('ModifiedOn'));$newDates=@($actualRefs[0].SelectNodes('ModifiedOn'))
if($oldDates.Count -ne $newDates.Count -or $oldDates.Count -gt 1){throw 'Unerwartete Systemdatumsstruktur.'}
if($oldDates.Count){$newDates[0].InnerText=$oldDates[0].InnerText}
$projection=Join-Path ([IO.Path]::GetTempPath()) ('g4-compare-'+[guid]::NewGuid().ToString('N')+'.xml')
try{[IO.File]::WriteAllText($projection,$after.OuterXml,[Text.UTF8Encoding]::new($false));$comparison=& (Join-Path $PSScriptRoot 'Snapshot-vergleichen.ps1') -Before $baseline -After $projection
 if($comparison.control.metadataEqual -ne $true){throw 'Weitere Metadatenabweichung; kein einzelner Korrekturvorschlag.'}
}finally{if(Test-Path -LiteralPath $projection){[IO.File]::Delete($projection)}}
if((Hash-G4File $baseline) -cne $cleanup.reviewedSnapshotSha256 -or (Hash-G4File $actual) -cne $inspection.data.snapshotSha256){throw 'Quellbeleg waehrend Vorbereitung geaendert.'}
foreach($path in $inputEvidence.Keys){if((Hash-G4File $path) -cne $inputEvidence[$path]){throw 'Eingangsbeleg waehrend Vorbereitung geaendert.'}}
$plan=@{control=@{schema=1;state='prepared-offline-not-authorized';sessionPlanId=$case4.sessionPlanId;caseRunId=$case4.caseRunId;projectPath=$config.projectPath;projectMutationAttempted=$false;automaticApplyAllowed=$false;requiresFreshSnapshot=$true;requiresExplicitLiveStart=$true;remoteVerified=$false;gatePassed=$false};data=@{baselineSnapshot=$baseline;baselineSha256=(Hash-G4File $baseline);recoveredSnapshot=$actual;recoveredSha256=(Hash-G4File $actual);originalJournalSha256=(Hash-G4File $journalPath);webEvidenceSha256=(Hash-G4File (Join-Path $runtime 'g4-cases\case-4\web-readback-user.json'));correction=@{referenceId=$id;field='CustomField2';expectedCurrent=$marker.InnerText;proposedValue=$old.InnerText};otherMetadataEqual=$true;cause='unresolved';mustNotReplayOriginalRequest=$true;mustNotUndoPreparedCase4Journal=$true;nextVerification='Fresh SDK snapshot and independent Web readback, before any further fault. No automatic execution.'}}
Write-G4State $output $plan
[pscustomobject]@{state=$plan.control.state;file=$output;projectMutationAttempted=$false;automaticApplyAllowed=$false;requiresFreshSnapshot=$true;requiresExplicitLiveStart=$true;otherMetadataEqual=$true;gatePassed=$false}
