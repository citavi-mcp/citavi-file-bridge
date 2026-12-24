# Daten und Vertrauensgrenzen

Die Dateibrücke öffnet keinen Netzwerklistener. Ihr Laufzeitordner enthält jedoch unverschlüsselte Metadaten, Pfade, Journale und gegebenenfalls vollständige Projekt-XMLs. Er ist nur für vertrauenswürdige lokale Prozesse gedacht. Sitzungs- und Projekt-Keys sind Identitätsprüfungen, keine Authentifizierung gegen Schadsoftware unter demselben Windows-Benutzer.

Die lokale Konfiguration legt die erlaubte Datenbankdatei fest. Sie erkennt nicht von selbst, ob ein vom Benutzer angegebener Pfad ein Original oder eine Kopie ist. Deshalb muss die Einrichtung bewusst auf eine Projektkopie zeigen. Die gesonderte Cloud-Konfiguration bindet Typ, Namen und vollständige Cloud-Projekt-ID. Sie ist standardmäßig lesend. Schreibzugriffe verlangen eine ausdrücklich bestätigte Testkonfiguration und zusätzliche Laufzeitprüfungen. Ein Testnamen-Präfix beweist weder eine Sicherung noch die Herkunft eines Projekts; die Projekt-ID muss unabhängig geprüft werden.

Cloud-Änderungen können durch Citavi automatisch gespeichert werden. Die Schreibfreigabe ist daher keine Zusage, dass bis zu einem ausdrücklichen `save` nur flüchtige Daten verändert werden. SDK-Berechtigungs- und Verbindungsanzeigen sind keine globale Projektsperre oder frische Serverbestätigung. Die Prozesssperre koordiniert nur Brücken auf demselben Windows-Rechner. Gleichzeitige Änderungen anderer Nutzer und Geräte bleiben möglich.

Vor jeder Änderung zeigt das Brückenfenster den ganzen Plan und wartet auf eine Bestätigung. Die Antwort entsteht nur durch den Klick im Fenster. Kein Auftrag, keine Datei und keine Antwort der KI kann sie ersetzen. Unsichtbare und richtungsändernde Zeichen macht die Anzeige sichtbar. Programme, die unter demselben Windows-Benutzer Fenster bedienen, kann sie nicht abwehren.

PDF-Quellen müssen im konfigurierten Importordner liegen. Der Import prüft Pfad, Erweiterung und Prüfsumme, aber führt keine Schadsoftwareprüfung oder vollständige PDF-Inhaltsvalidierung durch. XML-Aufträge deaktivieren DTDs/externe Resolver und verwenden begrenzte Operationen statt beliebiger Skriptausführung.

## Sicherheitslücken melden

Melde Sicherheitslücken vertraulich auf GitHub. Öffne im Repository den Reiter **Security** und wähle **Report a vulnerability**. Fehlt die Schaltfläche, eröffne ein Issue ohne Einzelheiten und bitte um einen vertraulichen Kontakt.

Beschreibe das Problem mit erfundenen Beispieldaten und nenne die Versionen von Citavi und der Brücke. Lass echte Projekte, Journale, Benutzerpfade und Projektkennungen weg.
