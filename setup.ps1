# Run from a source checkout. Install the SDK components with Android Studio first.
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$download = "https://github.com/Genymobile/scrcpy/releases/download/v5.2/scrcpy-win64-v5.2.zip"
$expected = "f5f70ed1f7fa09577f1b6d79743623bfd52f325c5e4d3c37eec6771d8234e0fa"
New-Item -ItemType Directory -Force -Path build,tools | Out-Null
if (!(Test-Path .env)) { Copy-Item .env.example .env }
if (!(Test-Path tools/scrcpy/scrcpy.exe)) {
    Invoke-WebRequest -Uri $download -OutFile build/scrcpy.zip -UseBasicParsing
    if ((Get-FileHash build/scrcpy.zip -Algorithm SHA256).Hash -ne $expected) {
        throw "The scrcpy archive did not match its release checksum."
    }
    Expand-Archive -LiteralPath build/scrcpy.zip -DestinationPath build/scrcpy-unpack -Force
    Copy-Item -LiteralPath build/scrcpy-unpack/scrcpy-win64-v5.2 -Destination tools/scrcpy -Recurse
}
& "$PSScriptRoot\build.ps1"
