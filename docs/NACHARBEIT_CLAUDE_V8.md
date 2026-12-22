# Nacharbeit des externen Reviews zu v7

Stand: 6. November 2026. Makrofassung v8, kompatibles Dateiprotokoll 6. Die v7-Quelle und der externe Bericht wurden als Nachweise erhalten. Der alte Befund „160 bestanden“ war nur im ASCII-Pfad reproduzierbar; im Umlautpfad scheiterte der v7-Clienttest. Diese Aussage ist ausdrücklich korrigiert.

## Korrigierte Befunde

- CR-01/02: strikt UTF-8 dekodierte JSON-Dateien und ausschließlich Stringwerte; beschädigte Zeichen und ungültige XML-Zeichen werden vor dem Versand abgewiesen. UTF-8 mit oder ohne BOM ist erlaubt. UTF-16 und ungültige UTF-8-Bytefolgen sind nicht erlaubt.
- CR-03/07: PowerShell-Konfiguration als Base64-Datenausdruck, Parserprüfung vor Dateianlage, explizite UTF-8-Leser im Testprotokoll. Typografische Apostrophe bleiben Daten.
- CR-04/12/13: konservative Import-Kandidatenprüfung auch bei fehlendem Jahr, verwandten Typen und gemeinsamen Kennungen. Getrennte Ausgaben erfordern genaue Kandidaten-IDs und Begründung. Beiträge benötigen geeignete Elternwerke. Mitgelieferte vorhandene Metadaten werden geprüft, nicht still ignoriert.
- CR-05: sofortige Objekt-ID-Journale, Eigentumsangaben und Rücknahmeergebnis je Objekt. Nicht eindeutig eigene SDK-Nebenobjekte werden mit IDs protokolliert und erhalten statt geraten gelöscht. Keine Zusicherung vollständiger Atomizität bei Prozessabbruch.
- CR-08/10/16: dieselbe Auftragsverarbeitung wird produktiv und im SDK-Testhost verwendet. Wiederverwendete IDs werden quarantänisiert. Neue Sitzungsordner entstehen erst nach beiden Sperren.
- CR-09/15: kompakte XML-Journale, genaue Leerwerte und CR/LF, Whitespace-Erhalt beim Lesen und Abweisung mehrdeutiger Werte. Temporärdateien werden bei Fehlern bereinigt. `bridge-data` hat beim Einrichten ein Budget von höchstens 130 Zeichen; kürzere Testwurzeln sind konfigurierbar.
- CR-11: Kapitelwurzel ist kein Zuordnungsziel.
- CR-06/14: alle relevanten sichtbaren Absätze einschließlich Textboxen auf Nummerierungseinfluss prüfen. Ebenensprünge und nachverfolgt gelöschte Überschriften sperren die Planfreigabe. Nicht unterstützte Nummerierungen liefern verständliche Fehler. Quellenidentität und fehlende Kapitelzuordnung bleiben getrennt sichtbar.

## Tests und Aussagegrenzen

199 C#/PowerShell-Prüfungen und 71 Python-Prüfungen bestanden in einem ASCII- und einem Umlaut-Repositorypfad. Dazu kommen 17 Dispatcherprüfungen und zehn Integrationsprüfungen des tatsächlichen PowerShell-Clients gegen den SDK-Host. Der Host benutzt einen expliziten synthetischen Speicher-Callback: er beweist weder reales Speichern noch UI-Autosave.

Die unabhängigen v7-Reproduktionen bestätigten die Fehler vor der Korrektur. Die optionale Junction-Reproduktion konnte in der eingeschränkten Umgebung nicht neu angelegt werden und wurde als nicht ausgeführt dokumentiert. Keine Schutz- oder Lizenzprüfung wurde entfernt.

Ein isolierter SDK-Prozess verweigerte auch das Öffnen einer neu angelegten leeren gespeicherten Testdatenbank wegen seiner Lizenzprüfung. Der isolierte Prozess konnte R-01/R-02 nicht testen; anschließend wurden die Fälle im lizenzierten Citavi auf einer leeren Wegwerfdatei durchgeführt. Eine separate leere Datei und Diagnosemakros für das lizenzierte Citavi wurden verwendet. Das Diagnosemakro akzeptiert nur die konfigurierte Datei `Synthetic.ctv6`, eine Markerdatei und anfänglich null Titel. Es wird nicht in die normale Makrofassung eingebunden.

## Auswirkungen auf die Word-Auswertung

Der strengere Planer identifiziert im geprüften Word-Stand weiterhin alle 399 Quellen und 1179 Zitiereinträge. Er meldet aber zwölf echte Ebenensprünge. Daher werden 48 betroffene Zitierstellen keinem geratenen Kapitel zugeordnet; 377 Quellen mit 511 Links sind im Teilplan zugeordnet. `ready_for_review` ist false. Die bisherigen 69 Kategorien und 553 Links im Projekt wurden nicht verändert. Erst die beabsichtigte Gliederung klären, bevor neue Kategorieaufträge erzeugt werden.

## Freigabestand

- Lokale Wegwerf-Testdatei: kontrollierte weitere Tests vorgesehen.
- Lokales Original: keine Freigabe; Die aufgeführten UI-Tests sind erfolgt; ein expliziter Originalmodus mit verifizierter Sicherung und ID-Neuabgleich bleibt ausstehend.
- Cloud-Original: gesperrt; eigene Umsetzung und Tests erforderlich.

Die vollständige Befundzuordnung und privaten Reproduktionen gehören in die lokale Berichtsablage und nicht ins öffentliche Paket. Die nachfolgend dokumentierten realen Fälle sind nun belegt. Allgemeine Atomizität und vollständiges Undo bleiben weiterhin nicht zugesichert.

## Abschluss der lizenzierten Live-Matrix

- Markierte, leere Wegwerfdatei, getrennt von Arbeitsprojekt und vollständiger Testkopie; anfänglich null Titel.
- Produktionsdispatcher: Metadaten-/PDF-Import, Unicode-Feldänderung, Undo, Kategorienanlage/-zuordnung/-umbenennung und tatsächliches SaveAsync bestanden.
- Gezielter Importfehler nach Metadaten und Dateikopie sowie Kategorienfehler: kompensiert, Objekt-IDs und Dateibestand geprüft. Nach Speichern und Wiederöffnen waren die vier angelegten Referenz-/Person-/Verlag-/Zeitschrift-IDs nicht in den Datenbanktabellen vorhanden; Papierkorb und seine Constraints leer, Integrität ok.
- Tatsächlicher PowerShell-Client über den normalen UI-Timer: zusätzlicher PDF-Import, Kategorienzuordnung und Umbenennung bestanden.
- Während des tatsächlichen Project.Saving-Ereignisses wurde Form.Close versucht. Die produktive Brücke blieb offen und speicherte erfolgreich. Der temporäre Wert wurde anschließend rückgenommen und gespeichert.
- Normaler Exit ohne Brücken-save und ohne Rückfrage: Testmarker danach gespeichert. Dieser Test trennt ein mögliches vorheriges Autosave nicht vom Speichern beim Schließen.
- Unmittelbares hartes Beenden nach bestätigter Änderung ohne save: Testmarker in diesem Lauf nicht gespeichert, ursprünglicher Wert vorhanden. Daraus folgt keine Garantie für andere Zeitpunkte oder Abstürze während eines Save.
- Nach hartem Abbruch ohne Reparaturmeldung wieder geöffnet, Integrität ok.
- Neue Makrositzung auf demselben noch offenen Projekt: Restore eines zuvor gespeicherten temporären Feldauftrags bestanden und im SQLite-Feld verifiziert. Restore mit altem Anwendungsschlüssel nach komplettem Citavi-Neustart bleibt absichtlich gesperrt.

Die Wegwerfdatei enthält abschließend drei synthetische Titel. Alle temporären Feldwerte wurden wiederhergestellt. Die vollständige Arbeitsprojekt-Testkopie blieb bei unverändertem Titelbestand. Private Nachweise und IDs liegen separat in der Berichtsablage.

## Verbleibende Grenzen

Kein Originalmodus, keine Cloud-Unterstützung, keine dauerhafte Projektidentität über Anwendungsschlüssel hinweg, kein allgemeines Undo abgeschlossener Importe/Kategorien, kein Test eines Stromausfalls oder Prozessabbruchs mitten in einem Datenbank-Save und kein zweiter Rechner. Die zwölf Word-Ebenensprünge sind Daten-/Gliederungsfragen; der Planer blockiert sie, statt sie stillschweigend aufzulösen.
