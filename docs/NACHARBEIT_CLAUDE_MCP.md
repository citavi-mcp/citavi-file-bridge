# R-04 aus dem unabhängigen MCP-Review – Brücke v9.3

Der SDK-freie Verbatim-Dispatcher aus Claudes Review zu MCP 0.1.0 reproduzierte einen Brückenabbruch bei U+0001 im Titel: Die Liste setzte ungültigen XML-Text direkt und `AtomicSave` war nicht mehr erfolgreich. Die Häufigkeit solcher gespeicherten Altwerte in echten Citavi-Projekten wurde nicht untersucht.

v9.3 ersetzt ausschließlich diese Titelzuweisung durch den bereits für Felder bewährten `WriteScalar`-Aufruf. XML-ungültige oder unklare Werte werden als kanonisches `base64-utf16le` transportiert; normale Titel bleiben Text. MCP 0.1.1 unterstützt beide Varianten. Ältere Clients können kodierte Listentitel nicht korrekt interpretieren und sollen für diesen Stand nicht verwendet werden.

Vier zusätzliche Regressionen führen die echte `ProcessRequestCoreAsync`-Funktion aus. In einer flüchtigen SDK-Engine mit expliziten In-Memory-Settings werden historische Titeldaten synthetisch unter Umgehung der sanierenden Standardsetter gesetzt: U+0001, einzelnes Surrogate, U+FFFD, Whitespace. Jeder Listenabruf muss exakt rücklesbar sein; ein nachfolgender Statusabruf muss weiter funktionieren. Die Daten existieren nur im Test, es wird keine Projektdatei geöffnet.

481 Prüfungen bestehen separat im ASCII- und Umlautpfad: 390 C#/PowerShell-Assertions und 91 Python-Testmethoden. Ein SDK-freier .NET-Gegenpart im MCP-Paket prüft zusätzlich XML-Interop. Keine Entfernung von Schutzprüfungen, keine Freischaltung weiterer Schreibfunktionen. Die Implementierungskennung und UI zeigen 9.3; Protokoll 6 / attemptProtocol 1 bleiben unverändert.

Der v9.2-Stand und seine Reviewbelege bleiben eingefroren. Die neue private Cloud-Konfiguration ist standardmäßig nur lesend und wurde nicht ausgeführt. Live-Snapshotformat, Cloud-Wordbindung, Serverrücklese und Wiederherstellung bleiben offen. Keine Original-Schreibfreigabe.
