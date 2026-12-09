param([string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\Altar'))
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $InstallDir 'Altar.exe'

$running = Get-Process Altar -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }
if ($running) { throw "Altar is running from $InstallDir. Close it, then run this again." }

$stage = Join-Path $env:TEMP ('altar-publish-' + [guid]::NewGuid())
try {
    dotnet publish (Join-Path $repo 'src\Altar\Altar.csproj') -c Release -r win-x64 --self-contained false `
        -p:PublishSingleFile=true -p:DebugType=none -o $stage --nologo
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }

    New-Item -ItemType Directory -Force $InstallDir | Out-Null
    Get-ChildItem $stage | Copy-Item -Destination $InstallDir -Recurse -Force
}
finally { Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue }

$debugDir = Join-Path $repo 'src\Altar\bin\Debug\net8.0-windows'
foreach ($f in 'altar.json', 'running.json') {
    $from = Join-Path $debugDir $f; $to = Join-Path $InstallDir $f
    if ((Test-Path $from) -and -not (Test-Path $to)) { Copy-Item $from $to; "Copied $f from the Debug build" }
}

$lnk = Join-Path ([Environment]::GetFolderPath('Programs')) 'Altar.lnk'
$shell = New-Object -ComObject WScript.Shell
$s = $shell.CreateShortcut($lnk)
$s.TargetPath = $exe
$s.WorkingDirectory = $InstallDir
$s.IconLocation = "$exe,0"
$s.Description = 'Multi-account RuneLite launcher'
$s.Save()

"Installed to $InstallDir"
"Start menu shortcut: $lnk"
