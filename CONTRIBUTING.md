# Zum Projekt beitragen

Kleine Änderungen mit reproduzierbaren synthetischen Fällen sind am hilfreichsten.

- Keine echten Literaturprojekte, Word-Dateien, Volltexte, Sitzungen, Nutzerpfade oder Journale in Issues und Pull Requests übernehmen.
- Fehler mit Citavi-Version, Windows-/PowerShell-Version, Operation, erwartetem Verhalten und einem anonymisierten Minimalfall beschreiben.
- Bei neuen Schreibbefehlen Projekt-/Sitzungsprüfung, Altwertprüfung, Journal vor der Mutation, Sollwertkontrolle und Fehler-/Kompensationstests mitführen.
- Clientänderungen über die echten XML-Nutzlasttests prüfen. Nur eine erfolgreiche C#-Kompilierung erkennt keine verlorene PowerShell-Nutzlast.
- Bestehende Projektkopien und ihre IDs nicht in Test-Fixtures übernehmen. Tests nutzen flüchtige SDK-Projekte und einen synthetischen Dateiprotokoll-Server.
- Das Projekt steht unter der [MIT-Lizenz](LICENSE). Beiträge werden unter derselben Lizenz veröffentlicht.
