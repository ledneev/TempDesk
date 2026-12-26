[CmdletBinding()]
param(
    [string] $OutputDirectory = (Join-Path $PSScriptRoot '..\artifacts')
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$output = [System.IO.Path]::GetFullPath($OutputDirectory)

function Invoke-TempDeskDotnet {
    param([string[]] $Arguments)
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($Arguments[0]) failed ($LASTEXITCODE)" }
}

Push-Location $root
try {
    [xml] $project = Get-Content -LiteralPath 'TempDesk\TempDesk.csproj' -Encoding UTF8 -Raw
    $version = $project.Project.PropertyGroup.Version
    if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Expected a semantic version in TempDesk.csproj' }

    $name = "TempDesk-$version-win-x64"
    $folder = Join-Path $output $name
    $zip = Join-Path $output "$name-portable.zip"
    if ((Test-Path -LiteralPath $folder) -or (Test-Path -LiteralPath $zip) -or (Test-Path -LiteralPath "$zip.sha256")) {
        throw 'An output with this version already exists. Choose a new -OutputDirectory.'
    }

    Invoke-TempDeskDotnet @('restore', 'TempDesk.sln', '--locked-mode')
    Invoke-TempDeskDotnet @('build', 'TempDesk.sln', '-c', 'Release', '--no-restore', '-warnaserror')
    Invoke-TempDeskDotnet @('test', 'TempDesk.sln', '-c', 'Release', '--no-build')
    Invoke-TempDeskDotnet @('publish', 'TempDesk\TempDesk.csproj', '--no-restore', '-c', 'Release',
        '-r', 'win-x64', '--self-contained', 'true', '-p:PublishTrimmed=false', '-p:DebugType=None', '-o', $folder)

    $exe = Get-Item -LiteralPath (Join-Path $folder 'TempDesk.exe')
    if ($exe.VersionInfo.ProductVersion -ne $version) { throw 'Product version mismatch' }
    foreach ($file in @('coreclr.dll', 'hostfxr.dll', 'PresentationCore.dll', 'ClosedXML.dll', 'DocumentFormat.OpenXml.dll', 'LICENSE.txt')) {
        if (-not (Test-Path -LiteralPath (Join-Path $folder $file) -PathType Leaf)) { throw "Missing $file" }
    }
    $notices = Join-Path $folder 'third-party'
    Copy-Item -LiteralPath 'docs\third-party' -Destination $notices -Recurse
    Copy-Item -LiteralPath 'docs\PORTABLE.txt', 'docs\PORTABLE.en.txt' -Destination $folder

    $config = Get-Content -LiteralPath (Join-Path $folder 'TempDesk.runtimeconfig.json') -Raw | ConvertFrom-Json
    $packages = ((& dotnet nuget locals global-packages --list | Select-Object -Last 1) -replace '^[^:]+:\s*', '').Trim()
    foreach ($runtime in $config.runtimeOptions.includedFrameworks) {
        $packageName = $runtime.name.ToLowerInvariant() + '.runtime.win-x64'
        $runtimeDirectory = Join-Path (Join-Path $packages $packageName) $runtime.version
        $licenses = Get-ChildItem -LiteralPath $runtimeDirectory -File |
            Where-Object { $_.Name -match '^(LICENSE|THIRD-PARTY-NOTICES)(\.txt)?$' }
        if (-not $licenses) { throw "Runtime notices not found: $runtimeDirectory" }
        foreach ($license in $licenses) {
            $destination = Join-Path $notices ($runtime.name + '-' + $license.BaseName + '.txt')
            Copy-Item -LiteralPath $license.FullName -Destination $destination
        }
    }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory($folder, $zip,
        [System.IO.Compression.CompressionLevel]::Optimal, $true)
    $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    [System.IO.File]::WriteAllText("$zip.sha256", "$hash  $name-portable.zip" + [Environment]::NewLine,
        [System.Text.Encoding]::ASCII)
    Write-Output "Portable: $zip"
    Write-Output "SHA-256: $hash"
}
finally {
    Pop-Location
}
