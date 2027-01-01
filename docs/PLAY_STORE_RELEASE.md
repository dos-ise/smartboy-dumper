# Android Release & Google Play Upload

How to build a signed **Android App Bundle (`.aab`)** for *SmartBoy Companion* and publish it to
the Google Play Console — manually or automated via the Play Developer API.

- App: **SmartBoy Companion** (`com.dossoft.smartboydumpermaui`)
- Project: `dotnet/smartboy-dumper/SmartBoyDumperMAUI/SmartBoyDumperMAUI.csproj`

---

## 1. Versioning

The app version lives in exactly one place:

`dotnet/smartboy-dumper/SmartBoyDumperMAUI/SmartBoyDumperMAUI.csproj`

```xml
<ApplicationDisplayVersion>1.0.8</ApplicationDisplayVersion>
<ApplicationVersion>9</ApplicationVersion>
```

| Property                     | Meaning in Play | Rule                                            |
| ---------------------------- | --------------- | ----------------------------------------------- |
| `ApplicationDisplayVersion`  | `versionName`   | user-visible string, e.g. `1.0.6`               |
| `ApplicationVersion`         | `versionCode`   | **must increase by at least 1 on every upload** |

Google Play permanently rejects a bundle whose `versionCode` was already uploaded, so the
bump is mandatory even for a "same version" re-release.

### Release history

| versionName | versionCode | Notes                                              |
| ----------- | ----------- | -------------------------------------------------- |
| 1.0.5       | 6           | last store state before 1.0.6                      |
| 1.0.6       | 7           | ROM menu on main page, first signed with upload key |
| 1.0.8       | 9           | Emulator improvements (Mooneye test suite fixes)    |

---

## 2. Prerequisites (build machine)

| Tool                 | Version used here               | Notes                                                           |
| -------------------- | ------------------------------- | --------------------------------------------------------------- |
| .NET SDK             | 11.0.101                        | with the `maui-android` workload                                |
| Android SDK          | platform **android-37.0**       | `C:\Program Files (x86)\Android\android-sdk`                    |
| JDK                  | **17** or **21**                | set `JAVA_HOME`; the PATH `java` may be 1.8                     |
| Android build-tools  | 34.0.0 / 37.0.0                 |                                                                 |

Check the SDK:

```powershell
dotnet workload list
Test-Path "C:\Program Files (x86)\Android\android-sdk\platforms\android-37.0\android.jar"
$env:JAVA_HOME
```

---

## 3. The upload keystore

| Item                | Value                                                                                |
| ------------------- | ------------------------------------------------------------------------------------ |
| File                | `C:\Users\<user>\AppData\Local\Xamarin\Mono for Android\Keystore\KnxMonitor\KnxMonitor.keystore` |
| Type                | PKCS12                                                                               |
| Key alias           | `knxmonitor`                                                                         |
| Certificate subject | `CN=Dennis Ostermann, C=DE`                                                          |
| Key                 | RSA 2048, SHA384withRSA, valid until 2056-02-27                                      |
| SHA-1               | `D1:07:9D:4B:9B:A9:8C:3B:37:87:57:A0:38:65:A1:3A:BE:05:CE:3A`                        |
| SHA-256             | `29:14:E7:8F:17:CB:B1:18:E2:CF:72:61:9C:D4:F3:E8:DE:B4:1F:86:B0:08:14:CC:E2:5E:6C:23:B9:7A:E4:6E` |

> **Secret handling:** the store/key password is **not** documented here and never committed.
> Provide it at build time via `SMARTBOY_ANDROID_KEYSTORE_PASS` / `SMARTBOY_ANDROID_KEY_PASS`, or
> as a `-KeyStorePass` parameter. The same keystore is shared with the KNX Monitor project; the
> script also accepts its `KNX_ANDROID_*` variable names as a fallback.
> `.gitignore` excludes `*.keystore`, `*.jks` and `play-service-account*.json`.

Inspect the certificate (use the JDK 17 `keytool` explicitly — the `java` on PATH is 1.8):

```powershell
& "C:\Program Files\Eclipse Adoptium\jdk-17.0.20.101-hotspot\bin\keytool.exe" `
    -list -v -keystore "C:\Users\oster\AppData\Local\Xamarin\Mono for Android\Keystore\KnxMonitor\KnxMonitor.keystore" `
    -alias knxmonitor
```

This keystore is the **upload key**: the app signature users see is the one re-signed by
Google Play App Signing. Losing the upload key requires a Play Console key reset — back it up.

---

## 4. Build the signed AAB

### 4.1 Script (recommended)

```powershell
$env:SMARTBOY_ANDROID_KEYSTORE      = "C:\Users\oster\AppData\Local\Xamarin\Mono for Android\Keystore\KnxMonitor\KnxMonitor.keystore"
$env:SMARTBOY_ANDROID_KEY_ALIAS     = "knxmonitor"
$env:SMARTBOY_ANDROID_KEYSTORE_PASS = "<password>"
$env:SMARTBOY_ANDROID_KEY_PASS      = "<password>"

.\scripts\build-android.ps1 -Configuration Release -PackageFormat aab
```

The script auto-detects the Android SDK (env `ANDROID_HOME` / `ANDROID_SDK_ROOT`,
`C:\Program Files (x86)\Android\android-sdk`, `%LOCALAPPDATA%\Android\Sdk`) and only adds the
signing parameters for `Release` + `aab`. Override with `-AndroidSdkDir`, `-KeyStore`, etc.
Pass `-RuntimeIdentifier android-arm64` to restrict the bundle to one ABI.

### 4.2 Manual build

```powershell
dotnet publish dotnet\smartboy-dumper\SmartBoyDumperMAUI\SmartBoyDumperMAUI.csproj `
    -f net11.0-android -c Release `
    -p:AndroidPackageFormat=aab `
    "-p:AndroidSdkDirectory=C:\Program Files (x86)\Android\android-sdk" `
    -p:AndroidKeyStore=true `
    "-p:AndroidSigningKeyStore=C:\Users\oster\AppData\Local\Xamarin\Mono for Android\Keystore\KnxMonitor\KnxMonitor.keystore" `
    -p:AndroidSigningKeyAlias=knxmonitor `
    -p:AndroidSigningKeyPass=<password> `
    -p:AndroidSigningStorePass=<password>
```

Build time is roughly 4 minutes on a cold build.

> Without `AndroidKeyStore`/`AndroidSigning*` parameters, the .NET Android SDK falls back to
> `%USERPROFILE%\.android\debug.keystore` and silently produces a debug-signed `-Signed.aab`
> (certificate `CN=Android Debug`, SHA-1 `25:9B:24:...`). Google Play rejects that bundle.

### 4.3 Output files

```
dotnet\smartboy-dumper\SmartBoyDumperMAUI\bin\Release\net11.0-android\publish\
    com.dossoft.smartboydumpermaui-Signed.aab   <-- upload this one
    com.dossoft.smartboydumpermaui.aab          <-- unsigned, do not upload
```

---

## 5. Verify the bundle before uploading

```powershell
# versionCode / versionName
python scripts\upload-play-store.py --aab .\com.dossoft.smartboydumpermaui-Signed.aab --dry-run

# signature
& "C:\Program Files\Eclipse Adoptium\jdk-17.0.20.101-hotspot\bin\keytool.exe" `
    -printcert -jarfile .\com.dossoft.smartboydumpermaui-Signed.aab
```

Expected for the current release:

```
Bundle : com.dossoft.smartboydumpermaui-Signed.aab
Package: com.dossoft.smartboydumpermaui
Version: 1.0.8 (versionCode 9)
Track  : internal [completed]

Dry run - no changes were sent to Google Play.
```

`keytool -printcert -jarfile` must show:

```
Owner: CN=Dennis Ostermann, C=DE
SHA1: D1:07:9D:4B:9B:A9:8C:3B:37:87:57:A0:38:65:A1:3A:BE:05:CE:3A
```

The AAB currently ships the ABIs `arm64-v8a` and `x86_64`.

> The manifest inside an `.aab` is a **protobuf** file (`base/manifest/AndroidManifest.xml`),
> not binary XML. `bundle_version()` in `scripts/upload-play-store.py` reads it: an
> `XmlAttribute` message stores the namespace in field 1, the name in field 2, the value in
> field 3 and the resource id in field 4, and attributes live in field 2 of their `XmlNode`.

---

## 6. Upload to Google Play

### 6.1 Manual (Play Console)

1. Open the [Play Console](https://play.google.com/console) → *SmartBoy Companion* → **Testing → Internal testing** (or *Production*).
2. **Create new release** → upload `com.dossoft.smartboydumpermaui-Signed.aab`.
3. Add release notes (German locale `de-DE` is the default).
4. **Next → Save → Review release → Start rollout**.
5. Internal testing is available to testers immediately; production rollouts go through review.

### 6.2 Automated (Play Developer API)

`gcloud` and `fastlane` are not installed on the build machine, and both are heavyweight
(Ruby toolchain / Google Cloud SDK). A ~250-line Python script using the official
`google-api-python-client` does the same job and is easier to script on Windows.

**Setup (once):**

1. Create/select a Google Cloud project and enable the **Google Play Android Developer API**.
2. Create a **service account** and download its JSON key.
3. In the Play Console → **Users and permissions**, invite the service-account e-mail
   (`...@...iam.gserviceaccount.com`) and grant *Release to testing tracks* (and
   *Release to production* if needed) for *SmartBoy Companion*.
4. Store the key locally, **never in the repo**:

   ```powershell
   $env:PLAY_SERVICE_ACCOUNT_JSON = "C:\keys\smartboy-play-service-account.json"
   ```

   (or place it as `scripts/play-service-account.json`, which is git-ignored)

5. Install the Python dependencies:

   ```powershell
   pip install google-api-python-client google-auth
   ```

**Usage:**

```powershell
# dry run - validates the bundle and prints what would happen
python scripts\upload-play-store.py --aab .\com.dossoft.smartboydumpermaui-Signed.aab --dry-run

# upload to internal testing (default) and complete the release
python scripts\upload-play-store.py --aab .\com.dossoft.smartboydumpermaui-Signed.aab

# other tracks / draft release / release notes
python scripts\upload-play-store.py --aab .\com.dossoft.smartboydumpermaui-Signed.aab --track beta --status draft
python scripts\upload-play-store.py --aab .\com.dossoft.smartboydumpermaui-Signed.aab --track production --user-fraction 0.1
python scripts\upload-play-store.py --aab .\com.dossoft.smartboydumpermaui-Signed.aab --track internal --notes-file notes-de.txt --notes-locale de-DE
```

| Parameter                    | Default                              | Description                                            |
| ---------------------------- | ------------------------------------ | ------------------------------------------------------ |
| `--aab`                      | *(required)*                         | path to the signed bundle                              |
| `--package`                  | `com.dossoft.smartboydumpermaui`     | application id                                         |
| `--track`                    | `internal`                           | `internal`, `alpha`, `beta`, `production`              |
| `--status`                   | `completed`                          | `draft`, `completed`, `halted`                         |
| `--user-fraction`            | *(unset)*                            | staged rollout fraction, e.g. `0.1`                    |
| `--notes-file`               | *(unset)*                            | release notes file                                     |
| `--notes-locale`             | `de-DE`                              | release notes language tag                             |
| `--credentials`              | env / default path                   | service-account JSON                                   |
| `--changes-not-sent-for-review` | off                              | keep changes as draft in the console                   |
| `--dry-run`                  | off                                  | no API calls that change state                         |

The script performs: `edits.insert` → `bundles.upload` (resumable) → `tracks.update` →
`edits.commit`. If anything fails it discards the open edit (`edits.delete`) so no partial
release is left behind.

---

## 7. Release checklist

- [ ] Bump `ApplicationDisplayVersion` and `ApplicationVersion` in `SmartBoyDumperMAUI.csproj`
- [ ] Build (script or manual) succeeds without errors
- [ ] `--dry-run` reports the expected `versionName (versionCode)`
- [ ] `keytool -printcert -jarfile` shows the `CN=Dennis Ostermann` upload key (SHA-1 `D1:07:9D:...`)
- [ ] Upload via Play Console or `scripts\upload-play-store.py`
- [ ] Roll out to internal testing, smoke-test on a real device
- [ ] Promote to production

---

## 8. Troubleshooting

| Symptom | Cause / Fix |
| ------- | ----------- |
| `XA5207` / `android.jar not found` | pass `-p:AndroidSdkDirectory` pointing at an SDK with `platforms\android-37.0` |
| `keytool` fails with "Keystore was tampered with" | wrong password, or `java` 1.8 instead of JDK 17 |
| Play Console: "Version code 7 has already been used" | bump `ApplicationVersion` |
| Play Console: "bundle is signed with the wrong key" (uploaded SHA-1 `25:9B:24:...`) | the AAB was signed with the Android Debug key. Rebuild with the upload keystore (`-p:AndroidKeyStore=true` + `AndroidSigning*`) and verify SHA-1 `D1:07:9D:...` before uploading |
| `403` from the Play API | service account not invited in Play Console → Users and permissions |
| `401` / `invalid_grant` | expired/rotated service-account key, or the Play Android Developer API is not enabled |
| Uploaded bundle rejected: "not signed" | you uploaded `com.dossoft.smartboydumpermaui.aab` instead of the `-Signed` variant |

---

## 9. Notes on this repository

* `scripts/build-android.ps1` auto-detects the SDK and gets the upload-keystore parameters for
  release AAB builds from environment variables. Earlier releases were built manually with
  `dotnet publish`, which fell back to the debug keystore.
* The 1.0.5 store bundle found on disk was signed with the Android Debug key; 1.0.6 is the first
  release built with the upload keystore. Always verify the `-Signed.aab` before uploading.
