param([string]$Dotnet = "dotnet", [switch]$SshTest, [switch]$Benchmark, [ValidateRange(0,3600)][int]$SoakSeconds=0)
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ("suu-check-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory "$root\app" | Out-Null
Copy-Item "$PSScriptRoot\..\VERSION" "$root"
Copy-Item "$PSScriptRoot\..\app\Sources" "$root\app" -Recurse
Copy-Item "$PSScriptRoot\..\app\nuget.config" "$root\app"
Copy-Item "$PSScriptRoot\Checks.cs" "$root\app"
(Get-Content "$PSScriptRoot\..\app\ScreenshotUploader.csproj" -Raw).Replace('<OutputType>WinExe</OutputType>', '<OutputType>Exe</OutputType><StartupObject>ScreenshotUploader.Checks</StartupObject>') | Set-Content "$root\app\Test.csproj" -Encoding utf8
& $Dotnet build "$root\app\Test.csproj" -c Release
if ($LASTEXITCODE) { exit $LASTEXITCODE }
$dll = "$root\app\bin\Release\net10.0-windows\ScreenshotUploader.dll"
Push-Location $root
try {
if ($Benchmark) { & $Dotnet $dll --benchmark } else { & $Dotnet $dll }
if ($LASTEXITCODE) { exit $LASTEXITCODE }
& $Dotnet $dll --english --light
if ($LASTEXITCODE) { exit $LASTEXITCODE }
& $Dotnet $dll --english
if ($LASTEXITCODE) { exit $LASTEXITCODE }
if ($Benchmark) { & $Dotnet $dll --isolated --benchmark } else { & $Dotnet $dll --isolated }
if ($LASTEXITCODE) { exit $LASTEXITCODE }
if ($SoakSeconds -gt 0) { & $Dotnet $dll --soak $SoakSeconds; if ($LASTEXITCODE) { exit $LASTEXITCODE } }
if ($SshTest) { & $Dotnet $dll --ssh-test; if ($LASTEXITCODE) { exit $LASTEXITCODE } }
} finally {
    Pop-Location
    Remove-Item -Recurse -Force -LiteralPath $root
}
