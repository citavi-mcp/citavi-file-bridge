# Handbuch und frühere Versionen

> **Inoffizielle Erweiterung** · Citavi Bridge ist ein unabhängiges Projekt ohne Partnerschaft, offizielle Unterstützung oder Empfehlung durch Lumivero, den Hersteller von Citavi.

## Aktueller Stand 1.1.0

Öffne dein Projekt in Citavi 7.5 für Windows und wähle **Extras → Citavi Bridge verbinden…**. Prüfe Projektnamen, Modus und Lesetest im [Brückenfenster](README.md#zugriff-in-citavi-steuern). Bei einer neuen Verbindung sind PDF-Inhalte und Schreiben zunächst gesperrt.

[Einrichten oder aktualisieren](https://github.com/citavi-mcp/citavi-bridge-mcp/blob/main/docs/KI-EINRICHTUNG.md) · [Alle 86 Werkzeuge](https://github.com/citavi-mcp/citavi-bridge-mcp/blob/main/docs/WERKZEUGE.md) · [Aktuelle Pakete](https://github.com/citavi-mcp/citavi-bridge-mcp/releases/latest)

Beim Neustart zählt die Zuordnung eines Beitrags zu seinem Elternwerk. Die Reihenfolge der Beiträge und der Titel in Importgruppen ist unerheblich. Bei Personenrollen, Verlagen, Schlagwörtern und Kategorien bleibt die Reihenfolge geschützt. Bei einer Änderung zeigt der Vergleich die betroffene ID mit dem vorherigen und dem neuen Stand.

Die folgenden Abschnitte dokumentieren frühere Versionen.

## Version 0.9.0

### Vergleich und Speichern

Die Brücke vergleicht die Zuordnungszeilen eines Citavi-Exports anhand der ersten ID. Die Reihenfolge **innerhalb** einer Zeile bleibt verbindlich, etwa bei mehreren Autorinnen und Autoren. Hätte allein die Exportreihenfolge den Vergleich abgebrochen, meldet der vollständig geprüfte Plan `plan-target-verified-save-required`. Dann `save_project` mit demselben Plan-Hash aufrufen. Der neue Status ist keine Speicherbestätigung. Eine unvollständige Prüfung, fremde Änderungen und ungeklärte frühere Versuche bleiben gesperrt.

### Personen und Anhänge

- Mit `prepare_create_person(first_name, last_name)` eine einzelne Person planen. Nach Apply und Save die `created_person_id` für die gewünschte Rolle verwenden. Gleiche Namen werden abgewiesen. `undo-persons` prüft den ursprünglichen Beleg und schützt veränderte oder inzwischen verknüpfte Personen.
- Mit `prepare_attach_epub(reference_type, existing_id, epub_path, epub_sha256, notes)` ein EPUB aus dem Importordner an einen vorhandenen Titel anhängen. Die Notiz ist optional. Die Prüfung umfasst die ZIP-Struktur, die EPUB-Kennung und die Paketdateien. ZIP64 wird nicht unterstützt.
- Die Brücke übergibt PDF und EPUB unter dem ursprünglichen Dateinamen an Citavi. Bei lokalen Namenskollisionen bleibt eine vorhandene Datei geschützt. `data.attachment` enthält `source_bytes`, `citavi_bytes` und `size_warning`. Bei mindestens 20 % Abweichung oder fehlender Messung erscheint ein Hinweis. Gemessen wird im lokalen SDK-Cache direkt nach dem Upload. Spätere Änderungen in der Cloud und die Bildauflösung lassen sich daraus nicht ablesen.

### Aufbewahrung

Beim nächsten Start prüft die Brücke geschlossene Sitzungen desselben Projekts. Nach 48 Stunden entfernt sie nur erkannte XML-Exporte von Snapshots und Checkpoints einschließlich der Vorher- und Nachherstände beim Speichern. Die Frist gilt ab Sitzungsende und für jede einzelne Datei. Für 0.7.x und 0.8.x dient die letzte Änderung des geschlossenen Manifests als Zeitgrenze. Offene Aufträge, ungeklärte Versuche und aktuelle Planverweise verhindern das Aufräumen. Journale, Schreibpläne, Archive und Sicherheitsbelege bleiben erhalten. Wer einen Export dauerhaft braucht, kopiert ihn vor Ablauf der Frist aus dem Sitzungsordner.

## Version 0.8.0

- `change-reference-type` ändert den Dokumententyp eines vorhandenen Titels. Die Titel-ID bleibt erhalten. Der Plan enthält die ausgefüllten Felder außerhalb der SDK-Kernfelder des Zieltyps. Personenrollen und Elternwerk lassen sich im selben Plan ändern.
- Nur elf geprüfte Typwechsel sind zulässig. Einzel- und Sammelpläne bis 25 Titel unterstützen `undo-relations`. Kombinierte Pläne mit Feldänderungen nutzen `undo-composite`. Die konfigurierten Obergrenzen gelten zusätzlich.
- Beim Anhängen oder Lösen eines Beitrags kann Citavi am Elternwerk `ModifiedOn` und `ModifiedBy` aktualisieren. Beim Typwechsel, beim Undo und bei der Prüfung einer Rücknahme akzeptiert die Brücke nur diese beiden Änderungen an den im Relationsplan erfassten Elternwerken. Die Inhalte der Elternwerke bleiben geschützt.
- Vorhandene Titel aller 35 SDK-Typen akzeptieren PDFs nach Prüfung der ID und des Typs. Die Zulassung für neu anzulegende Titel bleibt unverändert.
- Beim Ändern von Werktitel oder Jahr darf Citavi den Änderungszeitpunkt und geprüfte automatische Kurztitel direkt zugehöriger Beiträge nachführen. Ein geändertes Sortierdatum muss vor und nach der Änderung zum Elternwerk passen, auch bei ausgefülltem `Year`. Bei Kommentarbeiträgen hat ein eigenes `Date` Vorrang. Ungeplante Inhaltsänderungen führen zum Abbruch.
- Beim Typwechsel muss `CitationKey` unverändert bleiben. Erzeugt Citavi dabei automatisch einen anderen BibTeX-Schlüssel, bricht die Prüfung ab. Vor einem weiteren Schreibversuch den tatsächlichen Stand vergleichen.
- Die Brücke prüft und bindet das Feldjournal vor dem vollständigen Vergleich eines kombinierten Plans. Bei Abbruch meldet sie den Stand jedes Schritts. Ein erfolgreicher Rollback setzt die geprüfte Wiederherstellung des Ausgangsstands voraus.

## Version 0.7.2

- Jede neue Sitzung erhält einen eigenen Taktgeber. Er stellt höchstens einen Auftrag zur Abfrage auf den UI-Thread. Der Zugriff auf Citavi bleibt dort. Der MCP-Adapter prüft vor der Bereitschaftsmeldung einen vollständigen Statusabruf.
- An vorhandene Hochschulschriften (`Thesis`) lassen sich PDFs mit geprüfter Ziel-ID und Prüfsumme anhängen. Der Import neuer Hochschulschriften bleibt gesperrt.
- Bei Änderungen von Jahr oder Auflage eines Elternwerks prüft die Brücke auch die abgeleiteten Werte der direkt verknüpften Beiträge. Das geerbte Sortierdatum muss zum Elternwerk passen. Ein automatisch erzeugter Kurztitel muss dem von Citavi berechneten Wert entsprechen. Manuelle Kurztitel bleiben geschützt.

Ein C#-Makro in Citavi 7 und ein PowerShell-Client tauschen gebundene XML-Dateien aus. Die Brücke funktioniert eigenständig unter Windows: ohne zusätzliche Chat-App oder Laufzeit für den Dateiclient. Die optionalen Analysewerkzeuge für Dubletten und Word verwenden Python.

**Lizenz:** Dieses Projekt steht unter der **MIT-Lizenz** ([LICENSE](LICENSE)). Übernommene/angepasste Citavi-SDK- und PDFTron-Bausteine sind unter [NOTICE.md](NOTICE.md) ausgewiesen.

**Stand (02.12.2026):** Der Git-Tag `bruecke-9.3` bleibt der live abgenommene eigenständige Fallback; `bruecke-10.0-rc26` ist der letzte 10.0-Stand (Tor G5 / AP-C7 bestanden). Der aktuelle Quellbaum ist **10.1-rc15** und schließt den P1-Befund aus dem Nachreview zu `10.1-rc14` (`9449d06`): `VerifySqliteArchiveContent` (`src/WritePlans.cs`) vergleicht den gespeicherten SQLite-Schlüssel in `ProjectUserSettings` nun ohne `.Trim()` und exakt (`StringComparison.Ordinal`) gegen `<aktuelle-Windows-SID>_ProjectUserSettings_CitationStyleId_1`; Schlüssel mit führenden oder nachgestellten Leerzeichen sowie fremde Benutzer-SIDs werden vor jedem nativen Schreibaufruf abgewiesen (`0` native Aufrufe). Die 15/15-Live-Abdeckung der neuen 10.1-Operationsnamen ist kumulativ über RC11 (13 Apply-/Save-Paare für 11 Operationsnamen) und getaggtes RC13 (6 Apply-/Save-Paare für 6 Operationsnamen, 2 Überschneidungen) belegt. [Teststand](docs/TESTERGEBNISSE.md).

Version `10.1-rc15` (auf Basis `10.1-rc14` / `10.1-rc13` / `10.1-rc12` / `10.1-rc11` / `10.1-rc10` / `10.1-rc9` / `10.1-rc8` / `10.1-rc7` / `10.1-rc6` / `10.1-rc5` / `10.1-rc4` / `10.1-rc3` / `10.1-rc2` / `10.1-rc1` gegenüber `10.0-rc26`):
- **Anhangs-Auflistung & Export (`list-attachments`, `export-attachment`):** unterscheidet exakt `cloud` (`AttachmentRemote`), `url` (`RemoteUri`), `local` (`AttachmentFile`) und `linked`; löst für ungecachte Cloud-Anhänge optional `LinkedResource.CacheAsync` mit `IsDirty`-Prüfung aus und liefert atomare lokale Kopie + SHA-256 (`remoteVerified=false`).
- **PDF-Textextraktion & -Suche direkt über Citavis `PDFNet.dll` (`pdf-extract-text`, `pdf-search-text`):** Seitenbereich begrenzt (max. 25 Seiten / 500k Zeichen), inkl. `GetPageLabel`-Seitenlabels und PDFTron-Quads.
- **SDK-Diagnose direkt in der Brücke (`describe-type`, `find-members`, `inspect-object`)** sowie exakte Citavi-Produktversion (`citaviVersion`, z. B. `7.5.0.3`) in `status`.
- **Erweiterte Lesebefehle:** `list-categories-tree`, `list-knowledge-items`, `list-organizer`, `list-project-entities` (Personen, Zeitschriften, Verlage, Reihen, Gruppen, Schlagwörter, Aufgaben, gespeicherte Suchen, Querverweise), `get-citation-style` (prüft Citavi 7 Custom-Styles-Ordner), `find-citavi-duplicates`, `lookup-identifier` (mit Nach-Prüfung gegen gefundene DOI/ISBN und Seiteneffekt-Wächter) und `export-ris`.
- **Geplante Schreibbefehle für Wissen, PDF-Markierungen & Organisation (alle über Plan/Altwert/Journal/Archiv-Gate, ohne Löschbefehl):** `create-knowledge-item` (Zitate & Gedanken mit erzwungenem `CoreStatementUpdateType = Manual`, optionaler verknüpfter PDF-Markierung und Dublettenschutz), `update-knowledge-item`, `add-pdf-highlight` (`Annotation` + `Quad` + `EntityLink.PdfKnowledgeItemIndication`), `undo-knowledge`, `reorder-categories` (nur innerhalb desselben Elternknotens, niemals `Category.Merge`), `reorder-organizer`, `add-subheading`, `set-citation-style`, `assign-groups`, `assign-keywords`, `add-reference-link`, `add-task`, `update-task`, `add-saved-search` und `undo-organize`.

Version `10.0-rc26` (weiterhin vollständig enthalten):
- acht zusätzliche freigegebene Skalarfelder,
- drei geplante Personenbefehle (`rename-person`, `replace-reference-persons`, `merge-persons`) samt eigener Rücknahme (`undo-persons`),
- geplante Relationsbefehle (`merge-periodicals`, `set-reference-periodical`, `set-parent-reference`, `convert-commentary`) samt eigener Rücknahme (`undo-relations`),
- ein 4-Phasen-Write-Ahead-Log (WAL) mit SHA-256-gepinnten `precommit`/`postcommit`-Belegen, `saveBeforeChangeset`-Bindung und absturzsicherem Rollforward für asynchrone Citavi-Cloud-Save-Commits,
- das archivgeprüfte `rebaseline-write-state` zum ausdrücklichen Neuabgleich nach manueller Citavi-Arbeit oder einem abgebrochenen Nicht-Import-Lauf (bei gesetzter `PermanentSaveBlocked`-Dauersperre weiterhin dauerhaft abgewiesen),
- die dauerhafte Cloud-Speichersperre nach Upload-Unklarheit über Makro-/Prozess-/Laufzeitwechsel hinweg sowie den Original-Schreibmodus (`CloudOriginalWrites`), der eine ausdrücklich unterzeichnete Freigabedatei (`FREIGABE-ORIGINAL.json`) und ein geprüftes Projektarchiv (< 24 h) verlangt.

Ein SDK-Snapshotvergleich ersetzt keine Serverprüfung und repariert Citavis Wiederherstellung nicht.

## Funktionen und Grenzen

- Status, paginierte Titelliste, einzelne freigegebene Felder und XML-Snapshot lesen.
- Auf lokalen Projektkopien Felder mit Altwertprüfung ändern, Kategorien anlegen/zuordnen/umbenennen und neue Titel mit lokalen PDF-Anhängen importieren.
- Journale, `undo` und feldbezogener Restore erlauben kontrollierte Rücknahmen. Sie ersetzen weder eine Transaktion noch ein vollständiges Projektarchiv.
- Cloud-Lesen bezieht sich auf den Citavi-SDK-Cache (`remoteVerified=false`). Der explizite Cloud-Testschreibmodus bleibt auf bestätigte Projekte mit Präfix `CitaviBridgeTest-` beschränkt.
- Im Cloud-Schreibmodus (Testmodus und `CloudOriginalWrites`) laufen alle Schreibvorgänge ausschließlich über unveränderliche, SHA-256-gebundene Plan-Dateien mit Altwertprüfung, geprüftem Projektarchiv (< 24 h, inkl. Anhänge und passender Titelzahl), Obergrenzen, automatischer Rücksetzung der Schreib-Checkbox und eigener Rücknahme. `import-record` nutzt denselben Metadaten-/Dubletten-/Elternwerk-Kern wie lokal und lädt PDF-Anhänge über den eingebundenen SDK-Upload hoch.
- Kein Löschbefehl, keine automatische Sicherung/Wiederherstellung, kein automatisches Wiederholen unbekannter Aufträge.
- Bekannte Einschränkung in `10.0-rc26`: `VerifyCheckpointDiff` vergleicht `<ReferenceAuthors>`-`OnetoN`-Einträge reihenfolgesensitiv; sortiert Citavi unveränderte Autorenzeilen beim XML-Export nach `convert-commentary` um, kann ein Fehlalarm auftreten (ohne Datenverlust; siehe [Fehler und Grenzen](docs/FEHLER_UND_GRENZEN.md)).

**Das Makrofenster ist modal:** Solange es offen ist, ist die normale Citavi-Bedienung gesperrt. Für manuelle Änderungen das Fenster schließen, in Citavi arbeiten und anschließend das Makro neu starten. Brückenmakro und anderes Zugriffsmakro niemals gleichzeitig am selben Projekt verwenden. Die Schreib-Checkbox startet ausgeschaltet; CloudReadOnly lässt sie gesperrt.

## Einrichtung für eine lokale Projektkopie

Für den live abgenommenen Fallback die Quellen und Anleitung aus dem Git-Tag `bruecke-9.3` verwenden. Die folgenden Quellbefehle dokumentieren die Einrichtung; der aktuelle Entwicklungsbaum ist keine Aufforderung, bestehende Laufzeiten zu ersetzen.

Voraussetzungen: Citavi 7 mit passender SDK-Installation, Windows PowerShell 5.1 und eine vorhandene lokale `.ctv6`-Projektkopie. Keine Citavi-Binärdateien werden mitgeliefert.

Im Repository ausführen, mit eigenen absoluten Pfaden:

```powershell
.\scripts\Initialize-Bridge.ps1 -ProjectPath 'C:\CitaviTests\Synthetic.ctv6' -ProjectName 'Synthetic' -RuntimeDirectory 'C:\CitaviTests\Laufzeit' -ConfirmLocalTestCopy
```

Das erzeugt Makro, unveränderten Dateiclient, Restore-Client, Kurzbefehl `Bruecke.ps1` und private Einstellungen. Alle Ausgaben werden vorab auf Konflikte geprüft. Laufzeiten gehören außerhalb des Repositorys; vorhandene abweichende Dateien werden nicht überschrieben. `bridge-data` darf höchstens 130 UTF-16-Codeeinheiten lang sein. Laufzeiten nach einem Pfadwechsel neu erzeugen, nicht verschieben.

Nur für Projektname `Synthetic` und Dateiname `Synthetic.ctv6` wird außerdem
der vorbereitete Feldtest `Schreibtest.ps1` abgelegt. Nach bewusster Aktivierung
der Schreib-Checkbox kann der Nutzer ihn mit `-ConfirmSyntheticWriteTest`
starten. Er liest den Altwert frisch, prüft eine Title-Änderung samt Speichern
und Rücknahme und hält bei jeder Abweichung an. Ein bestätigtes synthetisches
Testprojekt und ein vorbereiteter Test sind keine Freigabe für Originaldaten.

Die Projektkopie selbst öffnen, mit **Alt+F11** den Citavi-Makroeditor aufrufen, die erzeugte `CitaviBridge.cs` laden und ausführen. Projekt, Titelzahl und fehlende Schreibfreigabe im Fenster kontrollieren.

## Kurzbefehl

In Windows PowerShell 5.1:

```powershell
& 'C:\CitaviTests\Laufzeit\Bruecke.ps1' status
& 'C:\CitaviTests\Laufzeit\Bruecke.ps1' list -Offset 0 -Limit 20
& 'C:\CitaviTests\Laufzeit\Bruecke.ps1' get-field -Id '<Titel-ID aus list>' -Field Title
& 'C:\CitaviTests\Laufzeit\Bruecke.ps1' snapshot
```

Der Kurzbefehl liest ausschließlich die Sitzungsdatei seiner eingerichteten Laufzeit. Er prüft Projektidentität, offenen Zustand, Sitzungs-/Prozessbindung und Prozessstart, bevor er den bestehenden Client mit explizitem SessionToken und ProjectKey aufruft. Geschlossene, tote oder widersprüchliche Sitzungen werden mit deutscher Anleitung abgewiesen. Sämtliche Schutzprüfungen im Dateiclient bleiben erhalten. Er versucht keinen Auftrag erneut.

Weitere vorhandene Operationen:

| Aufruf | Eingabe |
| --- | --- |
| `apply-batch -ChangesFile <UTF8-JSON>` | 1–100 erlaubte Felder mit `id`, `field`, `expected`, `value` |
| `undo -UndoRequestId <ID>` | angewendeter Auftrag derselben Sitzung |
| `restore -OriginalSessionToken <Sitzung> -OriginalRequestId <ID>` | geprüftes Feldjournal einer vorherigen Sitzung; Projekt-Key muss weiter passen |
| `save` | ausdrückliches Speichern über die Brücke |
| `import-record -RecordFile <XML>` | geprüfte Metadaten/Importquelle, nur unterstützter Modus |
| `create-category-paths`, `assign-categories`, `rename-categories` | jeweils `-CategoryCommandFile <XML>` |
| `plan` / `anwenden` (`C5-Plan.ps1`) | zweistufiger, SHA-256-gebundener Schreibplan mit Archivbeleg (< 24 h) für Feld-, Personen-, Relations-, Kategorie- und Importaufträge im Cloud-Schreibmodus |
| `rename-person`, `replace-reference-persons`, `merge-persons`, `undo-persons` | geplante Personenbearbeitung (ohne Löschen) inkl. sitzungsübergreifender Rücknahme |
| `merge-periodicals`, `set-reference-periodical`, `set-parent-reference`, `convert-commentary`, `undo-relations` | geplante Zeitschriften-, Elternwerk- und Kommentar-Typumstellung (ohne Löschen) inkl. sitzungsübergreifender Rücknahme |
| `rebaseline-write-state` | archivgeprüfter Neuabgleich der Cloud-Schreibbasis nach manueller Citavi-Arbeit oder Nicht-Import-Abbruch (bei Dauersperre gesperrt) |

Schreiboperationen erfordern die manuell aktivierte Checkbox und alle bestehenden Modus-/Projektprüfungen. Bei Altwertkonflikt oder unbekanntem Ausgang zuerst Antwort/Journal und echten Projektzustand prüfen. Fehlendes `save` beweist keine Nichtpersistenz. Nach einem vollständigen Citavi-Neustart kann der Projekt-Key wechseln; Restore bleibt dann absichtlich gesperrt.

Der Snapshot enthält XML-Daten, keine PDF-Bytes. Für Wiederherstellung wird ein vollständiges Projektarchiv benötigt; die Brücke erstellt und erprobt es nicht automatisch.

Neu erzeugte Laufzeiten enthalten außerdem `Lesetest.ps1`,
`Snapshot-vergleichen.ps1`, `Sicherung-pruefen.ps1` und
`Word-Rueckweg-pruefen.ps1`. Bestätigte
Cloud-Testschreib-Laufzeiten erhalten `Matrix-befuellen.ps1` für die einmalige
synthetische 50-Titel-Matrix und `Importtest.ps1` für die anschließenden
Import-, Elternwerk- und Dublettenfälle.
`Server-Test-vorbereiten.ps1` stellt anschließend nur die Eingaben und die
noch unbestätigten Erwartungen für die unabhängige Citavi-Web-Rücklese bereit.
Die Helfer bündeln die vorgesehenen Prüfungen. Sie starten Citavi nicht
selbst und geben keine Originaltore frei.
[Ablauf und Grenzen](docs/CLOUD_PROTOTYP.md#gebündelte-prüfungen-für-die-live-abnahme).

## Unbekannte Upload-Ausgänge prüfen

Der Client wartet höchstens 120 Sekunden (`-TimeoutSeconds 120`). Ein bereits
übernommener Upload kann im Makro darüber hinaus weiterlaufen. Das ist keine
Wiederholung; ein Timeout darf nie automatisch einen zweiten Auftrag auslösen.
Zum Lesen der vorhandenen Belege liegt in neu erzeugten Laufzeiten:

```powershell
& 'C:\CitaviTests\Laufzeit\Pruefe-Auftrag.ps1' -SessionToken '<32-stellige Sitzung aus der Meldung>' -RequestId '<32-stellige Auftrags-ID>'
```

Der Prüfer sendet nichts, funktioniert auch für eine geschlossene Sitzung und
trennt `control` von fremden Fehlermeldungen unter `data`. Ohne abschließende
Antwort bleibt der Zustand `pending-or-unknown`; `retryAllowed=false` und
`remoteVerified=false` bleiben ausdrücklich sichtbar. Die rootgebundenen
Journale verhindern auch einen erneuten PDF-Upload, wenn ein früherer Versuch
für denselben Titel/Hash noch nicht unabhängig geklärt ist. Nach Beginn eines
SDK-Uploads wird bei Fehlern nichts automatisch gelöscht; Journal und echte
Cloud-Daten prüfen. Ein Feld-Undo entfernt keine importierten Titel/PDFs.

## Tests und Privatdaten

```powershell
powershell.exe -NoProfile -File .\scripts\Test-Bridge.ps1 -Parallel -TestRoot 'C:\CitaviTests\NeuerTestlauf'
python -B -m unittest discover -s .\tests -p 'test_*.py'
python -B .\tools\pruefe_privatdaten.py --private-terms-file 'C:\CitaviPrivat\suchbegriffe.json'
```

`-Parallel` verteilt die Offline-Suiten auf einen Prozess je logischem Prozessorkern, höchstens 16. Mit `-MaxWorkers 3` lässt sich die Auslastung begrenzen. `-Verbose` zeigt im Parallellauf die Dauer jeder Suite und jeder Gruppe von `C5PlanTests`. Ohne `-Parallel` laufen die gleichen Prüfungen nacheinander.

Im Vergleichslauf bestanden alle 3.922 Prüfungen in 3:49 Minuten parallel und 17:09 Minuten seriell. [Laufzeitmessung und C5-Vergleich](docs/TESTERGEBNISSE.md#laufzeit-der-offline-prüfungen-am-30112026)

Für den Gesamtlauf muss der Testordner neu, kurz und außerhalb des Repositorys sein. Ohne `-TestRoot` verwendet der Gesamtlauf einen neuen Ordner im Windows-Temp-Verzeichnis. Private Suchbegriffe sind eine optionale UTF-8-JSON-Liste außerhalb des Repositorys; ohne die Datei läuft die allgemeine Prüfung auf Benutzerpfade und verbotene Datenarten. Projekte, PDFs, Word-Dateien, Sitzungen und Journale nicht committen. Technische Änderungen mit passendem Regressionstest und geprüftem Ausgang dokumentieren.

## Technische Dokumentation

`tools/pruefe_ablage.py` kontrolliert die Arbeitsablage rein lesend:
tägliche Einstiege höchstens zwei Ordner tief, keine losen Alt-Versionsbäume,
keine toten lokalen Links in den aktuellen Anleitungen und `bridge-data`
höchstens 130 Zeichen. Quellcode, geschützte Projektordner und interne
Protokoll-/Datentrees werden nicht umgebaut. Beispiel mit eigenen Namen:

```powershell
python -B .\tools\pruefe_ablage.py --root 'C:\CitaviTests\Workspace' --keep-directory 'ProtectedCopy' --keep-file 'Working.docx'
```

Der Prüfer verändert und löscht nichts. Genehmigte historische Prototypen
können als verifiziertes lokales ZIP erhalten bleiben; archivierte absolute
Laufzeitpfade sind keine funktionierenden aktuellen Verbindungen.

- [Protokoll](docs/PROTOKOLL.md)
- [Fehler und Grenzen](docs/FEHLER_UND_GRENZEN.md)
- [Cloud-Prototyp](docs/CLOUD_PROTOTYP.md)
- [Dubletten und Ausgaben](docs/DUBLETTEN_UND_AUSGABEN.md)
- [Word-Kapitel](docs/WORD_KAPITEL.md)
- [Teststand](docs/TESTERGEBNISSE.md)

Die MIT-Lizenz und Drittanbieterhinweise stehen in [LICENSE](LICENSE) und [NOTICE.md](NOTICE.md).

### Weiterführende Protokoll- und Testverweise (Stand 10.0-rc26)

- [Protokoll zu Originalmodus, 4-Phasen-WAL, Relationsbefehlen, convert-commentary und rebaseline-write-state](docs/PROTOKOLL.md#stand-100-rc26-originalmodus-4-phasen-wal-relationsbefehle-convert-commentary-und-rebaseline-write-state)
- [C5-Planprotokoll und Schrittsteuerung](docs/PROTOKOLL.md#c5-planstufe-100-test3--ausschließlich-offline-entwicklung)
- [Vollständige Test- und Nachweishistorie bis 10.0-rc26](docs/TESTERGEBNISSE.md)
- Schneller C5-Gesamtlauf (ASCII & Umlaut, parallel): `powershell.exe -NoProfile -File .\scripts\Test-Bridge.ps1 -C5Only -Parallel -TestRoot <neuer-kurzer-Pfad>`
