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

# The Store reserves the fourth version part and requires it to be 0, while the CI
# puts the run number there. Move the run number to the third part.
if ($Version.Build -ne 0) {
    throw "Expected a version like 1.11.0.<run number> but got '$Version'."
}
$packageVersion = "$($Version.Major).$($Version.Minor).$($Version.Revision).0"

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
        Version              = $packageVersion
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

& $makeAppx.FullName bundle /o /bv $packageVersion /d $packagesPath /p $OutputPath
if ($LASTEXITCODE -ne 0) { throw 'Creating the bundle failed.' }

Remove-Item $workPath -Recurse -Force
