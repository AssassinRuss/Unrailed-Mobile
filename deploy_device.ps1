param(
    [string]$Serial = ""
)

$ErrorActionPreference = "Stop"

$AndroidHome = if ($env:ANDROID_HOME) { $env:ANDROID_HOME } else { Join-Path $env:LOCALAPPDATA "Android\Sdk" }
$Adb = Join-Path $AndroidHome "platform-tools\adb.exe"
if (!(Test-Path $Adb)) {
    throw "adb.exe not found at $Adb"
}

$ApkPath = Join-Path $PSScriptRoot "Unrailed-Android-arm64-Release.apk"
if (!(Test-Path $ApkPath)) {
    $ApkPath = Join-Path $PSScriptRoot "app\bin\Release\net9.0-android\android-arm64\com.mobileports.unrailed-Signed.apk"
}
if (!(Test-Path $ApkPath)) {
    throw "Release APK not found: $ApkPath"
}

$AdbBaseArgs = @()
if ($Serial -ne "") {
    $AdbBaseArgs += @("-s", $Serial)
}

Write-Host "Checking connected ADB device(s)..."
& $Adb @AdbBaseArgs wait-for-device
if ($LASTEXITCODE -ne 0) { throw "No ADB device available" }

Write-Host "Device ABI & Model:"
& $Adb @AdbBaseArgs shell getprop ro.product.model
& $Adb @AdbBaseArgs shell getprop ro.product.cpu.abi

Write-Host "Installing standalone Release APK (confirm USB install prompt on device if shown)..."
$installOut = & $Adb @AdbBaseArgs install -r $ApkPath 2>&1
$installOut | ForEach-Object { Write-Host $_ }
if ($LASTEXITCODE -ne 0) {
    if ($installOut -match "INSTALL_FAILED_UPDATE_INCOMPATIBLE") {
        Write-Host "Incompatible previous signature detected, reinstalling cleanly..."
        & $Adb @AdbBaseArgs uninstall com.mobileports.unrailed
        & $Adb @AdbBaseArgs install $ApkPath
        if ($LASTEXITCODE -ne 0) { throw "APK installation failed with exit code $LASTEXITCODE" }
    } else {
        throw "APK installation failed with exit code $LASTEXITCODE"
    }
}

Write-Host "Launching Unrailed!"
& $Adb @AdbBaseArgs shell am start -n "com.mobileports.unrailed/com.mobileports.unrailed.UnrailedActivity"
Write-Host "Done!"
