#requires -Version 7
# Builds the zero MVP, then runs the full loop:
#   1. ZeroMvp writes person.bin and round-trips it from disk
#   2. CrossCheck (real protobuf-net) decodes person.bin, checks its own bytes are identical,
#      and writes golden.bin carrying fields ZeroMvp does not know about
#   3. ZeroMvp runs again and must decode golden.bin, skipping those fields
#   4. NormalHost - an ordinary .NET app using the *same* ProtoBuf.Zero.dll - must agree with both
# then packs protobuf-net.Zero and protobuf-net.Zero.Sdk, and builds samples/HelloZero from those packages
# alone, as a consumer would.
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

# ---- the packages, and a consumer that uses nothing else ----
$packages = Join-Path $root 'artifacts/packages'
Remove-Item $packages -Recurse -Force -ErrorAction SilentlyContinue
foreach ($project in 'ProtoBuf.Zero', 'ProtoBuf.Zero.Sdk') {
    dotnet pack "$root/src/$project" -c Release -o $packages
    if ($LASTEXITCODE) { throw "$project pack failed" }
}
$sdkPackage = Get-ChildItem $packages -Filter 'protobuf-net.Zero.Sdk.*.nupkg' | Select-Object -First 1
$version = $sdkPackage.Name -replace '^protobuf-net\.Zero\.Sdk\.(.+)\.nupkg$', '$1'
"packages: $version"

# An uncommitted change rebuilds the same version: evict it from the global cache, or restore
# would quietly use the previous build of these packages.
$cache = (dotnet nuget locals global-packages --list) -replace '^global-packages:\s*', ''
foreach ($id in 'protobuf-net.zero', 'protobuf-net.zero.sdk') {
    Remove-Item (Join-Path $cache "$id/$version") -Recurse -Force -ErrorAction SilentlyContinue
}

$consumer = Join-Path $root 'artifacts/consumer'
Remove-Item $consumer -Recurse -Force -ErrorAction SilentlyContinue
Copy-Item "$root/samples/HelloZero" $consumer -Recurse
$globalJson = Get-Content "$root/global.json" -Raw | ConvertFrom-Json
$globalJson | Add-Member -NotePropertyName 'msbuild-sdks' -NotePropertyValue @{ 'protobuf-net.Zero.Sdk' = $version }
$globalJson | ConvertTo-Json -Depth 5 | Set-Content "$consumer/global.json"
@"
<configuration>
  <packageSources>
    <clear />
    <add key="local" value="$packages" />
    <add key="NuGet" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
"@ | Set-Content "$consumer/NuGet.config"

dotnet publish $consumer -c Release -p:ProtoBufZeroVersion=$version
if ($LASTEXITCODE) { throw "HelloZero (from packages) publish failed" }
$hello = "$consumer/bin/Release/net10.0/win-x64/publish/HelloZero.exe"
& $hello
if ($LASTEXITCODE) { throw "HelloZero (from packages) failed (exit $LASTEXITCODE)" }
"HelloZero.exe (from packages {0}): {1:N0} bytes" -f $version, (Get-Item $hello).Length
