# Save States – Implementierungsplan

Status: Kern und MAUI-Umsetzung abgeschlossen; Tests und Android-Build erfolgreich. Der abschließende Geräte- und UI-Test steht noch aus.

## 1. Ziel

Der Emulator soll vier manuelle Save-State-Slots pro ROM anbieten:

- Snapshot des kompletten Emulatorzustands speichern und später exakt wiederherstellen.
- Automatisches Pausieren, solange ein Snapshot erstellt oder geladen wird.
- Vorschau-Thumbnail (160×144) pro Slot.
- Robuste Trennung pro ROM, auch wenn `RomStorage` jede ROM nach `final-rom.gb` schreibt.
- Bedienung, die mit dem Hyperkin SmartBoy funktioniert (nur obere Bildschirmhälfte sichtbar).

Nicht-Ziele für Version 1:

- Rewind, Cloud-Sync, Auto-Save-Slots, Export/Import.
- Kompatibilität mit Save-State-Dateien anderer Emulatoren.
- Schultertasten-Shortcuts (aktuell in `MainActivity` nicht gemappt).

## 2. Rahmenbedingungen

- **SmartBoy-Adapter:** Die untere Displayhälfte ist physisch verdeckt. Das Save-State-Menü muss ein Top-Sheet im oberen Bereich sein; kein Bottom-Sheet, kein ScrollView.
- **ROM-Identität:** `RomStorage` und `BundledRom` schreiben in feste Dateinamen (`final-rom.gb` bzw. `better-button-test.gb`). Save States werden deshalb unter dem SHA-256 der ROM-Bytes abgelegt, nicht unter dem Dateipfad.
- **CoreBoy:** Alle relevanten Zustände sind `private` und es gibt keine Serialisierung. Die Emulationsschleife (`Gameboy.Run`) tickt 70.224 Ticks pro Frame; `Gameboy.Pause` wird nur einmal pro Frame geprüft.
- **Abgeleiteter Zustand:** Displaypuffer, Audio-Ringpuffer und MMU-Address-Space-Caches sind nicht Teil des Snapshots und werden nach dem Laden neu aufgebaut bzw. zurückgesetzt.
- **Batterie-Saves:** `.sav`-Dateien bleiben ein separates Konzept. Ein Save State enthält aber das Cartridge-RAM und ggf. die RTC.

## 3. Architektur

```
┌──────────────────────────────┐
│ SaveStateView (MAUI, Top)    │
└──────────────┬───────────────┘
               │ Save/Load + Pause
┌──────────────▼───────────────┐
│ EmulatorPage / SaveStateHost │
│  - Pause-/Resume-Protokoll   │
│  - Thumbnail-Erzeugung       │
└──────────────┬───────────────┘
               │
┌──────────────▼───────────────┐        ┌──────────────────────────┐
│ CoreBoy                      │        │ SaveStateStore (MAUI)    │
│  Gameboy.CaptureState()      │        │  - SHA-256 der ROM       │
│  Gameboy.RestoreState()      │        │  - Slots lesen/schreiben │
│  StateWriter / StateReader   │◄──────►│  - Validierung           │
└──────────────────────────────┘        │  - atomare Dateien       │
                                        └──────────────────────────┘
```

### 3.1 Pause-/Snapshot-Protokoll

UI und Datei-I/O dürfen niemals parallel zum Emulations-Thread Zustand verändern.

- `Gameboy` bekommt eine kleine Command-Queue (`Pause`, `Capture`, `Restore`, `Resume`) mit `TaskCompletionSource`-Antworten.
- Der Emulations-Thread arbeitet die Queue an definierten Punkten ab (siehe 4.).
- `Capture` kopiert den Zustand im Emulations-Thread in einen `SaveState`-Puffer; Serialisieren, Checksumme und Schreiben passieren danach auf einem Hintergrund-Task.
- `Restore` wird erst ausgeführt, nachdem die Datei vollständig gelesen, geprüft und deserialisiert wurde. Der laufende Zustand wird also nicht bei einem Fehler beschädigt.
- `Pause` stoppt die Frame-Pacing-Schleife; `Resume` setzt `nextFrameDue` neu, damit kein Aufhol-Sprung entsteht.
- Die bestehende `Pause`-Property bleibt erhalten; die neue Steuerung kann darauf aufsetzen oder sie ablösen.

### 3.2 Threading-Regeln

- Nur der Emulations-Thread mutiert CoreBoy-Objekte.
- UI-Thread: nur Dialog, Buttons, Status.
- I/O-Task: Datei lesen/schreiben, Hash berechnen, PNG erzeugen.
- Der Snapshot wird als eigener Byte-Puffer übergeben; es werden keine CoreBoy-Referenzen nach außen gereicht.

## 4. Snapshot-Zeitpunkt und Exaktheit

### Empfohlener Safe Point: VBlank-Start

Der Snapshot wird am Übergang in den VBlank-Modus genommen (GPU-Phasenwechsel zu `VBlankPhase`). Vorteile:

- Die PPU-Pipeline (`OamSearch`, `PixelTransfer`, `Fetcher`, Pixel-FIFOs) ist an diesem Punkt leer bzw. beendet.
- Der VBlank-Zustand selbst besteht nur aus wenigen Feldern (`VBlankPhase._ticks`, `LY`, `_ticksInLine`, Register).
- Kein aufwendiges Serialisieren von Fetcher-/FIFO-Interna nötig.
- Der sichtbare Frame ist abgeschlossen; das Thumbnail kann direkt aus dem zuletzt publizierten Frame erzeugt werden.

Falls sich der VBlank-Start nicht sauber in die bestehende `Run`-Schleife integrieren lässt, ist der Fallback ein Frame-Boundary-Snapshot mit vollständiger PPU-Pipeline-Serialisierung. Das ist deutlich mehr Aufwand und wird nur bei Bedarf gewählt.

Hinweis: `Gameboy.Tick()` erkennt den Moduswechsel bereits (`newMode == Gpu.Mode.VBlank`, Zeile 188). Dort kann die Safe-Point-Erkennung ansetzen, ohne die GPU-Logik zu duplizieren. Da der VBlank-Start mitten in einem Frame liegt, wird die Emulation an dieser Stelle kurz angehalten und nach `Resume` mit demselben `nextFrameDue`-Zeitplan fortgesetzt.

### Was trotzdem vollständig serialisiert werden muss

- **CPU:** `State`, `_opcode1`, `_opcode2`, `_operand`, `_operandIndex`, `_opIndex`, `_opContext`, `_interruptFlag`, `_interruptEnabled`, `_requestedIrq`, `_clockCycle`, `_haltBugMode`, `_speed`, `_cyclesPerInstruction`. `CurrentOpcode` und `_ops` sind Referenzen auf statische Tabellen und werden aus den Opcode-Bytes rekonstruiert.
- **Register/Interrupts:** `A,B,C,D,E,H,L,SP,PC`, Flags; IME, IE/IF, Pending-Enable/Disable.
- **SpeedMode:** `_currentSpeed`, `_prepareSpeedSwitch`, `_mode`.
- **Timer:** `_div`, `_tac`, `_tma`, `_tima`, `_previousBit`, `_overflow`, `_ticksSinceOverflow`, `_timaBit`, `_timaMask`, `_timaEnabled`.
- **DMA:** `_transferInProgress`, `_restarted`, `_from`, `_ticks`, `_regValue`, `_transferTicks`.
- **HDMA:** `_hdma1234`, `_gpuMode`, `_transferInProgress`, `_hblankTransfer`, `_lcdEnabled`, `_length`, `_src`, `_dst`, `_tick`.
- **MMU:** WRAM (CGB: 7 × 4 KB + `_svbk`; DMG: 8 KB), HRAM, OAM, undokumentierte GBC-Register (`0xff6C`, `0xff72–0xff77`), Bootstrap-Flag (`0xff50`). `ShadowAddressSpace` ist abgeleitet.
- **GPU:** VRAM-Bank 0/1, OAM (shared), LCDC, `MemoryRegisters` (`_addressIndex`, Werte), BG-/OAM-Paletten inkl. Index und Auto-Increment, `_lcdEnabled`, `_lcdEnabledDelay`, `_ticksInLine`, `_mode`, Phase und Phase-Ticks.
- **APU:** Sound-Register, Kanalzustände (Envelope, Sweep, Length-Counter, Frequency-Divider, Wave-RAM, LFSR, Polynomial-Counter, Sample-Akkumulator/Summen). `_overridenEnabled` und `_outputStarted` sind Host-Konfiguration und werden nicht gespeichert. Alle Hilfsklassen (`FrequencySweep`, `LengthCounter`, `Lfsr`, `PolynomialCounter`, `VolumeEnvelope`) liegen in `CoreBoy/sound/` und haben private Felder, die mitgespeichert werden müssen.
- **Serial:** `_sb`, `_sc`, `_transferInProgress`, `_divider`, `_transferTicks`.
- **Cartridge:** Mapper-Register und Caches, SRAM, RTC-Felder, Batterie-Flags. Caches (z. B. MBC1-Bank-Caches) werden nach dem Laden invalidiert oder mitgespeichert.
- **Joypad:** P1-Register; gedrückte Tasten werden beim Laden geleert, damit keine Taste „kleben“ bleibt.

### Transiente Felder

- `Gameboy._lcdDisabled` und `_requestedScreenRefresh` werden beim Restore konsistent gesetzt.
- Nach dem Laden wird ein Display-Refresh angefordert (`MauiDisplay`/`GameboyDrawable`), damit der erste Frame nicht alt ist.
- Der Audio-Ringpuffer wird geleert und der DC-Blocker zurückgesetzt.

## 5. Dateiformat

Binär, Little-Endian, versioniert. Kein JSON für große Arrays.

### 5.1 Header (92 Bytes)

| Offset | Größe | Feld |
|---:|---:|---|
| 0 | 4 | Magic `SBSV` |
| 4 | 2 | Formatversion (`1`) |
| 6 | 2 | Headerlänge |
| 8 | 4 | Flags (reserviert) |
| 12 | 32 | ROM-SHA-256 |
| 44 | 4 | ROM-Größe |
| 48 | 16 | Cartridge-Titel (ASCII, mit 0 gepolstert) |
| 64 | 1 | Cartridge-Typ (`0x0147`) |
| 65 | 1 | Mapper-ID |
| 66 | 1 | CGB-Flag (`0x0143`) |
| 67 | 1 | Reserviert |
| 68 | 8 | Erstellt (UTC, .NET-Ticks) |
| 76 | 8 | Emulierte Ticks gesamt (Spielzeit) |
| 84 | 8 | Reserviert |

### 5.2 Sektionen

Jede Sektion: `id: u16`, `length: u32`, `payload: byte[length]`. Unbekannte Sektionen werden anhand der Länge übersprungen. Am Ende steht eine Sektion `0xFFFF` mit SHA-256 über alle vorherigen Bytes.

| ID | Inhalt |
|---|---|
| `0x0001` | META (Schema-Version, Feature-Flags, ggf. Spieltitel) |
| `0x0010` | CPU |
| `0x0011` | Register |
| `0x0012` | Interrupts |
| `0x0013` | SpeedMode |
| `0x0020` | Timer |
| `0x0021` | DMA |
| `0x0022` | HDMA |
| `0x0030` | MMU (WRAM, SVBK, HRAM, undokumentierte Register, Bootstrap) |
| `0x0040` | GPU (VRAM, OAM, Register, LCDC, Phase, Modus, Zeile, Ticks) |
| `0x0041` | Paletten |
| `0x0050` | APU |
| `0x0060` | Serial |
| `0x0070` | Cartridge/Mapper |
| `0x0071` | SRAM |
| `0x0072` | RTC |

Alle Emulator-Integer im Bereich 0–255 werden als `byte` gespeichert; größere Felder als `u16`/`u32`/`i64`. Arrays werden mit Länge geschrieben und beim Lesen gegen erwartete Maximalgrößen geprüft (keine unkontrollierten Allokationen aus Dateidaten).

### 5.3 Validierung

Beim Laden werden geprüft:

1. Magic und Formatversion (neuere Version → klare Fehlermeldung).
2. SHA-256 der Datei.
3. ROM-Hash gegen die aktuell geladene ROM.
4. Cartridge-Typ, Mapper, CGB-Flag und RAM-Größe.
5. Sektionslängen und Pflichtsektionen.
6. Wertebereiche kritischer Felder (z. B. Bank-Indizes, Array-Längen).

Erst wenn alle Prüfungen erfolgreich sind, wird der Zustand angewendet. Fehler lassen den laufenden Emulator unverändert.

## 6. Ablage und Persistenz

```
AppDataDirectory/
  savestates/
    <rom-sha256>/
      slot-1.state
      slot-1.thumb.png
      slot-2.state
      slot-2.thumb.png
      ...
```

- `slot-N.state` ist die Binärdatei aus Abschnitt 5.
- `slot-N.thumb.png` ist ein 160×144-PNG des sichtbaren Frames; fehlt es, zeigt die UI einen Platzhalter.
- Schreiben immer atomar: `.tmp` schreiben, flushen, `File.Move(tmp, target, overwrite: true)`.
- Zustand zuerst, Thumbnail danach. Schlägt das Thumbnail fehl, bleibt der State gültig.
- Verwaiste `.tmp`-Dateien werden beim Start oder beim nächsten Speichern desselben Slots entfernt.
- Slot-Metadaten (Zeitstempel, Spielzeit, Titel) werden aus dem Header gelesen; kein separates Manifest nötig.
- Der ROM-Hash wird beim Emulatorstart einmal berechnet (SHA-256 über die ROM-Datei) und in der Emulator-Session gehalten.
- Die Speichergröße liegt typischerweise bei ca. 50–250 KB pro Slot (CGB + VRAM + WRAM + SRAM); das ist unkritisch.

### Batterie-Saves und RTC

- Der Save State enthält das Cartridge-SRAM. Beim Laden wird das SRAM aus dem State aktiv und anschließend atomar in die `.sav`-Datei geschrieben, damit Batterie-Save und Save State konsistent bleiben.
- Die UI warnt beim Laden, dass Fortschritt seit dem letzten In-Game-Save verloren geht.
- Die RTC wird mit ihren internen Feldern (`_offsetSec`, `_clockStart`, `_halt`, Latch-Zustand, Halt-Werte) gespeichert und so wiederhergestellt, dass die Spielzeit an derselben Stelle weiterläuft. Die bekannte Lücke in `RawBattery.LoadRamWithClock` wird dadurch für Save States umgangen; `.sav`-RTC bleibt ein separates Thema.

## 7. Betroffene Dateien

### CoreBoy

- Neu: `state/StateWriter.cs`, `state/StateReader.cs`, `state/SaveState.cs` (Version, Sektionen, Checksumme).
- `Gameboy.cs`: Command-Queue, `CaptureState`, `RestoreState`, Safe-Point-Erkennung, Display-Refresh nach Restore.
- Je Komponente `SaveState(StateWriter)` / `LoadState(StateReader)` bzw. interne Zugriffsmethoden:
  - `cpu/Cpu.cs`, `cpu/Registers.cs`, `cpu/InterruptManager.cs`, `cpu/SpeedMode.cs`
  - `timer/Timer.cs`, `memory/Dma.cs`, `memory/Hdma.cs`, `memory/Ram.cs`, `memory/GbcRam.cs`, `memory/UndocumentedGbcRegisters.cs`, `memory/ShadowAddressSpace.cs` (nur falls nötig), `memory/Mmu.cs` (Orchestrierung)
  - `gpu/Gpu.cs`, `gpu/Lcdc.cs`, `gpu/MemoryRegisters.cs`, `gpu/ColorPalette.cs`, `gpu/phase/*`, `gpu/Fetcher.cs`, `gpu/DmgPixelFifo.cs`, `gpu/ColorPixelFifo.cs`
  - `sound/Sound.cs`, `sound/SoundMode1.cs` … `SoundMode4.cs`, `sound/SoundModeBase.cs`, `sound/LengthCounter.cs`, `sound/VolumeEnvelope.cs`, `sound/FrequencySweep.cs`, `sound/PolynomialCounter.cs`, `sound/Lfsr.cs`
  - `serial/SerialPort.cs`, `controller/Joypad.cs`
  - `memory/cart/Cartridge.cs`, `memory/cart/type/Mbc1.cs`, `Mbc2.cs`, `Mbc3.cs`, `Mbc5.cs`, `Rom.cs`, `memory/cart/rtc/RealTimeClock.cs`
- Keine Änderung an `GameboyOptions` nötig; `DisableBatterySaves` bleibt unabhängig.
- Headless-Testinfrastruktur: `GameboyOptions.Headless` existiert bereits; `sound/NullSoundOutput.cs` und `sound/SoundOutput.cs` dienen als Vorlage für einen Headless-Audio-Sink; Display-/Controller-/Serial-Fakes werden im Testprojekt ergänzt.

### MAUI

- Neu: `SaveStateStore.cs` (Pfade, Hash, Lesen/Schreiben, Validierung, Thumbnails), `SaveStateView.xaml/.cs` (Top-Sheet), `SaveStateInfo` in `SaveStateStore.cs`.
- `EmulatorPage.xaml/.cs`: ROM-Hash, Pause/Resume, Snapshot-/Restore-Aufrufe, StatusLabel (`Running`/`Paused`), Sheet-Integration.
- `RomMenuView.xaml/.cs`: optionaler dritter Eintrag „Save States“ (nur im Emulator-Kontext).
- `MauiDisplay.cs`: Methode für einen sicheren Frame-Snapshot (nur bei Pause).
- `MauiSoundOutput.cs`: `Reset()` zum Leeren des Ringpuffers und Zurücksetzen des DC-Blockers.
- Nach Restore wird ein Display-Refresh angefordert; `GameboyDrawable` bleibt unverändert.
- Keine neuen NuGet-Pakete: SHA-256 über `System.Security.Cryptography`, PNG über die vorhandene MAUI-Graphics-/Android-Bitmap-API.

## 8. Umsetzungsphasen

| Phase | Inhalt | Ergebnis |
|---|---|---|
| 0 | CoreBoy-Serialisierung + In-Memory-Roundtrip | Zustand lässt sich ohne UI speichern/laden; Determinismus-Tests |
| 1 | Dateiformat, `SaveStateStore`, ROM-Hash, atomare Writes, Validierung | Slots liegen korrekt auf Disk; korrupte/fremde Dateien werden abgelehnt |
| 2 | Command-Queue, Pause/Snapshot/Restore, Display-/Audio-Reset, `.sav`-Sync | Save/Load funktioniert aus Code/Test heraus |
| 3 | Top-Sheet-UI, Einstieg im RomMenu, Thumbnails, Bestätigungen | Umgesetzt; Geräte-bedi enung noch zu prüfen |
| 4 | Feinschliff, Performance, SmartBoy-Gerätetest, optionale Extras | Stabiler Release |

## 9. Testplan

Das `CoreBoy.Tests`-Projekt (xUnit, `net11.0`, ohne Android-Abhängigkeit) ist angelegt; aktuell bestehen 53 Tests.

- **Roundtrip pro Komponente:** Serialisieren → Deserialisieren → Felder vergleichen.
- **Determinismus (Kernakzeptanz):** Headless-Emulator mit Fake-Display/Sound/Controller/Serial. N Frames laufen lassen, Snapshot erstellen, M Frames laufen lassen und Framebuffer-Hash merken; Snapshot laden, M Frames laufen lassen, Framebuffer-Hash vergleichen. Für DMG und GBC sowie MBC1/MBC2/MBC3/MBC5.
- **Kritische Zustände:** Snapshot während HALT/STOP, LCD aus, HDMA aktiv, Speed-Switch, Serial-Transfer, Timer-Overflow, aktive Audio-Kanäle.
- **Format:** falsche Magic, falsche Version, abgeschnittene Datei, beschädigte Checksumme, unbekannte Sektion, falscher ROM-Hash, falscher Mapper, überlange Array-Längen.
- **Persistenz:** atomare Writes, verwaiste `.tmp`-Dateien, fehlendes Thumbnail, mehrere ROMs mit gleichem Dateinamen `final-rom.gb`.
- **Batterie/RTC:** SRAM im State, `.sav`-Abgleich nach Load, RTC-Felder und Halt-Zustand.
- **Gerätetest:** Layout im oberen sichtbaren Bereich auf dem SmartBoy, Touchziele, Pause-Status, Audio-Klick beim Laden, Bild-Refresh, Ladezeit (Ziel: Save/Load inkl. Thumbnail unter ca. 150 ms auf dem Gerät, I/O nicht auf dem Emulations-Thread).

## 10. Risiken und Gegenmaßnahmen

- **Vergessene private Felder:** Deterministische Framebuffer-Tests decken Abweichungen zuverlässig auf; pro Komponente wird eine vollständige Feldliste gepflegt.
- **PPU-Safe-Point:** VBlank-Start muss sauber in `Gameboy.Tick`/`Run` erkannt werden. Fallback ist die vollständige Pipeline-Serialisierung (mehr Aufwand).
- **Audio-Klick:** Ringpuffer leeren, DC-Blocker zurücksetzen, ggf. kurzes Fade-In.
- **Display-Glitch:** Nach Restore explizit Refresh anfordern und den ersten Frame abwarten.
- **RTC-Semantik:** Beim Laden muss die RTC entweder exakt fortgesetzt oder bewusst auf Echtzeit gesetzt werden; Empfehlung: exakt fortsetzen.
- **Batterie-Save-Rollback:** Laden eines älteren States überschreibt `.sav`; die UI muss das bestätigen lassen.
- **ROM-Hash-Kosten:** SHA-256 über wenige MB ist vernachlässigbar, sollte aber beim Emulatorstart einmalig und asynchron erfolgen.

## 11. Offene Entscheidungen

1. Vier manuelle Slots als Standard – oder zusätzlich ein Auto-Slot?
2. Beim Laden `.sav` auf den Snapshot zurückschreiben (empfohlen) oder `.sav` unverändert lassen?
3. RTC exakt fortsetzen (empfohlen) oder Echtzeit weiterlaufen lassen?
4. Schultertasten-Quick-Save später gewünscht? Dann müssten die Tasten in `MainActivity` gemappt werden.
5. Soll Phase 0–3 direkt nach Freigabe dieses Plans umgesetzt werden?
