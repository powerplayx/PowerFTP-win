[CmdletBinding()]
param(
    [switch]$Test
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
Push-Location $root
try {
    $compilerCandidates = @(
        (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
        (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
    )
    $csc = $compilerCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (-not $csc) {
        throw 'The .NET Framework 4.x C# compiler (csc.exe) was not found. Install .NET Framework 4.8 and retry.'
    }
    if (-not (Test-Path -LiteralPath 'assets\PowerFTP.ico')) {
        throw 'assets\PowerFTP.ico is missing. Run tools\make_icon.py with Pillow to regenerate it.'
    }
    if (-not (Test-Path -LiteralPath 'lib\QRCoder.dll')) {
        throw 'lib\QRCoder.dll is missing. Restore the bundled QRCoder dependency and retry.'
    }

    $wixDir = Join-Path $root 'tools\wix'
    $candle = Join-Path $wixDir 'candle.exe'
    $light = Join-Path $wixDir 'light.exe'
    if (-not (Test-Path -LiteralPath $candle) -or -not (Test-Path -LiteralPath $light)) {
        throw 'WiX Toolset 3.x was not found under tools\wix. Restore the WiX binaries (candle.exe, light.exe and their libraries) and retry.'
    }

    # version.json holds the version used by the next successful compile.
    # A build starts at 0.6.0; each successful build advances the patch number,
    # and after 0.6.9 the next version becomes 0.7.0.
    $versionFile = Join-Path $root 'version.json'
    $version = '0.6.0'
    if (Test-Path -LiteralPath $versionFile) {
        $versionState = ([IO.File]::ReadAllText($versionFile) | ConvertFrom-Json)
        if ($versionState -and $versionState.version) { $version = [string]$versionState.version }
    }
    if ($version -notmatch '^\d+\.\d+\.\d+$') {
        throw "version.json must contain a version such as 0.6.0 (found '$version')."
    }
    $versionParts = $version.Split('.')
    $major = [int]$versionParts[0]
    $minor = [int]$versionParts[1]
    $patch = [int]$versionParts[2]
    if ($major -gt 255 -or $minor -gt 255 -or $patch -gt 65535) {
        throw "Version $version cannot be represented in an MSI installer."
    }

    $assemblyVersion = "$version.0"
    $versionInfo = @"
using System.Reflection;

[assembly: AssemblyVersion("$assemblyVersion")]
[assembly: AssemblyFileVersion("$assemblyVersion")]
[assembly: AssemblyInformationalVersion("$version")]
"@
    [IO.File]::WriteAllText((Join-Path $root 'src\VersionInfo.cs'), $versionInfo + "`r`n", $utf8NoBom)

    New-Item -ItemType Directory -Force -Path 'dist' | Out-Null
    Copy-Item -LiteralPath 'PowerFTP.exe.config' -Destination 'dist\PowerFTP.exe.config' -Force
    Copy-Item -LiteralPath 'lib\QRCoder.dll' -Destination 'dist\QRCoder.dll' -Force
    Copy-Item -LiteralPath 'lib\QRCoder-LICENSE.txt' -Destination 'dist\QRCoder-LICENSE.txt' -Force
    $sources = @(Get-ChildItem -LiteralPath 'src' -Filter '*.cs' | ForEach-Object { $_.FullName })

    & $csc /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /out:dist\PowerFTP.exe /win32icon:assets\PowerFTP.ico /win32manifest:app.manifest /r:System.Web.Extensions.dll /r:System.Security.dll /r:System.Core.dll /r:lib\QRCoder.dll $sources
    if ($LASTEXITCODE -ne 0) {
        throw "Application compilation failed with exit code $LASTEXITCODE."
    }
    Write-Host "Built dist\PowerFTP.exe (version $version)"

    $installerDir = Join-Path $root 'installer'
    $distDir = Join-Path $root 'dist'
    $assetsDir = Join-Path $root 'assets'
    $objDir = Join-Path $root 'build\installer'
    New-Item -ItemType Directory -Force -Path $objDir | Out-Null
    $wixObj = Join-Path $objDir 'PowerFTP.wixobj'
    $msiBuilt = Join-Path $objDir "PowerFTP-$version-x64.msi"
    $msiVersioned = Join-Path $distDir "PowerFTP-$version-x64.msi"

    & $candle -nologo -arch x64 "-dProductVersion=$version" "-dSourceDir=$distDir" "-dInstallerDir=$installerDir" "-dAssetsDir=$assetsDir" "-dRootDir=$root" -out $wixObj (Join-Path $installerDir 'PowerFTP.wxs')
    if ($LASTEXITCODE -ne 0) {
        throw "WiX candle failed with exit code $LASTEXITCODE."
    }
    # ICE validation calls the Windows Installer service, which may be restricted
    # in build agents and sandboxed shells. The generated package is install-tested separately.
    & $light -nologo -sval -cultures:en-us -ext WixUIExtension -out $msiBuilt $wixObj
    if ($LASTEXITCODE -ne 0) {
        throw "WiX light failed with exit code $LASTEXITCODE."
    }
    Copy-Item -LiteralPath $msiBuilt -Destination $msiVersioned -Force
    Copy-Item -LiteralPath $msiBuilt -Destination (Join-Path $distDir 'PowerFTP-Setup.msi') -Force
    Write-Host "Built dist\PowerFTP-$version-x64.msi (and dist\PowerFTP-Setup.msi)"

    # Advance the version only after the application and installer both built.
    $nextMinor = $minor
    $nextPatch = $patch + 1
    if ($nextPatch -gt 9) {
        $nextPatch = 0
        $nextMinor++
    }
    $nextVersion = "$major.$nextMinor.$nextPatch"
    [IO.File]::WriteAllText($versionFile, "{`r`n  `"version`": `"$nextVersion`"`r`n}`r`n", $utf8NoBom)
    Write-Host "Next compile will use version $nextVersion."

    if ($Test) {
        New-Item -ItemType Directory -Force -Path 'tests\_bin' | Out-Null
& $csc /nologo /target:exe /codepage:65001 /out:tests\_bin\CoreTests.exe /r:System.Web.Extensions.dll /r:System.Security.dll /r:System.Core.dll src\Models.cs src\ListingParser.cs src\Storage.cs src\FtpClientService.cs src\TransferQueue.cs src\LocalFileCopy.cs src\LocalFileDeletion.cs src\LightFtpServer.cs src\FtpServerCertificateStore.cs tests\CoreTests.cs
        if ($LASTEXITCODE -ne 0) {
            throw "Test compilation failed with exit code $LASTEXITCODE."
        }
        & .\tests\_bin\CoreTests.exe
        if ($LASTEXITCODE -ne 0) {
            throw "Core tests failed with exit code $LASTEXITCODE."
        }
    }
}
finally {
    Pop-Location
}
