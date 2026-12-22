## 02.12.2026 – Release Candidate `10.1-rc15` (RC14-Nachreview-Abschluss: exakter `ProjectUserSettings`-Schlüsselvergleich ohne `.Trim()`)

Auf Basis des unabhängigen Nachreviews zu `bruecke-10.1-rc14` (`9449d06`) wurde der einzige offene Befund (**1 P1**, `0` P0) vollständig geschlossen und offline verifiziert (**2417 PASS**, `0 FAIL`, Exit `0`):

- **P1 (Exakter SQLite-Schlüsselvergleich ohne `.Trim()` in `VerifySqliteArchiveContent`):**
  - `VerifySqliteArchiveContent` (`src/WritePlans.cs`) liest `ProjectUserSettings.Key` und `Value` nun ohne `.Trim()` und vergleicht den Schlüssel exakt (`StringComparison.Ordinal`) gegen `<aktuelle-Windows-SID>_ProjectUserSettings_CitationStyleId_1`. Ein Eintrag mit nachgestelltem (oder führendem) Leerzeichen erfüllt die Archivprüfung nicht mehr.
  - Abgesichert durch den neuen RC15-P1-Regressionstest in `tests/C101ExtendedTests.cs` (`<aktuelle-SID>_ProjectUserSettings_CitationStyleId_1 ` mit passendem Stilwert `styleB`, exakter Schlüssel fehlt → Abweisung mit `"Archiv-CitationStyleId (ProjectUserSettings) fuer aktuellen Benutzer"` und **`0` nativen Schreibaufrufen**); alle bisherigen Negativ- und Positivtests bleiben unverändert grün.
- **Live-Nachweise (bestätigt):** **15/15** neue 10.1-Schreiboperationsnamen kumulativ über RC11 (mit Live-Fixes: 13 Apply-/Save-Paare für 11 Operationsnamen) und getaggtes RC13 (6 Apply-/Save-Paare für 6 Operationsnamen, 2 Überschneidungen) zzgl. ungecachtem Cloud-Anhangs-Download (`CacheAsync`) und römischen PDF-`PageLabels` (`i`, `ii`, `1`).

### Offline- & Citavi-Archiv-Verifikation (`10.1-rc15`, 02.12.2026, Windows PowerShell 5.1 & Citavi 7.5.0.3 SDK, 0 FAIL, Exit 0)

- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 8 Source-Hashes in `src/core-version.json` `10.1-rc15`, nur zulässige Namespaces, kein `DllImport`/`Assembly.Load`, `Type.GetType` strikt auf `PDFNet` begrenzt, kein `SourcePath`-Bezug).
- `scripts/Test-Bridge.ps1 -C5Only -Parallel`: **2205 PASS, 0 FAIL, Exit 0** (alle 4 generierten Makros kompilieren ohne Warnungen gegen Citavi 7.5.0.3; `C5PlanTests` 837, `C5RelationTests` 139, `C5SafetyTests` 100, `C5PeopleTests` 70, `C5FieldTests` 49, `C5ArchiveProof` 96, `C5OriginalMode` 185, `C5MatrixWorkflow` 83, `C5Start` 59, `C5MatrixPreparation` 47, `C5PlanClient` 29, `C5Identity` 20, `C101CloudBlock.Tests.ps1` 45 sowie **`C101ExtendedTests` 442 PASS** inkl. neuem RC15-P1-Regressionstest für nachgestelltes Leerzeichen im `ProjectUserSettings`-Schlüssel mit `0` nativen Aufrufen).
- `tests/CloudClient.Tests.ps1` (35), `tests/Invocation.Tests.ps1` (52), `tests/ClientProtocol.Tests.ps1` (80), `tests/DispatchProtocol.Tests.ps1` (13 E2E): **180 PASS, 0 FAIL, Exit 0** (**gesamt 2417 PASS, 0 FAIL, Exit 0**).

## 02.12.2026 – Release Candidate `10.1-rc14` (RC13-Nachreview-Abschluss: strikte Benutzer-SID-Bindung in `ProjectUserSettings` & kumulative 15/15-Live-Zuordnung)

Auf Basis des unabhängigen Nachreviews zu `bruecke-10.1-rc13` (`3b1e20a..3e6f892`) wurden beide verbliebenen Befunde (**1 P0**, **1 P2**) vollständig geschlossen und offline verifiziert (**2414 PASS**, `0 FAIL`, Exit `0`):

- **P0 (Kein Übernehmen eines fremden `CitationStyleId`-Eintrags in `VerifySqliteArchiveContent`):**
  - `VerifySqliteArchiveContent` (`src/WritePlans.cs`) prüft in SQLite `ProjectUserSettings` nun ausschließlich den vollständigen Citavi-Benutzerschlüssel `<aktuelle-Windows-SID>_ProjectUserSettings_CitationStyleId_1` (Groß-/Kleinschreibung unempfindlich). Der frühere Einzeleintrag-Fallback (`styleRows.Count == 1`) wurde vollständig entfernt: Ein fremder Benutzereintrag ersetzt niemals einen fehlenden Eintrag des aktuellen Benutzers; ist die aktuelle Windows-SID nicht ermittelbar oder liegen mehrere Einträge für denselben Benutzer vor, bricht die Prüfung fail-closed ab.
  - Abgesichert durch den neuen Negativtest in `tests/C101ExtendedTests.cs` („genau ein fremder SID-Eintrag `S-1-5-21-999-1_ProjectUserSettings_CitationStyleId_1` mit passendem Stilwert `styleB`, kein Eintrag für aktuelle SID“ → Abweisung mit `"Archiv-CitationStyleId (ProjectUserSettings) fuer aktuellen Benutzer"` und nachgewiesenen **`0` nativen Schreibaufrufen**), den Mehrbenutzer-Negativtest (zwei fremde SIDs, `0` native Aufrufe) sowie den weiterhin grünen Positivtest für die eigene aktuelle SID.
- **P2 (Präzise kumulative Zuordnung der Live-Nachweise: `15/15 kumulativ über RC11 und RC13`):**
  - **13 Apply-/Save-Paare für 11 Operationsnamen** unter `10.1-rc11` (mit eingearbeiteten RC12-Live-Fixes): `add-task`, `update-task`, `undo-organize` (3×), `create-knowledge-item`, `update-knowledge-item`, `undo-knowledge`, `add-pdf-highlight`, `add-subheading`, `reorder-organizer`, `add-reference-link`, `set-citation-style` (zzgl. ungecachtem Cloud-Anhangs-Download via `CacheAsync` mit `dirty="False"`/`unsavedChangesCount="0"` und römischen PDF-`PageLabels` `i`, `ii`, `1`).
  - **6 Apply-/Save-Paare für 6 Operationsnamen** unter getaggtem `10.1-rc13`: `assign-groups`, `assign-keywords`, `reorder-categories`, `add-saved-search`, `set-citation-style` und `undo-organize` (zzgl. Live-P0-Negativgate gegen das Vor-Stilwechsel-Archiv).
  - Bei **2 Überschneidungen** (`set-citation-style`, `undo-organize`) ergibt das **15/15 neue 10.1-Schreiboperationsnamen kumulativ über RC11 und RC13** (`0 FAIL`).

### Offline- & Citavi-Archiv-Verifikation (`10.1-rc14`, 02.12.2026, Windows PowerShell 5.1 & Citavi 7.5.0.3 SDK, 0 FAIL, Exit 0)

- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 8 Source-Hashes in `src/core-version.json` `10.1-rc14`, nur zulässige Namespaces, kein `DllImport`/`Assembly.Load`, `Type.GetType` strikt auf `PDFNet` begrenzt, kein `SourcePath`-Bezug).
- `scripts/Test-Bridge.ps1 -C5Only -Parallel`: **2202 PASS, 0 FAIL, Exit 0** (alle 4 generierten Makros kompilieren ohne Warnungen gegen Citavi 7.5.0.3; `C5PlanTests` 837, `C5RelationTests` 139, `C5SafetyTests` 100, `C5PeopleTests` 70, `C5FieldTests` 49, `C5ArchiveProof` 96, `C5OriginalMode` 185, `C5MatrixWorkflow` 83, `C5Start` 59, `C5MatrixPreparation` 47, `C5PlanClient` 29, `C5Identity` 20, `C101CloudBlock.Tests.ps1` 45 sowie **`C101ExtendedTests` 439 PASS** inkl. neuem RC14-P0-Negativtest für genau einen fremden SID-Eintrag bei passendem Stilwert mit `0` nativen Aufrufen).
- `tests/CloudClient.Tests.ps1` (35), `tests/Invocation.Tests.ps1` (52), `tests/ClientProtocol.Tests.ps1` (80), `tests/DispatchProtocol.Tests.ps1` (13 E2E): **180 PASS, 0 FAIL, Exit 0** (**gesamt 2414 PASS, 0 FAIL, Exit 0**).

## 02.12.2026 – Release Candidate `10.1-rc13` (RC12-Nachreview-Abschluss: `ProjectUserSettings/CitationStyleId`-Archivabgleich, sektionsweiter Metadaten-Diff & 15/15 kumulativ über RC11 und RC13)

Auf Basis des unabhängigen Nachreviews zu `bruecke-10.1-rc12` (`3b1e20a`) wurden sämtliche drei Befunde (**1 P0**, **1 P1**, **1 P2**) adressiert, offline (`2412 PASS`, Exit `0`) sowie mit dem abschließenden Live-Lauf auf der synthetischen Cloud-Matrix (Citavi `7.5.0.3`, getaggtes Makro `10.1-rc13`, **`0 FAIL`**) verifiziert (Hinweis: die strikte Einzeleintrag-Benutzerbindung für `ProjectUserSettings` wurde anschließend in `10.1-rc14` nachgehärtet):

- **P0 (Projektweiter `ProjectUserSettings`/`CitationStyleId`-Abgleich am gesperrten SQLite-Archiv):**
  - `VerifySqliteArchiveContent` (`src/WritePlans.cs`) liest nun projektweit `ProjectUserSettings(Key, Value)` per `walkStrictTable` und vergleicht die benutzerspezifische `CitationStyleId` (in `10.1-rc14` auf den exakten Schlüssel `<aktuelle-Windows-SID>_ProjectUserSettings_CitationStyleId_1` verschärft) gegen `expectedSnapshot/ProjectUserSettings/CitationStyleId` (bzw. `CitationStyle`).
  - Ein noch frisches Archiv von vor einem `set-citation-style` scheitert beim Folgeplan (einschließlich `undo-organize`) vor dem ersten nativen Schreibaufruf (`0` native Aufrufe). Abgesichert durch 9 neue P0-Regressionstests in `tests/C101ExtendedTests.cs` sowie den Live-Beweis auf dem getaggten `10.1-rc13`-Makro.
- **P1 (Vollständige Sektionsprüfung in `VerifyModifiedMetaOnlyEntities`):**
  - `CanonicalSectionWithoutAllowedEntityMeta` (`src/WritePlans.cs`) entfernt ausschließlich `<ModifiedOn>` und `<ModifiedBy>` an den geplanten Ziel-IDs und vergleicht anschließend den gesamten Sektionsknoten (inkl. Sektionsattributen, Elementreihenfolge und Zusatzknoten) kanonisch. Abgesichert durch 3 neue P1-Negativtests in `tests/C101ExtendedTests.cs` (Attribut am `<Categories>`-Knoten, umgeordnete `<Category>`-Elemente, Attribut am `<KnowledgeItems>`-Knoten).
- **P2 (15/15 kumulativ über RC11 und RC13):**
  - **Live-Abschlusslauf auf dem getaggten Makro `implementationVersion="10.1-rc13"` (02.12.2026, Citavi `7.5.0.3`, synthetische Cloud-Matrix, `8 PASS, 0 FAIL`, 6 Apply-/Save-Paare für 6 Operationsnamen):**
    1. `assign-groups` (`plan` → `anwenden` → `speichern`): **PASS**
    2. `assign-keywords` (`plan` → `anwenden` → `speichern`): **PASS**
    3. `reorder-categories` (`plan` → `anwenden` → `speichern`): **PASS**
    4. `add-saved-search` (`plan` → `anwenden` → `speichern` & Live-Rücklese): **PASS**
    5. **Live-P0-Stilwechsel-Gate:** `set-citation-style` (`f1ed8f7d-...` → `9563ff4a-...`, **PASS**) → `undo-organize` mit dem noch frischen Vor-Stilwechsel-Archiv im `10.1-rc13`-Makro **vor jeder Mutation abgewiesen** (`Archiv-CitationStyleId (ProjectUserSettings) weicht vom Vorher-Snapshot ab ('f1ed8f7d-...' vs '9563ff4a-...')`, **PASS**) → `undo-organize` mit frischem Nach-Stilwechsel-Archiv **PASS** (Stil exakt wiederhergestellt auf `f1ed8f7d-...`).
  - Zusammen mit den zuvor unter `10.1-rc11` (mit RC12-Live-Fixes) belegten **13 Apply-/Save-Paaren für 11 Operationsnamen** (bei 2 Überschneidungen: `set-citation-style`, `undo-organize`), dem ungecachten Cloud-Anhangs-Download (`CacheAsync`, `dirty="False"`, `unsavedChangesCount="0"`) und den römischen PDF-`PageLabels` (`i`, `ii`, `1` via `PDFNet` `GetPageLabel`) sind **alle 15/15 neuen 10.1-Schreiboperationsnamen kumulativ über RC11 und RC13** und alle drei Live-Prüfpunkte mit **`0 FAIL`** live belegt.

### Offline- & Citavi-Archiv-Verifikation (`10.1-rc13`, 02.12.2026, Windows PowerShell 5.1 & Citavi 7.5.0.3 SDK, 0 FAIL, Exit 0)

- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 8 Source-Hashes in `src/core-version.json` `10.1-rc13`, nur zulässige Namespaces, kein `DllImport`/`Assembly.Load`, `Type.GetType` strikt auf `PDFNet` begrenzt, kein `SourcePath`-Bezug).
- `scripts/Test-Bridge.ps1 -C5Only -Parallel`: **2200 PASS, 0 FAIL, Exit 0** (Laufzeit **1:53 Min.** / **112,59 s**, alle 4 generierten Makros kompilieren ohne Warnungen gegen Citavi 7.5.0.3; `C5PlanTests` 837, `C5RelationTests` 139, `C5SafetyTests` 100, `C5PeopleTests` 70, `C5FieldTests` 49, `C5ArchiveProof` 96, `C5OriginalMode` 185, `C5MatrixWorkflow` 83, `C5Start` 59, `C5MatrixPreparation` 47, `C5PlanClient` 29, `C5Identity` 20, `C101CloudBlock.Tests.ps1` 45 sowie **`C101ExtendedTests` 437 PASS** inkl. aller 12 neuen RC13-P0/P1-Checks).
- `tests/CloudClient.Tests.ps1` (35), `tests/Invocation.Tests.ps1` (52), `tests/ClientProtocol.Tests.ps1` (80), `tests/DispatchProtocol.Tests.ps1` (13 E2E): **180 PASS, 0 FAIL, Exit 0** (**gesamt 2412 PASS, 0 FAIL, Exit 0**).

## 02.12.2026 – Release Candidate `10.1-rc12` (Live-Probelauf Teil 1 auf synthetischer Citavi-7.5.0.3-Cloud-Matrix: 11/15 10.1-Operationsnamen + zwei reale Live-SDK-Fixes)

Nach dem Go-Urteil für `bruecke-10.1-rc11` (`46eb8b6`) wurden sämtliche drei offenen Live-Prüfpunkte auf der synthetischen Cloud-Matrix (`CitaviBridgeTest-C5-Matrix-4`, Citavi `7.5.0.3`, Modus `CloudTestWrites`) live durchgeführt und mit **`0 FAIL`** bestanden. Zwei dabei erstmals unter realer Citavi-Cloud-Persistenz aufgetretene SDK-Verhaltensweisen wurden direkt behoben, live nachgeprüft und mit 11 neuen Offline-Regressionstests abgesichert:

- **Live-Fix 1 (`ExtractLocalPathFromResolved` & `CS0649`-Bereinigung in `src/ReadAndInspect.cs`):**
  - Bei einem ungecachten Cloud-Anhang (`LinkedResourceType.AttachmentRemote`, `CachingStatus.None`) liefert `LinkedResource.Resolve()` eine entfernte `https://`-Azure-Blob-URI (`IsFile == false`), deren `.LocalPath` ein Web-Pfad (`"/..."`) ist. `TryOpenSafeLocalAttachment` und `ResolveLocalAttachmentPath` prüfen über `ExtractLocalPathFromResolved` nun strikt `uri.IsAbsoluteUri && uri.IsFile`, sodass entfernte Cloud-URIs sauber zu `CacheAsync(null)` durchfallen, während UNC-`file:////`-URIs (`IsFile == true`) weiterhin vor jedem Cache-Aufruf fail-closed abgewiesen werden (`cacheCalls == 0`).
  - Initialisierung der fünf internen `*Override`-Test-Hooks mit `= null;` beseitigt zudem alle 5 `CS0649`-Warnungen im Citavi-Makro-Editor.
- **Live-Fix 2 (`VerifyModifiedMetaOnlyEntities` in `src/WritePlans.cs`):**
  - Beim Zuweisen neuer/geänderter Objekte aktualisiert Citavi 7.5.0.3 Cloud automatisch `<ModifiedBy>` und `<ModifiedOn>` auf verknüpften Ziel-Entitäten (beobachtet u. a. auf `<Category>` bei `create-knowledge-item` mit `categoryIds`). `VerifyModifiedMetaOnlyEntities` lässt ausschließlich `ModifiedBy`/`ModifiedOn` auf den geplanten Ziel-IDs (`Categories`, `Groups`, `Keywords`, `Locations`, `KnowledgeItems`, `ProjectUserSettings`) bei `create-knowledge-item`, `add-pdf-highlight`, `reorder-organizer`, `assign-groups`/`assign-keywords` und `set-citation-style` zu; jede inhaltliche Änderung (z. B. `Name`, `Text`) sowie jede Änderung an unbeteiligten Entitäten wird weiterhin strikt abgewiesen.

### Live-Probelauf auf der synthetischen Cloud-Matrix (02.12.2026, Citavi `7.5.0.3`, Modus `CloudTestWrites`, `0 FAIL`)

1. **Ungecachter Cloud-Anhangs-Download (`export-attachment -TriggerCache true` / `LinkedResource.CacheAsync`):** **PASS** – ungecachtes Cloud-PDF (`cached=false`, `207.079` Bytes) erfolgreich heruntergeladen und exportiert (`cacheTriggered="true"`, `dirty="False"`, `unsavedChangesCount="0"`).
2. **Gedruckte/römische PDF-Seitenlabels (`pdf-extract-text` / `PDFNet` `GetPageLabel`):** **PASS** – 3-Seiten-Cloud-PDF mit `/PageLabels << /Nums [0 << /S /r >> 2 << /S /D >>] >>` lieferte exakt `number="1" -> label="i"`, `number="2" -> label="ii"`, `number="3" -> label="1"`.
3. **Vollständiger Schreib-, Speicher-, Undo- & Archivgate-Durchlauf (`plan` → `anwenden` → `speichern` mit frischem `.ctv6archive` je Folgeplan):** **PASS (`0 FAIL`)**
   - `rebaseline-write-state` (`rebaselined-from-verified-archive`), `add-task`, **Live-Negativtest veraltetes Archiv im Makro** (abgewiesen vor jeder Mutation: `Archiv-Tabelle TaskItem hat abweichende Aufgabenanzahl gegenueber dem Snapshot (0 vs 1)`), `update-task`, `undo-organize` (Aufgabe), `create-knowledge-item` (`CoreStatementUpdateType="Manual"`), `update-knowledge-item`, `undo-knowledge`, `add-pdf-highlight` (`Annotation` + `EntityLink` auf realem Cloud-PDF), `add-subheading`, `reorder-organizer` (`AutoSort=false`), `undo-organize` (Organizer), `add-reference-link` (`sourceData="S. 99"`), `set-citation-style` (`Citavi Basis-Stil` → `Citavi Default Style`) und `undo-organize` (Zitationsstil zurück auf `Citavi Basis-Stil`).

### Offline- & Citavi-Archiv-Verifikation (`10.1-rc12`, 02.12.2026, Windows PowerShell 5.1 & Citavi 7.5.0.3 SDK, 0 FAIL, Exit 0)

- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 8 Source-Hashes in `src/core-version.json` `10.1-rc12`, nur zulässige Namespaces, kein `DllImport`/`Assembly.Load`, `Type.GetType` strikt auf `PDFNet` begrenzt, kein `SourcePath`-Bezug).
- `scripts/Test-Bridge.ps1 -C5Only -Parallel`: **2188 PASS, 0 FAIL, Exit 0** (Laufzeit **2:22 Min.** / **141,85 s**, alle 4 generierten Makros kompilieren ohne Warnungen gegen Citavi 7.5.0.3; `C5PlanTests` 837, `C5RelationTests` 139, `C5SafetyTests` 100, `C5PeopleTests` 70, `C5FieldTests` 49, `C5ArchiveProof` 96, `C5OriginalMode` 185, `C5MatrixWorkflow` 83, `C5Start` 59, `C5MatrixPreparation` 47, `C5PlanClient` 29, `C5Identity` 20, `C101CloudBlock.Tests.ps1` 45 sowie **`C101ExtendedTests` 425 PASS** inkl. aller 11 neuen RC12-Checks für `ExtractLocalPathFromResolved` und `VerifyModifiedMetaOnlyEntities`).
- `tests/CloudClient.Tests.ps1` (35), `tests/Invocation.Tests.ps1` (52), `tests/ClientProtocol.Tests.ps1` (80), `tests/DispatchProtocol.Tests.ps1` (13 E2E): **180 PASS, 0 FAIL, Exit 0** (**gesamt 2400 PASS, 0 FAIL, Exit 0**).

## 02.12.2026 – Release Candidate `10.1-rc11` (RC10-Nachreview-Abschluss: fail-closed Behandlung physisch verkürzter SQLite-Datensätze / `ALTER TABLE ... ADD COLUMN` in allen 16 Tabellenläufen)

Auf Basis des unabhängigen Nachreviews zu `bruecke-10.1-rc10` (`200036c`) wurde der verbliebene **P0-Befund** vollständig behoben und offline unter Windows PowerShell 5.1 & Citavi 7.5.0.3 SDK verifiziert (0 FAIL, Exit 0):

- **P0 (Kein stilles Überspringen physisch verkürzter SQLite-Datensätze bei `ALTER TABLE ... ADD COLUMN`):**
  - In `VerifySqliteArchiveContent` (`src/WritePlans.cs`) wurden alle 16 bisherigen `walkTable`-Aufrufe (`sqlite_master`, `Reference`, `Location`, `readTableGuidIds`, `readJoinTable`, `verifyGlobalNamedTable`, `TaskItem`, `KnowledgeItem`, `Person`, `KnowledgeItemCategory` global & `reorder-organizer`, `EntityLink`, `CategoryCategory`, `verifyKnowledgeItems`, `update-task`, `Category`) vollständig durch `walkStrictTable(tblLabel, rootPage, reqCols, cb)` ersetzt.
  - Sobald ein physischer SQLite-B-Tree-Datensatz weniger Felder enthält als `reqCols` (SQLite-Dateiformat Abschnitt 2.1, z. B. ältere Datensätze nach `ALTER TABLE ... ADD COLUMN`), bricht `walkStrictTable` sofort fail-closed mit `InvalidOperationException` ab (`"SQLite-Zeile in <Tabelle> hat physisch weniger Felder als benoetigt (<n> < <reqCols>; fehlendes Feld/ALTER TABLE nicht eindeutig auswertbar)."`). Keine einzige SQLite-Zeile wird jemals still übersprungen.
  - Zwei reale SQLite-`ALTER TABLE ... ADD COLUMN`-Regressionstests in `tests/C101ExtendedTests.cs` (auf Basis der echt von Citavi 7.5.0.3 erzeugten UTF-16LE-Datenbank) erzeugen physische 2-Feld-Datensätze unter einem 3-Spalten-DDL sowohl für eine zusätzliche `KnowledgeItemCategory`-Zuordnung (`ALTER TABLE KnowledgeItemCategory ADD COLUMN KnowledgeItemIndex INT`) als auch für `CategoryCategory` (`ALTER TABLE CategoryCategory ADD COLUMN [Index] INT DEFAULT 0`) und prüfen per `RejectWith` den exakten Ablehnungsgrund sowie **`0` native Schreibaufrufe**.

### Offline- & Citavi-Archiv-Verifikation (`10.1-rc11`, 02.12.2026, Windows PowerShell 5.1 & Citavi 7.5.0.3 SDK, 0 FAIL, Exit 0)

- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 8 Source-Hashes in `src/core-version.json` `10.1-rc11`, nur zulässige Namespaces, kein `DllImport`/`Assembly.Load`, `Type.GetType` strikt auf `PDFNet` begrenzt, kein `SourcePath`-Bezug).
- `scripts/Test-Bridge.ps1 -C5Only -Parallel`: **2177 PASS, 0 FAIL, Exit 0** (Laufzeit **2:01 Min.** / **121,34 s**, alle 4 generierten Makros kompilieren ohne Warnungen gegen Citavi 7.5.0.3; `C5PlanTests` 837, `C5RelationTests` 139, `C5SafetyTests` 100, `C5PeopleTests` 70, `C5FieldTests` 49, `C5ArchiveProof` 96, `C5OriginalMode` 185, `C5MatrixWorkflow` 83, `C5Start` 59, `C5MatrixPreparation` 47, `C5PlanClient` 29, `C5Identity` 20, `C101CloudBlock.Tests.ps1` 45 sowie **`C101ExtendedTests` 414 PASS** inkl. aller 4 neuen RC11-Checks für physisch verkürzte `ALTER TABLE`-Datensätze).
- `tests/CloudClient.Tests.ps1` (35), `tests/Invocation.Tests.ps1` (52), `tests/ClientProtocol.Tests.ps1` (80), `tests/DispatchProtocol.Tests.ps1` (13 E2E): **180 PASS, 0 FAIL, Exit 0**.

## 02.12.2026 – Release Candidate `10.1-rc10` (RC9-Nachreview-Abschluss: eindeutige SQLite-Integer-Positionen ohne Doppel-Index/REAL-Umwandlung & exakte Fehlertextprüfung `RejectWith`)

Auf Basis des unabhängigen Nachreviews zu `bruecke-10.1-rc9` (`c40fce0`) wurden beide verbliebenen Befunde (**1 P0**, **1 P2**) vollständig behoben und offline unter Windows PowerShell 5.1 & Citavi 7.5.0.3 SDK verifiziert (0 FAIL, Exit 0):

- **P0 (Eindeutige SQLite-Integer-Positionen für `CategoryCategory.[Index]` & `KnowledgeItemCategory.KnowledgeItemIndex`):**
  - `DecodeSqliteRecord` (`src/WritePlans.cs`) dekodiert SQLite-SerialType `7` (`REAL`) nun korrekt als IEEE-754-64-Bit-`double` statt als konstantes `0.0`.
  - `SqliteColStrictInt` akzeptiert ausschließlich gespeicherte SQLite-Integer (`row[col] is long`, SerialTypes `1..6`, `8`, `9`) und weist `NULL`, `REAL` (`double`), `TEXT` und `BLOB` explizit ab (`"kein gespeicherter SQLite-Integer"`).
  - Sowohl `CategoryCategory.[Index]` (je `ParentCategoryID`) als auch `KnowledgeItemCategory.KnowledgeItemIndex` (bei `reorder-organizer`) weisen doppelte Positionen innerhalb derselben Elternkategorie vor der Sequenzprüfung strikt ab (`"Doppelter CategoryCategory.Index"` / `"Doppelter KnowledgeItemIndex"`, keine GUID-Hilfssortierung mehr). Beide Fälle (`Index = 0` auf beiden Geschwistern sowie `REAL` `0.5` in `CategoryCategory.[Index]`) sind am echt von Citavi 7.5.0.3 gespeicherten UTF-16LE-Archiv mit **`0` nativen Schreibaufrufen** getestet.
- **P2 (Exakte Ablehnungsgrund-Prüfung & isolierter `TargetData`-Negativfall):** `tests/C101ExtendedTests.cs` führt `RejectWith(action, expectedSubstring, label)` ein und prüft neben `nc == 0` jeweils die konkrete Fehlermeldung für `EntityLink.SourceData`, den neuen isolierten `EntityLink.TargetData`-Negativfall (`"Archiv-TargetData von EntityLink"`), fehlende `EntityLink`-Pflichtspalten, veraltete `CategoryCategory.Index`-Reihenfolge, doppelte `CategoryCategory.Index`-Werte und `REAL`-`CategoryCategory.Index`-Werte.

### Offline- & Citavi-Archiv-Verifikation (`10.1-rc10`, 02.12.2026, Windows PowerShell 5.1 & Citavi 7.5.0.3 SDK, 0 FAIL, Exit 0)

- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 8 Source-Hashes in `src/core-version.json` `10.1-rc10`, nur zulässige Namespaces, kein `DllImport`/`Assembly.Load`, `Type.GetType` strikt auf `PDFNet` begrenzt, kein `SourcePath`-Bezug).
- `scripts/Test-Bridge.ps1 -C5Only -Parallel`: **2173 PASS, 0 FAIL, Exit 0** (Laufzeit **2:15 Min.**, alle 4 generierten Makros kompilieren ohne Warnungen gegen Citavi 7.5.0.3; `C5PlanTests` 837, `C5RelationTests` 139, `C5SafetyTests` 100, `C5PeopleTests` 70, `C5FieldTests` 49, `C5ArchiveProof` 96, `C5OriginalMode` 185, `C5MatrixWorkflow` 83, `C5Start` 59, `C5MatrixPreparation` 47, `C5PlanClient` 29, `C5Identity` 20, `C101CloudBlock.Tests.ps1` 45 sowie **`C101ExtendedTests` 410 PASS** inkl. aller 6 neuen RC10-Checks samt `RejectWith`-Fehlermeldungsprüfung).
- `tests/CloudClient.Tests.ps1` (35), `tests/Invocation.Tests.ps1` (52), `tests/ClientProtocol.Tests.ps1` (80), `tests/DispatchProtocol.Tests.ps1` (13 E2E): **180 PASS, 0 FAIL, Exit 0**.

## 01.12.2026 – Release Candidate `10.1-rc9` (RC8-Nachreview-Abschluss: `EntityLink.SourceData`/`TargetData` & `CategoryCategory.[Index]`-Sequenzabgleich)

Auf Basis des unabhängigen Nachreviews zu `bruecke-10.1-rc8` (`5e813b1`) wurden beide verbliebenen **P0-Archivbefunde** vollständig behoben und inklusive echter Citavi-7.5.0.3-UTF-16LE-Nachweise offline verifiziert (0 FAIL, Exit 0):

- **P0-1 (`EntityLink.SourceData` & `EntityLink.TargetData` verpflichtend im Makro-Archivleser):** `VerifySqliteArchiveContent` (`src/WritePlans.cs`) erzwingt nun alle 10 Pflichtspalten auf `EntityLink` (`ID`, `Indication`, `SourceID`, `TargetID`, `SourceType`, `TargetType`, `SourceData`, `TargetData`, `Notes`, `RelationType`) und vergleicht `SourceData` sowie `TargetData` je Link-ID exakt gegen den Vorher-Snapshot. Beide Test-Fixtures (`tests/C5PlanTests.cs`, `tests/C101ExtendedTests.cs`) speichern `SourceData` und `TargetData`; fehlende Spalten oder abweichende Seitenangaben scheitern vor dem ersten nativen Schreibaufruf (`nativeCalls == 0`). Am echt von Citavi 7.5.0.3 gespeicherten Querverweis (`SourceData="S. 99"`, `TargetData="S. 142"`) sind Positiv- und Negativfälle samt SQLite-Rücklese nachgewiesen.
- **P0-2 (`CategoryCategory.[Index]`-Reihenfolgevergleich je Elternknoten):** `VerifySqliteArchiveContent` (`src/WritePlans.cs`) verlangt die Pflichtspalte `Index` in `CategoryCategory`, ordnet alle Kinder je `ParentCategoryID` (inkl. `NULL` ↔ `00000000-0000-0000-0000-000000000000`) nach SQLite-`Index` und vergleicht per exaktem `SequenceEqual` gegen die XML-`<OnetoN>`-Sequenz (statt `SetEquals`). Sowohl in der bestehenden Folge `reorder-categories` → `reorder-organizer` als auch auf der echten Citavi-7.5.0.3-UTF-16LE-Datenbank scheitert ein vor der Kategorieumsortierung erzeugtes Archiv mit `0` nativen Aufrufen und erst das aktualisierte Archiv besteht.

### Offline- & Citavi-Archiv-Verifikation (`10.1-rc9`, 01.12.2026, Windows PowerShell 5.1 & Citavi 7.5.0.3 SDK, 0 FAIL, Exit 0)

- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 8 Source-Hashes in `src/core-version.json` `10.1-rc9`, nur zulässige Namespaces, kein `DllImport`/`Assembly.Load`, `Type.GetType` strikt auf `PDFNet` begrenzt, kein `SourcePath`-Bezug).
- `scripts/Test-Bridge.ps1 -C5Only -Parallel`: **2167 PASS, 0 FAIL, Exit 0** (Laufzeit **2:08 Min.**, alle 4 generierten Makros kompilieren ohne Warnungen gegen Citavi 7.5.0.3; `C5PlanTests` 837, `C5RelationTests` 139, `C5SafetyTests` 100, `C5PeopleTests` 70, `C5FieldTests` 49, `C5ArchiveProof` 96, `C5OriginalMode` 185, `C5MatrixWorkflow` 83, `C5Start` 59, `C5MatrixPreparation` 47, `C5PlanClient` 29, `C5Identity` 20, `C101CloudBlock.Tests.ps1` 45 sowie **`C101ExtendedTests` 404 PASS** inkl. aller 9 neuen RC9-Checks für `EntityLink.SourceData`/`TargetData` und `CategoryCategory.[Index]` auf synthetischen und echt von Citavi 7.5.0.3 erzeugten UTF-16LE-Archiven).
- `tests/CloudClient.Tests.ps1` (35), `tests/Invocation.Tests.ps1` (52), `tests/ClientProtocol.Tests.ps1` (80), `tests/DispatchProtocol.Tests.ps1` (13 E2E): **180 PASS, 0 FAIL, Exit 0**.

## 01.12.2026 – Release Candidate `10.1-rc8` (RC7-Nachreview-Abschluss: projektweiter `EntityLink`- & `CategoryCategory`-Archivabgleich, `afterAutoSort`-Prüfung & SDK-`Resolve()`-Fehlerauswertung)

Auf Basis des unabhängigen Nachreviews zu `bruecke-10.1-rc7` (`d865a1c`) wurden sämtliche **3 Befunde** (**1 P0-Blocker**, **2 P1**) vollständig behoben und inklusive des geforderten **Querverweis-Nachweises auf der echten Citavi-7.5.0.3-UTF-16LE-Datenbank** offline verifiziert (0 FAIL, Exit 0):

- **P0 (Projektweiter `EntityLink`- & `CategoryCategory`-Vollabgleich im Makro-Archivleser):** `VerifySqliteArchiveContent` (`src/WritePlans.cs`) prüft nun projektweit alle exportierten `EntityLink`-Einträge bidirektional gegen SQLite `EntityLink` (`ID`, `Indication`, `SourceID`, `TargetID`, `SourceType`, `TargetType`, `Notes`, `RelationType`; `PdfKnowledgeItem`-Zeilen werden bei fehlendem XML-Export sauber herausgefiltert) sowie die gesamte Kategoriehierarchie `CategoryCategory` (`ParentCategoryID` inkl. `NULL` ↔ `00000000-0000-0000-0000-000000000000`, `SubcategoryID`). Beide Test-Fixtures (`tests/C5PlanTests.cs`, `tests/C101ExtendedTests.cs`) befüllen `EntityLink` und `CategoryCategory` nun vollständig nach realem Citavi-7-Schema; Archive mit 0 `EntityLink`-Zeilen oder verfälschten Querverweis-Nutzdaten scheitern vor dem ersten nativen Aufruf (`nativeCalls == 0`).
- **P0-Nachweis (Querverweis + Aufgabe auf echter Citavi-7.5.0.3-UTF-16LE-Datenbank in `tests/C101ExtendedTests.cs`):**
  1. Ein echter `ReferenceLink` (`cr1` → `cr2`, `Notes="RC8 Citavi Gen CrossRef"`) wird über Citavi 7.5.0.3 (`SaveAsync()`) in die UTF-16LE-Datenbank gespeichert; anschließend wird `update-task` vorbereitet.
  2. Das Citavi-Archiv **ohne** diesen Querverweis scheitert mit **`0` nativen Aufrufen**; die Aufgabe bleibt unverändert.
  3. Das frische Citavi-Archiv **mit** Querverweis besteht `update-task` und enthält beim unabhängigen Rücklesen aus SQLite exakt denselben Querverweis mit beiden Titel-IDs (`SourceID == cr1.Id`, `TargetID == cr2.Id`, `Indication == "ReferenceLink"`, `Notes == "RC8 Citavi Gen CrossRef"`).
- **P1-1 (`afterAutoSort`-Live-Prüfung bei `add-subheading`-Kompensation):** `AddSubheading` (`src/OrganizeAndStyleEdits.cs`) hält neben `beforeAutoSort` und `actualOrder` nun auch den tatsächlich erreichten Nachher-Modus `afterAutoSort` auf `nativeReply` fest. `CompensateAddSubheading` prüft vor der ersten Entfernung sowohl die Live-Reihenfolge als auch `GetOrganizerAutoSort(cat.KnowledgeItems) == trustedAfterAutoSort`; wurde `AutoSort` zwischenzeitlich geändert (auch bei unveränderter Reihenfolge), bricht die Kompensation ohne Entfernen oder Zurücksetzen ab und hält `CloudWriteSafety` gesperrt.
- **P1-2 (Explizite SDK-`Resolve()`-Fehlerauswertung im Cloud-Anhangsexport):** `TryOpenSafeLocalAttachment` (`src/ReadAndInspect.cs`) entpackt `TargetInvocationException` aus dem Reflection-Aufruf von `Address.Resolve()` und lässt **ausschließlich** `FileNotFoundException` und `DirectoryNotFoundException` zu `CacheAsync` durchfallen. Jeder andere SDK-/Zugriffs-/Freigabefehler (z. B. `UnauthorizedAccessException` oder `IOException`) bricht `ExportAttachmentAsync` vor `CacheAsync` ab (`cacheCalls == 0`).

### Offline- & Citavi-Archiv-Verifikation (`10.1-rc8`, 01.12.2026, Windows PowerShell 5.1 & Citavi 7.5.0.3 SDK, 0 FAIL, Exit 0)

- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 8 Source-Hashes in `src/core-version.json` `10.1-rc8`, nur zulässige Namespaces, kein `DllImport`/`Assembly.Load`, `Type.GetType` strikt auf `PDFNet` begrenzt, kein `SourcePath`-Bezug).
- `scripts/Test-Bridge.ps1 -C5Only -Parallel`: **2158 PASS, 0 FAIL, Exit 0** (Laufzeit **2:01 Min.**, alle 4 generierten Makros kompilieren ohne Warnungen gegen Citavi 7.5.0.3; `C5PlanTests` 837 mit vollständigem `EntityLink`- & `CategoryCategory`-Schema, `C5RelationTests` 139, `C5SafetyTests` 100, `C5PeopleTests` 70, `C5FieldTests` 49, `C5ArchiveProof` 96, `C5OriginalMode` 185, `C5MatrixWorkflow` 83, `C5Start` 59, `C5MatrixPreparation` 47, `C5PlanClient` 29, `C5Identity` 20, `C101CloudBlock.Tests.ps1` 45 sowie **`C101ExtendedTests` 395 PASS** inkl. aller 13 neuen RC8-Checks samt Querverweis-Zwei-Plan-Nachweis auf echter Citavi-7.5.0.3-UTF-16LE-Datenbank).
- `tests/CloudClient.Tests.ps1` (35), `tests/Invocation.Tests.ps1` (52), `tests/ClientProtocol.Tests.ps1` (80), `tests/DispatchProtocol.Tests.ps1` (13 E2E): **180 PASS, 0 FAIL, Exit 0**.

## 01.12.2026 – Release Candidate `10.1-rc7` (RC6-Nachreview-Abschluss: projektweiter Zwei-Plan-Archivabgleich, Organizer-Kompensation, Win32-Cloud-Export & `compensation-rejected-journal-mismatch`)

Auf Basis des unabhängigen Nachreviews zu `bruecke-10.1-rc6` (`d423643`) wurden sämtliche **4 Befunde** (**1 P0-Blocker**, **2 P1**, **1 P2**) vollständig behoben und inklusive des geforderten **Zwei-Plan-Nachweises auf einer echt von Citavi 7.5.0.3 erzeugten UTF-16LE-Datenbank** offline verifiziert (0 FAIL, Exit 0):

- **P0 (Projektweite Archivprüfung über mehrere Schreibpläne hinweg):** `VerifySqliteArchiveContent` (`src/WritePlans.cs`) prüft nun nicht mehr nur die Zieltabelle der aktuellen Planoperation, sondern **projektweit sämtliche im Vorher-Snapshot vorhandenen Entitäten** gegen die gesperrte SQLite-Archivdatenbank: alle 15 bearbeitbaren `Reference`-Kernspalten (`Title`, `Subtitle`, `Year`, `Edition`, `Volume`, `Number`, `PlaceOfPublication`, `PageCount`, `PageRange`, `OnlineAddress`, `DOI`, `ISBN`, `TitleSupplement`, `AccessDate`, `CitationKey`) aller Titel, sämtliche `TaskItem`-Zeilen (`ID`, `ReferenceID`, `Name`, `State`, `Importance`, `Notes`), sämtliche `KnowledgeItem`-Zeilen (`ID`, `ReferenceID`, `Text`, `CoreStatement`, `CoreStatementUpdateType`, `PageRange`, `TextSourceTextFormat`), `Category`, `[Group]`, `Keyword`, `Person` (`LastName`/`FirstName`), `Periodical` sowie die Verknüpfungstabellen `ReferenceCategory`, `ReferenceGroup`, `ReferenceKeyword`, `ReferenceReference` und `KnowledgeItemCategory` (inkl. `KnowledgeItemIndex`). Ein nach Plan 1 veraltetes Archiv scheitert bei Plan 2 zwingend vor dem ersten nativen Schreibaufruf (`nativeCalls == 0`).
- **P0-Nachweis (Zwei-Plan-Beweis auf echter Citavi-7.5.0.3-UTF-16LE-Datenbank in `tests/C101ExtendedTests.cs`):**
  1. Plan 1 (`update-task`) ändert `Citavi Gen Task Before` → `Citavi Gen Task After` und speichert über Citavi 7.5.0.3 (`SaveAsync()`).
  2. Plan 2 (`update-knowledge-item`) wird auf dem neuen Vorher-Snapshot vorbereitet:
     - Das alte Plan-1-Archiv (mit `Citavi Gen Task Before`) **scheitert mit `0` nativen Aufrufen**; das Wissenselement bleibt unverändert.
     - Das aktualisierte Citavi-Archiv **besteht** Plan 2 und enthält bei direkter SQLite-Wiederherstellungsprüfung nachweislich **beide erwarteten Vorwerte** (`TaskItem.Name == "Citavi Gen Task After"` und `KnowledgeItem.Text == "Citavi Gen KI Before"`).
- **P1-1 (Vertrauenswürdige Organizer-Kompensation für `reorder-organizer` & `add-subheading`):**
  - `VerifyJournalMatchesPlanForCompensation` (`src/WritePlans.cs`) bindet bei `reorder-organizer` neben `beforeOrder` (gegen `ReadStrictOrganizerPositions(beforeSnapshot)`) auch `afterOrder` zwingend an das vertrauenswürdige In-Memory-Attribut `actualOrder` aus `nativeReply` (plus `targetOrder` bei `targetAutoSort="false"`).
  - `AddSubheading` / `CompensateAddSubheading` (`src/OrganizeAndStyleEdits.cs` + `src/WritePlans.cs`) sperren das Disk-Journal mit `FileShare.Read`, leiten `beforeOrder` aus dem vertrauenswürdigen `beforeSnapshot` sowie `beforeAutoSort` und `actualOrder` aus Snapshot/In-Memory-`nativeReply` ab, prüfen das Disk-Journal sowie die aktuelle Live-Reihenfolge vor jedem Eingriff und führen bei Widerspruch `0` Lösch- oder Umsortiervorgänge aus.
- **P1-2 (Präzise Win32-Fehlerunterscheidung im Cloud-Anhangsexport):** `OpenSafeLocalFileRead` (`src/ReadAndInspect.cs`) wertet unmittelbar nach `Win32Native.SafeCreateFile` `Marshal.GetLastWin32Error()` aus und wirft `FileNotFoundException`/`DirectoryNotFoundException` **ausschließlich** bei eindeutigem `ERROR_FILE_NOT_FOUND (2)` / `ERROR_PATH_NOT_FOUND (3)`, dagegen `UnauthorizedAccessException` bei `Win32=5` und `IOException` bei Sharing-/Lock-/Pinningfehlern (`Win32=32`, `33`). `TryOpenSafeLocalAttachment` fängt kein `IOException` mehr ab; `ExportAttachmentAsync` startet `CacheAsync` somit nur bei eindeutig fehlender Datei (`Win32=2/3`) und bricht bei Zugriffs-, Freigabe- oder Pinningfehlern vor dem SDK-Aufruf ab (`cacheCalls == 0`).
- **P2 (Eigener Rückgabestatus `compensation-rejected-journal-mismatch`):** `CompensationJournalMismatchException` (`src/WritePlans.cs`) trennt eine sichere Vorab-Ablehnung eines widersprüchlichen Kompensationsjournals (`postDiffCompensation="compensation-rejected-journal-mismatch"`, `0` Gegenbuchungen) eindeutig von Fehlern während der Rücknahme (`compensation-failed`).

### Offline- & Citavi-Archiv-Verifikation (`10.1-rc7`, 01.12.2026, Windows PowerShell 5.1 & Citavi 7.5.0.3 SDK, 0 FAIL, Exit 0)

- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 8 Source-Hashes in `src/core-version.json` `10.1-rc7`, nur zulässige Namespaces, kein `DllImport`/`Assembly.Load`, `Type.GetType` strikt auf `PDFNet` begrenzt, kein `SourcePath`-Bezug).
- `scripts/Test-Bridge.ps1 -C5Only -Parallel`: **2145 PASS, 0 FAIL, Exit 0** (Laufzeit **1:08 Min.**, alle 4 generierten Makros kompilieren ohne Warnungen gegen Citavi 7.5.0.3; `C5PlanTests` 837 mit UTF-16LE-SQLite- + Anhangs-Fixtures, `C5RelationTests` 139, `C5SafetyTests` 100, `C5PeopleTests` 70, `C5FieldTests` 49, `C5ArchiveProof` 96, `C5OriginalMode` 185, `C5MatrixWorkflow` 83, `C5Start` 59, `C5MatrixPreparation` 47, `C5PlanClient` 29, `C5Identity` 20, `C101CloudBlock.Tests.ps1` 45 sowie **`C101ExtendedTests` 382 PASS** inkl. aller 17 neuen RC7-Checks samt Zwei-Plan-Citavi-7.5.0.3-UTF-16LE-Archivnachweis).
- `tests/CloudClient.Tests.ps1` (35), `tests/Invocation.Tests.ps1` (52), `tests/ClientProtocol.Tests.ps1` (80), `tests/DispatchProtocol.Tests.ps1` (13 E2E): **180 PASS, 0 FAIL, Exit 0**.

## 01.12.2026 – Release Candidate `10.1-rc6` (RC5-Nachreview-Abschluss: alle 2 P0-Blocker & 2 P1 geschlossen + echter Citavi-7.5.0.3-UTF-16LE-Archivnachweis mit Aufgaben & Wissenselementen)

Auf Basis des unabhängigen Nachreviews zu `bruecke-10.1-rc5` (`2fe09c8`) wurden sämtliche **4 Befunde** (**2 P0-Blocker**, **2 P1**) vollständig behoben und inklusive eines echt von Citavi 7.5.0.3 erzeugten synthetischen UTF-16LE-Projektarchivs (2 Titel, 1 titelgebundene Aufgabe, 1 titelgebundenes Wissenselement) offline verifiziert (0 FAIL, Exit 0):

- **P0-1 (Exakte `ReferenceID`-Titelzuordnung für `KnowledgeItem` & `TaskItem` im Makro-Archivleser):** `VerifySqliteArchiveContent` (`src/WritePlans.cs`) verlangt nun verbindlich die Spalte `ReferenceID` in `KnowledgeItem` (`update-knowledge-item`, `add-pdf-highlight`, `reorder-organizer`, `add-subheading`) sowie in `TaskItem` (`update-task`, alle 6 Pflichtspalten `ID`, `ReferenceID`, `Name`, `State`, `Importance`, `Notes`) und vergleicht die SQLite-`ReferenceID` exakt gegen den Vorher-Snapshot – einschließlich `NULL`/leer für freie Gedanken und Projektaufgaben. Archive mit identischen Feldwerten, aber abweichender oder fehlender/gefälschter Titelzuordnung scheitern vor dem ersten nativen Schreibaufruf (`nativeCalls == 0`).
- **P0-2 (Vertrauenswürdige Vorab-Prüfung gesperrter Kompensationsjournale gegen In-Memory-Plan & Vorher-Snapshot):** `TryCompensateAfterDiffFailureAsync` (`src/WritePlans.cs`) öffnet vor jeder Gegenbuchung eine `FileShare.Read`-Sperre auf das Disk-Journal und prüft über `VerifyJournalMatchesPlanForCompensation` Operation, `requestId`, `projectKey`, Ziel-IDs, Felder sowie Vorher-/Nachherwerte sämtlicher reversibler 10.1-Operationen (`update-knowledge-item`, `update-task`, `assign-groups`, `assign-keywords`, `reorder-categories`, `reorder-organizer`, `set-citation-style`) gegen den vertrauenswürdigen In-Memory-Plan (`planCmd`) und `beforeSnapshot`. Bei jedem Widerspruch erfolgen `0` kompensierende Mutationen (`postDiffCompensation="compensation-rejected-journal-mismatch"`) und `CloudWriteSafety` wird gesperrt.
- **P1-1 (Unbedingte Guard-Prüfung vor `set-citation-style`-Rollback):** `SetCitationStyleCoreAsync` (`src/OrganizeAndStyleEdits.cs`) prüft `guard()` im `catch`-Pfad nach dem asynchronen `ChangeCitationStyleAsync`-Aufruf bedingungslos vor einem eventuellen Rollback-Stilwechsel; bei entzogener Freigabe erfolgt kein zweiter `ChangeCitationStyleAsync`-Aufruf und das Journal dokumentiert `state="rollback-blocked-by-guard"`.
- **P1-2 (Null Vorab-Metadatenabfragen im Anhangsexport):** `CitaviReadAndInspect.TryOpenSafeLocalAttachment` und `ExportAttachmentAsync` (`src/ReadAndInspect.cs`) führen vor der kernel-gepinnten Vorfahren-Kette in `OpenSafeLocalFileRead` ausschließlich reine Pfadsyntax-/Laufwerks-/Root-Prüfung aus (`0` `File.Exists`-/`GetAttributes`-Aufrufe vor dem Pinnen; jeder Pfadbestandteil wird genau einmal innerhalb der gepinnten Kette geprüft).
- **Echter Citavi-7.5.0.3-UTF-16LE-Archivnachweis (`TestRc6CitaviGeneratedUtf16ArchiveProof` in `tests/C101ExtendedTests.cs`):** Erzeugt über Citavis echte Desktop-SQLite-Persistenz (`CitaviEngine.CreateDesktopEngineAsync` + `Project.SaveVolatileProjectAsAsync` in einem isolierten Temp-Ordner) eine echte 540-KB-Citavi-7.5.0.3-SQLite-Datenbank (`Header[56..59] == 2`, **UTF-16LE**) mit **2 Titeln**, **1 titelgebundener Aufgabe** und **1 titelgebundenem Wissenselement**:
  - Das unveränderte Citavi-Archiv **besteht** `Apply` sowohl für `update-task` als auch für `update-knowledge-item`.
  - Nach Umhängen der `ReferenceID` auf den zweiten Titel bei 100 % identischen Feldwerten werden sowohl `update-task` als auch `update-knowledge-item` mit **`0` nativen Schreibaufrufen** abgewiesen.

### Offline- & Citavi-Archiv-Verifikation (`10.1-rc6`, 01.12.2026, Windows PowerShell 5.1 & Citavi 7.5.0.3 SDK, 0 FAIL, Exit 0)

- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 8 Source-Hashes in `src/core-version.json` `10.1-rc6`, nur zulässige Namespaces, kein `DllImport`/`Assembly.Load`, `Type.GetType` strikt auf `PDFNet` begrenzt, kein `SourcePath`-Bezug).
- `scripts/Test-Bridge.ps1 -C5Only -Parallel`: **2128 PASS, 0 FAIL, Exit 0** (Laufzeit **2:10 Min.**, alle 4 generierten Makros kompilieren ohne Warnungen gegen Citavi 7.5.0.3; `C5PlanTests` 837 mit UTF-16LE-SQLite- + Anhangs-Fixtures, `C5RelationTests` 139, `C5SafetyTests` 100, `C5PeopleTests` 70, `C5FieldTests` 49, `C5ArchiveProof` 96, `C5OriginalMode` 185, `C5MatrixWorkflow` 83, `C5Start` 59, `C5MatrixPreparation` 47, `C5PlanClient` 29, `C5Identity` 20, `C101CloudBlock.Tests.ps1` 45 sowie **`C101ExtendedTests` 365 PASS** inkl. aller 34 neuen RC6-Checks samt echtem Citavi-7.5.0.3-UTF-16LE-Archivnachweis).
- `tests/CloudClient.Tests.ps1` (35), `tests/Invocation.Tests.ps1` (52), `tests/ClientProtocol.Tests.ps1` (80), `tests/DispatchProtocol.Tests.ps1` (13 E2E): **180 PASS, 0 FAIL, Exit 0**.

## 01.12.2026 – Release Candidate `10.1-rc5` (RC4-Nachreview-Abschluss: UTF-16LE, alle 3 P0-Blocker, 6 P1 & 2 P2 geschlossen)

Auf Basis des unabhängigen Nachreviews zu `bruecke-10.1-rc4` (`00d65e5`) wurden sämtliche **11 Befunde** (**3 P0-Blocker**, **6 P1**, **2 P2**) vollständig behoben, die Test-Fixtures auf reales Citavi-7-**UTF-16LE** umgestellt und sowohl offline (0 FAIL, Exit 0) als auch gegen ein reales UTF-16LE-Matrixarchiv (38 Tabellen, 55 Titel, 5 PDF-Anhänge, rein lesend) verifiziert:

- **P1-UTF16LE (SQLite-Header-Kodierung im Makro-Archivleser):** `VerifySqliteArchiveContent` liest die Textkodierung aus den SQLite-Header-Bytes `56..59` (`1` = UTF-8, `2` = UTF-16LE, `3` = UTF-16BE) und übergibt sie an `WalkSqliteTableBTree` / `DecodeSqliteRecord` für alle Textspalten (inkl. `sqlite_master`). Das kompilierte RC5-Makro verifiziert das reale Citavi-7.5.0.3-UTF-16LE-Matrixarchiv (`55` Titel, `5` PDF-Anhänge 1:1 mit SHA-256) erfolgreich; alle synthetischen Archiv-Fixtures in `C5PlanTests.cs` und `C101ExtendedTests.cs` erzeugen nun `PRAGMA encoding = 'UTF-16le'` (zusätzlich bleibt ein UTF-8-Testfall abgedeckt).
- **P0-1 & P2-1 (Vollständiger Archiv-Vorwertvergleich & Pflichtspalten je Operation):**
  - `update-task` verlangt alle 5 Spalten (`ID`, `Name`, `State`, `Importance`, `Notes`) und vergleicht neben `Name`/`Notes` auch `State` und `Importance` über die exakten Citavi-SDK-Enum-Ganzzahlen (`TaskState`, `TaskImportance`).
  - `reorder-organizer` verlangt `KnowledgeItemIndex` in `KnowledgeItemCategory` und prüft die exakte sortierte Vorherreihenfolge statt nur Zugehörigkeit.
  - `apply-batch`/`undo` verlangt jede betroffene Spalte in `Reference` fail-closed (keine übersprungene Spalte bei Minimalarchiven), normalisiert und prüft `PageRange` (kein Auslassen mehr) und verwendet dieselbe XML-Aliasauflösung (`Doi`/`DOI`, `Isbn`/`ISBN`, `PubMedId`/`PubMedID`, `ArXivId`/`ArXivID`) wie der Checkpoint-Diff (**P2-1**).
- **P0-2 (Verpflichtender unabhängiger Cache-SHA-256 & bidirektionale Anhangs-Mengengleichheit):** `VerifySqliteArchiveContent` verlangt `Location.Address`, erzwingt bidirektionale Mengengleichheit zwischen Snapshot-Locations, SQLite-Locations (`LinkedResourceType` 1/2) und ZIP-Einträgen (`Citavi Attachments/*`) und bricht bei leerem, relativem oder lokal fehlendem `CacheFilePath` vor jedem nativen Schreibaufruf ab (kein optionales Überspringen des Inhalts-Hashs mehr).
- **P0-3 (Löschschutz bei `add-subheading`-Kompensation):** `WritePlans.Apply` übergibt die vertrauenswürdige In-Memory-`nativeReply`-Erstellungs-ID, die geplante Zielkategorie und den `beforeSnapshot` direkt an `CompensateAddSubheading`. Vor dem ersten `Remove` müssen ID-Übereinstimmung mit dem Journal, Zielkategorie, `KnowledgeItemType.Subheading` und Abwesenheit im Vorher-Snapshot feststehen; bei Widerspruch (z. B. manipuliertes Disk-Journal auf einen vorhandenen Gedanken) bleiben alle vorhandenen Objekte unberührt und `CloudWriteSafety` wird gesperrt.
- **P1-1 (Guard-Prüfung vor jedem inneren Rollback-Schritt):** `UpdateKnowledgeItems` (`KnowledgeAndPdfEdits.cs`) sowie `ReorderCategories`, `ReorderOrganizer`, `AssignTagCollectionCore` und `UpdateTasks` (`OrganizeAndStyleEdits.cs`) prüfen `guard()` vor jedem einzelnen Rollback-Schreibschritt (`state="rollback-blocked-by-guard"`). Bei Guard-Entzug mitten in einer Mehr-Element-Kompensation (z. B. nach Element 1 vor Element 2) stoppt die Rücknahme sofort ohne ungesichertes Zurückschreiben von Element 1 und meldet `postDiffCompensation="compensation-blocked-by-guard"`.
- **P1-2 (Fail-closed Organizer-Positionsdaten):** `ReadStrictOrganizerPositions` / `VerifyOrganizerKnowledgeItemCategories` weisen unvollständige `:position`-Werte bei `add-subheading` und `reorder-organizer` bereits in `Prepare` sowie im Nachher-Diff strikt ab (kein Überspringen der Reihenfolgeprüfung und kein widersprüchlicher `position="end"`-Fallback bei `afterId`).
- **P1-3 (Durchgehende PDF-Handle-Sperre bis nach der letzten Annotation):** `ResolveHighlightQuads` hasht jede Highlight-PDF direkt über `OpenSafeLocalFileRead` (`FileShare.Read`, gepinnte Vorfahren) und hält alle Handles in `CreateKnowledgeItems` und `AddPdfHighlights` bis im `finally`-Block nach Erstellung der letzten `Annotation` + `EntityLink` offen.
- **P1-4 & P2-2 (Strikte Vorfahren-Pinning-Kette & garantiertes `FileStream`-`Dispose`):** `OpenSafeLocalFileRead` führt vor dem Pinnen ausschließlich reine String-/Laufwerks-/Root-Prüfung (`ValidateSafeLocalPathSyntaxAndDrive`, 0 Metadatenabfragen) aus, verlangt ein gültiges `FILE_LIST_DIRECTORY`-Handle ohne `FileShare.Delete` für jeden einzelnen Vorfahren ohne Ausnahme und gibt den `FileStream` auf jedem Fehlerpfad (inkl. `fs.Length`-Fehler/Übergröße) explizit frei (**P2-2**).
- **P1-5 (Vollständige Nachmodus-Prüfung bei historischem RC2-Undo):** `VerifyUndoKnowledgeOrigin` (bei fehlendem `nativeJournalSha256`) sowie `BuildUndoKnowledgeCommand` / `ValidateUpdateSpecs` leiten `afterCoreStatementUpdateType="Manual"` verbindlich ab und lehnen fehlende oder widersprüchliche Modusangaben bereits in `Prepare` ab.

### Offline- & Realarchiv-Verifikation (`10.1-rc5`, 01.12.2026, Windows PowerShell 5.1 & Citavi 7.5.0.3 SDK, 0 FAIL, Exit 0)

- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 8 Source-Hashes in `src/core-version.json` `10.1-rc5`, nur zulässige Namespaces, kein `DllImport`/`Assembly.Load`, `Type.GetType` strikt auf `PDFNet` begrenzt, kein `SourcePath`-Bezug).
- `scripts/Test-Bridge.ps1 -C5Only -Parallel`: **2094 PASS, 0 FAIL, Exit 0** (Laufzeit **1:59 Min.**, alle 4 generierten Makros kompilieren ohne Warnungen gegen Citavi 7.5.0.3; `C5PlanTests` 837 mit UTF-16LE-SQLite- + Anhangs-Fixtures, `C5RelationTests` 139, `C5SafetyTests` 100, `C5PeopleTests` 70, `C5FieldTests` 49, `C5ArchiveProof` 96, `C5OriginalMode` 185, `C5MatrixWorkflow` 83, `C5Start` 59, `C5MatrixPreparation` 47, `C5PlanClient` 29, `C5Identity` 20, `C101CloudBlock.Tests.ps1` 45 sowie **`C101ExtendedTests` 331 PASS** inkl. aller 42 neuen RC5-Regressions- & Blocker-Checks).
- `tests/CloudClient.Tests.ps1` (35), `tests/Invocation.Tests.ps1` (52), `tests/ClientProtocol.Tests.ps1` (80), `tests/DispatchProtocol.Tests.ps1` (13 E2E): **180 PASS, 0 FAIL, Exit 0**.
- **Realer UTF-16LE-Archiv-Lesetest (rein lesend):** Kompiliertes `10.1-rc5`-Makro (`CitaviWritePlans.ArchiveLease`) gegen das vorhandene synthetische Citavi-7.5.0.3-Matrixarchiv (`CitaviBridgeTest-Matrix`, UTF-16LE, 38 Tabellen, **55 Titel**, **5 PDF-Anhänge** 1:1 mit SHA-256): **PASS, Exit 0**.

## 01.12.2026 – Release Candidate `10.1-rc4` (Nachreview-Abschluss: P0-Archiv-Entitäts-/Anhangsprüfung, 5 P1 & 1 P2 geschlossen)

Auf Basis des unabhängigen Nachreviews zu `bruecke-10.1-rc3` (`59a16ef`) wurden sämtliche **7 Befunde** (**1 P0-Blocker**, **5 P1**, **1 P2**) vollständig behoben, mit vollständigen 18-Tabellen-SQLite- und Anhangs-Fixtures abgesichert und offline unter Windows PowerShell 5.1 & Citavi 7.5.0.3 SDK verifiziert:

- **P0 (Vollständige Entitäts- und 1:1-Anhangsprüfung direkt am gesperrten Makro-Archivstream):** `WritePlans.VerifyArchiveZipSqlite` / `VerifySqliteArchiveContent` verifizieren am gesperrten `.ctv6archive`-Stream direkt in reinem C# sowohl alle `Citavi Attachments/*`-ZIP-Einträge (1:1-Zuordnung gegen SQLite `Location.Address`, Dateinamen-Hygiene, Größe > 0, exakte Endung & SHA-256 gegen lokalen Cache bei existierender Cache-Datei) als auch die wiederherstellbaren Vorherdaten sämtlicher betroffenen Entitäten des jeweiligen Plans (`Reference`-Skalarspalten, `KnowledgeItem` inkl. `Text`/`CoreStatement`/`CoreStatementUpdateType`/`PageRange`/`TextSourceTextFormat`, `TaskItem` inkl. `Name`/`Notes`, `Category`, `KnowledgeItemCategory`, `[Group]`/`ReferenceGroup`, `Keyword`/`ReferenceKeyword`, `EntityLink`, `Person`, `Periodical`, `ReferenceReference`, `ProjectSettings`/`ProjectUserSettings`). Minimalarchive mit lediglich `Reference` und `Location` sowie veraltete Entitätswerte oder fehlende/verfälschte PDF-Anhänge scheitern nun zwingend vor dem ersten nativen Schreibaufruf (`nativeCalls == 0`).
- **P1-1 (Live-Guard-Prüfung vor jedem kompensierenden Schreibschritt):** `TryCompensateAfterDiffFailureAsync` ruft den aktiven `guard()` vor Beginn und innerhalb jeder Gegenbuchung auf (kein leerer `delegate {}` mehr). Bei entzogener Freigabe oder Projektwechsel schreibt die Kompensation nicht mehr ins Projekt, meldet `postDiffCompensation="compensation-blocked-by-guard"` und lässt `CloudWriteSafety` über `FailAttempt` gesperrt.
- **P1-2 (`add-subheading` mit `position="end"` + `afterId` & verifizierte Kompensation):** `CitaviOrganizeStyle.ComputeExpectedSubheadingOrder` leitet die Sollreihenfolge (inkl. mittlerer `afterId`) einmalig für Executor und `VerifyOrganizerKnowledgeItemCategories` ab; `CompensateAddSubheading` (inkl. `ki.Categories.Remove(cat)` vor `cat.KnowledgeItems.Remove(ki)` und `project.Thoughts.Remove(ki)`) stellt Vorherreihenfolge und `beforeAutoSort` bei Diff-Fehlschlag verifiziert wieder her (`postDiffCompensation="compensated-verified"`).
- **P1-3 (Verpflichtendes PDF-Hash-Pinning bei `add-pdf-highlight`):** `ResolveHighlightQuads(..., requirePdfHash: true)` verlangt bereits in `Prepare` eine lesbare PDF-Datei und friert `expectedPdfSha256` auch bei expliziten `quads` ein; `ValidateCore`/`Apply` und geplante Ausführungen lehnen Pläne ohne gültigen 64-Hex-`expectedPdfSha256` vor jeder Mutation ab.
- **P1-4 (TOCTOU-freies Dateilesen im Anhangsexport):** `CitaviReadAndInspect.OpenSafeLocalFileRead` pinnt jeden Vorfahren-Ordner Top-Down über `mscorlib`-`Win32Native.SafeCreateFile` mit `FILE_LIST_DIRECTORY` ohne `FileShare.Delete` (blockiert konkurrierendes `Directory.Move`/Junction-Swap im Windows-Kernel), öffnet die Zieldatei mit `FILE_FLAG_OPEN_REPARSE_POINT`, prüft `FILE_TYPE_DISK` sowie Nicht-`ReparsePoint` an allen gepinnten Komponenten und liest `export-attachment` direkt über dieses Handle (0 `DllImport`, 0 `Assembly.Load`).
- **P1-5 (Vollständige historische RC2-Undo-Bindung ohne `nativeJournalSha256`):** `VerifyUndoKnowledgeOrigin` und `VerifyUndoOrganizeOrigin` prüfen bei historischen RC2-Versuchen ohne `nativeJournalSha256` sämtliche zurückzuschreibenden Felder — einschließlich `beforeCoreStatementUpdateType` — gegen den unabhängig gespeicherten Vorwärts-Snapshot `wp/before/CitaviExchangeData` und lehnen nicht belegbare oder abweichende Werte bereits in `Prepare` fail-closed ab.
- **P2-1 (`BeginSave` für RAM-only-`convert-commentary` mit erneuertem Archivbeleg):** Bei RAM-only-Plänen (`sdkSaveDuringApply="false"`) mit unveränderter Titel-ID-Menge prüft `BeginSave` den SQLite-Inhalt eines erneuerten Archivs gegen `SnapshotNode(plan)` (Vor-Save-Typ `BookEdited`, analog `Pruefe-Planarchiv.ps1:91-95`), während `archiveEvidence/@snapshotSha256` weiterhin an den Nachher-Checkpoint gebunden bleibt.

### Offline-Verifikation (`10.1-rc4`, 01.12.2026, Windows PowerShell 5.1 & Citavi 7.5.0.3 SDK, 0 FAIL, Exit 0)

- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 8 Source-Hashes in `src/core-version.json` `10.1-rc4`, nur zulässige Namespaces, kein `DllImport`/`Assembly.Load`, `Type.GetType` strikt auf `PDFNet` begrenzt, kein `SourcePath`-Bezug).
- `scripts/Test-Bridge.ps1 -C5Only -Parallel`: **2052 PASS, 0 FAIL, Exit 0** (alle 4 generierten Makros kompilieren ohne Warnungen gegen Citavi 7.5.0.3; `C5PlanTests` 837 mit 18-Tabellen-SQLite- + Anhangs-Fixtures, `C5RelationTests` 139, `C5SafetyTests` 100, `C5PeopleTests` 70, `C5FieldTests` 49, `C5ArchiveProof` 96, `C5OriginalMode` 185, `C5MatrixWorkflow` 83, `C5Start` 59, `C5MatrixPreparation` 47, `C5PlanClient` 29, `C5Identity` 20, `C101CloudBlock.Tests.ps1` 45 sowie **`C101ExtendedTests` 289 PASS** inkl. aller 12 neuen RC4-Regressions- & Blocker-Szenarien `P0-a..d`, `P1-1`, `P1-2a/b`, `P1-3a/b`, `P1-4`, `P1-5` und `P2-1`).
- `tests/CloudClient.Tests.ps1` (35), `tests/Invocation.Tests.ps1` (52), `tests/ClientProtocol.Tests.ps1` (80), `tests/DispatchProtocol.Tests.ps1` (13 E2E): **180 PASS, 0 FAIL, Exit 0**.

## Laufzeit der Offline-Prüfungen am 30.11.2026

Gemessen wurde die Gesamtlaufzeit von `scripts/Test-Bridge.ps1` unter Windows PowerShell 5.1. Jeder Lauf verwendete einen neuen Testordner auf demselben Rechner. Die Parallelläufe nutzten bis zu sechs Prozesse. Die Zeiten sind Einzelmessungen in Minuten und Sekunden.

| Prüfumfang | Vergleichslauf | Optimierter Parallellauf | Zeitersparnis | Bestanden je Lauf |
|---|---:|---:|---:|---:|
| Alle PowerShell- und SDK-Suiten des Teststarters | 17:09 seriell, gleicher Quellstand | 3:49 | 78 % | 3.922 |
| C5 mit `-C5Only -Parallel` | 2:21 parallel auf `59a16ef` | 2:01 | 14 % | 2.021 |

Alle vier Läufe endeten mit Exitcode 0. Für jedes Vergleichspaar wurden die PASS-Zeilen nach Ersetzen der zufällig erzeugten GUIDs sortiert und einschließlich ihrer Häufigkeit verglichen. Beide Paare enthielten dieselben Prüfnamen. Die C5-Prüfungen sind im Gesamtlauf enthalten.

Der Teststarter verteilt unabhängige Matrixabläufe und Watchdog-Fälle auf eigene Prozesse und Testordner. Die Watchdog-Tests durchlaufen ihre regulären Fristen. Beim Aufbau synthetischer Prüfarchive werden die SQLite-Schreibvorgänge je Datenbank in einer Transaktion gebündelt. Die Aufrufbeispiele stehen in der [Testanleitung](../README.md#tests-und-privatdaten).

## 30.11.2026 – Release Candidate `10.1-rc3` (Zweitreview-Abschluss: alle 3 P0-Blocker, 11 P1, 6 P2 & 4 Übergangsszenarien geschlossen)

Auf Basis des unabhängigen Zweitreviews zu `bruecke-10.1-rc2` (`c2ab2c3`) wurden sämtliche **3 P0-Blocker**, alle **11 P1-Befunde**, alle **6 P2-Befunde** sowie alle **4 fehlenden Übergangs-Testszenarien** vollständig behoben und offline verifiziert:

- **P0-1 (Vertrauenswürdige Archivbeleg-Inhaltsprüfung direkt im Makro):** `WritePlans.ArchiveLeaseForSnapshot` verifiziert am gesperrten `.ctv6archive`-Stream direkt in reinem C# ohne `Assembly.Load`/`DllImport` sowohl IEEE-CRC-32 und unkomprimierte Größe jedes ZIP-Eintrags als auch per Read-Only-SQLite-3-B-Tree-Parser (`sqlite_master`, `Reference`, `Location`, 16-Byte-BLOB- und TEXT-GUIDs, Interior- und Overflow-Pages) die exakte Übereinstimmung mit dem Snapshot. Minimalarchive (64-Byte-SQLite-Header-Stubs), manipulierte CRC-32-Bytes sowie fehlende Titel-IDs oder abweichende `ReferenceType`-Werte werden vor jeder Mutation abgewiesen. Alle Test-Fixtures in `C5PlanTests.cs` und `C101ExtendedTests.cs` erzeugen nun echte SQLite-`.ctv6`-Datenbanken.
- **P0-2 (Schutz gegen versehentliches Löschen von Gruppen-/Schlagwortzuordnungen):** `ValidateAssignTag` verlangt bereits in `Prepare` explizite `expectedIds`- und `targetIds`-Attribute (`HasAttribute`); fehlende Attribute werden niemals als leere Zielmenge gedeutet. Das ausdrückliche Leeren nicht-leerer Zuordnungen erfordert zusätzlich `allowClear="true"`.
- **P0-3 (Rich-Text-Schutz bei `update-knowledge-item`):** `RequirePlainTextKnowledgeItem` prüft direkt `TextSourceTextFormat == Text` und `TextComplexity == PureText` (ohne konvertierende `TextRtf`/`TextHtml`-Getter aufzurufen) und lehnt Textänderungen an formatierten RTF-/HTML-Wissenselementen bereits in `Prepare` und `Execute` fail-closed ab (`coreStatement`-Änderungen bleiben zulässig).
- **P1-1 bis P1-11 (Übergangsschutz & Tiefenhärtung):**
  - **P1-1:** Der SHA-256-Hash des abgeschlossenen nativen Vorwärtsjournals (`nativeJournalFile`, `nativeJournalSha256`) wird im unabhängigen `CloudWriteSafety`-Versuchsbeleg verankert und vor `undo-knowledge`/`undo-organize` zusammen mit allen historischen Feldern (`beforePageRange`, `beforeCoreStatement`, `beforeState`, `beforeImportance`, `beforeNotes`) geprüft.
  - **P1-2:** CSV-Listen in `Prepare` kanonisiert; nach nativem Erfolg und anschließendem Diff-Fehlschlag versucht `Apply` für reversible 10.1-Operationen automatisch eine gegen den Vorherstand (ohne `ModifiedOn`/`ModifiedBy`-Drift) verifizierte Gegenbuchung (`postDiffCompensation="compensated-verified"`), meldet `state="plan-failed-or-unknown"` und lässt `BeginSave` über `safety.FailAttempt` gesperrt.
  - **P1-3:** Timeout bei `ChangeCitationStyleAsync` startet kein konkurrierendes Rollback, sondern rastet `IsStyleChangePending` sitzungsweit ein (`state="failed-or-unknown"`, `pendingBackgroundTask="true"`) und blockiert jede Folge-Mutation über `GuardCloudMutation` selbst nach verspätetem Abschluss des Hintergrund-Tasks.
  - **P1-4:** `CreateAnnotationAndLink` erfasst `ann`- und `link`-IDs vor `Add` und bereinigt im `catch`-Pfad sowohl per Referenz als auch per ID (`0` Waisen).
  - **P1-5 & P1-6:** Pro-Element-Whitelist für `update-task` (inkl. Enum-Prüfung) und `update-knowledge-item`, exakte Prüfung von `KnowledgeItemCategories`/`Groups`/`Keywords` bei `create-knowledge-item`, `:position`-Positionsprüfung in `KnowledgeItemCategories` für `reorder-organizer`/`add-subheading` und exakter Multimengen-Vergleich bei `add-saved-search`.
  - **P1-7 & P1-8:** `ProjectUserSettings` wird für alle Operationen im Diff geprüft (nur bei `set-citation-style` gezielt geöffnet) und zwischen `Apply` und `BeginSave` gegen Drift abgesichert; `checkpointDiffVersion="10"` erzwingt bei `BeginSave` die erneute RC3-Prüfung offener RC1/RC2-`diffVersion="9"`-10.1-Pläne.
  - **P1-9, P1-10 & P1-11:** Netzlaufwerke (`DriveType.Network`/`Unknown`/`NoRootDirectory`) und erlaubte Wurzeln werden vor jedem Dateisystemzugriff geprüft, `ReparsePoint`s Top-Down ab Laufwerkswurzel; `add-pdf-highlight` friert aufgelöste `quads` + `expectedPdfSha256` bereits in `Prepare` ein und verifiziert das Live-SDK (`Source`, `Location`, `OriginalColor`, `Quads`); `lookup-identifier`, `export-attachment` und `inspect-object` (explizite Property-Whitelist pro Objekttyp) prüfen Projektmutationen im `finally`-Block auch im Ausnahme-/Timeout-Fall.
- **P2-1 bis P2-6:** `C101CloudBlock.Tests.ps1` setzt sämtliche Protokoll-Flags, übergibt gültige Payloads und prüft exakt die Modus-/Direktauftragssperre; `Prepare` weist veraltete `undo-knowledge`/`undo-organize`-Pläne ab; exklusive `< 24 h`-Archivgrenze (`>= 24 h` abgewiesen) einheitlich in `WritePlans.cs`, `Invoke-CitaviBridge.ps1.in` und `Pruefe-Planarchiv.ps1`; `export-ris` prüft `Task<bool>.Result`; `Apply` propagiert `diffVerified="false"`/`highlightDiffVerified="false"` sowohl auf das äußere `<result>` als auch auf `write-<PlanId>.xml`; `describe-type` enumeriert nur bereits geladene Citavi-/SwissAcademic-/PDFNet-Assemblies (0 neue Assembly-Loads).

### Offline-Verifikation (`10.1-rc3`, 30.11.2026, Windows PowerShell 5.1 & Citavi 7.5.0.3 SDK, 0 FAIL, Exit 0)

- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 8 Source-Hashes in `src/core-version.json` `10.1-rc3`, nur zulässige Namespaces, kein `Assembly.Load`, `Type.GetType` strikt auf `PDFNet` begrenzt, kein `SourcePath`-Bezug).
- `scripts/Test-Bridge.ps1 -C5Only -Parallel`: **2021 PASS, 0 FAIL, Exit 0** (alle 4 generierten Makros kompilieren ohne Unreachable-Code-Warnungen gegen Citavi 7.5.0.3; `C5PlanTests` 837 mit echten SQLite-Archiven, `C5RelationTests` 139, `C5SafetyTests` 100, `C5PeopleTests` 70, `C5FieldTests` 49, `C5ArchiveProof` 96 inkl. exakter `24 h`-Grenze, `C5OriginalMode` 185, `C5MatrixWorkflow` 83, `C5Start` 59, `C5MatrixPreparation` 47, `C5PlanClient` 29, `C5Identity` 20, **`C101CloudBlock.Tests.ps1` 45 PASS** mit spezifischer Direktauftragssperren-Prüfung sowie **`C101ExtendedTests` 258 PASS** inkl. aller 3 P0-Fälle, P1-1..P1-11, P2-2..P2-6, SQLite-Overflow-Pages und aller 4 Übergangsszenarien).
- `tests/CloudClient.Tests.ps1` (35), `tests/Invocation.Tests.ps1` (52), `tests/ClientProtocol.Tests.ps1` (80), `tests/DispatchProtocol.Tests.ps1` (13 E2E): **180 PASS, 0 FAIL, Exit 0**.

## 29.11.2026 – Release Candidate `10.1-rc2` (Review-Härtung: alle 8 P1, 11 P2, P3 & 9 Testbereiche geschlossen)

Auf Basis des externen Sicherheits- und Code-Reviews zu `bruecke-10.1-rc1` (`52c6867`) wurden alle **8 P1-Befunde**, alle **11 P2-Befunde**, sämtliche **P3-Punkte** sowie alle **9 fehlenden Testbereiche** vollständig umgesetzt und offline verifiziert:

- **P1-1 & P1-2 (Entitätsgenauer Checkpoint-Diff in `src/WritePlans.cs`):** Keine pauschalen Sektionsfreigaben mehr für alle 15 neuen Schreiboperationen. `Locations` wird für Wissens-/Highlight-Operationen niemals geöffnet; `CategoryCategories` prüft bei `reorder-categories` exakt die zulässige Eltern-ID (Elternwechsel werden blockiert); `ReferenceKeywords`/`ReferenceGroups` werden pro Ziel-Referenz exakt geprüft; `KnowledgeItems`, `TaskItems`, `EntityLinks`, `Categories` und `ProjectSettings` (`SavedSearches`) werden feld- und ID-genau gegen Sollwerte und gegen unbeteiligte Nachbar-Entitäten geprüft (inkl. Citavi-`QuotationIndex`-Neunummerierung ausschließlich an Geschwisterzitaten geplanter Titel). `ProjectUserSettings` wird bei allen 10.1-Operationen geprüft; bei `set-citation-style` sind ausschließlich `CitationStyle`/`CitationStyleId` zulässig (niemals `ProjectSettings`) plus verpflichtendem Live-SDK-Readback und ehrlichem `diffVerified="false"`, falls der XML-Export den Stil auslässt. Bei `add-pdf-highlight` verifiziert `VerifyCheckpointDiff` Live-SDK-`EntityLink` + `Annotation` und hält den gesamten XML-Snapshot streng unverändert (`diffVerified="false"`, solange Citavi `SaveAsXml` keine `PdfKnowledgeItem`-Links/Annotations exportiert).
- **P1-3, P1-4, P1-5 (Vollständiges Rückwärts-Rollback, ehrliche Journalzustände & Waisenschutz):** Alle mutierenden Wissens- und Organisationsbefehle (`update-knowledge-item`, `reorder-categories`, `reorder-organizer`, `add-subheading`, `set-citation-style`, `assign-groups`, `assign-keywords`, `add-reference-link`, `add-task`, `update-task`, `add-saved-search`) führen bei Fehlern ein vollständiges Rückwärts-Rollback durch und verifizieren das Ergebnis (`rolled-back` vs. `rollback-incomplete`, niemals verschluckt). `CreateAnnotationAndLink` bereinigt eine bereits angelegte `Annotation` per lokalem `try/catch` sofort, wenn `guard()` oder `EntityLinks.Add` danach scheitert; `CreateKnowledgeItems` registriert Objekte direkt nach `Add`. Fehlgeschlagene Wissens-/Organisationsaufträge sperren zudem `CloudWriteSafety` über `RelationOperationFailed()`.
- **P1-6 (Kryptografische Undo-Herkunft & Verbot von Undo-von-Undo):** `VerifyUndoKnowledgeOrigin` und `VerifyUndoOrganizeOrigin` binden `undo-knowledge` und `undo-organize` gegen `safety.FindCompletedAttemptByPlanHash`, `writePlanSha256`, `nativeRequestId`, Operation und Journal-Nutzdaten; Undo-Journale werden mit `operation="undo-knowledge"` / `"undo-organize"` markiert und können nicht erneut rückgängig gemacht werden.
- **P1-7 (Pfadsicherheit für Anhänge & PDFs):** `ValidateSafeLocalPath` prüft vor jedem Dateizugriff strikt auf UNC (`\\`, `//`, `\\?\`, `\\.\`), ADS, `FileAttributes.ReparsePoint` entlang aller Vorfahren, Obergrenze `200 MiB` und zulässige Citavi-Anhangs-/Cache-Ordner; `storage="linked"` verlangt explizites `-AllowLinked` (`allowLinked="true"`). `ResolveLocalAttachmentPath` weist `url` und UNC vor `Address.Resolve()` ab.
- **P1-8 & P2-1 bis P2-11 & P3:** Strikte Vorab-Validierung aller Payloads bereits in `WritePlans.Prepare` (inkl. Attribut-/Kind-Whitelists, Obergrenzen `MaxCategoryActions`/`MaxAffectedReferences`/max. 50 `targetIds`, keine numerischen Enums wie `"999"`, striktes `DueDate`, verpflichtendes `expectedAutoSort`/`targetAutoSort` bei `reorder-organizer`, exakter Reihenfolgeerhalt bei `assign-groups`/`assign-keywords`, Intra-Plan-Dublettenschutz, `NaN`/`Infinity`/invertierte Quads abgelehnt, 30s/45s/60s-CTS-Timeouts, `IsCloudCachePending`-Schreibsperre nach Cache-Timeout, `lookup-identifier` wirft bei Mutation + sperrt `CloudWriteSafety` + gibt nicht-lokalisierte `ReferenceTypeId` aus, `describe-type` nur über bereits geladene Assemblies, `Type.GetType` in `Independence.Tests.ps1` auf `PDFNet` eingeschränkt, exakte RIS-Transformer-Auswahl mit `RequireSetProp`, `InspectObject` mit `IsDirty`-Wächter & Pfad-Redaktion).

### Offline-Verifikation (`10.1-rc2`, 29.11.2026, Windows PowerShell 5.1 & Citavi 7.5.0.3 SDK, 0 FAIL, Exit 0)

- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 8 Source-Hashes in `src/core-version.json` `10.1-rc2`, nur zulässige Namespaces, kein `Assembly.Load`, `Type.GetType` strikt auf `PDFNet` begrenzt, kein `SourcePath`-Bezug).
- `scripts/Test-Bridge.ps1 -C5Only -Parallel`: **1944 PASS, 0 FAIL, Exit 0** (alle 4 generierten Makros kompilieren ohne Unreachable-Code-Warnungen gegen Citavi 7.5.0.3; inkl. `C5PlanTests` 837, `C5RelationTests` 139, `C5SafetyTests` 100, `C5PeopleTests` 70, `C5FieldTests` 49, **`C101ExtendedTests` 183 PASS** [alle 15 neuen Operationen E2E + negative Diff-Tests, Mid-Batch-Rollbacks + `rollback-incomplete`, Waisenschutz, After-Target-Organizer-Stubs, manipulierte Undo-Journale & Undo-von-Undo, Plan-Dry-Run-Ablehnungen, UNC/ADS/Junction/Größen-Pfadsicherheit, mutierender `lookup-identifier`-Stub, `set-citation-style`-`ProjectUserSettings`-Diff, Makro-Direktauftragssperre für alle 15 Ops] sowie neuer Suite **`C101CloudBlock.Tests.ps1` 45 PASS** [Client-Vorab-Sperre aller 15 Ops in `CloudReadOnly`, `CloudTestWrites` und `CloudOriginalWrites`]).
- `tests/CloudClient.Tests.ps1`, `tests/Invocation.Tests.ps1`, `tests/ClientProtocol.Tests.ps1`, `tests/DispatchProtocol.Tests.ps1`: **180 PASS (inkl. 13/13 E2E), Exit 0**.

## 29.11.2026 – Release Candidate `10.1-rc1` (MIT-Lizenz, Lese-/Diagnose-/PDF-/Anhangs-/Wissens-/Organizer-/Stilerweiterung)

Version `10.1-rc1` führt die drei neuen Module `src/ReadAndInspect.cs`, `src/KnowledgeAndPdfEdits.cs` und `src/OrganizeAndStyleEdits.cs` (inkl. MIT-Lizenz [LICENSE](../LICENSE) und Drittanbieter-Attribution für übernommene/angepasste ClaudeCitavi-v0.4.1-Bausteine in [NOTICE.md](../NOTICE.md)) ein und integriert alle 15 neuen Lesebefehle und 15 neuen geplanten Schreibbefehle in `CitaviBridge.cs.in`, `WritePlans.cs`, die Initializer sowie `Bruecke.ps1`/`Invoke-CitaviBridge.ps1.in`/`C5-Plan.ps1`.

### Offline-Verifikation (`10.1-rc1`, 29.11.2026, Windows PowerShell 5.1 & Citavi 7.5.0.3 SDK, 0 FAIL, Exit 0)

- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 8 Source-Hashes in `src/core-version.json` `10.1-rc1`, nur zulässige Namespaces, kein `Assembly.Load`, kein `SourcePath`-Bezug).
- `scripts/Test-Bridge.ps1 -C5Only -Parallel`: **1777 PASS, 0 FAIL, Exit 0** (alle 4 generierten Makros kompilieren ohne Unreachable-Code-Warnungen gegen Citavi 7.5.0.3; inkl. `C5PlanTests` 837, `C5RelationTests` 139, `C5SafetyTests` 100, `C5PeopleTests` 70, `C5FieldTests` 49, `C5Identity` 20 sowie der neuen Suite `C101ExtendedTests` **61 PASS**).
- `tests/ClientProtocol.Tests.ps1`, `tests/CloudClient.Tests.ps1`, `tests/Invocation.Tests.ps1`: **165 PASS (u. a. 52 Invocation-Checks), Exit 0**.
- `tests/DispatchProtocol.Tests.ps1`: **13/13 E2E PASS, Exit 0**.

### Live-Test `10.1-rc1` unter Citavi 7.5.0.3 (29.11.2026, synthetisch lokal + CloudReadOnly)

- **Lokal (`Synthetic.ctv6`, `LOCAL TEST`):**
  - `status`: `ok=true`, `citaviVersion="7.5.0.3"`, `dirty=False`.
  - SDK-Introspektion & Lesebefehle: `describe-type` (`KnowledgeItem`, 32 Properties), `find-members` (`CoreStatementUpdateType`, 4 Treffer), `inspect-object` (`Reference`, 104 Properties), `list-categories-tree` (9 Kategorien), `list-project-entities` (`persons`), `get-citation-style` (`Citavi Basis-Stil`, `customStylesDir7Exists=true`, 11 Stile), `find-citavi-duplicates`, `export-ris` (4 Titel, 688 Bytes) — alle `ok=true`.
  - **`lookup-identifier` (`10.1145/3065386`, Checkbox AUS):** `found=true` (*ImageNet classification with deep convolutional neural networks*), **`projectMutated="false"`**, `status` danach weiter `dirty="False"` (live als rein lesend ohne Projektmutation belegt). Befund für `10.1-rc2`: `referenceType` wurde lokalisiert (`Zeitschriftenaufsatz`) statt über `ReferenceType.Id` (`JournalArticle`) ausgegeben.
  - **`PDFNet.dll`-Kaltstart (ohne vorherige PDF-Vorschau in Citavi):** `export-attachment` (lokal, 628 Bytes, SHA-256), `pdf-extract-text` (Seite 1 vollständig extrahiert) und `pdf-search-text` (`matchCount=1`, Quads `1:72,717.3,153.36,731.172`) alle `ok=true`.
  - **Wissenselemente, PDF-Markierung, Organizer & Undo:** `create-knowledge-item` inkl. verknüpfter PDF-Markierung (`Annotation` + `EntityLink.PdfKnowledgeItemIndication`) mit `coreStatementUpdateType="Manual"`; nach `update-knowledge-item` (nur `text` geändert) blieb `coreStatement` exakt erhalten; `undo-knowledge` stellte den ursprünglichen Text exakt wieder her; `add-subheading` (`position="first"` → `pos0Id == subId`), `add-task` und `save` alle `ok=true`.
- **Synthetische Cloud-Matrix (`CitaviBridgeTest-C5-Matrix-4`, `CloudReadOnly`):**
  - `status`: `ok=true`, `citaviVersion="7.5.0.3"`, 60 Titel, `dirty=False`.
  - `export-attachment` auf Cloud-PDF (`storage="cloud"`, bereits im lokalen Cache `cachedVorher=true`): `ok=true`, 7.638 Bytes, SHA-256 verifiziert; `status` direkt danach `dirty="False"`, `unsavedChangesCount="0"`.
- **Noch offen für vollständige Live-Abdeckung vor Originalnutzung:**
  1. Ungecachter Cloud-Anhangs-Download (`cachedVorher=false` → `LinkedResource.CacheAsync` mit `cacheTriggered="true"` und `dirty="False"`).
  2. PDF mit echten gedruckten `PageLabels` (`GetPageLabel`).
  3. Geplantes Cloud-Speichern (`plan` → `anwenden` → `speichern`) für `create-knowledge-item`, `add-pdf-highlight`, `add-subheading`, `reorder-organizer` und `set-citation-style` auf der synthetischen Cloud-Matrix.

## 26.–29.11.2026 – Live-Abnahmen (Relationen, AP-C7 Probelauf / Tor G5) und Release Candidates `10.0-rc21` bis `10.0-rc26`

Nach dem Abschluss der AP-C6-Nacharbeit auf `bruecke-10.0-rc20` (`e433671`) wurden die Live-Relationstests und der vollständige AP-C7-Probelauf im Originalmodus an der synthetischen Cloud-Matrix bestanden (Tor **G5**). Anschließend wurden in `10.0-rc21` bis `10.0-rc26` der mehrstufige Kommentar-Umstellungsbefehl `convert-commentary`, das archivgeprüfte `rebaseline-write-state` sowie Realwelt-Härtungen am Archivbeleg und an der Wiederaufnahme nach abgebrochenen Nicht-Import-Plänen umgesetzt, getestet und lokal als `bruecke-10.0-rc21` bis `bruecke-10.0-rc26` getaggt:

### Live-Abnahmen auf synthetischer Cloud-Matrix (`bruecke-10.0-rc20`, 25.–26.11.2026)

- **Live-Relationstests (`CloudTestWrites`):** `merge-periodicals`, `set-parent-reference` und sitzungsübergreifendes `undo-relations` erfolgreich gegen die synthetische Cloud-Matrix live geprüft.
- **AP-C7 Probelauf im Originalmodus (`CloudOriginalWrites`, `originalModeMatrixProbe=true`, Tor G5 bestanden am 26.11.2026):**
  - 5/5 Pläne vollständig über den Originalmodus-Ablauf (Archiv `< 24 h`, Plan + SHA-256, Checkbox-Auto-Reset, `save`, unabhängige Prüfung) auf dem synthetischen Zielprojekt `CitaviBridgeTest-C5-Matrix-4` bestanden.
  - **AP-C3 PDF-Gegenprüfung:** Hochgeladene Test-PDF aus Citavi Web unabhängig heruntergeladen und verifiziert (2 Seiten, Markierungen/Inhalte erhalten, passendes Archivmitglied).
  - **AP-C2 vollständige Wiederherstellungsprobe:** Nachher-Archiv lokal wiederhergestellt und als neues Cloud-Projekt `CitaviBridgeTest-AP-C7-Restore` geprüft: **60/60 Titel**, 10 Personen, 6 Kategorien, 2 Zeitschriften, 7 PDF-Anhänge; 60 neu vergebene Titel-IDs eindeutig semantisch zugeordnet, **0 Feldabweichungen**, Relationen und PDF-Zuordnungen identisch (`semanticRestorationVerified=true`).

### Entwicklungsstand `10.0-rc21` bis `10.0-rc26` (27.11.2026)

- **`bruecke-10.0-rc21` (`2d7f1b5`):** Neue Relationsoperation `convert-commentary` (`BookEdited`/`CollectedWorks` -> `LegalCommentary` inkl. Kinder `Contribution` -> `ContributionInLegalCommentary`) sowie Realwelt-Korrekturen in `Pruefe-Planarchiv.ps1`.
- **`bruecke-10.0-rc22` (`33bfd99`):** Schrittweises Rückwärts-Rollback für `convert-commentary`, `undo-relations`-Herkunftsprüfung (`provenance`), strikte Sollwert-Diffprüfung und erweiterte Archivbeleg-Prüfungen.
- **`bruecke-10.0-rc23` (`c9b4121`):** 3n+1-Einzelschritt-Ausführung (`Detach` -> `ParentType` -> `ChildType` -> `Reattach`), `ReferenceContentSha256`-Integritätsprüfung pro Titel, Legacy-Checkpoint-Schutz und RAM-only-Save-Archivbindung.
- **`bruecke-10.0-rc24` (`811f353`):** Multi-Kommentar-Unterstützung in `convert-commentary` inklusive optionalem Anhängen verwaister Kommentarbeiträge sowie neuer Befehl `rebaseline-write-state` zum archivgeprüften Neu-Verankern der Cloud-Schreibbasis (bei aktiver `PermanentSaveBlocked`-Dauersperre dauerhaft abgewiesen).
- **`bruecke-10.0-rc25` (`5944efa`):** Verifizierte Zulassung einer durch Citavi beim Typwechsel ausgelösten automatischen `ShortTitle`-Aktualisierung (nur bei `ShortTitleUpdateType=Automatic` und exakter Übereinstimmung mit `BuildAutoShortTitle()`) sowie exakte Wiederherstellung (`recovered-exact`) in `CompareForRecovery` nach einem abgebrochenen Nicht-Import-Lauf.
- **`bruecke-10.0-rc26` (`398d348`):** Archivgeprüftes `rebaseline-write-state` auch nach einem abgebrochenen Nicht-Import-Fehlversuch (`failed-or-unknown` ohne `PermanentSaveBlocked`) zugelassen; bei gesetzter `PermanentSaveBlocked`-Dauersperre bleibt `rebaseline-write-state` weiterhin strikt gesperrt.

### Frische Offline-Verifikation (`bruecke-10.0-rc26`, 29.11.2026, Windows PowerShell 5.1 & Python 3.13, 0 FAIL, 0 SKIP, Exit 0)

- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 5 Source-Hashes in `src/core-version.json` `10.0-rc26`, kein `Assembly.Load`).
- `scripts/Test-Bridge.ps1 -C5Only -Parallel`: **1716 PASS, 0 FAIL, 0 SKIP, Exit 0** (4 Makro-Kompilierprüfungen ohne Unreachable-Code-Warnungen, `C5MatrixWorkflow` 83, `C5OriginalMode` 185, `C5Identity` 20, `C5Start` 59, `C5ArchiveProof` 94, `C5MatrixPreparation` 47, `C5PlanClient` 29, `C5FieldTests` 49, `C5RelationTests` 139, `C5PeopleTests` 70, `C5SafetyTests` 100, `C5PlanTests` 837 über 6 Shards).
- Python `unittest` (`tests/test_*.py`): **Ran 136 tests, OK, Exit 0**.
- `tools/pruefe_privatdaten.py --root . --private-terms-file <extern>`: **0 Funde, Exit 0**.
- **Bekannter Randfall in `10.0-rc26`:** `VerifyCheckpointDiff` prüft unveränderte `OnetoN`-Sektionen (`<ReferenceAuthors>`) reihenfolgesensitiv; sortiert Citavi unveränderte Autorenzeilen beim XML-Export nach `convert-commentary` um, kann ein Fehlalarm auftreten (ohne Datenverlust; vorgemerkt für Folgeversion).

## 26.11.2026 – P1-Nacharbeit Altpläne ohne `saveBeforeChangeset`: Release Candidate 10.0-rc20 (Offline-Verifikation, Tag `bruecke-10.0-rc20`)

Der P1-Befund aus dem unabhängigen Nachreview von `bruecke-10.0-rc19` (`build/n19f5fd/review.log`) wurde fail-closed geschlossen, über echte Cross-Version-Gegenproben gegen die tatsächlich kompilierten `rc12`-, `rc18`-, `rc19`- und `rc20`-Binaries sowie die vollständige Offline-Testsuite verifiziert und lokal als `bruecke-10.0-rc20` getaggt:

- **Ursache & Beleg-Audit:** Bei bereits unter `10.0-rc12`–`10.0-rc18` gespeicherten Plänen ohne `saveBeforeChangeset` erzeugen Verlauf A (`planBefore=20`, Vor-Save-Sync `20->21`, `save-before=21`, `save-after=21`) und Verlauf B (`planBefore=20`, synchroner Save `save-before=20 -> save-after=21`) auf Platte **byte-identische** Sicherheitsbelege (`cloud-write-safety.xml`, `write-<PlanId>.xml`, `safety-plan-<PlanId>.xml` auf 20, `safety-plan.xml` auf 21); die Sitzungsdatei `<Guid>.save-before.xml` trägt eine zufällige GUID ohne jede kryptografische oder strukturelle Bindung an `planId`, `planSha256` oder `requestId`. Eine automatische Unterscheidung ist ohne `saveBeforeChangeset` daher nicht belastbar möglich.
- **P1-Korrektur (`src/CitaviBridge.cs.in`):**
  - `SameAfterCloudSaveCommit` erzwingt bei fehlendem `saveBeforeChangeset` (`!hasSaveBeforeRev`) im gespeicherten Zustand (`!duringSaveCompleted`) nun strikt **`before == planBeforeRev`** (fail-closed bei `before > planBeforeRev`, sodass mehrdeutige Altpläne wie Fall B unter `rc12`/`rc18` – sowohl `20->21->22` als auch `21->22->23` – stets mit `PLANABWEICHUNG` und gesperrtem `RequireMutation()` abgewiesen bleiben; eindeutige Altpläne ohne Vor-Save-Sync mit `before == planBeforeRev` bleiben einmalig abgleichbar).
  - Neue `rc19`/`rc20`-Pläne mit kryptografisch in `write-<PlanId>.xml` (über `activeAttemptSha256`) gepinntem `saveBeforeChangeset` unterstützen Fall A (`planBefore=20`, Vor-Save-Sync `20->21`, `saveBeforeChangeset="21"`, `save-after=21`, später `21->22` mit striktem `<ModifiedOn>`-Fortschritt nur an berührten Entitäten) genau einmalig und sperren synchrone Saves über `saveCommitObservedPlanId` + `saveCommitObserved="true"`.
  - Zusätzlich prüft `SameAfterCloudSaveCommit` `planBefore/@ConnectionIdentifier == cloudId` und `saveBeforeRev >= planBeforeRev`; `SaveCompleted` weist einen rückwärts laufenden `Changeset` relativ zu `saveBeforeChangeset` fail-closed ab.
- **Sichere Fortsetzung für den belegten Live-Fall A (`rc12`):** Da der bestehende `rc12`-Sicherheitsstand (`before=21 > planBefore=20`, kein `saveBeforeChangeset`) bewusst fail-closed gesperrt bleibt, erfolgt die Fortsetzung ab Schritt 2/4 durch unveränderte Archivierung des alten `rc12`-Safety-Ordners (alle historischen Belege bleiben erhalten) und Fortführung auf dem am 25.11. per Diff und Citavi Web bestätigten `Changeset=22`-Stand mit dem bestehenden `rc12`-Vorwärtsjournal unter `rc20` (alle neuen Saves ab Schritt 2/4 pinnen `saveBeforeChangeset` und `saveCommitObserved`).
- **Kompatibilität (`src/WritePlans.cs`, `src/PeopleEdits.cs`, `src/RelationEdits.cs`, `scripts/Pruefe-Planarchiv.ps1`):** Version auf `10.0-rc20` angehoben (`checkpointDiffVersion="8"` unverändert); offene Altpläne (`10.0-rc5`–`10.0-rc19`) bleiben rückwärtskompatibel abschließbar; neue Vorwärtspläne verlangen strikt `10.0-rc20`.

**Geprüfte Offline-Läufe (`10.0-rc20`, Windows PowerShell 5.1 & Python 3.13, 0 SKIP, Exit 0):**
- **Echte Cross-Version-SDK-Proben (`bruecke-10.0-rc12`, `bruecke-10.0-rc18`, `bruecke-10.0-rc19`, `10.0-rc20` real kompiliert gegen Citavi-7-SDK):** **48/48 PASS, Exit 0** (Fall B `20->20/21` und `20->21/22` real unter `rc12` und `rc18` erzeugt -> P1 auf realem `rc19` reproduziert -> identische Ausgangsbelege unter `rc20` über `CompareForRecovery` und `Compare` mit `PLANABWEICHUNG` & gesperrtem `RequireMutation()` blockiert; Fall A mit neuem `rc20`-Plan inkl. Ablehnung ohne `ModifiedOn`, unberührtem Titel, `21->23`, zweitem `22->23` und sitzungsübergreifendem `undo-relations` bis `saved-sdk` mit wiederhergestellter Zeitschrift; realer `rc12`-Altplan sowohl eindeutig `21->21/21->22` als auch mehrdeutig `20->21/21->22` inkl. Belegerhalt-Nachweis)
- `scripts/Test-Bridge.ps1 -C5Only -Parallel` (**ASCII**): **1634 PASS, 0 SKIP, Exit 0** (darin `C5ArchiveProof` 75, `C5RelationTests` 102, `C5PeopleTests` 70, `C5SafetyTests` 100, `C5FieldTests` 49, `C5PlanTests` 811 über 6 Shards inkl. `RC20-1`–`RC20-4`: fehlender/manipulierter Planbeleg, fremde `ConnectionIdentifier` in `planBefore`, nicht-numerisches/widersprüchliches `saveBeforeChangeset`, `saveCommitObservedPlanId` + `saveCommitObserved="true"` auf Platte für `20->21` und `21->22`, Rückwärtssprung in `SaveCompleted`, gültiger `10.0-rc19`-Upgrade-Abschluss)
- `scripts/Test-Bridge.ps1 -C5Only -Parallel` (**Umlaut**): **1634 PASS, 0 SKIP, Exit 0** (Gesamtzeit Parallel-Suite 123,4 s)
- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 5 Source-Hashes in `src/core-version.json` `10.0-rc20`, kein `Assembly.Load`)
- `scripts/Test-CloudAttachmentPrototype.ps1`: **84 PASS, Exit 0**
- Zusätzliche Kernsuites & Protokoll-Suiten (alle **Exit 0**): `FieldTests` 44, `PdfImportTests` 50, `CloudImportTests` 42, `CloudPolicyTests` 104, `DispatchTests` 26, `CloudClient` 35, `ClientProtocol` 80, `DispatchProtocol` 13
- `tools/pruefe_privatdaten.py --root . --private-terms-file <extern>`: **147 Dateien gescannt, 0 Funde, Exit 0**
- Python `unittest`: **Ran 136 tests, OK, Exit 0**
- **Grenzen unverändert:** Alle Prüfungen liefen offline (simulierter Cloud-Upload); keine Konfiguration `Bruecke/Original/` erzeugt; `Nachweise/FREIGABE-ORIGINAL.json` bleibt gesperrter Entwurf.

## 26.11.2026 – Live-Befund Vor-Save-Hintergrundsync + Async-Commit: Release Candidate 10.0-rc19 (Offline-Verifikation, Tag `bruecke-10.0-rc19`)

Beim realen Fortsetzen von Schritt 2/4 auf `bruecke-10.0-rc18` gegen das Cloud-Testprojekt zeigte die exakte Zeitachse der Sitzungs-Snapshots einen zweiten realen Citavi-Cloud-Ablauf: Zwischen `Apply` (`Changeset=20`) und `BeginSave` (7 Sekunden später) rückte Citavi Clouds Hintergrund-Sync ohne Datenänderung auf `Changeset=21` vor (`save-before.xml` = `21`, `save-after.xml` = `21`, 0 Zeilen Differenz); erst 61 Sekunden nach `SaveAsync()` folgte der echte Server-Commit `Changeset=21 -> 22` + `<ModifiedOn> 21:44:17 -> 21:45:25` ausschließlich am vom Plan geänderten Titel. `rc18` hatte starr `before == planBeforeRev` (`21 == 20`) verlangt und diesen regulären Ablauf deshalb als `PLANABWEICHUNG` abgewiesen.

- **Präzise Bindung an `saveBeforeChangeset` und `saveCommitObservedPlanId` (`src/CitaviBridge.cs.in`, `src/WritePlans.cs`):**
  - `BeginSave` übergibt nun `currentSnapshot/@Changeset` an `MarkSaveAttempt(..., saveBeforeChangeset)`, welches die exakte Vor-Save-Revision im Planbeleg (`write-<id>.xml/@saveBeforeChangeset`) pinnt.
  - `SaveCompleted` prüft, ob `SaveAsync()` bereits synchron vorgerückt ist (`saveAfter > saveBeforeChangeset`), und setzt in diesem Fall dauerhaft `saveCommitObservedPlanId=PlanId` (sowie `saveCommitObserved="true"` am Planbeleg), sodass danach kein nachträglicher Revisionssprung mehr akzeptiert wird.
  - `SameAfterCloudSaveCommit` erzwingt für gespeicherte Pläne (`!duringSaveCompleted`) weiterhin strikte Einmaligkeit (`preCommitPlanId != PlanId && saveCommitObservedPlanId != PlanId && saveCommitObserved != "true"`), striktes `+1` (`before != UInt64.MaxValue && after == before + 1`), `before >= planBeforeRev` und bei vorhandenem `saveBeforeChangeset` exakt `before == saveBeforeRev`. Lag vor dem Save bereits ein Hintergrund-Sync (`before > planBeforeRev`, inkl. bestehender gespeicherter `rc12`–`rc18`-Pläne), wird zusätzlich ein **strikt vorwärts gerücktes `<ModifiedOn>` (`aDt > eDt`)** an mindestens einer vom Plan berührten Entität verlangt (reine `Changeset`-Sprünge ohne Zeitstempel-Commit wie in `B-P1-5` bleiben abgewiesen; alle unberührten Entitäten und Fachfelder bleiben bit-identisch).
  - Während `SaveCompleted` (`duringSaveCompleted == true`) wird neben `before + 1` auch ein synchroner Save-Commit direkt nach Vor-Save-Hintergrundsync (`saveBeforeRev > before && after == saveBeforeRev + 1`) sauber zugelassen.
- **Kompatibilität (`src/WritePlans.cs`, `src/PeopleEdits.cs`, `src/RelationEdits.cs`, `scripts/Pruefe-Planarchiv.ps1`):** Version auf `10.0-rc19` angehoben (`checkpointDiffVersion="8"` unverändert); offene Altpläne (`10.0-rc5`–`10.0-rc18`) bleiben rückwärtskompatibel abschließbar; neue Vorwärtspläne verlangen strikt `10.0-rc19`.

**Geprüfte Offline-Läufe (`10.0-rc19`, Windows PowerShell 5.1 & Python 3.13, 0 SKIP, Exit 0, Gesamtdauer 161,4 s im Parallel-Modus):**
- `scripts/Test-Bridge.ps1 -C5Only -Parallel` (**ASCII**): **1599 PASS, 0 SKIP, Exit 0** (darin `C5ArchiveProof` 73, `C5RelationTests` 102, `C5PeopleTests` 70, `C5SafetyTests` 100, `C5FieldTests` 49, `C5PlanTests` 778 über 6 Shards inkl. aller `RC19-1`–`RC19-3`-Regressionen: exakte Live-Zeitachse `20 -> 21 (Vor-Save-Sync) -> 21 (SaveAsync) -> 22 (+ModifiedOn)` für neue `rc19`- wie auch gespeicherte `rc12`-Pläne inkl. Ablehnung von `21 -> 22` ohne `ModifiedOn`, Ablehnung von `21 -> 23`, Einmaligkeits-Ablehnung von `22 -> 23` und erfolgreichem Folgeplan; Sperre nach synchronem `SaveAsync`-Commit über `saveCommitObservedPlanId` mit und ohne Vor-Save-Sync; gültiger `10.0-rc18`-Upgrade-Abschluss)
- `scripts/Test-Bridge.ps1 -C5Only -Parallel` (**Umlaut**): **1599 PASS, 0 SKIP, Exit 0**
- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 5 Source-Hashes in `src/core-version.json` `10.0-rc19`, kein `Assembly.Load`)
- `scripts/Test-CloudAttachmentPrototype.ps1`: **84 PASS, Exit 0**
- Zusätzliche Kernsuites & Protokoll-Suiten (alle **Exit 0**): `FieldTests` 44, `PdfImportTests` 50, `CloudImportTests` 42, `CloudPolicyTests` 104, `DispatchTests` 26, `CloudClient` 35, `ClientProtocol` 80, `DispatchProtocol` 13
- `tools/pruefe_privatdaten.py --root . --private-terms-file <extern>`: **147 Dateien gescannt, 0 Funde, Exit 0**
- Python `unittest`: **Ran 136 tests, OK, Exit 0**
- **Grenzen unverändert:** Alle Prüfungen liefen offline (simulierter Cloud-Upload); keine Konfiguration `Bruecke/Original/` erzeugt; `Nachweise/FREIGABE-ORIGINAL.json` bleibt gesperrter Entwurf.

## 26.11.2026 – Nacharbeit Cloud-Save-Commit Runde 5: Release Candidate 10.0-rc18 (Offline-Verifikation, Tag `bruecke-10.0-rc18`)

Der verbliebene P1-Befund aus dem externen Diff-Nachreview auf `bruecke-10.0-rc17` (sitzungsinterner Wiederholungsversuch ohne Neustart nach gescheiterter Phase 3) wurde fail-closed geschlossen, als Regressionstests (`RC18-1`–`RC18-3`) gegen das reale Citavi-7-SDK verankert und sauber als `10.0-rc18` getaggt:

- **P1 · Sitzungsinterner WAL-Rollforward vor jedem Vergleich (`src/CitaviBridge.cs.in`):** `Compare(...)` ruft unmittelbar nach `RequireState()` bei gesetztem `pendingCommitPlanId == PlanId` oder `preCommitPlanId == PlanId` nun auch **in derselben Sitzung** (ohne Neustart) `RecoverPendingPlanCommit(true)` auf.
  - Schlägt `Save()` in Phase 3 fehl (z. B. durch `FileShare.ReadWrite`-Sperre auf `cloud-write-safety.xml`), bleibt `pendingCommitPlanId == PlanId` gesetzt und `RequireMutation()` explizit gesperrt.
  - Beim nächsten `Compare` / `CompareForRecovery` in derselben Sitzung (nach Aufheben der Sperre) rollt `RecoverPendingPlanCommit(true)` die WAL-gepinnte Revision 22 atomar vorwärts (`planFileSha256=H_new`, `preCommitPlanSha256=H_old`, `safety-plan.xml=22`, `postcommit.xml` gelöscht; bei anhaltender Sperre vollständiges In-Memory-Rollback der Attribute). Ein veralteter SDK-Stand (Revision 21) wird danach sofort mit `PLANABWEICHUNG` abgewiesen und `RequireMutation()` bleibt gesperrt; bei Revision 22 gelingen `exact` und Folgepläne sauber.
  - Dasselbe gilt für eine vorübergehende Sperre auf `safety-plan.xml` in Phase 4 ohne Neustart.
- **Kompatibilität (`src/WritePlans.cs`, `src/PeopleEdits.cs`, `src/RelationEdits.cs`, `scripts/Pruefe-Planarchiv.ps1`):** Version auf `10.0-rc18` angehoben (`checkpointDiffVersion="8"` unverändert); offene Altpläne (`10.0-rc5`–`10.0-rc17`) bleiben rückwärtskompatibel abschließbar; neue Vorwärtspläne verlangen strikt `10.0-rc18`.

**Geprüfte Offline-Läufe (`10.0-rc18`, Windows PowerShell 5.1 & Python 3.13, 0 SKIP, Exit 0, Gesamtdauer 144,3 s im Parallel-Modus):**
- `scripts/Test-Bridge.ps1 -C5Only -Parallel` (**ASCII**): **1579 PASS, 0 SKIP, Exit 0** (darin `C5ArchiveProof` 71, `C5RelationTests` 102, `C5PeopleTests` 70, `C5SafetyTests` 100, `C5FieldTests` 49, `C5PlanTests` 760 über 6 Shards inkl. aller `RC18-1`–`RC18-3`-Regressionen: sitzungsinternes `Compare`/`CompareForRecovery` nach Phase-3-`FileShare.ReadWrite`-Sperre während gesperrtem Zustand und nach Freigabe gegen veralteten Stand 21 -> Rollforward auf 22 + `PLANABWEICHUNG` + `RequireMutation`-Sperre + sauberer Folgeplan bei 22, sitzungsinterne Phase-4-Erholung ohne Neustart sowie gültiger `10.0-rc17`-Upgrade-Abschluss)
- `scripts/Test-Bridge.ps1 -C5Only -Parallel` (**Umlaut**): **1579 PASS, 0 SKIP, Exit 0**
- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 5 Source-Hashes in `src/core-version.json` `10.0-rc18`, kein `Assembly.Load`)
- `scripts/Test-CloudAttachmentPrototype.ps1`: **84 PASS, Exit 0**
- Zusätzliche Kernsuites & Protokoll-Suiten (alle **Exit 0**): `FieldTests` 44, `PdfImportTests` 50, `CloudImportTests` 42, `CloudPolicyTests` 104, `DispatchTests` 26, `CloudClient` 35, `ClientProtocol` 80, `DispatchProtocol` 13
- `tools/pruefe_privatdaten.py --root . --private-terms-file <extern>`: **147 Dateien gescannt, 0 Funde, Exit 0**
- Python `unittest`: **Ran 136 tests, OK, Exit 0**
- **Grenzen unverändert:** Alle Prüfungen liefen offline (simulierter Cloud-Upload); keine Konfiguration `Bruecke/Original/` erzeugt; `Nachweise/FREIGABE-ORIGINAL.json` bleibt gesperrter Entwurf.

## 26.11.2026 – Nacharbeit Cloud-Save-Commit Runde 4: Release Candidate 10.0-rc17 (Offline-Verifikation, Tag `bruecke-10.0-rc17`)

Beide verbliebenen P2-Befunde aus dem externen Diff-Nachreview auf `bruecke-10.0-rc16` hatten dieselbe Grundursache (ungepinnte `postcommit.xml` vor dem Statusdatei-Commit) und wurden strukturell durch ein **4-Phasen-Write-Ahead-Log (WAL)** mit kryptografischer SHA-256-Bindung jeder Belegdatei behoben, als Regressionstests (`RC17-1`–`RC17-4`) gegen das reale Citavi-7-SDK verankert und sauber als `10.0-rc17` getaggt:

- **P2 · Kryptografisches SHA-256-Pinning von `postcommit.xml` vor dem Schreiben (`src/CitaviBridge.cs.in`):** `Compare(...)` berechnet `newPlanBytes` und `newPlanSha` im Speicher und persistiert in **Phase 1** zunächst die WAL-Absicht (`pendingCommitPlanId=PlanId`, `pendingCommitPlanSha256=newPlanSha`, `comparisonRequired="true"`) per `Save()` in `cloud-write-safety.xml`, **bevor** in **Phase 2** ein einziges Byte von `safety-plan-<PlanId>-postcommit.xml` geschrieben wird. Jede 1-Byte-Änderung in `postcommit.xml` – einschließlich XML-Einrückung, `<ProjectUserSettings>` (Sortiereinstellungen), Whitespace oder Zeitstempel – verletzt den gepinnten SHA-256 und scheitert sofort beim Neustart wie auch in der laufenden Sitzung fail-closed; eine ungepinnte `postcommit.xml` außerhalb eines WAL-Commits wird generell abgewiesen.
- **P2 · Atomarer Rollforward am Neustart verhindert Freigabe gegen veralteten SDK-Stand (`src/CitaviBridge.cs.in`):** Bricht der Prozess nach Phase 2 (`postcommit.xml` mit verifiziertem `pendingCommitPlanSha256` vorhanden) und vor Phase 3 ab, rollt `RecoverPendingPlanCommit()` beim Neustart nach exakter Hash- und XML-Prüfung (`precommit == H_old`, `postcommit == H_new`) atomar auf Revision 22 vorwärts (`planFileSha256=H_new`, `preCommitPlanSha256=H_old`, `safety-plan.xml=22`, `postcommit.xml` gelöscht). Ein veralteter SDK-Stand (Revision 21) wird danach auf beiden Vergleichswegen (`CompareForRecovery` und `Compare`) sofort mit `PLANABWEICHUNG` abgewiesen und `RequireMutation()` bleibt gesperrt; bei Abbruch nach Phase 1 vor Erstellung von `postcommit.xml` wird die WAL-Absicht sauber auf Revision 21 zurückgesetzt.
- **Kompatibilität (`src/WritePlans.cs`, `src/PeopleEdits.cs`, `src/RelationEdits.cs`, `scripts/Pruefe-Planarchiv.ps1`):** Version auf `10.0-rc17` angehoben (`checkpointDiffVersion="8"` unverändert); offene Altpläne (`10.0-rc5`–`10.0-rc16`) bleiben rückwärtskompatibel abschließbar; neue Vorwärtspläne verlangen strikt `10.0-rc17`.

**Geprüfte Offline-Läufe (`10.0-rc17`, Windows PowerShell 5.1 & Python 3.13, 0 SKIP, Exit 0, Gesamtdauer 137,1 s im Parallel-Modus):**
- `scripts/Test-Bridge.ps1 -C5Only -Parallel` (**ASCII**): **1556 PASS, 0 SKIP, Exit 0** (darin `C5ArchiveProof` 69, `C5RelationTests` 102, `C5PeopleTests` 70, `C5SafetyTests` 100, `C5FieldTests` 49, `C5PlanTests` 739 über 6 Shards inkl. aller `RC17-1`–`RC17-4`-Regressionen: 1-Byte-Manipulation in XML-Einrückung, in `<ProjectUserSettings>` sowie ungepinnte `postcommit.xml` sofort am Neustart abgewiesen, Phase-2-Abbruch mit Rollforward auf 22 + Ablehnung eines veralteten SDK-Stands 21 mit `PLANABWEICHUNG` auf beiden Vergleichswegen + erfolgreichem Folgeplan bei 22, Phase-1-Abbruch vor `postcommit.xml` mit sauberem Retry sowie gültiger `10.0-rc16`-Upgrade-Abschluss)
- `scripts/Test-Bridge.ps1 -C5Only -Parallel` (**Umlaut**): **1556 PASS, 0 SKIP, Exit 0**
- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 5 Source-Hashes in `src/core-version.json` `10.0-rc17`, kein `Assembly.Load`)
- `scripts/Test-CloudAttachmentPrototype.ps1`: **84 PASS, Exit 0**
- Zusätzliche Kernsuites & Protokoll-Suiten (alle **Exit 0**): `FieldTests` 44, `PdfImportTests` 50, `CloudImportTests` 42, `CloudPolicyTests` 104, `DispatchTests` 26, `CloudClient` 35, `ClientProtocol` 80, `DispatchProtocol` 13
- `tools/pruefe_privatdaten.py --root . --private-terms-file <extern>`: **147 Dateien gescannt, 0 Funde, Exit 0**
- Python `unittest`: **Ran 136 tests, OK, Exit 0**
- **Grenzen unverändert:** Alle Prüfungen liefen offline (simulierter Cloud-Upload); keine Konfiguration `Bruecke/Original/` erzeugt; `Nachweise/FREIGABE-ORIGINAL.json` bleibt gesperrter Entwurf.

## 26.11.2026 – Nacharbeit Cloud-Save-Commit Runde 3: Release Candidate 10.0-rc16 (Offline-Verifikation, Tag `bruecke-10.0-rc16`)

Der letzte verbliebene P2-Befund aus dem externen Diff-Nachreview auf `bruecke-10.0-rc15` wurde lückenlos über alle Commit-Fenster hinweg fail-closed geschlossen, als Regressionstests (`RC16-1`–`RC16-3`) gegen das reale Citavi-7-SDK verankert und sauber als `10.0-rc16` getaggt:

- **P2 · Vollständige Belegprüfung für `precommit.xml` und `postcommit.xml` in allen Fenstern (`src/CitaviBridge.cs.in`):**
  - `VerifyCommittedEvidenceFiles(...)` prüft sowohl in `RecoverPendingPlanCommit()` (beim Neustart) als auch in `ValidatePlan()` (in der laufenden Sitzung bei `RequireMutation()` und `Compare()`) strikt alle Commit-Belege:
    - **Nach Commit (`preCommitPlanId == PlanId`, inkl. Fenster nach Installation von Revision 22 vor dem Löschen von `postcommit.xml` sowie im Dauerzustand):** `precommit.xml` muss zwingend existieren und exakt `preCommitPlanSha256` entsprechen; ein noch vorhandenes `postcommit.xml` muss exakt `planFileSha256` entsprechen und wird nur bei exaktem Hash gelöscht – jede Abweichung (1 Byte, leer, abgeschnitten, fehlend) scheitert sofort fail-closed am Neustart wie auch in der laufenden Sitzung (`FailCorruptPlanEvidence`, in-session inkl. `comparisonRequired="true"` + `Save()`).
    - **Vor `Save()` (`preCommitPlanId != PlanId`):** Ein vorhandenes `precommit.xml` muss exakt `planFileSha256` entsprechen; ein vorhandenes `postcommit.xml` wird bereits beim Neustart strikt auf wohlgeformtes XML, kanonische Byte-Identität (`SerializeXmlBytes`), Projekt-/Plan-Identität und `SameAfterCloudSaveCommit(...)` geprüft (dazu wird `stateHash` unmittelbar nach `LoadXml(statePath)` initialisiert).
  - **Kein stilles Überschreiben von `postcommit.xml`:** `Compare(...)` überschreibt ein bereits vorhandenes `postcommit.xml` nicht mehr ungeprüft, sondern lehnt jedes abweichende `postcommit.xml` fail-closed mit `comparisonRequired="true"` ab und schreibt neue `postcommit`-Dateien atomar (`.tmp` + `Flush(true)` + Hash-Prüfung + `File.Move`).
- **Kompatibilität (`src/WritePlans.cs`, `src/PeopleEdits.cs`, `src/RelationEdits.cs`, `scripts/Pruefe-Planarchiv.ps1`):** Version auf `10.0-rc16` angehoben (`checkpointDiffVersion="8"` unverändert); offene Altpläne (`10.0-rc5`–`10.0-rc15`) bleiben rückwärtskompatibel abschließbar; neue Vorwärtspläne verlangen strikt `10.0-rc16`.

**Geprüfte Offline-Läufe (`10.0-rc16`, Windows PowerShell 5.1 & Python 3.13, 0 SKIP, Exit 0, Gesamtdauer 134,5 s im Parallel-Modus):**
- `scripts/Test-Bridge.ps1 -C5Only -Parallel` (**ASCII**): **1532 PASS, 0 SKIP, Exit 0** (darin `C5ArchiveProof` 67, `C5RelationTests` 102, `C5PeopleTests` 70, `C5SafetyTests` 100, `C5FieldTests` 49, `C5PlanTests` 717 über 6 Shards inkl. aller `RC16-1`–`RC16-3`-Regressionen: manipulierte/fehlende `precommit.xml` und manipulierte `postcommit.xml` im `installed`-Fenster nach Revision 22 sowie im Dauerzustand bei Neustart und `RequireMutation()`, manipulierte `precommit.xml` und 1-Byte-/Feld-/Zeitstempel-manipulierte `postcommit.xml` vor `Save()` ohne stilles Überschreiben, sauberer Retry bei intakten Pre-Save-Abbruchdateien sowie gültiger `10.0-rc15`-Upgrade-Abschluss)
- `scripts/Test-Bridge.ps1 -C5Only -Parallel` (**Umlaut**): **1532 PASS, 0 SKIP, Exit 0**
- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 5 Source-Hashes in `src/core-version.json` `10.0-rc16`, kein `Assembly.Load`)
- `scripts/Test-CloudAttachmentPrototype.ps1`: **84 PASS, Exit 0**
- Zusätzliche Kernsuites & Protokoll-Suiten (alle **Exit 0**): `FieldTests` 44, `PdfImportTests` 50, `CloudImportTests` 42, `CloudPolicyTests` 104, `DispatchTests` 26, `CloudClient` 35, `ClientProtocol` 80, `DispatchProtocol` 13
- `tools/pruefe_privatdaten.py --root . --private-terms-file <extern>`: **147 Dateien gescannt, 0 Funde, Exit 0**
- Python `unittest`: **Ran 136 tests, OK, Exit 0**
- **Grenzen unverändert:** Alle Prüfungen liefen offline (simulierter Cloud-Upload); keine Konfiguration `Bruecke/Original/` erzeugt; `Nachweise/FREIGABE-ORIGINAL.json` bleibt gesperrter Entwurf.

## 26.11.2026 – Nacharbeit Cloud-Save-Commit Runde 2: Release Candidate 10.0-rc15 (Offline-Verifikation, Tag `bruecke-10.0-rc15`)

Beide verbliebenen P2-Befunde aus dem externen Diff-Nachreview auf `bruecke-10.0-rc14` wurden fail-closed behoben, als Regressionstests (`RC15-1`–`RC15-3`) gegen das reale Citavi-7-SDK verankert und sauber als `10.0-rc15` getaggt:

- **P2 · Sofortige Schreibsperre bei beschädigtem Vor-Commit-Archiv auch in bereits bestätigter Sitzung (`src/CitaviBridge.cs.in`):** Erkennt `Compare(...)` bei `21 -> 22` eine leere, abgeschnittene oder byte-veränderte `safety-plan-<PlanId>-precommit.xml` (oder eine fehlschlagende Bestätigung nach dem Schreiben), setzt `Compare` nun vor dem Abbruch explizit `comparisonRequired="true"` und `reason="corrupt-precommit-plan-archive"` und persistiert den Status (`try{Save();}catch{}`). Damit sperrt `RequireMutation()` auch dann unmittelbar, wenn dieselbe Sitzung zuvor bereits Revision 21 bestätigt hatte.
- **P2 · Absturzsicherer Zwei-Phasen-Commit mit Neustart-Rollforward (`src/CitaviBridge.cs.in`):** `Compare(...)` überschreibt `safety-plan.xml` nicht mehr vor `Save()`, sondern schreibt den neuen Planstand zunächst atomar und hash-geprüft nach `safety-plan-<PlanId>-postcommit.xml` und committet dann `cloud-write-safety.xml` als **einzigen atomaren Commit-Punkt** (`planFileSha256=H_new`, `preCommitPlanId=PlanId`, `preCommitPlanSha256=H_old`). Erst danach wird `safety-plan.xml` aus `newPlanBytes` installiert und `postcommit.xml` gelöscht (`BindPlan` entfernt die Felder bei jedem neuen Plan). Schlägt `Save()` fehl, wurde `safety-plan.xml` nie berührt; schlägt die Installation von `safety-plan.xml` fehl oder wird der Prozess zwischen `Save()` und Planinstallation hart beendet, stellt `RecoverPendingPlanCommit()` beim nächsten `CloudWriteSafety`-Neustart den Plan ausschließlich nach exakter Dreifach-Hash- und XML-Bindungsprüfung (`planFile == preSha`, `precommit == preSha`, `postcommit == planFileSha256`) atomar auf `H_new` fertig und löscht `postcommit.xml`. Jede Manipulation an `postcommit`, `precommit` oder `safety-plan.xml` scheitert fail-closed in `ValidatePlan()`.
- **Kompatibilität (`src/WritePlans.cs`, `src/PeopleEdits.cs`, `src/RelationEdits.cs`, `scripts/Pruefe-Planarchiv.ps1`):** Version auf `10.0-rc15` angehoben (`checkpointDiffVersion="8"` unverändert); offene Altpläne (`10.0-rc5`–`10.0-rc14`) bleiben rückwärtskompatibel abschließbar; neue Vorwärtspläne verlangen strikt `10.0-rc15`.

**Geprüfte Offline-Läufe (`10.0-rc15`, Windows PowerShell 5.1 & Python 3.13, 0 SKIP, Exit 0, Gesamtdauer 153,7 s im Parallel-Modus):**
- `scripts/Test-Bridge.ps1 -C5Only -Parallel` (**ASCII**): **1510 PASS, 0 SKIP, Exit 0** (darin `C5ArchiveProof` 65, `C5RelationTests` 102, `C5PeopleTests` 70, `C5SafetyTests` 100, `C5FieldTests` 49, `C5PlanTests` 697 über 6 Shards inkl. aller `RC15-1`–`RC15-3`-Regressionen: beschädigtes `precommit.xml` in derselben bereits bestätigten Sitzung über alle 6 Kombinationen `empty`/`truncated`/`altered` × `CompareForRecovery`/`Compare` mit sofortiger `RequireMutation`-Sperre, simulierter harter Prozessabbruch zwischen `Save()` und `safety-plan.xml`-Installation inkl. Rollforward + Folgeplan, `safety-plan.xml`-Sperre in Schritt 4 + Neustart-Rollforward, 3 Manipulations-Gegenproben gegen `RecoverPendingPlanCommit` sowie gültiger `10.0-rc14`-Upgrade-Abschluss)
- `scripts/Test-Bridge.ps1 -C5Only -Parallel` (**Umlaut**): **1510 PASS, 0 SKIP, Exit 0**
- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 5 Source-Hashes in `src/core-version.json` `10.0-rc15`, kein `Assembly.Load`)
- `scripts/Test-CloudAttachmentPrototype.ps1`: **84 PASS, Exit 0**
- Zusätzliche Kernsuites & Protokoll-Suiten (alle **Exit 0**): `FieldTests` 44, `PdfImportTests` 50, `CloudImportTests` 42, `CloudPolicyTests` 104, `DispatchTests` 26, `CloudClient` 35, `ClientProtocol` 80, `DispatchProtocol` 13
- `tools/pruefe_privatdaten.py --root . --private-terms-file <extern>`: **147 Dateien gescannt, 0 Funde, Exit 0**
- Python `unittest`: **Ran 136 tests, OK, Exit 0**
- **Grenzen unverändert:** Alle Prüfungen liefen offline (simulierter Cloud-Upload); keine Konfiguration `Bruecke/Original/` erzeugt; `Nachweise/FREIGABE-ORIGINAL.json` bleibt gesperrter Entwurf.

## 26.11.2026 – Nacharbeit Cloud-Save-Commit: Release Candidate 10.0-rc14 (Offline-Verifikation, Tag `bruecke-10.0-rc14`)

Alle drei Befunde aus dem externen Diff-Nachreview auf `bruecke-10.0-rc13` (1 P1 + 2 P2) wurden fail-closed behoben, als Regressionstests (`RC14-1`–`RC14-4`) gegen das reale Citavi-7-SDK verankert und sauber als `10.0-rc14` getaggt (zuvor wurde im separaten Commit `c6378dd` eine reine Test-Runner-Parallelisierung außerhalb von `src/` ergänzt):

- **P1 · Strikte Einzelschritt-Revision (`src/CitaviBridge.cs.in`):** `SameAfterCloudSaveCommit` verlangt nun exakt `before != UInt64.MaxValue && after == before + 1` statt `after > before`. Ein Sprung über zwei oder mehr Revisionen (z. B. `21 -> 23`) wird auf beiden Vergleichswegen (`CompareForRecovery` und `Compare`) fail-closed mit `PLANABWEICHUNG` abgewiesen, ohne `safety-plan.xml` zu verändern oder eine `precommit`-Datei anzulegen.
- **P2 · Atomarer, hash-geprüfter Vor-Commit-Beleg (`src/CitaviBridge.cs.in`):** Vor jeder Aktualisierung von `safety-plan.xml` berechnet `Compare` die SHA-256-Prüfsumme direkt aus den gelesenen Originalbytes (`BytesHash(origPlanBytes)`) und prüft diese gegen `planFileSha256`. Existiert `safety-plan-<PlanId>-precommit.xml` bereits mit abweichendem Hash (abgeschnitten, leer oder verändert), bricht der Vergleich sofort fail-closed ab (`Unvollstaendiger oder abweichender Vor-Commit-Planbeleg vorhanden`), ohne `safety-plan.xml` zu verändern oder Schreiben freizugeben. Neue `precommit`-Dateien werden atomar (`.tmp` + `Flush(true)` + Hash-Prüfung + `File.Move`) geschrieben und abschließend per SHA-256 verifiziert.
- **P2 · Transaktionaler Schreibschutz & Rollback bei gesperrter Statusdatei (`src/CitaviBridge.cs.in`):** Vor dem Ersetzen von `safety-plan.xml` prüft `Compare` die Schreibbarkeit von `cloud-write-safety.xml` per Vorab-Probe; schlägt `Save()` dennoch fehl (z. B. durch `File.Replace`-Sperre oder Schreibschutz), stellt der `catch`-Pfad sowohl `safety-plan.xml` atomar auf `origPlanBytes` als auch alle geänderten In-Memory-Attribute von `S` wieder her. Neustart (`new CloudWriteSafety(...)`) und erneuter Abgleich nach Aufheben der Sperre funktionieren damit zuverlässig ohne Hash-Drift.
- **Kompatibilität (`src/WritePlans.cs`, `src/PeopleEdits.cs`, `src/RelationEdits.cs`, `scripts/Pruefe-Planarchiv.ps1`):** Version auf `10.0-rc14` angehoben (`checkpointDiffVersion="8"` unverändert); offene Altpläne (`10.0-rc5`–`10.0-rc13`) bleiben rückwärtskompatibel abschließbar; neue Vorwärtspläne verlangen strikt `10.0-rc14`.

**Geprüfte Offline-Läufe (`10.0-rc14`, Windows PowerShell 5.1 & Python 3.13, 0 SKIP, Exit 0, Gesamtdauer 135,8 s im Parallel-Modus):**
- `scripts/Test-Bridge.ps1 -C5Only -Parallel` (**ASCII**): **1470 PASS, 0 SKIP, Exit 0** (darin `C5ArchiveProof` 63, `C5RelationTests` 102, `C5PeopleTests` 70, `C5SafetyTests` 100, `C5FieldTests` 49, `C5PlanTests` 659 über 6 Shards inkl. aller `RC14-1`–`RC14-4`-Regressionen: `21 -> 23`/`21 -> 24`/`UInt64.MaxValue` auf `CompareForRecovery` & `Compare`, `file-lock`/`replace-lock`/`read-only` auf `cloud-write-safety.xml` inkl. Rollback-, Neustart- und Retry-Nachweis, abgeschnittene/leere/veränderte `precommit.xml` auf beiden Vergleichswegen sowie gültiger `10.0-rc13`-Upgrade-Abschluss)
- `scripts/Test-Bridge.ps1 -C5Only -Parallel` (**Umlaut**): **1470 PASS, 0 SKIP, Exit 0**
- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 5 Source-Hashes in `src/core-version.json` `10.0-rc14`, kein `Assembly.Load`)
- `scripts/Test-CloudAttachmentPrototype.ps1`: **84 PASS, Exit 0**
- Zusätzliche Kernsuites & Protokoll-Suiten (alle **Exit 0**): `FieldTests` 44, `PdfImportTests` 50, `CloudImportTests` 42, `CloudPolicyTests` 104, `DispatchTests` 26, `CloudClient` 35, `ClientProtocol` 80, `DispatchProtocol` 13
- `tools/pruefe_privatdaten.py --root . --private-terms-file <extern>`: **147 Dateien gescannt, 0 Funde, Exit 0**
- Python `unittest`: **Ran 136 tests, OK, Exit 0**
- **Grenzen unverändert:** Alle Prüfungen liefen offline (simulierter Cloud-Upload); keine Konfiguration `Bruecke/Original/` erzeugt; `Nachweise/FREIGABE-ORIGINAL.json` bleibt gesperrter Entwurf.

## 25.11.2026 – Live-Befund Citavi-Cloud-Async-Commit: Release Candidate 10.0-rc13 (Offline-Verifikation, Tag `bruecke-10.0-rc13`)

Im ersten Live-Relationstest auf `bruecke-10.0-rc12` (`merge-periodicals` Vorwärtslauf im Cloud-Testprojekt, `saved="true"`, `dirty="False"`, `unsavedChangesCount="0"`, im Citavi Web bestätigt) bestätigte der Citavi-Cloud-Server das gespeicherte `Changeset` asynchron rund 61 Sekunden nach Rückkehr von `SaveAsync()` (`Changeset` um +1 erhöht und `<ModifiedOn>` ausschließlich am vom Plan geänderten Titel um +68 Sekunden auf die Server-Commit-Zeit vorgerückt; alle übrigen 2.022 XML-Zeilen bit-identisch). Beim anschließenden Pflichtabgleich (`compare-write-state`) nach Sitzungsneustart für das sitzungsübergreifende `undo-relations` wies `rc12` diese rein serverseitige Commit-Nachmeldung als `PLANABWEICHUNG` ab.

- **Eng begrenzte Einmal-Abgleichsregel `SameAfterCloudSaveCommit` (`src/CitaviBridge.cs.in`):** `CloudWriteSafety.Compare(...)` prüft bei fehlender Bit-Identität nach einem regulär gespeicherten Cloud-Plan (`activeOutcome=="saved-sdk"`, `saveAttempted=="true"`, `activePlanId==PlanId`, `!PermanentSaveBlocked`) bzw. während `SaveCompleted` (`activeOutcome=="completed-sdk"`, `saveAttempted=="true"`), ob **ausschließlich** ein einmaliger asynchroner Server-Commit desselben Plans vorliegt:
  - Identische `ConnectionIdentifier` (`cloud:<id>`), strikte **Einmaligkeitsbindung** `expected/@Changeset == planBefore/@Changeset` (gespeicherter Checkpoint stand noch auf der Vorher-Revision des Plans) und strikt wachsende Revision `actual/@Changeset > expected/@Changeset`.
  - Unversehrter Planbeleg (`ActiveAttempt(activePlanHash)` mit passendem `state`) und Ermittlung der tatsächlich vom Plan angelegten/geänderten Entitäten per DOM-Diff zwischen `/writeAttempt/writePlan/before/CitaviExchangeData` und `safety-plan.xml` über die Entitätssektionen (`References`, `Persons`, `Publishers`, `Periodicals`, `Categories`, `SeriesTitles`, `Locations`).
  - Ausschließlich auf diesen vom Plan berührten Entitäten darf ein einzelnes attributfreies Skalar-`<ModifiedOn>` monoton vorwärts (`actual >= expected`, striktes `DateTime.TryParseExact`) rücken; jede Änderung an unberührten Entitäten, an Fachfeldern/Relationen/`ModifiedBy`, jeder Rückwärtssprung, jede fehlende `Changeset`-Erhöhung, jeder zweite spätere `Changeset`-Sprung, jeder ungespeicherte Plan und jede aktive `PermanentSaveBlocked`-Sperre werden fail-closed mit `PLANABWEICHUNG` abgewiesen (ohne `safety-plan.xml` zu verändern).
  - Nach erfolgreicher Prüfung (`comparisonKind="cloud-save-commit-only"`) wird der ursprüngliche Vor-Commit-Checkpoint unveränderlich als `safety-plan-<PlanId>-precommit.xml` archiviert und `safety-plan.xml` unter derselben `PlanId` atomar auf den bestätigten `Changeset`-Stand fortgeschrieben (inkl. `planFileSha256`).
- **Kompatibilität (`src/WritePlans.cs`, `src/PeopleEdits.cs`, `src/RelationEdits.cs`, `scripts/Pruefe-Planarchiv.ps1`):** Version auf `10.0-rc13` angehoben (`checkpointDiffVersion="8"` unverändert); offene Altpläne (`10.0-rc5`–`10.0-rc12`) sowie ältere Personen-/Relationsjournale bleiben rückwärtskompatibel prüf- und abschließbar; neue Vorwärtspläne verlangen strikt `10.0-rc13`.

**Geprüfte Offline-Läufe (`10.0-rc13`, Windows PowerShell 5.1 & Python 3.13, 0 SKIP, Exit 0):**
- `scripts/Test-Bridge.ps1 -C5Only` (**ASCII**): **1406 PASS, 0 SKIP, Exit 0** (darin `C5ArchiveProof` 61, `C5RelationTests` 102, `C5PeopleTests` 70, `C5SafetyTests` 100, `C5FieldTests` 49, `C5PlanTests` 597 inkl. aller `RC13-1`–`RC13-5`-Regressionen: exakte Live-Reproduktion `Changeset 21 -> 22` + `<ModifiedOn>` auf berührtem Titel inkl. `precommit`-Beleg, Checkpoint-Fortschreibung, `exact`-Folgevergleich, strikter Einmaligkeit gegen zweiten Sprung `22 -> 23` und erfolgreichem Folgeplan; Same-Session-Async-Commit vor Folge-`Apply`; Commit während `SaveAsync` in `SaveCompleted`; 8 gegnerische Ablehnungsfälle inkl. fehlendem `Changeset`-Sprung, unberührter Entität, rückwärtslaufendem `<ModifiedOn>`, Fachfeldänderung, ungespeichertem `import-record` mit `PermanentSaveBlocked=true`, fremder Cloud-ID, aktiver `PermanentSaveBlocked`-Sperre und `<ModifiedOn>`-Attribut sowie gültiger `10.0-rc12`-Upgrade-Abschluss)
- `scripts/Test-Bridge.ps1 -C5Only` (**Umlaut**): **1406 PASS, 0 SKIP, Exit 0**
- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 5 Source-Hashes in `src/core-version.json` `10.0-rc13`, kein `Assembly.Load`)
- `scripts/Test-CloudAttachmentPrototype.ps1`: **84 PASS, Exit 0**
- Zusätzliche Kernsuites & Protokoll-Suiten (alle **Exit 0**): `FieldTests` 44, `PdfImportTests` 50, `CloudImportTests` 42, `CloudPolicyTests` 104, `DispatchTests` 26, `CloudClient` 35, `ClientProtocol` 80, `DispatchProtocol` 13
- `tools/pruefe_privatdaten.py --root . --private-terms-file <extern>`: **147 Dateien gescannt, 0 Funde, Exit 0**
- Python `unittest`: **Ran 136 tests, OK, Exit 0**
- **Grenzen unverändert:** Alle Prüfungen liefen offline (simulierter Cloud-Upload); keine Konfiguration `Bruecke/Original/` erzeugt; `Nachweise/FREIGABE-ORIGINAL.json` bleibt gesperrter Entwurf.

## 25.11.2026 – AP-C6-Nacharbeit Runde 11: Release Candidate 10.0-rc12 (ausschließlich offline, Tag `bruecke-10.0-rc12`)

Beide verbliebenen Befunde aus dem externen AP-C6-Gegenreview auf `bruecke-10.0-rc11` (1 P1 + 1 P2) wurden fail-closed behoben, als Regressionstests gegen das reale Citavi-7-SDK verankert und sauber als `10.0-rc12` getaggt (die Live-Relationstests in `CloudTestWrites` hatten bereits auf `rc6`–`rc11` `PASS` erhalten):

- **P1 · Reihenfolge-unabhängige Dauersperre bereits im Neustartvergleich (`src/CitaviBridge.cs.in`):** Erkennt `CloudWriteSafety.Compare(...)` bzw. `CompareForRecovery(...)` bei einem offenen ungespeicherten `import-record`-Plan (`activeOutcome == "completed-sdk"`, unabhängig davon ob `metadataOnly`, `container` oder PDF) eine `PLANABWEICHUNG` noch vor `BeginSave`, ruft `Compare` nun direkt `FailAttempt(activeId, activeHash)` auf und setzt damit sofort und neustartfest `PermanentSaveBlocked="true"` sowie `activeOutcome="failed-or-unknown"` (bei beschädigtem Planbeleg fail-closed `BlockUpload("plan-snapshot-mismatch-corrupt-attempt")`). Die Dauersperre greift damit identisch, egal ob die SDK-Änderung vor oder nach dem Neustartvergleich erkannt wird.
- **P2 · Upgrade-Kompatibilität für unveränderte offene `10.0-rc5`–`10.0-rc10`-Importe mit noch nie erzeugtem `CitationKey` (`src/WritePlans.cs`, `src/CitaviBridge.cs.in`):** Da erst ab `10.0-rc11` der Importkern selbst automatische Zitationsschlüssel bei aktivierter Schlüsselerzeugung setzt, unterscheidet `VerifyLegacySaveCheckpoint` nun explizit nach Planversion (`allowLegacyEmptyAutoCitationKey = true` ausschließlich für offene `10.0-rc5`–`10.0-rc10`-Pläne). Unveränderte offene `10.0-rc10`-Importe (`metadataOnly`, `container`, PDF) mit leerem automatischem `CitationKey` lassen sich damit regulär bis `saved-sdk` abschließen, während verfälschte Alt-Schlüssel (z. B. `Revue-injectee-999`), nachträgliches Leeren nach gültigem Alt-Checkpoint (`PLANABWEICHUNG` + `PermanentSaveBlocked=true`), alle neuen `10.0-rc12`-Importe sowie offene `10.0-rc11`-Pläne (`checkpointDiffVersion="7"`) bei geleertem automatischem Schlüssel weiterhin strikt mit dauerhafter Sperre abgewiesen werden. Neue Checkpoints tragen `checkpointDiffVersion="8"`.

**Geprüfte Offline-Läufe (`10.0-rc12`, Windows PowerShell 5.1 & Python 3.13, 0 SKIP, Exit 0):**
- `scripts/Test-Bridge.ps1 -C5Only` (**ASCII**): **1373 PASS, 0 SKIP, Exit 0** (darin `C5ArchiveProof` 59, `C5RelationTests` 102, `C5PeopleTests` 70, `C5PlanTests` 566 inkl. aller `RC12-1`/`RC12-2`-Regressionen: alle 6 Feldmutationen auf `metadataOnly`/`container` vor `CompareForRecovery`, `CitationKey`-Manipulation und -Leerung vor `CompareForRecovery` auf `rc8`/`rc9` mit und ohne PDF inkl. Neustart-Reload auf `PermanentSaveBlocked=true`, regulärer Abschluss unveränderter offener `10.0-rc10`-Importe mit leerem `CitationKey` für `metadataOnly`/`container`/PDF, Ablehnung geleerter `10.0-rc11`-Schlüssel sowie gültiger `10.0-rc11`-Upgrade-Abschluss)
- `scripts/Test-Bridge.ps1 -C5Only` (**Umlaut**): **1373 PASS, 0 SKIP, Exit 0**
- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 5 Source-Hashes in `src/core-version.json` `10.0-rc12`, kein `Assembly.Load`)
- `scripts/Test-CloudAttachmentPrototype.ps1`: **84 PASS, Exit 0**
- Zusätzliche Kernsuites & Protokoll-Suiten (alle **Exit 0**): `FieldTests` 44, `PdfImportTests` 50, `CloudImportTests` 42, `CloudPolicyTests` 104, `DispatchTests` 26, `CloudClient` 35, `ClientProtocol` 80, `DispatchProtocol` 13
- `tools/pruefe_privatdaten.py --root . --private-terms-file <extern>`: **147 Dateien gescannt, 0 Funde, Exit 0**
- Python `unittest`: **Ran 136 tests, OK, Exit 0**
- **Grenzen unverändert:** Alle Prüfungen liefen offline (simulierter Cloud-Upload); keine Konfiguration `Bruecke/Original/` erzeugt; `Nachweise/FREIGABE-ORIGINAL.json` bleibt gesperrter Entwurf. Vor einem späteren AP-C7-Start wird der Matrix-Identitätsbeleg (`Nachweise/C5-Identitaet.xml`) lesend erneuert.

## 25.11.2026 – AP-C6-Nacharbeit Runde 10: Release Candidate 10.0-rc11 (ausschließlich offline, Tag `bruecke-10.0-rc11`)

Alle drei verbliebenen Befunde aus dem externen AP-C6-Gegenreview auf `bruecke-10.0-rc10` (2 P1 + 1 P2) wurden fail-closed behoben, als Regressionstests gegen das reale Citavi-7-SDK verankert und sauber als `10.0-rc11` getaggt (die Live-Relationstests in `CloudTestWrites` hatten bereits auf `rc6`–`rc10` `PASS` erhalten):

- **P1 · Neustart- und Speicherfehler-Dauersperre nach `BeginSave` (`src/CitaviBridge.cs.in`):** Der Neustart-Wächter in `CloudWriteSafety` prüft nun zusätzlich zu `activeOutcome=="attempted"` und `"failed-or-unknown"` auch `activeOutcome=="completed-sdk" && saveAttempted=="true"` und verriegelt für jeden `import-record`-Plan (`metadataOnly`, `container` oder PDF) dauerhaft `PermanentSaveBlocked="true"` (`reason="unresolved-import-plan-at-restart"` bzw. `"unresolved-pdf-plan-at-restart"`). Auch `SaveFailed()` und ein Snapshot-Abweichungsfehler in `SaveCompleted()` setzen für `import-record`-Pläne unmittelbar `PermanentSaveBlocked="true"`.
- **P1 · `BeginSave`-Dauersperre auch bei `PLANABWEICHUNG` nach gültigem Checkpoint (`src/WritePlans.cs`):** `BeginSave` fasst `safety.RequireSaveSnapshot(currentSnapshot)`, `VerifyLegacySaveCheckpoint(...)` und `VerifySaveReferenceIds(...)` gemeinsam in denselben `try/catch`-Block mit `safety.FailAttempt(plan.GetAttribute("id"), hash)`. Eine nachträgliche SDK-Mutation nach einem gültigen Checkpoint (mit oder ohne PDF, inklusive `metadataOnly`/`container` und offener Altpläne) setzt damit zuverlässig und neustartfest `PermanentSaveBlocked="true"`.
- **P2 · Deterministische Erzeugung und lückenlose Sollwertprüfung des automatischen `CitationKey` (`src/CitaviBridge.cs.in`, `src/WritePlans.cs`):** Bei aktivierter BibTeX-Schlüsselerzeugung (`IsCitationKeyEnabled == true`) erzeugt `CitaviPdfImport` für jeden neu angelegten Titel direkt den automatischen Schlüssel über `p.CitationKeyAssistant.GenerateKey(target)` (Modus bleibt `Automatic`). `VerifyImportedReference` entfernt die Leerwert-Ausnahme und vergleicht den exportierten `CitationKey` bei `IsCitationKeyEnabled == true` stets exakt gegen `p.CitationKeyAssistant.GenerateKey(liveRef)` (bei `IsCitationKeyEnabled == false` zwingend leer). Ein per SDK geleerter (`""`) oder verfälschter automatischer `CitationKey` wird damit bei `Apply` wie auch bei offenen Altplänen (`checkpointDiffVersion="7"`, Nachprüfung für `""`/`"2"`–`"6"`) zuverlässig mit `PermanentSaveBlocked="true"` abgewiesen.

**Geprüfte Offline-Läufe (`10.0-rc11`, Windows PowerShell 5.1 & Python 3.13, 0 SKIP, Exit 0):**
- `scripts/Test-Bridge.ps1 -C5Only` (**ASCII**): **1314 PASS, 0 SKIP, Exit 0** (darin `C5ArchiveProof` 57, `C5RelationTests` 102, `C5PeopleTests` 70, `C5PlanTests` 509 inkl. aller `RC11-1`/`RC11-2`/`RC11-3`-Regressionen: Prozessabbruch nach `BeginSave` vor `FinishSave` für `metadataOnly`/`container`/PDF inkl. `Compare`, `RequireMutation`-Sperre und doppeltem Reload, `SaveFailed` auf `metadataOnly`, nachträgliche SDK-Mutationen nach gültigem `rc8`/`rc9`-Checkpoint über alle 6 Felder und `CitationKey` mit/ohne PDF, geleerter automatischer `CitationKey=""` unter `rc11`-Apply sowie offenen `rc8`/`rc9`/`rc10`-Plänen mit/ohne PDF, automatische Kontrollimporte ohne manuelles `GenerateMissingKeys` und gültiger `10.0-rc10`-Upgrade-Abschluss)
- `scripts/Test-Bridge.ps1 -C5Only` (**Umlaut**): **1314 PASS, 0 SKIP, Exit 0**
- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 5 Source-Hashes in `src/core-version.json` `10.0-rc11`, kein `Assembly.Load`)
- `scripts/Test-CloudAttachmentPrototype.ps1`: **84 PASS, Exit 0**
- Zusätzliche Kernsuites & Protokoll-Suiten (alle **Exit 0**): `FieldTests` 44, `PdfImportTests` 50, `CloudImportTests` 42, `CloudPolicyTests` 104, `DispatchTests` 26, `CloudClient` 35, `ClientProtocol` 80, `DispatchProtocol` 13
- `tools/pruefe_privatdaten.py --root . --private-terms-file <extern>`: **147 Dateien gescannt, 0 Funde, Exit 0**
- Python `unittest`: **Ran 136 tests, OK, Exit 0**
- **Grenzen unverändert:** Alle Prüfungen liefen offline (simulierter Cloud-Upload); keine Konfiguration `Bruecke/Original/` erzeugt; `Nachweise/FREIGABE-ORIGINAL.json` bleibt gesperrter Entwurf. Vor einem späteren AP-C7-Start wird der Matrix-Identitätsbeleg (`Nachweise/C5-Identitaet.xml`) lesend erneuert.

## 25.11.2026 – AP-C6-Nacharbeit Runde 9: Release Candidate 10.0-rc10 (ausschließlich offline, Tag `bruecke-10.0-rc10`)

Beide verbliebenen Befunde aus dem externen AP-C6-Gegenreview auf `bruecke-10.0-rc9` (1 P1 + 1 P2) wurden fail-closed behoben, als Regressionstests gegen das reale Citavi-7-SDK verankert und sauber als `10.0-rc10` getaggt (die Live-Relationstests in `CloudTestWrites` hatten bereits auf `rc6`–`rc9` `PASS` erhalten):

- **P1 · Dauerhafte Sperre (`PermanentSaveBlocked`) für alle `import-record`-Fehlschläge inkl. Metadatenimporte ohne PDF (`src/CitaviBridge.cs.in`):** `CloudWriteSafety.FailAttempt` sowie die Neustart-Sperre im Konstruktor von `CloudWriteSafety` (bei offenem/fehlgeschlagenem `activeOutcome`) setzen nun für **jeden** `import-record`-Plan – auch `metadataOnly`/`container` ohne `<file>` – dauerhaft `PermanentSaveBlocked="true"` (`reason="unresolved-import-plan"` bzw. `"unresolved-import-plan-at-restart"`), persistiert in `cloud-write-safety.xml` über Prozess-/Neustartgrenzen und Snapshot-Vergleiche hinweg.
- **P2 · Sollwertprüfung des automatischen `CitationKey` (`src/WritePlans.cs`):** `VerifyImportedReference` prüft einen nicht-leeren exportierten `CitationKey` am neuen Titel nicht mehr nur gegen `liveRef.CitationKey`, sondern verlangt bei deaktivierter Schlüsselerzeugung (`IsCitationKeyEnabled == false`) zwingend einen leeren Wert und vergleicht bei aktivierter Schlüsselerzeugung (`IsCitationKeyEnabled == true`) zusätzlich exakt gegen Citavis berechneten automatischen Sollwert `p.CitationKeyAssistant.GenerateKey(liveRef)`. Ein per SDK manipulierter automatischer `CitationKey` wird damit vor Checkpoint-Übernahme wie auch beim Abschluss offener Altpläne zuverlässig abgewiesen.
- **Upgrade-Schutz `checkpointDiffVersion="6"` (`src/CitaviBridge.cs.in`, `src/WritePlans.cs`, `scripts/Pruefe-Planarchiv.ps1`):** Neue Checkpoints tragen `checkpointDiffVersion="6"`. Offene `10.0-rc5`–`10.0-rc9`-Importpläne (`checkpointDiffVersion` `""`/`"2"`/`"3"`/`"4"`/`"5"`) werden in `BeginSave` vollständig gegen die `rc10`-Regeln nachgeprüft (gültige Pläne schließen sauber ab; fehlerhafte Pläne mit oder ohne PDF werden vor `SaveAsync` mit dauerhafter `PermanentSaveBlocked`-Sperre abgewiesen); neue Vorwärtspläne verlangen strikt `10.0-rc10`.

**Geprüfte Offline-Läufe (`10.0-rc10`, Windows PowerShell 5.1 & Python 3.13, 0 SKIP, Exit 0):**
- `scripts/Test-Bridge.ps1 -C5Only` (**ASCII**): **1244 PASS, 0 SKIP, Exit 0** (darin `C5ArchiveProof` 55, `C5RelationTests` 102, `C5PeopleTests` 70, `C5PlanTests` 441 inkl. aller `RC10-1`/`RC10-2`-Regressionen: `metadataOnly`-Abbruch bei mehrdeutigen `10.0-rc7`-Plänen, allen 6 SDK-Wertmanipulationen unter `rc10`-Apply und `10.0-rc8`-`BeginSave` inkl. Neustart-Reload-Prüfung auf `PermanentSaveBlocked=true`, unterbrochener `metadataOnly`-Neustart, manipulierter automatischer `CitationKey` auf `rc10`/`rc8`/`rc9` mit und ohne PDF, positive Kontrollen mit echtem `GenerateMissingKeys` sowie gültiger `10.0-rc9`-Upgrade-Abschluss)
- `scripts/Test-Bridge.ps1 -C5Only` (**Umlaut**): **1244 PASS, 0 SKIP, Exit 0**
- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 5 Source-Hashes in `src/core-version.json` `10.0-rc10`, kein `Assembly.Load`)
- `scripts/Test-CloudAttachmentPrototype.ps1`: **84 PASS, Exit 0**
- Zusätzliche Kernsuites & Protokoll-Suiten (alle **Exit 0**): `FieldTests` 44, `PdfImportTests` 50, `CloudImportTests` 42, `CloudPolicyTests` 104, `DispatchTests` 26, `CloudClient` 35, `ClientProtocol` 80, `DispatchProtocol` 13
- `tools/pruefe_privatdaten.py --root . --private-terms-file <extern>`: **147 Dateien gescannt, 0 Funde, Exit 0**
- Python `unittest`: **Ran 136 tests, OK, Exit 0**
- **Grenzen unverändert:** Alle Prüfungen liefen offline (simulierter Cloud-Upload); keine Konfiguration `Bruecke/Original/` erzeugt; `Nachweise/FREIGABE-ORIGINAL.json` bleibt gesperrter Entwurf. Vor einem späteren AP-C7-Start wird der Matrix-Identitätsbeleg (`Nachweise/C5-Identitaet.xml`) lesend erneuert.

## 25.11.2026 – AP-C6-Nacharbeit Runde 8: Release Candidate 10.0-rc9 (ausschließlich offline, Tag `bruecke-10.0-rc9`)

Alle drei verbliebenen Import-Befunde aus dem externen AP-C6-Gegenreview auf `bruecke-10.0-rc8` (2 P1 + 1 P2) wurden im Importkern und im Nachhervergleich fail-closed geschlossen, als Regressionstests gegen das reale Citavi-7-SDK verankert und sauber als `10.0-rc9` getaggt (die beiden Live-Relationstests in `CloudTestWrites` hatten bereits auf `rc6`, `rc7` und `rc8` `PASS` erhalten):

- **P1 · Rücknahme schützt Bestandsdaten (`src/CitaviBridge.cs.in`):** `CitaviPdfImport` prüft nun für Personen (`Person`), Verlage (`publisher`) und Zeitschriften (`periodical`) dreistufig gegen das versehentliche Löschen von Bestandsdaten bei abweichender Groß-/Kleinschreibung oder SDK-Deduplizierung: (1) Vor `Add(...)` lehnt ein `OrdinalIgnoreCase`-Abgleich abweichende Schreibweisen bestehender Objekte fail-closed ab, noch bevor das SDK sie berührt; (2) nach `Add(...)` und vor `Track(...)` wird jede zurückgegebene ID gegen `personsBefore` / `publishersBefore` / `periodicalsBefore` geprüft; (3) im Rollback verweigert eine zusätzliche Schutzsperre jedes `Remove(...)` auf einer bereits im Vorbestand vorhandenen ID.
- **P1 · Upgrade sperrt mehrdeutige Altpläne (`src/WritePlans.cs`):** `VerifyImportedReference` erhält nun `beforeSnapshot` sowie `afterSnapshot` und prüft Eindeutigkeit über alle Zeitschriften, Verlage und Personen im Projektstand (genau ein Treffer bei `periodical/@issn` bzw. genau eine gleichnamige Zeitschrift ohne `issn`, genau ein passender Verlag bzw. genau eine passende Person; zusätzlich kein bereits vorhandener gleichnamiger Vorbestand bei Neuanlage und keine Vorbestands-IDs oder unverknüpfte Einträge in `createdObject`).
- **P2 · Sollwertprüfung aller schreibbaren Allowlist-Felder (`src/WritePlans.cs`):** `VerifyImportedReference` erhält das geöffnete `Project` und prüft nun auch die schreibbaren erlaubten Felder auf exakte Sollwerte: `ShortTitle` gegen `liveRef.BuildAutoShortTitle()`, `CitationKey` gegen `liveRef.CitationKey`, die sechs Text-Metafelder (`*Complexity`/`*SourceTextFormat`) auf `0`, `Protected` an jeder neu angelegten Person/Verlag/Zeitschrift auf `false`, `Sex` an jeder neu angelegten Person gegen Citavis deterministische Standardableitung `PersonTextParser.GetSexFromFirstName(FirstName)` sowie `Pagination` an jeder neu angelegten Zeitschrift auf `0`.
- **Upgrade-Schutz `checkpointDiffVersion="5"` (`src/CitaviBridge.cs.in`, `src/WritePlans.cs`, `scripts/Pruefe-Planarchiv.ps1`):** Neue Checkpoints tragen `checkpointDiffVersion="5"`. Noch offene `10.0-rc5`/`10.0-rc6`/`10.0-rc7`/`10.0-rc8`-Importpläne (`checkpointDiffVersion` `""`/`"2"`/`"3"`/`"4"`) werden in `BeginSave` erneut vollständig gegen die `rc9`-Regeln geprüft (gültige Pläne lassen sich abschließen; mehrdeutige `rc7`-Zeitschriftenpläne oder fehlerhafte `rc8`-Importe wie ein manipulierter `ShortTitle` werden vor `SaveAsync` mit `PermanentSaveBlocked=true` gestoppt); neue Vorwärtspläne verlangen strikt `10.0-rc9`.

**Geprüfte Offline-Läufe (`10.0-rc9`, Windows PowerShell 5.1 & Python 3.13, 0 SKIP, Exit 0):**
- `scripts/Test-Bridge.ps1 -C5Only` (**ASCII**): **1195 PASS, 0 SKIP, Exit 0** (darin `C5ArchiveProof` 53, `C5RelationTests` 102, `C5PeopleTests` 70, `C5PlanTests` 394 inkl. aller `RC9-1`/`RC9-2`/`RC9-3`-Regressionen: Bestands-Verlag/-Person/-Zeitschrift bei Case-Abweichung + Rollback, mehrdeutige offene `10.0-rc7`-Pläne mit/ohne ISSN, manipulierter `ShortTitle`, `Protected` auf neuer Person/Verlag/Zeitschrift, manipuliertes `Sex`/`Pagination`, positive Vollimport-Kontrolle und `10.0-rc8`-Upgrade-Fälle)
- `scripts/Test-Bridge.ps1 -C5Only` (**Umlaut**): **1195 PASS, 0 SKIP, Exit 0**
- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 5 Source-Hashes in `src/core-version.json` `10.0-rc9`, kein `Assembly.Load`)
- `scripts/Test-CloudAttachmentPrototype.ps1`: **84 PASS, Exit 0**
- Zusätzliche Kernsuites & Protokoll-Suiten (alle **Exit 0**): `FieldTests` 44, `PdfImportTests` 50, `CloudImportTests` 42, `CloudPolicyTests` 104, `DispatchTests` 26, `CloudClient` 35, `ClientProtocol` 80, `DispatchProtocol` 13
- `tools/pruefe_privatdaten.py --root . --private-terms-file <extern>`: **147 Dateien gescannt, 0 Funde, Exit 0**
- Python `unittest`: **Ran 136 tests, OK, Exit 0**
- **Grenzen unverändert:** Alle Prüfungen liefen offline (simulierter Cloud-Upload); keine Konfiguration `Bruecke/Original/` erzeugt; `Nachweise/FREIGABE-ORIGINAL.json` bleibt gesperrter Entwurf. Vor einem späteren AP-C7-Start wird der Matrix-Identitätsbeleg (`Nachweise/C5-Identitaet.xml`) lesend erneuert.

## 25.11.2026 – AP-C6-Nacharbeit Runde 7: Release Candidate 10.0-rc8 (ausschließlich offline, Tag `bruecke-10.0-rc8`)

Alle drei verbliebenen Import-Gegenproben aus dem externen AP-C6-Gegenreview auf `bruecke-10.0-rc7` wurden im Importkern und im Nachhervergleich fail-closed geschlossen, als Regressionstests gegen das reale Citavi-7-SDK verankert und sauber als `10.0-rc8` getaggt (die beiden Relationstests in `CloudTestWrites` hatten bereits auf `rc6` und `rc7` `PASS` erhalten):

- **Exakte Zeitschriften-/ISSN-Auflösung im Importkern und Nachhervergleich (`src/CitaviBridge.cs.in`, `src/WritePlans.cs`):** `CitaviPdfImport` wählt bei mehreren gleichnamigen Zeitschriften nun exakt nach normalisierter `ISSN` statt nach dem ersten Namenstreffer; mehrdeutige gleichnamige Zeitschriften ohne `issn`-Angabe sowie Namenskonflikte mit abweichender ISSN (inkl. Schutz gegen stilles Rückgeben/Überschreiben bestehender Zeitschriften durch `Periodicals.Add(name)` und gegen mehrdeutige Verlage) brechen vor dem Upload fail-closed ab. `VerifyImportedReference` prüft `ISSN` nun stets bei gesetztem `periodical/@issn` – auch bei Wiederverwendung bestehender Zeitschriften – und lehnt jede ungeplante `ISSN` an einer neu angelegten Zeitschrift ab.
- **Strikte Fail-Closed-Feldallowlists für neu importierte Titel und neu erzeugte Entitäten (`src/WritePlans.cs`):** `VerifyImportedReference` prüft sämtliche Kind-XML-Tags des neu erzeugten `<Reference>` gegen eine explizite Allowlist (die 15 wertgeprüften Importfelder + exakt dokumentierte Citavi-System-/Ableitungstags + `PeriodicalID`/`ParentReferenceID` nur bei Planung; Standardflags `HasLabel1`/`HasLabel2`/`Rating`/`CitationKeyUpdateType`/`ShortTitleUpdateType` bleiben unmutiert) und lehnt jedes ungeplante Zusatzfeld (`CustomField1..9`, `SpecificField1..7`, `TitleSupplement`, `Abstract`, `Rating`, `HasLabel1` usw.) ab. Ebenso gelten strikte Tag-Allowlists für neu angelegte `Person`-, `Publisher`- und `Periodical`-Entitäten (`ISSN`/`Issn` nur bei ausdrücklichem `periodical/@issn`).
- **Upgrade-Schutz `checkpointDiffVersion="4"` (`src/CitaviBridge.cs.in`, `src/WritePlans.cs`, `scripts/Pruefe-Planarchiv.ps1`):** Neue Checkpoints tragen `checkpointDiffVersion="4"`. Noch offene `10.0-rc7`-Importpläne (`checkpointDiffVersion="3"`) werden in `BeginSave` über `VerifyLegacySaveCheckpoint` erneut geprüft (gültige lassen sich abschließen, fehlerhafte wie ein ungeplantes `CustomField2` werden vor `SaveAsync` mit `PermanentSaveBlocked=true` gestoppt); `ValidateCore` (`allowExpiredAppliedPlan == true`) und `Pruefe-Planarchiv.ps1` (nur mit `-CheckpointSnapshotFile`) erlauben den Abschluss offener `10.0-rc5`/`10.0-rc6`/`10.0-rc7`-Pläne, während neue Vorwärtspläne strikt `10.0-rc8` verlangen.

**Geprüfte Offline-Läufe (`10.0-rc8`, Windows PowerShell 5.1 & Python 3.13, 0 SKIP, Exit 0):**
- `scripts/Test-Bridge.ps1 -C5Only` (**ASCII**): **1162 PASS, 0 SKIP, Exit 0** (darin `C5ArchiveProof` 51, `C5PlanTests` 363 inkl. zweier gleichnamiger Zeitschriften mit unterschiedlicher ISSN, Mehrdeutigkeits-/ISSN-Konfliktstopp, `CustomField2`/`TitleSupplement`/`Rating`/`HasLabel1`, ungeplanter `ISSN`/`StandardAbbreviation`/`MiddleName` an Neuentitäten und `10.0-rc7`-Upgrade-Fällen)
- `scripts/Test-Bridge.ps1 -C5Only` (**Umlaut**): **1162 PASS, 0 SKIP, Exit 0**
- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 5 Source-Hashes in `src/core-version.json` `10.0-rc8`, kein `Assembly.Load`)
- `scripts/Test-CloudAttachmentPrototype.ps1`: **84 PASS, Exit 0**
- Zusätzliche Kernsuites & Protokoll-Suiten (alle **Exit 0**): `FieldTests` 44, `PdfImportTests` 50, `CloudImportTests` 42, `CloudPolicyTests` 104, `DispatchTests` 26, `CloudClient` 35, `ClientProtocol` 80, `DispatchProtocol` 13
- `tools/pruefe_privatdaten.py --root . --private-terms-file <extern>`: **147 Dateien gescannt, 0 Funde, Exit 0**
- Python `unittest`: **Ran 136 tests, OK, Exit 0**
- **Grenzen unverändert:** Alle Prüfungen liefen offline (simulierter Cloud-Upload); keine Konfiguration `Bruecke/Original/` erzeugt; `Nachweise/FREIGABE-ORIGINAL.json` bleibt gesperrter Entwurf. Vor einem späteren AP-C7-Start wird der Matrix-Identitätsbeleg (`Nachweise/C5-Identitaet.xml`) lesend erneuert.

## 24.11.2026 – AP-C6-Nacharbeit Runde 6: Release Candidate 10.0-rc7 (ausschließlich offline, Tag `bruecke-10.0-rc7`)

Alle drei offenen Befunde aus dem externen AP-C6-Gegenreview auf `bruecke-10.0-rc6` (1 P1, 1 P2, 1 P3) wurden behoben, gegen das reale Citavi-7-SDK als Regressionstests verankert und sauber als `10.0-rc7` getaggt (die beiden Relationstests in `CloudTestWrites` hatten bereits auf `bruecke-10.0-rc6` `PASS` erhalten):

- **P1 · Vollständiger Sollwertvergleich für neu importierte Titel (`src/WritePlans.cs`):** `VerifyImportedReference` prüft im Nachherexport für jeden neu angelegten `import-record`-Titel (`existingId == ""`) nun exakt `ReferenceType`, alle 15 freigegebenen Importfelder (`Title`, `Subtitle`, `Year`, `Edition`, `PageRange` via `ToXml()`, `PageCount` via `ToXml()`, `PlaceOfPublication`, `Isbn`/`ISBN` normalisiert, `Doi`/`DOI`, `Volume`, `Number`, `Notes`, `OnlineAddress`, `Date2`, `LanguageCode` — einschließlich Leersein nicht geplanter Felder), geordnete `ReferenceAuthors`- und `ReferenceEditors`-Listen (normalisierter `LastName`/`FirstName`), `ReferencePublishers`, `PeriodicalID` (Name + `ISSN` bei Neuanlage) sowie eine etwaige `ParentReferenceID`.
- **P2 · Vergleich der PDF-Anhangsnotiz (`src/WritePlans.cs`):** `VerifyLocations` vergleicht für die journalisierte Cloud-PDF-Location nun zusätzlich `ExportedScalar(location, "Notes")` exakt gegen `record/file/@notes` — sowohl für neue als auch für vorhandene Zieltitel.
- **P3 · Reparierter PDF-Location-Negativtest (`tests/C5PlanTests.cs`):** Der Test gegen unzulässige Mutation einer bestehenden PDF-Location während `OnlineAddress`-`apply-batch` injiziert nun eine tatsächlich im Export vorhandene Cloud-PDF-Location, sichert `pdfLocNode != null` ab und verlangt per `RejectWith` ausdrücklich die Produktionsmeldung `Ungeplante Aenderung oder Zielverschiebung einer Location` (keine `NullReferenceException` mehr).
- **Upgrade-Schutz `checkpointDiffVersion="3"` (`src/CitaviBridge.cs.in`, `src/WritePlans.cs`, `scripts/Pruefe-Planarchiv.ps1`):** Neue Checkpoints tragen `checkpointDiffVersion="3"`. Noch offene `10.0-rc6`-Importpläne (`checkpointDiffVersion="2"`) werden in `BeginSave` über `VerifyLegacySaveCheckpoint` erneut geprüft (gültige lassen sich abschließen, fehlerhafte werden vor `SaveAsync` mit `PermanentSaveBlocked=true` gestoppt); `ValidateCore` (`allowExpiredAppliedPlan == true`) und `Pruefe-Planarchiv.ps1` (nur mit `-CheckpointSnapshotFile`) erlauben den Abschluss offener `10.0-rc5`- und `10.0-rc6`-Pläne, während neue Vorwärtspläne strikt `10.0-rc7` verlangen.

**Geprüfte Offline-Läufe (`10.0-rc7`, Windows PowerShell 5.1 & Python 3.13, 0 SKIP, Exit 0):**
- `scripts/Test-Bridge.ps1 -C5Only` (**ASCII**): **1134 PASS, 0 SKIP, Exit 0** (darin `C5ArchiveProof` 49, `C5PlanTests` 337 inkl. Vollimport über alle 15 Felder + Autoren/Herausgeber/Verlag/Zeitschrift+ISSN + PDF-Notiz, 7 P1-Negativfälle, 4 P2-Notiz-Negativfälle auf neu/bestehend, P3-`RejectWith` und `10.0-rc6`-Upgrade-Fälle)
- `scripts/Test-Bridge.ps1 -C5Only` (**Umlaut**): **1134 PASS, 0 SKIP, Exit 0**
- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 5 Source-Hashes in `src/core-version.json` `10.0-rc7`, kein `Assembly.Load`)
- `scripts/Test-CloudAttachmentPrototype.ps1`: **84 PASS, Exit 0**
- Zusätzliche Kernsuites & Protokoll-Suiten (alle **Exit 0**): `FieldTests` 44, `CloudPolicyTests` 104, `DispatchTests` 26, `CloudClient` 35, `ClientProtocol` 80, `DispatchProtocol` 13
- `tools/pruefe_privatdaten.py --root . --private-terms-file <extern>`: **147 Dateien gescannt, 0 Funde, Exit 0**
- Python `unittest`: **Ran 136 tests, OK, Exit 0**
- **Grenzen unverändert:** Alle Prüfungen liefen offline (simulierter Cloud-Upload); keine Konfiguration `Bruecke/Original/` erzeugt; `Nachweise/FREIGABE-ORIGINAL.json` bleibt gesperrter Entwurf.

## 24.11.2026 – AP-C6-Nacharbeit Runde 5: Release Candidate 10.0-rc6 (ausschließlich offline, Tag `bruecke-10.0-rc6`)

Die lokalen Nachbesserungen auf `bruecke-10.0-rc5` sowie beide Befunde aus dem unabhängigen AP-C6-Nachreview wurden zusammengeführt, als Regressionstests verankert und sauber als `10.0-rc6` getaggt:

- **Exakter Exportabgleich für Feldänderungen, Undo und PDF-Importe (`src/WritePlans.cs`, `src/CitaviBridge.cs.in`):** `VerifyExportedField` prüft bei `apply-batch` den geplanten Zielwert und bei `undo` den ursprünglichen Journalwert inkl. `PageRange.ToXml()`, `DOI`/`ISBN`-Aliasen und `CitationKeyUpdateType`. `VerifiedImportAttachment` und `VerifyLocations` binden Plandatei, `.import.xml`, SDK-Antwort und exportierte Cloud-PDF-Location (`LinkedResourceType == 2`, `UriString == locationId`, `.pdf`-`CacheFilePath`, passender Zieltitel, keine Zusatz-Locations). Neue Checkpoints tragen `checkpointDiffVersion="2"`; noch offene `rc5`-Pläne werden in `BeginSave` über `VerifyLegacySaveCheckpoint` nachgeprüft.
- **P2-Fix (`src/WritePlans.cs`):** `BeginSave` fängt um `VerifyLegacySaveCheckpoint` nun alle Ausnahmen (`catch` statt `catch (InvalidOperationException)`), sodass auch fehlende/defekte `.claimed.xml`/`.response.xml` oder ungültige `CacheFilePath`-Zeichen bei einem offenen `rc5`-PDF-Plan zuverlässig `safety.FailAttempt(...)` auslösen (`failed-or-unknown`, `ComparisonRequired=true`, `PermanentSaveBlocked=true`).
- **Versionsanhebung mit `rc5`-Fortsetzungsschutz (`src/WritePlans.cs`, `src/CitaviBridge.cs.in`, `src/PeopleEdits.cs`, `src/RelationEdits.cs`, `src/core-version.json`, `scripts/Pruefe-Planarchiv.ps1`, `scripts/C5-Matrix.ps1`, `scripts/Start-C5Matrix.ps1`):** Alle neuen Pläne, Makros und Skripte nutzen strikt `10.0-rc6`. Für bereits angewendete offene `10.0-rc5`-Pläne erlauben `ValidateCore` (`allowExpiredAppliedPlan == true`) und `Pruefe-Planarchiv.ps1` (ausschließlich mit `-CheckpointSnapshotFile`) weiterhin den regulären Abschluss über `VerifyLegacySaveCheckpoint` bzw. die Nachher-Archivprüfung; neue `10.0-rc5`-Pläne werden in `Validate` und ohne `-CheckpointSnapshotFile` abgewiesen.

**Geprüfte Offline-Läufe (`10.0-rc6`, Windows PowerShell 5.1 & Python 3.13, 0 SKIP, Exit 0):**
- `scripts/Test-Bridge.ps1 -C5Only` (**ASCII**): **1095 PASS, 0 SKIP, Exit 0** (darin `C5ArchiveProof` 47, `C5PlanTests` 300 inkl. `apply-batch`+`undo` aller 16 Felder, PDF-Import-Negativmatrix und `rc5`-Upgrade-Fälle inkl. fehlender `.response.xml`, korrupter `.claimed.xml` und ungültigem `CacheFilePath`)
- `scripts/Test-Bridge.ps1 -C5Only` (**Umlaut**): **1095 PASS, 0 SKIP, Exit 0**
- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 5 Source-Hashes in `src/core-version.json` `10.0-rc6`, kein `Assembly.Load`)
- `scripts/Test-CloudAttachmentPrototype.ps1`: **84 PASS, Exit 0**
- Zusätzliche Kernsuites & Protokoll-Suiten (alle **Exit 0**): `FieldTests` 44, `CloudPolicyTests` 104, `DispatchTests` 26, `CloudClient` 35, `ClientProtocol` 80, `DispatchProtocol` 13
- `tools/pruefe_privatdaten.py --root . --private-terms-file <extern>`: **147 Dateien gescannt, 0 Funde, Exit 0**
- Python `unittest`: **Ran 136 tests, OK, Exit 0**
- **Grenzen unverändert:** Die PDF-Tests verwenden den nativen Importkern mit simuliertem Cloud-Upload. Die beiden Live-Relationstests in `CloudTestWrites` und der anschließende AP-C7-Probelauf stehen separat aus; keine Konfiguration `Bruecke/Original/` erzeugt (`Nachweise/FREIGABE-ORIGINAL.json` bleibt gesperrter Entwurf).

## 23.11.2026 – AP-C6-Nacharbeit Runde 4: Release Candidate 10.0-rc5 (ausschließlich offline, Tag bruecke-10.0-rc5)

Beide verbliebenen Nachhervergleich-Befunde und der Pfad-Fallback-Restpunkt aus dem externen AP-C6-Gegenreview auf `bruecke-10.0-rc4` sowie vorsorglich die exakte Zielwertprüfung für alle übrigen Planoperationen wurden geschlossen und als Regressionstests verankert:

- **Exakter `PeriodicalID`-Zielabgleich (`src/WritePlans.cs`):** Bei `merge-periodicals`, `set-reference-periodical` und `undo-relations` prüft `VerifyCheckpointDiff` nun für jeden beteiligten Titel exakt, dass die exportierte `<PeriodicalID>` mit der Ziel-`periodicalId` aus `relationPlan/after/state` (bzw. `before/state` beim Undo) übereinstimmt; bei `set-parent-reference` wird zusätzlich ein etwaiges `<ParentReferenceID>`-Element gegen `expectedParentId` geprüft.
- **Exakter Pfadbaum- und Journal-Abgleich bei `create-category-paths` (`src/WritePlans.cs`):** `VerifyCheckpointDiff` leitet aus `cmd/path/segment` unter `CitaviChapterCategories.RootName` (inkl. realer Citavi-7-Null-GUID `00000000-0000-0000-0000-000000000000` für oberste Kategorien in `CategoryCategories`) die exakt zulässigen neuen Kategorie-IDs und Kanten ab, lehnt jede ungeplante Zusatzkategorie/Kante ab und gleicht bei vorhandenem `.categories.xml`-Journal 1:1 gegen alle `<created id=... name=... parentId=...>`-Einträge ab.
- **Exakte Zielwertprüfung aller übrigen Planoperationen (`src/WritePlans.cs`):** `rename-categories` prüft `Name == newName`; `rename-person` prüft `FirstName`/`LastName` gegen `targetState`; `replace-reference-persons`, `merge-persons` und `undo-persons` prüfen über `VerifyOnetoNExactByLeft` die exakten geordneten `OnetoN`-Ziel-Listen (`ReferenceAuthors`/`Editors`/`Collaborators`/`Organizations`/`OthersInvolved`/`Translators` und `SeriesTitleEditors`).
- **Pfad-Fallback entfernt (`scripts/Initialize-CloudBridge.ps1`):** Ohne explizites `-EvidenceRoot` existiert kein Fallback mehr auf ein aus der übergebenen Datei abgeleitetes Verzeichnis; es wird zwingend das Projektlayout `<Projektordner>\Quellen\...` und die vorhandene maßgebliche Datei `<Projektordner>\Nachweise\FREIGABE-ORIGINAL.json` verlangt.

**Geprüfte Offline-Läufe (`10.0-rc5`, Windows PowerShell 5.1 & Python 3.13, 0 SKIP, Exit 0):**
- `scripts/Test-Bridge.ps1 -C5Only` (**ASCII**): **1046 PASS, 0 SKIP, Exit 0** (+10 neue Regressionstests gegenüber `rc4`)
- `scripts/Test-Bridge.ps1 -C5Only` (**Umlaut**): **1046 PASS, 0 SKIP, Exit 0**
- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 5 Source-Hashes in `src/core-version.json` `10.0-rc5`, kein `Assembly.Load`)
- `scripts/Test-CloudAttachmentPrototype.ps1`: **84 PASS, Exit 0**
- Zusätzliche Kernsuites & Protokoll-Suiten (alle **Exit 0**): `CloudClient` 35, `Invocation` 52, `FieldTests` 44, `CloudPolicyTests` 104, `DispatchTests` 26, `ClientProtocol` 80, `DispatchProtocol` 13
- `tools/pruefe_privatdaten.py --root . --private-terms-file <extern>`: **147 Dateien gescannt, 0 Funde, Exit 0**
- Python `unittest`: **Ran 136 tests, OK, Exit 0**
- **Grenzen unverändert:** Noch keine Live-Abnahme von `RelationEdits` oder `CloudOriginalWrites`; keine Konfiguration `Bruecke/Original/` erzeugt (`Bruecke/Original-Lesen/` bleibt `CloudReadOnly`); `Nachweise/FREIGABE-ORIGINAL.json` bleibt gesperrter Entwurf.

## 23.11.2026 – AP-C6-Nacharbeit Runde 3: Release Candidate 10.0-rc4 (ausschließlich offline, Tag bruecke-10.0-rc4)

Alle **3 offenen Punkte aus dem externen AP-C6-Gegenreview auf `bruecke-10.0-rc3`** (2 Code-P1 + Nutzerentscheidung Option A zur Torregel) sowie beide verbliebenen PowerShell-Restpunkte wurden geschlossen und als Regressionstests verankert:

- **P1 · Präziser Nachhervergleich (`src/WritePlans.cs`):**
  - `AllowDerivedKeysIfAutomatic` / `IsAutomaticKeyMode`: `CitationKey` und `ShortTitle` dürfen bei `set-parent-reference`, Personenoperationen und `apply-batch` (`Title`/`Subtitle`/`Year`) nur noch variieren, wenn der jeweilige `UpdateType` im Vorherstand `Automatic` (`0` / leer) war; ein **manuell gesetzter `CitationKey`** (`1` / `Manual`) wird exakt erhalten.
  - `VerifyAssignCategories`: `assign-categories` prüft für jeden geplanten Titel nun exakt die abgeleitete Zielmenge (`Vorher-Kategorien ∪ geplante Kategorien`) ohne Duplikate und ohne ungeplante Zusatzkategorien in `ReferenceCategories`.
- **P1 · Nach-Save-Vergleich vor Übernahme (`src/CitaviBridge.cs.in`):**
  - `CloudWriteSafety.SaveCompleted` ruft **zuerst** `Compare(current, true)` gegen den bereits bestätigten Post-Apply-Checkpoint auf (erlaubt ausschließlich identischen Stand oder gültigen `Changeset`-Vorwärtssprung derselben Cloud-ID) und bindet den neuen Checkpoint erst nach bestandener Prüfung (`BindPlan` + `Compare`). Jede fachliche Änderung während `SaveAsync` schlägt fehl, setzt `comparisonRequired="true"`, markiert den Auftrag nicht als `saved-sdk` und sperrt weitere Schreibvorgänge.
- **P1 (Torregel, dokumentiert außerhalb des Repos in `Nachweise/TORE-ORIGINAL.md`):**
  - Ausdrückliche Nutzerentscheidung (Option A, 23.11.2026): Das frisch geprüfte Vorher-Archiv (`N` Titel, `<= 24 h`) sichert bewusst die einzelne Neuanlage (`import-record`) einschließlich des internen PDF-Upload-`SaveAsync()` ab (mit erneuter 24h-Frischeprüfung direkt vor dem internen `SaveAsync()`); für den anschließenden separaten Abschluss-`save` bleibt die `rc3`-Pflicht zum frisch geprüften `N+1`-Nachherarchiv unverändert bestehen.
- **PS-Restpunkte (`scripts/Bruecke.ps1`, `scripts/C5-Matrix.ps1`, `scripts/Initialize-CloudBridge.ps1`):**
  - `Bruecke.ps1 save -ArchiveEvidenceFile` im Originalmodus wird nun ebenfalls zwingend durch `C5-Plan.ps1 -Action speichern` (mit `-PlanFile` + `-CheckpointSnapshotFile` + frischem `Pruefe-Planarchiv.ps1 -ConfirmOriginalArchiveBinding`) geleitet.
  - `C5-Matrix.ps1 -Action Save -ArchiveEvidenceFile` (auch ohne `-ArchivePath`) extrahiert `archivePath` und lässt stets frisch `Pruefe-Planarchiv.ps1 -ConfirmTestOnly -CheckpointSnapshotFile ...` laufen.
  - `Initialize-CloudBridge.ps1` bindet `FREIGABE-ORIGINAL.json` ohne explizites `-EvidenceRoot` zwingend an den kanonischen Projektordner `<Projektordner>\Nachweise\FREIGABE-ORIGINAL.json` (relativ zum Repository-Elternordner `Quellen\`); eine Kopie in einem anderen Verzeichnis scheitert ohne explizites `-EvidenceRoot`.

**Geprüfte Offline-Läufe (`10.0-rc4`, Windows PowerShell 5.1 & Python 3.13, 0 SKIP, Exit 0):**
- `scripts/Test-Bridge.ps1 -C5Only` (**ASCII**): **1036 PASS, 0 SKIP, Exit 0** (+11 neue Regressionstests gegenüber `rc3`)
- `scripts/Test-Bridge.ps1 -C5Only` (**Umlaut**): **1036 PASS, 0 SKIP, Exit 0**
- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 5 Source-Hashes in `src/core-version.json` `10.0-rc4`, kein `Assembly.Load`)
- `scripts/Test-CloudAttachmentPrototype.ps1`: **84 PASS, Exit 0**
- Zusätzliche Kernsuites & Protokoll-Suiten (alle **Exit 0**): `CloudClient` 35, `Invocation` 52, `FieldTests` 44, `CloudPolicyTests` 104, `DispatchTests` 26, `ClientProtocol` 80, `DispatchProtocol` 13
- `tools/pruefe_privatdaten.py --root . --private-terms-file <extern>`: **147 Dateien gescannt, 0 Funde, Exit 0**
- Python `unittest`: **Ran 136 tests, OK, Exit 0**
- **Grenzen unverändert:** Noch keine Live-Abnahme von `RelationEdits` oder `CloudOriginalWrites`; keine Konfiguration `Bruecke/Original/` erzeugt (`Bruecke/Original-Lesen/` bleibt `CloudReadOnly`); `Nachweise/FREIGABE-ORIGINAL.json` bleibt gesperrter Entwurf.

## 23.11.2026 – AP-C6-Nacharbeit Runde 2: Release Candidate 10.0-rc3 (ausschließlich offline, Tag bruecke-10.0-rc3)

Alle **3 verbliebenen P1-Blocker**, die **P2-Neustart-Regression (`preparedPlans`)** sowie sämtliche **P1/P2/P3-Restpunkte** aus dem externen AP-C6-Gegenreview auf `bruecke-10.0-rc2` (plus 3 weitere Befunde aus dem internen Gegenreview) wurden im Code behoben und als Regressionstests verankert:

- **P1-A (`src/WritePlans.cs`, `src/CitaviBridge.cs.in`, `scripts/Pruefe-Planarchiv.ps1`, `scripts/C5-Plan.ps1`, `scripts/Bruecke.ps1`, `scripts/C5-Matrix.ps1`):** `BeginSave` erzwingt bei geänderter Titelmenge (`N -> N+1` Neuimport) zwingend einen frisch geprüften Nachher-Archivbeleg (`renewedArchiveEvidence != null`, Abbruch vor `MarkSaveAttempt` ohne Nachherbeleg); `Apply` liefert `checkpointFile` auf `<result>`; `Pruefe-Planarchiv.ps1` unterstützt `-CheckpointSnapshotFile` (`<CitaviExchangeData>` oder `<comparisonPlan>`); `C5-Plan.ps1 -Action speichern` und `Bruecke.ps1 speichern` erzwingen den frischen Vollprüfer inkl. Pflicht-`-CheckpointSnapshotFile`; `C5-Matrix.ps1` merkt sich `checkpointFile` und prüft bei `pdf-import -> Save` das frische Nachher-Archiv.
- **P1-B + P3 (`src/WritePlans.cs`):** Vollständiger, operationsspezifischer, fail-closed `VerifyCheckpointDiff` über alle Top-Level-Sektionen von `<CitaviExchangeData>` (inkl. unbekannter Sektionen, ohne `ProjectUserSettings`/Root-`@Changeset`), alle Join-Tabellen (`ReferenceCategories`, `ReferenceAuthors`/`Editors`/`Collaborators`/`Organizations`/`OthersInvolved`/`Translators`, `SeriesTitleEditors`, `ReferenceReferences`, `ReferencePublishers`, `CategoryCategories`), `Locations` (bei `OnlineAddress`/`Doi` streng beschränkt auf rein elektronische Remote-URI-Locations `LinkedResourceType: 5`, Schutz bestehender PDF-Anhang-Locations) sowie exakte Per-Feld-Prüfung auf beteiligten Titeln/Kategorien/Personen/Serien; im realen Citavi-7-SDK über alle 16 editierbaren Felder + Undo, Kategorien, Personen, Relationen und Importe verifiziert.
- **P1-C (`src/CitaviBridge.cs.in`):** `ApplyBatchCore` setzt `ObservedAfter`/`HasObservedAfter` erst nach bestätigter Sollwert-Übereinstimmung (`actual == c.After`) oder verifizierter automatischer Kurzbeleg-Neuberechnung (`autoKeyRecalculated`); ein fremder Drittwert direkt bei erster Rücklesung wird im Rollback erhalten (`rollback="foreign-value-preserved"`, `<observedForeign>`, `state="rollback-failed"`).
- **P2-New (`src/CitaviBridge.cs.in`):** `prepared-plans.xml` und `preparedPlansSha256` entfernt; `<preparedPlans>` (FIFO max. 100) atomar direkt in `cloud-write-safety.xml` über ein einziges `AtomicSave` gespeichert (kein Zwei-Datei-Crashfenster beim Neustart).
- **Alle übrigen Restpunkte:** Pflicht-`name` im Original-Ausschlussbeleg (`Initialize-CloudBridge.ps1`), kanonische Herkunftsbindung `<root>\Nachweise\FREIGABE-ORIGINAL.json` + Bindung an `Nachweise\Original-Identitaet.xml`, alle distinkten teilnehmenden Referenzen (Kind + altes/neues Elternwerk) gegen `MaxAffectedReferences` in `RelationEdits.cs` & `WritePlans.cs`, strenger RFC-8259-JSON-Parser für `ArchiveInfo.json` direkt auf dem offenen Stream in `WritePlans.VerifyArchiveZipSqlite` (ohne `Assembly.Load`, Doppel-Key-Ablehnung, Projektname + `ArchiveDateTime`), Prüfung von `childProcessed` und allen 5 Antwort-Identitätsattributen (`requestId`, `attemptId`, `session`, `projectKey`, `projectPath`) beim Unterdispatcher, Checkbox-Reset auch bei Duplikat-Quarantäne (`onOperation(dupOp, false)`), Abweisung eines vorhandenen `cloudMode != CloudTestWrites` selbst bei `-AllowLegacyNonPlanTestProtocol` in `Invoke-CitaviBridge.ps1.in`, sowie Einzel-Stream-Lesen ohne TOCTOU (`ReadBoundedFileBytes`) in `Initialize-CloudBridge.ps1`.

**Geprüfte Offline-Läufe (`10.0-rc3`, Windows PowerShell 5.1 & Python 3.13, 0 SKIP, Exit 0):**
- `scripts/Test-Bridge.ps1 -C5Only` (**ASCII**): **1025 PASS, 0 SKIP, Exit 0** (inkl. `Compilation` 4, `C5OriginalMode` 182, `C5ArchiveProof` 45, `C5PlanClient` 29, `C5MatrixWorkflow` 82, `C5Start` 59, `C5SafetyTests` 100, `C5FieldTests` 49, `C5PeopleTests` 70, `C5RelationTests` 102, `C5PlanTests` 236)
- `scripts/Test-Bridge.ps1 -C5Only` (**Umlaut**): **1025 PASS, 0 SKIP, Exit 0**
- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 5 Source-Hashes in `src/core-version.json` `10.0-rc3`, kein `Assembly.Load`)
- `scripts/Test-CloudAttachmentPrototype.ps1`: **84 PASS, Exit 0**
- Alle weiteren 1a-/Cloud-C#-Kernsuites & Protokoll-Suiten (alle **Exit 0**): `MatrixPreparation` 15, `CloudInitialization` 15, `CloudClient` 35, `Invocation` 52, `SdkIsolationTests` 3, `FieldTests` 44, `PdfImportTests` 50, `CloudImportTests` 42, `MatrixImportTests` 11, `ChapterCategoryTests` 27, `CategoryRenameTests` 11, `LockTests` 6, `DispatchTests` 26, `CloudPolicyTests` 104, `ClientProtocol` 80, `DispatchProtocol` 13
- `tools/pruefe_privatdaten.py --root . --private-terms-file <extern>`: **147 Dateien gescannt, 0 Funde, Exit 0**
- Python `unittest`: **Ran 136 tests, OK, Exit 0**
- **Grenzen unverändert:** Noch keine Live-Abnahme von `RelationEdits` (zuerst in `CloudTestWrites` per `PLAN.md` Abschn. 11 erforderlich) oder `CloudOriginalWrites` (AP-C7-Matrixprobe); keine Konfiguration `Bruecke/Original/` erzeugt (`Bruecke/Original-Lesen/` bleibt `CloudReadOnly`); `Nachweise/FREIGABE-ORIGINAL.json` bleibt gesperrter Entwurf bis nach AP-C6-Nachreview und AP-C7.

## 23.11.2026 – AP-C6-Nacharbeit: Release Candidate 10.0-rc2 (ausschließlich offline, Tag bruecke-10.0-rc2)

Alle **15 Befunde aus dem externen AP-C6-Gegenreview auf `bruecke-10.0-rc1`** (6 P1, 6 P2, 3 P3) sowie 2 weitere Befunde aus dem internen Nachreview wurden reproduziert, im Code behoben, als Regressionstests verankert und per unabhängigem Subagent-Gegenreview (**PASS: 0 P1 / 0 P2 / 0 P3**) abgenommen:

- **P1-1 (`scripts/Initialize-CloudBridge.ps1`):** `-ConfirmOriginalModeMatrixProbe` verlangt nun verbindlich `-MatrixIdentityEvidencePath` (`c5Identity` <= 64 KiB, ohne DTD, ordinale ID-/Namens-/Pfadbindung, UTC/<= 24 h) und `-OriginalIdentityEvidencePath` (`cloudIdentityInspection`, Original-ID/-Namens-Ausschluss) vor `CreateDirectory`; eine zweite präfixkonforme Testidentität scheitert.
- **P1-2 + P3-1 (PS) + P3-3 (`scripts/Initialize-CloudBridge.ps1`):** Dateigrößenprüfung vor `ReadAllBytes` (`2..1048576` B bzw. `<= 65536` B), `AssertUniqueJsonMembers` vor `ConvertFrom-Json`, exakter Dateiname `FREIGABE-ORIGINAL.json`, durchgehend ordinale Vergleiche (`StringComparison.Ordinal`, NFC vs. NFD), `targetProject`-Bindung (ohne `CitaviBridgeTest-`), reale SHA-256-Prüfung aller Tor-Belegdateien `G1..G5` (ohne Traversal/UNC/ADS/Reparse), Tordaten `<= UtcNow.Date` und `<= confirmedAt.UtcDateTime.Date`, exakter ordinaler Wortlaut in `authorization.statement`.
- **P1-3 (`src/WritePlans.cs`, `src/CloudAttachmentUpload.cs`, `src/CitaviBridge.cs.in`, `src/Invoke-CitaviBridge.ps1.in`, `scripts/Bruecke.ps1`):** `BeginSave` schaltet die 24h-Archivfrische niemals ab; abgelaufene Archive werden vor `MarkSaveAttempt`/`SaveAsync` abgewiesen; optionaler erneuerter `<archiveEvidence>`-Beleg (`save -ArchiveEvidenceFile`) gegen den Post-Apply-Snapshot bindbar; explizite Import-Titelzahlprüfung (`N -> N+1` bzw. `existingId`); erneute 24h-Frischeprüfung im `beforeSave`-Callback vor internem PDF-Upload-Save.
- **P1-4 (`src/WritePlans.cs`, `src/RelationEdits.cs`, `src/CitaviBridge.cs.in`):** `MaxAffectedReferences` (1..100) lückenlos bei Vorbereitung und Ausführung/Undo für `apply-batch`, `assign-categories`, `import-record`, `undo`, `undo-persons`, `undo-relations`, Personen- und Relationspläne durchgesetzt; festes Limit `100` in `RelationEdits.UndoAtPath` durch das konfigurierte Laufzeitlimit ersetzt.
- **P1-5 (`src/CitaviBridge.cs.in`):** `ApplyBatchCore` liest unmittelbar vor jedem `Set(...)` Altwert + `CitationKeyUpdateType` erneut gegen Drift und schützt im Rollback fremde Zwischenwerte (`rollback="foreign-value-preserved"`, `<observedForeign>`, `state="rollback-failed"`).
- **P1-6 (`docs/TESTERGEBNISSE.md`):** Alle Personenbezüge im Repository neutralisiert und mit externer Begriffsliste (inkl. Original-Identität) auf **0 Funde** geprüft.
- **P2-1 (`src/WritePlans.cs`, `scripts/C5-Plan.ps1`, `src/Invoke-CitaviBridge.ps1.in`):** Originalmodus führt in `C5-Plan.ps1` auch bei `-ArchiveEvidenceFile` stets frisch `Pruefe-Planarchiv.ps1 -ConfirmOriginalArchiveBinding` aus; `Invoke-CitaviBridge.ps1` prüft im Originalmodus direkt vor Versand ZIP + `ArchiveInfo.json` (64-KiB-Limit, `AssertUniqueJsonMembers`, `OriginalProjectName`, `ArchiveDateTime` <= 24 h und exakt gleich `archiveCreatedUtc`) + exakt 1 `.ctv6` mit SQLite-Header + SHA-256; `WritePlans.ArchiveLeaseForSnapshot` prüft dasselbe geöffnete `FileStream` per reinem ZIP-Central-Directory-/Deflate-Leser (ohne `Assembly.Load`, überlauffrei, Verschlüsselungsflag gesperrt, exakt 1 `ArchiveInfo.json` und 1 gültige `.ctv6`).
- **P2-2 (`src/WritePlans.cs`, `src/CitaviBridge.cs.in`):** `CloudWriteSafety.RecordPreparation`/`RequirePreparedPlan` (`prepared-plans.xml`) bindet `prepare-write-plan` an `apply-write-plan`; `expectedRequestSha256` + einmaliges `LoadXmlBytes` schließen TOCTOU beim autorisierten Unterauftrag.
- **P2-3 (`src/WritePlans.cs`):** `VerifyCheckpointDiff` prüft vor `CompleteAttempt` unbeteiligte Titel und Entitäten und lehnt vergiftete Checkpoints ab.
- **P2-4 (`src/CitaviBridge.cs.in`):** `ResetWritePermission` setzt die Schreib-Checkbox auch bei jedem fehlgeschlagenen übernommenen Auftrag (z. B. fehlgeschlagenes `get-field`) zurück.
- **P2-5 (`src/Invoke-CitaviBridge.ps1.in`, `src/Restore-CitaviBridge.ps1.in`, `scripts/C5-Matrix.ps1`):** Symmetrische Modus-/Protokollprüfung für `CloudTestWrites` und `CloudOriginalWrites`; explizites `-AllowLegacyNonPlanTestProtocol` ausschließlich im Testmodus für Alt-Tests; `C5-Matrix.ps1` prüft zusätzlich `cloudOriginalWritesEnabled` abwesend/`false`.
- **P2-6 (`src/PeopleEdits.cs`):** `CitaviPeople.Undo` akzeptiert geprüfte `10.0-test9`- und `10.0-rc1`-Personenjournale unter `10.0-rc2` bei unveränderter Schema-/Hash-/Inhaltsprüfung.
- **P3-1 (C# `src/RelationEdits.cs`) & P3-2 (`src/CitaviBridge.cs.in`):** Lineare `O(N)`-Einzelreferenz-Steps mit früher Größenbegrenzung in `RelationEdits.cs`; `writePlanSha256` auch in Import- und Kategoriejournalen verankert.

**Geprüfte Offline-Läufe (`10.0-rc2`, Windows PowerShell 5.1 & Python 3.13, 0 SKIP, Exit 0):**
- `scripts/Test-Bridge.ps1 -C5Only` (**ASCII**): **907 PASS, 0 SKIP, Exit 0** (inkl. `Compilation` 4, `C5OriginalMode` 152, `C5RelationTests` 91, `C5SafetyTests` 91, `C5PeopleTests` 69, `C5PlanTests` 193, `C5FieldTests` 49, `C5ArchiveProof` 37, `C5PlanClient` 19, `C5MatrixWorkflow` 76, `C5Start` 59)
- `scripts/Test-Bridge.ps1 -C5Only` (**Umlaut**): **907 PASS, 0 SKIP, Exit 0**
- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 5 Source-Hashes in `src/core-version.json` `10.0-rc2`)
- `scripts/Test-CloudAttachmentPrototype.ps1`: **84 PASS, Exit 0**
- Alle weiteren 1a-/Cloud-C#-Kernsuites & Protokoll-Suiten (alle **Exit 0**): `MatrixPreparation` 15, `CloudInitialization` 15, `CloudClient` 26, `Invocation` 52, `SdkIsolationTests` 3, `FieldTests` 42, `PdfImportTests` 50, `CloudImportTests` 42, `MatrixImportTests` 11, `ChapterCategoryTests` 27, `CategoryRenameTests` 11, `LockTests` 6, `DispatchTests` 26, `CloudPolicyTests` 104, `ClientProtocol` 80, `DispatchProtocol` 13
- `tools/pruefe_privatdaten.py --root . --private-terms-file <extern>`: **147 Dateien gescannt, 0 Funde, Exit 0**
- Python `unittest`: **Ran 136 tests, OK, Exit 0**
- **Grenzen unverändert:** Noch keine Live-Abnahme von `RelationEdits` (zuerst in `CloudTestWrites` per `PLAN.md` Abschn. 11 erforderlich) oder `CloudOriginalWrites` (AP-C7-Matrixprobe); keine Konfiguration `Bruecke/Original/` erzeugt (`Bruecke/Original-Lesen/` bleibt `CloudReadOnly`); `Nachweise/FREIGABE-ORIGINAL.json` bleibt gesperrter Entwurf bis nach AP-C6-Nachreview und AP-C7.

## 22.11.2026 – Release Candidate 10.0-rc1: Zeitschriften/Elternwerke & Originalmodus (ausschließlich offline, Tag bruecke-10.0-rc1)

Abschluss der Offline-Entwicklung von AP-C5 im Orchestrator-Mode nach Bestätigung der G4-Ausnahmen und des Bedarfs an Zeitschriften- und Elternwerk-Befehlen durch den Nutzer (`PLAN.md` Abschn. 2 & AP-C5):

- **Neue Relation-Befehle (`src/RelationEdits.cs`, `CitaviRelations`):**
  - `merge-periodicals` (doppelte Zeitschriften zusammenführen ohne Löschen, `periodicalsDeleted="0"`), `set-reference-periodical` (Zeitschrift eines Titels ersetzen) und `set-parent-reference` (Kommentierung/Sammelbandbeitrag einem Elternwerk zuordnen inkl. Zyklus-, Kind- und `ReferenceType.AllowedChildren`-Prüfung) mit eigener `.relations.xml`-Planbindung, Altwertprüfung und `undo-relations`.
- **Originalmodus (`CloudOriginalWrites`, `10.0-rc1`):**
  - Strikter gegenseitiger Ausschluss `CloudTestWrites` vs. `CloudOriginalWrites` in Initializer, Makro, Policy, Client, Restore und allen Hilfsskripten; `CitaviBridgeTest-`-Regel im Testmodus unverändert.
  - Harte `FREIGABE-ORIGINAL.json`-Freigabeprüfung (G1–G5 inkl. ISO-Datum, `status == "authorized"`, beide Booleans `true`, Bestätigungszeitpunkt & Erklärung); weist den aktuellen Entwurf vor `CreateDirectory` ohne Dateierzeugung ab. Separater `-ConfirmOriginalModeMatrixProbe`-Schalter ausschließlich für den AP-C7-Matrix-Probelauf.
  - Sichtbare `CLOUD ORIGINAL` / `ORIGINAL-SCHREIBEN`-UI, Checkbox startet `false` und setzt sich nach jedem Plan/`save`/Fehler selbst zurück; konfigurierbare, nicht abschaltbare Plan-Obergrenzen (`1..100`); Original-PDF-Upload-Identitätsgate (`CloudAttachmentUpload.IsBoundOriginalProject` / `MatchesOriginalBinding`).
- **Unabhängiges Subagent-Gegenreview (AP-C6 Teil 1):**
  - Runde 1: 0 P1, 3 P2 (`CloudPolicy`-Originalmodus fail-closed + `ToXml`-`pdfImportSupported`, unbedingte Original-`planProtocol`/`cloudMode`-Sperre in `Invoke-CitaviBridge.ps1.in`, Originalmodus-Upload-Regressionstests), 3 P3 (`gate.date`-ISO-Prüfung, symmetrische `cloudTestProjectConfirmed`-Prüfung, `README.md`-Abgleich) — alle behoben + 38 neue Regressionstests.
  - Nachreview: **PASS (0 P1 / 0 P2 / 0 P3)**.

**Geprüfte Offline-Läufe (`10.0-rc1`, Windows PowerShell 5.1 & Python 3.13, 0 SKIP, Exit 0):**
- `scripts/Test-Bridge.ps1 -C5Only` (**ASCII**): **790 PASS, 0 SKIP, Exit 0** (inkl. `Compilation` 4, `C5OriginalMode` 90, `C5RelationTests` 81, `C5SafetyTests` 89, `C5PeopleTests` 64, `C5PlanTests` 160)
- `scripts/Test-Bridge.ps1 -C5Only` (**Umlaut**): **790 PASS, 0 SKIP, Exit 0**
- `tests/Independence.Tests.ps1`: **32 PASS, Exit 0** (alle 4 Modi + alle 5 Source-Hashes in `src/core-version.json`)
- `scripts/Test-CloudAttachmentPrototype.ps1`: **82 PASS, Exit 0** (inkl. 22 neuer Originalmodus-Identitätstests)
- Alle 10 weiteren 1a-/Cloud-C#-Kernsuites & Protokoll-Suiten (alle **Exit 0**): `SdkIsolationTests` 3, `FieldTests` 38, `PdfImportTests` 50, `CloudImportTests` 42, `MatrixPreparation` 15, `MatrixImportTests` 11, `ChapterCategoryTests` 27, `CategoryRenameTests` 11, `LockTests` 6, `DispatchTests` 26, `CloudPolicyTests` 104, `ClientProtocol` 80, `DispatchProtocol` 13
- `tools/pruefe_privatdaten.py --root .`: **147 Dateien gescannt, 0 Funde, Exit 0**
- Python `unittest`: **Ran 136 tests, OK, Exit 0**
- *Sandbox-Hinweis:* `ClaimedTimeout.Tests.ps1` nutzt PowerShell-Background-Jobs (`Start-Job`/`Receive-Job`), die in der isolierten Windows-Sandbox durch Named-Pipe-Zugriff blockiert sind; der Codepfad wurde in `10.0-rc1` nicht verändert.
- **Grenzen unverändert:** Keine Live-Abnahme von `RelationEdits` oder `CloudOriginalWrites` behauptet; keine Konfiguration `Bruecke/Original/` erzeugt (`Bruecke/Original-Lesen/` bleibt `CloudReadOnly`); `Nachweise/FREIGABE-ORIGINAL.json` bleibt gesperrter Entwurf bis nach AP-C6 (externes Gegenreview) und AP-C7 (Matrix-Probelauf im Originalmodus).

## 22.11.2026 – Vollständige C5-Matrix-Liveabnahme (9/9 Fälle + 5/5 Undos + RestartCompare) auf 10.0-test9

Auf der frischen synthetischen Cloud-Testkopie `CitaviBridgeTest-C5-Matrix-4` (`cloudId: rhiu1tlzd576tvny82bgnh53y9ivx1rcbi5v5uw4nfn`, Ausgangsbestand 55 Titel, Startarchiv `C5-Start.ctv6archive`, Starter `Bruecke/C5-Start.ps1` ohne `sourceDrift`) hat der Nutzer alle **9 Vorwärtsfälle**, alle **5 Rücknahmen** und den abschließenden **Neustart-Abgleich** vollständig und fehlerfrei live durchgeführt und jeden einzelnen Schritt in Citavi Web bestätigt:

- **14 / 14 `matched`-Web-Beobachtungen** (`manifestSha256: 7cbb8be167b5eb3bf98078f804f942a3ff3ae3994e78ffdc7aa9162831a9bcdc`):
  1. `fields` forward (`c0f855c77035…`) + undo (`77a587e7dbe5…`, inkl. `LinkedResourceType: 5` in `Pruefe-Planarchiv.ps1`)
  2. `citation-key` forward (`120461eacab8…`) + undo (`01a818bd0eac…`, inkl. `10.0-test9`-Automatic-Modus)
  3. `rename-person` forward (`2c905d605ab8…`) + undo (`c74c6ab754b5…`)
  4. `replace-persons` forward (`4cec2762ce76…`) + undo (`b79cb47453b5…`)
  5. `merge-persons` forward (`c42a1d2e6e58…`) + undo (`b12eb27c3bbf…`)
  6. `category-path` forward (`383dd9e62b32…`)
  7. `category-assign` forward (`ed5a07a9a72d…`, dynamische Kategorie-ID)
  8. `category-rename` forward (`a7b21b6f18bb…`)
  9. `pdf-import` forward (`b2ce39ff4884…`, neuer Titel + Cloud-PDF `244e5299…upload.xml` `completed-sdk-observed` + separater Abschluss-Save, 56 Titel)
- **Abschluss-Neustart-Abgleich (`RestartCompare`):** In neuer Sitzung `f4c214b23f134ac18e94ac61cfd22f2b`, Antwort `3ab0c5e3bf0a42d19eed9fbd0f6b460c.response.xml`: `state="stored-plan-checkpoint-matched"`, `comparisonKind="exact"`, `ok="true"`, `permanentSaveBlocked="false"`, `comparisonRequired="false"`. Endzustand: `workflow-recorded-unreviewed`, `error=null`, `sourceDrift=False`.
- **Grenzen unverändert:** Dies belegt den vollständigen C5-Schreibumfang im **synthetischen Testmodus**. `G4` bleibt „abgeschlossen mit dokumentierten Ausnahmen, nicht bestanden“; `G5` bleibt offen; Original-Schreibkonfiguration (`CloudOriginalWrites`) ist noch nicht implementiert oder freigegeben.

## 22.11.2026 – Live-Zwischenstand & CitationKey-Automatic-Undo 10.0-test9 (Branch feat/ap-c5-test7-fixes)

Live-Belege auf `CitaviBridgeTest-C5-Matrix-3` (`10.0-test8`, Cloud-ID `rhkp70qskn7htfc6iuzoecq4al9a1o9ltyi8z`):
- **Fall 0 (`fields` – 7 neue E18-Felder):** Forward `Plan` → `Apply` → `Save` + Citavi-Web-Screenshot (alle 7 Felder zeichengenau) + Undo `Plan` → `Apply` → `Save` (inkl. `LinkedResourceType: 5`-Fix für URL-/DOI-Locations) + Citavi-Web-Screenshot (alle 7 Felder wieder leer) bestanden.
- **Sitzungswechsel (`ResumeSession`):** Nach rein lesender Abweisung wegen deaktivierter Citavi-Kurzbeleg-Unterstützung und Makro-Neustart sauber mit `compare-write-state` wieder angelaufen.
- **Fall 1 (`citation-key`):** Forward `Plan` → `Apply` → `Save` + Citavi-Web-Screenshot (`Kurzbeleg: C5_Matrix_5c29f767`, manueller Modus) bestanden. Beim Undo zurück auf `UpdateType.Automatic` berechnete reales Citavi 7 automatisch den Standard-Kurzbeleg `Matrixperson01 2026` statt `""`; die Brücke rollte sauber zurück (`state="rolled-back"`, `rollback="verified"`).

`10.0-test9` bildet dieses reale Citavi-7-Verhalten in `CitaviBridge.cs.in` exakt ab: Ausschließlich beim geprüften Undo eines `CitationKey` zurück nach `UpdateType.Automatic` von einem leeren Vorwert wird die automatische Neuberechnung mit `automaticRecalculated="true"` und exaktem `<actual>` im Journal festgehalten; alle Vorwärts- und `Manual`-Schreibprüfungen bleiben unverändert streng.

Windows PowerShell 5.1, `scripts/Test-Bridge.ps1 -C5Only`: **je 586 Prüfungen in ASCII und Umlaut, 0 SKIP, Exit 0** (+2 neue Regressionen in `C5FieldTests.cs`, +2 in `C5MatrixWorkflow.Tests.ps1`); `tests/Independence.Tests.ps1`: **25 Prüfungen, Exit 0**; Privatdatenscan: **144 Dateien, 0 Funde, Exit 0**. Keine vollständige Matrix-Liveabnahme behauptet.

## 22.11.2026 – C5-Erstbindungs-Korrektur 10.0-test8 (Branch feat/ap-c5-test7-fixes)

Im ersten synthetischen `test7`-Apply auf `CitaviBridgeTest-C5-Matrix-3` brach `apply-write-plan` sauber vor jeder Mutation (`Journal=` leer, `initialPlanBinding="true"`) ab, weil `CitaviPdfImport.CheckUploadTasks` vor `CitaviWritePlans.Apply` bereits `safety.RequireMutation()` aufrief, bevor `InitialPlanBinding` den ersten Plan binden konnte.

`10.0-test8` ruft vor `CitaviWritePlans.Apply` gezielt `CitaviPdfImport.ObserveUploadTasks(project, safety)` auf (beobachtet offene/fehlgeschlagene Upload-Tasks und setzt bei Fund `PermanentSaveBlocked`, ohne vor `InitialPlanBinding` abzubrechen; `RequireMutation()` greift unmittelbar nach `InitialPlanBinding` in `WritePlans.Apply`).

Windows PowerShell 5.1, `scripts/Test-Bridge.ps1 -C5Only`: **je 582 Prüfungen in ASCII und Umlaut, 0 SKIP, Exit 0** (+4 neue Regressionen in `C5PlanTests.cs`); `tests/Independence.Tests.ps1`: **25 Prüfungen, Exit 0**; Privatdatenscan: **144 Dateien, 0 Funde, Exit 0**. Keine Live-Abnahme von `10.0-test8` behauptet.

## 22.11.2026 – C5-Review-Nacharbeit 10.0-test7, ausschließlich offline (Branch feat/ap-c5-test7-fixes)

Alle im unabhängigen Code Review (22.11.2026) gefundenen P1- und P2-Befunde in C#-Kern, Plan-/Personenmodulen, Archivprüfung, Client und C5-Workflow wurden im Orchestrator-Mode behoben und durch ein unabhängiges Gegenreview (`PASS`) geprüft. Original-Schreibkonfiguration bleibt unerzeugbar; kein Löschbefehl, kein automatisches Retry, `remoteVerified=false`.

Wesentliche Korrekturen in `10.0-test7`:
- **Kern (`CitaviBridge.cs.in`, `WritePlans.cs`, `PeopleEdits.cs`, `CloudAttachmentUpload.cs`):** Pre-Claim-`LoadXml` aus `Main()` entfernt (fail-closed Checkbox-Reset über Claim-Callback), `sourceJournal`-Pfad- und Journal-ID-Pinning samt 10-Felder-Undo-Limit in `Validate` und `UndoAtPath`, Post-Save-Guards vor `SdkStateClean=true` (G4-Pflicht d), `CheckUploadTasks` vor `apply-write-plan`, No-Op-`TargetOperation="save"` entfernt, `PreserveWhitespace=true` + `CopyElement` für eingebettete Personenpläne, `CitaviPeople.Undo`-Revalidierung und `ParentReference` bei `replace-reference-persons`, begrenzter `SaveTimeout` via `AwaitBounded` (mit `CancellationTokenSource`-Cleanup), `ScanReceipts` vor `status`-Readiness inkl. spezifischem `cloud-safety-initial-plan-binding`, 24h-Save-Deadlock-Fix (`allowExpiredAppliedPlan` nur in `BeginSave` für bereits angewendeten Plan), `CompareForRecovery` (numerischer `Changeset`-Vorwärtssprung bei ausstehendem Save mit `comparisonKind`), 64-MiB-XML-Limit.
- **Skripte & Client (`Pruefe-Planarchiv.ps1`, `C5-Matrix.ps1`, `C5-Plan.ps1`, `Start-C5Matrix.ps1`, `Invoke-/Restore-CitaviBridge.ps1.in`, `Bruecke.ps1`, `Initialize-CloudBridge.ps1`, `Prepare-C5Matrix.ps1`):** `Location`-Differenzierung nach `LinkedResourceType` (elektronische URL-/DOI-Locations `LinkedResourceType: 5` ohne `CacheFilePath` blockieren Archivprüfung nicht mehr), expliziter lesender Mid-Workflow-Wiederanlauf (`ResumeSession -NewSessionToken`), lokale Manifest-/PID-/Offline-Archiv-Vorabprüfung vor `pending=true`/`mutationAttempted=true` inkl. `-ArchiveEvidenceFile`, non-fatales `Inspect` bei Quell-Drift, Pfad-Traversal-/Non-Bool-/UNC-/ADS-/InvariantCulture-Härtung, klares Abweisen von `Restore` im Cloud-Planmodus und bei `CitationKey`, klare deutsche Meldung bei geschlossener Sitzung.

Geprüfte Offline-Läufe (Windows PowerShell 5.1 & Python 3.13, 0 SKIP, Exit 0):
- `scripts/Test-Bridge.ps1 -C5Only` (ASCII): **578 Prüfungen, 0 SKIP, Exit 0**
- `scripts/Test-Bridge.ps1 -C5Only` (Umlaut): **578 Prüfungen, 0 SKIP, Exit 0**
- `tests/Independence.Tests.ps1`: **25 Prüfungen, Exit 0** (inkl. `src/core-version.json` `10.0-test7`)
- Gezielte Protokoll-/Client-/Upload-Regressionen: `Initialization` 9, `CloudInitialization` 15, `CloudClient` 13, `Invocation` 52, `ClientProtocol` 80, `DispatchProtocol` 13, `Test-CloudAttachmentPrototype` 60 — alle **Exit 0**
- Python: `python -B -m unittest discover -s tests -p "test_*.py"` — **Ran 136 tests, OK, Exit 0**
- Privatdatenscan: `tools/pruefe_privatdaten.py` — **144 Dateien, 0 Funde, Exit 0**
- Keine Live-Abnahme von `10.0-test7` und keine Originalfreigabe behauptet.

## 19.11.2026 – C5-Save-Abgleich bei reiner Cloud-Revisionsänderung

Der zweite synthetische Feldlauf erreichte Apply. Der separate Save stoppte vor dem SDK-Aufruf. Der Bytevergleich der beiden Exporte ergab ausschließlich den Wechsel des root Changeset-Attributwerts von 1 auf 2. Die DOI des geänderten Testtitels war laut separater Web-Sichtprüfung sichtbar. Ein expliziter Save oder die unabhängige Prüfung aller Felder ist damit nicht belegt.

10.0-test6 unterscheidet nur beim gebundenen Save zwischen gleicher Nutzlast mit gültiger vorwärts laufender Revision derselben Cloud-ID und echter Planabweichung. Fehlende, ungültige, rückwärts laufende oder projektfremde Revisionen bleiben bei abweichendem Snapshot gesperrt. Ein Feldkonflikt bleibt gesperrt. Apply und Neustartabgleich bleiben strikt. Kein Beleg wird ersetzt, kein alter Auftragszustand freigegeben.

Windows PowerShell 5.1, scripts/Test-Bridge.ps1 -C5Only -TestRoot <neuer kurzer Pfad>: 475 Prüfungen, 0 SKIP, Exit 0. Neue SDK-Fälle prüfen den erlaubten, rein numerischen Vorwärtssprung und die Ablehnung von Änderungen am Titel, falscher Identität, ungültigen Revisionswerten und unerlaubter Aufweichung bei Apply und Neustart. Log-SHA256: 7f87765f58c954d749b839c3816cb1d7873ac194e95ab1a4d9415b6faa83f78e. Keine Live-Abnahme von test6.

## 19.11.2026 – C5-Live-Stopp und XML-Transportkorrektur

Der erste Feldplan auf der synthetischen Matrix mit 55 Titeln wurde erstellt. Apply wurde vor der nativen Ausführung abgewiesen. Der referenzierte Auftragsbeleg und der gespeicherte Plan stimmen bei Identität, Version und Ursprungssitzung überein. Beim XML-Import wurden sieben explizit leere Altwerte als selbstschließende Elemente serialisiert. Das änderte den Planhash. Es gab keinen nativen Unterauftrag und kein Save. Der Lauf bleibt gestoppt.

10.0-test5 erhält die Darstellung bei der Client-Einbettung und im gebundenen Planjournal. Die Hashprüfung bleibt unverändert. Die vorhandenen Belege des gestoppten Laufs wurden nicht bearbeitet.

Windows PowerShell 5.1: `tests/ClientProtocol.Tests.ps1 -RuntimeDirectory <generierte synthetische Laufzeit>`, 55 Client-Prüfungen, und `scripts/Invoke-CoreTest.ps1 -Main C5PlanTests -Macro <generiertes synthetisches Makro> -OutputDirectory <neuer Pfad>`, 79 Planprüfungen. Exit 0, keine übersprungenen Fälle. Der echte Serialisierer wurde mit einem Dateigegenüber getestet. Ein isolierter SDK-Test deckt einen geladenen Plan mit leerem Altwert bis zum gebundenen Save ab. Log-SHA256: `ef94376866897dd076122e5517f1cc5ca9df80d3a25067c6baa53d7829a83a76`. Die Live-Bestätigung von test5 steht aus.

## 18.11.2026 – Astra-Befunde in 10.0-test4, ausschließlich offline

Reviewbasis 34993f0. Bearbeitet sind P1-01 bis P1-04, P2-01 bis P2-06 und P3-01.

- P1-01 und P2-06. Ein projektweit gespeicherter, unaufgelöster PDF-Plan sperrt auch nach dem Wechsel des Laufzeitordners. Ein passender Snapshot löst die Sperre nicht. Unvollständige oder widersprüchliche Uploadbelege werden abgewiesen.
- P1-02. Workflow testet Apply mit eingeschalteter Checkbox und Status der Erstbindung. Der echte Kern bindet den ersten Plan und vergleicht ihn vor der Mutation. Ein ausstehender Neustartvergleich öffnet diesen Pfad nicht.
- P1-03 und P2-01. Configure verlangt getrennt bestätigte passende Test-ID und gültigen Original-Ausschlussbeleg. Fehlender, falscher oder übereinstimmender Ausschlussbeleg verhindert die Laufzeit. Collect prüft Checkbox AUS ausdrücklich. Fehlt die Angabe oder steht sie auf EIN, folgt kein Snapshot.
- P1-04. PDF-Plan weist das interne Save aus, Apply-Antwort und Versuchsbeleg zählen beobachtete interne Saves. Der separate Abschluss-Save bleibt. Isolierter Plan-Test mit Save-Callbacks prüft Erfolg und fehlenden Nachweis. Die Upload-Suite prüft den tatsächlichen Ablauf des Upload-Helfers an synthetischen Backends.
- P2-02 bis P2-05. Gruppierte SDK-Kategoriezeilen werden positionsgetreu gelesen und im Matrix-Doppelgänger abgesichert. Ein offenes Save-Ticket blockiert weitere Apply-Aufträge. Planhash bindet Ursprungssitzung und vorbereitende Anfrage. Negative oder fehlende Web-Befunde geben weder Rücknahme noch nächsten Fall frei.
- P3-01. Inspect meldet eine Teilkonfiguration und eine unvollständige Sammlung als Stoppzustände.

Windows PowerShell 5.1, `scripts/Test-Bridge.ps1 -C5Only -TestRoot <neuer kurzer Pfad>`: je **458 Prüfungen**, 0 SKIP, Exit 0. Davon 3 Kompilierungen, 28 Archiv-, 11 CLI-, 47 Eingabe-, 58 Workflow-, 20 Identitäts-, 51 Starter-, 68 Sicherheits-, 41 Feld-, 53 Personen- und 78 Planprüfungen. Der erste Vorlauf fiel im Dispatcher-Test mit einem alten Dummy-Sitzungstoken aus. Die Endläufe verwenden gültige Sitzungstokens.

| Lauf | SHA-256 des Logs |
| --- | --- |
| ASCII | `7629ebf526aed733b73c9c32154bbf48be237c918ae39d6025cd0dddc8f32d41` |
| Umlaut | `d8fa930b2866c4e52e3c216553afae030c975da4b813c2b103d35be27b6bf8d5` |
| Separat `scripts/Test-CloudAttachmentPrototype.ps1 -TestDirectory <temporärer Pfad>`, 60 Prüfungen, Exit 0 | `a04d1314d2eaad3627654bd47e3711fe7a78385e3b2be209174f5ef243ccd531` |

71 archivierte G4-Rohdateien gegen ihre Manifeste geprüft. Keine neue Live-Abnahme oder unabhängige Serverbestätigung. G4 bleibt mit Ausnahmen abgeschlossen und nicht bestanden. G5 offen, Original gesperrt.

## 18.11.2026 – konkreter C5-Starteinstieg und neue PDF, ausschließlich offline

Neu: `Start-C5Matrix.ps1` bereitet einen ruhenden Einstieg, eine rein lesende C5-Identitätsdatei und die neue Test-PDF vor. Noch keine echte Cloud-ID gebunden, keine C5-Laufzeit angelegt und kein SDK-Makro ausgeführt. `Configure` verlangt später einen neuen passenden Cachebeleg, ausdrückliche Testbindung und ein höchstens24Stunden altes Archiv. Eine bekannte Original-ID bleibt auch unter einem Testnamen gesperrt. `Collect` verlangt einen eigenen ausdrücklichen Live-Start und sendet nur zwei fest gebundene Leseanfragen; keine Schreiboperation. Bestehende Belege/Laufzeiten werden nicht überschrieben.

Befehl unter Windows PowerShell5.1: `scripts/Test-Bridge.ps1 -C5Only -TestRoot <neuer-kurzer-Pfad>`.

| C5-Teillauf | Prüfungen | Übersprungen | Exit | SHA256 des privaten Logs |
| --- | --- | --- | --- | --- |
| ASCII | 427 | 0 | 0 | `f22b44e2d32b31a6077bf14b52f2789726b0e32df9d690176f664ac0048bf122` |
| Umlaut | 427 | 0 | 0 | `fd89b26b6795216ce47001778f143c7b2b70a5fb0dbcd70dd09e76cedbd2237b` |

Enthalten sind die bisherigen370 C5-Prüfungen sowie37 Startroutinenprüfungen und20 reine Identitäts-/Publikationsprüfungen im kompilierten SDK-Host. Der Cacheleser `Main` läuft dabei nicht. Der Configure-Test erzeugt ausschließlich temporäre Dateien, der Collect-Test benutzt einen Fake-Endpunkt. Falsche/stale/zukünftige Identität, Schreibcachefehler, vorgetäuschte Serverbestätigung, falscher/alter/zukünftiger Archivname/-zeit, bekannte Original-ID, veränderte Startdatei und Wiederholung werden abgewiesen. Archivdatei während Einrichtung lesegesperrt; CRC-/Headerprüfung wird nicht zur Titel-ID-Prüfung umgedeutet. Kontroll- und fremde Fehlerdaten sind getrennt.

Zusätzlich: optionaler PDF-Testlauf `python -m unittest discover -s tests/optional_pdf -p "test_*.py" -v`: Ran14tests,OK. Neuer optionaler `--case-marker` im vorhandenen PDF-Generator; gleicher Marker deterministisch, verschiedene Marker unterschiedliche Dateien, beide Seiten mit Marker, kanonisches Textfeld/Checkbox und Annotationen/Appearances/Lesezeichen geprüft. Standard ohne Marker mit dem unveränderten Git-Vorgänger unter derselben Bibliotheksversion bytegleich. Kein alter PDF-Beleg geändert.

Die tatsächlich abgelegte Identitätsdatei wurde separat gegen das SDK kompiliert, ohne Main-Ausführung und ohne Belegerzeugung: keine unerreichbare-Codewarnung. Der tatsächlich abgelegte Starter liefert bei dateilesendem Inspect `needs-user-identity-inspection`. C5-Laufzeit und Identitätsbeleg existieren ausdrücklich noch nicht.

PDF: zwei Seiten, zwei Formularfelder/Widgets, zwei Anmerkungen und drei Lesezeichen. Poppler-Render110dpi auf beiden Seiten visuell geprüft; keine Überlappung/Clips, Marker und Checkbox sichtbar. Poppler meldete fehlende optionale Displayfonts Symbol/ArialUnicode; die gerenderten benötigten Glyphen einschließlich Häkchen sind sichtbar. Keine Fontdefinition oder alte Toleranz verändert. Dies ist keine Server-/Citavi-PDF-Erhaltungsprüfung. PDF-SHA256: `d0ed5bc29866407e164375c444a09726608c1fa737ee552d19654adbc185cf23`.

Die erste vollständige ASCII-Vorbereitung wurde nach Ergänzung der strukturierten Sammelquittung durch den endgültigen Lauf ersetzt; nur die obigen Endläufe gelten für den jetzigen Stand. Keine Kernel-, Upload-, Personen-/Planmodul- oder Initializeränderung. Keine neue allgemeine G4-/Python-Gesamtabnahme, andere KI, Originalfreigabe oder Push.

Abschlusskontrolle: 111 Quell-/Skript-/Testdateien entsprechen dem nach den Endläufen eingefrorenen Stand. Von den 106 Vorgängerdateien änderten sich nur der Test-Runner und der optionale PDF-Generator. Alle 71 Rohdateien der drei zugehörigen G4-Archive stimmen weiterhin mit ihren Hashmanifesten überein. Privatdatenscan: 144 Dateien, 0 Funde. Originalfreigabe bleibt false, G5 offen.

## 18.11.2026 – C5-Schrittsteuerung und zusammenhängender C5-Testlauf, ausschließlich offline

Neu: `scripts/C5-Matrix.ps1` führt die sieben Eingabefälle plus frisch aufgelöste Kategoriezuordnung/-umbenennung als einzelne bestätigte Schritte. Neun Vorwärtsfälle und fünf eigene Rücknahmen; jede Anwendung und jedes Save bleiben separat. Kontrollierter Makroneustartvergleich verlangt eine ausdrücklich angegebene neue Sitzung. Kein Originalmodus, kein neuer Kern/Upload, keine Live-Bereitstellung und kein Live-Lauf.

Ein Befehl unter Windows PowerShell 5.1: `scripts/Test-Bridge.ps1 -C5Only -TestRoot <neuer-kurzer-Pfad>`. Der neue Schalter bündelt alle C5-Komponenten im vorhandenen Runner; der normale Gesamtlauf enthält die neuen Tests ebenfalls.

| C5-Teillauf | Prüfungen | Übersprungen | Exit | SHA256 des privaten Logs |
| --- | --- | --- | --- | --- |
| ASCII | 370 | 0 | 0 | `2b7d041ce6db4552d5e70d6d0a7c7da968fa03b662faf49407c240887fe3a070` |
| Umlaut | 370 | 0 | 0 | `f3fd659366fe43096901359ad1d58547d9704849b46cef14eed4381bcff7be5f` |

Je Lauf: drei Makrokompilierungen; 54 Workflow-, 47 Vorbereitungs-, 28 Archiv-, 11 Bedienclient-, 66 Sicherheits-, 41 Feld-, 53 Personen- und 67 SDK-Planprüfungen. Workflowendpunkte ausschließlich Fake-Dateiclients; echte SDK-Hosts flüchtig/isoliert. Synthetische Beobachtungen sind keine Web-Belege. Kein Citavi gestartet, keine Netzstörung oder Prozessbeendigung. Die unveränderten allgemeinen G4-/Python-Tests wurden nicht erneut ausgeführt; keine neue Zahl für den vollständigen Gesamtstand behauptet. Historische Ergebnisse folgen unverändert unten.

Neue Nachweise: Inspect ohne Anfrage/Dateianlage; expliziter Start/Manifesthash; Planfreigabe/Archivpflicht; Checkbox-Aus pausiert vor einem bislang nicht versandten Apply/Save; kein automatisches Speichern; keine doppelte Anwendung/Save; keine Wiederholung nach Unknown; vor Versand dauerhaft protokollierte Absicht; konstruierter Abbruchzustand ohne Prozesskill; Antwortdateien und Ledgerkette per SHA256; fehlende/veränderte Antwort, Paket-/Planmanipulation, fremde Sitzung/Key, dauerhafte Sperre und gefälschte Operation stoppen; frische Kategorie-IDs und alte Zuordnungen; fünf richtige Undo-Ursprünge; Web-Zeit erst nach Save, niemals zukünftig/automatisch; ausdrücklicher Neustartvergleich, Mismatch übernimmt keine neue Sitzung oder Baseline. Auch der Endzustand bleibt unreviewed/gatePassed=false/remoteVerified=false.

Vorlaufbefunde waren eingegrenzt: Der Testhelfer leitete zunächst Arrays als ein einzelnes Pipelineobjekt weiter und zählte Einzelobjekte unter PS5.1 falsch. Testhelfer auf normale Enumeration plus explizite Arrayzählung umgestellt; Produktionsschutz unverändert. Danach 44 Prüfungen grün; mit zusätzlichen Abbruch-/Antwortbeleg-, Save-Pause-, Neustart- und Original-/Operationsfällen 54. Die früheren Vorläufe sind keine Endläufe. Der Controller normalisiert erlaubte Aktionsnamen und vergleicht tatsächliche UTC-Beobachtungen mit dem UTC-Savezeitpunkt.

106 Quell-/Skript-/Testdateien am Endstand hashgeprüft. Kern, Upload, Personen-/Planmodule und Initializer unverändert gegenüber `f723991`. Privatdatenscan: 139 Dateien, 0 Funde. Kein neues Tag, Push oder KI-Review. G4 abgeschlossen mit Ausnahmen, nicht bestanden; G5 und Originalfreigabe offen. Als Nächstes den konkreten C5-Teststart vorbereiten; keine manuelle Prüfung jetzt.

## 18.11.2026 – C5-Matrixeingaben vorbereiten, ausschließlich offline

Neu: `scripts/Prepare-C5Matrix.ps1` erstellt aus vorhandenen gebundenen synthetischen Status-/Snapshotbelegen sieben Eingabevorschläge: sieben Skalarfelder gemeinsam, CitationKey getrennt, Personenname, Rollenreihenfolge, Personenmerge, Kategoriepfad und zuletzt PDF-Import. Fünf explizite Undo-Paare und offene Web-Prüfpunkte sind hinterlegt. Kein echter SDK-Plan, kein Live-Runner und keine Laufzeitbereitstellung. Kategorien zuordnen/umbenennen erfordern später frisch gelesene IDs; Neustartvergleich bleibt separat offen.

Gezielter zusammenhängender Windows-PowerShell-5.1-Lauf:
- `tests/C5MatrixPreparation.Tests.ps1 -TestDirectory <neu-ASCII>`: 47 Prüfungen.
- Derselbe Test in `<neu-Umlaut>`: 47 Prüfungen.
- `C5ArchiveProof.Tests.ps1`: 28 Prüfungen mit synthetischen ZIP-/SQLite-/Cachedateien.
- `C5PlanClient.Tests.ps1`: 11 Prüfungen, IPC/Archivinspektor hier gemockt.
- `scripts/Invoke-CoreTest.ps1 -Main C5PlanTests -Macro <bestehendes-unverändertes-synthetisches-Makro> -OutputDirectory <neu>`: 67 Prüfungen im isolierten SDK-Host.

**Summe: 200 Prüfungen, 0 übersprungen, Exit 0.** Log-SHA256: `3022eca8d35dcc991f529dda22b6419ee6421c2a2fb7a71e850a6941f73bb072`.

Der erste gezielte Vorlauf mit 45 Prüfungen war grün. Danach wurden fehlende/gesetzte dauerhafte Speichersperren als zwei zusätzliche Ablehnungsfälle aufgenommen; die endgültigen beiden Vorbereiterläufe enthalten je 47. Der Test-Vorbereiter ruft seinen vergifteten IPC-Stub nie auf. Keine Quellbelege werden verändert, existierende Ausgabepakete werden abgewiesen, fremde Sitzungen/Projekte, falsche Zählung, doppelte IDs/Rollen, geschützte oder nichtsynthetische Personen, DTD, PDF außerhalb des Importbereichs, falscher PDF-Header und über 25 MiB stoppen vor Ausgaben. Der PDF-Headernachweis ist ausdrücklich keine vollständige PDF-Validierung. Alle Fall-/Web-Ausgänge bleiben nicht durchgeführt; keine erfundenen Beobachtungszeitpunkte.

Kern, Upload-, Personen- und Planmodule sowie Initializer sind unverändert gegenüber `c5b95b9`. Daher gezielte Regressionen für die Vorbereitung und ihre vorhandenen Schnittstellen; keine unnötige Wiederholung der unveränderten gesamten G4-Simulation. Die vorherigen vollständigen Läufe mit jeweils 2066 Prüfungen beziehen sich auf den Stand vom 17.11.; für den erweiterten Gesamtlauf wird hier keine neue Gesamtzahl behauptet. Der neue Test ist bereits in `Test-Bridge.ps1` eingebunden.

G4 bleibt abgeschlossen mit dokumentierten Ausnahmen, nicht bestanden. G5 offen, Originalkonfiguration/Schreiben gesperrt. Keine neue Live-Aktion, andere KI oder Push. AP-C5 bleibt in Arbeit: Ausführungssteuerung, dynamische Kategorieeingaben und Matrix-Liveabnahme fehlen. Der folgende Protokollabschnitt dokumentiert die Voraussetzungen; keine Nutzerhandlung jetzt.

## 17.11.2026 – C5-Planstufe 10.0-test3, ausschließlich offline

Allgemeine Plan-/Abgleichbedienung mit tatsächlicher Archivprüfung implementiert, ausschließlich für bestätigte Cloud-Testprojekte. Keine neue Live-Laufzeit bereitgestellt. G4 bleibt abgeschlossen mit dokumentierten Ausnahmen, nicht bestanden; G5 offen. Keine Originalkonfiguration, kein rc1-Tag, kein Citavi-Start, keine Netz-/Prozessstörung, kein Push und keine andere KI.

Befehl: Windows PowerShell 5.1 `scripts/Test-Bridge.ps1 -TestRoot <neuer-kurzer-Pfad>`; getrennt in ASCII und Umlaut. SDK-Hosts flüchtig/isoliert, G4-Adapter-/Prozessaufrufe gemockt. Der reale Dispatcher und generierte Dateiclient sind offline enthalten.

| Gesamtlauf | Prüfungen | Übersprungen | Exit | SHA256 des privaten Logs |
| --- | --- | --- | --- | --- |
| ASCII | 2066 | 0 | 0 | `3f40bf208abf0740bf7ae5d820dad55c886c47ec7f2f59f17c8b5cc9a9feef96` |
| Umlaut | 2066 | 0 | 0 | `fe471ae59b0e4d52a076280e9fde6a9d93b6092f34068d34b502da17d6751732` |

Neu enthalten: 67 Plan-/Dispatcherprüfungen, 28 echte synthetische ZIP-/SQLite-/Cache-Archivfälle, 11 Bedienclientfälle, 5 zusätzliche Plan-Transportfälle. Weiter enthalten: 53 Personen-, 66 Sicherheits- und 41 Skalarprüfungen. Drei Makrokonfigurationsarten ohne unerreichbare-Codewarnung kompiliert. Python: Ran 136 tests, OK, 0 übersprungen. Privatdatenscan: 135 Dateien, 0 Funde (private Begriffsliste separat).

Nachgewiesen: frische Altwerte; genau ein gebundener nativer Unterauftrag; kein implizites Save; neuer separater Save genau einmal; altes/manipuliertes Archiv, falsche IDs, veralteter Snapshot und verbrauchter Plan vor Mutation abgewiesen; echte Checkbox zurückgesetzt; vollständiger gespeicherter Abgleich nach Neustart; Wiederherstellungsabweichung nicht automatisch übernommen; Savefehler verlangt Abgleich und verbraucht Ticket; Teilfehler bleibt ehrlich; Kategorie-Wurzel zählt zur Grenze 25; Archiv während Anwendung/Save gegen Schreiben gehalten; Undo verlangt gepinntes Ursprungsjournal; Rohbefehle umgehen den Plan nicht.

Der Vorlauf in der Sandbox brach in der bestehenden ClaimedTimeout-Prüfung bei Receive-Job mit Windows-Zugriff verweigert ab. Dieselbe unveränderte Prüfung außerhalb der Sandbox: 16 Prüfungen/Exit 0; danach beide vollständigen Läufe dort. Der Vorlauf ist kein Erfolg. Auch der erste Python-Sandboxaufruf hing ohne Testergebnis und wurde als eigener Toolaufruf abgebrochen; derselbe Satz von 136 Tests lief mit explizitem Test-TEMP außerhalb der Sandbox in 2,468 s grün. Kein Citavi-Prozess betroffen. Die anfängliche flüchtige SDK-Fixture materialisierte CustomField-Einstellungen erst beim zweiten Snapshot: Fixture vor dem ersten Export über öffentliche SDK-Deskriptoren initialisiert, strikten Snapshotvergleich nicht gelockert. Compiler-Vorläufe zählen nicht als Endläufe.

102 Quell-/Skript-/Testdateien am Endstand per Hashmanifest geprüft; Produktionsquellen während beider Endläufe unverändert. Das neue synthetische Transportmanifest erhielt vor seiner Ausführung im ASCII-Gesamtlauf das fehlende planProtocol=1; der isolierte Transportlauf bestand danach vollständig. Die Schutzprüfung wurde nicht geändert. Kern `c24dbc7e67cb52ba5cc48cf6b5b2848842400f2935a389ac0b1bc468226f7ece`; Upload `010a401f6b4c745901630925fb252050fb98bbd36d7e98f831e53af9f29c6ca7`; Personen `3800812db038597183d41459943fa75d0cee4c6983f477767e66de0310b1e4a4`; Pläne `b5e522dc39362811fad3b7aae55e0de62782e6f3a3cc967e9edac1ab1caa96bc`. Versionsmanifest: src/core-version.json.

Bewusste Grenzen: eine native Operation, vorerst ein Import pro Plan; Archivhelfer nur nichtleere Cloud-Testprojekte mit unterstütztem PDF-Locationgraph und geerbten 32-MiB-Grenzen. Beleg ist Bedienhürde, keine kryptografische Benutzeridentität; Makro prüft Hash/Bindung, nicht erneut SQLite. Kein vollständiger Metadatenvergleich Archiv gegen Snapshot behauptet: Titelidentität und PDF-Zuordnung werden geprüft. Alle Antworten remoteVerified=false. Weitere Matrixabnahme und C5-Schritte stehen aus; keine Originalfreigabe ableiten.

## 17.11.2026 – C5-Personenstufe 10.0-test2, ausschließlich offline

Die drei Personenbefehle und eigene sitzungsübergreifende Rücknahme sind implementiert. G4 bleibt **abgeschlossen mit dokumentierten Ausnahmen, nicht bestanden**. C5 ist nicht abgeschlossen: allgemeine Plan-/Abgleichbedienung, Sicherungsdurchsetzung und Matrix-Liveabnahme fehlen; kein Originalmodus, keine Originalkonfiguration und kein rc1-Tag. Keine Laufzeit ersetzt, kein Citavi-Start, kein Netz-/Prozessfehler, kein Push und keine andere KI.

Windows PowerShell5.1: `scripts/Test-Bridge.ps1 -TestRoot <neuer-kurzer-Pfad>`, separat in ASCII- und Umlautpfad. Bestehende und neue Tests gemeinsam ausgeführt; SDK-Projekte flüchtig, Einstellungen ausschließlich In-Memory mit abgefangener Null-Webstorefactory, G4-Prozess-/Adapteraufrufe gemockt.

| Gesamtlauf | Prüfungen | Übersprungen | Exit | SHA256 des privaten Logs |
| --- | --- | --- | --- | --- |
| ASCII | 1955 | 0 | 0 | `af82a8cddce9fa7442fe9598c9ce8c9db4a3a0f98c72d99bfc6440d41cdbca88` |
| Umlaut | 1955 | 0 | 0 | `724ed6cbfa76681f14954aaf914704c56a0967bbc6e0c4afc3b9171d0a1cbe9a` |

Enthalten:53Personenprüfungen,66Sicherheitsprüfungen,41Skalarprüfungen. Personenfälle: lesen/planen ohne Mutation; Unicode; vollständige Titelobergrenze einschließlich Reihen/Elternwerke; alle sechs direkten Rollen; geordnetes Ersetzen/Leeren; Merge mit Doppeltbelegung und Reihenherausgebern; keine Person löschen; alte/gefälschte Pläne; unerwartete Felder; verweigerte Checkbox/Guard; Teilfehler nach Name/Clear/Merge; fremde Änderung bleibt erhalten mit rollback-failed; exakte Rücknahme aus alter Sitzung; Fehlerantwort enthält Journal und Rücknahmestatus; kein implizites Save. Client zusätzlich: alle fünf neuen Operations-Payloads, UTF8/Entity-Erhalt, Planhash und Ursprungssitzung, fehlender Hash und ältere Protokollfähigkeit ohne Veröffentlichung.

Primärbefunde bei der Umsetzung: Das SDK besitzt sechs direkte Rollen, einschließlich Translators; die anfängliche strikte Schemaprüfung stoppte vor Mutation und wurde um diese reale Rolle ergänzt. Optionale SDK-Einstellungen fragen die Webstorefactory ab; bestehender Isolationshost fängt sie ab und liefert null. Die neue Testannahme „keine Lookup-Versuche“ wurde auf diesen vorhandenen Sicherheitsvertrag berichtigt; kein echter Webstore erstellt und keine Schutzprüfung entfernt. Normierungsbedürftige Namen werden bereits lesend abgewiesen, Sollwertprüfung bleibt exakt. Vorläufe/Kompilierdiagnosen zählen nicht als vollständige Endläufe.

Die neue Moduldatei wird ohne neue Laufzeitabhängigkeit in das Makro komponiert. Die 9.4-G4-Bauerprüfung bleibt unverändert streng; ihre historische Regression exportiert zusätzlich die exakten alten Initializer aus dem bestehenden Git-Objekt. Neue Befehle laufen nicht unbemerkt am alten Makro: peopleProtocol=1 ist Clientpflicht. Während der beiden Endläufe sind95Quell-/Test-/Skriptdateien unverändert geblieben.

Kern `cb5f38b2c9d95908d0fbd29b0c04aec55182339d4fba5d41e9e205ed536395a5`, Upload `010a401f6b4c745901630925fb252050fb98bbd36d7e98f831e53af9f29c6ca7`, Personenmodul `8fbcd5d15b16f9f135d2ca699c7f21954273500132a80ee635609de743b680ff`; Versionsmanifest `src/core-version.json`. Zusätzlich bestehende Pythonregressionen: Ran136tests,OK; keine übersprungen. Privatdatenscan mit privaten Begriffen separat0Funde.

Neue Fehlermatrix dokumentiert in PROTOKOLL.md; alle Matrix-Livefälle bleiben ausdrücklich ungestartet. Nächster C5-Schritt ist die allgemeine Plan-/Abgleichbedienung samt Grenzen und Sicherungsbeleg, weiterhin nur Testmodus. Keine Originalfreigabe ableiten.

## 17.11.2026 – C5 Schutz-/Skalarstufe 10.0-test1, nur offline

**G4 bleibt abgeschlossen mit dokumentierten Ausnahmen, nicht bestanden.** Kein Originalmodus, keine Originalkonfiguration oder Live-Abnahme. C5 nicht abgeschlossen; kein rc1-Tag. Bestehende Laufzeiten nicht ersetzt. Kein Push, keine andere KI gestartet.

Ausführung mit Windows PowerShell5.1: `scripts/Test-Bridge.ps1 -TestRoot <neuer-kurzer-ASCII-Pfad>` und separat mit `<neuer-kurzer-Umlautpfad>`. Beide vollständigen Läufe prüfen denselben nachfolgend gehashten Quellstand. Keine Netzwerkstörung, kein Citavi-Start/-Abbruch: SDK-Projekte flüchtig und isoliert, G4-Adapter-/Prozessaufrufe gemockt. Die historische G4-Bauerregression nutzt die exakten 9.4-Git-Objekte von0d2d716; zusätzlich wird nachgewiesen, dass der Bauer den neuen Kern ablehnt. Kein Austausch der alten Hashschutzprüfung.

| Offline-Lauf | Prüfungen | Übersprungen | Exit | SHA256 des privaten Logs |
| --- | --- | --- | --- | --- |
| ASCII | 1893 | 0 | 0 | `6da747678d3ab32daf1fc04249f8432cbc5009cb2b0a0448524e3909259d611a` |
| Umlaut | 1893 | 0 | 0 | `ec4d40fec185a3fdee1fd956b2eaf475bc415e4d151ba70ed49e58fba225f136` |

Zusätzlich: `python -m unittest discover -s tests -p 'test_*.py'`: **Ran136tests,OK**, keine übersprungen. Privatdatenscan mit privaten Begriffen separat:0Funde. Die absoluten Testpfade/Logs liegen ausschließlich im privaten Arbeitsbereich.

Neue Nachweise innerhalb der beiden Gesamtläufe: **64 C5-Sicherheitsprüfungen**, **41 E18-Feldprüfungen**, **343 G4-Controllerprüfungen**, **60 Uploadbausteinprüfungen**. Kompilierung aller drei Konfigurationsarten ohne unerreichbaren Code. Dauerhafte Sperren über Neustart/Laufzeitwechsel, verweigerter zweiter Save nach Fehler, Vergleich gegen unveränderten Plan statt automatischem Übernehmen, manipulierte/fehlende Belege, Leaf-Whitespace, tatsächliche SDK-Schlüsselnormalisierung samt Rücknahme und Wert/Modus-Undo geprüft. Kein erfolgreicher oder unbekannter Serverzustand daraus abgeleitet.

E18: statische Stilreferenzen und tatsächlicher SDK-Renderer lesend geprüft; acht zusätzliche Felder vom Nutzer bestätigt. Der deaktivierte globale Schlüssel-Schalter war der Grund des ersten SDK-Fixture-Fehlers. Jetzt Ablehnung vor Mutation, keine globale Einstellung ändern; im isolierten Testengine aktivieren. SDK-normalisierte Schlüsselwerte bleiben Fehler und werden zurückgenommen, der Sollwertvergleich bleibt exakt. Ein neuer Variablenname löste zunächst die unveränderte statische Prozessstart-Erkennung aus; Name korrigiert, Erkennung nicht gelockert. Frühere fehlgeschlagene Vorläufe werden nicht als Gesamtläufe gezählt.

Versionsbindung: `src/core-version.json`, Kern `66dc62dbbadcb2efedc3acbc7280fdfeb57842bc3ef5158935c9240586cb126d`, Upload `010a401f6b4c745901630925fb252050fb98bbd36d7e98f831e53af9f29c6ca7`. Abschließender Vergleich der93Test-/Skript-/Quelldateien gegen den eingefrorenen Prüfstand ohne Abweichung.

**Noch offen in C5:** Personenbefehle mit Journal/Undo und betroffenen Titeln, öffentliche Plan-/Abgleichbedienung und Grenzen/Sicherungsprüfung, weitere synthetische Fehlerfälle, ausdrücklich gestartete Matrix-Liveabnahme und später eigenständiges Review. Die Abgleich-API wird bisher nur im isolierten Testhost bedient; neuen Cloud-Schreibstand nicht live bereitstellen. Die Sperre schützt Brückenbefehle, repariert keine eigenständige Citavi-Wiederherstellung. Original bleibt gesperrt/G5 offen.

## 17.11.2026 – G4-Abschluss nach externem Review (Dokumentation)

Der Nutzer schließt G4 mit dokumentierten Ausnahmen, **nicht bestanden**. Review auf 0d2d716: eingefrorene Kern-/Upload-/Archivhashes und gezielte Suiten 78/22/43/26/341 laut unabhängigem Review reproduziert; dies ist keine neue durch Codex ausgeführte Suite. Fall4 bleibt Fehler,5 ohne formalen Pass,11 unknown; Fälle1/10/13/14 nur SDK belegt. Cleanup nur gleicher Prozess/SDK, kein Serverrest-Ausschluss. Originalfreigabe bleibt false. C5 nur offline an der Matrix; kein Push.

Dokumentationsprüfung: alle neu referenzierten Dateien vorhanden und SHA-256 berechnet; Originalflags false; G4 ungleich passed; alte Archivmanifeste werden unabhängig gegen ihre unveränderten Dateien geprüft. Keine Live-Ausführung.

# Teststand – Fallback 9.3 und Testentwicklung 9.4, 8. November 2026

> Aktueller Torstand, 9. November 2026: G1–G3 bestanden, G4/G5 offen.
> Keine Support-Anfrage; Support und 7-Tage-Sicherung sind kein belegter Rückweg.
> Einziger belegter Rückweg: Archiv -> lokale Kopie -> neues Cloud-Projekt,
> neue Titel-IDs und Word-Neuverknüpfung; spätere Änderungen gehen verloren.
> Vor jedem späteren Original-Schreiben: geprüftes Archiv höchstens 24 Stunden alt.
> Die datierten Einträge darunter sind Nachweise ihrer jeweiligen Zwischenstände.


Der unveränderte, live abgenommene Fallback-Kern unter Git-Tag `bruecke-9.3`:
`91f5fa964a05860ecc7139fdd4185cbd411db76cb787265a19eaaa7da30cc4b0`.
Die eigenständige Live-Abnahme AP-09 ist abgeschlossen (8. November 2026).
Status, Liste, Snapshot, eine Feldänderung mit Rücklesen,
Speichern, Undo und erneutem Speichern wurden im synthetischen lokalen Projekt
ausgeführt und anhand von Antworten/Journals geprüft. Der Nutzer bestätigt
den ursprünglichen Titel auch nach vollständigem Schließen und Neuöffnen.
Simulator, Kompilierung und echte Persistenz werden getrennt bewertet.

## Entwicklung 9.4 – Cloud-Testimport (AP-C2b)

### Vorgezogene Ablagebereinigung auf ausdrücklichen Nutzerwunsch

Die organisatorische Bereinigung wurde vor weiteren Live-Tests vorgezogen;
die noch offenen MCP- und Original-Freigabepakete werden damit nicht als
abgeschlossen behandelt. 9828 alte Dateien aus 15 klar abgegrenzten
Prototyp-/Reviewpfaden wurden lokal archiviert. Alle ZIP-Mitglieder wurden
gegen ihre SHA-256 geprüft, danach alle Quelldateien erneut abgeglichen.
Erst anschließend wurden die alten Verzeichnisbäume entfernt.
529906104 Ausgangsbytes liegen jetzt in einem ZIP mit 376114036 Bytes.
Archive und private Manifeste wurden nicht in Git aufgenommen.

1306 geschützte und aktuelle Dateien vor/nach der Aktion: **0 Änderungen**.
Aktuelle Laufzeitpfade wurden nicht verschoben. Die alten MCP-Prototypen
sind ausdrücklich stillgelegt, kein funktionsfähiger Ersatz wird behauptet.
Der unabhängige Subagent prüfte Pfade und aktuelle Einstiegslinks rein
lesend; ein fehlender Hinweis zur noch nicht eingerichteten lokalen
Wiederherstellungsbrücke wurde korrigiert.

Neuer rein lesender Ablageprüfer: **14 Tests**, vollständige Python-Suite
`Ran 112 tests in 1.217s`, `OK`, skipped=0 (98 bisherige plus 14 neue).
Ein erster eingeschränkter Lauf scheiterte am Sandbox-TEMP-Schreibzugriff;
mit eindeutigem temporärem Arbeitsverzeichnis und Ausführungsfreigabe
bestanden die Prüfungen. Die ersten Archivpfade überschritten Windows-
MAX_PATH; der Archivierer verwendete daraufhin die erweiterten Pfade,
ohne Quellnamen zu ändern. Keine Löschung vor vollständiger Verifikation.

Prüfung der tatsächlichen Ablage: **0 Probleme**, 41 tägliche Einstiege,
maximale Tiefe 2, `bridge-data` 65–74 Zeichen, keine toten lokalen Links.
826 unveränderte Brückenprüfungen bleiben dem vorherigen getesteten Stand
zugeordnet; aktueller Gesamtumfang mit 112 Python-Tests: **938**.
Keine neuen Live-Tests und keine neue Originalfreigabe durch das Aufräumen.

### Erstes reales Archiv und PDF-Neuschreibung (AP-C2 / E17)

Die anschließend vom Nutzer erstellte Archivkopie ist lesbar: neun
ZIP-Mitglieder, genau eine SQLite-Datei mit geprüftem Header und fünf PDF-
Dateien, CRCs aller Mitglieder korrekt. Datenbankintegrität und Titelzahl
werden damit noch nicht bestätigt; die Wiederherstellung bleibt offen.

Die fünf PDF-Bytehashes unterscheiden sich von den Uploadquellen. Dieser
Unterschied wurde nicht übergangen: Die Archiv-PDFs enthalten nun
`/FlateDecode`-komprimierte Inhaltsstreams und neue `/ID`-Dateikennungen,
während die Quellen beides nicht hatten. Jede Archivdatei wurde über den
Uploadbeleg und den Staging-Dateinamen ihrer konkreten Quelle zugeordnet.
Alle Seiten der fünf Testdateien stimmen in Text, MediaBox/CropBox/Rotation
und den pixelgenauen 144-dpi-Renderings überein; die gerenderten Seiten
wurden zusätzlich visuell geprüft. Es handelt sich um einfache einseitige
synthetische PDFs ohne Formularfelder oder Annotationen. Zwei Quellen sind
visuell identisch; ihre Zuordnung beruht deshalb zusätzlich auf den Belegen.

Prüfregel E17: Quellhash und Archiv-/Downloadhash getrennt erhalten. Eine
PDF-Neuschreibung darf nicht als Bytegleichheit ausgegeben werden; sie muss
für die betroffene Datei durch eine passende Inhaltsprüfung geklärt werden.
Die vorhandenen Hash-/Archivguards bleiben unverändert. Diese Stichprobe
beweist weder unveränderte beliebige PDF-Funktionen noch eine unabhängige
Server-Rücklese. Ob die Neuschreibung beim Upload oder beim späteren Export
geschieht, ist hier nicht getrennt nachgewiesen. `remoteVerified=false`.

### Cloud-Importfälle tatsächlich live bestanden (AP-C2b)

Am 8. November 2026 führte der Nutzer beide gebündelten Testhelfer im
separaten synthetischen Cloud-Projekt aus. Die gespeicherten Antworten,
Journale und Snapshots wurden anschließend gegengeprüft:

- Matrixbefüllung: 50 Titel, zehn Personen und passende Autorrollen,
  Jahres-/Notizwerte, drei Kapitelziele und 50 Zuordnungen; drei verifizierte
  SDK-PDF-Anhangsbelege, 51 ausdrückliche Save-Antworten und sauberer Endstatus.
- Importtest: fünf weitere Titel, zwei weitere PDF-Zuordnungen, sechs
  ausdrückliche Saves. Titel ohne/mit PDF, PDF an vorhandenem Titel mit
  `assertions-only`, Sammelwerk plus Beitrag und zurückgelesene Eltern-ID.
- Dublettensperre: exakt gebundener Preflightfehler, kein Importjournal,
  unabhängig erneut verglichene Geschäfts-Snapshots ohne Änderung.
  Danach eigener begründeter Neuanlageauftrag mit exakter Kandidaten-ID.

Endstand: 55 Titel und fünf SDK-PDF-Zuordnungen. Das ist ein echter
Cloud-SDK-Test, kein Simulator, aber weiterhin `remoteVerified=false`.
Die unabhängige Prüfung in Citavi Web, echte PDF-Inhalts-/Downloadprüfung,
Archiv-/Word-Wiederherstellung und Fehlermatrix stehen noch aus.
Die physische Anhangsanzahl im späteren Archiv ist gesondert zu messen.
Der Tag `bruecke-9.4` bezeichnet diesen Cloud-Testmodus; Fallback 9.3 und
Original-Schreibsperre bleiben erhalten. Keine Codeänderung für diese Abnahme;
die vorherigen 826 Brückenprüfungen und 98 Python-Tests gelten unverändert.

### Original ausschließlich lesend geprüft (AP-C1 / G1)

Am 8. November 2026 hat der Nutzer die Identität des Cloud-Originals und den
anschließenden gebündelten ReadOnly-Lauf bestätigt. Die privaten Belege
wurden gegengeprüft: vollständige Liste in vier Seiten, drei Feldstichproben,
zwei getrennte inhaltlich identische Snapshots und zwei saubere Statuswerte
mit `dirty=false`, `unsavedChangesCount=0` und ausgeschaltetem Schreiben.
Die bewusste Schreibprobe wurde vor Veröffentlichung abgewiesen. Elf
lesende Antworten, kein Schreibauftrag. Listengesamtdauer rund 1,39 s;
Snapshots jeweils rund 0,55 s, unter dem 20-s-Limit.

Die Laufzeit wurde aus dem bereits getesteten Commit `18b8872` ausschließlich
als `CloudReadOnly` erzeugt, zusätzlich kompiliert und mit 18 isolierten
Lesetestregressionen geprüft. Keine Projekt-ID, Titelinhalte oder privaten
Laufzeitdateien werden hier veröffentlicht. G1 ist damit bestanden;
`remoteVerified=false` bleibt richtig. Wiederherstellung, unabhängige
Server-Rücklese, Fehlermatrix und Original-Schreibfreigabe stehen weiter aus.

Die 9.4-Entwicklung ändert den aktuellen Kern aufgrund der ausdrücklichen
Freigabe für AP-C2b. Der Fallback-Tag und bestehende private Laufzeiten bleiben
unverändert. Der neue gemeinsame Importkern verwendet den in
`CloudAttachmentUpload.cs` umbenannten Uploadbaustein; dessen bisherige 55
Regressionen bestehen weiter. ReadOnly-Konfigurationen verweigern Schreiben
vor Veröffentlichung und im Makro; Testschreiben verlangt weiterhin den
exakten Präfix `CitaviBridgeTest-`, feste Projektbindung und Schreibfreigabe.

Neue direkte Prüfungen: 42 Shared-Core-Assertions mit flüchtigen isolierten
SDK-Projekten und eingespritztem Uploadbackend; sieben SDK-Prüfungen der 50
vorbereiteten Matrixdatensätze; 16 dateibasierte Prüfungen des lesenden
Auftragsprüfers. Fälle: gleiche Metadaten/Personen/Antwortformate lokal und
Cloud-Simulation, Elternwerk, Dublettenablehnung, bestehender Titel/Hash,
Fehler vor Upload mit Kompensation, Fehler nach Beginn ohne Löschung,
asynchrones Warten sowie Entzug der Freigabe während des Wartens. Keine
dieser Prüfungen führt einen echten Cloud-Upload aus.

Abschlussläufe im Umlaut-Quellbaum und in einer isolierten ASCII-Kopie: `Test-Bridge.ps1` jeweils Exit 0,
**617 eindeutige PASS-Assertions** im ersten Importstand, keine ausgelassenen. Alle 80 Quelldateien
wurden vor dem Test bytegleich kopiert; danach unterscheiden sich nur die
bewusst aktualisierten drei Dokumentationsdateien, kein getesteter Code.
Die Python-Suite besteht zusätzlich `Ran 98 tests in 0.991s`, `OK`, keine
ausgelassen. Diese Zahlen sind keine Server- oder Live-Abnahme.

### Gebündelte Live-Vorbereitung (erster Stand)

Der anschließende Stand ergänzt 18 Dateisimulator-Prüfungen für den
vollständigen ReadOnly-Lesetest, 18 für die einmalige 50-Titel-Befüllung und
28 XML-/ZIP-Prüfungen für Metadaten-/Anhangsvergleiche. Die bestehende
Unabhängigkeitsprüfung kontrolliert auch die neu verteilten Helfer.

`powershell.exe -NoProfile -File scripts\Test-Bridge.ps1 -TestRoot <neuer kurzer Ordner>`
besteht sowohl im Umlaut-Quellbaum als auch in einer isolierten ASCII-Kopie
mit **681 PASS, 681 eindeutig, Exit 0**, keine ausgelassenen Prüffälle.
Alle 86 Dateien der ASCII-Kopie wurden vor Ausführung hashgleich geprüft;
nachdem der Testcode feststand, wurden nur die Ergebnisdokumente ergänzt.
Python: `python -B -m unittest discover -s tests -p test_*.py` →
`Ran 98 tests in 0.997s`, `OK`, skipped=0. Zusammen **779** je Kombination;
ASCII-/Umlautwiederholungen werden nicht doppelt als neue Fälle gezählt.
Privatscan: 86 Dateien, 0 Treffer. Das zusätzliche private
Matrix-Identitätsmakro kompiliert ohne Warnung, wurde nicht ausgeführt.

Die Helfer starten keine Apps. Der Befüllungstest verwendet einen
Dateisimulator, keine Cloud. Snapshotvergleiche verwenden synthetische XML-
und ZIP-Eingaben; sie beweisen keine tatsächliche Wiederherstellung oder
Word-Neuverknüpfung. Cloud-/Server-/Fehlerabnahme und Originaltore bleiben offen.

### Gebündelte Importabnahme (vorheriger Stand)

Der anschließende Importtesthelfer ergänzt **37 eindeutige
Dateisimulator-Prüfungen**. Ein getrennt arbeitender Subagent erstellte die
ersten 32 Prüfungen und las den Helper gegen den tatsächlichen Importvertrag.
Beim Gegenlesen wurde der Zugriff auf das XML-error-Kindelement korrigiert.
Nach vollständiger Prüfung durch den Hauptagenten kamen fünf Fälle für
Metadatenaktion, Anhangs-Hash, Location-ID und SDK-Anhangsbestätigung hinzu.
Die Vorläufe werden nicht zu den 37 Gesamtfällen addiert.

Abgedeckt: neue Titel ohne/mit PDF, PDF am vorhandenen Titel ohne Feldänderung,
Sammelwerk/Beitrag und Eltern-ID-Rücklese, exakt gebundene Dublettenablehnung
mit unverändertem Snapshot sowie begründete Bestätigung exakt des Kandidaten.
Unbekannter Upload, falsche Bindung/Antwort, fehlender oder beschädigter
Anhangsbeleg, falsches Elternwerk und geänderte Snapshots stoppen ohne Retry.
Es werden keine echten Cloud-Importe oder SDK-Aufrufe ausgeführt.

`powershell.exe -NoProfile -File scripts\Test-Bridge.ps1 -TestRoot <neuer kurzer Ordner>`
ergibt im Umlaut-Quellbaum und in der isolierten ASCII-Kopie jeweils
**718 PASS, 718 eindeutig, Exit 0**, keine ausgelassenen Fälle.
Die 88 Quelldateien der Kopie wurden vor dem Lauf bytegleich geprüft.
Nach den Läufen wurden ausschließlich Ergebnisdokumente ergänzt.
Python: `Ran 98 tests in 0.961s`, `OK`, skipped=0.
Zusammen **816 Prüfungen** je Kombination; kein Live-/Servernachweis.
Privatscan: 88 Dateien, 0 Treffer. Der Kern ist gegenüber dem vorherigen
9.4-Technikstand unverändert; Fallback-Tag und vorhandene Laufzeiten bleiben
erhalten. Der neue Helper ist ausschließlich für bestätigte Cloud-Testschreib-
Laufzeiten vorgesehen, nicht für Originaldaten.

### Word-Rückweg und korrigierte Wiederherstellungsnachweise (vorheriger Stand)

Ein weiterer, ausschließlich lesender Word-Helfer ergänzt **48 synthetische
DOCX-/XML-Prüfungen**: Projektbindung über Property8, Citavi-Feldpayloads,
Zitatfolge und Identität, JSON-Verweise/Zyklen, Revisions-/Dokumentteile,
Cachekonflikte einschließlich 0/false und DOI-/ISBN-Schreibweisen,
Größen-/DTD-/ZIP-Sperren sowie unveränderte Eingabehashes. Word wird nicht
gestartet, gerenderte Nachweise und Serverstand bleiben ausdrücklich ungeprüft.

Ein getrenntes lesendes Gegenreview belegte drei falsch positive
Testnachweise: Matrix-Erfolg ohne PDF-Belege, drei Schlüssel mit nur einem
Kapitelziel und vertauschte PDF-Inhalte trotz gleicher Byte-Multimenge.
Die Fälle wurden vor der Korrektur mit den alten Helfern reproduziert.
Die Nacharbeit entfernt keine Schutzprüfung und ändert den Brückenkern nicht:

- Matrixtests jetzt **36 statt 18**: echte SDK-PDF-Belege und Hash/Location-ID,
  Metadatenaktion, exakte Jahres-/Notizwerte, Autorenidentitäten/-rollen,
  drei unterschiedliche Kapitelpfade/-IDs mit Namen und genau eine Zuordnung.
- Archivvergleich jetzt **32 statt 28**: zusätzlich Hash/Länge je relativem
  Anhangspfad. Vertauschungen oder Umbenennungen bleiben Abweichungen.
  `titleAttachmentMappingVerified=false` und `restorationVerified=false`
  verhindern, dass Bytegleichheit als vollständiger Rückweg ausgegeben wird.
- Vier zusätzliche Tests mit flüchtigem SDK prüfen das tatsächliche
  XML-Exportformat. Der Export enthält trotz drei typisierter Anhangsobjekte
  keine Locations-Gruppe; er beweist die Titel-PDF-Zuordnung daher nicht.

Vollständige Windows-PowerShell-5.1-Läufe im Umlaut-Quellbaum und in der
isolierten, zuvor für **90 Dateien** hashgleich geprüften ASCII-Kopie:
**792 PASS, 792 eindeutig, Exit 0**, keine ausgelassenen Fälle.
Python: `Ran 98 tests in 1.112s`, `OK`, skipped=0. Zusammen **890** je
Prüfkombination; Vorläufe und Pfadwiederholung nicht doppelt gezählt.
Privatscan: 90 Dateien, 0 Treffer. Unveränderter Kern und Fallback-Tag;
keine neuen Live-Import-/Wiederherstellungs- oder Serverbelege.

### Eingaben für unabhängige Server-Rücklese (aktuell)

Ein nur lesender Testhelfer ergänzt **34 Dateisimulator-Prüfungen**. Er darf
nur `status` und `snapshot` veröffentlichen und erzeugt anschließend drei
Feldänderungsdatensätze, drei Kategorieumbenennungen und die Erwartungen für
die manuelle PDF-/Web-/Neustartkontrolle. Er sendet keine dieser Änderungen.
Alle unabhängigen Bestätigungen bleiben falsch oder leer; `remoteVerified`
bleibt false. Es gibt keine Original-Konfiguration und keine G3-Freigabe.

Abgedeckt: Projekt-/Sitzungs-/Key-Bindung, 50/55-Titel-Prüfpunkte,
Input-/Outputhashes, drei unterschiedliche PDF-/Kapitelidentitäten,
Umlaut-/Leerzeichen-/Apostrophpfade, unveränderte Eingaben, Stopp bei
Dirty-/Scope-/Metadaten-/Hash-/Pfadabweichungen und keine automatische
Wiederholung veröffentlichter Leseaufträge.

Vollständiger Windows-PowerShell-5.1-Lauf im Umlaut-Quellbaum:
**826 PASS, 826 eindeutig, Exit 0**, keine ausgelassenen Fälle.
Isolierte ASCII-Kopie aller 92 Dateien vor Ausführung bytegleich:
34 neue Vorbereitungsprüfungen plus 25 Unabhängigkeitsprüfungen,
**59 PASS, 59 eindeutig, Exit 0**. Diese Teilwiederholung wird nicht als
zusätzliche neue Testanzahl addiert; die unveränderten Kern-/SDK-Suiten
hatten zuvor vollständig mit 792 Fällen in beiden Pfadvarianten bestanden.
Python unverändert: zuletzt 98 Tests in 1.112s, OK, skipped=0.
Aktueller Gesamtumfang **924** inklusive dieser 98 Python-Tests.
Privatscan 92 Dateien/0 Treffer. Keine neue Live- oder Serverabnahme.

Der Dateiclient-Test prüft außerdem die einmalige Veröffentlichung eines
gültigen Imports im bestätigten Testmodus. Eine neue Simulatorregression
verhindert, dass nach einem ungültigen XML-Eingang ein altes Dokument unter
einer neuen Dateikennung weiterverarbeitet wird. Das wurde nach einem Timeout
im Testsimulator ergänzt; kein echter Citavi-Auftrag war betroffen.

Kompilierung lokal/CloudReadOnly/CloudTestWrites ohne CS0162/CS0429. Die
unveränderliche Moduskonfiguration wird als `static readonly` ausgewertet,
damit lokale Makros keine unerreichbaren Ausdrücke erhalten. Die feste
Projekt-/Namens-/Rechtesperre bleibt wirksam. Reale Cloud-, Server-,
Wiederherstellungs- und Word-Abnahmen stehen weiterhin aus. Kein Tag
`bruecke-9.4` und keine Original-Konfiguration werden daraus abgeleitet.

## Unabhängige Wiederherstellungsvorbereitung (AP-C2)

Der vollständige PowerShell-/C#-Lauf besteht nach Integration der Archiv- und
Matrixprüfungen **550 eindeutige Assertions**, Exit 0 (511 bestehende + 24
Archivprüfungen + 15 Matrixprüfungen). Beide Testskripte sind Teil von
`Test-Bridge.ps1` und laufen ohne Benutzerklicks. Die 98 Python-Methoden aus
AP-04 sind unverändert und wurden hierfür nicht erneut ausgeführt.

Archivtests verwenden ausschließlich selbst erzeugte synthetische ZIPs:
eine SQLite-Kopf-Fixture, drei Anhangseinträge, Hash-/CRC-Prüfung, beschädigte
CRC und abgeschnittene Daten, falscher Dateikopf, fehlende/mehrere Datenbanken,
Pfadtraversal/absolute Pfade/Windows-Namenskollisionen, Symlink,
Verschlüsselungs-/ZIP64-Marker und Größen-/Anzahl-/Kompressionsgrenzen.
Die Eingabebytes bleiben unverändert, nichts wird entpackt oder als Datenbank
geöffnet. Die SQLite-Fixture ist bewusst keine echte Datenbank.

Matrixtests prüfen 50 eindeutige Titel mit Notizen, zehn synthetische Personen,
drei PDF-Inputs mit korrekten Kopien/Hashes, Kategorienpläne, Unicode-Pfade
und Ablehnung ungültiger/doppelter/zu großer Quellen vor Ausgabeerzeugung.
Dies belegt nur die vorbereiteten Importdateien, keinen Cloud-Import oder
echte Word-Zitate. Originalidentität, Archiv-Rückweg und Server-Rücklese
bleiben bis zum vom Nutzer gewünschten gebündelten Live-Test offen.

## Vorbereitung Original-Identität (AP-C1)

Die separate Vorlage `src/CloudIdentityInspection.cs.in` wurde unter Windows
PowerShell 5.1 gegen das installierte Citavi-SDK kompiliert, ohne sie auszuführen.
`tests/IdentityInspection.Tests.ps1` ergänzt 15 statische Vertragsprüfungen und
eine Kompilierungsprüfung, einschließlich Unicode/Anführungszeichen und
platzhalterähnlichen Namensdaten. Der vollständige `Test-Bridge.ps1`-Lauf
endet mit Exit 0, **511 eindeutigen PASS-Assertions** (495 bestehende + 16 neue).
Eine schreibfähige Originalkonfiguration wurde nicht erzeugt; kein echter
Identitätsbeleg ist damit vorweggenommen. G1 bleibt bis zur Nutzerbestätigung
und zum vollständigen lesenden Lauf offen. Die 98 Python-Methoden aus AP-04
sind unverändert und wurden in diesem Vorbereitungslauf nicht wiederholt.

Der Privatscan meldet nach den Änderungen 72 Dateien und 0 Treffer. Die
anfängliche Meldung zu einem generischen Benutzerpfad-Muster im Regressionstest
wurde durch eine semantisch gleiche Regex-Schreibweise beseitigt; die geprüften
Schutzbedingungen und der Scanner wurden nicht abgeschwächt. Anschließend
bestanden die 16 Identitätsprüfungen erneut. Statische Assertions beweisen
keine SDK-Laufzeiteigenschaften und ersetzen die Original-Leseprüfung nicht.

## Prüfung nach Archivbereinigung (AP-04)

Nach Entfernung der ausdrücklich freigegebenen technischen Altbestände am
8. November 2026 erneut geprüft: `Test-Bridge.ps1` Exit 0, 495 eindeutige
PASS-Assertions; Python `Ran 98 tests in 0.934s`, `OK`, keine ausgelassen.
Der SHA-256-Vergleich aller 628 geschützten lokalen Dateien vor/nach der
Bereinigung ergibt 0 Abweichungen. Private Pfade und Hashlisten bleiben lokal.
Der Kern ist unverändert. Die täglichen Nutzerdateien liegen höchstens zwei
Ordner unter der privaten Arbeitswurzel; gebundene Laufzeiten wurden nicht
verschoben. Noch gekoppelte Altverbindungen bleiben bis zu ihrer Ablösung.

Die getrennte MCP-Suite bestand ebenfalls erneut: `Ran 205 tests in 50.352s`,
`OK`, keine ausgelassen. Desktop: 19 Methoden, 18 bestanden und eine wegen
fehlender Windows-Symlinkrechte ausgelassen. Node: 3/3 bestanden.
Dies sind Simulator-/Paketprüfungen, keine neue Claude-App-Live-Abnahme.

## Gefundener Fehler im Kategorientest

Der erste Live-Kategorienlauf wurde vor der Zuordnung abgewiesen:
Das vorbereitete Beispiel übernahm die Semikolon-getrennten Kategorie-IDs
aus `ReferenceCategories/OnetoN` unverändert als `expectedCategories`.
Das Auftragsformat verlangt dort Kommas. Der Titel blieb unverändert;
der zuvor erfolgreich erzeugte Kategorienpfad besteht bereits. Der Ablauf
ist mehrstufig und hat keine übergreifende Transaktion.

`examples/Kategorientest.ps1` wandelt das Snapshot-Format jetzt ausdrücklich
um. Sieben Regressionen in `tests/CategorySnapshot.Tests.ps1` prüfen mehrere,
einzelne, fehlende, leere und fremde Verknüpfungen, einen abschließenden
Trenner sowie mehrdeutige Zeilen. Der ursprüngliche Fehler ist mit der alten
Funktionsfassung reproduziert; die korrigierte Fassung besteht 7/7 unter
Windows PowerShell 5.1. Der vollständige anschließende `Test-Bridge.ps1`-Lauf
endet mit Exit 0 und 495 eindeutigen PASS-Assertions (zuvor 488).
Die 98 Python-Tests aus AP-08 sind durch diese PowerShell-Korrektur unverändert;
sie wurden in diesem Korrekturlauf nicht erneut ausgeführt.
Der Kern und seine Altwertprüfung bleiben unverändert.
Der korrigierte Kategorienlauf ist anschließend live bestanden: Der vorhandene
Pfad wurde ohne Dubletten wiederverwendet (`created=0`), genau eine Zuordnung
ergänzt (`linksAdded=1`, `verified=true`), bisherige Kategorien erhalten,
gespeichert und im neuen Snapshot bei unverändert vier Titeln geprüft.
Es wurden neue Aufträge mit frischen Altwerten verwendet.

## Automatische Prüfungen

| Stand und Quellpfad | Eindeutige C#/PowerShell-Assertions | Python-Methoden | Gesamt je Lauf | Ausgelassen |
| --- | ---: | ---: | ---: | ---: |
| Ausgangsstand AP-05, ASCII | 390 | 98 | 488 | 0 |
| Ausgangsstand AP-05, Umlaut | 390 | 98 | 488 | 0 |
| Aktuelle Bedienung AP-07, Umlaut | 463 | 98 | 561 | 0 |
| Unabhängigkeit AP-08, isolierte ASCII-Kopie | 488 | 98 | 586 | 0 |
| AP-09-Korrektur, Umlaut | 495 | nicht erneut ausgeführt | 495 | 0 |

AP-05: beide `Test-Bridge.ps1`-Läufe Exit 0, je 390 PASS-Zeilen mit 390
unterschiedlichen Bezeichnungen. Python ASCII: `Ran 98 tests in 1.310s`,
Umlaut: `Ran 98 tests in 1.175s`, jeweils `OK`. Alle 63 Dateien der ASCII-
Testkopie vor/nach dem Lauf SHA-gleich zur damaligen Quelle. Wiederholungen
werden nicht als verschiedene Prüfungen addiert.

AP-07: `Test-Bridge.ps1` Exit 0, 463 PASS-Zeilen und 463 unterschiedliche
Bezeichnungen. Python `Ran 98 tests in 1.061s`, `OK`, keine ausgelassenen Tests.
Die 73 zusätzlichen Assertions sind 52 Kurzbefehl-Prüfungen und 21 Prüfungen
für den vorbereiteten Feldtest. Diese verwenden isolierte Dateisystem-
Fixtures und Client-Stubs, keine echten Citavi-Projekte oder Cloud-Aufträge.

AP-08: Die vollständige Brückensuite lief aus einer separaten Kopie aller
68 Quelldateien ohne MCP-Repository: Exit 0, 488 eindeutige PASS-Zeilen.
25 neue Assertions prüfen die eigenständige Erzeugung lokaler,
CloudReadOnly- und Cloud-Testschreib-Konfigurationen, PowerShell-5.1-Syntax,
feste Befehlsabhängigkeiten und fehlende Verweise auf MCP, Python, uv oder
den Quellbaum, einschließlich Base64-Konfigurationen. Dabei werden weder
Makros noch erzeugte Clients ausgeführt. Die 98 optionalen Python-Tests
liefen mit `python -S -B -m unittest discover -s .\tests -p 'test_*.py'`
in 0.838s, `OK`, ohne Sitepakete; beide MCP-Module waren nicht importierbar.
Der zunächst eingeschränkte Python-Lauf blieb ohne Ausgabe; die belegten
Zahlen stammen aus dem anschließend freigegebenen Lauf. Das ersetzt keine
Live-Abnahme in Citavi.

Die frühere Zahl 481 bestand aus 390 Assertions und 91 Python-Methoden.
Seit AP-01 kommen sieben Privatscan-Regressionen hinzu; die ursprünglichen
91 Analysefälle bleiben erhalten.

## Was geprüft wird

- Kompilierung lokal, CloudReadOnly und expliziter Cloud-Testschreibmodus,
  ohne Warnung über unerreichbaren Code.
- Flüchtige SDK-Projekte mit In-Memory-Settings, synthetischer Speicher-
  Callback im Dispatcherhost, Dateiprotokoll-/Sperrtests und sichere Fehlerfälle.
- Felder/Altwerte, UTF8/UTF16-Kodierung, lokale Importe/PDF-Prüfungen,
  Kategorien, Journale, Kompensation, Save-Evidenz und getrennte Cloud-Policy.
- Kurzbefehl: explizite Identitätsbindung, geschlossene/tote/veraltete
  Sitzungen, wiederverwendete PID, DTD, widersprüchliche Manifeste,
  Argumenterhalt und Restore-Routing. Ablehnung ohne Client-/Request-Marker.
- Initialisierung: alle generierten Dateien vorab auf Konflikte prüfen;
  Feldtest nur für Name Synthetic und Dateiname Synthetic.ctv6, nie für Cloud.
- Vorbereiteter Feldtest: ausdrückliche Bestätigung, richtiger lokaler
  Projektname, aktivierte Checkbox, sauberer Ausgangszustand, frischer Altwert,
  einteiliges UTF8-JSON-Array, Rücklesen, Speichern, Undo und Rücklesen.
  Fehler/unknown führen nicht zu Wiederholungen oder automatischem Fehler-Undo.

## Eigenständige Laufzeiten und Reproduktion

Drei Konfigurationen wurden außerhalb des Repositorys erzeugt und separat
kompiliert (AP-06): synthetische lokale Testdatei, lokale Kopie, CloudReadOnly.
3/3 Makros PASS, keine Warnung über unerreichbaren Code; bridge-data-Längen
71/65/70, alle unter 130 UTF-16-Codeeinheiten. Wortsuche im erzeugten Makro
und Dateiclient: keine Abhängigkeit zu MCP, Python oder uv. Private Identitäten
stehen ausschließlich in Laufzeitdateien. Nichts in Citavi gestartet.

Aus dem Repository, mit kurzer beschreibbarer TEMP/TMP-Wurzel:

```powershell
$testRoot = Join-Path $env:TEMP ('Citavi-' + [guid]::NewGuid().ToString('N').Substring(0,6))
powershell.exe -NoProfile -File .\scripts\Test-Bridge.ps1 -TestRoot $testRoot
python -B -m unittest discover -s .\tests -p 'test_*.py'
python -B .\tools\pruefe_privatdaten.py
```

Windows PowerShell 5.1, Citavi-SDK 7.4.1.3, Python 3.12.14. Python ist nur
für die optionalen Analyse-/Privatscan-Tests nötig, nicht für den Dateiclient.
Keine Cloud-Projekt-API-Aufrufe werden aus diesen Simulatoren behauptet;
ein vollständiger OS-Netzwerkmitschnitt wurde nicht durchgeführt.

## Live-Abnahme und verbleibende Grenzen

Der Nutzer führte die Pflichtschritte am synthetischen lokalen Projekt aus:
Status/Liste/Feld/Snapshot, ein Feld ändern und zurücklesen, speichern,
Undo, nochmals speichern und zurücklesen. Die gespeicherten Antworten und
beide Feldjournale bestätigen jeweils genau eine geprüfte Änderung.
Nach vollständigem Citavi-Neustart bestätigte der Nutzer den ursprünglichen
Titel und vier Titel insgesamt. Kategorienprüfung siehe oben. Modales
Sperrverhalten und wieder freie Bedienung nach Schließen wurden bestätigt.

Am Cloud-Testprojekt sind Status, Liste, Title-Feld und Snapshot als vier
erfolgreiche Antworten derselben gebundenen Sitzung belegt. Der Snapshot
enthält einen Titel. `writes=False`; `save` wurde durch den Client abgewiesen,
bevor ein Schreibauftrag entstand. Im Sitzungsordner liegen genau die vier
lesenden Aufträge. Keine Cloud-Änderung wurde ausgeführt.

Der optionale neue PDF-Import und die optionale vollständige lokale
Arbeitskopie wurden bei dieser Abnahme nicht ausgeführt. Die automatischen
Importprüfungen sind davon getrennt zu betrachten.
Cloud-Ergebnisse bleiben SDK-Cachebeobachtungen (`remoteVerified=false`).
Unabhängige Server-Rücklese, Cloud-PDF-Integration, vollständige
Wiederherstellung und Original-Schreibfreigabe sind weiterhin offen.
Der Tag `bruecke-9.3` bezeichnet den Fallback, keine Original-Schreibfreigabe.

## Word-Projektbindung: belegter Parserfehler
Die echte synthetische Word-Testdatei speichert die Cloud-Bindung als CloudProjectKey=<key>; ProjectName=<name>. Der reine Key-Parser wurde um dieses vollstaendig begrenzte Format erweitert. WordRecovery.Tests.ps1: 56 Pruefungen bestanden (bisher 48, acht neue Faelle). Falsche Keys, doppelte Keys, Praefixe, Zusatzfelder, leere Namen, Zeilenumbrueche und ungueltige Key-Schreibweise bleiben gesperrt. Gespeicherte Testdatei: drei aufgeloeste Zitate, Projektbindung passt, keine Identitaetskonflikte. Dies belegt nur den Ausgangsstand; kein Wiederherstellungs-, Darstellungs- oder Servernachweis. Brueckenkern unveraendert.

## Wiederherstellungsprobe: aktueller Stand vom 8. November 2026

Die folgenden Beobachtungen stammen aus einer synthetischen Testmatrix; das Originalprojekt wurde nicht beschrieben.

| Schritt | Belegter Stand |
| --- | --- |
| Ausgangsbestand | 55 Titel, fünf PDF-Verknüpfungen; Archiv lesbar und SHA-256 geprüft |
| Word-Ausgangsdatei | Drei aufgelöste Zitate und passende Cloud-Bindung; noch keine Neuverknüpfung |
| Kontrollierte Schadenssimulation | Drei CustomField2-Werte und drei Kategorienamen geändert; SDK-Speichern bestätigt, danach sauber |
| Snapshot der Simulation | Genau drei Titelobjekte und drei Kategorieobjekte geändert; keine Titel-ID hinzugefügt oder entfernt |
| Archiv lokal geöffnet | 55 Titel, alle ursprünglichen Titel-IDs erhalten; fünf lokale PDFs eindeutig den Archivmitgliedern zugeordnet und bytegleich |
| Lokale Metadatenunterschiede | CreatedBy/ModifiedBy, fünf ModifiedOn-Werte, fünf Address-Werte, LastChangeTime und AttachmentsFolderPath weichen ab; Reihenfolge von OnetoN-Einträgen variiert, Wertebestand gleich. Strenger Vergleich bleibt metadataEqual=false; keine Prüfungen abgeschwächt |
| Lokale Kopie wieder in Cloud kopiert | Neues Cloud-Testprojekt geöffnet; andere Cloud-ID, 55 Titel, fünf Location-Objekte, Schreibzugriff über Prüfbrücke gesperrt |
| Titel-IDs nach Cloud-Kopie | 0 von 55 ursprünglichen Titel-IDs erhalten; alle 55 Titeltexte stimmen als Multimenge exakt überein |

Wichtig: Gleiche Titeltexte und fünf Location-Objekte beweisen noch keine vollständige Wiederherstellung. Die semantische Zuordnung der neuen IDs, Personenrollen, Kategorien, Beziehungen und PDFs sowie deren tatsächliche Abrufbarkeit müssen noch geprüft werden. Word muss mit dem neuen Cloud-Projekt verknüpft werden; alte IDs dürfen nicht unverändert weiterverwendet werden. Kein automatischer Titeltext-Abgleich als Identitätsnachweis.

Cloud-Beobachtungen gelten weiterhin nur für den SDK-Cache (`remoteVerified=false`). Die unabhängige Serverprüfung, vollständige Wiederherstellungsabnahme G2, Fehlermatrix, Originalmodus, unabhängiges Review und Originalfreigabe bleiben offen. Der abgeschlossene Fallback ist unverändert; die neue Claude-App-MCP-Fassung ist noch nicht begonnen.
## Semantischer Restore-Abgleich und Word-Rückweg (9. November 2026)

`scripts/compare_restore.py` liest zwei Citavi-Snapshots ohne Brücken- oder Projektzugriff. Es verlangt eindeutige erhaltene StaticIDs für Werke/Kategorien, eindeutige Personenidentitäten und vollständige Feldprüfung. Mehrdeutige, fehlende oder unbekannte Strukturen blockieren den Abgleich. Personenrollen, Kategoriehierarchie/-zuordnungen und Elternwerk-Beziehungen werden nach ID-Übersetzung verglichen; die Reihenfolge innerhalb einer Beziehungszeile bleibt verbindlich. Auditfelder, PDF-Adressen und Projekteinstellungen werden separat ausgewiesen, niemals als unveränderte Rohdaten dargestellt.

Synthetischer Livebestand: 55/55 Werke, 10/10 Personen, 5/5 Kategorien und 5/5 PDF-Zuordnungen eindeutig abgebildet; keine fachlichen Feldabweichungen. Beziehungen stimmen überein: 3 Hierarchiezeilen, 50 Autorenzeilen, 50 Kapitelzuordnungen, 1 Elternwerk-Zeile. Alle vier Arten von Objekt-IDs wurden in der neuen Cloudkopie ersetzt. Kein Titeltext-Fallback.

Fünf lokale Archiv-PDFs und zugeordnete neue SDK-Cache-PDFs verglichen: fünf Byteabweichungen, aber gleiche Seitenzahlen, Texte, Geometrie und 144-dpi-Pixelbilder. Diese PDFs enthalten keine interaktiven Funktionen. Der Vergleich belegt weder unabhängige Serverdaten noch Word-Neuverknüpfung.

`scripts/Word-Rueckweg-pruefen.ps1 -IdentityMapFile <Abgleich.json>` akzeptiert neue Referenz-IDs ausschließlich mit explizitem vollständigem Abgleich, exakten SHA-256-Bindungen beider Snapshots und unabhängig erneut geprüften global eindeutigen kanonischen StaticIDs. Ohne diesen Parameter bleiben neue IDs abgewiesen. Zitierreihenfolge und bibliografische Identitätsfelder werden weiter geprüft. Ein positives technisches Ergebnis ersetzt keine sichtbare Word-Abnahme. Alte Journale, undo- und Feld-/Kategorie-/Importpläne werden nicht umgeschrieben oder für das neue Projekt freigegeben.

Neue Regressionen: 24 Python-Prüfungen für den semantischen Abgleich; WordRecovery.Tests.ps1 insgesamt 68 Prüfungen (bisher 56, zwölf neue ID-Abgleichfälle). Das Gegenreview fand und veranlasste vor Abschluss drei behobene Prüflücken: leere Snapshots, ignorierte Strukturattribute und GUID-Aliasse. Die PowerShell-5.1-Besonderheit bei JSON-Einzelelementarrays wurde ebenfalls behoben; keine Schutzprüfung entfernt.

### AP-C3: interaktiver PDF-Erhaltungsfall – vorbereitet, nicht live bestanden

`scripts/make_pdf_preservation_fixture.py` erzeugt reproduzierbar eine synthetische Zwei-Seiten-PDF mit Text-/Highlight-Anmerkungen, ausgefülltem Pflicht-Textfeld, angekreuztem Pflicht-Kontrollkästchen und drei hierarchischen Lesezeichen. Feldbaum, Widgets und Appearances werden gemeinsam geprüft. `scripts/inspect_pdf_features.py` vergleicht Funktionssignaturen; Bytegleichheit wird separat ausgewiesen. Für die unabhängige Web-/Download- und Funktionsprüfung ist weiter ein echter Testlauf erforderlich.

Diese optionalen Diagnosehelfer benötigen pypdf/reportlab; die eigenständige Brücke benötigt beides nicht. Eigene Tests, getrennt von der Standardbibliotheks-Suite:

```powershell
python -B -m unittest discover -s tests/optional_pdf -p 'test_*.py'
```

Ergebnis: 8 Tests bestanden, 0 ausgelassen. Entfernte Anmerkungen, fehlende Feldbäume/Widgets/Appearances, geänderte Werte und verlorene/falsche Lesezeichenziele werden erkannt. Der neue PDF-Fall ist noch nicht hochgeladen. Bis zur geklärten Erhaltung aller Funktionen sind echte PDF-Importe ins Original gesperrt. G2 und G3 bleiben offen.
Abschlusslauf dieser Ergänzung: Windows PowerShell 5.1, scripts/Test-Bridge.ps1, neues isoliertes TestRoot: 846 PASS-Zeilen, 846 eindeutig, Exit 0. Enthalten sind alle 68 Word-Rückwegprüfungen. Python-Standardbibliothekssuite: Ran 136 tests in 2.207s, OK, skipped=0. Optionale PDF-Funktionssuite: Ran 8 tests in 0.181s, OK, skipped=0. Zusammen 990 Prüfungen, keine neue Cloud-Liveabnahme. Privatscan: 99 Dateien, 0 Treffer. Brückenkern unverändert.
## Word-Neuverknüpfung live geprüft (9. November 2026)

Der Nutzer hat die separate Word-Testkopie mit dem wiederhergestellten Cloud-Testprojekt verbunden, gespeichert und alle drei Nachweise sichtbar bestätigt. Der anschließende gespeicherte Dateivergleich bestätigt beide Projektbindungen, geänderte Property_8, drei korrekt zugeordnete Nachweise in unveränderter Reihenfolge und keine Konflikte der bibliografischen Identitätsfelder.

Beobachtetes Citavi-Format: Entry.ReferenceId bleibt auf der alten Titel-ID, während der eingebettete Reference-Datensatz bereits die neue Id und passende StaticIds enthält. Der Prüfer unterstützt diesen Fall ausschließlich mit explizitem hashgebundenem vollständigem ID-Abgleich, exakt passender neuer Cache-ID und unabhängig passenden eindeutigen kanonischen StaticIds. Alte ReferenceId und tatsächlich aufgelöste neue ID werden beide im Ergebnis erhalten. Fehlende/falsche Cache-IDs, falsche/fehlende/doppelte/nichtkanonische StaticIds und Metadatenkonflikte bleiben gesperrt. Keine Word-Datei wird vom Prüfer verändert.

WordRecovery.Tests.ps1 unter Windows PowerShell 5.1: 77 Prüfungen bestanden, Exit 0 (neun neue Aliasfälle). Unabhängigkeitssuite: 25 Prüfungen bestanden, Exit 0; Befehls-Whitelist unverändert. Der vorherige vollständige 846/136/8-Lauf gehört zum vorherigen Stand; für diese reine Word-Prüferergänzung wurden die betroffenen Suiten erneut ausgeführt. Die automatisierte Ausgabe behauptet weiterhin keine eigene sichtbare Prüfung und remoteVerified=false. Sichtbare Abnahme ist separat die Nutzeraussage.

Historischer Zwischenstand vor Abschluss von G2/G3; durch die später dokumentierten Abnahmen überholt. Der frühere Wortlaut ist privat in BELEGE-ORIGINAL.md erhalten.
## AP-C2 – Journal-Rücknahme am Cloud-Testprojekt

Mit ausdrücklicher Nutzerfreigabe hat Codex die echte synthetische Cloud-Testmatrix über die Brücke geprüft. Ein angewendetes Drei-Feld-Journal aus einer früheren Brückensitzung wurde über den unveränderten Restore-Client in eine neue Kompensation überführt. Projekt-/Journalidentität und aktuelle Altwerte wurden geprüft, drei alte Feldwerte wiederhergestellt, SDK-save bestätigt und Werte neu gelesen. Kein Journal wurde umgebogen oder erneut versandt.

Danach wurde ein einzelnes Testfeld geändert, gespeichert, mit undo zurückgesetzt, erneut gespeichert und gelesen. Alle fachlichen Felder, IDs und Beziehungen sind wie vor dieser Runde. Der strenge Snapshotvergleich bleibt ausdrücklich metadataEqual=false: ein ModifiedOn-Wert änderte sich, außerdem Changeset als Transportmetadatum. Undo stellt den Feldwert, keine frühere Bearbeitungshistorie wieder her. Ein zusätzlicher semantischer Vergleich bestätigte keine fachlichen Abweichungen; die Zeitstempelabweichung wird nicht versteckt.

Ein neuer separater einzelner Feldauftrag ist gespeichert, um Journal-Restore nach vollständigem normalem Citavi-Neustart zu prüfen. Dieser Schritt ist noch offen; kein unbekannter Auftrag wird wiederholt. remoteVerified bleibt false. Kein Code geändert; die Brückenprüfungen wurden für diesen reinen Live-Nachweis nicht erneut ausgeführt. Kein Schreibvorgang im Original.
### AP-C2: Journal-Restore nach vollständigem Citavi-Neustart

Neuer Citavi-Prozess und neue Brückensitzung nachgewiesen, alter Prozess beendet; dieselbe exakte Cloud-Testprojekt-ID und 55 Titel. Der zuvor gespeicherte synthetische Ein-Feld-Testwert war nach Neuöffnen vorhanden. Der unveränderte Restore-Client konnte das Journal aus der alten Sitzung anhand unverändert passender Projekt-/Objektidentität in eine neue Kompensation überführen. save bestätigte sauberen SDK-Zustand, Feld erneut leer gelesen.

Vollständiger semantischer Snapshotvergleich: 55 Werke, zehn Personen, fünf Kategorien, fünf Location-Objekte und alle Beziehungen unverändert; keine fachlichen Abweichungen. Strenger Rohvergleich: weiterhin ein geänderter ModifiedOn-Wert plus Transport-Changeset. Kein Zurücksetzen der Bearbeitungshistorie und kein unabhängiger Servernachweis. Alle Prüfaufträge einmal ausgeführt, kein Originalzugriff.

Historischer Zwischenstand vor der ausdrücklichen Nutzerbestätigung und G3-Abnahme; beide liegen inzwischen vor. Der frühere Wortlaut ist privat in BELEGE-ORIGINAL.md erhalten. Echte PDF-Importe ins Original bleiben bis G4/G5 gesperrt.
### Tor G2 abgeschlossen (9. November 2026)
Die vorgeschriebene ausdrückliche Nutzerbestätigung der Wiederherstellungsfolgen liegt vor. AP-C2 / G2 ist anhand des dokumentierten Rückwegs, semantischen Abgleichs, der Word-Abnahme sowie der Journal-/Neustartprüfungen abgeschlossen. Der Support-Rückweg bleibt unbelegt. G3–G5 und echte PDF-Importe ins Original sind weiterhin offen bzw. gesperrt. Nächstes Arbeitspaket ist AP-C3: unabhängige Server-Rücklese einschließlich PDF-Funktionsfall.

## AP-C3 – synthetischer Web-Prüfbestand vorbereitet

Die freigegebene Testmatrix enthält nach drei neuen PDF-Importen 58 Titel. Drei bestehende Titelfelder heißen nun Citavi G3 Feld 1/2/3; drei Kategorien § 1/2/3 G3 Webpruefung. Neue Titel: Citavi G3 PDF-Erhaltung sowie Citavi G3 PDF 2/3. Alle Aufträge einmalig ausgeführt, gespeichert, SDK-Abschluss sauber. Keine Wiederholung und kein Originalzugriff.

Der interaktive PDF-Fall wurde importiert. Quelle und gebundene SDK-Cache-Datei sind byteverschieden. Anmerkungen, kanonische Formularfelder/Widgets/Werte/Flags/Appearances und Lesezeichen samt Zielseiten stimmen in der geprüften Signatur überein, ebenso der Seitentext. Einzige strenge Signaturabweichung: MediaBox/CropBox 595.2756/841.8898 wurden auf 595.276/841.89 gerundet. Beide Seiten sind bei 144 dpi pixelgleich (1191 x 1684, je 0 unterschiedliche Pixel), Kontaktbogen visuell geprüft. Striktes featuresEqual bleibt false; keine Prüfung gelockert.

Dies ist nur eine SDK-Cache-Vorprüfung. Unabhängige Sichtung/Downloads in Citavi Web, interaktive Formular-/Anmerkungs-/Lesezeichenprüfung und Wiederöffnen im neuen Citavi-Prozess stehen aus. G3 bleibt offen; echte PDF-Importe ins Original bleiben gesperrt.
### AP-C3 – unabhängige Citavi-Web-Ansicht geprüft

Im ausdrücklich vom Nutzer bereitgestellten authentifizierten Citavi-Web-Tab wurden das exakt gebundene synthetische Projekt, nach vollständigem Laden 58 gerenderte Titelkarten, alle sechs vorbereiteten Testtitel und die drei umbenannten G3-Kategorien beobachtet. Drei Feldänderungen und drei neue PDF-Titel sind damit in einem vom Desktop-SDK getrennten Client sichtbar. Beobachtungszeit ist nur eine obere Schranke einschließlich Navigation, keine isolierte Synchronisationslatenz.

Der In-App-Browser blieb beim Öffnen des PDF-Arbeitsbereichs auch nach einem frischen Seitenladen im Ladezustand. Kein unabhängiger PDF-Download und keine interaktive Web-Funktionsprüfung wurden bestätigt. Es wird daraus weder PDF-Verlust noch ein Brückenfehler abgeleitet. Normaler Browser als nächster Prüfweg erforderlich. Citavi-Prozesswechsel nach den AP-C3-Schreibvorgängen ist noch gesondert zu belegen. G3 bleibt offen; SDK-Ausgaben remoteVerified=false und Original-PDF-Sperre unverändert.
### AP-C3 – Funktions-PDF aus Citavi Web heruntergeladen

Der Nutzer hat den Funktionsfall im normalen Browser heruntergeladen. Datei eindeutig über unveränderten gestagten Namen und Import-/Uploadjournal dem Testtitel zugeordnet. Web-Download ist 7.517 Bytes groß und SHA-256-bytegleich zum zuvor geprüften SDK-Cache, aber nicht zur 10.712-Byte-Testquelle. Anmerkungen, kanonische Formularfelder samt Werten/Flags, Widgets/Appearances und Lesezeichen stimmen in der Signatur mit der Quelle überein. Die identische Cachedatei wurde bereits bei 144 dpi pixelgleich zur Quelle gerendert.

Striktes featuresEqual bleibt wegen der dokumentierten MediaBox/CropBox-Rundung false; keine Toleranz oder Schutzprüfung gelockert. Bedienprüfung im PDF-Viewer (Formular bearbeiten, Anmerkung öffnen, Lesezeichen anspringen), unabhängige Dateien der zwei weiteren neuen PDF-Titel und Citavi-Prozesswechsel nach den AP-C3-Änderungen bleiben offen. G3 und Original-PDF-Freigabe daher weiterhin nicht erteilt. remoteVerified in Brückenausgaben bleibt false.
### AP-C3 / Tor G3 abgeschlossen (9. November 2026)

Drei Titelfelder, drei Kategorien und drei neue Titel mit PDF sind in der unabhängigen authentifizierten Citavi-Web-Ansicht bestätigt. Alle drei vom Nutzer in einem normalen Browser heruntergeladenen PDFs sind eindeutig an die jeweiligen Import-/Uploadbelege gebunden. Die zwei einfachen PDFs stimmen in der Funktionssignatur und im 144-dpi-Rendering mit ihren Quellen überein (je eine Seite, 600 x 400 Pixel, keine abweichenden Pixel).

Der interaktive Funktionsfall bewahrt im Quell-/Webvergleich Anmerkungen, Formularwerte/Flags, Widgets/Appearances und hierarchische Lesezeichen samt Zielseiten; beide Seiten sind bei 144 dpi pixelgleich. Der Nutzer bestätigt die angeforderten Bedienfunktionen als funktionierend. Die einzige strenge Signaturabweichung bleibt die minimale dokumentierte Seitenmaß-Rundung. Sie wird aufgrund Struktur-, Bild- und Bediennachweis als beobachtete numerische Umschreibung ohne festgestellten Funktionsverlust eingeordnet; strictFeaturesEqual bleibt false, keine Prüftoleranz eingeführt. Dies ist ein Nachweis für die synthetischen Fälle, keine Garantie für beliebige PDFs.

Nach den AP-C3-Schreibvorgängen ist ein neuer vollständiger Citavi-Prozess und eine neue Brückensitzung nachgewiesen. Sauberer Zustand mit 58 Titeln, zehn Personen, fünf Kategorien, acht Location-Objekten und allen Beziehungen/IDs unverändert. Keine fachlichen Abweichungen gegen den gespeicherten Zustand vor dem Neustart.

Zeitbeleg: letzter SDK-save bestätigt 08:56:58.5641008 UTC, unabhängige Webbeobachtung 09:12:49.8189356 UTC; obere Sichtbarkeitsschranke 951,255 Sekunden einschließlich Navigation und Bedienverzögerung, keine reine Synchronisationslatenz. Daraus keine pauschale Wartefrist ableiten: exakte Werte und Anhänge im unabhängigen Client bestätigen, bei unbekanntem Ausgang keinen Auftrag erneut senden.

G3 ist damit abgeschlossen. Brückenergebnisse bleiben remoteVerified=false; unabhängige Belege sind separat dokumentiert. G4/G5 und Originalfreigabe bleiben offen. Echte PDF-Importe ins Original bleiben bis zu diesen Freigaben gesperrt.
## AP-C4 – Fehlermatrix, Zwischenstand

G4 bleibt offen. Die folgende Tabelle trennt reale SDK-/Journalbelege von Simulatorabdeckung und noch erforderlichen äußeren Störungen. Keine zusätzliche Maus-/Tastaturbedienung, Netzwerkänderung, Prozessbeendigung oder Originalaktion durch Codex.

| Fall | SDK-/Journal-Livebeleg | Noch offen |
| --- | --- | --- |
| 1 Netz vor Batch weg | nicht ausgeführt | externe Netzstörung; Simulator-Policy ist kein Livebeleg |
| 2 Netz während Batch weg | nicht ausgeführt | echter Übergang während Batch |
| 3 Netz vor save weg | nicht ausgeführt | echter Übergang apply -> offline -> save |
| 4 harter Batchabbruch | nicht ausgeführt | Cloud-Abbruch und Wiederöffnen, historische lokale Probe reicht nicht |
| 5 Schließen während Verarbeitung | nicht aktuell cloud-live geprüft | gesteuerter Schließversuch; vorhandener Code-/lokaler Nachweis getrennt |
| 6 Konkurrenzänderung | nicht ausgeführt | zweiter schreibender Cloud-Client |
| 7 fremde Speichersperre | nicht ausgeführt | echte Fremdsitzung/Sperre nicht eingerichtet |
| 8 Sitzung abgelaufen | nicht ausgeführt | tatsächlicher Ablauf nicht eingerichtet |
| 9 Rechteentzug | nicht ausgeführt | zweites verifiziertes Testkonto/Rechtewechsel fehlt |
| 10 Altwertkonflikt an Position 5 | SDK-seitig bestanden | zusätzliche Web-Gegenprobe |
| 11 Netz während Upload weg | nicht ausgeführt | externe Störung während SDK-Upload |
| 12 harter Uploadabbruch | nicht ausgeführt | gesteuerter Prozessabbruch und Aufklärung |
| 13 Upload über Clientlimit | SDK-/Journalkette live belegt | Web-Gegenprobe des neuen Testtitels |
| 14 neuer Importversuch nach unbekanntem Ausgang | SDK-Dublettensperre live belegt | zusätzliche Web-Gegenprobe |
| 15 Cloud-Kontingent voll | nicht ausgeführt | kein nichtstörender Quota-Fall; Konto wird nicht absichtlich gefüllt |

Fall 10: Fünf Änderungen in einem veröffentlichten Batch, nur Altwert an Position 5 bewusst falsch. Antwort ALTWERTKONFLIKT; keine Journalanlage, SDK sauber, vollständiger Vorher-/Nachhervergleich einschließlich Changeset exakt unverändert. Der Client bleibt konservativ failed-or-unknown; der nachträgliche Zustandsnachweis wird separat geführt. Kein Auftrag wiederholt.

Fall 13: Ein einziger neuer synthetischer Import, PDF auf 1.641.057 Bytes begrenzt, Clientlimit eine Sekunde. Dateibeobachtung beweist Claim und SDK-Mutationsversuch vor Clienttimeout; Stornierung nach Übernahme unmöglich. Derselbe Auftrag wurde danach ausschließlich über Antwort/Journal aufgeklärt: später erfolgreich, ein neuer Titel und ein PDF, SDK sauber. Gesamtbestand nun 59 Titel. Kein automatischer Neuversand.

Fall 14: Nach Aufklärung des zuerst unbekannten Ausgangs ein bewusster NEUER Negativauftrag gemäß Testplan, mit anderer Request-ID und demselben Importplan. Dublettensperre nennt genau den angelegten Kandidaten. Kein zweiter Titel, kein zweiter Upload und keinerlei Snapshot-/Changesetabweichung; ursprüngliche Antwort unverändert. Kein Umgehen der Dublettensperre.

### Zusammenhängende automatische Timeout-Regression

`tests/ClaimedTimeout.Tests.ps1` ist in `scripts/Test-Bridge.ps1` integriert. Echte Initialisierung und echter Client gegen reinen Dateisystem-Responder: ein Claim vor Ablauf, Clienttimeout, zunächst pending-or-unknown, dann durch ein Freigabesignal verspätete Antwort/Importjournal derselben Request-/Attempt-ID, erneute Auftragsprüfung ohne Publikation und mit unveränderten Belegen. 16 Assertions; kein SDK-/Cloud-Aufruf. Dieser Simulator wird nicht als zusätzlicher Cloud-Livefall gezählt.

Der benutzte begrenzte PDF-Generator ist als `scripts/make_timeout_fixture.py` reproduzierbar dokumentiert. Eine gezielte Größen-/Reproduzierbarkeitsprüfung ist Teil der optionalen PDF-Suite. Brückenkern und produktive Schutzprüfungen unverändert.

Validierung: kompletter Windows-PowerShell-5.1-Lauf 871 PASS-Zeilen, 871 eindeutig, Exit 0; Python Ran 136 tests in 2.247s, OK, skipped=0; optionale PDF-Suite Ran 9 tests in 0.882s, OK, skipped=0. Gesamt 1.016 automatische Prüfungen. Liveprüfungen und offene Grenzen siehe oben, keine Originalfreigabe.
## G4-Sitzungsvorbereitung – abgeschlossene automatische Prüfung, 9.11.2026

Windows PowerShell 5.1: `scripts/Test-Bridge.ps1 -TestRoot <neuer kurzer Testpfad>`
hat Exit 0, **1070 PASS / 1070 eindeutige Bezeichnungen**. Darin neu:
G4-Observer 37, Fault-Worker/Watchdog 63, Diagnosebauer 15, Sitzung/Resume 84.
Python-Standardsuite: `python -m unittest discover -s tests -p 'test_*.py'`:
**Ran 136 tests … OK, skipped=0**. Separater PDF-Lauf mit pypdf:
`python -m unittest discover -s tests/optional_pdf -p 'test_*.py'`:
**Ran 9 tests … OK, skipped=0**. Zusammen 1215 automatische Prüfungen.

Die OS-/SDK-Störungen sind simuliert, keine echte Netzwerkunterbrechung oder
Prozessbeendigung. Das emittierte Worker-/Watchdog-Skript wurde mit vollständig
ersetzten Betriebssystemfunktionen ausgeführt: verspätete Abschaltung,
Controller-Tod, normaler Worker-Austritt nach geworfenem CIM-Fehler sowie
fehlende Phase. Vorzeitig beobachtetes Up beendet den Restorer nicht, solange
der Worker noch läuft. Aufgerufene, aber unbestätigte CIM-Abschaltung bleibt
auch nach Up recovery-unconfirmed. Der bekannte alte Deadline-only-Netzpfad
wurde entfernt. Öffentliche Prozessbeendigung verlangt eine gebundene Phase.

Gegenreview fand außerdem einen neu gelesenen Upload-Observer ohne vollständige
Bindung. Die genaue gelesene Datenfassung prüft nun ready, Projekt, Sitzung,
Nonce, PID/Start, Einprojektzähler und Zeit selbst. Sechs negative Bufferfälle
und Z-/UTC-Offset-Gleichheit sind Regressionen. Compile-only gegen das echte
SDK; keine Makro-/Cloud-Ausführung. Eingefrorene Kern-/Uploadhashes unverändert.

Die privaten Bediendateien sind direkt in der vorhandenen Cloud-Matrix-Laufzeit
bereitgestellt; Produktionsmakro und Clients nicht ersetzt. Diagnoseprovenienz:
compiled=true, baseMacroPreservedAfterRemovingHook=true, macroExecuted=false,
networkChanged=false, processTerminated=false, originalWritesAuthorized=false.
G1–G3 bestanden; G4/G5 offen. Vier Verzichtsvorschläge sind nicht angenommen.

## Nacharbeit ausschließlich zum übergebenen G4-Feedback, 9.11.2026

Keine weiteren Funktionen oder Arbeitspakete umgesetzt. Keine Claude-Ausführung,
keine Live-Störungen, keine Originaländerungen. Produktionskern und Uploadkern
haben unverändert die zuvor eingefrorenen SHA-256-Werte.

| Befund | Korrektur und Regression |
| --- | --- |
| P1-1 Belegpfad | Alle Leser/Fixtures verwenden bridgeRoot/g4-observer.json; tatsächlicher Observerpfad geprüft. |
| P1-2 GUID-Formate | Typisierte GUID-Vergleiche einschließlich CIM-Klammern; jeder Recoverybefehl verlangt genau einen Treffer. Generierter Befehl im Mock ausgeführt. |
| P1-3 UTC/Close | UTC-Z-Ausgabe aus echtem PowerShell-Writer an C#-Parser geprüft; unbeantwortete/abgewiesene Close-Steuerung ist explizit unvollständig. |
| P2-4 Recovery-Gate | Terminales Watchdogergebnis separat gegen Lease/Token/Projekt/Sitzung/Adapter prüfen. Fehlender, unbestätigter oder noch laufender Ausgang sperrt. Eigene frische Adapterquittung nötig; allgemeine Fallquittung genügt nicht. |
| P2-5 Datei-Sharing | Begrenzte gemeinsame ReadWrite/Delete-Leser mit IO-Retry; transiente Schreib-/Leseausnahmen beenden den Observer nicht. Echte Replace-/Sharing-Repros ohne Citavi. |
| P2-6 Timing | Stale-Phasen werden als phase-missed klassifiziert. Gebundene Cancellation vor/nach Lease und unmittelbar vor Abschaltung; kein späterer Eingriff nach aufgegebener Wartephase. Post-Disable-Phasen-/Zeitbelege prüfen. Nutzerentscheidung über verpasste Pflichtfälle bleibt nötig; keine Wiederholung und keine Treffer-Zeitgarantie. |
| P3-7 Archiv/Baseline | Separater Read-only-SQLite-Prüfer bindet Archivmetadaten, 59 IDs, neun Location/Titel-Zuordnungen und PDF-Hashes. Cloud-ID-Evidenz kommt aus allen Cachepfaden plus identischen IDs, nicht aus einem erfundenen DB-Feld. Interne Archivzeit statt nur mtime; jeder neue Fall gegen zuletzt geprüfte Snapshotbaseline. |
| P3-8 Journalphase | Nur state=prepared darf eine teilweise ausgeführte Batchphase belegen; Rücknahmezustände ausgeschlossen. |
| P3-9 Verwaister Fallordner | Persistenter unknown-Fall und eigener Quittungsweg; keine Neuveröffentlichung und kein Dauerblock wegen fehlender state.json. |
| P3-10 Endzustand | Nicht erreichte Pflichtfälle werden mit Nummern benannt; Ergebnis bleibt incomplete-required-cases. Keine automatische Torfreigabe. |
| P3-11 Jobserialisierung | Nur begrenzte primitive Jobdaten, begrenzte Strings und Gesamtgröße. Zyklische ErrorRecords und große Ausgaben als Regression. |
| P3-12 Provenienz | Lauf erzwingt Makro-/Helferhashes, eingebettete diagnosticBuildId und initiale Sitzung/Nonce/PID/Start. Neue Bindung nur nach tatsächlichem Absturz oder ausdrücklicher gebundener Rebindquittung. |
| P3-13 Web-Sync | Bestätigte Webänderung muss im SDK-Snapshot sichtbar sein, bevor der Batch mit altem Erwartungswert versandt wird. Ohne Sync kein Schreibauftrag. |
| P3-14 Wiederanbindung | Geschützte statische Zurücksetzung bei sauber beendeter Sitzung; aktive Form/Callback/Sitzung verhindert doppeltes Attach. Same-Assembly-Logik isoliert getestet, tatsächliche Citavi-Assembly-Wiederverwendung weiterhin nicht live belegt. |

Windows PowerShell 5.1: `scripts/Test-Bridge.ps1 -TestRoot <neuer kurzer Pfad>`:
**1165 PASS / 1165 eindeutige Bezeichnungen, Exit 0**. Darin Observer55,
Faultkontrolle86, Diagnosebauer21, Archivbindung16, Sitzung116.
SDK-Kompilierung und synthetische SQLite-/ZIP-Prüfungen sind enthalten.
OS-/SDK-Störaktionen sind vollständig ersetzt; keine Live-Sitzung ausgeführt.
Python136 und PDF9 sind unveränderte frühere Nachweise, hier nicht erneut gezählt.

Vor dem Live-Start weiter erforderlich: Nutzerentscheidung zu phase-missed und
den ungeprüften Fällen7/8/9/15; lesend bestätigtes GUID-Format und einzige
Internetroute; Original nirgends geöffnet, auch nicht Web/Word; frisches Archiv.
Die vorbereitete Entscheidungsdatei enthält ausschließlich unbestätigte Werte.
G4/G5 bleiben offen. Kein Go für Original-Schreiben und keine AP-C5-Arbeit.

## Erste G4-Livefälle und korrigiertes Leserennen, 12.11.2026

Fall1: Netz vor dem Auftrag getrennt, Schreibauftrag mit cloud-disconnected
abgewiesen; kein Änderungsjournal. Watchdog/Lease/Adapter getrennt geprüft,
WLAN wieder Up, 59 Titel, SDK sauber und vollständiger Metadatensnapshot gleich.
Das ist ein Live-SDK-Beleg; remoteVerified bleibt false.

Fall2: request.xml wurde zwischen Enumeration und Lesen regulär nach
claimed.xml umbenannt. Der Scanner brach ab; der Batch war bereits mit
100 verifizierten Feldänderungen an 50 synthetischen Titeln abgeschlossen.
Keine Netzstörung ausgelöst. Gemäß stop-no-retry wurde der Lauf beendet;
Fall2 bleibt ungeprüft, Fall3 wurde nicht gestartet.

Vor Rücknahme alle 100 Marker und Altwerte gegen Journal/Baseline geprüft;
Undo und Save bestätigt. Die 100 Fachfeldwerte sind wiederhergestellt,
59 Titel und alle übrigen Daten unverändert. Strikter Snapshotvergleich bleibt
false: ausschließlich 50 automatisch aktualisierte ModifiedOn-Zeitstempel.
Die Differenz ist dokumentiert, keine Prüftoleranz wurde gelockert und kein
Systemdatum im Projekt zurückgeschrieben. Kein weiterer Liveversuch.

Find-G4OwnedCommand folgt jetzt ausschließlich der exakten Anfrage-ID bei
request->claimed, auch bei Umbenennung nach erfolgreichem Lesen. Es wird kein
Auftrag erneut gesendet. Vier Regressionen reproduzieren beide Zeitfenster
und beweisen: ein fertiger Batch bleibt phase-missed, ohne verspätete Störung.
Windows PowerShell5.1: G4Session.Tests.ps1 120/120, G4Initialization.Tests.ps1
21/21 bestanden, SDK-Kompilierung enthalten, OS-Aufrufe ersetzt. Der vorherige
Gesamtlauf1165 bleibt sein datierter Beleg; kein neuer Gesamtlauf behauptet.
Aktuell laufende/benutzte private G4-Artefakte wurden nicht überschrieben.
## Geprüfte Fortsetzung ab Fall 2, 12.11.2026

G4-Sitzung.ps1 -Prepare -StartCase 2 erzeugt einen neuen Plan ausschließlich
für 2,3,4,5,6,11,12. Der bestandene Fall1 wird nicht erneut ausgelöst.
Erforderlich sind unveränderte, vollständig geprüfte Fall1-Belege desselben
Projekts: Zustand, Reviewquittung, 9.4-Manifest, unverändernde Netzabweisung,
59-Titel-/9-Location-Snapshot und identische eingefrorene Produktionsquellen.
Alle Belegdateien werden gehasht und bei Run/Resume erneut geprüft.
Alte Request-IDs werden niemals erneut versendet. stop-no-retry bleibt aktiv.

Unabhängig nachgeprüft mit Windows PowerShell5.1:
tests/G4Session.Tests.ps1 -TestDirectory <neues Testverzeichnis>: 152/152 PASS,
tests/G4Initialization.Tests.ps1 -TestDirectory <neues Testverzeichnis>: 21/21 PASS,
beide Exit0. Prozess-/Adapteraufrufe simuliert; Makro mit echtem SDK kompiliert.
Kein neuer Livefehlerfall, keine G4/G5-Freigabe, kein Originalmodus.
Der zuvor benutzte Lauf bleibt archiviert; Fall1 und bridge-data bleiben erhalten.

## Zweiter G4-Lauf ab Fall2 gestoppt – 12.11.2026

Geprüfter Quellstand d1a4b4928e49e288bad0266e6ab7f935c1f44eaf.
Neues Diagnosemakro kompiliert und vom Nutzer gestartet. Erhaltener Fall1
wurde nicht erneut ausgeführt. Fall2: 100 Testfeldänderungen an50 Titeln waren
bereits abgeschlossen, bevor der gestartete Netzworker die Pflichtphase prüfte.
Fehler: phase-missed: request already completed. Kein Disable-Ereignis,
failure.armed=false, watchdog.networkFaultAttempted=false/disabledUtc=null.
Zeitfenster nicht getroffen; Fall2 ungeprüft, kein neuer Fall3, keine Wiederholung.

Weitere Diagnosegrenze: Controller las watchdog-result.json vor deren Anlage
und meldete recovery-unconfirmed. Der später erschienene terminale Rohbeleg
bleibt recovery-unconfirmed, workerExited=false, enabledObserved=false,
error='Not armed by live controller'. Dies ist KEIN positiver Rückkehrbeleg.
Nachträgliche unabhängige Beobachtung: ausgewählter Adapter Up; konkrete alte
Controller-/Watchdog-PIDs nicht mehr vorhanden. Rohbelege nicht umgeschrieben.

Kontrollierte Bereinigung: alle100 aktuellen Marker und Journal-Altwerte gegen
Baseline geprüft, einmal Undo und Save, danach Snapshotprüfung. 59Titel,
100Feldwerte zurückgesetzt, SDKdirty=false/unsaved0. Strikter Metadatenvergleich
false ausschließlich wegen50 automatisch aktualisierten ModifiedOn-Werten;
separate Vergleichskopie nur für diese50 Daten normalisiert, alle übrigen
Metadaten exakt gleich. Kein Systemdatum im Projekt zurückgeschrieben.

Keine Produktionskorrektur nach diesem zweiten Lauf. 152Ablauf-/21Bautests
sind weiterhin Offlinebelege, keine Abnahme der echten Störungszeitfenster.
G4/G5 offen. Übergabe an unabhängiges Review; Codex stoppt, kein Claude-Start.
Lösungsansätze, noch nicht umgesetzt: Worker/Watchdog vor der Mutation vollständig
bereithalten; einmalige genaue Requestbindung und Phasenschutz unverändert;
terminalen Watchdogbeleg begrenzt abwarten; 'nie bewaffnet/nie deaktiviert'
vom unklaren Rückkehrfall sauber unterscheiden, ohne Up als Rückkehrbeweis
auszugeben. Reale Prozessstartverzögerungen und späte Ergebnisse regressieren.
Falls die Pflichtphase weiterhin nicht zuverlässig messbar ist: anhalten,
keine künstliche Verzögerung im Produktionskern und kein pauschales Pass.

## G4-Reviewkorrekturen offline – 12.11.2026

Ausgangsstand7ab72be; umgesetzt ausschließlich der Nutzerauftrag vom12.11.
Die im bisherigen Nachweisordner vorhandene Reviewdatei hatte0Bytes; maßgeblich
war die vollständige vom Nutzer eingefügte Befund-/Umsetzungsliste.

1. Nie erzeugter Worker: sofort not-armed-no-fault, Pflichtflagsfalse,
Adapter einmal lesen, kein Enable/Recovery-Loop/restore-attempted. Adapter
nichtUp bleibt recovery-unconfirmed. Erzeugtes Skript inert ausgeführt,
Controller-Tod und Abbruch vorarm jeweils unter1s.
2. Controller wartet leasegebunden auf terminalen Beleg oder nachgewiesenes
Watchdogende (PID/Start). KeinLease oder nie bewaffnet/keinFault wird
phase-missed; arm verlangt gültigen Recoverybeleg. Fehlender Beleg bleibt
unconfirmed. Virtuelle Verzögerungen2–15s geprüft, keine Live-Wiederholung.
3. Netzfälle1/2/3/11: Job/Watchdog/Worker vor Backendversand bereit, Modul und
NetAdapter vorgeladen, PID/Start+Token gebunden. Einmaliges arm/go mit
requestId/phase/locationId/marker; frische Kontext-/Phasenprüfung unmittelbar
vor disable-invoked ohne Force-Import. Frist abGo; ohneTrigger Cancel,
Controller-Tod beendet nur eigenen Worker. Reale Dauer noch nicht gemessen.
4. triggerObservedUtc/faultJobStartedUtc/goWrittenUtc in Fall und Beleg;
goToDisabledMilliseconds im Beleg. Messung mit inertem Backend getestet.
5. Archive-G4Session.ps1 verschiebt ausschließlich Plan/Lauf/Fallordner nach
g4-archive/<planId>, mit Hashmanifest, ohne Copy/Delete. Aktive oder unklare
Jobs/PID-Start-Paare blocken. Fall1 wird explizit mit Pfad+Hash im neuen Plan
gebunden; tatsächliche Fixture-Moves plus Prepare/Run/Resume integriert geprüft.
bridge-data/faults bleiben erhalten. Echte Rohbelege wurden nicht archiviert
oder verändert; der Helfer wurde ausschließlich auf Fixtures ausgeführt.

Zusätzlich im statischen Gegenreview gefundene Lücken geschlossen:
terminale Jobs trotz vorhandener Ready-Datei blocken; Cancel-IO-Fehler
überspringen keine terminale Prüfung; positive Recovery braucht passende
Armdatei. Negativfälle als Regressionen übernommen. Abschließendes statisches
Gegenreview ohne weitere konkret belegte P1/P2, keine Liveabnahme.

Validierung: Windows PowerShell5.1 scripts/Test-Bridge.ps1 -TestRoot <neu>:
1326 PASS-Zeilen (1326 eindeutige), Exit0;
keine SKIP-Zeilen. Python unittest discover tests:136/136 OK; optionale
PDF-Suite9/9 OK. Alle bisherigen Tests mitgelaufen. Der erste Gesamtlauf
wurde durch Sandbox-Zugriff beim vorhandenen Receive-Job-Simulator blockiert;
derselbe Gesamtlauf außerhalb Sandbox ohne Codeänderung erneut ausgeführt.
Dateiresponder/SDK-Hosts synthetisch, Netz-/Kill-Aufrufe in G4 ersetzt;
kein Citavi-Start, kein Livefehlerlauf, keine Originaldaten berührt.

Eingefrorener Kern unverändert:
6c396aa23b07c2517d0013598d6b6544cbba32c1f8ecff680065105b4b0c79b8;
Upload unverändert:
4eb80a259e8ba460143ac7a202f3882927b26f433d94dd0409f982423194e250.
Keine künstliche Produktionsverzögerung, keine Wiederholung publizierter
Aufträge, keine Schutzprüfung entfernt, keine Torfreigabe.
Kill-Pfad/Triggeroptimierung nicht verändert. G4/G5 bleiben offen.
Die produktive Testlaufzeit wurde nicht neu erzeugt oder überschrieben.

Offene Nutzerentscheidungen NICHT eingetragen:
Fall2 nicht herstellbar mit Grund oder genau ein Versuch; Fall11 PDF bis2,5MiB
oder andere ausdrückliche Grenze; continue-other-cases-no-retry oder
stop-no-retry für einen zukünftigen Lauf. Kein Live-Lauf ohne Nutzerstart.

Zusatzprüfung nach Quellenübernahme direkt aus dem echten Umlautpfad:
G4Initialization/G4FaultControl/G4Worker/G4Session/G4Recovery/G4Prewarm/
G4ArchiveSession zusammen384 PASS, Exit0, nur isolierte Fixtures.

## G4-Entscheidungen des Nutzers umgesetzt, 12.11.2026

Ausdrückliche Entscheidungen des Nutzers vom 12.11.2026 nach dem zweiten Lauf:

- **Fall 2:** nicht herstellbar, kein Live-Versuch. Er wird als
  `not-producible-accepted` geführt, nie als bestanden. Messgrund: Der Batch
  läuft lokal 1,27 s, die Abschaltung dauert 0,88 s, und eine Kernverzögerung
  ist nicht erlaubt.
- **Fall 11:** größere PDF mit 1 bis 25 MiB. Sie gilt auch für die Fälle 5
  und 12.
- **Laufverhalten:** `continue-other-cases-no-retry`. Unklare Netzrückkehr
  stoppt weiterhin immer, und kein Auftrag wird wiederholt.

Umgesetzt nach dem Claude-Review zu 141c971:

1. Go ohne Abschaltung: Nach geschriebenem Go gilt „keine Störung“ nur, wenn
   alle Bedingungen erfüllt sind:
   - Watchdog-Beleg `no-disable-invoked` mit `goIssued`.
   - Worker beendet und seine Identität bestätigt.
   - Keine `disable-invoked.json`.
   - `disable-finished.json` desselben Tokens und Worker-Prozesses mit
     `disableAttempted=false`.

   Dann wird der Fall phase-missed, ohne Recovery-Quittung. Mit
   `disable-invoked` oder ohne bestätigten Worker-Exit bleibt er
   recovery-unconfirmed.
2. Startprofil 3 (Fälle 3, 4, 5, 6, 11, 12) mit Fall-1-Provenienz. Die
   Entscheidungsdatei (Schema 2) enthält `notProducibleCases=[2]` samt
   Messbegründung. Der Endzustand führt Fall 2 getrennt von fehlenden Fällen.
3. PDF-Grenze 1 bis 25 MiB, Wert aus der Entscheidungsdatei. Header- und
   Hashprüfung bleiben.
4. Die Entscheidungsdatei ist an die `sessionPlanId` gebunden. Der Plan hält
   ihren Hash fest, Run weist eine geänderte oder alte Datei ab. Neuer Befehl
   `New-G4DecisionFile`; er verlangt ausdrückliche Bestätigung von Matrix,
   geschlossenem Original und Adapterroute.
5. Neuer Zustand `fault-during-phase-ended-after`, wenn die Abschaltung vor
   Antwort und Upload-Ende belegt ist, der Upload danach aber endete.
   Entscheidung durch Root.
6. Fristen angeglichen (Pre-Go-Frist aus der Lease). In Fall 11 wird das Go
   vor dem Zustandsbeleg geschrieben.
7. `Archive-G4Session.ps1 -DiagnosticBuildOnly -ConfirmStopped` verschiebt
   einen alten Diagnosebuild nur, nichts wird gelöscht. Initialize-G4Session
   verweist darauf.

Herkunft: Codex hat die Änderungen bis zu seinem Nutzungslimit in einer
unversionierten Arbeitskopie umgesetzt. Sein letzter Gesamtlauf dort
scheiterte an einer G4Session-Testvorlage ohne G4-Start-Archiv. Codex
korrigierte den Test und ließ danach nur G4Session erneut laufen (168 PASS).
Claude hat die 13 geänderten oder neuen Dateien bytegleich (SHA-256 geprüft)
auf den Branch `g4-followup-decisions` übernommen und die Gesamtsuite erneut
ausgeführt.

Validierung (Claude, Windows PowerShell 5.1, `scripts/Test-Bridge.ps1
-TestRoot <neu>`): 1445 PASS-Zeilen, alle 1445 eindeutig, Exit 0. Darin
G4Observer 55, G4ArchiveBinding 16, G4Session 168, G4ArchiveSession 72,
G4Decisions/PDF 39. Log-SHA-256
BC49F578C0C5F5708BA610AE77FC4AF41BE462EA05CE6909C96ED404DFD4907B.
Python 136/136 und PDF 9/9 stammen aus Codex' Lauf auf der Arbeitskopie
(Python-Quellen unverändert); von Claude nicht erneut ausgeführt.
Prozess-, Adapter- und Netzaufrufe in den Tests sind ersetzt; kein Citavi-Start,
kein Livefehlerlauf, keine Originaldaten.

Eingefrorener Kern und Upload unverändert:
6c396aa23b07c2517d0013598d6b6544cbba32c1f8ecff680065105b4b0c79b8 /
4eb80a259e8ba460143ac7a202f3882927b26f433d94dd0409f982423194e250.
Die produktive Testlaufzeit wurde weder neu bereitgestellt noch archiviert.
Ein Review der Arbeitskopie gab es nur stichprobenartig (Recovery-Logik,
Entscheidungsdatei); eine vollständige Gegenprüfung des Diffs steht aus.
G4/G5 bleiben offen. Kein Live-Lauf ohne ausdrücklichen Start durch den Nutzer.

## Vollständige Gegenprüfung und Übernahme nach main – 15.11.2026

Alle14 Dateien des Diffs141c971..e02f04e (13Code-/Testdateien plusDoku)
vollständig gegengeprüft. Die13Code-/Testdateien zuvor bytegleich mit der
Codex-Arbeitskopie abgeglichen. Archiv/Initializer ohne weiteren konkreten
Befund. Claudes dokumentierter Gesamtlauf1445 bleibt als datierter Bericht
erhalten; die Prüfung wurde für den neuen Stand vollständig erneut ausgeführt.

Bestätigter P2: ReadUploadBuffer filterte einen nichtbooleschen Status der
eigenen Location heraus und wertete den Rest fälschlich als nichtpending.
Repro gegen unveränderten e02-Code scheitert bei string-true-Endpuffer nach26PASS.
Fix: Arrayform, eindeutige eigene Location, boolescher Status und gebundene
Referenz prüfen; unbekannter Puffer ist kein Ende. Sieben negative Fälle
für stringtrue/stringfalse/null, null/objectListe, doppelte/fremde Referenzen
am tatsächlich emittierten Watchdog geprüft. WorkerSuite nun53PASS.

Die fehlende Ablaufabdeckung ergänzt: echtes Case11-Finalisieren mit positivem
und unvollständigem Endebeleg, anschließend echte Run-/Resume-/Ack-Prüfungen.
Ohne Quittung bleibt Fall11 stehen; negative Quittung lässt ihn fehlen;
positive exakt gebundene Quittung erlaubt weitere Faktensammlung. Kein
automatischer Pass, kein Gate und keine erneute Veröffentlichung. Session182PASS.

Aktuelle Validierung unter Windows PowerShell5.1:
scripts/Test-Bridge.ps1 -TestRoot <neu>: 1473 PASS-Zeilen,
1473 eindeutige, Exit0,0SKIP. Python136/136 OK; optionale PDF9/9 OK.
Nur isolierte Fixtures, Dateiresponder und SDK-Hosts; alle G4-Netz-/Kill-Aufrufe
ersetzt. Kein Citavi-/Live-Start. Kern6c396aa23b07c2517d0013598d6b6544cbba32c1f8ecff680065105b4b0c79b8
und Upload4eb80a259e8ba460143ac7a202f3882927b26f433d94dd0409f982423194e250 unverändert.

Startcheckliste in der bestehenden privaten Brückenanleitung vervollständigt;
alte Anleitung und ausgelagerte Torbelege bytegleich als historische Daten
erhalten. Aktueller Torstand: G1–G3 bestanden, G4/G5 offen, Original gesperrt.
Fall2 verbindlich not-producible-accepted/keinVersuch,25MiB-Obergrenze für5/11/12,
continue-other-cases-no-retry. Tatsächliche Laufzeit und Rohbelege unverändert.
Keine neue G4-Abnahme und kein Originalmodus durch diese Übernahme.

## Testdiagnose bereitgestellt – 15.11.2026

Nach Nutzerbestätigung der Vorbereitung den alten Matrixversuch mit dem
geprüften Archive-G4Session-Helfer verschoben: elf Dateien einschließlich
alter Entscheide und Ausgangsarchiv; Fall1-Provenienz im Manifest erhalten.
Alten Diagnosebuild separat verschoben: fünf Dateien. Alle16 Archivdateien
anschließend unabhängig gegen Manifest-SHA geprüft. Keine Löschung.
Neue Diagnose aus dem geprüften Quellstand kompiliert: compiled=true,
corePreserved=true, macroExecuted=false. Noch kein neuer SDK-/Livebeleg,
kein Run und keine Netzaktion. Frisches Archiv und manueller Makrostart
durch den Nutzer fehlen; G4/G5 und Original-Schreiben bleiben gesperrt.
Dies ist eine Bereitstellungsprüfung, keine zusätzliche Fehlerfall-Abnahme.


## 15. November 2026 – G4-Persistenzabweichung und Offline-Eingrenzung

Der aktuelle synthetische G4-Lauf bleibt bei Fall 4 angehalten. Nach einem
Absturz und Citavi-Wiederherstellung erschien ein zuvor per Undo gelöschter
Fall-3-Marker wieder. Der Nutzer meldete denselben Wert in Citavi Web.
Vor dem Absturz hatten Undo-Journal, Snapshot und SDK-Speicherantwort den
leeren Feldwert bzw. einen sauberen SDK-Zustand bestätigt. Die Web-Beobachtung
liegt erst nach der Wiederherstellung; sie unterscheidet nicht zwischen
fehlender ursprünglicher Serverpersistenz und späterem Wiederherstellen
des alten Werts. Keine Ursachenbehauptung, keine G4-/Originalfreigabe.

Codeprüfung und unabhängiges lesendes Gegenreview:
- Undo nutzt denselben öffentlichen SDK-Setter und ApplyBatch wie Schreiben.
- Save wartet SaveAsync und exponierte SaveTask-Instanzen ab. Im betroffenen
  Auftrag waren beide SaveTask-Beobachtungen nicht exponiert.
- IsDirty=false/UnsavedChangesCount=0 und sdkSaveCompleted sind SDK-Belege;
  remoteVerified bleibt false. Sie belegen keine dauerhafte Cloud-Speicherung.
- Bestehende volatile SDK-/Dispatchtests simulieren keine Serverpersistenz.
  PersistenceDiagnostics untersucht Änderungen ohne Save, nicht die hier
  betroffene Sequenz Undo -> Save -> späterer Absturz -> Wiederherstellung.

Zwei neue Regressionen in tests/FieldTests.cs prüfen den echten Undo-Einstieg
für CustomField2 zurück auf leer und den exakten leeren Journal-Alt-/Istwert.
Aufruf mit Windows PowerShell 5.1:

```powershell
& .\scripts\Invoke-CoreTest.ps1 -Main FieldTests -Macro <offline-generiertes-CitaviBridge.cs> -OutputDirectory <neuer-leerer-Testordner>
```

Ergebnis: RESULT 36 checks passed, Exit 0, davon zwei neue Prüfungen.
Nur isoliertes flüchtiges SDK, kein Citavi-Start/Cloud-Zugriff. Keine erneute
Gesamtsuite; der frühere Gesamtlauf bleibt als datierter Nachweis erhalten.
Testaufbau zuvor korrigiert: AssemblyResolve wie im bestehenden SDK-Testhost;
ein Aufruf der gesperrten Null-WebStore-Factory ist keine echte Cloud-Anfrage.
Wiederverwendung eines Journalpfads wurde vom Schutz abgewiesen; der erfolgreiche
Lauf nutzte einen neuen Ausgabeordner. Keine Schutzprüfung entfernt.

SHA-256 des lokalen Ergebnislogs: `f17e3245192eba656e9b65c00e169ccfd85e326f19a78bf3ee3bdfa1d7d1c84e`.

Nächste fachliche Korrektur: Fallübergabe muss SDK-Bereinigung und unabhängigen
Persistenzbeleg unterscheiden. Vor einem weiteren Absturz ist der bereinigte
Serverwert eigenständig festzuhalten, danach erneut zu prüfen. Das ist hier
eine offene Anforderung, noch keine umgesetzte automatische Sperre.
Kern/Upload 9.4 unverändert; keine weiteren Live-Aufträge oder Reparaturen.


## 16. November 2026 – G4-Sperre vor weiterem Absturz implementiert

Read-G4PreCrashReadback sperrt einen neuen Fall4/12 ohne unabhängigen,
dateigebundenen Bereinigungsbeleg. Fehlend: waiting-for-cloud-readback ohne
neuen Fallordner/Dispatch; ungültig: Abweisung. Resume prüft dieselbe Sperre.
Bestehende veröffentlichte Fälle werden nicht erneut gesendet.

G4Session.Tests: 214 Prüfungen, Exit0; 32 zusätzliche Prüfungen gegenüber182.
Abgedeckt: fehlender Beleg4/12, Run/Pause/Resume, kein Replay, falsche
Plan-/Projekt-/Fall-/Hashbindungen, SDK als falsche Quelle, string-bool,
Nicht-String-Aussagen, fehlende/doppelte Felder, alte/zukünftige Beobachtung,
verkürztes Journal gegenüber Originalauftrag sowie übereinstimmender
Web-/SDK-Testmarker, der vom Journal-Ausgangswert abweicht.
Die alten Ablauf-Simulatoren erzeugen nun echte synthetische Quittungsdateien;
die neue Validierungsfunktion wird nicht weggemockt.

Gesamtlauf mit Windows PowerShell5.1:
`scripts/Test-Bridge.ps1 -TestRoot <neuer-lokaler-Testordner>`:
**1507 eindeutige PASS-Zeilen, 0 SKIP; Abschlussmarke des Gesamtlaufs vorhanden.** Darin FieldTests36.
Der äußere Prozess-Exitcode war nach dem Sitzungswechsel nicht mehr abrufbar;
er wird für diesen Gesamtlauf deshalb nicht als separat beobachtet angegeben.
Kern/Upload9.4-SHA256 unverändert. Keine Citavi-App geöffnet, keine echte
Cloud-Mutation, Netzunterbrechung oder Prozessbeendigung von Citavi.
Der erste Gesamtlauf wurde in der Sandbox bei Receive-Job mit Zugriff
verweigert beendet; keine Schutzprüfung geändert. Der bestätigte Lauf
erfolgte außerhalb dieser Sandboxbeschränkung. Weitere frühere Simulator-
Zwischenläufe sind keine Live-Belege.

Ergebnislog-SHA256: `e7e7366c175948508ba444ed7954b818fdd99e1b579855a00dc77b02cb3561f7`.
Gezielter Schlusslauf-SHA256: `e3cfb88f90a39f8b8ea39481211817877a00a0de5ad892efa7fdf0ee097ef643`.
Lesendes Gegenreview der endgültigen Validierung: keine weiteren blockierenden
Befunde im geprüften Umfang. Keine Originalfreigabe und keine behobene
Cloud-Persistenzursache behauptet. Runtime nicht während pausiertem Lauf ersetzt.


## 16. November 2026 – Offline-Korrekturvorschlag für den angehaltenen Fall4

Neuer Helfer Prepare-G4RecoveryCorrection, in Test-Bridge.ps1 gemeinsam mit
G4RecoveryCorrection.Tests eingebunden. **33 gezielte Prüfungen, Exit0.**
Negativfälle: Originalprojekt, fremde Bindung, falsche Hashes/Pfade/Marker,
weitere Titel-/Personen-/Kategorie-/PDF-Metadatenänderung, falsche Web-Werte,
mehrdeutiger Titel, unvollständiges/unverifiziertes Journal, falscher
Bereinigungsauftrag; zusätzlich pretty-CRLF-XML und Erhalt der Quellbytes.
Ein erster Entwurf scheiterte am Parameterüberschreiben durch Dot-Sourcing;
der Laufzeitpfad wird seitdem vorher separat gesichert. Die reale Auswertung
stoppte anschließend an XML-Formatierungswhitespace. Whitespace-erhaltender
Reader und Entfernen nur der benachbarten Formatierung des bekannten Felds
beheben dies, ohne weitere Daten zu normalisieren oder Schutz zu entfernen.

Gemeinsamer PS5.1-Lauf Test-Bridge.ps1: **1540 PASS-Prüfungen, 0 SKIP,
Exit0**, dauerhaft im Exitcode-Beleg festgehalten. Log-SHA256:
`5b8fd245240ec4939be9c04fc49a348562f36f6d1137b0746e1987e2d4a8442f`.
Nach dem Gesamtlauf zusätzlich Eingangsbeleg-Hashprüfung vor/nach Auswertung
gehärtet und abschließend alle33 Prüfungen erneut mit Exit0 ausgeführt;
keine erneute Gesamtsuite für diese lokale Härtung behauptet.
Letztes Komponentenlog-SHA256:
`5cd9b696de974581ed951814f231dc78e4e9d3c4c64638d20142518b191de390`.

Vorhandene reale Testbelege rein offline ausgewertet: ein unfreigegebener
Korrekturvorschlag erzeugt, übrige Snapshot-Metadaten gleich. Das ist kein
Live-Test und keine ausgeführte Bereinigung. Ursache weiter offen. Lesendes
Gegenreview: Befunde zu Journal, Bereinigungsbindung und Web-Mehrdeutigkeit
behoben; letzte Provenienzhärtung zusätzlich komponentengetestet.
Kern/Upload9.4 unverändert, kein Citavi-Start und kein Live-Auftrag.


## 16. November 2026 – Freigegebene Einzelkorrektur live und Web-Ruecklese

Nach ausdruecklichem Nutzerstart im synthetischen Matrixprojekt genau ein
Freitext2-Feld mit neuem Auftrag vom wiederaufgetauchten Testmarker auf leer
gesetzt. Vorher Sitzung, Altwert, Schreibfreigabe,59Titel und frischen Snapshot
erneut geprueft. Ein Apply, ein Save, keine automatische Wiederholung.
Beide SDK-seitig bestaetigt; Nachherwert leer, dirty=false/unsaved=0.
Gesamter Snapshot-Metadatenabgleich zur bereinigten Baseline:0Differenzen nach
Normalisierung genau eines eigenen ModifiedOn. Rohbelege unveraendert erhalten.

Der Nutzer bestaetigt nach Aktualisieren in Citavi Web denselben leeren
Feldwert. Dies ist eine unabhaengige menschliche Feldbeobachtung, kein
automatisch verifizierter Gesamtprojekt- oder Dauerhaftigkeitsbeleg.
Die fruehere Ursache bleibt offen: damalige Ruecknahme nicht dauerhaft
angekommen oder Wert spaeter erneut eingespielt. Keine weitere Stoerung,
kein Fall4-Review-Ack und keine G4-/Originalfreigabe. Kern/Upload unveraendert.


## 16. November 2026 – gezielte SDK-Persistenzdiagnose offline vorbereitet

Test-Observer mit begrenztem32-Ereignisring, Generation-gebundenen echten
Delegaten, UI-Thread-Grenze und enger SaveMap-Auswertung. Controller sichert
unveränderlichen, hashgebundenen Checkpoint vor einem neuen Absturzfall4/12.
Keine Änderungen am eingefrorenen Kern/Upload und keine Live-Ausführung.

Gezielte Tests: Observer91 (vorher55), Ablauf282 (vorher214), FieldTests38
(vorher36). Darunter reale volatile SDK-Bestätigung, dass CustomField2 beim
Setzen und beim Undo auf leer PropertyChanged mit demselben Referenzsender
und den erwarteten Werten auslöst. Reale Saving/Saved-Verarbeitung in einem
Cloudprojekt ist noch ungeprüft; die SDK-Ereignisverdrahtung ist kompiliert,
Map-/Thread-/Ring-/Generationssemantik wird mit isolierten Fixtures geprüft.

Gegenreview-Befunde behoben und regressiert: verspätete tatsächliche alte
Delegaten am selben Sender und mit gleicher Sitzungs-/Nonce-Paarung; strikte
Checkpoint-Typen/Enums/Zähler/Zeiten; exakter gehashter Quelltext bleibt erhalten;
Quelle, Ableitung und äußere Bindung müssen auch bei Wiederverwendung passen.
Der erste Compilerlauf erforderte vollqualifizierte Regex/CultureInfo-Namen,
weil der Makrobuilder zusätzliche using-Zeilen entfernt. Im Testhost wurde
AssemblyResolve vor den typisierten SDK-Delegate-JIT-Aufruf verlagert.
Diese Aufbaufehler sind keine Live-Fehler und wurden nicht verschwiegen.

Abschließender unverändert hashgebundener Quellstand: Test-Bridge.ps1 mit
Windows PowerShell5.1, **1646 PASS-Prüfungen, 0 SKIP, Exit0**.
Fünf geänderte Code-/Testdateien vor Beginn und nach Ende auf SHA256-Gleichheit
geprüft. Die früheren Zwischenläufe ersetzen diesen Abschlusslauf nicht.
Log-SHA256: `263838e5a14ace1ffb6d1bc43243743cfae5cded6fdfaa72138049ca4640c31b`.
Dauerhafter Exitcode-Beleg vorhanden. Letztes lesendes Gegenreview meldet
keine weiteren Blocker im geprüften Umfang. Keine Behauptung, die historische
Cloud-Ursache sei behoben oder G4 bestanden. Kein Originalmodus freigegeben.


### Anschließende kontrollierte Bereitstellung, nicht ausgeführt

Nach bestätigtem Schließen der Brücke: gestoppten Versuch rein verschiebend
archiviert (26Dateien), alten Diagnosebuild (5Dateien) ebenfalls. Eine erste
neue, ungestartete Fassung unterschied sich nur in Controller-Zeilenenden vom
Repository; diese5Dateien wurden ebenso archiviert. Alle36Datei-Hashes gegen
die drei Manifeste unabhängig nachgeprüft. Keine Rohbelege geändert/gelöscht,
keine Fall4-Quittung nachgetragen und kein fehlender Fall als bestanden markiert.

Finale Diagnose direkt aus Repository-Quellen generiert und SDK-kompiliert:
Build9c1ac511f43db4744e4886f5678ead48b3d7587da5987b1e844a6df131c78fb5,
compiled=true, corePreserved=true, macroExecuted=false. Drei bereitgestellte
Hilfsskripte textgleich zum Repository (UTF8-BOM ausgenommen).
Die vollständige Testsuite lief zuvor auf den hashgebundenen Ausgangsdateien;
Controller-Zeilenenden sind im Repository LF-normalisiert, die Bereitstellung
daraus ist zusätzlich kompiliert. Kein zusätzlicher vollständiger Testlauf
auf genau diesen normalisierten Dateibytes wird behauptet.
Kein neuer Plan, Lauf oder Nutzerentscheid erzeugt; neues Startarchiv fehlt
absichtlich bis zur nächsten bestätigten Prüfsitzung. Bestehende Fall1-Provenienz
bleibt über Archivmanifest erhalten. Original/Kern/Upload unverändert.


## 16. November 2026 – Watchdog-Abschluss vor Prozessende

Der ausdrücklich gestartete neue synthetische Live-Lauf hielt in Fall3 mit
recovery-unconfirmed an. disable-invoked und disable-finished lagen vor;
Abschluss nach5921ms, Datei vor der unveränderten6s-Frist veröffentlicht.
Der alte Watchdog verwarf einen Abschluss, wenn sein Prozess zu diesem
Zeitpunkt noch nicht beendet war. Historisch ist nicht eindeutig belegt,
ob Frist oder Controller-Ende den gemeinsamen Zweig auslöste. Der Codefehler
ist isoliert reproduziert. Kein nachträglicher Pass für diesen Lauf:
Save während der Störung nicht versandt, Fall4 nicht angelegt, Rohbelege erhalten.

Alle beteiligten Steuerprozesse waren danach beendet, WLAN unabhängig Up.
Nur der eigene Testmarker wurde einmal per Undo und Save bereinigt:
59Titel, keine anderen Metadatenabweichungen außer eigenem ModifiedOn,
SDK sauber; Der Nutzer bestätigte das leere Feld unabhängig in Citavi Web.
Der Observer erfasste diesmal vier echte SDK-Ereignisse einschließlich
Saving/Saved mit leerem Feld, ohne Ringverlust/Erfassungsfehler. Das beweist
keinen Server-Payload und erklärt die frühere Wiederkehr noch nicht.

Gezielte Korrektur ausschließlich im Diagnose-Watchdog: Bei Frist oder
Controller-Ende einen bereits rechtzeitig veröffentlichten Abschluss mit
Token, Worker-PID/Start, Permit, Start/Invoked, Go und monotonen Zeitangaben
prüfen. Nur dann Abschluss vor Prozessabbau erhalten. Identität, bestätigter
Worker-Exit, tatsächlicher Adapterzustand und Recovery-Prüfung bleiben nötig.
Fehlende, verspätete oder fremde Belege bleiben konservativ ungeklärt.
Neue Felder terminalCompletionAccepted, workerStopDecisionUtc/Basis machen
den bisher zusammengefassten Entscheidungspfad sichtbar. Keine Fristverlängerung,
keine Produktionsverzögerung und kein erneuter Auftrag.

Alte Quelle: gezielter Repro schlägt wie erwartet fehl (Exit1).
Neue Quelle:33Regressionen, einschließlich echtem6s-Fristzweig mit vollständig
inerten Prozess-/Adapterfunktionen, Controller-Ende, natürlichem Worker-Exit
sowie fehlenden/fremden/verspäteten/falsch typisierten Belegen. Vorliegender
echter Abschluss erfüllt die neue reine Prädikatsprüfung; keine Umwertung
des alten Laufzustands. Gesamtlauf WindowsPowerShell5.1 Test-Bridge.ps1:
**1679 PASS, 0 SKIP, Exit0**. Drei Eingabedateien vorher/nachher SHA256-identisch.
Log-SHA256: `e94823b03793156d1d709d85887519aeed3633266aa21e4e3aadad4a77f5ffb1`.
Kern6c396aa2…/Upload4eb80a25… unverändert. G4/G5 offen, Original gesperrt.


Bereitstellung nach bestätigtem Schließen: fehlgeschlagenen Versuch und
vorherigen Diagnosebuild ausschließlich verschoben, 19Dateien gegen
Hash-Manifeste unabhängig geprüft. Neue Diagnose aus Repository erzeugt,
kompiliert, drei Helfer textgleich (BOM ausgenommen), nicht gestartet.
Build: `c81e4b457e2dc007af075e8f05b78adcd4323935df194cf9b3bae0a35fd2a718`. Kein neuer Plan/Run angelegt.
Heutiges unverändertes Startarchiv nach Bereinigung rein lesend erneut an
59Titel-IDs/9PDF-Zuordnungen gebunden; für einen nächsten Vorcheck kopiert,
Original-Dateizeit erhalten. Kein neu erstelltes Archiv behauptet; jeder
neue Lauf muss Frische/Bindung selbst erneut prüfen. Alter Versuch bleibt
unverändert fehlgeschlagen. Kein Originalzugriff/keine neue Störung.


Abschließende Zeilenendenbereinigung: unveränderte Zeilen des Moduls behalten
ihre bisherigen Bytes; logischer Quelltext identisch zum geprüften Stand.
Zwischenbereitstellung ungestartet mit weiteren5Dateien verschiebend archiviert
und alle Hashes geprüft (insgesamt24Dateien dieser Bereitstellung).
Endgültiger Build `2387b4b8d9ae3315b83c1c794cbd355d4c30a4bec32ab726ad396082ed16fc86` erneut aus Repository erzeugt
und kompiliert, nicht gestartet. Testlauf1679 auf hashgebundenen Arbeitsquellen;
kein zusätzlicher Gesamtlauf auf zeilenendennormalisierten Dateibytes behauptet.


## 16. November 2026 – Live-Fortsetzung und akzeptierter Absturzbefund

Neuer Fall3: Abschaltung1078ms nach Go, Disabled und Recovery tatsächlich
belegt; Save während Trennung mit cloud-disconnected abgewiesen. Worker
normal beendet; der neue Sonderzweig terminalCompletionAccepted war nicht
erforderlich und ist damit weiterhin nur offline regressiert. Eigener Marker
einmal per Undo/Save bereinigt,59Titel, sonstige Metadaten gleich außer eigenem
ModifiedOn. Unabhängige Web-Prüfung bestätigte leer. Quittung, Baseline und
Web-Beleg gebunden; unveränderlicher Trace-Checkpoint vor Fall4 gesichert.

Fall4: tatsächlichen Citavi-Prozess im vorgesehenen Batchfenster beendet.
Journal vorbereitet,24 attempted/76 not-started; Client meldet Timeout ohne
Wiederholung. Nutzer bestätigte Citavi-Wiederherstellung erfolgreich. Neuer
Prozess/neue Brückensitzung ausschließlich lesend geprüft:59Titel,SDK sauber.
23versuchte und76nicht begonnene Feldwerte entsprechen Ausgangslage; ein
Feld enthält erneut den älteren Fall3-Marker. Gesamter Metadatenvergleich:
genau eine Referenz abweichend, darin CustomField2/ModifiedOn. Web-Prüfung
bestätigt erneut denselben alten Marker. Kein Nachweis, aus welchem internen
Wiederherstellungsspeicher der Wert stammt; Ursache nicht als behoben erklärt.

Nutzerentscheidung: diesen Absturzfall nicht weiterverfolgen, mit übrigen
Tests fortfahren. Befund bleibt failed-risk-accepted-by-user, kein Pass.
Keine automatische Ausnahme für andere Fälle oder Originalfreigabe.
Einzelkorrektur rein offline vorbereitet und aktuell lesend gegengeprüft:
nur eigener alter Marker auf belegten leeren Ausgangswert, keine weiteren
Metadatenabweichungen außer eigenem Systemdatum; noch nicht ausgeführt.
Keine Schutzprüfung entfernt, kein Kern/Upload geändert, kein Fall4-Journal
zurückgenommen und kein veröffentlichter Auftrag wiederholt. G4/G5 offen.


Fortsetzung derselben Sitzung: eigener zurückgekehrter Marker einmalig durch
neuen, altwertgeprüften Einzelauftrag geleert und gespeichert.59Titel,
vollständige Metadaten entsprechen bereinigter Baseline außer eigenem
ModifiedOn; unabhängige Web-Rücklese bestätigt leer. Keine Wiederholung des
prepared-Absturzauftrags. Fall4 mit caseEvidenceComplete=false quittiert;
weiter unter gewähltem continue-other-cases-no-retry, kein G4-Pass.

Fall5 PDF-Import tatsächlich ausgeführt: genau ein neuer Testtitel und eine
PDF-Location, sonstige Metadaten unverändert; Upload completed-sdk-observed,
SDK sauber, nun60Titel. Controller erfasste gebundenes Zwischenresultat
close-attempting und klassifizierte control-unanswered-or-rejected.
Späterer unverändert gesicherter Observerbeleg derselben Control-/Request-/
Location-ID: cancelled-by-formclosing, attempted/succeeded/EventObserved/
cancelled=true, disposed=false. Der Schließschutz wurde also beobachtet;
der Controller wertete vor dem terminalen Beleg aus. Rohklassifikation bleibt
erhalten, kein Wiederholungsimport und kein automatischer Pass. Für spätere
gezielte Offline-Korrektur festgehalten; aktive Quellen nicht geändert.
Rootquittung caseEvidenceComplete=false, Fall5 bleibt im Lauf als fehlender
Nachweis geführt. Nach Prüfung der genau beabsichtigten Titel-/PDF-Ergänzung
Folgebaseline übernommen und Fall6 zur unabhängigen Web-Änderung vorbereitet.


## 16. November 2026 – Runde beendet, Schließschutz-Auswertung offline korrigiert

Fall6: Nutzer änderte den vereinbarten Testtitel in Citavi Web; SDK-Sync
beobachtet. Staler Auftrag mit ALTWERTKONFLIKT vor Journal/Mutation abgewiesen.
Testtitel anschließend durch einen neuen altwertgeprüften Einzelauftrag einmal
zurückgesetzt und gespeichert;60Titel, SDK sauber. Vollständige Metadaten
gleich außer eigenem ModifiedOn. ShortTitle ist die exakt erwartete abgeleitete
Titeländerung und wurde beim Vergleich eng geprüft. Ein erster Hilfsabgleich
verlor XML-Whitespace und stoppte vor jeder Mutation; verlustfreies Einlesen
behob diese Vergleichsartefakte. Alte Projektion/Fehlerlog erhalten.

Fall11: Upload bei frischer Worker-Prüfung bereits beendet; phase-missed,
disableInvoked=false, networkFaultAttempted=false, workerExited/Identity=true.
Kein Enable/Disable-Versuch, keine Recovery-Quittung notwendig, kein Retry.
Import abgeschlossen, genau ein zusätzlicher Testtitel/eine PDF-Location;
sonstige Metadaten unverändert,61Titel/SDK sauber. PDF-Eingabe1641057Bytes.
Kein bestandener Netzausfall während Upload. Nutzer verzichtet ausdrücklich
auch auf Fall12; dieser wurde nicht gestartet. Bindende Dispositionen separat
festgehalten; Roh-Lauf stoppt bei fehlender Pre-Crash-Rücklese, ohne Dispatch.
Controller-Lock frei, Nutzer bestätigte Brückenfenster geschlossen.
Fall4 fehlgeschlagen/Risiko akzeptiert; Fall12 ausgelassen; beide niemals Pass.
Fall5 behält ursprüngliche Fehlklassifikation plus späteren Schließschutzbeleg.
G4/G5 bleiben offen, Original unverändert gesperrt.

Gezielte Offline-Korrektur nur im Diagnosecontroller: close-attempting ist ein
Zwischenzustand. Auf den terminalen Beleg innerhalb derselben5s-Grenze warten;
alle bisherigen Erfolgsbedingungen bleiben erforderlich. Kein neuer SDK-Auftrag,
keine zusätzliche Frist oder Produktionsverzögerung. Repro mit alter Quelle
schlägt erwartungsgemäß fehl.10neue Regressionen für nächsten/späteren Abschluss,
fehlenden Abschluss, terminale Ablehnung und fremde Control-ID; je nur ein
Import. G4Session292Prüfungen. Archivhelfer nimmt außerdem die separat
gespeicherten Nutzerdispositionen unverändert/hashgebunden mit;2Regressionen,
G4Archive74Prüfungen. Alle Prozess-/Adapteraufrufe dieser Tests inert.

Abschlusslauf Test-Bridge.ps1, WindowsPowerShell5.1: **1691 PASS, 0 SKIP,
Exit0**. Sechs Eingabedateien vorher/nachher SHA256-identisch. Log-SHA256
`b9dc2b533d7d9cbb68ec5fabe1d7f4c32072486ae76e2e5dade69ca84a70809a`. In Repository-Kopien bleiben unveränderte
Zeilenbytes erhalten; logischer Quelltext gleich zum geprüften Arbeitsstand.
Kern6c396aa2…/Upload4eb80a25… unverändert. Kein neuer Live-Lauf/Pass durch diese
Korrektur. Der neue Controller ist noch nicht live abgenommen; der alte
Live-Beobachterbeleg bleibt davon unabhängig erhalten.


Abschlussbereitstellung: Runde und bisheriger Diagnosebuild ausschließlich
verschoben, insgesamt53Dateien gegen SHA256-Manifeste unabhängig geprüft.
Nutzerdispositionen zu4/12 ausdrücklich mit archiviert, Rohbelege unverändert.
Neue Diagnose direkt aus Repository erstellt, kompiliert und nicht gestartet:
Build `344e003bc11231ecb9e8a11d04f3602ce4e62a9d0be828c7efe1d14ffec80383`. Drei bereitgestellte Helfer textgleich
zum Repository (BOM ausgenommen). Kein neuer Plan/Run/Entscheid angelegt,
kein Startarchiv als frisch ausgegeben. Original unverändert gesperrt.


## 16. November 2026 – ausschließlich neuen PDF-Netz-Einzelversuch vorbereitet

Expliziter Nutzerauftrag: separaten Fall11 mit größerer PDF vorbereiten,
kein Live-Start und kein Verzicht auf den fehlenden Netzausfallnachweis.
StartCase11 verlangt61Ausgangstitel/11PDFs, einen frischen gebundenen Snapshot
und ein höchstens2h altes Archiv mit exakt denselben IDs/PDF-Bytezuordnungen.
StartCase3 bleibt59/9 und behält seine bisherige Fallreihenfolge. Profil,
Entscheidungsdatei und CLI müssen übereinstimmen. StartCase11 erzeugt nur
Fall11, höchstens einen neuen Titel und eine Netzunterbrechung; keine
Prozessbeendigung, anderen Fälle oder automatische Wiederholung. Alte
Anfragen/Belege werden nicht erneut versandt oder verändert.

Neue Datei G4-Upload-25MiB.pdf:25167327Bytes, davon24MiB echte unkomprimierte
RGB-Bilddaten. Eigenständiger PS5-Generator, CreateNew, kein SDK/Python/Node
für die Erzeugung erforderlich. Keine Skripte/Formulare/Verschlüsselung.
Pypdf strict=True und pdfinfo unabhängig geprüft, Poppler gerendert und
visuell geprüft. Kein künstliches Warten und keine zusätzliche Netzsteuerung.
Verkleinerung durch Citavi oder langes Uploadfenster werden nicht garantiert.
Alte G4-Timeout.pdf und ihr Hash bleiben unverändert. Neue Quelle/Pfad/Hash
sind im Plan gebunden; fremder Pfad oder geänderte Datei blockieren Dispatch.

Gegenreview fand vor Bereitstellung einen Fehler im neuen Frame-Guard:
Observer.referenceCount ist dynamisch, kein Startbestand. Behoben: aktuelle
Zahl wird aus hash-/projekt-/pfadgebundener gepeicherter Folgebaseline bestimmt
und exakt mit dem Observer verglichen. Vor Einzel-Dispatch61, nach Rootreview
61oder62 entsprechend tatsächlichem geprüften Ausgang; niemals pauschaler
Zahlenbereich als Ersatz für genaue Übereinstimmung. Obergrenze62 bleibt.
Für den Einzelfall außerdem aktiver Trace mit exakt61anfänglich verfolgten
Referenzen. Legacy-Frame-Default bleibt wie zuvor ohne neuen Zahlzwang;
Legacy-Run bindet seine59bis62an jeweilige Baseline und erlaubt nachvollzogenen
neuen Startbestand nach explizitem Absturz-Rebind. Keine Observer-/Kernänderung.

Regressionen: Ablauf341, Entscheidungen43, Archivbindung22, PDF26. Reale
Frame-Prüfung mit live62/tracked61, falschem Startbestand, falscher Livezahl,
Legacy-Neustart sowie manipuliertem/fremdem Snapshot. Genau ein Import,
kein zweiter bei Resume, keine Kill-/Fremdfälle, alte Profilentscheidungen
für11 abgewiesen. Erster Testaufbau kollidierte mit PowerShells case-insensitiver
Refs-Variablen; lokale Fixture-Zeit und leerer erster Aufrufzähler wurden
ebenfalls korrigiert. Diese Fehler stoppten reine Tests, keine Live-Aufträge.

Zusammenhängender Test-Bridge.ps1-Gesamtlauf unter WindowsPowerShell5.1:
**1776 PASS,0SKIP,Exit0**. Elf Eingabedateien vorher/nachher SHA256-identisch.
Log-SHA256 `ac92a1f4d8b4204db5097ab71ed0d924ea85bb2e3cb648b932bbaf36a0ec753a`. Unveränderte Zeilenbytes beim
Repository-Übernehmen erhalten, logischer Quelltext identisch zum geprüften
Arbeitsstand. Kern6c396aa2…/Upload4eb80a25… unverändert. Noch keine neue
Live-Abnahme, keine G4-/Originalfreigabe. Neue vollständige Archiv-/SDK-Bindung
erst nach manuellem Start der neu erzeugten Diagnose; CRC/11Archiveinträge
bereits rein lesend geprüft.


### Zusätzlicher Archivierungsbefund während der Bereitstellung

Die erste Bereitstellung hielt vor jedem Verschieben an: ein älteres ready.json
enthält controllerId, aber keine controllerStartedUtc. Windows hatte diese PID
inzwischen an einen anderen Prozess vergeben. Unveränderte lease.json enthält
die ursprüngliche Startzeit. Archivhelfer ergänzt jetzt ausschließlich bei
unknown/fehlender Controllerstartzeit die Prüfung gegen exakt dieselbe
Token-/Fault-/Projekt-/Sitzungs-gebundene Lease mit gleicher Controller-ID.
Nur deren alte Startzeit darf die PID-Wiederverwendung bestätigen. Fehlende
Startzeit, fremder Token oder weiterhin lebender/unbekannter Prozess blockieren
weiter. Keine Prozessbeendigung, kein Ignorieren von PIDs/Namen, keine Rohänderung.

Vier zusätzliche Regressionen; gesamte gezielte Archivsuite78Prüfungen bestanden
(vorher74). Diese eng begrenzte Helferkorrektur erfolgte nach dem1776er
Gesamtlauf; kein weiterer vollständiger Gesamtlauf nach dieser Änderung
behauptet. Der finale Archivhelfer wurde mit allen78seiner Prüfungen geprüft.
Kern/Upload und übriger geprüfter Einzelprofilcode unverändert.


Einzelprofil-Bereitstellung abgeschlossen: bisheriger ungestarteter Diagnosebuild
mit5Dateien ausschließlich verschoben und alle5Hashes nachgeprüft. Neues
Makro aus Repository erzeugt/kompiliert, nicht ausgeführt:
Build `3475d4251ad8e8daf3a149006779187f4e9111a031b60ec23635f62123694272`. Drei Hilfsskripte textgleich (BOM ausgenommen).
Frisches Nutzerarchiv und alte PDF unverändert, neue PDF per SHA256 gebunden.
Kein neuer Plan/Run/Entscheid erzeugt; diese werden erst nach manuellem
Makrostart mit neuer Sitzung vorbereitet. Kein SDK-Schreibauftrag/Netzeingriff.


## 17. November 2026 – echter PDF-Netzausfall und Abschlussbereinigung

Einzelprofil11 vom Nutzer ausdrücklich gestartet,61Titel/11PDFs und frisches
Archiv exakt gebunden.25167327Byte-Prüfdatei. Tatsächliche Abschaltung während
SDK-Upload: Go09:12:41.660Z, Disabled09:12:43.121Z (1461ms), eigener Upload
danach um09:12:55.407Z noch pending; Fehlerantwort09:12:55.505Z, Ende der
beobachteten Pending-Phase09:12:59.274Z. WLAN-Rückkehr09:13:08.082Z bestätigt,
Worker-Exit/Identität und gezielter Adapter Up verifiziert. Kein Retry.

Erwarteter negativer Ausgang: import und upload unknown-after-sdk-attempt,
Task FaultedAndHold/NotConnectedToCloud. Neuer Titel im SDK behalten, zwei
ungespeicherte Änderungen; versuchte Location-ID journalisiert, im Export noch
keine neue Location. Quelle und Stagingkopie mit identischem SHA256 erhalten.
Alle bisherigen61Metadaten unverändert; unabhängige Nutzerprüfung in Citavi
Web: neuer Testtitel fehlt. Kein Importerfolg behauptet und nichts automatisch
zurückgenommen/gelöscht. Fehlerzustand damit konkret eingegrenzt.

Nutzer entfernte ausschließlich den neuen synthetischen Testtitel im Citavi-
Programm und speicherte. Abschließender neu gebundener Nur-Lese-Abgleich:
61Titel, SDK dirty=false, unsavedChangesCount=0, Schreibcheckbox aus.
Metadatenvergleich gegen Ausgangsstand **0Abweichungen**, keine fehlenden/
zusätzlichen Titel-IDs; alle11vorhandenen PDF-Zuordnungen und Cache-Datei-
SHA256 unverändert. Nur ProjectUserSettings als UI-/Transportabweichung.
Keine neue Störung/Importwiederholung, Kern/Upload unverändert.

Runde endet all-required-facts-collected-no-gate-release. Das ist ein
Nachweis für ehrliches Fehlerverhalten beim unterbrochenen Upload, kein
erfolgreicher PDF-Import und keine pauschale G4-/Originalfreigabe. Frühere
akzeptierte Risiken und noch separat zuzuordnende Web-Belege bleiben sichtbar.
Computer Use wurde nur lesend zum Auffinden des Eintrags verwendet, keine
UI-Eingabe durch den Agenten. Claude nicht gestartet/nichts an Claude gesendet;
externe Reviews startet ausschließlich der Nutzer selbst.


Abgeschlossenen Einzelversuch ausschließlich verschiebend archiviert,
12Dateien unabhängig gegen SHA256-Manifest geprüft. Antworten/Journale,
Staging-PDF und SDK-Snapshots bleiben unverändert unter ihren ursprünglichen
Sitzungspfaden; Fall-/Planbelege werden über Archivmanifest zugeordnet.
Kein aktiver Lauf/Plan und keine aktive Brücke, keine erneute Bereitstellung
oder neue Testausführung. Nur Dokumentation geändert, keine neue Testsuite
erforderlich. Aktueller Gesamtindex kennzeichnet historische separate Web-
Zuordnung1/10/13/14 weiter offen; aktuelle Teilfakten ersetzen diese nicht.
