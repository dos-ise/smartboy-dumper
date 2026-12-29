# Save States – UI-Konzept

Status: In MAUI umgesetzt; der abschließende UI-Test auf dem SmartBoy steht noch aus.

> Klickbarer Prototyp: [`SAVE_STATES_PROTOTYPE.html`](SAVE_STATES_PROTOTYPE.html) (eigenständig, im Browser öffnen).

## 1. Rahmenbedingungen

- **SmartBoy-Adapter:** Die untere Bildschirmhälfte ist physisch verdeckt. Das gesamte Save-State-Menü liegt als **Top-Sheet** im oberen sichtbaren Bereich. Kein Bottom-Sheet, kein `ScrollView`.
- **Einstieg:** Der einzige frei zugängliche Button ist der runde Center-Button unten mittig (`●`). Er öffnet bereits das `RomMenuView` („Start ROM“). Dort kommt im Emulator-Kontext eine dritte Karte **„Save States“** hinzu.
- **Stil:** Übernahme der bestehenden Design-Tokens aus `RomMenuView`/`MainPage`: weiße Karten, `#3A6FF7` als Primärfarbe, `#1A1D29`/`#6B7080` für Text, `#EEF0F5` für Rahmen, abgerundete Ecken, gleiche Sheet-Animation.
- **Sprache der UI:** Englisch (wie der Rest der App). Dieses Dokument ist auf Deutsch.

## 2. Navigationsfluss

```
EmulatorPage (Running)
  └─ Center-Button ●
       └─ RomMenuView (Top-Sheet)
            ├─ Choose ROM
            ├─ Start Test ROM
            └─ Save States  ◄── neu (nur im Emulator)
                 └─ SaveStateView (Top-Sheet)
                      ├─ Slot auswählen
                      ├─ Save / Overwrite
                      ├─ Load (mit Bestätigung)
                      └─ Close ✕ / Back → Resume
```

- Öffnen des Save-State-Sheets pausiert die Emulation am nächsten sicheren Punkt (VBlank). `StatusLabel` zeigt **„Paused“**.
- Schließen ohne Laden setzt die Emulation fort; `StatusLabel` zeigt wieder **„Running“**.
- Nach erfolgreichem Laden schließt sich das Sheet automatisch und die Emulation läuft weiter.
- Android-Back schließt zuerst das Save-State-Sheet, dann das RomMenu, dann die Page.
- Kein zusätzlicher HUD-Button auf dem Spielbildschirm; der sichtbare Bereich bleibt sauber.

## 3. Layout

### 3.1 Hauptansicht

Das Sheet nutzt denselben Aufbau wie `RomMenuView`:

- Overlay `#73000000` über dem gesamten Screen (auch der verdeckte Bereich wird abgedunkelt).
- Sheet: `VerticalOptions="Start"`, weiß, `RoundRectangle 0,0,24,24`, Padding `16,10,16,14`, Schatten.
- Grab-Handle 38×4 (`#D8DCE6`), Header, Inhalt, Footer.
- Höhe: ausschließlich oberer sichtbarer Bereich. Die vier Slots werden als **2×2-Grid** angeordnet, damit die Höhe kompakt bleibt.

```
┌──────────────────────────────────────────┐
│                 ▁▁▁▁                     │  Grab-Handle
│  Save States                         ✕   │  Header 17 Bold
│  Paused · Pokémon Crystal                │  Subtitle 11 #6B7080
│                                          │
│  ┌──────────────────┐ ┌────────────────┐ │
│  │ [thumb] Slot 1   │ │ [thumb] Slot 2 │ │  Slot-Karten
│  │         Saved    │ │         Empty  │ │  2×2 Grid
│  │         14:32    │ │                │ │
│  │         2h 05m   │ │                │ │
│  └──────────────────┘ └────────────────┘ │  ausgewählt: blaue Border
│  ┌──────────────────┐ ┌────────────────┐ │
│  │ [thumb] Slot 3   │ │ [thumb] Slot 4 │ │
│  │         Empty    │ │         Empty  │ │
│  └──────────────────┘ └────────────────┘ │
│                                          │
│  ┌────────────────────────────────────┐  │
│  │        Save to Slot 2              │  │  Primary Button
│  └────────────────────────────────────┘  │
└──────────────────────────────────────────┘
```

**Slot-Karte (2×2):**

- Weiß, `RoundRectangle 14`, Stroke `#EEF0F5` 1.5 px, Padding 8–10.
- Links: Thumbnail 56×50 (160:144, nearest-neighbor, `RoundRectangle 8`). Leer: Fläche `#EEF1F8` mit kleinem 💾-Icon oder „—“.
- Rechts: Titel **„Slot N“** (13 Bold `#1A1D29`), darunter Status (10.5 `#6B7080`):
  - leer: **„Empty“**
  - belegt: **„Saved · 14:32“** und darunter Spielzeit **„2h 05m played“**
- Ausgewählter Slot: Stroke `#3A6FF7` 2 px, Hintergrund `#F5F8FF`, kleiner Haken `✓` oben rechts.
- Die ganze Karte ist Touchziel (mind. 44 dp hoch); kein Long-Press nötig.

**Footer-Button:**

- Leerer Slot ausgewählt: **„Save to Slot N“** (Primary, `#3A6FF7`, Height 48–52, `RoundRectangle 14`).
- Belegter Slot ausgewählt: zwei Buttons nebeneinander:
  - **„Load“** (Primary)
  - **„Overwrite“** (Secondary, transparenter Hintergrund, Primary-Border)
- Während eines laufenden Vorgangs: Buttons deaktiviert, Label **„Saving…“** bzw. **„Loading…“** mit kleinem Spinner.

### 3.2 Bestätigungen (im selben Sheet)

Bestätigungen ersetzen den Slot-Bereich, damit das Sheet nicht wächst und im oberen Bereich bleibt.

**Overwrite:**

```
┌──────────────────────────────────────────┐
│                 ▁▁▁▁                     │
│  Overwrite Slot 2?                   ✕   │
│  This replaces the snapshot from 14:32.  │
│                                          │
│  ┌────────────────────────────────────┐  │
│  │ [thumb] Slot 2 · 2h 05m played     │  │
│  └────────────────────────────────────┘  │
│                                          │
│  ┌──────────────┐  ┌──────────────────┐  │
│  │   Overwrite  │  │      Cancel      │  │  Overwrite: #E5484D
│  └──────────────┘  └──────────────────┘  │
└──────────────────────────────────────────┘
```

**Load:**

```
┌──────────────────────────────────────────┐
│                 ▁▁▁▁                     │
│  Load Slot 1?                        ✕   │
│  Your current progress will be replaced. │
│  The in-game battery save is updated to  │
│  this snapshot.                          │
│                                          │
│  ┌────────────────────────────────────┐  │
│  │ [thumb] Slot 1 · Saved 14:32       │  │
│  └────────────────────────────────────┘  │
│                                          │
│  ┌──────────────┐  ┌──────────────────┐  │
│  │     Load     │  │      Cancel      │  │  Load: #3A6FF7
│  └──────────────┘  └──────────────────┘  │
└──────────────────────────────────────────┘
```

### 3.3 Fehlerzustand

Wie im `RomMenuView`: Fehlerkarte `#FDEEEE`, Text `#E5484D`, `RoundRectangle 12`, direkt unter dem Header. Die bestehenden Slots bleiben sichtbar; der aktuelle Spielzustand bleibt unangetastet.

Beispiele:

- „Couldn't save state. Not enough storage.“
- „Couldn't load state. This snapshot belongs to a different ROM.“
- „Couldn't load state. The file is damaged.“
- „Couldn't load state. Unsupported save state version.“

## 4. Zustände und Interaktionen

| Zustand | Auslöser | Verhalten |
|---|---|---|
| **Running** | Emulator läuft | Center-Button öffnet RomMenu |
| **Paused** | Save-State-Sheet öffnet | Emulation pausiert am VBlank-Safe-Point, `StatusLabel` = „Paused“, Overlay sichtbar |
| **Slot ausgewählt** | Tap auf Karte | Karte hervorgehoben; Footer zeigt passende Aktion(en) |
| **Empty** | Kein State vorhanden | Thumbnail-Platzhalter, Status „Empty“, Aktion „Save to Slot N“ |
| **Saving** | „Save to Slot N“ | Pausiert bleiben; Spinner + „Saving…“; danach Karte mit neuem Thumbnail/Zeit/Spielzeit; Sheet bleibt offen |
| **Overwrite bestätigen** | „Overwrite“ auf belegtem Slot | Bestätigungsansicht; „Overwrite“ speichert, „Cancel“ zurück zur Slot-Liste |
| **Load bestätigen** | „Load“ auf belegtem Slot | Bestätigungsansicht mit Hinweis auf Fortschritt/`.sav` |
| **Loading** | „Load“ bestätigt | Spinner + „Loading…“; Zustand validieren, anwenden, Display/Audio zurücksetzen; Sheet schließt, Resume, `StatusLabel` = „Running“ |
| **Fehler** | I/O, Validierung, Hash-Mismatch | Fehlerkarte; aktueller Zustand bleibt erhalten; Nutzer kann anderen Slot wählen oder schließen (→ Resume) |
| **Close** | ✕, Back, Tap auf Overlay | Sheet schließt, Emulation läuft mit dem bisherigen Zustand weiter |

Wichtige Regeln:

- **Nie den laufenden Zustand bei einem Fehler verlieren:** Datei vollständig lesen, prüfen und deserialisieren, bevor `RestoreState` ausgeführt wird.
- **Pause ist an das Sheet gebunden:** Solange das Sheet offen ist, läuft die Emulation nicht weiter (auch nicht im Hintergrund).
- **Kein automatisches Schließen nach dem Speichern**, damit der Nutzer den neuen Slot sehen kann; Schließen über ✕/Back.
- **Laden schließt automatisch**, weil der Nutzer das Spiel fortsetzen möchte.
- **Busy-Sperre:** Während Saving/Loading sind Slot-Karten und Schließen deaktiviert, damit keine parallelen Vorgänge entstehen.
- **Thumbnail:** wird aus dem zuletzt sichtbaren Frame bei Pause erzeugt (160×144); bei fehlendem PNG Platzhalter.

## 5. Texte (UI-Sprache Englisch)

| Ort | Text |
|---|---|
| Sheet-Titel | `Save States` |
| Untertitel | `Paused · {ROM title}` (ohne Titel: `Paused`) |
| Slot-Titel | `Slot 1` … `Slot 4` |
| Leer | `Empty` |
| Belegt | `Saved · 14:32` / `2h 05m played` |
| Primär leer | `Save to Slot {N}` |
| Primär belegt | `Load` |
| Sekundär belegt | `Overwrite` |
| Bestätigung Overwrite | `Overwrite Slot {N}?` / `This replaces the snapshot from {time}.` |
| Bestätigung Load | `Load Slot {N}?` / `Your current progress will be replaced. The in-game battery save is updated to this snapshot.` |
| Buttons | `Overwrite`, `Load`, `Cancel` |
| Fortschritt | `Saving…`, `Loading…` |
| Fehler | siehe 3.3 |
| RomMenu-Karte | `Save States` / `Save or load a snapshot` |

## 6. Visuelle Tokens

| Token | Wert |
|---|---|
| Overlay | `#73000000` |
| Sheet-Hintergrund | `#FFFFFF`, `RoundRectangle 0,0,24,24` |
| Grab-Handle | 38×4, `#D8DCE6` |
| Primärfarbe | `#3A6FF7` |
| Text primär | `#1A1D29` |
| Text sekundär | `#6B7080` |
| Karten-Stroke | `#EEF0F5`, 1.5 px |
| Auswahl-Stroke | `#3A6FF7`, 2 px |
| Auswahl-Hintergrund | `#F5F8FF` |
| Icon-/Platzhalterfläche | `#EEF1F8` |
| Fehlerkarte | Hintergrund `#FDEEEE`, Text `#E5484D` |
| Destruktiv (Overwrite) | `#E5484D` |
| Ecken | Karten 14, Thumbnail 8, Buttons 14 |
| Touchziele | mindestens 44×44 dp |
| Animation öffnen | Fade 180 ms + TranslateY −24→0, CubicOut |
| Animation schließen | Fade 150 ms + TranslateY 0→−24, CubicIn |

## 7. SmartBoy, Accessibility und Robustheit

- **Obere Hälfte:** Sheet-Höhe wird gegen die sichtbare obere Hälfte geprüft. Falls die Höhe auf einem kleineren Gerät nicht reicht, werden Thumbnail/Abstände komprimiert, nicht gescrollt.
- **Center-Button:** bleibt einziger Einstieg; keine versteckten Gesten.
- **Back-Taste:** schließt das oberste Sheet; Android-Back darf die App nicht verlassen, solange ein Sheet offen ist.
- **Touchziele:** ganze Slot-Karte, Header-✕ (28×28 visuell, aber Trefferfläche mindestens 44×44), Footer-Buttons 48–52 dp hoch.
- **Kontrast:** `#6B7080` auf Weiß nur für sekundäre Info; Status und Aktionen nutzen `#1A1D29`/`#3A6FF7`.
- **Screenreader:** `SemanticProperties.Description` für Slot-Karten („Slot 1, saved at 14:32, 2 hours 5 minutes played“) und Buttons.
- **Haptik:** optional kurzes Feedback nach erfolgreichem Save/Load.
- **Fehlende Schultertasten:** Quick-Save/Load per L/R ist nicht Teil von Version 1, da `MainActivity` aktuell keine Schultertasten mappt. Falls gewünscht, kann das später ergänzt werden, ohne die UI zu ändern.
- **Abgrenzung zu Batterie-Saves:** Der Load-Bestätigungstext macht klar, dass ein Save State den aktuellen Fortschritt ersetzt und die `.sav` auf den Snapshot gesetzt wird.

## 8. Offene UI-Entscheidungen

1. Vier Slots als 2×2-Grid (empfohlen) oder vier kompakte Listenzeilen?
2. Nach dem Speichern Sheet offen lassen (empfohlen) oder automatisch schließen?
3. Soll im leeren Zustand ein Hinweis „Snapshots are separate from in-game saves“ erscheinen (kostet Höhe) oder nur in der Load-Bestätigung?
4. Später Quick-Save/Load über Schultertasten gewünscht?
