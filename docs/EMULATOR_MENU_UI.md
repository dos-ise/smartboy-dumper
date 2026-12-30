# Emulator-Menü & Rückkehr zur Main View – UI-Konzept

Status: Konzept; im Prototyp und in der MAUI-App umgesetzt.

> Klickbarer Prototyp: [`SAVE_STATES_PROTOTYPE.html`](SAVE_STATES_PROTOTYPE.html) (eigenständig, im Browser öffnen).
> Ergänzt das Save-States-Konzept [`SAVE_STATES_UI.md`](SAVE_STATES_UI.md) um den Rückweg zur Main View und den neu gestalteten Center-Button.

## 1. Ziel

1. **Rückweg aus dem Emulator:** Über den Center-Button unten mittig lässt sich das Menü öffnen und von dort über die neue Karte **„Main View“** zurück zur Cartridge-Backup-Ansicht (`MainPage`) wechseln. Dabei wird die Emulation sauber beendet und die Emulator-Page geschlossen.
2. **Intuitiverer Center-Button:** Der bisherige schmucklose `●`-Button wird zu einer beschrifteten Pill mit Icon. Er zeigt auf einen Blick, dass er ein Menü öffnet, und wechselt im geöffneten Zustand sichtbar zu „Close“ (✕).

## 2. Rahmenbedingungen

- **SmartBoy-Adapter:** Die untere Bildschirmhälfte ist physisch verdeckt. Der Button sitzt weiterhin unten mittig über dem Rand der sichtbaren Fläche (oberhalb des Adapter-Masks), alle Sheets bleiben **Top-Sheets** im oberen Bereich. Kein Bottom-Sheet, kein `ScrollView`.
- **Einstieg:** Der Center-Button bleibt der einzige frei zugängliche Button. Die Karte „Main View“ ist nur im Emulator-Kontext sichtbar (`EmulatorContext = true`), nicht im Menü der Main View.
- **Main View:** Die Main View ist die bestehende `MainPage` („Smartboy Companion“) und wird als `NavigationPage`-Wurzel beibehalten. Der Emulator wird per `Navigation.PushAsync` geöffnet und per `Navigation.PopAsync` verlassen.
- **Stil:** Bestehende Tokens (`#3A6FF7`, `#1A1D29`, `#6B7080`, `#EEF0F5`, `#F4F5F8`, Kartenradius 14–16) bleiben erhalten. Der Button wird an die dunkle Geräte-Optik angepasst, damit er auf beiden Screens lesbar bleibt.
- **Sprache der UI:** Englisch (wie der Rest der App). Dieses Dokument ist auf Deutsch.

## 3. Navigationsfluss

```
MainPage (Smartboy Companion)
  ├─ Center-Button „Menu“  ──► RomMenuView (Top-Sheet)
  │                                ├─ Choose ROM
  │                                ├─ Start Test ROM
  │                                └─ Cancel / ✕ / Back
  │
  └─ „Start Dump“ / „▶ Play Now“ ──► EmulatorPage (Running)
                                        ├─ Center-Button „Menu“ ──► RomMenuView (Top-Sheet)
                                        │                               ├─ Choose ROM
                                        │                               ├─ Start Test ROM
                                        │                               ├─ Save States ──► SaveStateView
                                        │                               └─ Main View  ◄── neu
                                        │                                     │
                                        │                                     ▼
                                        │                          Save-State-Sheet zu?
                                        │                          Emulation stoppen
                                        │                          Navigation.PopAsync()
                                        │                                     │
                                        │                                     ▼
                                        └───────────────────────────── MainPage (Smartboy Companion)
```

Regeln:

- **Main View:** Karte antippen schließt das Menü, stoppt die Emulation (wie `OnDisappearing`), setzt den immersiven Modus zurück und ruft `Navigation.PopAsync()` auf. Die Main View erscheint mit ihrem bisherigen Zustand (z. B. „Dump complete“ + „▶ Play Now“).
- **Busy-Sperre:** Ist das Save-State-Sheet offen oder läuft gerade ein Save/Load-Vorgang, ist „Main View“ nicht erreichbar; das Save-State-Sheet muss zuerst geschlossen werden. Das Menü ist währenddessen ohnehin blockiert.
- **Kein Bestätigungsdialog:** Der Wechsel zurück in die Main View ist nicht destruktiv – der Dump auf der Main View bleibt erhalten, ROM-/Save-State-Dateien bleiben auf dem Gerät. Ein laufender Spielstand ohne Batterie-Save geht wie beim normalen Beenden verloren; das ist akzeptiert (gleiches Verhalten wie Android-Back).
- **Android-Back:** Schließt zuerst das Save-State-Sheet, dann das RomMenu, dann die Emulator-Page (bisheriges Verhalten, entspricht „Main View“).
- **Escape im Prototyp:** Schließt das oberste Sheet; „Main View“ im Menü wechselt die Ansicht.

## 4. Center-Button

### 4.1 Aufbau

```
geschlossen:              geöffnet:
┌──────────────────┐      ┌──────────────────┐
│  ☰   Menu        │      │  ✕   Close       │
└──────────────────┘      └──────────────────┘
   108 × 56 dp, Pill (Radius 28)
```

- **Form:** Pill, `108×56 dp`, Radius `28`, horizontales Padding `14`, Innenabstand Icon↔Text `8`.
- **Icon:** 20 dp, `☰` (drei Linien, Stroke 2.4) im geschlossenen Zustand, `✕` (Stroke 2.6) im geöffneten Zustand.
- **Label:** `Menu` bzw. `Close`, 13 Bold, `letter-spacing 0.01em`.
- **Farbe geschlossen:** Hintergrund `#20232D`, Text/Icon `#FFFFFF`, Border `1px rgba(255,255,255,0.16)`, Schatten `0 8px 20px rgba(20,24,40,0.32)` + innerer Highlight.
- **Farbe geöffnet:** Hintergrund `#3A6FF7`, Border `1px rgba(255,255,255,0.28)`, Schatten `0 10px 24px rgba(58,111,247,0.4)`.
- **Position:** horizontal zentriert, `bottom: 16 dp` (im Prototyp `26 px` innerhalb des Geräte-Screens), `z-index` über dem ROM-Menü (Prototyp 50, MAUI 30; das Save-State-Sheet bleibt mit 40 darüber und verdeckt den Button). Auf der Main View identisch positioniert in der unteren Zeile.
- **Umsetzung in MAUI:** gemeinsamer `Button`-Style `CenterMenuButtonStyle` in `App.xaml`; `RomMenuView.ApplyToggleState` wechselt Text (`☰  Menu` / `✕  Close`), Hintergrund-, Border-Farbe und `SemanticProperties` beim Öffnen/Schließen.
- **Warum beschriftet:** Der bisherige `●`-Button war nicht selbsterklärend. Icon + Label „Menu“ machen die Funktion ohne Vorwissen erkennbar; der Wechsel zu „✕ Close“ zeigt den Zustand des Sheets an. Der Button bleibt auch auf dem grauen Emulator-Hintergrund (`#C0C0C0`) und auf dem hellen Main-View-Hintergrund (`#F4F5F8`) kontrastreich.

### 4.2 Zustände

| Zustand | Auslöser | Darstellung | Verhalten |
|---|---|---|---|
| **Closed** | Start / Sheet geschlossen | `☰ Menu`, dunkel | Tap öffnet `RomMenuView` |
| **Open** | Menü oder Save-State-Sheet offen | `✕ Close`, blau | Tap schließt das Menü (bei Save-State-Sheet: kein Schließen über den Button) |
| **Pressed** | Touch/Finger down | Scale `0.96`, Schatten reduziert | Loslassen löst Tap aus |
| **Focus** | Tastatur/Steuerung | 3-px-Fokusring außerhalb | Enter/Space löst Tap aus |
| **Busy** | Save/Load läuft | Button deaktiviert (Opacity 0.6) | Kein Tap möglich |
| **Hidden** | Sheets blockieren | Button bleibt sichtbar, aber unter dem Overlay nicht interaktiv | – |

- **Touchziel:** 108×56 dp (über den 44 dp Minimum).
- **Accessibility:** `SemanticProperties.Description` = `Open menu` / `Close menu`, `SemanticProperties.Hint` = `Opens the ROM menu at the top of the screen`; `aria-expanded` und `aria-controls` im Prototyp.
- **Animation:** Farbwechsel 150 ms ease, Scale 120 ms ease; kein Dauer-Pulsieren (verdeckt sonst das Spielbild).

## 5. Menüerweiterung

`RomMenuView` erhält im Emulator-Kontext eine vierte Karte, unterhalb von „Save States“:

```
┌──────────────────────────────────────────┐
│                 ▁▁▁▁                     │
│  Start ROM                           ✕   │
│  What would you like to do?              │
│                                          │
│  ┌────────────────────────────────────┐  │
│  │ 📂  Choose ROM                   › │  │
│  │     Load your own .gb or .gbc file │  │
│  └────────────────────────────────────┘  │
│  ┌────────────────────────────────────┐  │
│  │ 🎮  Start Test ROM               › │  │
│  │     Open better-button-test.gb ... │  │
│  └────────────────────────────────────┘  │
│  ┌────────────────────────────────────┐  │
│  │ 💾  Save States                  › │  │  nur im Emulator
│  │     Save or load a snapshot        │  │
│  └────────────────────────────────────┘  │
│  ┌────────────────────────────────────┐  │
│  │ 🏠  Main View                    › │  │  neu, nur im Emulator
│  │     Stop emulation and return to   │  │
│  │     cartridge backup               │  │
│  └────────────────────────────────────┘  │
│  ┌────────────────────────────────────┐  │
│  │              Cancel                │  │
│  └────────────────────────────────────┘  │
└──────────────────────────────────────────┘
```

- **Karte:** gleiche `MenuOptionCardStyle` wie die bestehenden Karten (Icon 36–40, Titel 14 Bold, Subtitle 11.5 `#6B7080`, Chevron `›`).
- **Höhe:** Vierte Karte + Abstände müssen in die obere sichtbare Hälfte passen. Im Prototyp passt das Sheet bereits in den oberen Bereich; im MAUI-Implementierungsschritt kompakte Paddings/Spacings prüfen (kein `ScrollView`).
- **Sichtbarkeit:** `SaveStatesMenuCard` und neue `MainViewMenuCard` teilen sich `IsVisible = EmulatorContext`. In der Main View zeigt das Menü nur „Choose ROM“, „Start Test ROM“, „Cancel“.
- **Reihenfolge:** Rückweg ganz unten, damit die primären Aktionen (ROM wählen/starten, Save States) oben stehen.
- **Kein weiterer Bestätigungsschritt:** Tap auf die Karte löst `MainViewRequested` aus; die Emulator-Page behandelt das Event (analog `SaveStatesRequested`).
- **Fehlerfall:** Kein eigener Fehlerzustand nötig; der Wechsel ist lokal und kann nicht fehlschlagen. Falls die Navigation nicht möglich ist (Page nicht im Stack), bleibt der Emulator offen.

## 6. Verhalten im Code

- **`RomMenuView`:** `Border x:Name="MainViewMenuCard"` mit `TapGestureRecognizer` → `OnMainViewMenuTapped`; Event `public event EventHandler? MainViewRequested;`; im Handler `await CloseAsync(); MainViewRequested?.Invoke(this, EventArgs.Empty);`. `EmulatorContext` schaltet `SaveStatesMenuCard` und `MainViewMenuCard` gemeinsam sichtbar/unsichtbar.
- **`EmulatorPage`:** `RomMenu.MainViewRequested += OnMainViewRequested;`. Der Handler ist per `_isLeaving` gegen Doppel-Taps geschützt, schließt ein offenes Save-State-Sheet, stoppt die Emulation mit `StopEmulator(releaseDrawable: false)` und ruft `Navigation.PopAsync()` auf. `OnDisappearing` räumt auf und gibt den Drawable frei; `OnAppearing` setzt `_isLeaving` zurück.
- **`MainPage`/`EmulatorPage` XAML:** `CenterButton` ist die Pill (`Text="☰  Menu"`, `Style="{StaticResource CenterMenuButtonStyle}"`, `WidthRequest=108`, `HeightRequest=56`, `CornerRadius=28`, `BackgroundColor="#20232D"`, `TextColor="White"`, `BorderColor="#29FFFFFF"`, `BorderWidth=1`, `Shadow`). `RomMenuView.ApplyToggleState` wechselt zwischen `☰  Menu` (`#20232D`) und `✕  Close` (`#3A6FF7`, Border `#66FFFFFF`).
- **Keine Änderung an `App.xaml.cs`:** `MainPage` bleibt Root; `PopAsync` kehrt zu ihr zurück.

## 7. Texte (UI-Sprache Englisch)

| Ort | Text |
|---|---|
| Center-Button geschlossen | `Menu` (Icon `☰`) |
| Center-Button geöffnet | `Close` (Icon `✕`) |
| Center-Button Accessibility | `Open menu` / `Close menu` |
| Menü-Karte | `Main View` |
| Menü-Karte Untertitel | `Stop emulation and return to cartridge backup` |
| Menü-Karte Accessibility | `Main View, stop emulation and return to cartridge backup` |
| Main View | `Smartboy Companion` / `Game Boy Cartridge Backup` (bestehend) |

## 8. Visuelle Tokens

| Token | Wert |
|---|---|
| Button geschlossen | `#20232D`, Text `#FFFFFF` |
| Button geöffnet | `#3A6FF7`, Text `#FFFFFF` |
| Button-Border | `1px rgba(255,255,255,0.16)` / geöffnet `0.28` |
| Button-Schatten | `0 8px 20px rgba(20,24,40,0.32)` / geöffnet `0 10px 24px rgba(58,111,247,0.4)` |
| Button-Form | Pill, `108×56`, Radius 28 |
| Button-Padding | `0 14`, Gap `8` |
| Icon | 20×20, Stroke 2.4/2.6 |
| Label | 13 Bold |
| Pressed | Scale `0.96` |
| Fokusring | 3 px außerhalb |
| Sheet-/Karten-Tokens | wie in `SAVE_STATES_UI.md` (unverändert) |

## 9. SmartBoy, Accessibility und Robustheit

- **Adapter:** Button bleibt über dem unteren Rand erreichbar; kein neues Sheet im unteren Bereich. Das erweiterte Menü passt in die obere Hälfte; auf kleinen Displays Kartenabstände/Paddings komprimieren, nicht scrollen.
- **Einziger Einstieg:** Keine versteckten Gesten für den Rückweg. Der Rückweg liegt bewusst im Menü, nicht als zusätzlicher HUD-Button auf dem Spielbildschirm.
- **Datenverlust:** Kein automatisches Speichern beim Verlassen; Save States und `.sav`-Dateien bleiben unverändert. Der Bestätigungstext für Save States bleibt separat.
- **Android-Back:** Identischer Effekt wie „Main View“, aber ohne Menü-Tap; `OnBackButtonPressed` schließt weiterhin zuerst Sheets.
- **Prozess-Tod:** Beim Verlassen der Emulator-Page stoppt der Emulator; beim erneuten Öffnen wird der letzte ROM-Zustand frisch gestartet.
- **Kontrast:** Weißer Text auf `#20232D` und `#3A6FF7` erfüllt hohen Kontrast; Icon und Label sind nicht allein farbcodiert (Zustand zusätzlich über Text/Icon).
- **Screenreader:** Button-Description wechselt mit dem Zustand; die Menü-Karte hat eine vollständige Description.

## 10. Umgesetzte UI-Entscheidungen

1. Button-Beschriftung `Menu` (deckt im Emulator-Kontext auch „Main View“/„Save States“ ab).
2. Kein Bestätigungsdialog beim Verlassen des Emulators (wie Android-Back).
3. Die Pill `Menu` wird auf Main View und Emulator identisch verwendet.
4. Die Karte „Main View“ steht ohne Trennlinie direkt unter „Save States“ (gleicher Kartenstil, vierte Karte).
