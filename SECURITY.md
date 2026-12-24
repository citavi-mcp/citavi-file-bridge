# Daten und Vertrauensgrenzen

Die Dateibrücke öffnet keinen Netzwerklistener. Ihr Laufzeitordner enthält jedoch unverschlüsselte Metadaten, Pfade, Journale und gegebenenfalls vollständige Projekt-XMLs. Er ist nur für vertrauenswürdige lokale Prozesse gedacht. Sitzungs- und Projekt-Keys sind Identitätsprüfungen, keine Authentifizierung gegen Schadsoftware unter demselben Windows-Benutzer.

Die lokale Konfiguration legt die erlaubte Datenbankdatei fest. Sie erkennt nicht von selbst, ob ein vom Benutzer angegebener Pfad ein Original oder eine Kopie ist. Deshalb muss die Einrichtung bewusst auf eine Projektkopie zeigen. Die gesonderte Cloud-Konfiguration bindet Typ, Namen und vollständige Cloud-Projekt-ID. Sie ist standardmäßig lesend. Schreibzugriffe verlangen eine ausdrücklich bestätigte Testkonfiguration und zusätzliche Laufzeitprüfungen. Ein Testnamen-Präfix beweist weder eine Sicherung noch die Herkunft eines Projekts; die Projekt-ID muss unabhängig geprüft werden.

Cloud-Änderungen können durch Citavi automatisch gespeichert werden. Die Schreibfreigabe ist daher keine Zusage, dass bis zu einem ausdrücklichen `save` nur flüchtige Daten verändert werden. SDK-Berechtigungs- und Verbindungsanzeigen sind keine globale Projektsperre oder frische Serverbestätigung. Die Prozesssperre koordiniert nur Brücken auf demselben Windows-Rechner. Gleichzeitige Änderungen anderer Nutzer und Geräte bleiben möglich.

Mit der Schreibfreigabe führt die Brücke geprüfte Pläne ohne weitere Rückfrage aus. Mit der Option **Jede Änderung einzeln bestätigen** zeigt das Brückenfenster vorher den ganzen Plan und wartet auf eine Bestätigung. Sie ist am Anfang aus. Unabhängig davon fragt es immer, bevor ein Anhang gelöscht, eine Speichersperre aufgehoben oder mit einer ungeprüften Citavi-Version geschrieben wird. Kein Auftrag an die Brücke kann die Option ändern, und die Antwort entsteht nur durch den Klick im Fenster. Die gewählte Option merkt sich die Brücke in der Datei `%LOCALAPPDATA%\CitaviFileBridge\einzelbestaetigung`. Ein Programm mit Dateizugriff unter demselben Windows-Benutzer, auch ein lokal arbeitender KI-Agent, kann diese Datei löschen. Dann ist die Option in der nächsten Sitzung aus. Prüfe das Häkchen deshalb beim Start, wenn es dir wichtig ist. Unsichtbare und richtungsändernde Zeichen macht die Anzeige sichtbar. Programme, die unter demselben Windows-Benutzer Fenster bedienen, kann sie nicht abwehren.

PDF-Quellen müssen im konfigurierten Importordner liegen. Der Import prüft Pfad, Erweiterung und Prüfsumme, aber führt keine Schadsoftwareprüfung oder vollständige PDF-Inhaltsvalidierung durch. XML-Aufträge deaktivieren DTDs/externe Resolver und verwenden begrenzte Operationen statt beliebiger Skriptausführung.

## Sicherheitslücken melden

Melde Sicherheitslücken vertraulich auf GitHub. Öffne im Repository den Reiter **Security** und wähle **Report a vulnerability**. Fehlt die Schaltfläche, eröffne ein Issue ohne Einzelheiten und bitte um einen vertraulichen Kontakt.

Beschreibe das Problem mit erfundenen Beispieldaten und nenne die Versionen von Citavi und der Brücke. Lass echte Projekte, Journale, Benutzerpfade und Projektkennungen weg.
