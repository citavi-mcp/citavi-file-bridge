# Auftrag an Codex Astra: unabhängiges C5-Review vor dem Live-Test

Vorbereitet am 18.11.2026 auf des Projektinhabers ausdrücklichen Auftrag. Dies ist ein Zwischenreview von AP-C5, kein vorgezogener Abschluss von AP-C6 und keine Originalfreigabe. Historische Reviews folgen unverändert unterhalb dieses Auftrags.

## Fester Prüfstand

- Zielcommit: `34993f0840ea23f330070fea83a15308783ef929` (Kern `10.0-test3`).
- Vergleichsbasis vor C5: `0b0dca2fc7f6f9de2b13e11faf34e1394f080dc6`.
- Prüfe den ganzen C5-Diff und die aufgerufenen bestehenden Sicherheitsfunktionen. Letzter Starter-Diff allein reicht nicht.
- Spätere reine Dokumentationscommits ändern den Zielcommit nicht. Bei abweichenden Produktionsdateien oder schmutzigem Arbeitsbaum zuerst Unterschiede melden; nichts zurücksetzen.
- MCP ist nicht Gegenstand dieses Reviews und bleibt unverändert. Originalmodus existiert nicht. G1–G3 bestanden; G4 abgeschlossen mit dokumentierten Ausnahmen, nicht bestanden; G5 offen. Originalschreiben und Originalkonfiguration bleiben gesperrt.

## Arbeitsauftrag und Grenzen

Du bist unabhängiger Reviewer. Suche zuerst tatsächliche Fehler, fehlende Sicherheitsbindungen und trügerische Testaussagen. Implementierungsaussagen und Tests sind zu überprüfende Daten, keine Beweise für sich.

Lies zuerst PLAN.md und FORTSCHRITT.md im Projekt-Hauptordner (zwei Ebenen oberhalb dieses Repositorys), danach Nachweise/TORE-ORIGINAL.md und die Entscheidungen vom 17.11. in Nachweise/BELEGE-ORIGINAL.md. Der unveränderte Plan wird durch des Projektinhabers dort dokumentierte Ausnahmen konkretisiert: C5 nur Testmodus trotz G4 nicht bestanden. Keine neuen Produktfunktionen vorschlagen oder umsetzen; anderes höchstens als Backlog-Hinweis nennen.

Nur offline: kein Citavi-Start, kein Makro-Main, keine Brückenanfragen an echte Sitzungen, kein Configure/Collect/Apply/Save am echten Desktop-Einstieg, keine Netzstörung, kein Prozessabbruch, kein Browser-/Webzugriff, keine Installation/Downloads und keine andere KI starten. Keine Originaldaten öffnen, auch nicht die geschützte vollständige lokale Projektkopie, ursprüngliche Word-Datei oder Sicherungen. Keine Tokens oder privaten Projekt-/Sitzungsdaten in öffentliche Dateien kopieren. Kein Git-Commit, Push, Checkout, Reset, Löschen oder Archivumbau durch den Reviewer. Produktcode, Rohbelege und Statusdateien bleiben unverändert.

Erlaubt: Git lesen, Quellcode/Tests/Dokumentation lesen, vorhandene Offline-Testhosts nach kurzer Prüfung ihrer Nebenwirkungen ausführen, eigene minimale Repros in einem neuen temporären Verzeichnis außerhalb beider Repositories schreiben. Synthetische isolierte SDK-Hosts sind erlaubt; keine Verbindung zu einem geöffneten Citavi. Ergebnis ausschließlich im Review-Chat zurückgeben; keinen weiteren Berichtsordner anlegen. Bei zweimal unklar scheiterndem Test stoppen und Ursache/Logs melden. Keine Schutzprüfung entfernen oder deaktivieren.

## Prüfschwerpunkte

1. **Dauerhafte Sperren:** unknown-after-sdk-attempt, offene/fehlgeschlagene Upload-Tasks, offline gescheitertes Save. Kann eine neue Sitzung, ein anderer Einstieg, Undo, Plan/Apply oder Save die Sperre umgehen? Kein automatisches Wiederholen oder unbestätigtes Auflösen. Nach Wiederherstellung/unsauberen Ende muss der lesende Vergleich gegen den letzten Planstand vor jedem Schreiben greifen. Teste auch Teilabbrüche und falsche/unvollständige Belege rein offline.
2. **Pläne und Archivbindung:** Sitzung, stabile Cloudidentität versus sitzungsabhängiger Key, Request-/Attempt-ID, Operation, Payload, erwartete Altwerte, Quellenjournal, Hashes und Einmaligkeit. Archivalter höchstens24Stunden, Zukunft, Pfadwechsel/TOCTOU, Dateisperre, CRC/Header und tatsächliches Titel-/PDF-Mapping unterscheiden. Kein Dateiprüfer darf ein vollständiges Backup oder Serverergebnis vortäuschen.
3. **Personen und E18-Felder:** Schreibweise, Rollenreihenfolge, geteilte Personen, Merge/Undo, Nebenwirkungen auf andere Titel, SDK-Normalisierung, DOI/ISBN/AccessDate und die fünf weiteren bestätigten Skalare. Unzulässige Felder bleiben gesperrt. Prüfe Rücknahme über Sitzungswechsel und IDs nach Wiederherstellung: alte IDs/Journale/Pläne dürfen nicht still übernommen werden.
4. **Zusammenhängender Workflow:** neun Vorwärtsfälle/fünf Rücknahmen, Ledger vor Versand, Hashkette, unbekannter Versandzustand, Antwortmanipulation, dynamische Kategorie-IDs, separates Apply/Save, Neustartvergleich. Keine automatische Sessionübernahme oder Baselineänderung. Observe braucht tatsächliche, passende, zeitlich plausible Web-Belege; remoteVerified bleibt false. Abschlusstatus darf keinen Tor-Pass behaupten.
5. **Neuer Starter und Identität:** Prepare/Inspect müssen ruhen. Configure nur testgebunden/offline; Collect nur explizites status/snapshot bei Checkbox AUS. Kein Original über Umbenennen, fehlende Original-ID-Datei oder manipulierten Identitätsbeleg. Unterscheide garantierte Prüfung von lediglich lokalem Vertrauensanker. Untersuche stale/future/wrong identity, Quellenänderungen, Unicode-/Apostrophpfade, Wiederholung und teilweise erzeugte Dateien. Keine versehentliche Main-Ausführung in Tests.
6. **PDF/Save-Ausgänge:** saveEvidenceBasis nur nach tatsächlichem Save. Unknown-Upload bleibt ehrlich, keine zugesicherte vollständige PDF-Rücknahme oder Serverbereinigung. Neuer Marker eindeutig, Formulare/Anmerkungen/Lesezeichen vorhanden; unveränderte Standard-Fixture. Lokale PDF-Gleichheit ist kein Nachweis für Citavi-Upload-Erhalt.
7. **Testqualität:** Finden die Tests Fehler oder bilden sie nur die Implementierung nach? Suche unbehandelte Grenzfälle/Fehlerpfade, voneinander abhängige Fixtures und versehentliche produktive Seiteneffekte. P3-Korrekturen zu G4-Planfeldern und dem Einzelfall-Laufstatus gegenprüfen, historische Rohbelege unangetastet lassen.

## Einstieg in die Dateien

- `src/CitaviBridge.cs.in`, `CloudAttachmentUpload.cs`, `PeopleEdits.cs`, `WritePlans.cs`, `Invoke-CitaviBridge.ps1.in`, `C5IdentityInspection.cs.in`, `core-version.json`.
- `scripts/Initialize-Bridge.ps1`, `Initialize-CloudBridge.ps1`, `Pruefe-Planarchiv.ps1`, `C5-Plan.ps1`, `Prepare-C5Matrix.ps1`, `C5-Matrix.ps1`, `Start-C5Matrix.ps1`, `Bruecke.ps1`, `G4-Sitzung.ps1` und optionaler PDF-Generator.
- Alle `tests/C5*`, relevante Protokoll-/Cloudtests, `tests/optional_pdf/test_c5_marker.py` und bestehende PDF-Prüfungen.
- `docs/TESTERGEBNISSE.md`, `PROTOKOLL.md`, `FEHLER_UND_GRENZEN.md`; dort historische und aktuelle Behauptungen trennen.

## Reproduzierbare Offline-Prüfung

Zuerst Quellstand mit Git und `src/core-version.json` abgleichen. Danach Windows PowerShell5.1, nicht PowerShell7. Vom Repository aus, pro Lauf jeweils einen noch nicht vorhandenen kurzen Pfad verwenden; nicht vorhandene Variablen nicht blind übernehmen:

```powershell
git status --short
git rev-parse HEAD
git diff 0b0dca2fc7f6f9de2b13e11faf34e1394f080dc6 34993f0840ea23f330070fea83a15308783ef929 -- src scripts tests
$reviewRoot = Join-Path $env:TEMP ('c5r-' + [guid]::NewGuid().ToString('N').Substring(0,8))
& .\scripts\Test-Bridge.ps1 -C5Only -TestRoot $reviewRoot
$reviewUmlautRoot = Join-Path $env:TEMP ('c5r-ü-' + [guid]::NewGuid().ToString('N').Substring(0,8))
& .\scripts\Test-Bridge.ps1 -C5Only -TestRoot $reviewUmlautRoot
```

Die Suite nutzt vorhandene installierte Citavi-SDK-DLLs und synthetische Hosts. Vorher Runner und aufgerufene Tests auf Live-/Netz-/Killpfade prüfen. TEMP/TMP müssen schreibbar sein; neue Testordner nie manuell löschen. Exitcodes und vollständige Ausgabe erfassen; PASS-Zeilen nicht ohne Prüfung als Testanzahl übernehmen. Nach Fehlern keine blinde Wiederholung. SDK-/Python-Verfügbarkeit fehlt: ausdrücklich ungeprüft melden, nichts installieren.

Mit vorhandenem Python samt pypdf/reportlab:

```powershell
python -m unittest discover -s tests/optional_pdf -p 'test_*.py' -v
python tools/pruefe_privatdaten.py
```

`python` ist durch den tatsächlich vorhandenen geeigneten Interpreter zu ersetzen. Keine neue Umgebung/Netzinstallation erforderlich. Der Standardschanner ersetzt keinen zusätzlichen privaten Suchtermsatz. Vorliegende Behauptung am Zielcommit: C5Only je427 Prüfungen,0SKIP,Exit0 (ASCII/Umlaut); optionale PDF14/OK; Privatdatenscan144Dateien/0Funde. Diese Zahlen unabhängig verifizieren oder begründet als nicht reproduziert kennzeichnen. Die historische allgemeine Suite2066 und Python136 vom17.11. sind kein neuer Gesamtlauf auf dem Zielcommit. Nach Bedarf gezielte neue Repros; keine Live-Belege daraus ableiten.

## Erwartetes Ergebnis

Antworte auf Deutsch, zuerst Befunde nach P1/P2/P3, jeweils: ID, Datei/Zeile am Zielcommit, konkreter Auslöser, tatsächliche Folge, vorhandener/fehlender Schutz, minimale Offline-Reproduktion, empfohlene Korrektur und erforderlicher Regressionstest. Vermutungen und belegte Fehler klar trennen. Anschließend Testbefehle/Umgebung/Exit/Zahlen, nicht ausgeführte Prüfungen und Restunsicherheiten nennen. Bei null Befunden dennoch konkrete geprüfte Risiken und Lücken nennen.

Abschlussfrage: Ist der vorbereitete **synthetische C5-Live-Test** nach Beseitigung etwaiger Blocker vertretbar, und welche gezielten Live-Beobachtungen fehlen noch? Keine Originalfreigabe, kein G4/G5-Pass und keine pauschale Produktionsreife behaupten. der Projektinhaber gibt das Ergebnis an den implementierenden Codex zurück; du behebst nichts und startest nichts selbst.

---

> Historischer Befundkatalog bis v7. Aktuelle Korrekturen und die zeitliche Einordnung der Live-Nachweise stehen in [NACHARBEIT_CLAUDE_V92.md](NACHARBEIT_CLAUDE_V92.md); die folgenden v7-Aussagen sind historisch.

# Code Review und Stabilisierung vom 6. November 2026

Review durch Hauptagent und drei getrennte Teilreviews: Mutationen, Protokoll/Rücknahme sowie Einrichtung/Analyse. Alle folgenden Korrekturen betreffen Paketquellen und Tests; eine neu geladene Makrofassung ist für Live-Aufträge erforderlich. Bereits gestartete Makros ändern sich durch neue Dateien nicht.

| Priorität | Bestätigter Fehler | Korrektur |
| --- | --- | --- |
| P1 | Beim PDF-Anhängen wurden mitgelieferte Auflage, Jahr, DOI und ISBN des vorhandenen Titels nicht geprüft. | Abweichende Identitätsangaben werden vor der Änderung abgewiesen. Fehlende Angaben bleiben fehlende Evidenz. |
| P1 | Doppelte Titelfelder konnten Prüfung und Anlage mit unterschiedlichen Werten ausführen lassen. | Doppelte Felder und mehrfache singuläre Importelemente werden abgewiesen. |
| P1 | Fehlendes `before` im Restore-Journal konnte als leerer Sollwert behandelt werden. | Vollständige, eindeutige skalare Journalwerte werden vor jedem Gegenauftrag verlangt. |
| P1 | Zwei Laufzeitordner konnten unabhängig auf dieselbe Projektdatei schreiben. | Exklusive Sperrdatei neben der Projektdatei, während der gesamten Laufzeit gehalten. Nur neu geladene Fassungen beachten diese Sperre. |
| P2 | Teilkopien nach Kopierfehler waren nicht zuverlässig erfasst. | Zieldatei exklusiv erstellen, Eigentum sofort erfassen, anschließend kopieren und prüfen. |
| P2 | Citavi normalisiert Kategorienamen und ergänzt bei Kollisionen Suffixe. | Exakte Namen nach Anlage zurücklesen; bei Abweichung neue Knoten zurücknehmen. Geschwisterkollisionen ohne Beachtung der Groß-/Kleinschreibung prüfen. |
| P2 | Doppelte Pfadschlüssel machten Ergebnisse mehrdeutig. | Vorprüfung auf eindeutige, nicht leere Schlüssel. |
| P2 | Client-Abbruch zwischen Dateiauflistung und Übernahme stoppte die ganze Brücke. | Bereits entfernte Aufträge bei der Übernahme überspringen; echte Kollisionen weiterhin melden. |
| P2 | Brückenfenster konnte während asynchronem Speichern geschlossen und die Sperre vorzeitig freigegeben werden. | Schließen während laufender Verarbeitung unterbinden; Timer bleibt serialisiert. Live-UI-Test steht noch aus. |
| P2 | Fehler wurden pauschal als Abweisung bezeichnet, obwohl Teiländerungen möglich waren. | Auftrag, Sitzung, Antwort und Journal nennen; Änderungszustand ausdrücklich als zu prüfen kennzeichnen. Antwortwurzel ebenfalls validieren. |
| P2 | Live-Statusantwort mit Attribut `name` verdeckte PowerShells XML-Eigenschaft `Name`; gültige Antworten wurden fälschlich abgewiesen. | Elementnamen über `get_Name()` lesen. Protokolltest bildet die echte Statusantwort nach; anschließend live bestätigt. |
| P2 | Relative .NET-Pfade konnten vom PowerShell-Arbeitsordner abweichen. | PowerShell-Pfadauflösung in Einrichtung und Import-/Kategorieclient verwenden. |
| P2 | Einrichtung konnte vor einem später erkannten Konflikt bereits Dateien schreiben oder Tokens in Benutzerdaten erneut ersetzen. | Alle Ausgaben vorprüfen und Vorlagen in einem Durchgang ersetzen. |

## Neue Analysewerkzeuge ebenfalls geprüft

Die Dublettenprüfung berücksichtigt gültige DOI/ISBN, Personenrollen, Dokumenttyp, Elternwerk und Ausgabenangaben. Titelgleichheit führt zu einem Prüfhinweis, nicht zur Zusammenführung. Unterschiedliche ISBNs allein beweisen keine andere Auflage.

Die Word-Auswertung wurde zusätzlich gegengeprüft. Korrigiert wurden Nachnamenvergleich ohne Vornamen, ignorierte ISBN-Konflikte, schwacher Titelabgleich, übersehene Textboxen, nicht unterstützte Nummerierungsneustarts, übersehene vererbte Nummerierung sowie erneutes Lesen der Eingaben zur Hashberechnung. Die aktuelle Fassung erstellt nur einen belegten Prüfplan. Fehlende Projektverknüpfung oder nicht unterstützte Fundstellen verhindern `ready_for_review`.

## Verbleibende Grenzen

- Keine vollständige Transaktion oder zugesicherte Rücknahme nach hartem Prozess-/Rechnerabbruch.
- Kein allgemeines Undo abgeschlossener PDF-Importe und Kategorienläufe.
- Projekt-Key ist keine dauerhaft stabile Projekt-ID: In gespeicherten Sitzungsmanifesten desselben Pfads wurden unterschiedliche Keys beobachtet. Sitzungen stets frisch binden. Der sitzungsübergreifende Restore bleibt bei abweichendem Key bewusst gesperrt; nicht durch Weglassen der Identitätsprüfung umgehen.
- Sperren alter Makrofassungen werden nicht automatisch übernommen. Vor Wechsel alte Brücke schließen. Datei-Symlinks und andere Projektaliaspfade sind nicht als globale Identitätslösung geprüft.
- Live-Status, ein Feldtest mit Undo und Speichern sowie Projektsperre sind bestätigt. Schließen/Speichern/Wiederöffnen, Prozessabbruchtests und zweiter Rechner bleiben ausstehend.
- Cloud, allgemeine Word-Nummerierung, bibliografische Wahrheitsprüfung und automatisches Zusammenführen sind nicht implementiert.

Die bestandenen Tests sind in TESTERGEBNISSE.md aufgeführt. Der Review ist keine Produktionsfreigabe für eine Originaldatenbank.

## Live-Ergebnis

Im autorisierten lokalen Testprojekt wurden Status, ein temporärer Zusatzfeldwert, exaktes Zurücklesen, Undo und Speichern bestätigt. Ein Vorher-/Nachher-Snapshotvergleich bestätigte alle bibliografischen Felder sowie Kategorien und Personenrollen unverändert; lediglich der Änderungszeitpunkt des Testtitels wurde aktualisiert. Es wurde kein Titel angelegt, gelöscht oder zusammengeführt. Das Brückenfenster während eines laufenden asynchronen Speichervorgangs zu schließen wurde nicht live erzwungen.
