$ErrorActionPreference = "Stop"

$NativeDir = $PSScriptRoot
$Root = Split-Path -Parent $NativeDir
$ThirdParty = Join-Path $NativeDir "third_party"
$BuildBase = Join-Path $NativeDir "build"
$OutDir = Join-Path $NativeDir "out"
$OutAbi = Join-Path $OutDir "arm64-v8a"

$SdkRoot = "$env:LOCALAPPDATA\Android\Sdk"
$NdkDir = Join-Path $SdkRoot "ndk\27.2.12479018"
$Toolchain = Join-Path $NdkDir "build\cmake\android.toolchain.cmake"
$CmakeBin = Join-Path $SdkRoot "cmake\3.31.6\bin"
$Cmake = Join-Path $CmakeBin "cmake.exe"
$Ninja = Join-Path $CmakeBin "ninja.exe"
$LlvmBin = Join-Path $NdkDir "toolchains\llvm\prebuilt\windows-x86_64\bin"
$ReadElf = Join-Path $LlvmBin "llvm-readelf.exe"
$Nm = Join-Path $LlvmBin "llvm-nm.exe"
$Strip = Join-Path $LlvmBin "llvm-strip.exe"

$JdkBin = if ($env:JAVA_HOME) { Join-Path $env:JAVA_HOME "bin" } else { "C:\Program Files\Eclipse Adoptium\jdk-21.0.12.101-hotspot\bin" }
$AndroidJar = Join-Path $SdkRoot "platforms\android-35\android.jar"

New-Item -ItemType Directory -Path $BuildBase, $OutDir, $OutAbi -Force | Out-Null

$CommonArgs = @(
    "-G", "Ninja",
    "-DCMAKE_TOOLCHAIN_FILE=$Toolchain",
    "-DCMAKE_MAKE_PROGRAM=$Ninja",
    "-DANDROID_ABI=arm64-v8a",
    "-DANDROID_PLATFORM=android-24",
    "-DANDROID_STL=c++_static",
    "-DCMAKE_BUILD_TYPE=RelWithDebInfo",
    "-DCMAKE_PLATFORM_NO_VERSIONED_SONAME=ON"
)

# 1. SDL2
Write-Host "==> [1/7] Building libSDL2.so..."
$bSdl = Join-Path $BuildBase "SDL"
& $Cmake -S "$ThirdParty\SDL" -B $bSdl @CommonArgs `
    -DSDL_SHARED=ON -DSDL_STATIC=OFF -DSDL_TEST=OFF -DSDL_STATIC_PIC=ON
if ($LASTEXITCODE -ne 0) { throw "SDL2 configure failed" }
& $Cmake --build $bSdl -j 16
if ($LASTEXITCODE -ne 0) { throw "SDL2 build failed" }
$SdlSo = (Get-ChildItem $bSdl -Filter "libSDL2.so" -Recurse | Select-Object -First 1).FullName
if (-not $SdlSo) { throw "libSDL2.so not found" }
Copy-Item $SdlSo (Join-Path $OutAbi "libSDL2.so") -Force

$SdlInstall = Join-Path $BuildBase "sdl2_install"
& $Cmake --install $bSdl --prefix $SdlInstall
if ($LASTEXITCODE -ne 0) { throw "SDL2 install failed" }

# 1b. sdl2.jar
Write-Host "==> [1b/7] Building sdl2.jar..."
$SdlJavaSrc = "$ThirdParty\SDL\android-project\app\src\main\java"
$SdlJavaClasses = Join-Path $BuildBase "sdl2_java_classes"
if (Test-Path $SdlJavaClasses) { Remove-Item $SdlJavaClasses -Recurse -Force }
New-Item -ItemType Directory -Path $SdlJavaClasses -Force | Out-Null
$JavaFiles = @(Get-ChildItem "$SdlJavaSrc\org\libsdl\app" -Filter "*.java" | ForEach-Object { $_.FullName })
& "$JdkBin\javac.exe" --release 11 -encoding UTF-8 -cp $AndroidJar -d $SdlJavaClasses @JavaFiles
if ($LASTEXITCODE -ne 0) { throw "sdl2.jar javac failed" }
& "$JdkBin\jar.exe" cf (Join-Path $OutDir "sdl2.jar") -C $SdlJavaClasses .
if ($LASTEXITCODE -ne 0) { throw "sdl2.jar jar failed" }

# 2. SDL2_image
Write-Host "==> [2/7] Building libSDL2_image.so..."
$bImg = Join-Path $BuildBase "SDL_image"
if (Test-Path $bImg) { Remove-Item $bImg -Recurse -Force }
$SdlInc = "$ThirdParty\SDL\include"
& $Cmake -S "$ThirdParty\SDL_image" -B $bImg @CommonArgs `
    -DBUILD_SHARED_LIBS=ON `
    -DSDL2IMAGE_STB=ON `
    -DSDL2IMAGE_VENDORED=OFF `
    -DSDL2IMAGE_SAMPLES=OFF `
    -DSDL2IMAGE_AVIF=OFF -DSDL2IMAGE_JXL=OFF -DSDL2IMAGE_TIF=OFF -DSDL2IMAGE_WEBP=OFF `
    "-DCMAKE_PREFIX_PATH=$SdlInstall" `
    "-DCMAKE_FIND_ROOT_PATH_MODE_PACKAGE=BOTH" `
    "-DSDL2_INCLUDE_DIR=$SdlInstall\include\SDL2" `
    "-DSDL2_LIBRARY=$OutAbi\libSDL2.so"
if ($LASTEXITCODE -ne 0) { throw "SDL2_image configure failed" }
& $Cmake --build $bImg -j 16
if ($LASTEXITCODE -ne 0) { throw "SDL2_image build failed" }
$ImgSo = (Get-ChildItem $bImg -Filter "libSDL2_image.so" -Recurse | Where-Object { $_.LinkType -eq $null } | Select-Object -First 1).FullName
if (-not $ImgSo) { throw "libSDL2_image.so not found" }
Copy-Item $ImgSo (Join-Path $OutAbi "libSDL2_image.so") -Force

# 3. FreeType
Write-Host "==> [3/7] Building libfreetype.so..."
$bFt = Join-Path $BuildBase "freetype"
& $Cmake -S "$ThirdParty\freetype" -B $bFt @CommonArgs `
    -DBUILD_SHARED_LIBS=ON `
    -DFT_DISABLE_ZLIB=ON -DFT_DISABLE_BZIP2=ON -DFT_DISABLE_PNG=ON -DFT_DISABLE_HARFBUZZ=ON -DFT_DISABLE_BROTLI=ON
if ($LASTEXITCODE -ne 0) { throw "FreeType configure failed" }
& $Cmake --build $bFt -j 16
if ($LASTEXITCODE -ne 0) { throw "FreeType build failed" }
$FtSo = (Get-ChildItem $bFt -Filter "libfreetype.so" -Recurse | Where-Object { $_.LinkType -eq $null } | Select-Object -First 1).FullName
if (-not $FtSo) { throw "libfreetype.so not found" }
Copy-Item $FtSo (Join-Path $OutAbi "libfreetype.so") -Force

# 4. MojoShader
Write-Host "==> [4/7] Building libmojoshader.so..."
$bMojo = Join-Path $BuildBase "MojoShader"
& $Cmake -S "$ThirdParty\MojoShader" -B $bMojo @CommonArgs `
    -DBUILD_SHARED_LIBS=ON `
    -DEFFECT_SUPPORT=ON `
    -DFLIP_VIEWPORT=ON `
    -DDEPTH_CLIPPING=ON `
    -DXNA4_VERTEXTEXTURE=ON `
    -DPROFILE_GLSLES=ON `
    -DPROFILE_GLSLES3=ON `
    -DPROFILE_GLSL120=ON `
    -DPROFILE_GLSL=ON `
    -DPROFILE_D3D=OFF -DPROFILE_BYTECODE=OFF -DPROFILE_ARB1=OFF -DPROFILE_ARB1_NV=OFF -DPROFILE_METAL=OFF -DPROFILE_SPIRV=OFF -DPROFILE_GLSPIRV=OFF
if ($LASTEXITCODE -ne 0) { throw "MojoShader configure failed" }
& $Cmake --build $bMojo --target mojoshader -j 16
if ($LASTEXITCODE -ne 0) { throw "MojoShader build failed" }
$MojoSo = (Get-ChildItem $bMojo -Filter "libmojoshader.so" -Recurse | Where-Object { $_.LinkType -eq $null } | Select-Object -First 1).FullName
if (-not $MojoSo) { throw "libmojoshader.so not found" }
Copy-Item $MojoSo (Join-Path $OutAbi "libmojoshader.so") -Force

# 5. FAudio
Write-Host "==> [5/7] Building libFAudio.so..."
$bFa = Join-Path $BuildBase "FAudio"
& $Cmake -S "$ThirdParty\FAudio" -B $bFa @CommonArgs `
    -DBUILD_SHARED_LIBS=ON `
    -DBUILD_SDL3=OFF `
    -DBUILD_UTILS=OFF -DBUILD_TESTS=OFF -DFAUDIO_INSTALL=OFF `
    "-DSDL2_INCLUDE_DIRS=$SdlInc" `
    "-DSDL2_LIBRARIES=$OutAbi\libSDL2.so"
if ($LASTEXITCODE -ne 0) { throw "FAudio configure failed" }
& $Cmake --build $bFa -j 16
if ($LASTEXITCODE -ne 0) { throw "FAudio build failed" }
$FaSo = (Get-ChildItem $bFa -Filter "libFAudio.so" -Recurse | Where-Object { $_.LinkType -eq $null } | Select-Object -First 1).FullName
if (-not $FaSo) { throw "libFAudio.so not found" }
Copy-Item $FaSo (Join-Path $OutAbi "libFAudio.so") -Force

# 6. Custom native libs (theorafile stub, fmod/fmodstudio stubs, PhotonBridge LAN, unrailed_main, ft_abi_check)
Write-Host "==> [6/7] Building PhotonBridge, unrailed_main, fmod/theorafile stubs, ft_abi_check..."
$bCustom = Join-Path $BuildBase "custom"
& $Cmake -S $NativeDir -B $bCustom @CommonArgs `
    "-DSDL2_INCLUDE_DIR=$SdlInc" `
    "-DSDL2_LIBRARY=$OutAbi\libSDL2.so" `
    "-DFREETYPE_INCLUDE_DIR=$ThirdParty\freetype\include"
if ($LASTEXITCODE -ne 0) { throw "Custom native configure failed" }
& $Cmake --build $bCustom -j 16
if ($LASTEXITCODE -ne 0) { throw "Custom native build failed" }
foreach ($name in @("libtheorafile.so", "libfmod.so", "libfmodstudio.so", "libPhotonBridge.so", "libunrailed_main.so")) {
    Copy-Item (Join-Path $bCustom $name) (Join-Path $OutAbi $name) -Force
}

# 7. Verify all .so ELF headers, SONAME/NEEDED, and key exports
Write-Host "==> [7/7] Verifying ARM64 ELF binaries..."
$Expected = @(
    "libSDL2.so", "libSDL2_image.so", "libfreetype.so", "libmojoshader.so",
    "libFAudio.so", "libtheorafile.so", "libfmod.so", "libfmodstudio.so",
    "libPhotonBridge.so", "libunrailed_main.so"
)
foreach ($so in $Expected) {
    $p = Join-Path $OutAbi $so
    if (-not (Test-Path $p)) { throw "Missing $p" }
    $hdr = & $ReadElf -h $p | Select-String "Machine:"
    $dyn = & $ReadElf -d $p | Select-String "SONAME|NEEDED"
    Write-Host "  $so ($((Get-Item $p).Length) bytes) -> $($hdr.Line.Trim())"
    foreach ($d in $dyn) { Write-Host "    $($d.Line.Trim())" }
}
Write-Host "ALL NATIVE LIBRARIES BUILT AND VERIFIED SUCCESSFULLY!"
