> Historischer Reviewauftrag für v9.1. Der aktuelle Stand v9.2, die Antworten auf V91-01 bis V91-10 und verbleibende Nachweise stehen in [NACHARBEIT_CLAUDE_V92.md](NACHARBEIT_CLAUDE_V92.md). Dieser historische Auftrag ist keine Freigabe für Live-Aufrufe.

# Unabhängiger Review-Auftrag für Claude Code: Citavi File Bridge v9.1

Prüfe den v9.1-Quellstand unabhängig. Frühere Aussagen über bestandene Tests sind keine Beweise; führe die reproduzierbaren Prüfungen selbst aus. Verändere den geprüften Quellstand zunächst nicht. Der Auftraggeber wird deine Ergebnisse anschließend an Codex zurückgeben, damit Codex die Befunde nachvollziehen und beheben kann.

Zusätzlich zu den unten beschriebenen v9-Funktionen: Reproduziere die im lokalen v9-Live-Test gemeldete Compilerwarnung CS0162 an Zeile 30, Spalte 13 und prüfe die v9.1-Korrektur `AllowedProjectType: const -> static readonly`. Die drei Konfigurationen müssen ohne CS0162/CS0429 kompilieren; eine Warnungsunterdrückung oder Entfernung von Projektprüfungen wäre keine Lösung. Die v9-Live-Ergebnisse sind getrennt von der noch ausstehenden v9.1-Neuladung und der weiterhin nicht durchgeführten Cloud-Verifikation zu bewerten.

## Umfang

1. Prüfe die Nacharbeit von N8-01 bis N8-05 aus dem externen v8-Review. Reproduziere die alten Fehler möglichst zuerst an der unveränderten v8-Fassung und anschließend die korrigierten Fälle an v9. Berücksichtige, dass eine Überschrift ohne direkte oder geerbte Gliederungsebene nicht allein aufgrund ihres Texts als Überschrift angenommen werden darf.
2. Prüfe die neue getrennte Cloud-Konfiguration und den Cloud-C#-Kern: exakte ID/Typ/Name-Bindung, standardmäßig lesender Modus, ausdrücklich bestätigter Test-Schreibmodus, Berechtigungen, Verbindungszustand, Sperren, erneute Prüfungen vor Mutationen, Rücknahmen bei Zustandswechseln und ehrliche Speicherantworten. Suche insbesondere nach Pfaden, die eine lokale Anhangsstrategie oder Original-Schreibfreigabe in Cloud-Projekten ermöglichen.
3. Prüfe den separaten Cloud-PDF-Prototyp als nicht integrierten Baustein. Kompilierung und simulierte Abläufe beweisen keinen Upload. Beurteile Journal-Lücken zwischen SDK-Objektanlage und Journalpersistenz, Fehler nach bereits erfolgter Mutation, Hintergrundtasks, Verbindungswechsel, verbleibende Objekte und unbekannten Serverzustand.
4. Prüfe die Grenze zwischen lokalen Tests, synthetischen SDK-Tests und tatsächlichen Cloud-Nachweisen. Kennzeichne unbelegte Behauptungen. Ein `SaveAsync`-Abschluss darf nicht als unabhängiger Serverabruf ausgegeben werden.

## Sicherer Prüfrahmen

- Keine persönlichen Citavi-Projekte öffnen oder verändern. Keine gespeicherten Live-Aufträge ausführen.
- Keine Tokens oder Anmeldedaten aus Profilen lesen/kopieren. Keine Schutzprüfung abschalten.
- Normale automatisierte Tests verwenden synthetische Projekte und Dateien. Ein Cloud-Projekt wird dadurch nicht geöffnet oder erstellt.
- Die normale SDK-Desktop-Initialisierung ist nicht garantiert nebenwirkungsfrei. Sie darf nicht als bloß lesender Profiltest ausgeführt werden.
- Echte Cloud-Schreibtests sind in diesem Auftrag nicht automatisch freigegeben. Ein dafür vorgesehenes separates Testprojekt und seine vollständige Identität müssen unabhängig verifiziert sein. Ein Testnamen-Präfix ist kein Herkunftsnachweis.
- Keine optionalen Diagnosemakros für Prozessabbruch oder UI-Tests starten. Der Nutzer hat aktuell keine Zeit für manuelle Tests.
- Private Word-/Projektdateien und ausführliche private Zuordnungspläne gehören nicht in öffentliche Berichte.

## Reproduktion

Verwende Windows PowerShell 5.1 und die lokal installierten Citavi-Assemblies. Führe `scripts/Test-Bridge.ps1` mit einer neuen kurzen `-TestRoot` aus und die Python-Suite mit `python -m unittest discover -s tests -p 'test_*.py'`. Wiederhole die Einrichtung/Client-Suite mindestens in einem ASCII-Pfad und einem Umlautpfad. Erfasse exakte Testanzahlen und unterscheide Wiederholungen von unterschiedlichen Testfällen. Prüfe den separaten Cloud-Anhangsbaustein gemäß seiner Dokumentation.

## Gewünschtes Ergebnis

Schreibe einen lesbaren Bericht und eine JSON-Befundliste mit Schweregrad, Datei/Zeile, Auswirkung, reproduzierbarem Fall und erwartetem Verhalten. Lege neue Repro-Dateien bei und dokumentiere die tatsächlich ausgeführten Befehle samt SDK-/Python-Versionen. Gib getrennte Einschätzungen für lokale Testkopie, lokales Original, lesenden Cloud-Prototyp und schreibenden Cloud-Testprototyp ab. Für nicht durchgeführte Live-Tests ist ausdrücklich „nicht verifiziert“ anzugeben. Der Auftraggeber gibt Bericht und Repros danach an Codex zur Bearbeitung zurück.
