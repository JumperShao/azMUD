<#
.SYNOPSIS
  Builds self-contained Windows packages of azMUD: artifacts/windows/azMUD-<version>-win-<arch>.zip.

.DESCRIPTION
  Runs on Windows, and with PowerShell 7 (pwsh) on macOS/Linux too: .NET cross-publishes, including the
  executable's icon (build/icon/azMUD.ico) and version resources.
  The zip holds a folder azMUD-<version>-win-<arch>\ with azMUD.exe and everything it needs; unzip and run.
  Publishing is single-file by default: every managed DLL (and the .NET runtime) is bundled into azMUD.exe, so the
  folder holds only azMUD.exe, the native Skia/HarfBuzz/SQLite/Lua libraries and Spelling/, plus data/common with the
  shared Lua scripts from the repository. PDBs are embedded in the assemblies. -NoSingleFile keeps the old layout with
  the hundreds of loose DLLs.
  Publishing is NOT trimmed by default: full trimming removes framework methods that runtime-loaded C# plugins call,
  so #CSLOAD would fail with MissingMethodException. Use -Trim only for a smaller package that does not load plugins.

.EXAMPLE
  pwsh build/package-windows.ps1                 # win-x64 and win-arm64 (no-trim, plugin-ready)
  pwsh build/package-windows.ps1 -Arch x64 -Version 1.2.3
  pwsh build/package-windows.ps1 -EnableTrim      # trimmed/smaller (plugins will NOT load)
  pwsh build/package-windows.ps1 -NoSingleFile    # the old, loose-DLL layout
#>
[CmdletBinding()]
param(
    [ValidateSet('x64', 'arm64')]
    [string[]] $Arch = @('x64', 'arm64'),
    [string] $Version = '',
    [switch] $NoReadyToRun,
    [switch] $EnableTrim,
    [switch] $NoSingleFile,
    [string] $Out = ''
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src/AzMud.App/AzMud.App.csproj'
if (-not $Out) { $Out = Join-Path $root 'artifacts/windows' }
New-Item -ItemType Directory -Force -Path $Out | Out-Null

function Invoke-Native([string] $exe, [string[]] $arguments) {
    & $exe @arguments
    if ($LASTEXITCODE -ne 0) { throw "$exe failed with exit code $LASTEXITCODE" }
}

if (-not $Version) {
    # From git tags (MinVer, see Directory.Build.props): 1.2.3 on a tagged commit, else 1.2.4-alpha.0.N.
    $Version = (& dotnet msbuild $project -restore -t:MinVer -getProperty:MinVerVersion -nologo).Trim()
}
$r2r = if ($NoReadyToRun) { 'false' } else { 'true' }
# No-trim by default: full trimming strips framework methods that runtime-loaded plugins call (#CSLOAD -> MissingMethodException).
$trim = if ($EnableTrim) { 'true' } else { 'false' }
Write-Host "==> azMUD $Version for Windows ($($Arch -join ', '); ReadyToRun=$r2r; trimmed=$trim; single-file=$(-not $NoSingleFile))"

foreach ($a in $Arch) {
    $rid = "win-$a"
    $name = "azMUD-$Version-win-$a"
    $stage = Join-Path $Out $name
    Write-Host "`n==> dotnet publish $rid"
    if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
    # Clean intermediates: incremental ReadyToRun would reuse images from a previous trimmed/untrimmed publish.
    $obj = Join-Path $root "src/AzMud.App/obj/Release/net10.0/$rid"
    if (Test-Path $obj) { Remove-Item -Recurse -Force $obj }
    $arguments = @('publish', $project, '-c', 'Release', '-r', $rid, '--self-contained', 'true',
        "-p:Version=$Version", "-p:PublishReadyToRun=$r2r", "-p:PublishTrimmed=$trim", '-o', $stage, '-nologo')
    if (-not $NoSingleFile) {
        # Bundle the managed assemblies (including the runtime) into the exe. Native libraries stay loose so the app
        # does not extract them to %TEMP% on every start; only a handful remain beside the exe. Embedded PDBs keep
        # stack traces useful without scattering 8 more files next to it.
        $arguments += @('-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=false', '-p:DebugType=embedded')
    }
    Invoke-Native dotnet $arguments

    # The app host is named after the assembly; ship it as azMUD.exe. In single-file mode the exe *is* the app.
    Move-Item -Force (Join-Path $stage 'AzMud.App.exe') (Join-Path $stage 'azMUD.exe')
    # SkiaSharp and HarfBuzzSharp ship their native PDBs (about 105 MB); users don't need them. ForEach-Object keeps
    # Remove-Item from failing to bind its pipeline input on Windows PowerShell 5.1.
    Get-ChildItem $stage -Filter '*.pdb' | Where-Object { $_.Name -notlike 'AzMud.*' } | ForEach-Object {
        Remove-Item -Force $_.FullName
    }

    $required = @('azMUD.exe', 'lua54.dll', 'libSkiaSharp.dll', 'libHarfBuzzSharp.dll', 'e_sqlite3.dll', 'av_libglesv2.dll')
    if ($NoSingleFile) { $required += @('coreclr.dll', 'hostfxr.dll', 'AzMud.App.dll') } # bundled into the exe otherwise
    $missing = $required | Where-Object { -not (Test-Path (Join-Path $stage $_)) }
    if ($missing) { throw "missing from ${rid}: $($missing -join ', ')" }
    Write-Host "  native libraries OK: lua54.dll libSkiaSharp.dll libHarfBuzzSharp.dll e_sqlite3.dll av_libglesv2.dll"

    # The plugin SDK: a loose copy for compiling external C# plugins (the app itself bundles it into azMUD.exe),
    # plus an empty plugins/ folder as the conventional place for the DLLs loaded by #CSLOAD.
    $sdkSource = Join-Path $root 'src/AzMud.PluginApi/bin/Release/net10.0/AzMud.PluginApi.dll'
    if (-not (Test-Path -LiteralPath $sdkSource -PathType Leaf)) {
        throw "missing plugin SDK assembly: $sdkSource"
    }
    $sdkTarget = Join-Path $stage 'sdk'
    New-Item -ItemType Directory -Force -Path $sdkTarget | Out-Null
    Copy-Item -Force -LiteralPath $sdkSource -Destination $sdkTarget
    $pluginsTarget = Join-Path $stage 'plugins'
    New-Item -ItemType Directory -Force -Path $pluginsTarget | Out-Null
    # Ship the working sample plugins so #CSLOAD can be tried immediately after unzip.
    # Both are built to net10.0 and only reference AzMud.PluginApi, which the app bundles into azMUD.exe.
    $samplePlugins = @(
        (Join-Path $root 'samples/PyPlugin/bin/Release/net10.0/py.dll'),
        (Join-Path $root 'samples/QqPlugin/bin/Release/net10.0/qq.dll')
    )
    foreach ($plugin in $samplePlugins) {
        if (Test-Path -LiteralPath $plugin -PathType Leaf) {
            Copy-Item -Force -LiteralPath $plugin -Destination $pluginsTarget
            Write-Host "  sample plugin OK: plugins/$(Split-Path -Leaf $plugin)"
            # Each plugin reads a same-named JSON file next to its DLL; ship the default template too.
            $config = [System.IO.Path]::ChangeExtension($plugin, '.json')
            if (Test-Path -LiteralPath $config -PathType Leaf) {
                Copy-Item -Force -LiteralPath $config -Destination $pluginsTarget
                Write-Host "  plugin config OK: plugins/$(Split-Path -Leaf $config)"
            }
        } else {
            Write-Host "  sample plugin skipped (not built: $plugin)"
        }
    }
    Write-Host "  plugin SDK OK: sdk/AzMud.PluginApi.dll, plugins/"

    # Ship the shared Lua scripts. A fresh install keeps its data in the application folder, so this lands at
    # <install>/data/common and is visible to every session's Lua engine from the first launch.
    $commonSource = Join-Path $root 'data/common'
    if (-not (Test-Path -LiteralPath $commonSource -PathType Container)) {
        throw "missing shared Lua scripts: $commonSource"
    }
    $dataTarget = Join-Path $stage 'data'
    New-Item -ItemType Directory -Force -Path $dataTarget | Out-Null
    Copy-Item -Recurse -Force -LiteralPath $commonSource -Destination $dataTarget
    Write-Host "  shared Lua scripts OK: data/common"

    # Default global preferences. The app rewrites this file at runtime; shipping a default makes
    # the first launch (theme, font, donation prompt, etc.) deterministic instead of blank.
    $appConfig = Join-Path $root 'data/azMUD.json'
    if (Test-Path -LiteralPath $appConfig -PathType Leaf) {
        Copy-Item -Force -LiteralPath $appConfig -Destination $dataTarget
        Write-Host "  global preferences OK: data/azMUD.json"
    }

    # Ship each bundled session's settings (top-level JSON files only). Runtime folders
    # (data/, images/, logs/, scripts/, sounds/) are deliberately left out of the package.
    $sessionsSource = Join-Path $root 'data/sessions'
    if (Test-Path -LiteralPath $sessionsSource -PathType Container) {
        $sessionCount = 0
        Get-ChildItem -LiteralPath $sessionsSource -Directory | ForEach-Object {
            $session = $_
            $settings = @(Get-ChildItem -LiteralPath $session.FullName -File -Filter '*.json')
            if ($settings.Count -gt 0) {
                $sessionTarget = Join-Path (Join-Path $dataTarget 'sessions') $session.Name
                New-Item -ItemType Directory -Force -Path $sessionTarget | Out-Null
                $settings | ForEach-Object { Copy-Item -Force -LiteralPath $_.FullName -Destination $sessionTarget }
                $sessionCount++
            }
        }
        Write-Host "  session settings OK: data/sessions ($sessionCount session(s), JSON only)"
    }

    $zip = Join-Path $Out "$name.zip"
    if (Test-Path $zip) { Remove-Item -Force $zip }
    Write-Host "==> Creating $name.zip"
    Compress-Archive -Path $stage -DestinationPath $zip -CompressionLevel Optimal
}

Write-Host "`n==> Done"
Get-ChildItem (Join-Path $Out "azMUD-$Version-win-*.zip") | ForEach-Object {
    '  {0,6:N1} MB  {1}' -f ($_.Length / 1MB), $_.FullName
}
