[CmdletBinding()]
param([switch]$ConfirmSyntheticCategoryTest)
$ErrorActionPreference='Stop'
if(!$ConfirmSyntheticCategoryTest){throw 'Nur bewusst im Synthetic-Testprojekt ausfuehren.'}
$b=Join-Path $PSScriptRoot 'Bruecke.ps1'
$script:categoryTestSession=$null
function Checked([string]$op,[hashtable]$parameters=@{}) {
 $r=[xml](& $b $op @parameters)
 if($r.DocumentElement.get_Name() -cne 'result' -or $r.result.ok -cne 'true'){throw 'Abbruch: Antwort pruefen, nicht erneut ausfuehren.'}
 if($script:categoryTestSession -and $r.result.session -cne $script:categoryTestSession){throw 'Sitzungswechsel: stoppen.'}
 $script:categoryTestSession=[string]$r.result.session
 return ,$r
}
function ReadSnapshot {
 $response=Checked snapshot
 $d=New-Object Xml.XmlDocument
 $d.XmlResolver=$null
 $d.Load([string]$response.result.file)
 return ,$d
}
function CategoryIds($snapshot,[string]$id) {
 $rows=@($snapshot.SelectNodes('/CitaviExchangeData/ReferenceCategories/OnetoN') | Where-Object {$_.InnerText.StartsWith($id+';',[StringComparison]::Ordinal)})
 if($rows.Count -gt 1){throw 'Mehrdeutige Kategorieverknuepfung.'}
 if(!$rows.Count){return ''}
 return ($rows[0].InnerText.Substring($id.Length+1).TrimEnd(';').Split(';',[StringSplitOptions]::RemoveEmptyEntries) -join ',')
}
$s=Checked status
if($s.result.name -cne 'Synthetic' -or $s.result.type -cne 'DesktopSQLite' -or $s.result.writes -ine 'true' -or $s.result.dirty -ine 'false'){throw 'Nur gespeichertes lokales Synthetic mit Schreibfreigabe testen.'}
$before=ReadSnapshot
$page=Checked list @{Limit=1}
$reference=$page.result.SelectSingleNode('reference')
if(!$reference){throw 'Kein Testtitel.'}
$id=$reference.GetAttribute('id'); $title=$reference.InnerText
$old=CategoryIds $before $id
$stamp=[guid]::NewGuid().ToString('N')
$paths=Join-Path $PSScriptRoot ('Kategoriepfad-'+$stamp+'.xml')
$assignments=Join-Path $PSScriptRoot ('Zuordnung-'+$stamp+'.xml')
$plan=New-Object Xml.XmlDocument
$plan.LoadXml('<paths><path key="test"><segment>AP-09 Abnahme</segment><segment>§ 1 Kategorientest</segment></path></paths>')
$plan.Save($paths)
$created=Checked create-category-paths @{CategoryCommandFile=$paths}
$target=$created.result.SelectSingleNode('path[@key="test"]').GetAttribute('id')
if(!$target){throw 'Zielkategorie fehlt.'}
$plan=New-Object Xml.XmlDocument
$plan.LoadXml('<assignments><assignment><category /></assignment></assignments>')
$row=$plan.DocumentElement.FirstChild
$row.SetAttribute('id',$id); $row.SetAttribute('title',$title); $row.SetAttribute('expectedCategories',$old)
$row.FirstChild.SetAttribute('id',$target)
$plan.Save($assignments)
$assigned=Checked assign-categories @{CategoryCommandFile=$assignments}
$null=Checked save
$after=ReadSnapshot
$expected=@($old.Split(',',[StringSplitOptions]::RemoveEmptyEntries))+$target
$expected=@($expected | Sort-Object -Unique)
$actual=@((CategoryIds $after $id).Split(',',[StringSplitOptions]::RemoveEmptyEntries) | Sort-Object -Unique)
if(@(Compare-Object $expected $actual).Count){throw 'Kategoriezuordnung weicht ab: stoppen, nicht wiederholen.'}
$afterRef=$after.SelectSingleNode('/CitaviExchangeData/References/Reference[@id="'+$id+'"]')
if(!$afterRef -or [string]$afterRef.Title -cne $title -or $before.SelectNodes('/CitaviExchangeData/References/Reference').Count -ne $after.SelectNodes('/CitaviExchangeData/References/Reference').Count){throw 'Titelbestand weicht ab: stoppen.'}
'Pfadauftrag: '+$created.result.requestId
'Zuordnungsauftrag: '+$assigned.result.requestId
'PASS: Kategoriepfad erstellt, Testtitel zugeordnet, bestehende Zuordnungen erhalten, gespeichert und per Snapshot geprueft.'
