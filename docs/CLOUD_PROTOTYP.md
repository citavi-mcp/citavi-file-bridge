# Cloud-Prototyp – Identität und Zugriffsgrenzen

Aktueller Fallback: `bruecke-9.3`, lokal und am Cloud-Testprojekt lesend
abgenommen. Schreiben ins Cloud-Original bleibt gesperrt. Die nachfolgenden
älteren Prototypnachweise ersetzen keine Original-Freigabe.

Version 9.4 erweitert Schreiben ausschließlich in bestätigten
Cloud-Testprojekten. Die synthetischen Importfälle sind SDK-seitig live
bestanden; G1–G3 einschließlich Wiederherstellung und unabhängiger Server-Rücklese
sind abgeschlossen. G4-Fehlermatrix und G5-Originalfreigabe bleiben offen.
`import-record` verwendet denselben asynchronen Importkern
wie lokal und den eingebundenen `CloudAttachmentUpload`-Baustein. Vor jedem
SDK-Mutationsschritt wird die gebundene Identität/Schreibberechtigung erneut
geprüft; während des Wartens wird auch die aktuelle Checkbox berücksichtigt.
Der ReadOnly-Zweig und die Namensregel bleiben unverändert wirksam.

Vor dem ersten SDK-Upload wird die kontrollierte Rücknahme neuer Metadaten
versucht. Ab Uploadbeginn werden bei einem Fehler keine Objekte automatisch
entfernt: `unknown-after-sdk-attempt`, Journal mit angelegten Objekten und
Uploadbeleg. Eine erneute PDF-Anforderung für denselben Titel/Hash wird anhand
der früheren Importjournale als möglicher Doppelversuch abgewiesen. Die
SDK-Uploadwartezeit kann das Clientlimit von 120 Sekunden überschreiten.
`Pruefe-Auftrag.ps1` liest deshalb Antwort/Journal desselben Auftrags auch
während einer noch offenen Verarbeitung; es sendet und wiederholt nichts.
Die ursprünglichen 55 Uploadbaustein-Prüfungen bleiben Bestandteil der Suite.
Die Originaltore G1–G3 sind bestanden; G4/G5 bleiben offen.
Die folgenden Abschnitte erläutern die Werkzeuge und historische Zwischenstände.

## Original ausschließlich lesend identifizieren (AP-C1)

`src/CloudIdentityInspection.cs.in` ist eine separate Vorlage, kein Umbau
des eingefrorenen Brückenkerns. Vor dem Einsatz werden ausschließlich die
Platzhalter `{{PROJECT_NAME_LITERAL}}` und `{{EVIDENCE_FILE_LITERAL}}` durch
C#-Verbatim-Stringliterale ersetzt (eingebettete Anführungszeichen verdoppeln).
Das erzeugte Makro gehört direkt in den privaten Diagnoseordner; die aktuelle
XML-Ausgabe in die privaten Nachweise. Keine echte Projekt-ID in die Vorlage.

Das Makro prüft Cloud-Typ, exakten Namen, initialisierte übereinstimmende
Cloud-IDs, SDK-Leseberechtigung und sauberen Zustand vor und nach dem Lesen.
Es zeigt Name, Cloud-ID, Berechtigung und Titelzahl. Es ruft weder Speichern
noch Import/Mutation oder direkten Serverzugriff auf und erzeugt keine
Schreibkonfiguration. Die XML-Datei enthält `readOnlyInspection=true`,
`projectMutationAttempted=false`, `readScope=cloud-sdk-cache` und
`remoteVerified=false`. Die Datei wird atomar ersetzt; kein Archiv angelegt.

Erst nach Bestätigung von Name/Titelzahl durch den Nutzer wird mit dem
bestehenden `Initialize-CloudBridge.ps1` eine gesonderte **CloudReadOnly**-
Laufzeit für die exakt gelesene ID erzeugt, ohne Schreibschalter. AP-C1 verlangt
danach vollständige paginierte Liste, Feldstichproben, zwei inhaltlich gleiche
Snapshots, Zeitmessung, saubere SDK-Flags und abgewiesenen Schreibversuch.
Die Auswahl Citavi Web/zweiter Rechner ist lediglich die Vorbereitung der
späteren unabhängigen Server-Rücklese; SDK-Lesen beweist sie nicht.

## Wiederherstellung vorbereiten (AP-C2)

Die technischen Vorbereitungen sind von den noch offenen Live-Toren getrennt.
`scripts/Prepare-CloudMatrix.ps1 -OutputDirectory <neuer Ordner> -PdfPaths <drei synthetische PDFs>`
erstellt nur Dateien: 50 einzelne Importdatensätze mit Notizen und zehn
synthetischen Personen, drei Kategorienpfade, drei unveränderte PDF-Kopien
und ein Manifest mit SHA-256 je Eingabe. Das Ziel muss neu sein; es gibt keine
automatische Wiederholung, Projektöffnung oder Cloud-Verbindung. Die Daten
sind noch kein angelegtes Matrixprojekt. Der Fallback 9.3 blockiert weiterhin
Cloud-Import; die 9.4-Erweiterung ist ausschließlich im bestätigten Testmodus
vorbereitet. Für die tatsächliche Befüllung ist der anschließende abgesicherte
Live-Ablauf erforderlich. Echte Word-Zitate entstehen erst durch
das Citavi-Add-in mit den tatsächlich vergebenen Titel-IDs, keine fingierten
Word-Feldcodes.

`scripts/Sicherung-pruefen.ps1 -ArchivePath <Archiv> -ReportPath <neue JSON-Datei>`
liest ein ZIP-Archiv, ohne es zu entpacken oder eine Datenbank zu öffnen.
Die Prüfung verlangt genau eine `.ctv6` mit SQLite-Dateikopf, zählt Dateien
unter `Citavi Attachments`, prüft die CRC jedes Eintrags und protokolliert
SHA-256 für Archiv, Datenbank und Anhänge. Vorhandene Berichte werden nicht
überschrieben. Pfadtraversal, absolute Pfade, normalisierte Namenskollisionen,
symbolische Links, Verschlüsselung, ZIP64, mehrteilige Archive und beschädigte
Daten werden abgewiesen. Standardgrenzen: 10000 Einträge, 1 GiB entpackte
Daten, Kompressionsverhältnis 1000; Grenzen sind als Parameter einstellbar.

**Grenze:** Dateikopf und CRC beweisen weder vollständige SQLite-Integrität
noch erfolgreiche Wiederherstellung. `titleCountVerified=false` bleibt
ausdrücklich sichtbar. Die Titelzahl wird dadurch nicht attestiert. ZIP64
ist noch nicht unterstützt. Unbekannte Archivvarianten werden abgewiesen,
nicht ungeprüft als Sicherungsbeleg akzeptiert. Vor einer Originalfreigabe
muss der gesamte echte Archiv-/Word-Rückweg am Testprojekt geprüft sein.

Verbindliche Nutzerentscheidung vom 9. November 2026: Die Anfrage an den
Citavi-Support wird nicht gestellt. Es gibt keine weitere Nachfrage oder
Erinnerung. Der frühere Entwurf ist verworfen und als historischer Beleg
privat aufbewahrt. Support und die Citavi-7-Tage-Sicherung zählen weder als
belegter Rückweg noch als Sicherheitsnetz.

G2 ist bestanden. Der einzige belegte Rückweg ist **Archiv -> lokale Kopie ->
neues Cloud-Projekt**, mit neuen Titel-IDs und Word-Neuverknüpfung. Änderungen
nach dem letzten Archiv gehen verloren. AP-C5 muss vor jedem Original-Schreiben
ein geprüftes Archiv mit Anhängen und passender Titelzahl verlangen, höchstens
24 Stunden alt. Originalmodus und Freigabe sind noch nicht implementiert.

## Frühere Prototypnachweise

Die Cloud-Fassung ist ein ausdrücklich konfigurierter Prototyp. v9.1 wurde im eigenen synthetischen Cloud-Testprojekt lesend und schreibend geprüft, einschließlich Feldänderung/Undo, Kategorien und separatem SDK-PDF-Upload. Die v9.2-Nacharbeit ist bislang automatisiert geprüft, nicht live geladen. Cloud-Wiederöffnen und unabhängige Serverrücklese bleiben offen. Die früheren Saves belegen SaveAsync und saubere SDK-Flags; `CompletedAndHold` gehörte zum Anhangstask, kein Save-Task wurde exponiert. Der normale Cloud-Import ist weiterhin gesperrt.

v9.2 trennt `saveAsyncCompleted`, `sdkStateClean`, vor/nachher exponierte Tasks und `saveTaskObserved`. `sdkSaveCompleted=true` ist ausdrücklich nur `SaveAsync` plus sauberer SDK-Zustand; ohne beobachteten Task gibt es keinen BackgroundTask-Abschlussbeweis. Ergebnisse bleiben `remoteVerified=false`. Siehe [Reviewnacharbeit](NACHARBEIT_CLAUDE_V92.md).

## Einrichtung ohne Cloud-Zugriff

`scripts/Initialize-CloudBridge.ps1` erzeugt ausschließlich lokale Makro-, Client- und Restore-Dateien. Das Skript meldet sich nicht bei Citavi an, sucht keine Projekte, öffnet keine Datenbank und verändert kein Cloud-Projekt. Eine lokale `.ctv6` ist nicht erforderlich.

Erforderliche Angaben sind `-CloudProjectId`, `-ProjectName` und `-RuntimeDirectory`. Die Cloud-ID ist eine explizite Citavi-Cloud-Kennung mit dem strikten Muster `\A[a-z][a-z0-9]{30,60}\z`: 31–61 Zeichen, kleingeschrieben, erstes Zeichen ein Buchstabe. Auch ein nachfolgender Zeilenumbruch wird abgewiesen. Sie ist **keine GUID**, kein lokaler Pfad und kein Projektname. Die Einrichtung normalisiert oder errät die ID nicht. ID und tatsächlichen Namen vor einem späteren Makrostart anhand verlässlicher Projektinformationen prüfen.

Das folgende Beispiel verwendet eine rein synthetische ID und verbindet sich mit keinem echten Projekt:

```powershell
$syntheticId = 'h' + ('1' * 30)
.\scripts\Initialize-CloudBridge.ps1 `
  -CloudProjectId $syntheticId `
  -ProjectName 'Synthetic Cloud' `
  -RuntimeDirectory 'C:\CitaviTests\cloud-readonly'
```

Zusätzlich möglich: `-ImportSourceDirectory` und `-CategoryRootName`. Der Importordner wird andernfalls als `imports` unter dem Laufzeitordner angelegt. Wie bei der lokalen Fassung gilt das 130-Zeichen-Budget für `bridge-data`; vorhandene abweichende generierte Dateien werden vor dem Schreiben abgewiesen. Konfigurationstext bleibt durch Base64-Literale und Parserprüfung reine Daten, auch mit typografischen Anführungszeichen.

## Standard ist ReadOnly

Cloud-Konfigurationen starten mit `cloudWritesEnabled=false`. Der erzeugte Client erlaubt nur `status`, `list`, `get-field` und `snapshot`. Feld-, Import-, Kategorie-, Undo-, Restore- und Save-Aufträge werden im ReadOnly-Modus vor dem Versand abgewiesen. Zusätzlich muss das Makro seine eigenen Projekt- und Schreibkontrollen durchsetzen.

Die Projektbindung lautet `projectType=DesktopCloud` und `projectPath=cloud:<exakte ID>`. Die logische Cloud-ID wird ordinal und unter Beachtung der Groß-/Kleinschreibung verglichen. Ein gleich benanntes Projekt mit anderer ID oder ein lokales Projekt wird nicht akzeptiert. Eine aktuelle Sitzung und der zugehörige Projekt-Key bleiben bei jedem Aufruf erforderlich. Die v9-Fähigkeit `attemptProtocol=1` muss im Manifest vorliegen; ein alter Makrostand wird vor dem Versand abgewiesen.

## Schreibprototyp nur für eine ausdrücklich bestätigte Cloud-Testkopie

Zum Erzeugen einer schreibfähigen Testkonfiguration sind **beide** Schalter und der exakte Namenspräfix erforderlich:

```powershell
.\scripts\Initialize-CloudBridge.ps1 `
  -CloudProjectId $syntheticId `
  -ProjectName 'CitaviBridgeTest-Synthetic' `
  -RuntimeDirectory 'C:\CitaviTests\cloud-write-test' `
  -EnableCloudTestWrites `
  -ConfirmCloudTestProject
```

Ohne Bestätigung oder ohne den groß-/kleinschreibungsgenauen Präfix `CitaviBridgeTest-` wird die Erzeugung abgewiesen. Diese Namensregel ist eine Schutzschranke für die bewusste Auswahl, kein automatischer Nachweis einer Projektkopie. Die ID muss tatsächlich zu einer separaten Testkopie gehören. Es gibt keine Einrichtung zum automatischen Schreibzugriff auf das Cloud-Original. Die Schreibfreigabe im Brückenfenster bleibt zusätzlich erforderlich.

Die Konfiguration enthält unter anderem Cloud-ID, Typ, logischen Pfad, Schreibmodus, Quellordner und die erfolgte Testprojektbestätigung. Generierte Einstellungen und Sitzungsdaten sind privat und gehören nicht in GitHub.

## Tests und Freigabegrenzen

```powershell
powershell.exe -NoProfile -File .\scripts\Test-Bridge.ps1
```

Der Runner umfasst die lokalen Regressionen sowie Cloud-Konfiguration, Client, gemeinsamen Importkern und Uploadbaustein. Die Tests verwenden Dateisimulatoren, synthetische IDs und isolierte SDK-Projekte mit eingespritztem Backend. Ein erfolgreicher simulierter Schreibauftrag beweist keine erfolgreiche Cloud-Änderung. Der aktuelle 9.4-Testmodus implementiert `import-record` mit SDK-Upload; seine reale Cloud-Abnahme steht aus. Im ReadOnly-Modus und am Original bleibt Schreiben gesperrt.

Vor einem Echtbetrieb müssen unter anderem reale Projektbindung, Berechtigungen, konkurrierende Änderungen, Synchronisierung, PDF-Upload, Speichern/Wiederöffnen und Fehler-/Rücknahmepfade auf einer separaten Cloud-Testkopie geprüft werden. Ein erfolgreiches `SaveAsync` allein ist kein unabhängiger Nachweis, dass eine Datei auf einem zweiten Gerät vollständig verfügbar ist.

## Gebündelte Prüfungen für die Live-Abnahme

Die folgenden Helfer werden mit einer neuen eigenständigen Laufzeit erzeugt.
Bestehende 9.3-Laufzeiten bleiben unverändert. Einstellungen und alle Berichte
sind privat; sie gehören nicht ins Repository. Jeder Lauf stoppt bei einer
Abweichung. Vorhandene Ergebnisdateien werden nicht überschrieben; es gibt
keine automatische Fortsetzung, Rücknahme oder Wiederholung.

**Original nur lesen (AP-C1):** Nach der menschlichen Identitätsbestätigung
die CloudReadOnly-Laufzeit für die tatsächlich gelesene ID erzeugen und deren
Makro starten. Ein Aufruf bündelt vollständige Paginierung, drei
Titelstichproben (erster/mittlerer/letzter), zwei getrennte kanonisch gleiche
Snapshots, Status vor/nachher und einen vor Veröffentlichung abgewiesenen
`save`-Versuch:

```powershell
& 'C:\CitaviTests\Lesen\Lesetest.ps1'
```

`Lesetest.json` nennt Laufzeiten, Sitzung, Titelzahl, Snapshotpfade und Hashes.
Ein Erfolg lautet `read-test-passed`, weiterhin `remoteVerified=false` und
`userIdentityConfirmed=false`. Der Test ersetzt keine menschliche Prüfung
von Projektname/Titelzahl und keine Citavi-Web-Rücklese. Standardlimit:
10000 Titel, 200 je Seite, höchstens 20 Sekunden je Dateiclient-Aufruf.

**Neue Testmatrix befüllen (AP-C2):** Zuerst in Citavi ein separates leeres
Cloud-Projekt `CitaviBridgeTest-Matrix` erstellen, dessen eigene ID prüfen,
die CloudTestWrites-Laufzeit an diese ID binden und das 9.4-Makro starten.
Der bereits vorbereitete Ordner `Fixture` muss unmittelbar darin liegen;
`ImportSourceDirectory` muss auf `Fixture\imports` zeigen. Dann:

```powershell
& 'C:\CitaviTests\Matrix\Matrix-befuellen.ps1' -ConfirmSyntheticMatrixSeed
```

Vor dem ersten Import prüft der Helfer alle Datensatz-/PDF-/Kategorienhashes,
Modus, exakten Namen, sauberen SDK-Zustand und leere Titel-/Personen-/
Kategorienbestände. Er importiert 50 Datensätze einschließlich drei PDFs,
liest jeden Titel zurück, speichert ausdrücklich nach jedem Import, legt
die Kapitelpfade an und ordnet alle 50 Titel zu. Der Abschluss-Snapshot muss
50 Titel mit exakten Jahres-/Notizwerten, zehn Personen mit den jeweiligen
Autorrollen sowie drei verschiedene Kapitelziele mit passenden Namen und
genau den geplanten Zuordnungen enthalten. Für jeden der drei PDF-Importe
sind zusätzlich SDK-Anhangsanzahl, Hash, verified und gültige eindeutige
Location-ID vorgeschrieben; bloßes `ok=true` reicht nicht.
`Matrix-Anlage.json` hält bekannte IDs und den eventuell offenen Datensatz
fest. Bei Timeout oder Fehler den letzten Auftrag über `Pruefe-Auftrag.ps1`
auswerten, nicht erneut importieren. `sdk-seed-completed` ist keine Aussage
über Serverpersistenz oder PDF-Verfügbarkeit in Citavi Web.

**Wiederherstellung vergleichen (AP-C2):** Vorher-/Nachher-Snapshots und die
beiden echten Projektarchive ausdrücklich angeben. Der Vergleich öffnet
keine Datenbank und entpackt keine Dateien:

```powershell
& 'C:\CitaviTests\Matrix\Snapshot-vergleichen.ps1' `
  -Before 'C:\CitaviTests\vorher.xml' -After 'C:\CitaviTests\nachher.xml' `
  -BeforeArchive 'C:\CitaviTests\vorher.ctv6archive' `
  -AfterArchive 'C:\CitaviTests\nachher.ctv6archive' `
  -ExpectedAttachments 3 -ReportPath 'C:\CitaviTests\vergleich.json'
```

Für einen positiven Metadaten-/Dateivergleich müssen `metadataEqual`,
`attachmentBytesEqual`, `attachmentPathsAndBytesEqual` und
`expectedAttachmentCountMatched` wahr sein. Selbst dann bleiben
`titleAttachmentMappingVerified=false` und `restorationVerified=false`:
Zusätzlich jeden Titel mit seinem richtigen PDF in Citavi sowie die
Word-Zitate prüfen. Die reine Byte-Multimenge erkennt vertauschte Dateien
nicht; deshalb vergleicht der Helfer nun auch Hash und Länge je relativem
Anhangspfad. Ein geänderter äußerer Projektordner ist dabei unerheblich.
Titel-IDs, Personen, Kategorien, Zuordnungen, Notizen und Anhangsmetadaten
werden verglichen; die Reihenfolge der Titelkollektion ist unerheblich,
Autorenreihenfolge bleibt relevant. `ConnectionIdentifier`, `Changeset`
und `ProjectUserSettings` stehen separat unter `transportDifferences` und
müssen bei einer Wiederherstellung ebenfalls erklärt werden. Die
Anhangsprüfung liest beide Archive frisch, prüft CRC und vergleicht SHA-256,
Länge und Häufigkeit jeder Datei sowie deren relative Pfade innerhalb von
`Citavi Attachments`. Umbenannte Anhänge bleiben ausdrücklich ungeklärt.
Ohne Archive bleibt `pdfBytesVerified=false`. Diese Prüfung beweist weder
SQLite-Integrität noch PDF-Seiteninhalt, Word-Verknüpfungen oder Serverstand.

**Importfälle gebündelt prüfen (AP-C2b):** Nach der Abnahme des
50-Titel-Ausgangsstands und dessen Wiederherstellungsprobe kann ein weiterer
bewusster Lauf die vorgesehenen Importfälle prüfen:

```powershell
& 'C:\CitaviTests\Matrix\Importtest.ps1' -ConfirmSyntheticImportTest
```

Nur die bestätigte Laufzeit für `CitaviBridgeTest-Matrix` ist zugelassen.
Sie muss den passenden abgeschlossenen Bericht `Matrix-Anlage.json`,
exakt dessen 50 Titel-IDs, einen sauberen SDK-Zustand und aktive
Schreibfreigabe haben. Zwei synthetische PDF-Quellen aus der Fixture werden
vor dem ersten Brückenaufruf anhand Pfad, Dateikopf und SHA-256 geprüft.
Der Helfer legt einen einmaligen Bericht `Importtest.json` und technische
XML-Eingaben in `Importtest-Daten` an; bestehende Belege sperren Wiederholung.

Der Lauf prüft nacheinander einen neuen Titel ohne PDF, einen neuen Titel
mit PDF, ein PDF am zuvor ohne Anhang angelegten Titel sowie ein Sammelwerk
mit Beitrag und tatsächlicher Eltern-ID. Jeder erfolgreiche Import wird
zurückgelesen und ausdrücklich gespeichert. Anhangsanzahl, SDK-Belege und
Elternverknüpfung müssen stimmen. Anschließend wird ein Dublettenkandidat
bewusst ohne Freigabe angefordert. Nur die exakt gebundene Fehlerantwort
mit vollständiger erwarteter Kandidatenmenge, fehlendem Importjournal und
unveränderten Geschäfts-Snapshots gilt als bestandene Ablehnung. Ein
beliebiger Fehler oder Timeout genügt nicht und stoppt den Lauf.

Erst nach dieser eindeutigen Ablehnung sendet der Helfer einen **neuen**,
begründeten Neuanlageauftrag mit exakt bestätigter Kandidaten-ID. Das ist
ein eigener Testfall, keine Wiederholung eines unbekannten Auftrags.
Jede andere Abweichung stoppt ohne Retry, Löschung oder Fehler-Undo.
Bekannte Auftrags-IDs und der offene Schritt bleiben im Bericht erhalten.

Der erfolgreiche SDK-Endstand enthält **55 Titel und fünf PDF-Zuordnungen**:
die 50 Titel/drei Anhänge der Matrix plus fünf neue Titel/zwei Anhänge.
Der 50er Ausgangsstand bleibt ein eigener Wiederherstellungsprüfpunkt;
sein Archiv darf nicht als Sicherung des späteren 55er Stands behandelt
werden. Für dessen Vergleich ein neues Archiv und einen neuen Snapshot
erstellen, mit `-ExpectedAttachments 5`. Die unabhängige Server-/PDF-
Inhaltsprüfung bleibt offen; `remoteVerified=false` bleibt unverändert.

**Word-Neuverknüpfung technisch vergleichen (AP-C2):** Ein zusätzlich
verteilter lesender Helfer prüft die gespeicherten synthetischen
Word-Testdokumente vor und nach der Wiederherstellung gegen ihre jeweiligen
Snapshots. Er startet weder Word noch Citavi und schreibt keine Eingabe um:

```powershell
& 'C:\CitaviTests\Matrix\Word-Rueckweg-pruefen.ps1' `
  -BeforeDocx 'C:\CitaviTests\Word-vorher.docx' `
  -AfterDocx 'C:\CitaviTests\Word-nachher.docx' `
  -BeforeSnapshot 'C:\CitaviTests\vorher.xml' `
  -AfterSnapshot 'C:\CitaviTests\nachher.xml' `
  -ReportPath 'C:\CitaviTests\Word-Vergleich.json'
```

Der Bericht vergleicht `CitaviDocumentProperty_8` mit der Projektbindung des
jeweiligen Snapshots. Er prüft echte gespeicherte Citavi-Feldpayloads im
Haupttext, Fuß-/Endnoten und Kopf-/Fußzeilen, einschließlich geteilter
Feldcodes und JSON-Objektverweise. Gelöschte oder verschobene Ausgangstexte
werden nicht als aktive Zitate gezählt. Zitat-IDs, Häufigkeit, Reihenfolge
je Dokumentteil und bibliografische Identität müssen erhalten bleiben;
ein stiller Titel-/DOI-Fallback findet nicht statt. Geänderte IDs und
unauswertbare Bindungen bleiben als Abweichung sichtbar.

`readyForHumanVerification=true` bedeutet ausschließlich, dass diese
technischen Kriterien übereinstimmen. `wordRenderedCitationsVerified=false`
und `remoteVerified=false` bleiben immer gesetzt. Die sichtbaren Nachweise
und Literaturangaben prüft der Nutzer danach in Word. Der Helfer erstellt
keine Citavi-Zitate und ersetzt keine Add-in-Neuverknüpfung. Nur das separate
synthetische Testdokument verwenden; das Arbeitsdokument bleibt unberührt.

**Eingaben für Citavi-Web-Rücklese vorbereiten (AP-C3):** Nach der
Matrixabnahme kann ein testgebundener Helfer die Eingaben aus den aktuellen
SDK-Daten zusammenstellen:

```powershell
& 'C:\CitaviTests\Matrix\Server-Test-vorbereiten.ps1'
```

Nur die bestätigte CloudTestWrites-Matrix ist zugelassen, mit abgeschlossenem
Anlagebericht und genau drei verschiedenen PDF-Titeln samt Hash/Location-ID.
Der Helfer sendet ausschließlich einmal `status` und einmal `snapshot`,
verlangt einen sauberen 50- oder 55-Titel-Bestand und feste Projekt-/
Sitzungsbindung. Die Schreib-Checkbox darf dabei ausgeschaltet bleiben.
Er erzeugt private Dateien unter `Server-Test-Daten`:

- `Felder.json`: drei Änderungen von `CustomField2` mit frisch aus dem
  Snapshot gelesenen Altwerten und unterscheidbaren Testmarkierungen.
- `Kategorien.xml`: drei verschiedene Kategorie-IDs mit alten und neuen Namen.
- `Web-Pruefung.json`: erwartete Feld-/Kategoriewerte und die drei zuvor
  synthetisch angelegten PDF-Titel mit Quelldateien, Hashes und Location-IDs;
  alle Web-, PDF-Inhalts-, Download- und Neustartbestätigungen sind zunächst
  falsch oder leer.

`Server-Test.json` protokolliert die beiden Leseoperationen und die Hashes
der drei Ausgaben. Vorhandene Belege verhindern Wiederholung. Änderungen
werden **nicht** versandt, gespeichert oder zurückgenommen; es wird kein
Titel importiert und keine Webseite aufgerufen. Der spätere begleitete
Live-Ablauf muss die Änderungen/Importe, das Speichern, den vollständigen
Citavi-Neustart, die unabhängige Web-Sichtprüfung und die PDF-Rücklese
tatsächlich ausführen. Der Helfer setzt weder Tor G3 noch irgendeine
Freigabe; `remoteVerified=false` bleibt unverändert.

**Reihenfolge der noch offenen Live-Schritte:** Identität und Lesetest;
Matrix einmalig befüllen; echte Word-Zitate über das Add-in anlegen;
Archiv erstellen, Wiederherstellung ausprobieren und vergleichen; danach
drei Änderungen/neue PDFs mit Zeitmessung unabhängig in Citavi Web prüfen.
Anschließend die 15 Störfälle aus dem verbindlichen Plan am Matrixprojekt
prüfen. Nicht herstellbare Fälle bleiben mit Begründung offen. Kein Helfer
trennt das Netzwerk, beendet Citavi oder führt eine Wiederherstellung aus.
Originalmodus und MCP-Anpassung folgen erst nach den dafür vorgesehenen Toren.

### Beobachtete ID-Neuvergabe bei Wiederherstellung

Beim getesteten Rückweg Archiv -> lokale Kopie -> neues Cloud-Testprojekt blieben lokal alle 55 Titel-IDs erhalten. Beim anschließenden Kopieren in die Cloud wurden dagegen sämtliche 55 Titel-IDs ersetzt. Die 55 Titeltexte sind gleich; eine vollständige Zuordnungs- und Word-Abnahme steht aus. Alte Journale, Feldpläne und Word-Verweise dürfen deshalb nicht ohne erneute Identitätsprüfung auf das neue Cloud-Projekt angewendet werden. Die ID- und Projektprüfungen bleiben unverändert streng. Einzelheiten und Grenzen: [TESTERGEBNISSE.md](TESTERGEBNISSE.md#wiederherstellungsprobe-aktueller-stand-vom-8-november-2026).
### Sicherheitsfolge aus G2 und zusätzlicher AP-C3-PDF-Fall

Auch Personen-, Kategorie- und Location-IDs änderten sich in der neuen Cloudkopie. Der geprüfte Semantikabgleich übersetzt IDs nur für die Auswertung; er legitimiert keine Wiederverwendung alter Journale oder gespeicherter Änderungspläne. `undo`/Restore bleiben projekt- und objektgebunden. Neue Pläne benötigen frische IDs und Altwerte. Word wird erst nach erfolgreichem fachlichem Abgleich separat neu verknüpft und abgenommen.

PDF-Neuschreibung ist bei einfachen Testdateien beobachtet. Das beweist keine Erhaltung von Anmerkungen, Formularen oder Lesezeichen. Dafür ist in AP-C3 ein synthetischer Funktionsfall vorbereitet; Quell-/Downloadsignaturen, sichtbare Darstellung und Bedienbarkeit sind unabhängig zu prüfen. Bis dies geklärt ist, keine echten PDF-Importe ins Original. `remoteVerified` bleibt false, auch bei gleichem SDK-Cacheinhalt.
## Gebündelte G4-Fehlersitzung (AP-C4)

`Initialize-G4Session.ps1` erzeugt außerhalb des Repositorys ein separates
Diagnosemakro und kopiert `G4-Sitzung.ps1`/`G4FaultControl.psm1`. Der eingefrorene
9.4-Kern und sein Produktionsmakro werden nicht ersetzt. Genau ein Attach-Hook
ist rückprüfbar; Kompilierung und Quell-/Helferhashes werden protokolliert.

Vorbereitung: exakt gebundene Cloud-Testmatrix, ein Projekt/ein Citavi-Prozess,
59 Titel, neun PDF-Locations, frisches Archiv mit neun Anhängen und Hash-/CRC-
Prüfung, begrenzte 1–2,5-MiB-PDF, ein zuvor aktiver Adapter per InterfaceGuid.
Die vorgelagerte CRC-Prüfung attestiert keine Titelzahl. Der zusätzliche
G4-Archivbinder liest die extrahierte synthetische Archivdatenbank ausschließlich
readonly und verifiziert 59 Titel-IDs und neun PDF-Zuordnungen gegen den Snapshot.
`-Run` braucht alle drei Bestätigungsschalter. Der Ablauf bearbeitet die acht
Pflichtfälle 1/2/3/4/5/6/11/12, pausiert nach jedem Fall für Belegauswertung und
erlaubt Resume ohne erneute Veröffentlichung. Zwei tatsächliche Abstürze
verlangen neue exakt gebundene Sitzungen; Fall 6 eine manuelle Web-Änderung.

Vor jedem Eingriff werden Projekt/Sitzung/Prozess und die jeweilige eigene
Batch-/Uploadphase frisch geprüft. Der neu gelesene Upload-Observer wird selbst
an Sitzung, Nonce, Projekt, PID/Start, Bereitschaft und Zeit gebunden.
Ein unabhängiger Watchdog besitzt einen separaten Abschalt-Worker. Er wartet
auf dessen bestätigtes Ende, bevor wiederholte Up-Beobachtungen zählen.
Ein gestarteter, aber unbestätigter CIM-Aufruf bleibt recovery-unconfirmed,
auch wenn später Up beobachtet wurde. Der alte Deadline-only-Pfad ist entfernt.

Grenzen: keine absolute Wiederherstellungsdauer oder Treibergarantie; der
überwachte Controller ist der Fault-Jobprozess, nicht unmittelbar die äußere
Konsole. Frische Einprojektbelege sind keine atomare Sperre. Keine anderen
Projekte während des Versuchs öffnen. Der gebundene manuelle Recoverybefehl
wird vorher ausgedruckt. Unklare Rückkehr blockiert weitere Fälle.

Fälle 7/8/9/15 sind begründete Verzichtsvorschläge, nicht bestanden oder
angenommen. Nie absichtlich das mit dem Original geteilte Kontingent füllen.
Zeitplanung: 60–90 Minuten, etwa 10–15 Minuten Bedienung; verpasste Phasen
werden dokumentiert, nicht durch automatische Wiederholungen erzwungen.
Noch keine echte Sitzung ausgeführt. Keine automatische G4-Freigabe.

### Reviewkorrekturen vor G4

Belege liegen einheitlich unter bridgeRoot. CIM-GUIDs werden typisiert verglichen;
Recoverybefehle verlangen Eindeutigkeit. Close-Fristen verwenden UTC-Z. Reader
teilen Delete-Zugriff und wiederholen nur begrenzt bei IO-Rennen; transiente
Fehler beenden den Observer nicht. Gültige Batchphase verlangt prepared.

Run prüft die tatsächlich bereitgestellten Makro-/Helferhashes und die im
Observer eingebettete diagnosticBuildId. Initiale Sitzung/Nonce/PID/Start dürfen
nicht still wechseln. Snapshotbaseline und Archivbindung sind Pflicht.
Jede Netzwerkaktion benötigt einen terminalen, an die Lease gebundenen
Watchdogbeleg. Unklare Rückkehr oder ein laufender Job sperren die Fortsetzung;
eine allgemeine Fallquittung genügt nicht. Verpasste Phasen bleiben benannte
fehlende Pflichtfälle. Eigene Ausgangsklärung erlaubt verwaiste Fallordner
ohne erneuten Versand aufzulösen. Rohe Jobgraphen werden nicht serialisiert.
Webänderungen müssen vor dem stale-value-Batch im SDK sichtbar sein.

Vor Run muss g4-session-decisions.json die tatsächliche Nutzerentscheidung
enthalten: stop-no-retry oder continue-other-cases-no-retry für nicht getroffene
Phasen, Tragbarkeit der ungeprüften Fälle7/8/9/15, bestätigte Adapterroute und
nirgends geöffnetes Original. Keine Zustimmung wird automatisch eingetragen.
Der zweite Modus sammelt nur andere Fälle weiter; fehlende Fälle werden dadurch
nicht bestanden. Keine Deadlinevergrößerung oder automatische Wiederholung,
um einen Pflichtfall künstlich zu treffen. Die echte Timing-/SDK-/Assembly-
Abnahme bleibt offen. Vollständige Zuordnung der14 Befunde in TESTERGEBNISSE.md.

### Nutzerentscheidungen, 12. November 2026

Bei verpasster Pflichtphase: Sitzung anhalten und gemeinsam klären
(stop-no-retry). Fälle 7/8/9/15 dürfen mit den dokumentierten Gründen ungeprüft
bleiben und zählen nicht als bestanden. Die übrigen Pflichtfälle bleiben
unverändert. Diese Entscheidungen sind keine Freigabe zum Start: frisches
Archiv, Original überall geschlossen und bestätigte Adapterroute stehen
weiterhin aus. Keine Störung oder Originaländerung durch diese Dokumentation.

### Neuer Lauf ab dem bereits geprüften Fall 2

Nach dokumentiertem Abbruch kann -Prepare -StartCase 2 einen neuen Plan
für 2,3,4,5,6,11,12 vorbereiten. Dies setzt vollständige, unveränderte und
geprüfte Fall1-Belege desselben 9.4-Projekts voraus. Run/Resume validieren
deren Hashes erneut und folgen dem gespeicherten Profil. Ohne diese Belege
bleibt nur das vollständige Standardprofil. Kein alter Auftrag wird erneut
gesendet, keine Fehlphase als bestanden gewertet. Die alte Brücke vor dem
Austausch schließen; vorherigen Lauf archivieren und seine Fall1-Belege
sowie den gesamten bridge-data-Ordner erhalten. Aktuelles Archiv und alle
unveränderten Start-/Phasen-/Rückkehrprüfungen bleiben Pflicht.

### G4-Offlinenacharbeit nach Review12.11.2026

Netzfälle warten vor Backendversand auf token- und PID/Start-gebundene
worker-ready.json. Ein einzelnes arm/go autorisiert nur die konkrete frische
Phase. Keine Modul-/Prozessneuladung nach Trigger; neue Timer beginnen abGo.
Terminale Watchdogbelege werden leasegebunden abgewartet, nie bewaffnetes
No-Fault wird von tatsächlicher Recovery getrennt. Ein verpasstes Fenster
bleibt ungeprüft. Zeitfelder erlauben spätere reale Messung; Offlinewerte
sind keine Aussage zur erreichbaren Livephase.

Der neue Helfer scripts/Archive-G4Session.ps1 -RuntimeDirectory <Testlaufzeit>
-ConfirmStopped verschiebt erst nach Job-/Prozessprüfung Plan/Lauf/Fallordner
bytegleich nach g4-archive/<planId>; Hashmanifest enthält den Fall1-Belegpfad.
Für neuen Start2-Plan sind -PriorCase1StatePath und -PriorCase1StateSha256
aus diesem Manifest zu übernehmen. Prepare/Run/Resume revalidieren diese
Bindung; alte Aufträge werden niemals nochmals gesendet. Teilfehler bleiben
archive-incomplete, keine automatische Rückabwicklung oder Löschung.

Nur offline umgesetzt/getestet. Laufzeit und echte Rohbelege unverändert.
Vor einem zukünftigen Live-Lauf stehen drei neue Nutzerentscheidungen aus;
historische Entscheidungen werden nicht als neue Zustimmung eingetragen.
G4/G5 und Original-Schreiben bleiben gesperrt. Details in TESTERGEBNISSE.md.

### Aktueller Stand nach Gegenprüfung – 15.11.2026

Die früheren Abschnitte zu StartCase2 und noch offenen Nutzerentscheidungen
sind historisch. Gültig ist ausschließlich StartCase3 mit3,4,5,6,11,12 plus
Fall1-Provenienz. Fall2 ist akzeptiert nicht herstellbar, nie bestanden;
PDF-Limit25MiB und continue-other-cases-no-retry sind verbindlich entschieden.

Späterer Startablauf: alte Brücke schließen; Archive-G4Session.ps1 mit
RuntimeDirectory/ConfirmStopped ausführen (Plan/Lauf/Fälle sowie vorhandene
alte Entscheide und Ausgangsarchiv verschieben). Danach denselben Helfer mit
DiagnosticBuildOnly; erst dann Initialize-G4Session.ps1/ConfirmSyntheticSession.
Frisches Archiv mit Anhängen anlegen; neues G4-Sitzung.cs laden und starten.
Neue planbezogene Datei mit New-G4DecisionFile erzeugen; Prepare -StartCase3
mit dem expliziten Fall1-Pfad/Hash aus dem Archivmanifest, danach ausdrücklicher
Run mit den drei bisherigen Bestätigungen. Alte Dateien niemals löschen,
überschreiben oder Aufträge erneut senden. Die bestehende private
Bruecke/ANLEITUNG.md enthält dafür alle exakten Einzeiler.

Ungültige Uploadstatuswerte sind keine Endebelege. Upload-Endezustand bleibt
an Rootreview gebunden; G4/G5 und Original-Schreiben bleiben gesperrt.
Nur Quellen/Dokumentation übernommen; kein Live-Lauf oder Laufzeitneubau.


## G4: unabhängiger Bereinigungsbeleg vor dem nächsten Absturz (16.11.2026)

Der Controller verlangt vor einem **neuen Dispatch** von Fall 4 bzw. 12 einen
eigenständigen Citavi-Web-Beleg zum zuvor bereinigten Fall 3 bzw. 11.
Ohne Beleg endet Run/Resume mit `waiting-for-cloud-readback`, bevor ein
Fallordner, Auftrag oder Störung für den Absturzfall entsteht. Ein vorhandener
publizierter Fall wird dadurch niemals wiederholt. Ungültige Belege sperren.
Die Änderung betrifft ausschließlich den G4-Controller, nicht Kern/Upload9.4.

Die Datei liegt im vorherigen Fallordner: `case-3/pre-crash-4-readback.json`
oder `case-11/pre-crash-12-readback.json`. Sie wird **erst nach einer echten
unabhängigen Beobachtung** dokumentiert, niemals automatisch aus SDK-Werten
abgeleitet. Sie ersetzt weder Root-Review noch Recovery-Quittung. Es gibt
keinen neuen Live-Start und keine automatische Bereinigung.

Pflichtfelder der JSON-Quittung:

| Feld | Inhalt |
| --- | --- |
| schema | 1 |
| previousCaseNumber / nextCaseNumber | 3/4 oder 11/12 |
| sessionPlanId / projectPath / previousCaseRunId | exakte laufende Bindungen |
| source / outcome | user-reported-citavi-web / matches-reviewed-baseline |
| independentOfSdk / userConfirmed | echte boolesche true-Werte |
| userStatement | tatsächlich abgegebene Nutzeraussage als Text |
| observedUtc | wirkliche Beobachtungszeit nach Snapshot und Root-Quittung, höchstens 30 Minuten alt, nicht zukünftig |
| reviewAckSha256 / reviewedSnapshotSha256 | Hashes der aktuellen Root-Quittung und bereinigten Folgebaseline |
| bei 3: journalSha256 / inputSha256 | Hashes des Originaljournals und der ursprünglichen changes.json |
| bei 3: fields | alle geplanten Felder als referenceId, field, expected, observed; beide Werte exakt gleich Journal-before und bereinigtem Snapshot |
| bei 11: referenceInventoryMatches / pdfAssociationsMatch | ausdrücklich bestätigter Titelbestand und PDF-Zuordnungen, echte boolesche true-Werte |

Der Feldumfang wird gegen Originalauftrag UND Journal geprüft. Ein verkürztes
Journal oder eine Baseline mit verbliebenem Testmarker reicht nicht aus.
Die Quittung ist eine gebundene menschliche Web-Beobachtung, keine automatisch
authentifizierte Serverantwort. Sie beweist keine Dauerhaftigkeit über spätere
Abstürze hinweg und setzt `remoteVerified` oder eine Torfreigabe nicht auf true.
Beim PDF-Fall bezeugt sie Zuordnungen, keinen vollständigen PDF-Inhaltsvergleich.

Bereits laufende Diagnosepakete werden nicht still ausgetauscht. Neue
Controller-Hashes brauchen reguläre Bereitstellung und neue Provenienz.
Der aktuell wegen Wiederherstellungsabweichung angehaltene Fall bleibt offen.


## G4-Fall4: einmalige Bereinigung vorbereiten, niemals automatisch anwenden

`scripts/Prepare-G4RecoveryCorrection.ps1 -RuntimeDirectory <Testlaufzeit>`
liest ausschließlich lokale Belege der synthetischen Matrix. Es öffnet kein
Projekt und sendet keinen Brückenauftrag. Der Korrekturvorschlag entsteht
einmalig unter `g4-cases/case-4/recovery-correction-plan.json`; existiert er,
wird die Vorbereitung abgewiesen, nicht überschrieben.

Geprüft werden Fall-/Projektbindung, verifiziertes angewendetes Originaljournal,
zugeordnete Bereinigung, Snapshot-Hashes und eindeutiger Web-Titel. Nur wenn
genau der bekannte einzelne Freitext2-Marker abweicht, wird dessen Rücknahme
vorgeschlagen. Die Vergleichskopie ersetzt ausschließlich diesen Wert und
dessen Systemdatum; alle übrigen Metadaten prüft Snapshot-vergleichen.ps1.
XML-Formatierungswhitespace bleibt erhalten; originale Dateien bleiben gleich.
Alle Eingangsbelege werden vor/nach der Auswertung gehasht. PDF-Inhalte sind
damit nicht geprüft, nur ihre Snapshot-Zuordnungen.

Der Vorschlag trägt `prepared-offline-not-authorized`,
`automaticApplyAllowed=false`, `requiresFreshSnapshot=true`,
`requiresExplicitLiveStart=true`, `remoteVerified=false`, `gatePassed=false`.
Er ist absichtlich keine direkt ausführbare ChangesFile. Ein zukünftiger
Auftrag braucht einen frischen Abgleich und eine neue Auftrags-ID. Weder
Originalauftrag noch vorbereitetes Teiljournal von Fall4 werden erneut
gesendet bzw. als angewendetes Journal per undo behandelt.

Verbindliche weitere Reihenfolge, noch ohne Live-Start:
1. Testprojekt öffnen, Brücke nur lesend starten; frischen Zustand abgleichen.
2. Bei fremder oder zusätzlicher Abweichung stoppen, Vorschlag nicht anwenden.
3. Nach ausdrücklichem Start einmaligen neuen Korrekturauftrag senden,
   speichern, SDK-Snapshot und Citavi Web getrennt prüfen.
4. Ist Web schon ohne weiteren Absturz falsch, ist das Fehlerfenster vor dem
   Absturz eingegrenzt. Ist Web leer, diesen tatsächlichen Zeitpunkt festhalten.
5. Eine gezielte spätere Störungsprobe braucht erneut einen ausdrücklichen
   Nutzerstart; keine automatische Wiederholung des angehaltenen Falls.
   Vor-/Nach-Webwerte grenzen das Fehlerfenster ein, beweisen allein jedoch
   keine bestimmte interne Citavi-Ursache.

Fall4 und G4 bleiben offen, bis Verhalten und Fehlerbehandlung belegt sind.
AP-C5 beginnt gemäß Plan erst nach G1–G4. Keine Original-Konfiguration entsteht.


## Diagnose für die offene G4-Persistenzfrage: SDK-Ereignisse (16.11.2026)

Nur der Test-Observer ist erweitert, nicht der eingefrorene Kern/Upload.
Nach geprüfter Bindung beobachtet er bei den anfänglich geladenen, höchstens
100 Testreferenzen CustomField2-PropertyChanged sowie Project.Saving/Saved.
Nur auf dem eigenen UI-Thread liest er Feldklasse, IsDirty, UnsavedChangesCount
und die ChangeMap. Andere Threads melden ausdrücklich unbekannte SDK-Werte.
ChangeMap-Ziele werden über Objektidentität verglichen; OriginalValuesMap
bezeichnet ursprüngliche Werte. Ein unbekannter Schlüssel oder eine unbekannte
Map-Struktur bleibt unbekannt und beweist keine fehlende Änderungsverfolgung.

Gespeichert werden ausschließlich Wertklassen: empty, g4-marker (nur Präfix
Citavi G4, keine Auftragsidentitätsprüfung), other-unrecorded, unavailable.
Keine Feldinhalte, vollständigen Maps oder Ausnahmezeichenketten. Es werden
keine Auftrags-IDs erraten: requestId bleibt null. SDK-Saved ist kein Server-
oder Dauerhaftigkeitsnachweis; remoteVerified bleibt false.

Der Ring enthält höchstens32 Ereignisse mit Sequenz, UTC, Sitzung/Nonce,
beobachteten Zuständen und expliziten dropped/captureFailures-Zählern.
Abonnierte Delegaten behalten eine unveränderliche Generation/Sitzung/Nonce;
alte Ereignisse desselben Senders können nach Neustart nicht umetikettiert
werden. Die exakten Delegaten werden beim Stop/Reset entfernt. Diagnosefehler
dürfen keinen SDK-Speicherauftrag durch eine Ausnahme abbrechen.
Handler schreiben keine Dateien und enthalten keine neue Warte-/Pollschleife.
Die vorhandene50ms-Timer-Veröffentlichung wird benutzt. Zusätzliche Diagnose
kostet dennoch CPU und mehr Ausgabebytes; zeitliche Auswirkungen sind noch
nicht live gemessen und dürfen nicht als unverändert behauptet werden.

Vor einem neuen Fall4/12-Dispatch schreibt der Controller einen unveränderlichen
Checkpoint im vorherigen Fallordner: pre-crash-4-sdk-trace.json bzw.
pre-crash-12-sdk-trace.json. Der neue Fallzustand pinnt Pfad und SHA256.
Der Checkpoint bindet Plan, vorherigen CaseRun, Ziel-Fall, Sitzung/Nonce,
geprüfte Baseline und Web-Beleg. Exakter Observertext und Quellhash bleiben
zusammen mit dem abgeleiteten Trace erhalten; Wiederverwendung prüft deren
Konsistenz und ersetzt nichts. CreateNew verhindert Überschreiben.
Observer-Eingabe höchstens65536Bytes, separater Checkpoint höchstens262144Bytes
(enthält Quelltext plus Ableitung). Typen, Werteklassen, Zeitfenster, GUIDs,
Sequenz/Zähler und Threadaussagen werden geprüft. Fehlender oder falscher
Trace hält vor dem neuen Absturz an. Ringüberlauf/Fehler/keine Ereignisse
beweisen nie, dass keine Änderung stattfand. Die Archivierung erhält diese
Dateien samt Hash; Rohpfade im Fall bleiben historische Pfade, die das Manifest
auf die verschobenen Dateien abbildet.

Die vorbereitete Beobachtung kann eingrenzen, ob eine Rücknahme im SDK-
Speicherauftrag erkennbar war. Sie ersetzt weder unabhängige Web-Rücklese
vor/nach der Störung noch eine Prüfung der tatsächlichen Cloud-Persistenz.
Aktive Runtime nicht ersetzt, kein neuer Live-Lauf, Fall4/G4 weiter offen.


## Watchdog: terminaler Abschluss vor Prozessabbau (16.11.2026)

Ein noch lebender Worker bedeutet nicht zwingend einen laufenden CIM-Aufruf.
Der Diagnose-Watchdog prüft deshalb vor der konservativen Frist-/Controller-
Abbruchklassifikation einen bereits veröffentlichten disable-completed-Beleg.
Vier größenbegrenzte Belege müssen Token und echte Worker-Identität binden;
Start, Invoked, Disabled, Abschluss und Datei-Veröffentlichung müssen monoton
und innerhalb der unveränderten6s-Go-Frist liegen. Der bestätigte Abschluss
wird vor dem Prozessabbau im Speicher erhalten. Eine positive Prüfung allein
gibt nichts frei: Worker-Exit/Identität, Adapter Disabled und anschließend
Recovery bleiben erforderlich. Unbekannte oder verspätete Abschaltung bleibt
recovery-unconfirmed. Es gibt keine neue Wartefrist oder Wiederholung.
terminalCompletionAccepted und workerStopDecisionUtc/Basis ergänzen die
Diagnose. Der reale gescheiterte Fall bleibt unverändert fehlgeschlagen;
die Korrektur ist offline geprüft, eine Live-Abnahme steht aus.


## Abschluss einer Schließschutzprüfung (16.11.2026)

Der Observer veröffentlicht vor Form.Close den Zwischenstand close-attempting.
Dieser ist keine Ablehnung und kein Erfolgsbeleg. Der Diagnosecontroller wartet
bei gleicher Control-ID innerhalb seiner bisherigen5s-Grenze weiter. Nur ein
abschließender cancelled-by-formclosing-Beleg mit beobachtetem FormClosing,
Cancel=true und Disposed=false erfüllt die bisherigen Erfolgsbedingungen.
Kein terminaler Beleg, fremde Control-ID oder Ablehnung bleiben unbestätigt.
Der Import wird dabei genau einmal versandt. Die Live-Runde hat den Fehler
der vorzeitigen Klassifikation belegt; deren ursprünglicher Zustand bleibt
neben dem späteren Observerbeleg unverändert erhalten. Offline-Korrektur
ersetzt keinen neuen Live-Nachweis. Separate Nutzer-Risikoentscheidungen
werden vom verschiebenden Archivhelfer samt SHA256 mitgeführt.


## Ein neuer gebundener PDF-Netz-Einzelfall

G4-Sitzung.ps1 unterstützt ausdrücklich -StartCase11 (Default3 bleibt).
New-G4DecisionFile und Prepare/Run müssen dasselbe Profil verwenden. Profil11
ist ausschließlich für die feste synthetische Matrix mit61Titeln/11PDFs:
frisches Archiv, volle ID-/Cache-PDF-Hashbindung, genau ein Import und ein
Netzfall. -Run erfordert synthetische und Netzfreigabe, keine Freigabe zum
Prozessbeenden; andere Fälle sind auch am unteren Einzelfalleinstieg gesperrt.
Datei Fixture/imports/G4-Upload-25MiB.pdf separat vorbereiten; Generator
scripts/New-G4UploadPdf.ps1 benötigt nur WindowsPowerShell5.1/.NET. Alte
G4-Timeout.pdf nie ersetzen. Quelle und Hash im Plan bleiben unveränderlich.

Aktuelle Observerzahl ist dynamisch. Vor Dispatch und nach Rootquittung wird
sie gegen den exakten Bestand des gebundenen Snapshots geprüft; lediglich
zulässige Spanne59bis62 bzw.61bis62 genügt nicht. Profil11 verfolgt beim Start
exakt61Referenzen. Root muss jeden unbekannten Uploadausgang anhand neuer
Objekt-/Location-IDs und unabhängiger Web-Rücklese klären. Es gibt keine
automatische Wiederholung und keine automatische Torfreigabe. Größere echte
Bilddaten verlängern das mögliche Fenster, garantieren aber keinen Treffer.


## Beobachteter Upload-Netzausfall (17.11.2026)

Der neue Einzelversuch traf eine echte Pending-Uploadphase. Die erwartete
unknown-after-sdk-attempt-Antwort war ehrlich: Task FaultedAndHold, Quelle/
Stagingkopie und IDs behalten, kein automatisches Retry oder Löschen. Neuer
Titel noch im SDK und ungespeichert, in Citavi Web nicht vorhanden. Aus
„Titel fehlt in Web“ darf deshalb nicht „kein SDK-Objekt angelegt“ werden.
Erst die konkrete Referenz-/Location-ID sowie Journale und tatsächlichen
SDK-/Webzustand prüfen. Nicht den Import oder ein vorbereitetes Journal
blind erneut anwenden/zurücknehmen.

In der synthetischen Matrix entfernte der Nutzer anschließend ausschließlich
den neuen Testeintrag und speicherte. Frischer lesender Vergleich belegt
61Ausgangstitel,0Metadatenabweichungen,11unveränderte PDF-Hashes/Zuordnungen,
SDK sauber. Das belegt die negative Fehlerbehandlung und bereinigte Testbasis;
es ist weder erfolgreicher Upload noch Originalfreigabe. Brücke besitzt
weiterhin keinen Löschbefehl.
