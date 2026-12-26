# Packs the published Windows builds into one .msixbundle for the Microsoft Store.
# The bundle is not signed: the Store signs it after certification.
param(
    [Parameter(Mandatory)] [version] $Version,
    [Parameter(Mandatory)] [string] $PublishRoot,
    [Parameter(Mandatory)] [string] $OutputPath,
    [Parameter(Mandatory)] [string] $IdentityName,
    [Parameter(Mandatory)] [string] $Publisher,
    [Parameter(Mandatory)] [string] $PublisherDisplayName,
    [Parameter(Mandatory)] [string] $DisplayName,
    [string[]] $Architectures = @('x86', 'x64', 'arm64')
)

$ErrorActionPreference = 'Stop'

# The Store reserves the fourth version part and requires it to be 0.
if ($Version.Revision -ne 0) {
    throw "The version must have four parts and end with 0, for example 2026.12.3.0. It is $Version."
}

$makeAppx = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\10.*\x64\makeappx.exe" |
    Sort-Object { [version] $_.Directory.Parent.Name } |
    Select-Object -Last 1
if (-not $makeAppx) {
    throw 'makeappx.exe was not found. Install the Windows SDK.'
}

$workPath = Join-Path ([IO.Path]::GetTempPath()) "msix-$([guid]::NewGuid())"
$packagesPath = Join-Path $workPath 'packages'
New-Item -ItemType Directory $packagesPath | Out-Null

foreach ($architecture in $Architectures) {
    $layoutPath = Join-Path $workPath $architecture
    New-Item -ItemType Directory $layoutPath | Out-Null
    Copy-Item (Join-Path $PublishRoot "win-$architecture\publish\*") $layoutPath -Recurse
    Copy-Item (Join-Path $PSScriptRoot 'Assets') $layoutPath -Recurse

    $values = @{
        IdentityName         = $IdentityName
        Publisher            = $Publisher
        PublisherDisplayName = $PublisherDisplayName
        DisplayName          = $DisplayName
        Version              = $Version
        Architecture         = $architecture
    }
    $manifest = Get-Content (Join-Path $PSScriptRoot 'AppxManifest.xml') -Raw
    foreach ($name in $values.Keys) {
        $manifest = $manifest.Replace("`$($name)", [Security.SecurityElement]::Escape($values[$name]))
    }
    Set-Content (Join-Path $layoutPath 'AppxManifest.xml') $manifest -Encoding utf8

    & $makeAppx.FullName pack /o /d $layoutPath /p (Join-Path $packagesPath "mqttMultimeter-$architecture.msix")
    if ($LASTEXITCODE -ne 0) { throw "Packing $architecture failed." }
}

& $makeAppx.FullName bundle /o /bv $Version /d $packagesPath /p $OutputPath
if ($LASTEXITCODE -ne 0) { throw 'Creating the bundle failed.' }

Remove-Item $workPath -Recurse -Force
