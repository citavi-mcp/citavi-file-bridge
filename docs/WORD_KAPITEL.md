# Quellen nach Word-Kapiteln zuordnen

Die Brücke nimmt geprüfte Kategorieaufträge entgegen. `scripts/plan_word_chapters.py` erstellt jetzt einen wiederverwendbaren **Lese- und Prüfplan** aus einer gespeicherten DOCX-Kopie und einem Citavi-XML-Snapshot. Das Skript schreibt weder in Word noch in Citavi und erzeugt keinen automatisch auszuführenden Änderungsauftrag.

```powershell
python .\scripts\plan_word_chapters.py --word 'C:\CitaviTests\Kopie.docx' --snapshot 'C:\CitaviTests\snapshot.xml' --profile .\examples\word-chapters-profile.json --output 'C:\CitaviTests\Kapitelplan.json'
python -m unittest discover -s .\tests -p test_word_chapters.py
```

Der Ausgabepfad muss neu sein. Beide Eingaben werden einmal gelesen und mit SHA-256 dokumentiert. Ein geänderter oder unsicherer Stand verlangt eine neue Auswertung und eine frische Statusprüfung vor späteren Schreibaufträgen. Die JSON-Ausgabe enthält Literaturdaten und Zitierstellen und gehört nicht in ein öffentliches Repository.

Das Profil legt 1–3 Überschriftenformatvorlagen fest. `numbering: none` erlaubt nur Überschriften ohne erkannte automatische Nummerierung. `german-law-v1` unterstützt ausdrücklich das kontrollierte Schema „Erster Abschnitt“, „§ 1“, „A.“ mit drei Ebenen, fortlaufenden §-Nummern, Buchstaben-Neustart und unterstütztem direktem Start-Override. Andere Nummerierungsdefinitionen und unabhängige Nummerierungsinstanzen werden abgewiesen. Es ist kein allgemeiner Word-Nummerierungsrenderer. Das Beispielprofil enthält deutsche interne Stil-IDs; bei anderen Dokumenten prüfen und anpassen.

Im Dokumentkörper sowie in Fuß-/Endnoten werden Citavi-Platzhalter gelesen; Fußnoten werden dem Kapitel ihrer Verankerung zugeordnet. Gelöschte Textteile werden ausgelassen. Gefundene Citavi-Felder in Textboxen, Kopf-/Fußzeilen oder anderen nicht unterstützten Teilen blockieren die Freigabe. Wiederholte identische Kapitelpfade werden abgewiesen. Nicht verankerte Nachweise und Nachweise vor der ersten Überschrift bleiben offen.

Projektpfade in Word-Eigenschaften und Snapshot werden verglichen. Fehlende oder abweichende Verknüpfung führt zu einem offenen Punkt. Die Quellenauflösung prüft alle ID-/StaticID-Kandidaten auf Eindeutigkeit und widersprüchliche DOI-, Jahres-, Auflagen-, ISBN- und Dokumenttypangaben. Eine Titel-Rückfallebene verlangt vollständige vorhandene Autorenidentitäten in gleicher Reihenfolge, Jahr und zusätzliche Auflagen- oder ISBN-Evidenz; ein Titel allein genügt nie. Bibliografische Richtigkeit wird dadurch nicht bewiesen.

`ready_for_review` bedeutet ausschließlich: im unterstützten Umfang wurden keine offenen Nachweise oder globalen Probleme erkannt. Es ist keine automatische Schreibfreigabe. Der vollständige Plan enthält jede Zitierstelle, Kandidaten, Zuordnungsmethode und Kapitelpfad.

Ein belastbarer Ablauf:

1. Mit einer gespeicherten Word-Kopie und einer vollständigen lokalen Citavi-Kopie arbeiten. Den gewählten Citavi-Projektpfad in der gespeicherten Word-Datei prüfen.
2. Überschriften im Dokumentkörper lesen und eine Hierarchie aufbauen. Formatvorlagen und direkte Absatzformatierung gemeinsam berücksichtigen.
3. Automatische Nummerierung aus `word/styles.xml` und `word/numbering.xml` auflösen: numId, abstractNumId, ilvl, start, lvlRestart und lvlOverride/startOverride. Ein einfaches Zählen von Überschriftentexten reicht bei Neustarts und direkten Overrides nicht.
4. TOC-Textmarken können eine Überschrift identifizieren. Zwischengespeicherte TOC-Titel, Seiten und §-Nummern können jedoch veraltet sein. Bei Abweichung aktuelle Nummerierungsregeln und Dokumenttext prüfen; keine Nummern stillschweigend erfinden.
5. Citavi-Feldcodes im Dokumentkörper sowie Fuß-/Endnoten auslesen. Fußnoten anhand ihrer Referenzstelle im Haupttext dem richtigen Kapitel zuordnen. In den Feldern enthaltene JSON-Typnamen sind Daten und dürfen nicht als ausführbare Typenanweisungen deserialisiert werden.
6. Referenzen über eindeutige ID/StaticID und bibliografische Konfliktprüfungen abgleichen. DOI und streng geprüfte Kombinationen aus Titel, Personen und Ausgabenangaben dienen als Rückfallebenen. Eine in Word zwischengespeicherte Quelle muss nicht als Titel im ausgewählten Projekt vorhanden sein.
7. Einen Plan mit Word-Dateihash, Quellen-IDs, Zitierstellen, Kapitelpfaden und offenen Zuordnungen speichern. Mehrfachzitate in verschiedenen Kapiteln führen zu mehreren Zuordnungen.
8. Den eigenen Kategoriebaum anlegen. Je Titel den aktuellen Kategorien-Altwert lesen und zusätzliche Links über `assign-categories` setzen. Vorhandene Kategorien erhalten.
9. Nach dem Speichern Kategorie-IDs, Namen, Elternbeziehungen, Links, Titelbestand und Word-Dateihash prüfen. Namen mit `rename-categories` ändern, statt Kategorien zu löschen und neu anzulegen.

Das Beispielprofil ist auf drei Inhaltsebenen begrenzt. Das ist keine allgemeine Annahme über andere Dokumente. Überschriftentypen, Nummerierung und gewünschte Tiefe müssen pro Dokument festgelegt und an echten Beispielen geprüft werden. Unzitierte Quellen werden durch diesen Ablauf nicht thematisch geraten und zugeordnet.

## Nummerierung und Kapitelgrenzen in v9

Auch nicht ausgewählte Absätze und ausgewählte Stile innerhalb nicht verarbeiteter Textboxen werden auf Teilnahme an der Überschriftenliste geprüft. Nicht ausdrücklich zugelassene Ebenensprünge und nachverfolgt gelöschte Überschriften sperren die Freigabe. Ungültiger Kapitelkontext wird bis zur nächsten gültigen Überschrift isoliert; bekannte höhere Ebenen bleiben zur Erholung erhalten. `resolvedReferenceId` und `identified_sources` unterscheiden gefundene Quellen von tatsächlich möglichen Kapitelzuordnungen.

Das Beispielprofil lässt ausdrücklich Buchstaben direkt unter einem Abschnitt zu:

```json
{
  "heading_styles": ["berschrift2", "berschrift3", "berschrift4"],
  "numbering": "german-law-v1",
  "allowed_direct_children": {"berschrift2": ["berschrift4"]}
}
```

Die Ausnahme gilt nur für dieses ausdrücklich benannte Eltern-/Kindpaar und verlangt weiterhin die geprüfte Abschnitts-/§-/Buchstabennummerierung. Es gibt keinen allgemeinen Schalter zum Überspringen fehlender Ebenen. Buchstaben zählen auch bei dieser direkten Unterordnung fort und beginnen nach dem nächsten Abschnitt wieder bei A. Eine fehlende Abschnittsebene wird dadurch nicht erlaubt. Die Ausnahme wird ohne unterstütztes Nummerierungsprofil abgewiesen.

Eine nicht ausgewählte tatsächliche Überschrift auf gleicher oder höherer Gliederungsebene als die oberste ausgewählte Ebene beendet einen vorhandenen Kapitelkontext. Maßgeblich ist `outlineLvl` aus direkter Absatzformatierung oder der Stilkette. Nachfolgende Nachweise, auch Fußnoten an diesen Stellen, bleiben ohne Kapitel, bis eine neue gültige ausgewählte Gliederung beginnt; der Plan nennt den Absatz und meldet einen offenen Punkt. Vor dem ersten Kapitel existiert noch kein übernommener Kontext, daher erzeugen bloße Frontmatter-Grenzen ohne Zitate keinen zusätzlichen Fehler. Tiefer liegende, nicht ausgewählte Unterüberschriften behalten die Zuordnung zur gewählten gröberen Kapitelebene.

Überschriften werden nicht aus ihrem Wortlaut erraten: Ein Absatz mit dem Text „Anhang“ ohne Gliederungsebene und ohne entsprechende Stilvererbung ist technisch ein Textabsatz. Die ursprüngliche externe W5-Probe enthielt genau diesen Metadatenmangel. Der Regressionstest für die Kapitelgrenze ergänzt deshalb eine tatsächliche Gliederungsebene; ein gesonderter Test stellt sicher, dass der ursprüngliche reine Textfall keine erfundene Überschrift erhält.

Fehlende oder zyklische Stilketten normaler Absätze erscheinen als offene Punkte mit Absatzindex, betroffenem Stil und fehlender/zyklischer Basis. Ein möglicherweise unbekannter Kapitelwechsel wird nicht durch eine alte Zuordnung übergangen. Unsichere ausgewählte Überschriften bleiben gesperrt; sie werden nicht durch geschätzte Nummern ersetzt. Die Diagnose bezeichnet eine beschädigte Absatzstilkette und behauptet nicht pauschal eine beschädigte Überschrift.

## Word nach Archivwiederherstellung

Die getestete Kopie Archiv -> lokal -> neues Cloud-Projekt erzeugt neue Titel-IDs; gleiche Titeltexte reichen deshalb nicht. Zuerst den fachlichen Abgleich mit `scripts/compare_restore.py` durchführen. Danach eine Kopie der Word-Testdatei öffnen und im Citavi-Reiter unter **Projekt -> Anderes Projekt verknüpfen** das neue Cloud-Testprojekt wählen. Nachweise aktualisieren und separat speichern. Keine Nachweise aus dem Dokument ins neue Projekt kopieren, solange ungeklärt ist, ob bereits vorhandene Werke korrekt erkannt werden. Bei Warnung oder fehlendem Nachweis stoppen und den Wortlaut sichern.

Nach der Neuverknüpfung `scripts/Word-Rueckweg-pruefen.ps1` mit den beiden Word-Dateien, den zugehörigen Snapshots und explizitem `-IdentityMapFile` ausführen. Die Prüfung bindet den Abgleich an beide Snapshot-Hashes, validiert die StaticIDs erneut und vergleicht alle Zitat-IDs in Reihenfolge sowie Identitätsfelder. Property_8 muss zur neuen Bindung passen. Sichtbar prüfen, dass alle Zitate weiterhin zu den richtigen Werken gehören. Automatisch erzeugte Vergleichsdaten sind keine Freigabe zum Schreiben und kein Ersatz für die Abnahme.

Menüfolge: [Citavi-7-Handbuch: Dokument verknüpfen](https://www1.citavi.com/sub/manual7/de/wai_assigning_a_project.html).
Beobachteter Word-Rückweg: Entry.ReferenceId kann die alte ID behalten, während Reference.Id bereits zum neuen Projekt gehört. Der Prüfhelfer löst dies nur mit explizitem geprüften ID-Abgleich und übereinstimmenden StaticIds auf; bloß sichtbare Nachweise oder gleiche Titeltexte reichen nicht. Dieser Fall wurde mit drei echten synthetischen Word-Nachweisen technisch und durch den Nutzer sichtbar bestätigt.
