# Separater SDK-Prototyp für Cloud-Anhänge

`src/CloudAttachmentPrototype.cs` ist ein **nicht integrierter Funktionsbaustein**. Die v9.1-Fassung wurde über ein separates privates Diagnosemakro an einer synthetischen Quelle tatsächlich ausgeführt; der SDK-Anhangstask meldete `AttachmentRemote`, `Attached`, `CompletedAndHold`. Das ist kein unabhängiger Servernachweis. Die überarbeitete v9.2-Fassung ist automatisiert geprüft, aber noch nicht live ausgeführt. Cloud-PDF-Aufträge bleiben im normalen Dispatcher gesperrt.

v9.2 akzeptiert positive Abschlusszustände des Anhangstasks vor und nach dem Speichern, prüft exponierte Save-Tasks und journalisiert Status/Fehlercode. Fehlende Save-Tasks bleiben `saveTaskObserved=false`, `saveTaskStatus=not-exposed`; SaveAsync und saubere SDK-Flags werden nicht als BackgroundTask-Beweis ausgegeben. Die SDK-Fixtures verwenden explizite In-Memory-Settings. Ein vollständiger OS-Netzwerkmitschnitt wurde nicht durchgeführt.

## Voraussetzungen und Schnittstelle

```csharp
Task<CloudAttachmentPrototype.Result> UploadAsync(
    Project project, Reference target,
    string sourcePdf, string expectedSha256,
    string allowedSourceRoot, string stagingRoot, string journalPath,
    Action guard, CancellationToken cancellationToken, TimeSpan timeout)
```

Das Ziel muss eine bereits existierende Referenz im übergebenen `DesktopCloud`-Projekt sein. Zusätzlich erzwingt der Baustein den exakten Projektnamenspräfix `CitaviBridgeTest-`. Ein lokales Projekt oder ein Original mit anderem Namen wird selbst bei einer wirkungslosen Callback-Funktion abgewiesen. Der Präfix allein beweist keine Testkopie.

Der verpflichtende `guard` muss daher die erwartete logische Cloud-ID, das konkrete Projektobjekt, den ausdrücklichen Testmodus, Schreibrechte und Online-Bereitschaft prüfen. Die Parent-Cloud-Policy ist hierfür maßgeblich. Die Prüfung erfolgt vor Vorbereitung, unmittelbar vor dem SDK-Anlegen, vor dem Speichern und nach dem asynchronen Speichern. Ein fehlender Callback wird abgewiesen.

Die Methode setzt voraus, dass sie im für Citavi geeigneten Kontext aufgerufen wird. Es wird kein `ConfigureAwait(false)` erzwungen. Die zeitlich begrenzten Warteoperationen dürfen nicht durch blockierendes Warten im Citavi-UI-Thread ersetzt werden.

## Ablauf

1. Absolute lokale Quell-, Staging- und Journalpfade prüfen. UNC-, Alternate-Data-Stream- und Reparse-Point-Pfade werden abgewiesen; die PDF muss im konfigurierten Quellordner liegen. Staging- und Journalverzeichnisse müssen bereits existieren. Journal-ID/Pfad darf nicht wiederverwendet werden.
2. Erweiterung, lesbaren `%PDF-`-Header und vollständigen SHA-256 prüfen. Der Header ist keine vollständige PDF-Struktur- oder Sicherheitsprüfung. Ein unbekannter/abweichender Hash wird vor SDK-Aktionen abgewiesen.
3. Journal exklusiv reservieren und den vorgesehenen Stagingpfad dokumentieren. Die Quelle bleibt während Hashprüfung und Kopieren gegen neue Schreiber geöffnet. Eine ausschließlich eigene Kopie erzeugen, deren Hash prüfen und sie mit dem Dateiattribut `ReadOnly` markieren. Dieses Attribut ist keine Zugriffskontrolle gegen andere Prozesse desselben Benutzers. Quelle und Citavi-Cache werden nicht verändert.
4. Nach erneutem Guard `target.Locations.Add(stagedPdf, AttachmentAction.Copy, AttachmentNaming.Keep)` aufrufen. Exakt die vom SDK zurückgegebene Location-ID sofort journalisieren. Falls vorhanden, `GetAttachingTask().AwaitBackgroundTask()` abwarten. Es wird kein nichtöffentlicher UploadTask-Konstruktor verwendet.
5. `AttachmentRemote` mit `Attached` oder vorläufig `WaitingForServerTransaction` erwarten. Letzterer ist noch kein bestätigter Abschluss. Lokale Dateiverknüpfungen und Task-Fehler werden nicht als Upload behandelt.
6. Nach erneutem Guard `project.SaveAsync()` und einen vorhandenen SaveTask abwarten. Danach Guard, sauberen Speicherzustand einschließlich `UnsavedChangesCount == 0` sowie exakt dieselbe Location-ID mit `AttachmentRemote` und `Attached` verlangen.

Der SDK-Aufruf kann selbst einen Upload oder automatische Cloud-Speicherung auslösen. Deshalb ist jede Ausnahme **nach Beginn des SDK-Aufrufs** zunächst ein unbekannter Ausgang. Abbruch/Timeout bricht eine bereits laufende SDK-Hintergrundaufgabe nicht nachweislich ab. Die Aufgabe kann später noch fertig werden.

## Journal und Ergebnis

- `prepared`: lokale Kopie und Hash geprüft; noch kein SDK-Versuch.
- `failed-no-sdk-mutation`: Vorbereitung, Guard oder Integritätsprüfung vor dem SDK-Versuch fehlgeschlagen.
- `unknown-after-sdk-attempt`: SDK wurde aufgerufen oder sein Beginn protokolliert; Upload-/Speicherergebnis verlangt Abgleich.
- `completed-sdk-observed`: SDK-Upload- und Speicherzustand wurden im unterstützten Umfang beobachtet.

`ownedLocationId` bleibt die anfänglich erhaltene ID. Abweichende spätere Beobachtungen stehen separat unter `observedLocationId`. Falls `Locations.Add` wirft, bevor ein Objekt zurückgegeben wurde, werden neu beobachtete IDs mit `ownership="unproven"` notiert. Weder diese noch die eigene Location werden automatisch entfernt. Es gibt keine automatische Cloud-Rücknahme und kein blindes Retry.

Stagingkopien und Journale bleiben für einen Abgleich erhalten. Fehlermeldungen aus dem SDK werden nicht ungefiltert in das Journal geschrieben, weil sie URLs mit Zugriffsinformationen enthalten könnten. Typ/HResult und Zustandsbeobachtungen werden festgehalten. Auch ein Journal-Schreibfehler nach einem SDK-Versuch beweist keine Rücknahme.

`Result.SdkUploadAndSaveObserved` kann true sein, während **`RemoteReadbackVerified` immer false bleibt**. Der lokale Hash belegt Quelle und Stagingkopie; Citavis Upload kann beispielsweise PDF-Optimierung anwenden. Es wurde keine unabhängige Rücklese der gespeicherten Remote-Bytes implementiert. `completed-sdk-observed` ist deshalb keine Ende-zu-Ende-Cloud-Verifikation oder Produktionsfreigabe.

## Reproduzierbare Prüfung

```powershell
powershell.exe -NoProfile -File .\scripts\Test-CloudAttachmentPrototype.ps1
```

Der Prototyp und seine Tests kompilieren gegen Citavi-SDK 7.4.1.3. **55 Prüfungen bestanden**, ohne Cloud-Projekt oder Netzwerk-Schreibaufruf: Pfade/Hash/Header, schreibgeschützte Kopie, Journalkollision, lokale Projektabweisung, verpflichtender Guard, simulierte SDK-Zustände, Rechteverlust vor/nach Save, Timeout, veränderte Stagingbytes und unveränderte ursprüngliche Location-ID.

Die Orchestrierung verwendet in diesen Tests einen injizierten synthetischen Backend-Ablauf. Der v9.1-SDK-Pfad wurde im privaten synthetischen Cloud-Test ausgeführt; der geänderte v9.2-Pfad bislang nur kompiliert und automatisiert geprüft. Insbesondere sind tatsächlicher Uploadstart, Servertransaktionsübergang, SDK-Cacheverhalten, Remote-Bytevergleich, Wiederöffnen und Prozessabbruch offen. Diese Lücken dürfen durch die bestandenen Unit-Tests nicht als erledigt dargestellt werden.
