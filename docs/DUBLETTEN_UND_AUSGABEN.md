# Dubletten und verschiedene Ausgaben prüfen

`scripts/analyze_duplicates.py` liest ausschließlich einen Citavi-XML-Snapshot. Es öffnet keine Citavi-Datenbank, liest keine PDFs und führt weder Änderungen noch Zusammenführungen aus. Benötigt wird Python 3.10 oder neuer; externe Bibliotheken sind nicht erforderlich.

```powershell
python .\scripts\analyze_duplicates.py --snapshot 'C:\CitaviTests\snapshot.xml' --output 'C:\CitaviTests\Dublettenbericht'
python -m unittest discover -s .\tests -p test_duplicates.py
```

Der Zielordner muss neu sein. Es entstehen eine JSON-Datei mit Belegen und bibliografischen Konflikten, eine TSV-Übersicht und eine kurze Erklärung. Der Bericht enthält Literaturdaten und gehört nicht in ein öffentliches Repository. Private Notizen und Abstracts werden nicht in den Vergleichsbericht übernommen. Der Eingabe-SHA-256 ermöglicht es, den ausgewerteten Snapshot eindeutig zu erkennen.

## Vergleichsregeln

- DOI-URLs und `doi:` werden auf dieselbe Kennung normalisiert.
- ISBN-10 und ISBN-13 werden anhand ihrer Prüfziffern validiert; äquivalente ISBN-10 werden nach ISBN-13 umgerechnet. Ungültige oder nicht eindeutig lesbare Werte landen in Warnungen.
- Titel werden nur durch Unicode-, Groß-/Kleinschreibungs- und Leerraumnormalisierung verglichen. Abweichende Untertitel bleiben sichtbar.
- Autoren, Herausgeber und Körperschaften werden als getrennte Rollen berücksichtigt. Vornamen und Reihenfolge bleiben erhalten; ein gemeinsamer Nachname ist kein Identitätsnachweis.
- Dokumenttyp, Elternwerk, Auflage, Jahr, Zeitschrift, Band, Heft und Seitenbereiche werden auf Konflikte geprüft.
- Eine gemeinsame ISBN bei unterschiedlichen Titeln kann auf Beiträge desselben Buchs hinweisen. Daraus wird keine Dublette abgeleitet.
- Unterschiedliche ISBNs allein beweisen weder ein anderes Werk noch eine andere Auflage: Print- und Digitalfassungen können verschiedene ISBNs haben.

## Bedeutung der Klassen

| Klasse | Bedeutung |
| --- | --- |
| `probable-duplicate` | Gleicher Titel, gültige gemeinsame Kennung, passende Personenrollen und keine erkannten bibliografischen Konflikte; weiterhin manuell prüfen. |
| `metadata-conflict` | Gemeinsame Kennung, aber widersprüchliche Angaben; zunächst Datensatz und Ausgabe prüfen. |
| `different-editions` | Gleicher Titel und passende Personenrollen, ausdrücklich unterschiedliche numerische Auflagen und keine gemeinsame Kennung. |
| `possible-format-variant` | Gleicher Titel und passende Personenrollen, unterschiedliche gültige ISBNs ohne sonstige erkannte Konflikte. |
| `possible-duplicate` | Titel und Personen stimmen überein, aber ein gemeinsamer starker Identifikator fehlt. |
| `possible-duplicate-missing-creators` | Gemeinsame Kennung und gleicher Titel, aber Personenangaben reichen nicht aus. |
| `possible-duplicate-contribution` | Ähnlicher Beitrag mit gemeinsamer Buch-ISBN; die ISBN identifiziert den Beitrag nicht eindeutig. |
| `related-records-review` | Titel und Personen deuten auf einen Zusammenhang hin, aber bibliografische Konflikte verhindern eine Dublettenvermutung. |
| `same-title-review` | Gleicher Titel ohne ausreichenden Personennachweis; kann ein anderes Werk oder ein gleich benannter Kommentarartikel sein. |
| `shared-isbn-only` | Gemeinsame ISBN bei unterschiedlichen Titeln; keine Dublettenbehauptung. |

Die Auswertung ist bewusst zurückhaltend. Fehlende Metadaten sind kein Beweis für Gleichheit. `different-editions` erkennt derzeit nur klar lesbare numerische Auflagen, etwa `3` und `4. Auflage`. Langformtexte, Übersetzungen, ähnliche Titel und eine umfassende Werk-/Ausgabenhierarchie erfordern weitere Analyse. Namen sind Vergleichsmerkmale, keine normierten Personenidentitäten.
