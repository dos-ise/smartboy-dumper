# .NET MAUI DevFlow

Diese App kann in Debug-Builds über das experimentelle [DevFlow](https://learn.microsoft.com/en-us/dotnet/maui/developer-tools/devflow/) inspiziert und automatisiert werden. DevFlow ist nicht für Release-Builds vorgesehen.

## Einmal einrichten

```powershell
dotnet tool install -g Microsoft.Maui.Cli --prerelease
```

Das Projekt enthält bereits die Paketreferenz `Microsoft.Maui.DevFlow.Agent`. In `MauiProgram.cs` wird der Agent nur mit `#if DEBUG` registriert:

```csharp
#if DEBUG
    builder.Logging.AddDebug();
    builder.AddMauiDevFlowAgent();
#endif
```

Nach einem SDK- oder Paketupdate können die Preview-Versionen des CLI und des Agenten neu geprüft werden. CLI und Agent sollten zusammenpassen.

## Android vorbereiten

1. Auf dem Gerät USB-Debugging aktivieren und das Gerät per USB mit dem Entwicklungsrechner verbinden.
2. Die App als Debug-Build starten:

   ```powershell
   dotnet build dotnet\smartboy-dumper\SmartBoyDumperMAUI\SmartBoyDumperMAUI.csproj -c Debug -f net11.0-android
   adb install -r dotnet\smartboy-dumper\SmartBoyDumperMAUI\bin\Debug\net11.0-android\com.dossoft.smartboydumpermaui-Signed.apk
   ```

   Falls die vorhandene App mit einem anderen Signaturschlüssel signiert ist, ist `-r` nicht möglich. Vor einer Deinstallation müssen die Daten der App gesichert werden.

3. Die DevFlow-Verbindung auf dem USB-Gerät weiterleiten:

   ```powershell
   adb reverse tcp:19223 tcp:19223
   adb reverse tcp:9223 tcp:9223
   ```

   Diese Weiterleitungen werden nach einem Neustart von ADB oder dem Gerät erneut benötigt.

4. Den Broker und die Verbindung prüfen:

   ```powershell
   maui devflow broker start
   maui devflow diagnose --device <adb-geraeteseriennummer>
   maui devflow list
   ```

## Nutzung

Beispiele mit einem einzelnen, per `--device` ausgewählten Android-Gerät:

```powershell
# Visuellen Baum anzeigen
maui devflow ui tree --device <adb-geraeteseriennummer>

# Screenshot speichern
maui devflow ui screenshot --device <adb-geraeteseriennummer> -o screenshot.png

# Element antippen
maui devflow ui tap --device <adb-geraeteseriennummer> --automationid <automation-id>

# App-Protokolldaten abrufen
maui devflow logs --device <adb-geraeteseriennummer>
```

Die genauen Befehle und Parameter können mit `maui devflow <command> --help` angezeigt werden. DevFlow unterstützt unter Android weiterhin nicht alle Funktionen; bei nicht verfügbaren Plattformfunktionen ist der ADB-/Logcat-Weg erforderlich.

## Hinweis

DevFlow ist experimentell und kann sich zwischen Releases ändern. Die Integration darf deshalb nicht die Produktion oder normale Release-Builds beeinflussen.
