> Historischer Zwischenstand vor den spaeteren v9.1-Live-Laeufen. Aktueller Stand: NACHARBEIT_CLAUDE_V92.md.

# Nacharbeit des externen v8-Reviews

Der geprüfte v8-Quellstand bleibt unverändert erhalten. Die Weiterentwicklung liegt getrennt in v9. Ein bestandener v8-Live-Test ist kein Live-Nachweis für v9 oder Cloud-Projekte.

## Befunde und Korrekturen

| Befund | Änderung in v9 | Nachweis |
| --- | --- | --- |
| N8-01 | Explizite `allowed_direct_children` erlauben die tatsächliche juristische Hierarchie Abschnitt → Buchstabe ohne dazwischenliegenden §. Nicht konfigurierte Ebenensprünge bleiben gesperrt. | Regressionen und erneute Analyse der gespeicherten Word-Testkopie. |
| N8-02 | Höhere nicht ausgewählte Überschriften begrenzen den bisherigen Kapitelkontext anhand ihrer wirklichen Gliederungsebene. | Direkte und geerbte `outlineLvl`-Fixtures; keine Erkennung anhand des sichtbaren Texts. |
| N8-03 | Fehlende Stilvorfahren werden für gewöhnliche Absätze diagnostiziert; relevante unauflösbare Überschriften blockieren die Freigabe mit konkretem Befund. | Word-Regressionen. |
| N8-04 | Frische Versuchskennungen und separate Duplikatantworten verhindern die Auswertung alter Erfolgsantworten bei wiederverwendeten Auftrags-IDs. | Client- und Dispatcher-Regressionen; Fähigkeit `attemptProtocol=1` erforderlich. |
| N8-05 | Beschädigte vorhandene Feldwerte werden verlustfrei als UTF-16-Codeeinheiten verglichen. Neue Werte bleiben streng validiert. | Synthetische SDK-Feldtests einschließlich fehlgeschlagener exakter Kompensation. |

Details zum Feld- und Antwortprotokoll stehen in [SCALAR_UND_DUPLIKAT_PROTOKOLL.md](SCALAR_UND_DUPLIKAT_PROTOKOLL.md). Ein beschädigter Originalwert darf nicht als neuer Wert wieder eingeschrieben werden; solche Reparaturen können deshalb absichtlich nicht zum beschädigten Zustand zurückgenommen werden.

## Word-Abgleich ohne Änderungen

Die erneut eingelesene gespeicherte Word-Testkopie ergibt 1179 Zitierstellen, 399 zugeordnete Quellen, 69 Kapitelkategorien und 553 Quellen-Kapitel-Verbindungen. Keine offene Zuordnung und kein Planerbefund. Kategoriepfade und Verbindungen stimmen vollständig mit dem bestehenden Zuordnungsstand überein. Es wurden dabei weder Word noch Citavi verändert. Private Quelldateien, Quellen-IDs und detaillierte Analyseartefakte werden nicht in ein öffentliches Review-Paket aufgenommen.

## Cloud-Abgrenzung

v9 ergänzt einen eigenen Cloud-Prototyp. Die lokale v8-Freigabe gilt dafür nicht. Cloud-Projektidentität, Berechtigungen und Speicherverhalten müssen gesondert geprüft werden. Eine bestätigte SDK-Speicherung ist kein unabhängiger Nachweis eines Serverabrufs. Ein Cloud-Original wird durch diesen Prototyp nicht für Schreibzugriffe freigegeben.

Die vorhandene angemeldete Citavi-Instanz ließ sich in dieser Runde nicht über einen genehmigten UI-Zugang ansprechen. Eine alternative SDK-Initialisierung des normalen Profils hat Seiteneffekte und wurde nicht als vermeintlich lesender Ersatz ausgeführt. Es wurden keine Anmeldedaten kopiert und keine Cloud-Projekte geöffnet oder verändert. Der vorliegende Cloud-Nachweis muss daher ausdrücklich zwischen Kompilierung, synthetischen Prüfungen und einem noch fehlenden echten Cloud-Lauf unterscheiden.
