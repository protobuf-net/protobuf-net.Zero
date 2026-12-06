#requires -Version 7
# Builds the zero MVP, then runs the full loop:
#   1. ZeroMvp writes person.bin and round-trips it from disk
#   2. CrossCheck (real protobuf-net) decodes person.bin, checks its own bytes are identical,
#      and writes golden.bin carrying fields ZeroMvp does not know about
#   3. ZeroMvp runs again and must decode golden.bin, skipping those fields
#   4. NormalHost - an ordinary .NET app using the *same* ProtoBuf.Zero.dll - must agree with both
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

# ILC's Windows link step finds MSVC through vswhere; without it the failure names link.exe.
if (-not (Get-Command vswhere -ErrorAction SilentlyContinue)) {
    $env:PATH += ";${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer"
}

dotnet publish "$root/src/ZeroMvp" -c Release
if ($LASTEXITCODE) { throw "ZeroMvp publish failed" }
$exe = "$root/src/ZeroMvp/bin/Release/net10.0/win-x64/publish/ZeroMvp.exe"

$run = Join-Path $root 'artifacts/run'
New-Item -ItemType Directory -Force $run | Out-Null
Remove-Item "$run/*.bin" -ErrorAction SilentlyContinue

Push-Location $run
try {
    & $exe
    if ($LASTEXITCODE) { throw "ZeroMvp failed (exit $LASTEXITCODE)" }

    dotnet run --project "$root/src/CrossCheck" -c Release -- $run
    if ($LASTEXITCODE) { throw "CrossCheck failed (exit $LASTEXITCODE)" }

    & $exe
    if ($LASTEXITCODE) { throw "ZeroMvp failed against golden.bin (exit $LASTEXITCODE)" }

    dotnet run --project "$root/src/NormalHost" -c Release -- $run
    if ($LASTEXITCODE) { throw "NormalHost failed (exit $LASTEXITCODE)" }

    "ZeroMvp.exe: {0:N0} bytes" -f (Get-Item $exe).Length
}
finally {
    Pop-Location
}
