# Creator-Zuordnung

Im Regeleditor eine Regel auswählen. Unter „Contributor, guides & alerts“ steht das Feld Contributor. PoEAcademy ist mit dem angegebenen YouTube-Kanal hinterlegt. Die Auswahl Unassigned entfernt die Zuordnung. Save übernimmt alle Änderungen. Die Zuweisung ist freiwillig und ändert keine Suchbedingungen.

Mit + Profile einen Namen und optional HTTPS-Profiladressen für YouTube, Twitch, X oder Patreon eintragen. Add and assign fügt das Profil dem aktuellen Regelpaket hinzu. Edit profile ändert ein eigenes Profil für alle verknüpften Regeln. Der mitgelieferte Eintrag ist schreibgeschützt.

Der Hinweis zeigt die Zuordnung und die angegebenen Plattformen. Ein externer Link öffnet sich erst nach Bestätigung. Ohne Creator erscheint die Paketquelle. Die Zuordnung ist keine Bestätigung der Urheberschaft.

Eigene Profile werden im persönlichen Paket gespeichert. Export nimmt nur verwendete Profile mit. Ein vollständiger Reset oder ein Import ersetzt die Profilliste zusammen mit dem Paket. Vorher sichern. Ältere Builds kennen die optionalen Felder creators und creatorId nicht und können Pakete mit diesen Angaben ablehnen.

## Zentrale Liste pflegen

1. Bei einer eingereichten Regel Anzeigenamen und Profiladressen prüfen. Ein vorhandenes Profil anhand der URL wiederverwenden.
2. Neue Profile in `Core/data/creators.json` ergänzen. Eine stabile ID mit Kleinbuchstaben, Zahlen, Punkt oder Bindestrich vergeben. Das Präfix `local-` bleibt persönlichen Profilen vorbehalten. Bereits veröffentlichte IDs beibehalten.
3. Im Regelpaket die freigegebene `creatorId` setzen. Bei einer übernommenen lokalen Regel die lokale ID durch die zentrale ersetzen. Ein Guide allein belegt keine Urheberschaft.
4. Im Verzeichnis Core den Befehl `python tools/check-community-rules.py --catalog data/trade-stats.en.json` ausführen. Danach die Datenversion erhöhen und den separaten Community-Workflow ausführen.

Beim Build und Publish wird die Liste als data/creators.json kopiert und zusätzlich als Rückfallversion eingebettet. Nach einem Update liest die App beim nächsten Start die Liste ein. Ein Reset persönlicher Regeln ist dafür überflüssig. Lokale Profile sind im Dropdown mit „local“ gekennzeichnet. Bei einer Namensüberschneidung bleibt die alte Zuordnung erhalten. Die zentrale Zuordnung kann im Editor explizit gewählt werden.


[Mehrere Guides und unabhängige Updates](Community-Beitraege.md)
