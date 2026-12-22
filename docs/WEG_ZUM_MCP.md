# Übernommener Weg zum MCP – Stand 7. November 2026

Grundlage ist Claudes `EMPFEHLUNG-WEG-ZUM-MCP.md` aus dem externen v9.1-Review. Das Arbeitsziel ist ein ausdrücklich gebundenes Cloud-Projekt. Ein lokaler Originalmodus wird dafür nicht vorgezogen.

## Architektur für den nächsten Entwicklungsschritt

`MCP-Host → lokaler Python-stdio-Server → strikt begrenzter Python-Dateiclient → bestehende Citavi-Makrobrücke → exakt gebundenes Projekt`.

Der Server initialisiert kein Citavi-SDK, öffnet keine Projektdateien und liest weder Profile noch Tokens. Ein eigener Python-Dateiclient übernimmt Sitzungsbindung, exakte Projektidentität, Locking, atomare Publikation, Ablaufzeit, frische `requestId`/`attemptId`, verlustfreie XML-Werte und unterscheidbare Ausgänge. Doppelte JSON-Schlüssel werden mit `object_pairs_hook` abgelehnt; XML-DTDs sind verboten. Kein automatischer Retry und kein stiller Wechsel zu einer neuen Sitzung.

Als Grundlage ist das offizielle [MCP Python SDK](https://github.com/modelcontextprotocol/python-sdk/blob/main/docs/index.md) vorgesehen; dessen aktuelle Dokumentation beschreibt v2 und stdio. Eine konkrete Abhängigkeit wird erst beim Bau gepinnt. Für den späteren Start über `uvx` braucht es ein paketiertes CLI; derzeit gibt es weder einen veröffentlichten Paketnamen noch einen fertigen MCP-Startbefehl.

Tool-Annotationen wie `readOnlyHint` beschreiben Absichten, erzwingen aber keine Sicherheit. Die Operationen müssen im Client und im Makro technisch begrenzt bleiben. Das entspricht auch der [Einordnung der MCP-Projektverantwortlichen](https://github.com/modelcontextprotocol/modelcontextprotocol/blob/main/blog/content/posts/2026-03-16-tool-annotations.md).

## Reihenfolge und Abschlusskriterien

1. **Reviewnacharbeit:** v9.2 schließt die bestätigten Codepfade und präzisiert fehlende Nachweise. Regressionen in ASCII-/Umlautpfaden, datierter Bericht und eingefrorene Hashes. Die gezielte Settings-Isolation ist keine Behauptung eines vollständigen OS-Netzwerkaudits.
2. **Früh nutzbarer Lesemodus:** neuer Python-Dateiclient mit Konformitätsfällen gegen Fake-Responder; dann nur `bridge_status`, `list_references`, `get_field`, `export_snapshot`, `plan_word_chapters`. Erst danach ein ausdrücklich gebundener und dokumentierter Lesetest am Cloud-Original. In dieser Phase keine Schreibwerkzeuge und keine Rohbefehl-Durchreiche. Cloud-Daten tragen `readScope=cloud-sdk-cache` und `remoteVerified=false`. Ein Export darf nur neue lokale Artefakte im konfigurierten Ausgabeordner erzeugen und keine bestehenden Dateien überschreiben.
3. **Cloud-Testmatrix schließen:** korrigierte Wiederöffnungs-/PDF-Rücklese, präzise Save-Belege, Netz-/Rollen-/Speichersperrwechsel und Abbruchfälle nur am synthetischen Testprojekt. Bei Fehlern `applied`, `rolled-back`, `rollback-failed` oder unbekannt wahrheitsgemäß unterscheiden; SDK-Sync ist keine Transaktion.
4. **Sicherung und Wiederherstellung belegen:** einen tatsächlich unterstützten Weg recherchieren und am Testprojekt vollständig durchspielen. IDs, Felder, Kategorien und Anhänge nach Wiederherstellung vergleichen. Ein XML-Export wird nicht ohne Beweis als vollständige Cloud-Rücksicherung ausgegeben.
5. **Cloud-Originalmodus:** erst danach eigene ausdrückliche Konfiguration, exakte ID/Name, verifizierte Sicherung und ID-Abgleich. Zunächst nur Metadaten und Kapitelkategorien in kleinen Batches. `prepare_*` erzeugt einen unveränderlichen Plan mit ID/Hash; `apply_plan` verlangt beides und prüft die Altwerte erneut. Die Checkbox im Citavi-Fenster bleibt erforderlich. Fehler und unbekannte Ausgänge werden nicht automatisch wiederholt.
6. **Spätere Erweiterungen:** allgemeiner Cloud-PDF-Import, lokaler Originalmodus bei Bedarf, Installation ohne Codex, zweiter Rechner, konkurrierende Nutzer und erst dann Verteilung/Lizenzentscheidung für Kolleg:innen.

## Daten- und Ergebnisvertrag

Titel, Notizen und Word-Inhalte sind fremde Daten. Sie werden getrennt von Betriebsstatus und Steuerfeldern geliefert und niemals als Anweisung interpretiert. Lokale Ein-/Ausgabepfade sind auf konfigurierte Wurzeln beschränkt. Protokollfehler behalten ihre konkreten Ergebnisse: sicher vor Veröffentlichung abgewiesen, `not-executed-duplicate`, bestätigter Erfolg oder `failed-or-unknown`. Eine reine Fehlermeldung wird nicht als Beweis fehlender Änderungen ausgegeben.

Abschluss jeder Phase: reproduzierbare Tests, tatsächlicher Live-Nachweis soweit für die Phase nötig und ein unveränderter Reviewstand mit Hashmanifest. Ein positives Review der Testbrücke allein erlaubt weiterhin kein Schreiben im Original. Die Lizenzentscheidung bleibt offen.
