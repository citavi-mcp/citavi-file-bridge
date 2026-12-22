# Import und Rücknahme in v8

Die Importprüfung legt keine bibliografische Wahrheit fest. Sie verhindert die stille Anlage eines weiteren Titels, wenn der aktuelle Bestand einen plausiblen Treffer enthält.

## Vor einer Neuanlage

Als Kandidaten gelten:

- gleicher Titel nach NFKC-, Leerraum- und Groß-/Kleinschreibungsnormalisierung, gleicher Elternbezug und gleicher oder verwandter Buchtyp;
- gleiche syntaktisch gültige DOI, auch als DOI-URL angegeben;
- gleiche prüfzifferngültige ISBN, bei gleichem Elternbezug und gleichem oder verwandtem Buchtyp. ISBN-10 und äquivalente ISBN-13 werden verglichen.

Ein fehlendes oder abweichendes Jahr beweist keine unterschiedliche Arbeit. Unterschiedliche Auflagen werden nicht automatisch als Dubletten zusammengeführt oder als sichere Neuanlage behandelt. Die Fehlermeldung nennt die aktuellen Kandidaten-IDs. Beiträge erfordern ein passendes Elternwerk; eine gemeinsame Buch-ISBN identifiziert einen Beitrag nicht eindeutig.

Wenn nach Prüfung der Quelle tatsächlich eine separate Ausgabe oder ein separates Werk angelegt werden soll, muss der Auftrag **alle aktuellen Kandidaten-IDs exakt** und eine nicht leere Begründung enthalten:

```xml
<record type="Book" metadataOnly="true"
        allowNewDespite="11111111-1111-1111-1111-111111111111"
        allowNewReason="Andere Auflage anhand des Titelblatts verifiziert">
  <field name="Title">Synthetisches Beispielwerk</field>
  <field name="Edition">2</field>
  <field name="Year">2026</field>
</record>
```

Mehrere IDs werden durch Komma getrennt, ohne Leerzeichen. Fehlende, zusätzliche, ungültige oder doppelte IDs werden abgewiesen. IDs niemals aus einem anderen Projekt übernehmen. Die Freigabe und die Begründung stehen im Journal; sie erlauben keine Veränderung des Kandidaten. Ohne Kandidaten ist eine solche Freigabe unzulässig.

## Anhängen an einen vorhandenen Titel

`existingId` bedeutet: Metadaten behaupten und prüfen, Dateien anhängen. Es ist keine Metadatenkorrektur. Alle mitgelieferten Felder werden gegen den Bestand geprüft, ebenso mitgelieferte Autoren-/Herausgeberlisten in ihrer Reihenfolge, Verlag und Zeitschrift. Abweichungen führen vor dem Anhängen zur Abweisung. Nicht mitgelieferte Rollen oder Felder sind keine Behauptung über deren Leerheit.

Das Ergebnis nennt `metadataAction="assertions-only"` und `assertedFields`. Für bibliografische Änderungen weiterhin den kontrollierten Feldauftrag mit erwarteten Altwerten verwenden. Eine Dublettenfreigabe gehört ausschließlich zu Neuanlagen und ist mit `existingId` nicht erlaubt.

## Objektjournal und Fehlerbehandlung

Neue Referenzen, Personen, Verlage und Zeitschriften werden unmittelbar nach erfolgreicher Anlage als `createdObject` mit Typ, ID und Name protokolliert. Kategorieanlagen erhalten sofort einen `created`-Eintrag mit ID, Eltern-ID und Name. Die Rücknahme kennzeichnet jedes Objekt als `removed` oder `failed`; fehlgeschlagene Schritte behalten ihre Fehlermeldung. Eine extern verwendete neue Person, ein Verlag, eine Zeitschrift oder Kategorie wird nicht zwangsweise entfernt.

Dateien erhalten eine Eigentumsangabe (`created` oder `preexisting`); neu angelegte Anhangsverknüpfungen werden vor weiteren Arbeitsschritten mit ID protokolliert. Rücknahmeergebnisse für Verknüpfung und Datei bleiben im Journal. Vorhandene Dateien werden nicht gelöscht.

Wird nach einer SDK-Ausnahme eine zuvor nicht vorhandene, aber nicht eindeutig als eigene Anlage erfasste Person, ein Verlag oder eine Zeitschrift beobachtet, steht die ID unter `observedAfterFailure` mit `retained-untracked`. Solche Objekte werden bewusst nicht auf Verdacht gelöscht. Der Gesamtzustand wird `rollback-failed` und verlangt einen Abgleich.

Ein nicht beschreibbares Journal kann die Dokumentation der Rücknahme verhindern. Die bekannte Rücknahme wird trotzdem weiter versucht. Ein vorhandenes `prepared`-Journal mit Objekt-IDs ist kein Erfolgs- oder Misserfolgsbeweis: echten Bestand und Dateien prüfen. Keine blinde Wiederholung.

Die Regressionen verwenden flüchtige SDK-Projekte und simulierte Fehler. Sie belegen keine vollständige Transaktion, keine garantierte Wiederherstellung nach Prozessabbruch und keine Aussagen zum Papierkorb oder Speichern in einer echten Datenbank. Diese Punkte benötigen die getrennte Live-Matrix (R-01/R-02).
