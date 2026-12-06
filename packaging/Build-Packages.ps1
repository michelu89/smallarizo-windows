param(
    [Parameter(Mandatory)] [string] $Version,
    [string[]] $Architectures = @('x64', 'arm64'),
    [string] $PublishRoot = (Join-Path $PSScriptRoot '..\artifacts\publish'),
    [string] $OutDir = (Join-Path $PSScriptRoot '..\artifacts\packages')
)

$ErrorActionPreference = 'Stop'

function Find-SdkTool([string] $name) {
    $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    $tool = Get-ChildItem $kits -Recurse -Filter $name -ErrorAction SilentlyContinue |
        Where-Object { $_.Directory.Name -eq 'x64' } |
        Sort-Object { [version]$_.Directory.Parent.Name } -Descending |
        Select-Object -First 1
    if (-not $tool) { throw "$name not found in the Windows SDK" }
    $tool.FullName
}

if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Version must look like 1.2.3" }
$packageVersion = "$Version.0"
$makeAppx = Find-SdkTool 'makeappx.exe'
New-Item -ItemType Directory -Force $OutDir | Out-Null
$OutDir = (Resolve-Path $OutDir).Path
$msixFiles = @()

foreach ($arch in $Architectures) {
    $publish = Join-Path $PublishRoot "win-$arch"
    if (-not (Test-Path (Join-Path $publish 'Smallarizo.exe'))) { throw "No published build in $publish" }

    $zip = Join-Path $OutDir "Smallarizo-$Version-win-$arch-portable.zip"
    if (Test-Path $zip) { Remove-Item $zip }
    $staging = Join-Path ([IO.Path]::GetTempPath()) "smz-zip-$arch"
    if (Test-Path $staging) { Remove-Item -Recurse -Force $staging }
    Copy-Item -Recurse $publish (Join-Path $staging 'Smallarizo')
    Compress-Archive -Path (Join-Path $staging 'Smallarizo') -DestinationPath $zip -CompressionLevel Optimal
    Remove-Item -Recurse -Force $staging

    $layout = Join-Path ([IO.Path]::GetTempPath()) "smz-msix-$arch"
    if (Test-Path $layout) { Remove-Item -Recurse -Force $layout }
    Copy-Item -Recurse $publish $layout
    Copy-Item -Recurse -Force (Join-Path $PSScriptRoot 'Assets\*') (Join-Path $layout 'Assets')
    Copy-Item (Join-Path $layout 'Smallarizo.pri') (Join-Path $layout 'resources.pri')
    $manifest = Get-Content -Raw (Join-Path $PSScriptRoot 'AppxManifest.xml')
    $manifest = $manifest.Replace('$VERSION$', $packageVersion).Replace('$ARCH$', $arch)
    [IO.File]::WriteAllText((Join-Path $layout 'AppxManifest.xml'), $manifest, [Text.UTF8Encoding]::new($false))

    $msix = Join-Path $OutDir "Smallarizo-$Version-win-$arch.msix"
    $output = & $makeAppx pack /o /h SHA256 /d $layout /p $msix
    if ($LASTEXITCODE -ne 0) { $output | Out-Host; throw "makeappx pack failed for $arch" }
    Remove-Item -Recurse -Force $layout
    $msixFiles += $msix
}

if ($msixFiles.Count -gt 1) {
    $bundleDir = Join-Path ([IO.Path]::GetTempPath()) 'smz-bundle'
    if (Test-Path $bundleDir) { Remove-Item -Recurse -Force $bundleDir }
    New-Item -ItemType Directory $bundleDir | Out-Null
    $msixFiles | ForEach-Object { Copy-Item $_ $bundleDir }
    $bundle = Join-Path $OutDir "Smallarizo-$Version.msixbundle"
    $output = & $makeAppx bundle /o /bv $packageVersion /d $bundleDir /p $bundle
    if ($LASTEXITCODE -ne 0) { $output | Out-Host; throw 'makeappx bundle failed' }
    Remove-Item -Recurse -Force $bundleDir
}

Get-ChildItem $OutDir -File | Where-Object { $_.Extension -in '.zip', '.msix', '.msixbundle' } | ForEach-Object {
    $hash = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $($_.Name)"
} | Set-Content -Encoding ascii (Join-Path $OutDir 'SHA256SUMS.txt')

Get-ChildItem $OutDir -File | Select-Object Name, @{ n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } } | Format-Table | Out-Host
