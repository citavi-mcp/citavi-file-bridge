# Ergänzungen für Reparaturen und Duplikatantworten in v9

Das Basis-Dateiprotokoll bleibt Version 6. Die neue Clientfassung benötigt zusätzlich ein Sitzungsmanifest mit `attemptProtocol="1"`. Fehlt diese Fähigkeit, weist sie den Aufruf **vor dem Versand** ab. Ein alter Client kann weiterhin gewöhnliche Aufträge an das neue Makro senden; der neue Reparatur- und Antwortabgleich verlangt Client und Makro aus v9.

## Genau zugeordnete Antworten und Duplikate

Der Client erzeugt neben der frischen `requestId` eine frische `attemptId`. Das Makro übernimmt diese Kennung in die Antwort. Der Client wertet nur eine Antwort aus, deren Versuchskennung zum aktuellen Aufruf passt. Eine ältere Antwort mit gleicher Auftrags-ID kann dadurch nicht als neuer Erfolg erscheinen.

Ist die Auftrags-ID bereits verwendet, führt das Makro den neuen Auftrag nicht aus. Es verschiebt ihn in eine eindeutig benannte Quarantänedatei und schreibt zusätzlich `<attemptId>.duplicate-result.xml` mit `outcome="not-executed-duplicate"`. Die ältere Antwort und das ältere Journal bleiben unverändert. Der Client meldet diese Nichtausführung ausdrücklich und verwechselt sie nicht mit einem Timeout unklaren Ausgangs. Die Quarantänedatei bleibt als Beleg erhalten.

Bei anderen Zeitüberschreitungen gilt weiterhin: Ein bereits übernommener Auftrag kann ausgeführt worden sein. Nicht blind wiederholen; Status, Antwort, Journal und echte Daten prüfen.

## Beschädigte vorhandene Werte reparieren

Neue Feldwerte bleiben strikt: JSON-Strings, gültiger XML-Text, kein U+FFFD und kein nichtleerer Wert ausschließlich aus Whitespace. IDs und Feldnamen bleiben ebenfalls strikt.

Ein vorhandener beschädigter Wert darf dagegen als **exakter Altwert** verglichen werden. Falls nötig, wird er als skalarer XML-Wert mit `encoding="base64-utf16le"` transportiert. Die Kodierung bewahrt die UTF-16-Codeeinheiten einschließlich XML-ungültiger Zeichen oder isolierter Surrogates, ohne sie in XML-Text umzuwandeln oder stillschweigend zu ersetzen. Sie ist keine Erlaubnis, solche Daten als neue Werte zu schreiben.

Normale JSON-Aufträge können weiterhin `expected` als String enthalten. Der Client kodiert einen solchen Altwert bei Bedarf automatisch. Für bereits kodierte Ergebnisse von `get-field` steht alternativ **genau eines** von `expected` und `expectedBase64Utf16` zur Verfügung:

```json
[
  {
    "id": "EINE_AUS_DER_SITZUNG_GELESENE_TITEL_ID",
    "field": "CustomField2",
    "expectedBase64Utf16": "AQD9/w==",
    "value": "Geprüfter neuer Text"
  }
]
```

Die Beispielkennung ist kein ausführbarer Projektauftrag. Der Beispiel-Altwert enthält U+0001 und U+FFFD; er muss exakt dem tatsächlich gelesenen Wert entsprechen. Nichtkanonische oder ungerade Bytefolgen werden abgewiesen. Base64 identifiziert weder das Projekt noch die Quelle; die übrigen Projekt- und Altwertkontrollen bleiben erforderlich.

`get-field` und Journalwerte verwenden dieselbe skalare Kodierung, wenn Klartext nicht verlustfrei möglich ist. Ein Reparaturjournal hält den Originalwert genau fest und kennzeichnet den betroffenen Eintrag mit `priorValueRepair="true"` und `undoOriginalAllowed="false"`.

## Rücknahme und Grenzen

Undo und Restore dekodieren Journalwerte vor dem Vergleich. Ein gültiger ursprünglicher Wert darf gegen einen beschädigten aktuellen Wert wiederhergestellt werden. Soll dagegen ein ursprünglich beschädigter Wert erneut als **neuer** Wert geschrieben werden, wird die Rücknahme vor der Mutation abgewiesen; das kodierte Original bleibt im Journal erhalten.

Eine Reparatur ist daher nicht automatisch zu dem beschädigten Original rücknehmbar. Bei einem abgefangenen Teilfehler versucht die bestehende Kompensation weiterhin den Vorzustand wiederherzustellen. Das Citavi-SDK kann dabei beschädigten Text normalisieren. In diesem Fall muss das Journal `rollback-failed` melden; es darf keine exakte Rücknahme behaupten. Der kodierte Originalwert dient der Diagnose und ist keine vollständige Projektsicherung.

Die automatisierten Tests verwenden ausschließlich flüchtige synthetische SDK-Projekte. Da normale SDK-Setter manche ungültigen Zeichen bereits entfernen, werden beschädigte Altwerte nur innerhalb dieser Testfixtures gezielt im Rohdatenobjekt gesetzt. Das ist kein Produktions-Schreibpfad und kein Nachweis, dass solche Daten in einem konkreten Projekt vorliegen.
