# Statischer Review des Cloud-Prototyps v9

Geprüft wurden Cloud-Einrichtung, PowerShell-Client/Restore und die C#-Guards im aktuellen v9-Quellstand. Der Review enthielt keine Live-Aufrufe an ein Cloud-Projekt und keine Kontoanmeldung. Er bestätigt keine praktische Cloud-Freigabe.

## Nachvollzogene Schutzmaßnahmen

- Lokaler und Cloud-Modus sind explizite Konfigurationen. Die lokale Einrichtung behält ihre vorhandene Datei-/Pfadbindung. Cloud-Einrichtung verlangt eine explizite ID und einen exakten Namen; eine lokale `.ctv6` ist nicht erforderlich.
- Cloud-IDs werden mit `\A[a-z][a-z0-9]{30,60}\z` geprüft, ohne Normalisierung oder Namenssuche. Auch ein nachfolgender Zeilenumbruch wird abgewiesen. Im C#-Guard müssen Projektart, Name und logische ID aus den SDK-Konfigurationen übereinstimmen.
- `cloud:<ID>` wird ordinal verglichen und nicht als Windows-Dateipfad an `Path.GetFullPath` übergeben. Lokale Pfade bleiben unabhängig davon groß-/kleinschreibungsunempfindlich.
- Cloud ist standardmäßig ReadOnly. Schreibkonfiguration verlangt `CitaviBridgeTest-` und eine ausdrückliche Bestätigung. Client und Restore verweigern ReadOnly-Schreibaufträge vor dem Versand; das Makro prüft unabhängig davon die tatsächliche Projektbindung und Bereitschaft.
- Der Dispatcher prüft Schreiboperationen vor der Ausführung. Feldsetter sowie Kategorienanlage, Zuordnung, Umbenennung und ihre Rücknahmepfade besitzen zusätzliche Cloud-Guards. Nicht verfügbare, offline, getrennte, schreibgeschützte oder fehlerhafte Zustände werden nicht als Schreibbereitschaft angenommen.
- Cloud-Speichern prüft SDK-Zustand und offene Änderungen. Die Antwort kennzeichnet den Umfang als `cloud-sdk` und `remoteVerified=false`; daraus wird kein unabhängiger Nachweis einer vollständig synchronisierten Datei abgeleitet.
- Leseoperationen verlangen initialisierte Cloud-Informationen und Leserecht; sie werden ausdrücklich als `cloud-sdk-cache` gekennzeichnet. Der Status nennt Bereitschaftsflags und behauptet keine frische Serverbestätigung.
- Die Cloud-Projektsperre verwendet eine nichtrekursive exklusive Datei mit Hash der exakten Cloud-ID im vorgesehenen gemeinsamen Temp-Namensraum. Sie übernimmt keine Windows-Mutex-Rekursion auf demselben Thread über mehrere AppDomains.
- Cloud-Import und PDF-Anhänge sind auf Client- und Backendseite gesperrt. Die lokale Anhangskopie wird nicht auf Cloud-Projekte angewandt.
- Der Client verlangt `attemptProtocol=1` vor dem Versand. Versuchskennungen und gesonderte Duplikatnachweise verhindern, dass ein alter Erfolg zu einem neuen Aufruf gerechnet wird.

## Korrigierte Integrationspunkte

Die Einrichtung wurde um explizite Typ-/ID-/Schreibkonstanten ergänzt. Die PowerShell-Identitätsprüfung verwendet im Cloud-Modus dieselbe exakte logische ID wie der C#-Guard. Die zunächst verwendete reguläre Ausdrucksgrenze `$` wurde auf `\z` verschärft, damit ein abschließender Zeilenumbruch nicht nur in C#, sondern bereits bei der Einrichtung scheitert. Die lokale Konfiguration und ihre bestehenden Regressionen bleiben erhalten.

Fokussiert geprüft wurden 13 Cloud-Einrichtungsfälle, 11 simulierte Cloud-Clientfälle und die 9 vorhandenen lokalen Einrichtungsfälle. Die vollständige C#/PowerShell-/Python-Suite ist gesondert zu protokollieren. Ein Simulator testet weder echte Kontoberechtigungen noch Netzwerksynchronisierung.

## Verbleibende Grenzen

- Keine reale Cloud-Projektöffnung, kein Kontoberechtigungswechsel, keine Netzwerkunterbrechung und kein SDK-Upload wurden in diesem Teilreview ausgeführt.
- Die Übereinstimmung der verwendeten `ConnectionIdentifier`-Eigenschaften und die Bedeutung der SDK-Bereitschaftswerte müssen in einem autorisierten Cloud-Testprojekt praktisch bestätigt werden.
- Die projektspezifische Dateisperre schützt den vorgesehenen gemeinsamen lokalen Temp-Namensraum. Mehrere Windows-Benutzer, abweichende Temp-Namensräume und mehrere Rechner sind davon nicht als verteilte Cloud-Sperre abgedeckt. Das ist keine Cloud-Transaktion und keine Server-Lease. Die vorübergehend betrachtete Mutex-Strategie ist nicht mehr im aktuellen Code enthalten.
- Das erneute Prüfen von Berechtigungen und Verbindung vor Mutationen ersetzt keine atomare Servertransaktion. Kompensationen können scheitern; Journale müssen dann den tatsächlichen Ausgang als offen oder `rollback-failed` ausweisen.
- SDK-Fehlertexte und Persistenzverhalten unter realen Cloud-Fehlern sind nicht vollständig untersucht. Die sichere Statuszusammenfassung ist keine Zusicherung, dass beliebige SDK-Ausnahmen stets vollständig redigiert sind.
- Der Namenspräfix plus Bestätigung ist eine bewusste Testprojektauswahl, kein technisch unabhängiger Nachweis einer Kopie. Für das Cloud-Original besteht weiterhin keine Freigabe.
