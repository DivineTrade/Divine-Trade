# DivineTrade – Community-Highlight-Regeln (kanonisches Format)

Highlight-Regeln werden als Community-Rule-Pack mit `schemaVersion: 2` gespeichert. Modifier-Bedingungen verwenden ausschließlich offizielle Trade-Stat-IDs (`tradeStat`), keine Clipboard-Textmuster (`mod`). Die Zuordnung von Clipboard-Modifikatoren zu Trade-IDs und die Umrechnung von Werten übernimmt `CanonicalStatResolver` mit dem ausgewählten `TradeStatCatalog`.

## Dateien und Bearbeitung

Die mitgelieferten Regeln liegen in `Core/data/community-rules.json`. Persönliche Regeln werden in der Anwendung über den Community-Regel-Editor verwaltet. Bestehende persönliche Dateien im alten Schema müssen vor der Verwendung in das kanonische Format konvertiert werden; ein Schema-v1-Import wird abgelehnt.

## Beispiel

```json
{
  "schemaVersion": 2,
  "packId": "example.personal",
  "packVersion": "2026.12.27.1",
  "title": "Meine Regeln",
  "gameVersion": "1.0",
  "reviewedAt": "2026-12-27",
  "description": "Beispiel für kanonische Trade-Werte",
  "sources": [],
  "rules": [
    {
      "id": "example-surrounded",
      "title": "Constricting Command · Surrounded",
      "category": "crafting-base",
      "enabled": true,
      "reviewStatus": "personal",
      "reviewNotes": "Persönliches Beispiel",
      "evidence": [],
      "reason": "Kanonischer Unique-Modifikator",
      "when": {
        "all": [
          { "itemClass": ["Helmets"] },
          { "rarity": ["Unique"] },
          { "tradeStat": { "id": "explicit.stat_2267564181", "max": -4 } }
        ]
      }
    }
  ]
}
```

Die Stat-ID entspricht dem offiziellen Trade-Filter für den Surrounded-Modifikator; die Grenze `-4` steht in Trade-Einheiten. Prüfe bei neuen Regeln die jeweils aktuelle Katalogzuordnung.

`tradeStat` unterstützt `id`, `min`, `max`, `kind`, `source`, `minTier` und `maxTier`. Die Zahlenwerte stehen in **kanonischen Trade-Einheiten**. Für Gruppen stehen `all`, `any`, `not`, `none`, `if`, `count` und `weightedSum` zur Verfügung. Weitere Item-Eigenschaften wie `itemClass`, `rarity`, `baseType` und `itemLevel` bleiben eigenständige Bedingungen.

Bei unbekannter Modifier-Quelle wird eine quellengebundene Regel nicht stillschweigend als `ordinary` gewertet. Stattdessen gilt das Ergebnis als nicht sicher bestimmbar.

Die Felder des öffentlichen JSON-Formats sind in `Core/data/community-rules.schema.json` dokumentiert. Die zentrale C#-Definition `RuleOperators` beschreibt Operatorformen, auswählbare Gruppen, Werteoptionen und Grenzwerte. Editor, Laufzeit-Compiler und Trade-Vorschau greifen darauf zu. Ein Regressionstest vergleicht die Definition mit dem JSON-Schema. Die eigentliche Auswertung erfolgt ausschließlich durch den C#-Compiler der Regeln; die Python-Tools prüfen das Release-Format und die historischen normalisierten Testfälle. Bei ungültigen oder nicht unterstützten Bedingungen wird die Regeldatei abgelehnt.

Inspector und Regel-Editor verwenden denselben `GameCatalogs.Default`-Snapshot der lokalen Spielmetadaten und dieselbe `ItemAnalysis` für Clipboard-Tests. Der offizielle Trade-Katalog wird aus der mitgelieferten JSON-Datei geladen; falls sie fehlt oder beschädigt ist, wird der eingebettete Katalog in der Core-Assembly verwendet. Fehlende optionale Kataloge deaktivieren nur die jeweils betroffene Funktion, nicht die Clipboard-Erkennung. Lokale Einstellungen, Community-Updates und persönliche Rules bleiben davon getrennt.

## Updates und persönliche Regeln

Das mitgelieferte Paket benötigt eine vierteilige numerische Version im Format `JJJJ.M.T.Revision`. Bei einer Veröffentlichung muss sie höher als die letzte veröffentlichte Version sein. `deletedRuleIds` gehört nur in die persönliche Datei. Für die manuelle Update-Funktion erzeugt `python tools/build-community.py` ein Paket mit Regeln und Profilen in `artifacts/DivineTrade-community.json`.

Persönliche Regeln haben bei gleicher ID Vorrang. Neu hinzugekommene IDs werden im Speicher ergänzt, sofern sie nicht persönlich gelöscht wurden. Bei flachem Angriffsschaden („Adds X to Y … Damage to Attacks“) beziehen sich Min und Max auf den Mittelwert von X und Y. Pseudo-Werte haben keine Affixquelle und keinen Tier.
