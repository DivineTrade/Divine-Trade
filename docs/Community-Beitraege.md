# DivineTrade · Guides, Regeln und Community-Updates

**Eine Suche kann vielen Guides dienen.** Wenn zwei Guides dieselben Tablet-Bedingungen brauchen, verknüpfen wir eine Regel mit beiden Guides. Ändert sich eine Bedingung, bekommt die Variante eine eigene Regel. So bleibt jede Handelssuche nachvollziehbar.

## Beispiel und Datenmodell

Die Namen und Zuordnungen illustrieren den Ablauf. Das mitgelieferte Paket verknüpft Fubguns vorhandenen Guide mit der Expedition-Regel. Für die eigene Abyss-Suche gibt es noch keine bestätigte Guide-Quelle.

```mermaid
flowchart TD
    C1["Creator XY"] -->|veröffentlicht| A["Abyss Mapping"]
    C1 -->|veröffentlicht| E["Expedition Mapping"]
    C2["Fubgun"] -->|veröffentlicht| G["Grand Expedition"]
    A --> R1["Gemeinsame Tablet-Suche"]
    E --> R1
    G --> R1
    A --> R2["Abyss-Variante mit Depths"]
    G --> R3["Weitere Expedition-Regel"]
    P["PoEAcademy"] -->|beigetragen| R1
    K["Alex"] -->|beigetragen| R2
    P -->|beigetragen| R3
```

| Ebene | Speicherung | Beziehung |
| --- | --- | --- |
| Profil | `data/creators.json` | Dauerhafte ID, Name und optionale Socials. Eine Person kann beide Rollen übernehmen. |
| Guide | `strategies[]` in `data/community-rules.json` | Titel, URL, eigene ID und optional `creatorId` für den Guide-Autor. |
| Regel | `rules[]` im selben Paket | `creatorId` bezeichnet hier den Contributor. `strategyIds` enthält bis zu 16 Guide-IDs. Regeln ohne Guide bleiben möglich. |

Alte Regeln mit `strategyId` bleiben lesbar. Beim Bearbeiten der Guide-Auswahl schreibt der Editor `strategyIds`. Keine Rückschlüsse auf die Urheberschaft aus einem Guide-Link oder dem Namen der Person, die den PR geöffnet hat.

## Was Spieler sehen

1. Item mit **Ctrl+D** prüfen. Das Overlay zeigt einen Treffer auch dann nur einmal pro Regel, wenn mehrere Guides dieselbe Suche nutzen.
2. Über das Symbol fahren. Die App sammelt alle Guides der passenden Tablet-Regeln, entfernt doppelte IDs und sortiert nach Titel, dann Autor und ID. Die konkreten Gründe stehen im Tooltip der Überschrift.
3. Einen Guide öffnen und das externe Ziel bestätigen. Bei mehreren passenden Regeln über die Tabs die gewünschte Handelssuche auswählen. Die Suchbedingungen der einzelnen Tabs bleiben getrennt.

> **This tablet is relevant to at least one popular mapping strategy:**
>
> - 📖 Abyss Mapping – Creator XY ↗
> - 📖 Expedition Mapping – Creator XY ↗
> - 📖 Grand Expedition – Fubgun ↗
>
> *You see this because it was contributed by PoEAcademy · YouTube ↗*

Das Beispiel zeigt einen Treffer der gemeinsamen Regel. Trifft zusätzlich die Abyss-Variante, bleibt „Abyss Mapping“ einmal sichtbar und Alex erhält eine eigene Quellenzeile. Ohne Zuordnung erscheint die Paketquelle. „Popular“ ist hier eine redaktionelle Bezeichnung, keine gemessene Nutzung.

## So entsteht ein Beitrag

**Im Editor** mit Ctrl+Alt+R eine Regel auswählen. Unter „Context & Preview“ ist der Contributor standardmäßig Anonymous. Bei Bedarf eine nicht authentifizierte Zuordnung explizit auswählen und passende Guides verlinken. Mit „+ Guide“ einen YouTube- oder Maxroll-Link und den Guide-Autor hinterlegen. „Test clipboard“ prüft den aktuellen Entwurf in der ausgewählten Liga. Save speichert lokal.

**Eine Regel teilen** über „Share rule…“. In der Vorschau stehen die Regel, ihre Quellen, verknüpfte Guides und beteiligte lokale Profile. Namen, Links und Notizen vor der Weitergabe prüfen. Contributor-Namen sind keine authentifizierten Identitäten. „Save rule…“ speichert eine Datei für Discord. „Manage packs → Export“ ist weiterhin die vollständige Konfiguration.

**Mit GitHub** öffnet „Suggest on GitHub“ einen vorausgefüllten Entwurf. Die Daten gehen beim Öffnen an GitHub und können im Browserverlauf stehen. Das Issue wird erst beim Absenden öffentlich.

**Für Maintainer** unter Actions → Review rule proposal → Run workflow die Issue-Nummer eingeben. Im Artefakt liegt candidate.json. Über „Add shared rule“ als deaktivierten Entwurf prüfen. Autor, Links, Spielversion und Treffer anhand eines Beispielitems kontrollieren. Für die Freigabe bestehende öffentliche IDs prüfen oder ein neues Profil in data/creators.json anlegen und die lokalen IDs in der Regel und in Guides ersetzen. Regel und Profil gemeinsam per PR einreichen. Der Workflow schreibt keine Änderungen ins Repo.

**Ohne Konto** kann man die Datei über einen selbst gewählten Kanal weitergeben. Der Empfänger verwendet „Add shared rule…“. Die neue Regel ist deaktiviert, bei einer bereits vergebenen Regel-ID entsteht eine Kopie. Bestehende Regeln werden nicht ersetzt. Nach der Prüfung aktivieren und Save wählen. Ein öffentliches Einreichungsformular ohne Konto ist noch nicht eingerichtet.

## Zwei getrennte Veröffentlichungen

| App | Community-Daten |
| --- | --- |
| Programmcode, UI, Parser, Updateformat | Regeln, Guide-Verweise und zentrale Profile |
| Windows-Build mit eigener App-Version | Eine Datei `DivineTrade-community.json` mit eigener `packVersion` |
| Enthält eine Offline-Grundversion | Kann unabhängig davon aktualisiert werden |

### Für Maintainer

1. `Core` ist das GitHub-Repo-Root. Für jede Datenänderung die `packVersion` auf `Jahr.Monat.Tag.Revision` erhöhen, auch bei reinen Profiländerungen. Veröffentlichte Profil-IDs beibehalten.
2. Beim PR prüft **DivineTrade community data** das Schema, die Referenzen und den Mod-Katalog. Anschließend erzeugt und prüft der .NET-Lader das einzelne Datenpaket. Änderungen nur an den beiden JSON-Dateien benötigen keinen Windows-Publish.
3. Nach dem Merge unter **Actions → DivineTrade community data → Run workflow** den Default-Branch auswählen. Ausschließlich dieser manuelle Lauf veröffentlicht das Asset unter `community-v1`. Das Repo muss dafür GitHub Releases und Schreibrechte des Release-Jobs erlauben. Die öffentliche Download-Adresse muss ohne Anmeldung erreichbar sein.
4. Eine fachlich falsche Veröffentlichung durch eine korrigierte, höhere Datenversion ersetzen. Das nächste App-Release nimmt die aktuellen Quelldaten als Offline-Stand mit.

### Für Nutzer

Bei aktivierten Regelupdates prüft DivineTrade nach Abschluss der Ersteinrichtung beim Start und alle 16 Stunden die öffentliche Regeldatei auf GitHub. Das überträgt keine Itemdaten. Das vollständige JSON wird geladen, die neuere kompatible Version lokal vorgemerkt und beim nächsten Start aktiv. Bei Netzausfall bleibt die vorhandene Version nutzbar. Ist die Datei beschädigt, prüft die App die vorherige Fassung und danach die mitgelieferte Version.

Für manuelle Updates gibt es **Community rules → Install update…** mit der Release-Datei. Ein lokaler Build kann mit `-p:CommunityRepository=OWNER/REPO` an die öffentliche Quelle gebunden werden. **Import** dient weiterhin persönlichen Regelpaketen.

Die persönliche Datei bleibt unverändert. Bei gleicher ID hat die persönliche Fassung Vorrang, auch bei alten Vollkopien. Neue Regel- und Guide-IDs werden ergänzt. Für einen vollständigen Wechsel auf die aktuellen Defaults vor dem Reset die persönlichen Regeln exportieren. Der Updater prüft Format, Version, Spielkompatibilität und Referenzen. Er vertraut dem konfigurierten GitHub-Repo über HTTPS. Eine separate Signaturprüfung ist nicht enthalten.

## Zeitliche Gültigkeit

Unter „Active“ stehen Always, One league und First days of a league zur Wahl. Die zuletzt genannte Option schlägt 14 Tage vor. Den tatsächlichen Ligastart in UTC angeben. Fehlende oder ungültige Daten verhindern das Speichern. Ohne Zeitangabe bleiben bisherige Regeln dauerhaft gültig.

Bei Guides kann die Redaktion dasselbe optionale Feld direkt im Regelpaket setzen. Beispiel mit fiktivem Ligastart

```json
{"validity":{"league":"Example","startUtc":"2026-01-01T18:00:00Z","days":14}}
```

Der Start zählt mit, der Endzeitpunkt nicht. Bei abgelaufenem Guide bleibt die Regel selbst aktiv, falls ihre eigenen Bedingungen noch gelten. Das Liga- und Zeitfenster wird bei jeder Inspektion und beim Clipboard-Test geprüft. Die App-Version vor 0.6.3.77 unterstützt diese Felder nicht.

## Vorbilder

- [Path of Building PoE2](https://github.com/PathOfBuildingCommunity/PathOfBuilding-PoE2/blob/dev/CONTRIBUTING.md) empfiehlt nachvollziehbare Beispiele und reproduzierbare Prüfschritte.
- [NeverSink PoE2](https://github.com/NeverSinkDev/NeverSink-Filter-for-PoE2/releases) veröffentlicht Anpassungen für die laufende Wirtschaft, darunter Tablet-Einstufungen.
- [Microsoft Forms](https://support.microsoft.com/en-us/forms/share-a-form) bietet eine öffentliche Antwortoption für den vorgeschlagenen Einreichungsweg.
