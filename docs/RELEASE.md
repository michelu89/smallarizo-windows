# Releasing Smallarizo for Windows

## Automatic release (recommended)

1. Open *Actions → Windows Release → Run workflow* on GitHub, choose the `main` branch and enter the version, for example `1.2.0` (format `X.Y.Z`).
2. The workflow
   - checks the version format,
   - runs the complete CI (`windows-ci.yml`) with this version: native libraries for x64 and ARM64, unit tests, licence list check, Native AOT publish with `-p:Version=<version>`, self test and release tests for both architectures,
   - builds the packages with `packaging/Build-Packages.ps1`: an MSIX bundle (x64 and ARM64), a portable ZIP per architecture and `SHA256SUMS.txt`,
   - uploads the packages as a workflow artifact (kept for 30 days),
   - creates the tag `windows-v<version>` and a **draft pre-release** with the packages attached.
3. The files from the workflow are **not signed**. Before publishing, download them, sign the executables and the MSIX bundle with the release certificate, rebuild `SHA256SUMS.txt` and replace the attachments of the draft.
4. Check the draft on GitHub (install the signed MSIX, start the portable ZIP once). When it is good, publish it; untick “Set as a pre-release” to make it the latest release.

The tag prefix `windows-v` keeps the Windows releases apart from the Mac releases. The version is not stored in the repository; it only applies to the released build and appears in Settings → About.

## Continuous integration

Every pull request and every push to `main` runs `.github/workflows/windows-ci.yml`:

- **Native libraries** builds libjpeg-turbo, libwebp, libavif with dav1d, libjxl, qpdf, zlib and oxipng for x64 and ARM64 from `native/versions.env`; the result is cached until the native or Rust sources change.
- **Build, test and smoke test (x64)** runs `dotnet test`, checks that `ThirdPartyLicenses.json` is up to date, publishes with Native AOT, runs the self test (`Smallarizo.exe --selftest`) and the release tests against the published files (no networking imports, only `runFullTrust`, licences complete, `ThirdParty/` in sync).
- **Publish and smoke test (ARM64)** does the same publish, self test and import check on an ARM64 runner.
- **zizmor** checks the workflows for security problems and reports to code scanning.
- **OSV scan** checks the lockfiles (NuGet, Rust crates) and, through `tools/check-native-vulnerabilities.py`, the pinned commits of the C libraries against the OSV database. Findings that were reviewed and do not affect the app are listed with a reason in `tools/native-vulnerabilities-accepted.txt`.
- **Dependency review** (pull requests only) fails on new dependencies with high-severity vulnerabilities or licences outside the permissive allow list.

CodeQL (`.github/workflows/codeql.yml`) analyses the C# code and the workflows on every push to `main`, once a week and on pull requests that change them.

Dependabot (`.github/dependabot.yml`) proposes updates for the pinned actions, the NuGet packages and the Rust crates once a week, after a cooling-off period of seven days.

## Manual release

### 1. Update libraries and the licence list

```powershell
./native/build.ps1 -Arch x64
./native/build.ps1 -Arch arm64
dotnet run --project tools/Smallarizo.Tools -c Release -- licenses . src/Smallarizo.App/Assets/ThirdPartyLicenses.json
```

When a library version changes, update its folder in `ThirdParty/` too; the release tests compare it with the licence list.

### 2. Tests

```powershell
dotnet test Smallarizo.slnx
```

### 3. Publish and self test

```powershell
dotnet publish src/Smallarizo.App -c Release -r win-x64 -o artifacts/publish/win-x64 -p:Version=1.2.0
dotnet publish src/Smallarizo.App -c Release -r win-arm64 -o artifacts/publish/win-arm64 -p:Version=1.2.0
artifacts/publish/win-x64/Smallarizo.exe --selftest $env:TEMP\smz-selftest
$env:SMZ_REQUIRE_PUBLISH = '1'; dotnet test tests/Smallarizo.Release.Tests -c Release
```

The self test writes `selftest.txt` into the given folder and exits with 0 when every check passed.

### 4. Packages

```powershell
./packaging/Build-Packages.ps1 -Version 1.2.0
```

The packages end up in `artifacts/packages`. Sign them, rebuild `SHA256SUMS.txt`, then create the release `windows-v1.2.0` on GitHub by hand and attach the files.

### 5. Manual checks

Go through [TESTING.md](TESTING.md) on a clean Windows 11 installation, at least sections 1 to 3 and the MSIX checks.
