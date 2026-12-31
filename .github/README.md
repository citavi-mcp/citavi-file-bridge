<p align="center">
  <img src="./citavi-bridge.svg" width="96" height="96" alt="Türkisfarbene Bogenbrücke auf dunkelblauem Grund">
</p>

<h1 align="center">Citavi File Bridge</h1>

> **Unabhängiges Drittprojekt**
>
> Citavi Bridge ist eine inoffizielle Erweiterung für Citavi. Es besteht keine organisatorische oder geschäftliche Partnerschaft mit Lumivero, dem Hersteller von Citavi. Das Projekt wird von Lumivero weder offiziell unterstützt noch empfohlen. Der Name «Citavi» bezeichnet die Software, mit der die Brücke kompatibel ist.

<p align="center">
  Die C#-Komponente von Citavi Bridge für Citavi 7.5 unter Windows.
</p>

<p align="center">
  <a href="https://github.com/citavi-mcp/citavi-bridge-mcp/releases/latest"><strong>Add-on und Makro herunterladen</strong></a> ·
  <a href="https://github.com/citavi-mcp/citavi-bridge-mcp/blob/main/AGENTS.md">Mit KI installieren</a> ·
  <a href="../HANDBUCH.md">Handbuch</a> ·
  <a href="../SECURITY.md">Sicherheit</a> ·
  <a href="#hilfe-und-fehlermeldungen">Hilfe</a>
</p>

**[Version 1.4.2](https://github.com/citavi-mcp/citavi-bridge-mcp/releases/tag/v1.4.2) · Citavi 7.5 für Windows · [Neu in dieser Version](https://github.com/citavi-mcp/citavi-bridge-mcp/blob/main/docs/HISTORIE.md#neu-in-142)**

[Bestehende Verbindung aktualisieren](https://github.com/citavi-mcp/citavi-bridge-mcp/blob/main/docs/KI-EINRICHTUNG.md#update-und-hilfe) · Verwende Add-on oder Makro und Desktop-Erweiterung aus demselben Paket. Frage die KI mit `index_status` nach der Schemaversion. Bei einem älteren Index als Schema 5 aktualisiert `sync_index` die lokale Suche.

## Brücke starten

Die Brücke läuft in Citavi und verbindet genau ein geöffnetes Projekt mit dem [MCP-Adapter](https://github.com/citavi-mcp/citavi-bridge-mcp). Für die Einrichtung brauchst du eines der beiden Startpakete. Beide enthalten die Desktop-Erweiterung in der passenden Version.

- **Add-on** – Wähle nach der Installation **Extras → Citavi Bridge verbinden…**.
- **Ausweichweg Makro** – Öffne den Makro-Editor mit **Alt+F11**, lade das Makro und starte es mit **F5**.

[Schritt für Schritt einrichten](https://github.com/citavi-mcp/citavi-bridge-mcp/blob/main/docs/KI-EINRICHTUNG.md) · [Verfügbare MCP-Werkzeuge](https://github.com/citavi-mcp/citavi-bridge-mcp/blob/main/docs/WERKZEUGE.md)

## Lokales Projekt oder Cloud-Projekt?

Wähle nach der Installation des Add-ons **Extras → Citavi Bridge verbinden…** und bei der ersten Einrichtung **Neues Projekt einrichten**. Eine vorhandene Verbindung startest du mit **Bestehende Verbindung öffnen**. Die Projektauswahl gibt keine Schreibrechte.

Für lokale Projekte auf einem festen Laufwerk gibt es `LocalReadOnly` und `LocalWrites`. Cloud-Projekte verwenden `readonly`, `CloudTestWrites` oder `CloudOriginalWrites`. `LocalWrites` ist **experimentell**: Der Praxistest mit einer echten `.ctv6` steht noch aus, deshalb nur eine Kopie verwenden. Auch in der Cloud für erste Versuche mit Änderungen ein separates Testprojekt verwenden. Das Entwicklungsprofil `LocalTest` bleibt vom MCP-Adapter ausgeschlossen.

Lokale Schreibpläne binden Projektdatei, Namen und Projektschlüssel. Eine aktuelle Sicherung, die Freigabe im Fenster und die Prüfung des Ergebnisses sind erforderlich. Lokale Anhänge werden im Ordner **Citavi Attachments** geprüft. Netzlaufwerke und umgeleitete Projektpfade sind ausgeschlossen. Lokale Projekte ausserhalb synchronisierter Ordner halten. Nur die Sitzung schliessen, wenn keine Änderung mehr auf eine Speicherung wartet.

## So sieht eine erfolgreiche Verbindung aus

Prüfe den Projektnamen oben und die vier grünen Häkchen unten. Im Beispiel ist **Literatur und Recht** verbunden. Die KI kann bereits nach Titeln suchen. **PDF-Inhalte** und **Schreiben** sind aus.

<p align="center">
  <img src="../docs/brueckenfenster.png" alt="Citavi Bridge 1.3.1 im Modus Nur lesen. Der Lesetest ist bestanden, die PDF-Freigabe ist aus und die Schreibfreigabe steht auf Nein.">
</p>

- **PDF-Inhalte** · Wähle bei Bedarf **Freigeben** und danach **Ausschalten**. Die Freigabe umfasst auch Dateiexporte und Sicherungen mit Anhängen. Gespeicherte Zitate, Notizen und frühere Kopien können weiterhin lesbar sein.
- **PDF-Index** · Das zusätzliche Häkchen erlaubt die Suche in bereits indexierten PDF-Texten nach dem Schliessen für höchstens 24 Stunden.
- **Schreibfreigabe** · Sie erlaubt der KI, geprüfte Pläne auszuführen. Bei **Nur lesen** bleibt die Auswahl gesperrt. Eine schreibfähige Verbindung startet mit **Nein**. **Bis zum Speichern** endet beim Speichern oder Neuabgleich. **Ganze Sitzung** gilt längstens bis zum Schliessen. Bei einem Fehler kann die Brücke die Freigabe früher zurücksetzen und nennt den Grund.

## Änderungen einzeln bestätigen, wenn du willst

Mit der Schreibfreigabe führt die KI geprüfte Pläne ohne weitere Rückfrage aus. Änderungen erledigt sie in einem Schritt und nennt danach die alten Feldwerte. Möchtest du jeden Plan zuerst sehen, setze im Brückenfenster das Häkchen **Jede Änderung einzeln bestätigen**. Es ist am Anfang aus, und das Fenster merkt sich deine Wahl.

Ist das Häkchen gesetzt, zeigt das Fenster vor jeder Änderung den ganzen Plan mit alten und neuen Werten. Warnungen stehen zuoberst, etwa wenn ein Feld geleert oder eine Person zusammengeführt wird. **Anwenden** wird erst aktiv, wenn du die Liste bis zum Ende gesehen hast. Mit **Abbrechen**, mit **Esc**, beim Schliessen oder nach zwei Minuten ohne Antwort ändert sich nichts, und die Schreibfreigabe steht wieder auf **Nein**. Mehrere Importe zeigt das Fenster gemeinsam und fragt einmal, höchstens für zehn Titel.

**Immer gefragt** wirst du, bevor ein Anhang gelöscht oder eine Speichersperre aufgehoben wird, und einmal je Sitzung bei einer ungeprüften Citavi-Version.

[Freigaben und Aufbewahrung](../README.md#zugriff-in-citavi-steuern) · [Grenzen des PDF-Schutzes](https://github.com/citavi-mcp/citavi-bridge-mcp/blob/main/docs/ZUGRIFF.md)

## Mit welcher Citavi-Version wurde die Brücke getestet?

Citavi Bridge **1.4.2** wurde mit **Citavi 7.5.0.3 für Windows** entwickelt. Die automatisierten Tests für die lokalen Modi verwenden die Programmierschnittstelle (SDK) dieser Version und eigens erstellte Testdaten. Für andere Citavi-Versionen ist die Kompatibilität nicht bestätigt.

Die Neuerungen von 1.4.2 sind nur mit automatischen Tests geprüft, noch nicht in einem laufenden Citavi. Mit 1.4.1 in Citavi 7.5.0.3 an einem echten Cloud-Projekt erprobt: Verbindung nach dem Update ohne Neustart der Erweiterung aktualisieren, verbinden, Suchindex aufbauen und Stand vergleichen. Die Neuerungen von 1.4.0 sind nur mit automatischen Tests geprüft, noch nicht in einem laufenden Citavi. Version 1.3.1 ist in Citavi 7.5.0.3 mit einem echten Cloud-Projekt im Einsatz erprobt: verbinden, lesen, PDF-Text lesen, sichern sowie Titel, Personen, Reihen und Zeitschriften ändern und speichern. Dort noch nicht erprobt: Änderungen zurücknehmen, PDF anhängen, lokale Projekte, Start über das Makro, der Testmodus und die Nachfrage bei geänderter Python-Umgebung.

**Lokaler Schreibmodus (experimentell)** · Verwende `LocalWrites` nur mit einer Kopie deines Projekts. Im Test für 1.3.1 wurde das Speichern simuliert. Der Praxistest mit einer lokalen Datei (`.ctv6`) steht noch aus. Er umfasst das Speichern, Schliessen, erneute Öffnen und Rückgängigmachen einer Änderung in Citavi.

**In Citavi weiterarbeiten** · Das Hauptfenster bleibt normalerweise gesperrt. Nur das Add-on bietet beim Start mit gedrückter Umschalttaste einen freiwilligen Testmodus. Er ist noch nicht im laufenden Citavi geprüft. Probiere ihn ausschliesslich mit einem Testprojekt aus. [Anleitung zum Testmodus](https://github.com/citavi-mcp/citavi-bridge-mcp/blob/main/docs/KI-EINRICHTUNG.md#optional-im-add-on--in-citavi-weiterarbeiten)

## Entwicklung

Der [Quellstand](../src/core-version.json) dokumentiert die Prüfsummen der acht C#-Module. Das MCP-Repository bindet die Brücke über Tag, Commit und SHA-256 ein.

[Build und Tests](../README.md) · [Protokoll](../docs/PROTOKOLL.md) · [Hinweise für Beiträge](../CONTRIBUTING.md)

### Tests und Fensterbild

In **Windows PowerShell 5.1** im C#-Repository mit installiertem Citavi 7.5 ausführen. Die Tests verwenden synthetische Projekte. Für die parallele Prüfung starten die zeitaufwendigsten Gruppen zuerst.

```powershell
$root = Join-Path $env:TEMP ([guid]::NewGuid().ToString('N').Substring(0,8))
.\scripts\Test-Bridge.ps1 -C5Only -Parallel -TestRoot "$root-p"
```

Mit `-MaxWorkers 3` reduzierst du die Last. Für einen seriellen Lauf lässt du `-Parallel` weg und verwendest einen neuen Testordner.

Das Bild dieser Seite stammt aus dem echten Fenster mit erfundenen Beispieldaten. So erzeugst du nach einem Versionswechsel eine neue Vorschau in einem eigenen PowerShell-Prozess.

```powershell
powershell.exe -NoProfile -File .\tests\BridgeWindow.Tests.ps1 -ScreenshotPath "$env:TEMP\Brueckenfenster.png"
```

Prüfe vor der Übernahme Versionsnummer, Lesbarkeit und ausgeschaltete Freigaben. Übernimm erst danach die PNG-Datei als `docs/brueckenfenster.png` in beide Repositories und aktualisiere die zugehörige SHA-256-Prüfsumme in beiden Datenschutzscans.

## Hilfe und Fehlermeldungen

Melde Probleme mit der Brücke direkt beim Projekt. Wähle [Einrichtung und KI-Verbindung](https://github.com/citavi-mcp/citavi-bridge-mcp/issues) oder [Add-on, Makro und Brückenfenster](https://github.com/citavi-mcp/citavi-file-bridge/issues). Ohne Zugriff auf GitHub kannst du dich an die Person wenden, die dir das Paket gegeben hat.

Nenne die Versionen von Citavi und der Brücke, die Startvariante, den Modus und den Schritt, an dem der Fehler auftritt. Verwende erfundene Beispieldaten. Lass private Pfade, Projektdateien, Protokolle und Chatverläufe weg. Veröffentliche keine Details zu Sicherheitslücken in einem Issue. Dafür gibt es einen [vertraulichen Meldeweg](https://github.com/citavi-mcp/citavi-file-bridge/blob/main/SECURITY.md).

## Entwicklung mit KI-Unterstützung

Ausgangspunkt waren Fragen aus der juristischen Forschung. [@citavi-mcp](https://github.com/citavi-mcp) legt die Anforderungen fest, bewertet die Ergebnisse und entscheidet über die Veröffentlichung.

- **Claude** half, Fehler aus der Arbeit mit Citavi zu beschreiben und die Schritte bis zum Fehler festzuhalten.
- **ChatGPT und Codex** unterstützten die Konzeption, die Programmierung, die automatisierten Tests und die Dokumentation.
- **Neon** prüfte die Änderungen in separaten Prüfläufen, suchte gezielt nach Fehlerfällen und verglich neu gebaute Pakete mit den vorgesehenen Downloads.

## Lizenz und Dank

Citavi File Bridge ist ein unabhängiges Projekt unter der [MIT-Lizenz](../LICENSE). Es enthält angepasste Teile von [ClaudeCitavi v0.4.1](https://github.com/DennisHertell/ClaudeCitavi/tree/v0.4.1), Copyright (c) 2026 Dennis Hertell. [Vollständige Urheberhinweise](../NOTICE.md)
