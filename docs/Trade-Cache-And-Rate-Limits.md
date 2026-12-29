# Trade-Anfragen und Mod-Zuordnung

## Vergleich mit Exiled Exchange 2

Geprüfter [EE2-Stand a025aeb](https://github.com/Kvan7/Exiled-Exchange-2/tree/a025aebee21c7cda8076186806df482bba791204/renderer). Relevant waren die Dateien `src/web/price-check/trade/common.ts`, `RateLimiter.ts`, `pathofexile-trade.ts`, `src/web/price-check/PriceCheckWindow.vue`, `src/parser/stat-translations.ts` und `public/data/en/stats.ndjson`. Lizenzhinweis in [EE2-MIT.txt](EE2-MIT.txt).

## Rate Limits

In `data/trade-rate-limits.json` stehen die Vorgaben für die Trade-Abfragen. Die App liest sie beim Start. Änderungen an der Quelldatei erfordern einen neuen Build.

| Schlüssel | Standard | Bedeutung |
| --- | ---: | --- |
| initialSeconds | 5 | Je eine Anfrage pro Zeitfenster für Search und Fetch, bis der Server Kontingente liefert |
| latencySeconds | 2 | Zeitpuffer je Serverfenster und Retry-After |
| queueThresholdMs | 1500 | Kürzere Wartezeiten vor der Suche wartet die App ab. Ab diesem Wert erscheint der Countdown |
| retryFallbackSeconds | 120 | Ersatzsperre bei HTTP 429 ohne verwertbares Retry-After |
| deniedSeconds | 120 | Sperre bei abgelehntem Zugriff oder Redirect |
| invalidRequestSeconds | 30 | Mindestpause bei weiteren 4xx-Fehlern |
| serverErrorSeconds | 60 | Mindestpause bei Serverfehlern |

Search und Fetch haben separate Zähler. Mehrere IP- und Account-Fenster gelten gleichzeitig. Die App berücksichtigt den letzten zulässigen Slot und übernimmt höhere Serverzähler. Vor einem neuen POST prüft sie auch das Fetch-Kontingent. Die bisherigen zusätzlichen globalen Grenzen von sechs Anfragen pro Minute und zwanzig in fünf Minuten sowie die feste POST-Pause von zehn Sekunden entfallen.

DivineTrade behält eigene Schutzfunktionen. Eine Anfragefolge läuft zur Zeit. Serverstrafen und Retry-After gelten für beide Wege. Die App speichert die Fristen in `pricing-budget.json`, ruft höchstens zehn Listings pro Detailabfrage ab und wiederholt fehlgeschlagene Anfragen nur auf Benutzereingabe. Fünf Minuten lang können passende Ergebnisse und Such-IDs im Arbeitsspeicher wiederverwendet werden. Die optionale persönliche Suchhistorie ist unabhängig davon.

## Zuordnung bei mehrdeutigen Modifikatoren

`data/trade-stat-overrides.json` enthält die technischen Zuordnungen. `contextRules` hat Vorrang. `collisionRules` trennt gleichlautende Mods nach Gegenstandskategorie, Basis, Seltenheit, Unique oder Ursprung. `alternativeStats` verknüpft bestätigte gleichwertige IDs als Count-Gruppe mit mindestens einem Treffer, etwa bei Runic Ward und Delirium Fog. Bei Grip of Kulemak muss die Unique-Identität ausgewählt sein. `basePrefixes` steuert die Anpassung des Trade-Basisnamens bei Exceptional Body Armours.

| Mod | Fokus | Stab | Zauberstab |
| --- | --- | --- | --- |
| #% more Spell Damage | 3217704906 | 2886964002 | 586295982 |
| #% more Spell Fire Damage | – | 2819922232 | 1727490735 |

Die Zahlen sind die Hashes hinter `stat_`. Die Quelle bestimmt das Präfix. Bei einer nicht überprüften neuen ID oder unbekanntem Kontext bleibt die Auswahl offen. EE2 enthält auch Spezialfälle für Skill-IDs, Keystone-Optionen und alternative Textfassungen. Der Core unterstützt nur seine validierten Stat-Typen und den lokalen Katalog. Eine vollständige Gleichheit aller Parser- und API-Pfade ist nicht belegt.

Nach einem Ligawechsel die JSON-Dateien gegen den neuen Trade-Katalog prüfen. Neue Marktannahmen gehören in die Community Rules. Eine technische ID-Zuordnung sollte auch bei ausgeschaltetem Highlight korrekt bleiben.
