param([string]$Endpoint, [string]$PairEndpoint, [string]$Serial)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$adb = Join-Path $root '.android-sdk/platform-tools/adb.exe'
$gradle = Get-Content (Join-Path $root 'android/app/build.gradle') -Raw
$version = [regex]::Match($gradle, "versionName\s+'([^']+)'").Groups[1].Value
$code = [regex]::Match($gradle, 'versionCode\s+(\d+)').Groups[1].Value
$apk = Join-Path $root "android/app/build/outputs/dist/DeskGlow-Android-v$version.apk"
if (!$version -or !$code -or !(Test-Path -LiteralPath $apk)) { throw 'Build the current Android APK before deployment.' }
if (!(Test-Path -LiteralPath $adb)) { $adb = (Get-Command adb -ErrorAction Stop).Source }
if ($PairEndpoint) {
    & $adb pair $PairEndpoint
    if ($LASTEXITCODE) { throw 'Pairing failed. Use the address and code from the open pairing dialog.' }
}
if ($Endpoint) {
    & $adb connect $Endpoint
    if ($LASTEXITCODE) { throw 'Wireless connection failed.' }
    $Serial = $Endpoint
}
$listing = & $adb devices
if ($LASTEXITCODE) { throw 'ADB server unavailable.' }
$ready = @($listing | ForEach-Object { if ($_ -match '^(\S+)\s+device$') { $Matches[1] } } | Where-Object { $_ -notlike 'emulator-*' })
if (!$Serial -and $ready.Count -eq 1) { $Serial = $ready[0] }
if (!$Serial -or $Serial -notin $ready) { throw 'Connect and authorize one phone, or specify -Serial or -Endpoint. No APK installed.' }
& $adb -s $Serial install -r $apk
if ($LASTEXITCODE) { throw 'APK installation failed.' }
$info = & $adb -s $Serial shell dumpsys package app.deskglow
if ($LASTEXITCODE -or !($info -match "^\s*versionName=$([regex]::Escape($version))\s*$") -or !($info -match "^\s*versionCode=$code\b")) { throw 'Installed version verification failed.' }
Write-Host "DeskGlow v$version (code $code) installed on $Serial."
