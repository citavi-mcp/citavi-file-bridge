# Status, Lizenz und Drittanbieter-Hinweise

Unabhängige Citavi-Dateibrücke (`citavi-file-bridge`). Kein offizielles Produkt von Citavi oder dessen Hersteller.

## Projektlizenz

Dieses Repository steht unter der **MIT-Lizenz** (siehe [LICENSE](LICENSE)).

Citavi und dessen Assemblies (einschließlich `PDFNet.dll`) werden nicht mitgeliefert. Zum Ausführen und Kompilieren wird eine eigene lokale Citavi-7-Installation benötigt. Das Paket enthält keine Literaturdatenbanken, PDF-Volltexte, Word-Dokumente, Zitationsstile oder echten Sitzungsjournale.

## Drittanbieter-Hinweise (Third-Party Notices)

Teile der Citavi-SDK-Introspektions-, PDFTron-Textsuch-/-Extraktions-, PDF-Markierungs-, Anhangs-Cache-, Zitationsstil- und Wissensorganisator-Logik in `src/ReadAndInspect.cs`, `src/KnowledgeAndPdfEdits.cs` und `src/OrganizeAndStyleEdits.cs` wurden auf Basis von bzw. in Anlehnung an **ClaudeCitavi** (v0.4.1, https://github.com/DennisHertell/ClaudeCitavi) unter der MIT-Lizenz übernommen und an das dateibasierte, plan- und journalgebundene Sicherheitsmodell von `citavi-file-bridge` angepasst.

```text
MIT License

Copyright (c) 2026 Dennis Hertell

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```
