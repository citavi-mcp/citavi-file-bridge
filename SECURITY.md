# Daten und Vertrauensgrenzen

Die Dateibrücke öffnet keinen Netzwerklistener. Ihr Laufzeitordner enthält jedoch unverschlüsselte Metadaten, Pfade, Journale und gegebenenfalls vollständige Projekt-XMLs. Er ist nur für vertrauenswürdige lokale Prozesse gedacht. Sitzungs- und Projekt-Keys sind Identitätsprüfungen, keine Authentifizierung gegen Schadsoftware unter demselben Windows-Benutzer.

Die lokale Konfiguration legt die erlaubte Datenbankdatei fest. Sie erkennt nicht von selbst, ob ein vom Benutzer angegebener Pfad ein Original oder eine Kopie ist. Deshalb muss die Einrichtung bewusst auf eine Projektkopie zeigen. Die gesonderte Cloud-Konfiguration bindet Typ, Namen und vollständige Cloud-Projekt-ID. Sie ist standardmäßig lesend. Schreibzugriffe verlangen eine ausdrücklich bestätigte Testkonfiguration und zusätzliche Laufzeitprüfungen. Ein Testnamen-Präfix beweist weder eine Sicherung noch die Herkunft eines Projekts; die Projekt-ID muss unabhängig geprüft werden.

Cloud-Änderungen können durch Citavi automatisch gespeichert werden. Die Schreibfreigabe ist daher keine Zusage, dass bis zu einem ausdrücklichen `save` nur flüchtige Daten verändert werden. SDK-Berechtigungs- und Verbindungsanzeigen sind keine globale Projektsperre oder frische Serverbestätigung. Die Prozesssperre koordiniert nur Brücken auf demselben Windows-Rechner. Gleichzeitige Änderungen anderer Nutzer und Geräte bleiben möglich.

PDF-Quellen müssen im konfigurierten Importordner liegen. Der Import prüft Pfad, Erweiterung und Prüfsumme, aber führt keine Schadsoftwareprüfung oder vollständige PDF-Inhaltsvalidierung durch. XML-Aufträge deaktivieren DTDs/externe Resolver und verwenden begrenzte Operationen statt beliebiger Skriptausführung.

Sicherheitsrelevante Funde mit synthetischen Beispielen melden. Keine persönlichen Projekte oder Originaljournale veröffentlichen. Es ist noch kein eigener privater Meldekanal festgelegt.
