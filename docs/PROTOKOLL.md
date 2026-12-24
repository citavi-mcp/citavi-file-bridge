# Dateiprotokoll Version 6

Der Client ist an die generierte lokale Konfiguration gebunden. Der Makrostart erzeugt einen neuen Sitzungsordner mit zufälligem Token, `manifest.xml` und einer sitzungsspezifischen Sperre. `testproject-session.xml` dient nur zur bewussten Auswahl der Sitzung. Jeder Clientaufruf benötigt den konkreten SessionToken und ProjectKey; er wechselt nicht automatisch auf eine spätere Sitzung.

Ein Auftrag wird zunächst als temporäre Datei gespeichert und anschließend nach `<requestId>.request.xml` umbenannt. Das Makro beansprucht ihn durch Umbenennen in `<requestId>.claimed.xml`. Eine bereits beanspruchte Auftrags-ID wird nicht erneut verarbeitet. Die Antwort heißt `<requestId>.response.xml`.

Der XML-Umschlag enthält `operation`, `requestId`, `session`, `projectKey`, `projectName`, `projectType`, `projectPath` und `expiresUtc`. Makro und Client prüfen die erwartete Identität. Der Makrocode lehnt Cloud-Projekte sowie einen Wechsel des aktiven Projekts ab. DTDs und externe XML-Resolver sind für Aufträge deaktiviert.

| Operation | Nutzlast / Ergebnis |
| --- | --- |
| status | Name, Typ, Titelzahl, Schreibfreigabe und Dirty-Status |
| list | offset >= 0, limit 1–200; liefert IDs und Titel |
| get-field | id, field; liefert Feldtext beziehungsweise ID-Liste |
| snapshot | Export des Projektstands als XML in den Sitzungsordner |
| apply-batch | 1–100 change-Elemente mit id, field, expected und value |
| undo | undoRequestId eines angewendeten Feldjournals derselben Sitzung |
| save | await SaveAsync; prüft Dirty- und SaveFault-Status |
| import-record | Ein record mit freigegebenen Metadaten, Personen, optionalem Elternwerk und Dateien |
| create-category-paths | 1–250 path-Elemente; maximal drei Ebenen unter der eigenen Wurzel |
| assign-categories | 1–100 assignment-Elemente; Titelidentität, erwartete aktuelle Kategorie-IDs und Ziel-IDs |
| rename-categories | 1–250 rename-Elemente; Kategorie-ID, expectedName und newName |
| describe-type, find-members, inspect-object | Rein lesende SDK-Introspektion (Typen, Member, sichere Objektfelder ohne Credentials) |
| list-categories-tree, list-knowledge-items, list-organizer, list-project-entities | Strukturierte Nur-Lese-Abfragen (`extendedReadProtocol=1`, `remoteVerified=false`) |
| get-citation-style, find-citavi-duplicates, lookup-identifier, export-ris | Aktiver Stil & Citavi-7-Stilordner, Citavi-Dublettenvergleich, Identifier-Lookup mit DOI/ISBN-Dublettenprüfung & Mutationswächter, RIS-Export |
| list-attachments, export-attachment | Anhangs-Metadaten (`cloud`/`local`/`linked`/`url`) und atomarer Export inkl. optionalem `LinkedResource.CacheAsync` |
| pdf-extract-text, pdf-search-text | PDF-Textextraktion (max. 25 Seiten) mit Seitenlabels und PDF-Textsuche inkl. Quads über Citavis `PDFNet.dll` |
| create-knowledge-item, update-knowledge-item, add-pdf-highlight, undo-knowledge | Geplante Wissens-/PDF-Markierungsbefehle (`knowledgeProtocol=1`, `.knowledge.xml`, `CoreStatementUpdateType=Manual`) |
| reorder-categories, reorder-organizer, add-subheading, set-citation-style, assign-groups, assign-keywords, add-reference-link, add-task, update-task, add-saved-search, undo-organize | Geplante nicht-destruktive Organisations-/Stilbefehle (`organizeProtocol=1`, `.organize.xml`, kein Löschen/Mergen) |

Freigegebene Feldänderungen: Title, Subtitle, PlaceOfPublication, Year, Edition, SpecificField1, CustomField2 und PageRange. Der PDF-Import besitzt eine eigene begrenzte Metadatenliste; er unterstützt keine beliebigen Reflexionsschreibzugriffe. Bestehende Dokumenttypen werden nicht automatisch umgewandelt.

Feldjournale speichern Alt-, Soll- und zurückgelesene Werte. Ein Batch prüft alle Altwerte vor der ersten Änderung. Importjournale speichern neue Referenz- und Anhangs-IDs, Pfade und Prüfsummen. Kategorienjournale speichern betroffene IDs und Vorzustände. `prepared`, `applied`, `rolled-back` und `rollback-failed` unterscheiden den letzten dokumentierten Zustand.

**Bestätigung im Fenster:** Mit der Option **Jede Änderung einzeln bestätigen** warten `apply-write-plan`, ein `rebaseline-write-state` mit Abweichungen und Direktaufträge der Testkopie auf die Antwort im Brückenfenster. Ohne die Option laufen sie ohne Rückfrage. `remove-attachment`, auch als Schritt eines Sammelplans, und das Aufheben der Dauersperre fragen immer. Bei einer ungeprüften Citavi-Version fragt das Fenster einmal je Sitzung, wenn die Person die Schreibfreigabe wählt. `decisionSeconds` (10–120, ohne Angabe 120) nennt die Bedenkzeit. Der Client rechnet sie zur Laufzeit hinzu, sobald der Auftrag übernommen ist. Ohne Bestätigung lautet die Antwort `errorCode="user-declined"` mit `mutationAttempted="false"`; ein solcher Auftrag wird nicht von selbst wiederholt. Ein im Fenster bestätigter Plan nennt `confirmation="user"` oder `"batch"`. Ohne Rückfrage fehlt das Attribut. Für einen gemeinsamen Import trägt der erste `apply-write-plan` die übrigen Vorschläge in `<importBatch>` (`proposal` mit `operation="import-record"`, zusammen höchstens zehn). Mit der Option erscheinen sie in derselben Frage. Die Freigabe **Bis zum Speichern** bleibt für diese Importe über die Speicherungen dazwischen bestehen. Jeder andere Auftrag wird dann abgelehnt und beendet die Freigabe, mit der Option fragt er neu. Ein späterer Import gehört nur dann zum Stapel, wenn sein Auftrag unverändert ist und der Projektstand genau am Ende des vorangehenden Imports steht. `status` meldet die Option mit `confirmation="each-plan"` oder `"off"`.

**Fehlerbehandlung:** `ok=false` bedeutet nicht in jedem Fall, dass nichts verändert wurde. Bei einer Kompensations- oder Journalstörung kann der Zustand unklar sein. Nach Fehler oder Zeitüberschreitung Antwort, Journal und echte Felder auslesen, bevor ein neuer Auftrag gesendet wird. Ein beanspruchter Auftrag wird nicht durch das Beenden des Clients abgebrochen. Der Ablaufzeitpunkt wird vor Beginn der Operation geprüft, nicht vor jeder Teilmutation.

Der Client kann einen noch unbeanspruchten Auftrag nach Ablauf des Zeitlimits in `.cancelled` umbenennen. Gelingt das nicht, bleibt der Ausgang zunächst unbekannt. Die Sitzungsdateien gehören nicht in GitHub: XML-Sicherungen und Journale können den gesamten Literaturbestand und Notizen enthalten.

## Nachgewiesene Speichersemantik in v8

Ein Feldjournal `applied` bestätigt zunächst den zurückgelesenen SDK-Zustand. Im lizenzierten UI-Test blieb ein Marker nach normalem Exit ohne Brücken-save gespeichert; beim unmittelbar getesteten harten Abbruch nicht. Fehlendes save ist keine Transaktionsgrenze. Ob vor oder beim normalen Exit gespeichert wurde, wurde nicht separat gemessen. Nach Fehler/Abbruch tatsächlichen Datenbankzustand und Journale abgleichen. Restore über neue Makrositzungen mit gleichem Projekt-Key ist live geprüft; nach neuem Anwendungsschlüssel bleibt es gesperrt.

## C5-Entwicklung 10.0-test1: erste Schutz- und Feldstufe

Nur Offline-Entwicklung für synthetische Tests. Kein Originalmodus, kein freigegebener Cloud-Live-Lauf. `src/core-version.json` bindet neuen Kern und Uploadbaustein per SHA256; der G4-Diagnosebauer verlangt weiterhin exakt 9.4. Seine historische Regression verwendet unveränderte Git-Objekte statt gelockerter Hashprüfungen.

Zusätzliche Batch-Felder (exakte SDK-Namen): `Volume`, `Number`, `OnlineAddress`, `CitationKey`, `TitleSupplement`, `Doi`, `Isbn`, `AccessDate`. Altwert, exaktes Rücklesen, Journal und Undo bleiben Pflicht. `Number` kann das ausgeschriebene Heftdatum aufnehmen; kein Umbau des Zitationsstils. `ShortTitle` und `Notes` werden nicht zusätzlich freigegeben. ISBN-Batchwerte müssen exakt dem SDK-Rücklesewert entsprechen; die getrennte historische Importnormalisierung wird nicht auf Batches übertragen.

`CitationKey` benötigt zusätzlich `expectedUpdateType: "Automatic"` bzw. `"Manual"`. Neuer Wert wird manuell gehalten. Journal/Undo sichern Wert UND Modus. Ein eigener Feldauftrag ist nötig, weil gleichzeitig veränderte Titel bei automatischem Schlüssel eine exakte Rücknahme mehrdeutig machen könnten. Eine deaktivierte globale Schlüssel-Funktion wird vor Mutation abgewiesen; die Brücke schaltet sie nicht ein. Testaktivierung erfolgt nur im isolierten In-Memory-SDK.

`CloudWriteSafety` hält eine an Cloud-ID/Projekt-Key gebundene Sperre außerhalb einzelner Laufzeitordner. Unknown-/unfertige Uploadjournale, offene oder fehlgeschlagene SDK-Uploadtasks blockieren `save` und weitere Mutationen dauerhaft. Passender Snapshotvergleich, neues Makro und neuer Prozess heben diese Sperre nicht auf; kein Reset-Befehl. Nach fehlgeschlagenem Save ist ein Planvergleich Pflicht, ebenso konservativ nach jedem Makrostart. Abweichungen sowie fehlende/veränderte Plan- oder Sicherheitsdateien erlauben keine Mutation. Lesen bleibt verfügbar. `saveEvidenceBasis` entsteht nur bei abgeschlossenem Save plus sauberem SDK-Zustand; `remoteVerified` bleibt false.

Die Abgleich-API ist derzeit nur im isolierten Testhost bedient. Öffentliche überprüfbare Plan-/Abgleichbedienung, Personenbefehle, eigene Fehlermatrix und Matrix-Liveabnahme folgen in C5. Deshalb kein neuer Cloud-Schreibbetrieb mit diesem Quellstand. Die Brückensperre verhindert keine eigenständigen Citavi-Autosaves oder bereits vor Makrostart laufende SDK-Wiederherstellung.

G4-P3: Neue Importpläne nennen `titleTemplate` mit erst bei Fallanlage gebundenem `{caseRunId}`; Dispatch-Voraussetzungen sind ausdrücklich benannt statt `dispatchAllowed=false`. Abweichendes Template stoppt vor Versand. Endzustände unterscheiden `single-case-facts-collected-no-gate-release`/`single-case-11` von `profile-required-facts-collected-no-gate-release`/`selected-profile-cases`. Historische Rohzustände bleiben unverändert.

### Fehlermatrix der neuen Skalarstufe (Live noch nicht gestartet)

| Schreibart | Offline belegt | Matrix-Live bleibt offen |
| --- | --- | --- |
| Volume,Number,OnlineAddress,TitleSupplement,Doi,Isbn,AccessDate | exaktes Setzen, Journal, echte Undo-Einstiegsmethode | Planbindung, Save, neuer Prozess, unabhängige Web-Rücklese |
| CitationKey | globale Deaktivierung ohne Änderung abweisen; Auto/Manual nach Manual; Altmoduskonflikt; Titeländerung lässt manuellen Wert; Normalisierung ablehnen und beide Modi wiederherstellen; Undo Wert+Modus | dito, manuellen Modus nach Speichern/Neustart lesen |
| gemeinsame Schutzpflichten | offener/fehlgeschlagener Task und Unknown dauerhaft sperren; Savefehler hält weitere Writes an; Planvergleich nach Start; kein Beleg ohne Save | nur nach ausdrücklichem Start an synthetischer Matrix |

Ein Upload-Unknown bleibt auch nach gezielter Testbereinigung für dieselbe Projektidentität gesperrt. Kein Umgehen durch neuen Laufzeitordner oder neuen Plan. Keine Datenlösch-/Reset-Funktion in der Brücke. Weitere Matrixprüfung benötigt eine ausdrücklich vorbereitete, unbelastete Testidentität; keine stillschweigende Freigabe dieses alten Projekts.

## C5-Personenstufe 10.0-test2 – nur Offline-/Testprotokoll

Neue Personenfunktionen sind an das Datei-/SDK-Testprotokoll angeschlossen. Nicht live bereitstellen: allgemeiner C5-Plan-/Abgleichablauf und dessen Sicherungsprüfung fehlen noch. Kein Originalmodus, keine Originalkonfiguration; G4 bleibt nicht bestanden. Personenpläne sind noch kein Ersatz für den vollständigen Original-Planablauf.

| Operation | Nutzlast / Wirkung |
| --- | --- |
| `prepare-person-plan` | `PersonCommandFile`: `people`-XML lesen; aktuellen SDK-Zustand, alle betroffenen Titel und exakte Vorher-/Nachher-Listen als gebundenen `personPlan` mit SHA256 ausgeben. Kein Speichern/Ändern des Projekts. |
| `rename-person` | Bestehende Person über ID, nur FirstName/LastName ändern. Der Plan nennt auch indirekt betroffene Titel über Reihen und Elternwerke. |
| `replace-reference-persons` | Personen eines bestehenden Titels in genau einer Rolle Authors/Editors/Collaborators ersetzen oder umordnen; leere Liste ausdrücklich erlaubt. Andere Rollen bleiben unverändert. |
| `merge-persons` | Alle sechs direkten Rollen (einschließlich Translators) und Reihenherausgeber umhängen. Doppelte Ziel-ID einmal an frühester Stelle; sonst Reihenfolge erhalten. Quellperson bleibt erhalten. |
| `undo-persons` | Eigenes `.persons.xml`-Journal; UndoRequestId und optional OriginalSessionToken aus demselben Laufzeitordner. Projekt/Altwerte exakt prüfen. Kein Undo von Undo. Kein implizites save. |

Die ersten drei Schreibarten erfordern `PersonCommandFile` mit vorbereitetem `personPlan` und expliziten `PlanSha256`. Client verlangt `peopleProtocol=1` im Manifest und sendet bei älterem Makro nichts. Der Dispatcher liest denselben Plan erneut, prüft Projekt-Key/Pfad/Version/Hash und leitet den Nachherzustand nochmals aus tatsächlichen alten SDK-Werten ab. Ein passender Hash allein erlaubt keine beliebigen Namen-/Rollenänderungen.

Schema der **lesenden Spezifikation** (nur Platzhalter, kein Live-Auftrag):

```xml
<people operation="rename-person" maximumAffectedReferences="10"
        personId="00000000-0000-0000-0000-000000000001"
        FirstName="Synthetic" LastName="Example" />
```

Ersetzen: `referenceId` und `role`, darunter geordnete `person id="…"`-Elemente. Zusammenführen: `sourceId`/`targetId`. Immer explizite Titelobergrenze1–100. Unbekannte Felder/Elemente werden abgewiesen. Geschützte Personen und nicht unterstützte EntityLinks stoppen die Planung. Keine neue Person, kein Löschen, keine geratenen Rollen. SDK-Namensnormalisierung wird vor Mutation abgewiesen; exaktes Rücklesen bleibt zusätzlich Pflicht.

Journal enthält unveränderten Gesamtplan, Namen/IDs, alle sechs Rollen samt Reihenfolge, Reihenverbindungen, Vorher-/Nachherzustand und Schrittbelege mit Zustandshashes. Journalumfang wird vor Mutation begrenzt. Guard vor jedem SDK-Schritt, auch bei Kompensation. Fremde oder unklare Teiländerungen werden nicht überschrieben; `rollback-failed` bleibt ehrlich. Personenfehler verlangen im Cloud-Testmodus einen Planabgleich und werden nicht als Saveversuch protokolliert. Personenobjekte werden nicht gelöscht; Verwaisung ist erwarteter Merge-Ausgang.

Eigene Fehlermatrix: Unicode-Umbenennung/Undo; Autoren-/Editoren-/Bearbeiterreihenfolge; leere Rolle; Merge aller Rollen/Reihen mit Doppelbelegung; neue Fremdverknüpfung; falscher Hash/manipulierter Nachherplan; Titelobergrenze; Altwertkonflikt; fehlende Schreibfreigabe; Teilfehler nach Namensänderung bzw. Rollen-Clear; Kompensation ohne fremde Änderungen zu überschreiben; sitzungsübergreifendes Undo; kein implizites Save. Offline geprüft; sämtliche Matrix-Livefälle bleiben ungestartet.


## C5-Planstufe 10.0-test6 – ausschließlich Offline-Entwicklung

Kein Startauftrag und keine neue Laufzeitbereitstellung. Der bestehende Fallback bleibt `bruecke-9.3`; Originalmodus/Originalkonfiguration bleiben gesperrt. Für neu erzeugte, ausdrücklich bestätigte Cloud-Testlaufzeiten gilt künftig:

| Schritt | Verhalten |
| --- | --- |
| `plan -TargetOperation apply-batch -ChangesFile <UTF8-JSON>` | Frische Altwerte und vollständigen SDK-Snapshot lesen; `planFile` und `planSha256` zurückgeben. Keine Projektmutation. |
| `anwenden <PlanFile> <PlanSha256> -ArchivePath <Archiv>` | Echtes Archiv lokal prüfen, danach genau einen gebundenen Planauftrag senden. Bei einem PDF-Upload enthält Apply den im Plan ausgewiesenen internen SDK-Save. Alle Fälle haben danach einen separaten Abschluss-Save. |
| `abgleichen` | Aktuellen SDK-Snapshot ausschließlich gegen den gespeicherten Planstand vergleichen. Kein frei wählbarer Ersatzstand, keine Reparatur. |
| `save -PlanSha256 <Hash>` | Separater einmaliger Speicherversuch zum abgeschlossenen Plan, erneute manuelle Checkbox erforderlich. |

Nach Planung, Anwendung und Save fällt die Schreib-Checkbox zurück auf AUS. Ein Auftrag oder Save-Ticket wird nicht erneut versandt. Nach Makrostart ist der gespeicherte Planvergleich Pflicht; Abweichungen bleiben erhalten und blockieren. Unklare/fehlgeschlagene Uploads sperren dauerhaft. Ein Offline-Savefehler verlangt Abgleich und erlaubt keinen zweiten Versuch desselben Tickets.

Eine native Operation pro Plan: höchstens 10 Feldänderungen oder 25 Kategorieaktionen einschließlich neu anzulegender Wurzel; vorerst genau ein Import pro Plan (bewusst strenger als die spätere Obergrenze 10). Personenplan nennt alle direkt/indirekt betroffenen Titel und deren ausdrückliche Obergrenze. Personen und Feldrücknahmen verwenden ebenfalls den äußeren Plan; Ursprungssitzung und Journalhash bleiben gebunden. Direkte Cloud-Schreiboperationen umgehen den Plan nicht. Lokale Legacy-Befehle des Fallback bleiben erhalten.

Die konkrete Archivprüfung kontrolliert ZIP/CRC, SQLite-Datenbank, Projektname, Archivzeit höchstens 24 Stunden, exakte Titel-IDs und PDF-Zuordnung/Hashes. Der Makrokern prüft diesen Beleg sowie die Archivbytes und hält die Datei während Anwendung/Save gegen Änderung offen. Der Archivbeleg ist eine bewusste Bedienhürde, keine kryptografische Identität: Ein absichtlich fälschender lokaler Betreiber liegt außerhalb dieses Schutzmodells. SQLite/ZIP werden nicht nochmals im Makro geprüft.

Noch enge Testabdeckung: nur nichtleere Cloud-Testprojekte mit unterstütztem PDF-Locationgraph; unbekannte Nicht-PDF-/URL-Zuordnungen werden abgewiesen. Geerbte Grenzen von 32 MiB pro geprüftem PDF/Datenbank bleiben bestehen. Der Archivhelfer ist damit keine Freigabe für beliebige Originalarchive. Der Beleg bindet Titel-IDs und PDF-Zuordnung des Plan-Ausgangsstands; ein vollständiger Metadatenvergleich gegen das Archiv wird nicht behauptet; nach Import bezieht sich das explizite Save auf den zusätzlich gespeicherten, vollständigen Nachherstand desselben Plans.

Alle Ergebnisse bleiben `remoteVerified=false`. SDK-Prüfungen und Dateisimulatoren ersetzen keine Citavi-Web-Rücklese. Weitere Matrix-Fehlermatrix, unabhängiges Review und Liveabnahme bleiben offen.

### C5-Planstufe: verbleibende synthetische Matrixabnahme (nicht gestartet)

Voraussetzung ist eine ausdrücklich vorbereitete neue Testidentität mit frischem geprüftem Archiv. Die alte Unknown-Projektidentität wird nicht entsperrt. Jede Anwendung hat eine eigene Plan-/Journalbindung und erneute manuelle Freigabe; keine automatische Aktivierung der Checkbox. Bestehende G4-Ausnahmen bleiben unverändert, kein erneuter G4-Lauf aus dieser Liste ableiten.

| Gruppe | Zu belegen | Fehlerfall / erwarteter Schutz |
| --- | --- | --- |
| Plan und Archiv | plan -> anwenden -> separates save -> Web-Rücklese; genau geplante Änderungen | falscher Hash oder altes/falsches Archiv: keine Mutation; verbrauchter Auftrag: keine Wiederholung |
| Neue Felder | acht bestätigte Skalarfelder setzen, exakt lesen, speichern, Journal-Undo; CitationKey samt manuellem Modus | veralteter Altwert oder SDK-Normalisierung: ehrlicher Konflikt/Fehler, fremden Wert erhalten |
| Personen | umbenennen, Rolle ersetzen/umordnen, zusammenführen; alle betroffenen direkten/indirekten Titel prüfen; eigenes Undo | Titelobergrenze/Altwertkonflikt: keine Mutation; Teilfehler: nachvollziehbare Rücknahme oder rollback-failed ohne Überschreiben fremder Änderungen |
| Kategorien und Import | bestehende drei Kategoriearten über äußeren Plan; ein Metadaten-/PDF-Import mit Hashbindung | Grenzen im Kern; unbekannter Upload sperrt dauerhaft, kein Save/Retry; keine neue Netz-/Absturzrunde ohne ausdrücklichen Start |
| Makroneustart | lesender Vergleich gegen gespeicherten Planstand vor nächstem Schreiben | Abweichung niemals automatisch übernehmen; fehlender Vergleich sperrt; Checkbox bleibt aus |

SDK-Erfolg und unabhängige Web-Rücklese bleiben getrennte Belege. Erst nach belegter Matrixabnahme und weiteren C5-Schritten folgt der unabhängige Review; keine Originalkonfiguration aus diesem Entwicklungsstand erzeugen.

### C5-Matrixeingaben: Offline-Vorbereitung vom 18.11.2026

`Prepare-C5Matrix.ps1` ist ein Repository-Werkzeug und wird noch nicht in eine Live-Laufzeit eingebaut. Es liest ausschließlich vorhandene Dateien. Eingaben: `RuntimeDirectory`, `StatusFile`, `SnapshotResponseFile`, `PdfFile` und die ausdrückliche Bestätigung `ConfirmSyntheticPreparation`. Beispiel für einen späteren, ausdrücklich gestarteten Vorbereitungsschritt mit bereits vorliegenden Belegen:

```powershell
.\scripts\Prepare-C5Matrix.ps1 -RuntimeDirectory 'C:\CitaviTests\C5' -StatusFile '<gebundene-status.response.xml>' -SnapshotResponseFile '<gebundene-snapshot.response.xml>' -PdfFile 'C:\CitaviTests\C5\imports\synthetic.pdf' -ConfirmSyntheticPreparation
```

Die Platzhalter werden später aus dem gebündelten Leseablauf ermittelt; keine manuelle Suche nach IDs ist vorgesehen. Noch kein Startbefehl für einen echten Lauf. Erforderlich sind ein ausdrücklich bestätigtes Projekt mit Präfix `CitaviBridgeTest-C5-`, sauberer SDK-Status, belegte fehlende dauerhafte Speichersperre und zwei eindeutige Basisbücher `Citavi Matrix 001`/`002` mit den erwarteten synthetischen Autoren. Ein neues Namensetikett entsperrt niemals die alte Cloud-ID. Keine unbestätigte neue Testidentität oder Laufzeit anlegen.

Ausgabe: genau ein neues `C5-Eingaben` direkt im gewählten Laufzeitordner. `Matrix.json` enthält Projekt-/Sitzungsbindung, Quellbeleg- und Eingabehashes, sieben Vorschläge und fünf noch auszuführende Undo-Paare. Personenobergrenze: ausdrücklich 20 betroffene Titel, vor jeder tatsächlichen Anwendung durch den echten SDK-Plan vollständig zu prüfen. Jeder Fall bleibt `not-started`, alle SDK-Plan-/Auftrags-IDs und Web-Beobachtungen bleiben leer. XML/JSON-Text wird nicht als Code ausgeführt. Keine Quelle wird gelöscht oder verändert; ein vorhandener Ausgabeordner wird nicht überschrieben. Nach fehlgeschlagener teilweiser Dateivorbereitung entsteht kein erfolgreiches Matrixmanifest; Reste werden nicht automatisch gelöscht.

Diese Dateien sind **Eingabevorschläge**, keine Schreibfreigabe und kein unveränderlicher SDK-Plan. Erst `plan` liest später frische Altwerte/Personenverknüpfungen und liefert den zu prüfenden Planhash. Vor jeder Anwendung bleiben passender Archivbeleg, Checkbox, Hashprüfung und separates Save Pflicht. Fehlende oder dauerhaft gesperrte C5-Statusbelege werden bereits bei der Offline-Vorbereitung abgewiesen. Der Vorbereiter kann keine Sperre zurücksetzen.

Die sieben normalen Skalarfelder werden gemeinsam geprüft; CitationKey benötigt wegen seines Modus eine eigene Operation. Jede der drei Personenarten wird nach Web-Prüfung durch ihren eigenen Journal-Undo zurückgenommen, bevor die nächste beginnt. Kategorien und Import bleiben als erwartete synthetische Ergänzungen erhalten; kein Löschen und kein behaupteter Null-Diff für das gesamte Projekt. Der PDF-Import ist zuletzt vorgesehen. Sein separates Save gehört noch zum selben Plan; vor einem weiteren Plan ist wegen der neuen Titelzahl ein neues Archiv erforderlich. Kategorienzuordnung/-umbenennung müssen anschließend aus frisch gelesenen Kategorie-IDs vorbereitet werden. Kein automatisches Wiederholen, keine neue G4-Netz-/Absturzrunde aus diesem Ablauf ableiten.

Die Ausführungssteuerung ist inzwischen als separat bestätigter Testablauf implementiert (folgender Abschnitt); die Live-Abnahme bleibt offen. Eine manuelle Web-Aussage darf nicht in `remoteVerified=true` umgedeutet werden; Beobachtungszeitpunkt erst bei der tatsächlichen Prüfung erfassen.


### C5-Schrittsteuerung: nur Testmodus, noch nicht live bereitgestellt

`C5-Matrix.ps1 -RuntimeDirectory <Laufzeit>` zeigt standardmäßig nur den Ablaufstand (`Inspect`). Kein Request und kein neuer Laufordner. Es liest das vorhandene `C5-Eingaben/Matrix.json`, prüft Quell-/Eingabehashes und zeigt den Manifesthash. Jede andere Aktion benötigt `-ConfirmSyntheticC5Run` und diesen expliziten `-ManifestSha256`. Der Controller wird noch nicht in eine Live-Laufzeit kopiert; die folgenden Schnittstellen sind technische Dokumentation, keine aktuelle Startanweisung.

| Aktion | Wirkung / Freigabe |
| --- | --- |
| `Plan` | Frischen SDK-Plan für genau den nächsten Vorwärts- oder Rücknahmefall erstellen. Planfile und SHA zur vollständigen Prüfung ausgeben; kein Apply/Save. |
| `Apply -ApprovedPlanSha256 <geprüfter Hash> -ArchivePath <Archiv>` | Vorher neue Statusprüfung, dann genau eine Anwendung des gespeicherten Plans. Die echte Archivprüfung bleibt im vorhandenen C5-Planhelfer. |
| `Save` | Neue Statusprüfung und genau ein getrenntes Save zum angewendeten Plan. Keine automatische Speicherung und keine Wiederholung. |
| `Observe -ObservedPlanSha256 <Plan-SHA256> -ObservationOutcome <matched|missing|different|not-checked> -Observation <Nutzerangabe> -ObservedAtUtc <tatsächlicher UTC-Zeitpunkt>` | Nach dem Save eine Nutzerbeobachtung als unreviewed-Daten erfassen. Keine automatische Uhrzeit und keine Serverbestätigung erfinden. Nur ein ausdrücklich als passend bestätigter Befund zum aktiven Plan schaltet den Undo-Plan oder den nächsten Fall frei. |
| `RestartCompare -NewSessionToken <ausdrücklich gewählte neue Sitzung>` | Erst am Ende: dieselbe Projektbindung und neuer Makrostart; ausschließlich gegen gespeicherten Planstand vergleichen. Kein automatischer Sitzungs-/Baselinewechsel. |

Jede Anfrage ist an den expliziten SessionToken und ProjectKey gebunden. Der Controller verwendet feste `Invoke-CitaviBridge.ps1`-/`C5-Plan.ps1`-Einstiege; er folgt keinem neuen Sitzungspointer. Kein freier Befehl aus JSON/XML, keine SDK-, Netzwerk-, Prozess-, Lösch- oder Checkboxfunktion. Diese Brücke kann dennoch durch Citavi selbst synchronisieren; fehlendes explizites Save beweist keine Nichtpersistenz.

Ist nur die Checkbox aus, bleibt Apply/Save vor dem Schreibversand im selben Schritt stehen. Der Nutzer schaltet sie manuell ein und führt den noch nicht versandten Schritt aus. Nach einem möglicherweise versandten fehlgeschlagenen/unklaren Auftrag gilt das ausdrücklich nicht: Stopp, kein Retry oder Reset. Inspect bleibt lesend; feste Hinweise enthalten keinen fremden Fehlertext.

Das Append-only-Ledger unter `C5-Eingaben/C5-Lauf` enthält eine hashverkettete Ereignisfolge, vorher gespeicherte Anfrageabsichten, rohe Antwortdatei-Verweise/Hashes, dynamische Kategorieeingaben und Snapshot-Hashes. Ein exklusives Dateilock verhindert paralleles Fortschalten. Ein unvollständiger letzter Eintrag/Pointer, fehlende oder veränderte Antwortdatei sowie ein offener Anfragezustand stoppen; Reste werden nicht automatisch entfernt. Hashes sind nachvollziehbare Bedienhürden, keine kryptografische Identität gegen einen lokalen Betreiber, der alle Dateien absichtlich neu fälscht.

Die Reihenfolge ist fest: Feldbatch -> eigenes Undo; CitationKey -> eigenes Undo; Personenname/Rolle/Merge jeweils mit eigenem Undo; Kategoriepfad -> frisch gelesene Zuordnung -> frisch gelesene Umbenennung; zuletzt ein neuer Titel mit einer neuen synthetischen PDF. Kein bereits angehängtes Test-PDF ungeprüft wiederverwenden. Nach dem Importsave bleibt vor einem weiteren Plan ein neues Archiv nötig. Kategorien und Import verbleiben als erwartete synthetische Ergänzungen, es gibt keinen Lösch-/Null-Diff-Trick. Aktuelle Grund- und Personenobergrenzen bleiben durch den Kernel erzwungen.

Der Endzustand heißt `workflow-recorded-unreviewed`: SDK-Schritte und Nutzerangaben sind protokolliert, nicht als bestanden gewertet. `remoteVerified`, `independentVerificationComplete` und `gatePassed` bleiben false. Die spätere Auswertung muss tatsächliche SDK-/Web-Belege unterscheiden. Original-Konfiguration und -Schreiben bleiben gesperrt.

### Zusammenhängende C5-Offlineprüfungen mit einem Befehl

```powershell
powershell.exe -NoProfile -File .\scripts\Test-Bridge.ps1 -C5Only -TestRoot 'C:\CitaviTests\C5-Pruefung'
```

TestRoot muss neu und kurz sein. Dieses Kommando prüft nur die C5-Komponenten und die drei Makrokonfigurationen, ohne eine Live-Laufzeit bereitzustellen. Für den allgemeinen Gesamtlauf den Schalter weglassen. Die Abnahme in Citavi/Word/Web wird durch keinen Unit-Test ersetzt.


Plan- und Archiv-XML bleiben beim Einbetten unverändert. Explizit leere Altwerte behalten ihre XML-Darstellung. Dadurch stimmen Planhash, Auftragsnutzlast und Planjournal auch beim separaten Speichern überein.

Beim separaten, gebundenen Save darf die numerische Cloud-Revision im root Changeset-Attribut vorwärtslaufen, wenn die ConnectionIdentifier auf beiden Seiten dieselbe gebundene Cloud-ID ist und der sonstige Snapshot unverändert bleibt. Die Vergleichsausnahme öffnet keine bestehende Sperre. Apply und Neustartabgleich verlangen weiterhin den unveränderten Stand. Ein Revisionswechsel belegt keinen erfolgreichen SDK-Save und keine Web-Rücklese.

### Befunde aus dem Astra-Review

- Offene oder ungeklärte PDF-Versuche stehen vor dem nativen Auftrag im projektweiten Ledger. Beim Neustart bleibt die Sperre auch ohne die Belegdateien der ursprünglichen Laufzeit bestehen. Ein passender Snapshot hebt sie nicht auf.
- Die Erstbindung ist im Status separat ausgewiesen. Nur mit explizit aktiver Schreibfreigabe und geprüftem Plan kann Apply den ersten Abgleich auslösen. Ein Wiederanlauf mit gespeichertem Plan erfordert einen separaten Abgleich. Ein offenes oder ungeklärtes Save-Ticket verhindert weitere Apply-Aufträge.
- Ursprungssitzung und Anfrage-ID gehören zum Planhash. Eine Rücknahme kann in einer neuen Sitzung neu geplant werden und ihr geprüftes Ursprungsjournal behalten.
- Das lokale Vertrauensmodell für Archiv- und Identitätsbelege bleibt bestehen. Die separat bestätigte Test-ID muss aus einer unabhängigen Sichtprüfung stammen. Das Skript führt diese Sichtprüfung nicht selbst durch. Ein lokaler Beleg belegt keine Serverbestätigung.
- Bei Teilanlage zeigt Inspect vorhandene Belege als Stoppzustand an. Es gibt keine automatische Wiederholung.

### C5-Start: eine Bedien-Datei, noch keine Laufzeitfreigabe

`Start-C5Matrix.ps1 -RootDirectory <Testordner> -Action Prepare -PdfFile <neue synthetische PDF>` erzeugt ausschließlich ruhende Dateien: `Bruecke/C5-Start.ps1`, `Bruecke/Diagnose/C5-Identitaet.cs`, `C5-Test.pdf` und das zugehörige `C5-Start.json`. Kein Citavi-Start, keine Projektöffnung, keine Identitätsabfrage oder C5-Cloudkonfiguration. Alle Ziele müssen neu sein. Die erzeugte Bedien-Datei ist der einzige spätere Einstieg; normale Anwender brauchen weder Cloud- noch Titel-IDs abzutippen.

| Aktion am erzeugten C5-Start.ps1 | Grenze |
| --- | --- |
| `Inspect` (Standard) | Nur Dateien prüfen/lesen. Vor Identifikation: needs-user-identity-inspection; nach Einrichtung: Hinweis zum manuell zu startenden Makro; nach Sammlung: Workflowstatus. |
| `Configure -ArchivePath <frisches Archiv> -ConfirmedTestCloudId <separat bestätigte Test-Cloud-ID> -ConfirmSyntheticC5Binding` | Nur Offline-Dateieinrichtung. Exakte C5-Identität, Schreibrecht, sauberer Cache, synthetische Basis und Zeitbeleg maximal24Stunden; eine gültige getrennte Original-Identitätsquittung ist Pflicht und eine Übereinstimmung blockiert. Die separat bestätigte Test-ID muss mit dem Cachebeleg übereinstimmen. Archiv-CRC/SQLiteheader/Name/Archivzeit geprüft und gegen Änderung gesperrt. Titel-/PDF-ID-Mapping bleibt bis zum echten Plan ausdrücklich ungeprüft. |
| `Collect -ConfirmSyntheticC5Run` | Erst nach tatsächlichem Makrostart. Genau status/snapshot in einer explizit gebundenen Sitzung; Ein expliziter Checkboxwert AUS ist Pflicht. Dauerhafte Quittung vor Versand; vorhandene/fehlgeschlagene Sammlung nicht wiederholen. Anschließend sieben Eingabevorschläge, kein Apply/Save. |
| Plan/Apply/Save/Observe/RestartCompare | Unveränderte Weiterleitung an den bestehenden C5-Controller; dessen Hash-/Archiv-/Checkbox-/Session- und Unknown-Regeln bleiben Pflicht. |

Der Starter bindet den Quellstand und die vorbereiteten Dateien per SHA256. Änderungen verlangen eine bewusste neue Vorbereitung, keine automatische Aktualisierung/Überschreibung. Die Identitätsdatei liest nur das bereits geöffnete exakt benannte C5-Cloud-Testprojekt und revalidiert den Cachezustand. Sie verwendet keine SDK-Mutation oder direkte Serverfunktion und schreibt einen neuen Cachebeleg genau einmal; ein alter/teilweiser Beleg bleibt erhalten. Kein Originalmodus. Die Quelldatei und die Bridge-/MCP-Laufzeiten bleiben getrennt; der abgenommene Fallback9.3 wird nicht ersetzt.

Die optional neue Test-PDF kann außerhalb des Repositorys erzeugt werden:

```powershell
python .\scripts\make_pdf_preservation_fixture.py --output '<neuer-Pfad-außerhalb-des-Repositorys>.pdf' --case-marker C5_unique_marker
```

Marker:1–40 ASCII-Buchstaben/Ziffern/Unterstrich/Bindestrich; pro neuem Import einen neuen Marker wählen. Ohne Marker bleibt die bisherige deterministische Fixture unverändert. Python/PDF-Bibliotheken werden nur für die optionale Asseterzeugung gebraucht; der Starter und die Brücke benötigen sie nicht. PDF-Prüfungen bleiben getrennt von SDK-/Serverbelegen.

---

## Stand 10.0-rc26: Originalmodus, 4-Phasen-WAL, Relationsbefehle, `convert-commentary` und `rebaseline-write-state`

### 1. Original-Schreibmodus (`CloudOriginalWrites`, ab `10.0-rc1`, geprüft in `10.0-rc20`–`10.0-rc26`)

- `Initialize-CloudBridge.ps1 -EnableCloudOriginalWrites` erzeugt eine fest gebundene Original-Laufzeit nur nach Prüfung einer unterzeichneten Freigabedatei (`FREIGABE-ORIGINAL.json` mit `status="authorized"`, `originalWritesAuthorized=true`, `originalConfigurationAllowed=true`, bestätigten Toren G1–G5 und passender Cloud-ID/Projektname) sowie ausdrücklicher Bestätigung (`-ConfirmOriginalProjectName`).
- Das Brückenfenster zeigt sichtbar `CLOUD ORIGINAL` und setzt die Schreib-Checkbox nach jedem ausgeführten Plan und nach jedem `save` automatisch auf **AUS** zurück.
- Konfigurierbare harte Obergrenzen (`planMaxFieldChanges`, `planMaxCategoryActions`, `planMaxAffectedReferences`, höchstens ein Importdatensatz je Auftrag) werden im Makro fail-closed durchgesetzt.
- Jeder Schreibplan verlangt einen geprüften Archivbeleg von `Pruefe-Planarchiv.ps1` / `Sicherung-pruefen.ps1` (`.ctv6archive` mit Anhängen, höchstens 24 Stunden alt, keine Zukunftszeitstempel, SHA-256-Bindung, Titelzahl passend zum aktuellen Projektstand). Bei Neuimporten (`N -> N+1`) sichert das frische Vorher-Archiv (`N`) die Neuanlage bis einschließlich des internen PDF-Upload-Saves ab; für den separaten Abschluss-`save` ist das neue `N+1`-Nachher-Archiv Pflicht.

### 2. 4-Phasen-WAL und asynchrone Cloud-Save-Commit-Erkennung (`10.0-rc13`–`10.0-rc20`)

- Citavi Cloud kann Änderungen asynchron erst Sekunden nach `SaveAsync()` auf dem Server committen (`Changeset` +1) oder vor `BeginSave` einen revisionssteigernden Hintergrund-Sync ohne Datenänderung ausführen.
- `BeginSave` pinnt deshalb `saveBeforeChangeset` im Planbeleg (`write-<PlanId>.xml`, geschützt über `activeAttemptSha256`). Ein synchroner Save-Commit setzt dauerhaft `saveCommitObservedPlanId` / `saveCommitObserved="true"`.
- Ein einmaliger nachlaufender Commit (`+1 Changeset`, bei Vor-Save-Sync nur mit striktem `<ModifiedOn>`-Fortschritt an berührten Entitäten und bit-identischen unberührten Daten) wird über ein **4-Phasen-Write-Ahead-Log** persistiert:
  1. Phase 1: WAL-Absicht (`pendingCommitPlanId`, `pendingCommitPlanSha256`, `comparisonRequired="true"`) atomar in `cloud-write-safety.xml` speichern.
  2. Phase 2: Neuen Planstand atomar und SHA-256-geprüft nach `safety-plan-<PlanId>-postcommit.xml` schreiben (Vorstand bleibt als `safety-plan-<PlanId>-precommit.xml` erhalten).
  3. Phase 3: Atomarer Commit-Punkt in `cloud-write-safety.xml` (`planFileSha256=H_new`, `preCommitPlanId`, `preCommitPlanSha256=H_old`).
  4. Phase 4: `safety-plan.xml` installieren und `postcommit.xml` nach exakter Hash-Prüfung entfernen.
- Bei Prozessabbruch oder Dateisperre rollt `RecoverPendingPlanCommit` sowohl beim Neustart als auch sitzungsintern in `Compare` ausschließlich nach exakter Hash- und XML-Prüfung vorwärts. Mehrdeutige Altpläne ohne `saveBeforeChangeset` mit `before > planBeforeRev` scheitern fail-closed mit `PLANABWEICHUNG`.

### 3. Relationsbefehle & mehrstufige Kommentar-Umstellung (`RelationEdits`, `10.0-rc1`, `10.0-rc21`–`10.0-rc25`)

- **`merge-periodicals`**, **`set-reference-periodical`** und **`set-parent-reference`** ändern Zeitschriften- und Elternwerk-Verknüpfungen über zweistufige Pläne (ohne Löschen) mit exakter Sollwertprüfung in `VerifyCheckpointDiff` und sitzungsübergreifendem **`undo-relations`**.
- **`convert-commentary`** (`rc21`–`rc25`) wandelt einen oder mehrere Gesetzeskommentare (`BookEdited` / `CollectedWorks` -> `LegalCommentary`) samt zugehörigen Beiträgen (`Contribution` -> `ContributionInLegalCommentary`) und optional anzuhängenden Waisen in einem einzigen, hashgebundenen Plan um:
  - Ausführung als 3n+1 Einzelschritte (`Detach` -> `ParentType` -> `ChildType` -> `Reattach`), jeder Einzelschritt im Relationsjournal (`*.relations.xml`) mit `ReferenceContentSha256` protokolliert und einzeln verifiziert.
  - Bei jedem Fehler erfolgt ein schrittweises Rückwärts-Rollback im Speicher; bei `ShortTitleUpdateType=Automatic` wird eine durch Citavi beim Typwechsel ausgelöste automatische Kurztitel-Aktualisierung gegen `BuildAutoShortTitle()` verifiziert zugelassen, während jeder echte Feldverlust sofort stoppt und zurückrollt.
  - Vollständige Rücknahme über `undo-relations` mit Herkunftsprüfung (`provenance`) und exakter Diff-Prüfung.

### 4. Archivgeprüfter Neuabgleich (`rebaseline-write-state`, `10.0-rc24` & `10.0-rc26`)

- Nach regulärer manueller Bearbeitung im Citavi-UI (zwischen geschlossenen Brückensitzungen) oder nach einem abgebrochenen Nicht-Import-Lauf (`failed-or-unknown` ohne gesetzte `PermanentSaveBlocked`-Dauersperre) weicht der aktuelle Projektstand vom zuletzt gespeicherten Planstand ab.
- `rebaseline-write-state` erlaubt ein ausdrückliches, archivgestütztes Neu-Verankern der Schreibbasis gegen ein frisch geprüftes Projektarchiv (< 24 h, inkl. Anhänge, SHA-256- und Titelzahl-Abgleich) und speichert den neuen Snapshot als bestätigte Baseline in `cloud-write-safety.xml`.
- Bei aktiver `PermanentSaveBlocked`-Dauersperre (z. B. nach unklarem Import-/PDF-Upload-Ausgang) wird `rebaseline-write-state` weiterhin ausnahmslos und dauerhaft abgewiesen.
- Zusätzliche Erholung in `10.0-rc25`: Bei einem exakten `CompareForRecovery` gegen den unveränderten Ausgangsstand nach einem Nicht-Import-Fehlversuch wechselt `activeOutcome` sauber auf `recovered-exact` (`comparisonKind="exact-after-failed-attempt"`).
