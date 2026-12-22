[CmdletBinding()]
param([switch]$ConfirmSyntheticWriteTest)
$ErrorActionPreference='Stop'
if(!$ConfirmSyntheticWriteTest){throw 'Nur fuer den bewussten Feldtest im lokalen Synthetic. -ConfirmSyntheticWriteTest erforderlich.'}
$b=Join-Path $PSScriptRoot 'Bruecke.ps1'
& {
 $ErrorActionPreference='Stop'; $binding=@{session=$null}
 function Checked([string]$op,[hashtable]$parameters=@{}) {
  $r=[xml](& $b $op @parameters)
  if($r.DocumentElement.get_Name() -cne 'result' -or $r.result.ok -cne 'true'){throw 'Abbruch: Antwort pruefen, nicht wiederholen.'}
  if($binding.session -and $r.result.session -cne $binding.session){throw 'Sitzung gewechselt: Projekt pruefen, nicht wiederholen.'}
  $binding.session=[string]$r.result.session; return ,$r
 }
 $s=Checked status
 if($s.result.name -cne 'Synthetic' -or $s.result.type -cne 'DesktopSQLite' -or $s.result.writes -ine 'true' -or $s.result.dirty -ine 'false'){throw 'Nur gespeichertes Synthetic mit aktivierter Checkbox testen.'}
 $page=Checked list @{Limit=1}; $refs=@($page.result.SelectNodes('reference'))
 if($refs.Count -ne 1){throw 'Kein einzelner Testtitel vorhanden.'}
 $id=$refs[0].GetAttribute('id'); $old=Checked get-field @{Id=$id;Field='Title'}
 if($old.result.GetAttribute('encoding')){throw 'Kodierten Feldwert nicht als Klartext schreiben.'}
 $expected=[string]$old.result.InnerText; $value=$expected+' [Brueckentest]'
 $f=Join-Path (Split-Path $b) ('Test-'+[guid]::NewGuid().ToString('N')+'.json')
 $json=ConvertTo-Json -InputObject @(@{id=$id;field='Title';expected=$expected;value=$value})
 $fs=[IO.File]::Open($f,[IO.FileMode]::CreateNew)
 try{$bytes=[Text.UTF8Encoding]::new($false,$true).GetBytes($json);$fs.Write($bytes,0,$bytes.Length)}finally{$fs.Dispose()}
 $a=Checked apply-batch @{ChangesFile=$f}; 'Feldauftrag: '+$a.result.requestId
 $read=Checked get-field @{Id=$id;Field='Title'}
 if($read.result.InnerText -cne $value){throw 'Neuwert weicht ab. Zustand pruefen, stoppen.'}
 $null=Checked save; $null=Checked undo @{UndoRequestId=[string]$a.result.requestId}
 $null=Checked save; $read=Checked get-field @{Id=$id;Field='Title'}
 if($read.result.InnerText -cne $expected){throw 'Ruecknahme weicht ab. Zustand pruefen, stoppen.'}
 'PASS: Title gelesen, geaendert, gespeichert, zurueckgenommen, gespeichert und erneut geprueft.'
}
