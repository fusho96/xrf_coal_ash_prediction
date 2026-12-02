$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'src/XrfPredictor/XrfPredictor.csproj'
$out = Join-Path $PSScriptRoot 'dist/win-x64'
dotnet publish $project -c Release -r win-x64 --self-contained true -o $out
if ($LASTEXITCODE -ne 0) { throw 'Windows build failed.' }
Get-ChildItem $out -Filter '*.lib' | Remove-Item
Copy-Item (Join-Path $PSScriptRoot 'examples/*.csv') $out
Copy-Item (Join-Path $PSScriptRoot 'README.md') $out
Compress-Archive -Path "$out/*" -DestinationPath (Join-Path $PSScriptRoot 'dist/AshContentPrediction-Windows-x64.zip') -Force
Write-Host "Ready: $out/XrfPredictor.exe"
