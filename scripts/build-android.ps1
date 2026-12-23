<#
.SYNOPSIS
    Builds the SmartBoy Companion Android APK (debug) or signed AAB (release).

.DESCRIPTION
    .NET 11 Android requires a recent SDK platform (android-37.0). The script
    auto-detects a usable SDK unless -AndroidSdkDir is given explicitly.

    For -Configuration Release -PackageFormat aab the bundle is signed with the
    Play upload key. Signing secrets are never hard-coded here; they are read
    from parameters or environment variables:

        SMARTBOY_ANDROID_KEYSTORE        full path to the .keystore file
        SMARTBOY_ANDROID_KEY_ALIAS       key alias (default: knxmonitor)
        SMARTBOY_ANDROID_KEYSTORE_PASS   store password
        SMARTBOY_ANDROID_KEY_PASS        key password (falls back to the store password)

    The KNX_ANDROID_* variables from the KNX Monitor project are accepted as a
    fallback because both apps share the same upload keystore.

    See docs/PLAY_STORE_RELEASE.md for the full release process.

.EXAMPLE
    .\scripts\build-android.ps1
    .\scripts\build-android.ps1 -Configuration Release -PackageFormat aab
#>
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug",
    [ValidateSet("apk", "aab")]
    [string]$PackageFormat = "apk",
    [string]$AndroidSdkDir = "",
    [string]$RuntimeIdentifier = "",
    [string]$KeyStore = "",
    [string]$KeyAlias = "",
    [string]$KeyStorePass = "",
    [string]$KeyPass = ""
)

$repoRoot = Split-Path -Parent $PSScriptRoot
$csproj = Join-Path $repoRoot "dotnet\smartboy-dumper\SmartBoyDumperMAUI\SmartBoyDumperMAUI.csproj"

if (-not $AndroidSdkDir) {
    $candidates = @(
        "$env:ANDROID_HOME",
        "$env:ANDROID_SDK_ROOT",
        "C:\Program Files (x86)\Android\android-sdk",
        "$env:LOCALAPPDATA\Android\Sdk"
    ) | Where-Object { $_ -and (Test-Path (Join-Path $_ "platforms\android-37.0\android.jar")) }

    if (-not $candidates) {
        $candidates = @(
            "$env:ANDROID_HOME",
            "$env:ANDROID_SDK_ROOT",
            "C:\Program Files (x86)\Android\android-sdk",
            "$env:LOCALAPPDATA\Android\Sdk"
        ) | Where-Object { $_ -and (Test-Path $_) }
    }

    $AndroidSdkDir = $candidates | Select-Object -First 1
    if (-not $AndroidSdkDir) {
        Write-Error "No Android SDK found. Pass -AndroidSdkDir explicitly."
        exit 1
    }
}

if (-not (Test-Path (Join-Path $AndroidSdkDir "platforms\android-37.0\android.jar"))) {
    Write-Warning "SDK platform 37 not found at '$AndroidSdkDir'. Build may fail with XA5207."
}

$buildArgs = @(
    "publish",
    $csproj,
    "-f", "net11.0-android",
    "-c", $Configuration,
    "-p:AndroidPackageFormat=$PackageFormat",
    "-p:AndroidSdkDirectory=$AndroidSdkDir",
    "-p:EmbedAssembliesIntoApk=true",
    "--nologo"
)
if ($RuntimeIdentifier) {
    $buildArgs += @("-p:RuntimeIdentifier=$RuntimeIdentifier")
}

function Get-Setting([string]$explicit, [string]$name, [string]$legacyName = "") {
    if ($explicit) { return $explicit }
    $value = [Environment]::GetEnvironmentVariable($name)
    if (-not $value -and $legacyName) { $value = [Environment]::GetEnvironmentVariable($legacyName) }
    return $value
}

$signing = $Configuration -eq "Release" -and $PackageFormat -eq "aab"
if ($signing) {
    $KeyStore = Get-Setting $KeyStore "SMARTBOY_ANDROID_KEYSTORE" "KNX_ANDROID_KEYSTORE"
    $KeyAlias = Get-Setting $KeyAlias "SMARTBOY_ANDROID_KEY_ALIAS" "KNX_ANDROID_KEY_ALIAS"
    $KeyStorePass = Get-Setting $KeyStorePass "SMARTBOY_ANDROID_KEYSTORE_PASS" "KNX_ANDROID_KEYSTORE_PASS"
    $KeyPass = Get-Setting $KeyPass "SMARTBOY_ANDROID_KEY_PASS" "KNX_ANDROID_KEY_PASS"
    if (-not $KeyAlias) { $KeyAlias = "knxmonitor" }
    if (-not $KeyPass) { $KeyPass = $KeyStorePass }

    if (-not $KeyStore -or -not (Test-Path $KeyStore)) {
        Write-Error "Upload keystore not found. Set SMARTBOY_ANDROID_KEYSTORE or pass -KeyStore."
        exit 1
    }
    if (-not $KeyStorePass) {
        Write-Error "Missing store password. Set SMARTBOY_ANDROID_KEYSTORE_PASS or pass -KeyStorePass."
        exit 1
    }

    $buildArgs += @(
        "-p:AndroidKeyStore=true",
        "-p:AndroidSigningKeyStore=$KeyStore",
        "-p:AndroidSigningKeyAlias=$KeyAlias",
        "-p:AndroidSigningKeyPass=$KeyPass",
        "-p:AndroidSigningStorePass=$KeyStorePass"
    )
}

Write-Host "Building SmartBoy Companion ($Configuration, $PackageFormat) with SDK: $AndroidSdkDir"
dotnet @buildArgs

if ($LASTEXITCODE -ne 0) {
    Write-Error "Build failed (exit code $LASTEXITCODE)."
    exit $LASTEXITCODE
}

Write-Host "Build succeeded."
