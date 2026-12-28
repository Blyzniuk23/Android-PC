$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
dotnet publish launcher/AndroidPC.csproj -c Release -o build/published --nologo
if ($LASTEXITCODE) {throw "Build failed"}
if (Test-Path "Android PC.exe") { Move-Item -LiteralPath "Android PC.exe" -Destination ("build\previous-"+[guid]::NewGuid()+".exe") }
Copy-Item -LiteralPath "build/published/Android PC.exe" -Destination "Android PC.exe"
