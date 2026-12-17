# Windows Build & Self-Contained Release Instructions

## Prerequisites (Windows 10 / Windows 11 x64 or ARM64)
1. Install **.NET 10 SDK** (`10.0.100` or later):
   ```powershell
   winget install Microsoft.DotNet.SDK.10
   ```
2. Verify installation:
   ```powershell
   dotnet --version
   ```
3. *(Optional, for `.exe` installer packaging)* Install **Inno Setup 6**:
   ```powershell
   winget install JRSoftware.InnoSetup
   ```

## Restore, Build & Run Unit Tests
From the `windows-solution` directory:
```powershell
dotnet restore TateActivationManager.sln
dotnet build TateActivationManager.sln -c Release
dotnet test TateActivationManager.sln -c Release --verbosity normal
```

## Run the WPF Application Locally (Development)
```powershell
dotnet run --project src\TateActivationManager.App\TateActivationManager.App.csproj -c Debug
```

## Self-Contained Single-File Release Build (No .NET Runtime Required on Target PC)
Produces a single standalone executable (`TateDeveloperActivationManager.exe`) bundling the .NET 10 runtime, WPF, SQLite native `e_sqlite3.dll`, BouncyCastle, and QRCoder:
```powershell
dotnet publish src\TateActivationManager.App\TateActivationManager.App.csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -o publish\win-x64
```
For Windows ARM64 machines, replace `-r win-x64` with `-r win-arm64` and `-o publish\win-arm64`.

## Create Standalone Windows Executable Installer (`.exe`)
After running the `dotnet publish` command above (without `PublishSingleFile` or with `PublishSingleFile`, both work with the Inno Setup script):
```powershell
& "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" installer\TateActivationManager.iss
```
The signed/packaged installer is written to:
`release-installer\TateDeveloperActivationManager-Setup-1.0.0-win-x64.exe`

## Local Data Storage & Backup
- SQLite database location: `%LocalAppData%\TATE\DeveloperActivationManager\tate_activation.db`
- Private Ed25519 key material is encrypted via Windows DPAPI (`DataProtectionScope.CurrentUser`) inside the `signing_keys` table.
- Always back up both your Windows User Account DPAPI credentials / recovery keys and the SQLite `.db` backup exported from **Security & Keys -> Export Verified SQLite Backup**.
