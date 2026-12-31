# Citavi File Bridge

> **Unabhängiges Drittprojekt**
>
> Citavi Bridge ist eine inoffizielle Erweiterung für Citavi. Es besteht keine organisatorische oder geschäftliche Partnerschaft mit Lumivero, dem Hersteller von Citavi. Das Projekt wird von Lumivero weder offiziell unterstützt noch empfohlen. Der Name «Citavi» bezeichnet die Software, mit der die Brücke kompatibel ist.

**Die Verbindung zu Citavi 7.5 für Windows.** Der C#-Teil läuft in Citavi und nimmt Aufträge für genau ein geöffnetes Projekt entgegen. Er ist in der Add-on- und der Makrovariante von Citavi Bridge enthalten.

[**Zur Installation und den Downloads**](https://github.com/citavi-mcp/citavi-bridge-mcp) · [Werkzeugkatalog](https://github.com/citavi-mcp/citavi-bridge-mcp/blob/main/docs/WERKZEUGE.md) · [Handbuch](HANDBUCH.md) · [Sicherheit](SECURITY.md)

## Optionaler Fenstermodus für das Add-on

In 1.5.0 startet **Extras → Citavi Bridge verbinden…** wie bisher mit gesperrtem Hauptfenster. Wer beim Klick die Umschalttaste hält, kann im Bestätigungsdialog einmalig den Testmodus starten. Probiere das zuerst mit einem entbehrlichen Projekt aus. Beim Schreiben sind die Citavi-Fenster gesperrt. Bestehende Pläne nach manuellen Änderungen verwerfen und neu vorbereiten. Beim Schliessen der Verbindung endet die Auswahl. Das Makro bleibt modal.

## Lokales Projekt oder Cloud-Projekt?

Wähle nach der Installation des Add-ons **Extras → Citavi Bridge verbinden…** und bei der ersten Einrichtung **Neues Projekt einrichten**. Eine vorhandene Verbindung wählst du in der Liste und startest sie mit **Öffnen**. Die Projektauswahl gibt keine Schreibrechte.

Für lokale Projekte auf einem festen Laufwerk gibt es `LocalReadOnly` und `LocalWrites`. Cloud-Projekte verwenden `readonly`, `CloudTestWrites` oder `CloudOriginalWrites`. `LocalWrites` ist **experimentell**: Der Praxistest mit einer echten `.ctv6` steht noch aus, deshalb nur eine Kopie verwenden. Auch in der Cloud für erste Versuche mit Änderungen ein separates Testprojekt verwenden. Das Entwicklungsprofil `LocalTest` bleibt vom MCP-Adapter ausgeschlossen.

Lokale Schreibpläne binden Projektdatei, Namen und Projektschlüssel. Eine aktuelle Sicherung, die Freigabe im Fenster und die Prüfung des Ergebnisses sind erforderlich. Lokale Anhänge werden im Ordner **Citavi Attachments** geprüft. Netzlaufwerke und umgeleitete Projektpfade sind ausgeschlossen. Lokale Projekte ausserhalb synchronisierter Ordner halten. Die Brücke sperrt die von Windows über die OneDrive-Umgebungsvariablen gemeldeten Ordner. Andere synchronisierte Ordner, etwa von Dropbox, Google Drive oder iCloud Drive, erkennt sie nicht zuverlässig. Prüfe den Speicherort vor dem Verbinden selbst. Nur die Sitzung schliessen, wenn keine Änderung mehr auf eine Speicherung wartet.

## Zugriff in Citavi steuern

**Schreibfreigabe** startet immer auf **Nein**. **Bis zum Speichern** gilt für einen geprüften Vorgang bis zum Speichern oder Neuabgleich. **Ganze Sitzung** erlaubt mehrere Vorgänge bis zum Schliessen. Bei einem Fehler kann die Brücke die Freigabe früher zurücksetzen und nennt den Grund. Bei **PDF-Inhalte** kannst du jederzeit zwischen Aufträgen **Freigeben** oder **Ausschalten** wählen. Die zusätzliche Offline-Freigabe bleibt freiwillig und endet nach spätestens 24 Stunden.

Die Schreibfreigabe allein ändert nichts. Die KI bereitet einen geprüften Plan vor und führt ihn dann ohne weitere Rückfrage aus. Änderungen erledigt sie in einem Schritt und nennt danach die alten Feldwerte. Mit dem Häkchen **Jede Änderung einzeln bestätigen** zeigt das Fenster vorher den ganzen Plan mit alten und neuen Werten und wartet auf deinen Klick auf **Anwenden**. Ohne Antwort innert zwei Minuten, mit **Abbrechen** oder mit **Esc** bleibt das Projekt unverändert, und die Schreibfreigabe steht wieder auf **Nein**. Bis zu zehn Importe können gemeinsam erscheinen und brauchen dann nur eine Antwort. Das Häkchen ist am Anfang aus, und das Fenster merkt sich deine Wahl. Vor dem Löschen eines Anhangs, dem Aufheben einer Speichersperre und dem Schreiben mit einer ungeprüften Citavi-Version fragt das Fenster immer.

![Brückenfenster mit einem Beispielprojekt und ausgeschalteter PDF- und Schreibfreigabe](docs/brueckenfenster.png)

Das Fenster zeigt Projekt, Anzahl der Titel und Verbindungsmodus. Bei der MCP-Verbindung erscheint **Verbunden** erst nach dem erfolgreichen Statusauftrag. Die Sitzungsdetails enthalten Projektpfad, Schlüssel und Sitzungskennung. Halte sie privat.

| Freigabe | Wirkung in dieser Sitzung |
| --- | --- |
| PDF-Inhalte freigeben | Erlaubt PDF-Suche, Extraktion, Markierungen, binären Anhangsexport und neue Sicherungen mit Anhängen. Auch in einer Leseverbindung erforderlich. |
| Schreibfreigabe · Bis zum Speichern | Lässt in einer schreibfähigen Verbindung geprüfte Pläne zu und endet nach dem Speichern oder Neuabgleich. Ein angekündigter Stapel von Importen zählt als ein Vorgang. Die Sicherheitsbedingungen für Cloud-Schreibpläne bleiben bestehen. |
| Schreibfreigabe · Ganze Sitzung | Behält die Erlaubnis nach erfolgreichem Speichern bei. Bei Fehlern oder einer Sperre kann sie zurückgesetzt werden. |
| Jede Änderung einzeln bestätigen | Zeigt jeden Plan vor der Ausführung und wartet auf deine Antwort. Nach dem ersten Start aus, danach gilt deine letzte Wahl. |

**Beide Freigaben beginnen ausgeschaltet.** Nur das Fenster kann sie setzen. Das Entfernen der PDF-Freigabe sperrt künftige Zugriffe. Metadaten, bereits erfasste Wissenselemente und zuvor erzeugte Kopien bleiben verfügbar. Die Brücke kontrolliert keinen direkten Dateisystemzugriff eines anderen Programms.

Beim Start können nach 48 Stunden entbehrliche XML-Exporte abgeschlossener Sitzungen entfernt werden. Sichere dauerhaft benötigte Exporte separat. Projektarchive, Journale und Sicherheitsbelege bleiben erhalten.

## Hilfe und Fehlermeldungen

Melde Probleme mit der Brücke direkt beim Projekt. Wähle [Einrichtung und KI-Verbindung](https://github.com/citavi-mcp/citavi-bridge-mcp/issues) oder [Add-on, Makro und Brückenfenster](https://github.com/citavi-mcp/citavi-file-bridge/issues). Ohne Zugriff auf GitHub kannst du dich an die Person wenden, die dir das Paket gegeben hat.

Nenne die Versionen von Citavi und der Brücke, die Startvariante, den Modus und den Schritt, an dem der Fehler auftritt. Verwende erfundene Beispieldaten. Lass private Pfade, Projektdateien, Protokolle und Chatverläufe weg. Veröffentliche keine Details zu Sicherheitslücken in einem Issue. Dafür gibt es einen [vertraulichen Meldeweg](https://github.com/citavi-mcp/citavi-file-bridge/blob/main/SECURITY.md).

## Für Entwicklerinnen und Entwickler

Der Quellstand 1.5.0 verwendet das Planformat `10.1-rc15`. Die acht Quellmodule stehen in [src/core-version.json](src/core-version.json). Das [MCP-Repository](https://github.com/citavi-mcp/citavi-bridge-mcp) bindet die Brücke über Tag, Commit und SHA-256 ein. Es enthält Adapter, Installer, Paketgenerator und Installationsanleitungen.

Für die synthetischen Tests sind eine lokale Citavi-7-Installation und Windows PowerShell 5.1 erforderlich. Verwende einen kurzen, neuen temporären Testpfad.

```powershell
$root = Join-Path $env:TEMP ([guid]::NewGuid().ToString('N').Substring(0,8))
.\tests\Independence.Tests.ps1 -TestDirectory "$root-i"
.\tests\Compilation.Tests.ps1 -TestDirectory "$root-c"
.\scripts\Test-Bridge.ps1 -C5Only -Parallel -TestRoot "$root-p"
```

Weitere Details stehen im [Handbuch](HANDBUCH.md), im [Protokoll](docs/PROTOKOLL.md) und in den [Hinweisen für Beiträge](CONTRIBUTING.md). Ältere Berichte in `docs/` beschreiben ihren jeweiligen Versionsstand.

## Lizenz und Herkunft

[MIT](LICENSE) · [Vollständige Drittanbieterhinweise](NOTICE.md)

Die SDK-Inspektion und Teile der PDF-, Anhangs-, Wissens- und Stilfunktionen beruhen auf [ClaudeCitavi v0.4.1](https://github.com/DennisHertell/ClaudeCitavi/tree/v0.4.1) von **Dennis Hertell**, Copyright (c) 2026 Dennis Hertell, MIT. Die angepassten Module sind in [NOTICE.md](NOTICE.md) aufgeführt. Citavi und dessen Bibliotheken werden separat installiert. Unabhängiges Projekt ohne Herstellerzugehörigkeit.

Die gemeinsame Übergabe steht im zugehörigen MCP-Repository in der Datei docs/UEBERGABE.md.

## Zeitschriften, Dokumententypen und Personen

Zeitschriften lassen sich ohne Titel anlegen oder in Gruppen bis 25 Einträgen bearbeiten. Für die jahrgangsweise Paginierung wähle `Annually`. Die Brücke vergleicht die erwarteten Namen, und die Antwort nennt die betroffenen Titel. Auch bei einer blossen Grossschreibung bleibt die ID erhalten. Beide Richtungen zwischen `JournalArticle` und `UnpublishedWork` sind möglich. Beim Ausblenden der Zeitschrift bleibt ihre Zuordnung erhalten. Ein explizit angegebenes Geschlecht hat Vorrang vor der automatischen Zuordnung. Verwende nur bestätigte Angaben.
