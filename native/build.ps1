param(
    [ValidateSet('x64', 'arm64')] [string] $Arch = 'x64',
    [switch] $Clean,
    [string[]] $Only = @()
)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$Native = $PSScriptRoot
$Artifacts = Join-Path $Root 'artifacts'
$Sources = Join-Path $Artifacts 'src'
$Build = Join-Path $Artifacts "build\$Arch"
$Prefix = Join-Path $Artifacts "native\$Arch\deps"
$Out = Join-Path $Artifacts "native\$Arch"

$versions = @{}
Get-Content (Join-Path $Native 'versions.env') | Where-Object { $_ -match '^\s*([A-Z0-9_]+)=(.*)$' } | ForEach-Object {
    $versions[$Matches[1]] = $Matches[2].Trim()
}

function Invoke-Checked([string] $File, [string[]] $Arguments, [string] $Log) {
    $ErrorActionPreference = 'Continue'
    if ($Log) {
        & $File @Arguments *>> $Log
    } else {
        & $File @Arguments
    }
    if ($LASTEXITCODE -ne 0) {
        if ($Log) { Get-Content $Log -Tail 40 | Write-Host }
        throw "$File $($Arguments -join ' ') failed with $LASTEXITCODE"
    }
}

function Enter-DevShell {
    $machine = [Environment]::GetEnvironmentVariable('Path', 'Machine')
    $user = [Environment]::GetEnvironmentVariable('Path', 'User')
    $env:Path = "$machine;$user;$env:Path"
    $extra = @("$env:ProgramFiles\NASM", "$env:LOCALAPPDATA\bin\NASM","$env:LOCALAPPDATA\Microsoft\WinGet\Links", "$env:USERPROFILE\.cargo\bin")
    $extra += Get-ChildItem "$env:APPDATA\Python\Python3*\Scripts" -Directory -ErrorAction SilentlyContinue | ForEach-Object FullName
    $env:Path = (($extra | Where-Object { Test-Path $_ }) -join ';') + ';' + $env:Path

    $programFilesX86 = [Environment]::GetFolderPath('ProgramFilesX86')
    $vswhere = Join-Path $programFilesX86 'Microsoft Visual Studio\Installer\vswhere.exe'
    $vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (-not $vs) { throw 'Visual Studio C++ build tools not found' }
    $hostArch = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'arm64' } else { 'x64' }
    $target = if ($hostArch -eq $Arch) { $Arch } else { "${hostArch}_$Arch" }
    $vcvars = Join-Path $vs 'VC\Auxiliary\Build\vcvarsall.bat'
    $env:Path = "$(Split-Path $vswhere);$env:Path"
    $ErrorActionPreference = 'Continue'
    cmd /c "`"$vcvars`" $target >nul 2>nul && set" 2>$null | ForEach-Object {
        if ($_ -match '^([^=]+)=(.*)$') { Set-Item "env:$($Matches[1])" $Matches[2] }
    }
}

function Get-Source([string] $Name, [string] $Key, [string[]] $Submodules = @()) {
    $dir = Join-Path $Sources $Name
    $commit = $versions["${Key}_COMMIT"]
    if (Test-Path (Join-Path $dir '.git')) {
        $head = (git -C $dir rev-parse HEAD).Trim()
        if ($head -eq $commit) { return $dir }
        Remove-Item -Recurse -Force $dir
    }
    New-Item -ItemType Directory -Force $Sources | Out-Null
    Invoke-Checked git @('-c', 'advice.detachedHead=false', 'clone', '--quiet', '--depth', '1', '--branch', $versions["${Key}_TAG"], $versions["${Key}_REPO"], $dir)
    $head = (git -C $dir rev-parse HEAD).Trim()
    if ($head -ne $commit) { throw "${Name}: expected commit $commit, got $head" }
    foreach ($module in $Submodules) {
        Invoke-Checked git @('-C', $dir, 'submodule', 'update', '--init', '--depth', '1', '--quiet', $module)
    }
    return $dir
}

$CommonCMake = @(
    '-G', 'Ninja',
    '-DCMAKE_BUILD_TYPE=Release',
    '-DCMAKE_POLICY_DEFAULT_CMP0091=NEW',
    '-DCMAKE_POLICY_VERSION_MINIMUM=3.5',
    '-DCMAKE_MSVC_RUNTIME_LIBRARY=MultiThreaded',
    '-DBUILD_SHARED_LIBS=OFF',
    "-DCMAKE_INSTALL_PREFIX=$Prefix",
    "-DCMAKE_PREFIX_PATH=$Prefix",
    '-DCMAKE_INSTALL_LIBDIR=lib',
    '-DCMAKE_C_FLAGS=/Gy /Gw',
    '-DCMAKE_CXX_FLAGS=/Gy /Gw /EHsc'
)
if ($Arch -eq 'arm64' -and $env:PROCESSOR_ARCHITECTURE -ne 'ARM64') {
    $CommonCMake += @('-DCMAKE_SYSTEM_NAME=Windows', '-DCMAKE_SYSTEM_PROCESSOR=ARM64', '-DCMAKE_SYSTEM_VERSION=10.0')
}

function Build-CMake([string] $Name, [string] $Source, [string[]] $Options, [string[]] $Targets = @()) {
    $dir = Join-Path $Build $Name
    $log = Join-Path $Build "$Name.log"
    if (Test-Path $dir) { Remove-Item -Recurse -Force $dir }
    if (Test-Path $log) { Remove-Item $log }
    Write-Host "[$Arch] $Name"
    Invoke-Checked cmake (@('-S', $Source, '-B', $dir) + $CommonCMake + $Options) $log
    if ($Targets.Count -gt 0) {
        Invoke-Checked cmake (@('--build', $dir, '--target') + $Targets) $log
    } else {
        Invoke-Checked cmake @('--build', $dir) $log
        Invoke-Checked cmake @('--install', $dir) $log
    }
    return $dir
}

function Find-Lib([string[]] $Names, [string] $In = $Prefix) {
    foreach ($name in $Names) {
        $hit = Get-ChildItem $In -Recurse -Filter $name -File -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($hit) { return $hit.FullName }
    }
    throw "none of $($Names -join ', ') found under $In"
}

$Steps = @($Only | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
function Should([string] $Step) { $Steps.Count -eq 0 -or $Steps -contains $Step }

Enter-DevShell
if ($Clean) { Remove-Item -Recurse -Force $Build, $Out -ErrorAction SilentlyContinue }
New-Item -ItemType Directory -Force $Build, $Prefix | Out-Null

if (Should 'zlib') {
    $src = Get-Source 'zlib' 'ZLIB'
    Build-CMake 'zlib' $src @('-DZLIB_BUILD_SHARED=OFF', '-DZLIB_BUILD_STATIC=ON', '-DZLIB_BUILD_TESTING=OFF', '-DZLIB_BUILD_EXAMPLES=OFF', '-DZLIB_INSTALL=ON') | Out-Null
}

if (Should 'jpeg') {
    $src = Get-Source 'libjpeg-turbo' 'LIBJPEG_TURBO'
    Build-CMake 'libjpeg-turbo' $src @('-DENABLE_SHARED=OFF', '-DENABLE_STATIC=ON', '-DWITH_TURBOJPEG=OFF', '-DWITH_TOOLS=OFF', '-DWITH_TESTS=OFF', '-DWITH_SIMD=ON', '-DWITH_CRT_DLL=OFF') | Out-Null
}

if (Should 'webp') {
    $src = Get-Source 'libwebp' 'LIBWEBP'
    Build-CMake 'libwebp' $src @('-DWEBP_BUILD_ANIM_UTILS=OFF', '-DWEBP_BUILD_CWEBP=OFF', '-DWEBP_BUILD_DWEBP=OFF', '-DWEBP_BUILD_GIF2WEBP=OFF',
        '-DWEBP_BUILD_IMG2WEBP=OFF', '-DWEBP_BUILD_VWEBP=OFF', '-DWEBP_BUILD_WEBPINFO=OFF', '-DWEBP_BUILD_WEBPMUX=OFF', '-DWEBP_BUILD_EXTRAS=OFF',
        '-DWEBP_BUILD_LIBWEBPMUX=OFF', '-DWEBP_USE_THREAD=ON') | Out-Null
}

if (Should 'dav1d') {
    $src = Get-Source 'dav1d' 'DAV1D'
    $dir = Join-Path $Build 'dav1d'
    $log = Join-Path $Build 'dav1d.log'
    if (Test-Path $dir) { Remove-Item -Recurse -Force $dir }
    if (Test-Path $log) { Remove-Item $log }
    Write-Host "[$Arch] dav1d"
    $mesonArgs = @('setup', $dir, $src, '--buildtype=release', '--default-library=static', '-Db_vscrt=mt', "--prefix=$Prefix", '--libdir=lib',
        '-Denable_tools=false', '-Denable_tests=false', '-Denable_examples=false', '-Dlogging=false')
    if ($Arch -eq 'arm64') {
        $mesonArgs += '-Denable_asm=false'
        if ($env:PROCESSOR_ARCHITECTURE -ne 'ARM64') {
            $cross = Join-Path $Build 'meson-arm64.txt'
            @"
[binaries]
c = 'cl'
cpp = 'cl'
ar = 'lib'
windres = 'rc'

[host_machine]
system = 'windows'
cpu_family = 'aarch64'
cpu = 'aarch64'
endian = 'little'
"@ | Set-Content -Encoding ascii $cross
            $mesonArgs += "--cross-file=$cross"
        }
    }
    Invoke-Checked meson $mesonArgs $log
    Invoke-Checked meson @('install', '-C', $dir) $log
}

if (Should 'avif') {
    $src = Get-Source 'libavif' 'LIBAVIF'
    $dav1dLib = Find-Lib @('libdav1d.a', 'dav1d.lib')
    Build-CMake 'libavif' $src @('-DAVIF_CODEC_DAV1D=SYSTEM', '-DAVIF_LIBYUV=OFF', '-DAVIF_LIBSHARPYUV=OFF', '-DAVIF_LIBXML2=OFF',
        '-DAVIF_JPEG=OFF', '-DAVIF_ZLIBPNG=OFF', '-DAVIF_BUILD_APPS=OFF', '-DAVIF_BUILD_TESTS=OFF', '-DAVIF_BUILD_EXAMPLES=OFF',
        "-DDAV1D_INCLUDE_DIR=$Prefix\include", "-DDAV1D_LIBRARY=$dav1dLib") | Out-Null
}

if (Should 'jxl') {
    $src = Get-Source 'libjxl' 'LIBJXL' @('third_party/highway', 'third_party/brotli', 'third_party/skcms')
    Build-CMake 'libjxl' $src @('-DBUILD_TESTING=OFF', '-DJPEGXL_ENABLE_TOOLS=OFF', '-DJPEGXL_ENABLE_JPEGLI=OFF', '-DJPEGXL_ENABLE_BENCHMARK=OFF',
        '-DJPEGXL_ENABLE_EXAMPLES=OFF', '-DJPEGXL_ENABLE_MANPAGES=OFF', '-DJPEGXL_ENABLE_DOXYGEN=OFF', '-DJPEGXL_ENABLE_SJPEG=OFF',
        '-DJPEGXL_ENABLE_OPENEXR=OFF', '-DJPEGXL_ENABLE_JNI=OFF', '-DJPEGXL_ENABLE_PLUGINS=OFF', '-DJPEGXL_ENABLE_VIEWERS=OFF',
        '-DJPEGXL_ENABLE_FUZZERS=OFF', '-DJPEGXL_ENABLE_DEVTOOLS=OFF', '-DJPEGXL_ENABLE_SKCMS=ON', '-DJPEGXL_BUNDLE_LIBPNG=OFF',
        '-DJPEGXL_ENABLE_TRANSCODE_JPEG=OFF', '-DJPEGXL_ENABLE_BOXES=ON', '-DJPEGXL_STATIC=OFF',
        '-DJPEGXL_FORCE_SYSTEM_BROTLI=OFF', '-DJPEGXL_FORCE_SYSTEM_HWY=OFF', '-DJPEGXL_FORCE_SYSTEM_LCMS2=OFF', '-DHWY_ENABLE_TESTS=OFF',
        '-DHWY_ENABLE_EXAMPLES=OFF', '-DHWY_ENABLE_CONTRIB=OFF', '-DBROTLI_DISABLE_TESTS=ON') | Out-Null
    $jxlBuild = Join-Path $Build 'libjxl'
    Copy-Item (Find-Lib @('jxl_dec-static.lib', 'jxl_dec.lib') $jxlBuild) (Join-Path $Prefix 'lib\jxl_dec_only.lib') -Force
}

if (Should 'qpdf') {
    $src = Get-Source 'qpdf' 'QPDF'
    $zlib = Find-Lib @('zs.lib', 'zlibstatic.lib', 'zlib.lib')
    $jpeg = Find-Lib @('jpeg-static.lib')
    $dir = Build-CMake 'qpdf' $src @('-DBUILD_STATIC_LIBS=ON', '-DBUILD_DOC=OFF', '-DINSTALL_EXAMPLES=OFF', '-DINSTALL_MANUAL=OFF',
        '-DREQUIRE_CRYPTO_NATIVE=ON', '-DUSE_IMPLICIT_CRYPTO=OFF', '-DREQUIRE_CRYPTO_OPENSSL=OFF', '-DREQUIRE_CRYPTO_GNUTLS=OFF',
        "-DZLIB_H_PATH=$Prefix\include", "-DZLIB_LIB_PATH=$zlib",
        "-DLIBJPEG_H_PATH=$Prefix\include", "-DLIBJPEG_LIB_PATH=$jpeg", '-DSTATIC_JPEG=ON') @('libqpdf')
    Copy-Item (Find-Lib @('qpdf.lib', 'libqpdf.lib', 'qpdf_static.lib') $dir) (Join-Path $Prefix 'lib\qpdf_static.lib') -Force
    New-Item -ItemType Directory -Force (Join-Path $Prefix 'include\qpdf') | Out-Null
    Copy-Item (Join-Path $src 'include\qpdf\*') (Join-Path $Prefix 'include\qpdf') -Recurse -Force
    Get-ChildItem $dir -Recurse -Filter '*.h' | Where-Object { $_.DirectoryName -like '*include\qpdf' } | Copy-Item -Destination (Join-Path $Prefix 'include\qpdf') -Force
}

if (Should 'oxipng') {
    $triple = if ($Arch -eq 'arm64') { 'aarch64-pc-windows-msvc' } else { 'x86_64-pc-windows-msvc' }
    Write-Host "[$Arch] oxipng"
    Invoke-Checked rustup @('target', 'add', $triple) (Join-Path $Build 'oxipng.log')
    $env:RUSTFLAGS = '-C target-feature=+crt-static'
    $env:CARGO_TARGET_DIR = Join-Path $Build 'cargo'
    Invoke-Checked cargo @('build', '--release', '--locked', '--target', $triple, '--manifest-path', (Join-Path $Root 'Rust\oxipng-ffi\Cargo.toml')) (Join-Path $Build 'oxipng.log')
    Remove-Item env:RUSTFLAGS, env:CARGO_TARGET_DIR
    Copy-Item (Join-Path $Build "cargo\$triple\release\oxipng_ffi.lib") (Join-Path $Prefix 'lib\oxipng_ffi.lib') -Force
}

if (Should 'smznative') {
    $deps = @(
        (Find-Lib @('jpeg-static.lib')),
        (Find-Lib @('libwebp.lib', 'webp.lib')),
        (Find-Lib @('libsharpyuv.lib', 'sharpyuv.lib')),
        (Find-Lib @('avif.lib')),
        (Find-Lib @('libdav1d.a', 'dav1d.lib')),
        (Find-Lib @('jxl_dec_only.lib')),
        (Find-Lib @('hwy.lib')),
        (Find-Lib @('brotlidec.lib', 'brotlidec-static.lib')),
        (Find-Lib @('brotlicommon.lib', 'brotlicommon-static.lib')),
        (Find-Lib @('qpdf_static.lib')),
        (Find-Lib @('zs.lib', 'zlibstatic.lib')),
        (Find-Lib @('oxipng_ffi.lib'))
    )
    $skcms = Get-ChildItem $Prefix, (Join-Path $Build 'libjxl') -Recurse -Filter '*skcms*.lib' -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($skcms) { $deps += $skcms.FullName }
    $depList = ($deps | ForEach-Object { $_ -replace '\\', '/' }) -join ';'
    $dir = Build-CMake 'smznative' $Native @("-DSMZ_DEPS=$depList", "-DSMZ_PREFIX=$($Prefix -replace '\\','/')") @('smznative', 'smznative_static')
    New-Item -ItemType Directory -Force $Out | Out-Null
    Copy-Item (Join-Path $dir 'smznative.dll'), (Join-Path $dir 'smznative_static.lib') $Out -Force
    if (Test-Path (Join-Path $dir 'smznative.pdb')) { Copy-Item (Join-Path $dir 'smznative.pdb') $Out -Force }
    $deps | Set-Content -Encoding utf8 (Join-Path $Out 'static-libs.txt')
    Write-Host "[$Arch] done: $Out"
}
