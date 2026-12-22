# Installs a copy of the Store bundle, signed with a throwaway certificate, and checks
# that the app stays up. Needs an elevated shell. Meant for CI: it trusts the certificate
# on this machine while it runs.
param(
    [Parameter(Mandatory)] [string] $BundlePath
)

$ErrorActionPreference = 'Stop'

$signTool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\10.*\x64\signtool.exe" |
    Sort-Object { [version] $_.Directory.Parent.Name } |
    Select-Object -Last 1

$workPath = Join-Path ([IO.Path]::GetTempPath()) "msix-test-$([guid]::NewGuid())"
New-Item -ItemType Directory $workPath | Out-Null
$signedBundle = Join-Path $workPath 'signed.msixbundle'
Copy-Item $BundlePath $signedBundle

# The certificate subject has to match the publisher in the manifest.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$bundle = [IO.Compression.ZipFile]::OpenRead((Resolve-Path $BundlePath))
try {
    $reader = [IO.StreamReader]::new($bundle.GetEntry('AppxMetadata/AppxBundleManifest.xml').Open())
    $identity = ([xml] $reader.ReadToEnd()).Bundle.Identity
    $name = $identity.GetAttribute('Name')
    $publisher = $identity.GetAttribute('Publisher')
}
finally {
    $bundle.Dispose()
}

$certificate = New-SelfSignedCertificate -Type Custom -Subject $publisher -KeyUsage DigitalSignature `
    -CertStoreLocation Cert:\LocalMachine\My `
    -TextExtension '2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}'
$certificateFile = Join-Path $workPath 'test.cer'
Export-Certificate -Cert $certificate -FilePath $certificateFile | Out-Null
Import-Certificate -FilePath $certificateFile -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null

try {
    & $signTool.FullName sign /fd SHA256 /sm /sha1 $certificate.Thumbprint $signedBundle
    if ($LASTEXITCODE -ne 0) { throw 'Signing the test bundle failed.' }

    # Windows PowerShell hosts the Appx cmdlets reliably; PowerShell 7 does not.
    powershell -NoProfile -Command "`$ErrorActionPreference = 'Stop'; Add-AppxPackage '$signedBundle'"
    if ($LASTEXITCODE -ne 0) { throw 'Installing the bundle failed.' }

    $familyName = powershell -NoProfile -Command "(Get-AppxPackage '$name').PackageFamilyName"
    Start-Process "shell:AppsFolder\$familyName!App"
    Start-Sleep -Seconds 15

    $process = Get-Process mqttMultimeter -ErrorAction SilentlyContinue
    if (-not $process) { throw 'The installed app did not stay up.' }
    Write-Host "Running from $($process.Path)"
    if ($process.Path -notlike "*\WindowsApps\*") { throw 'The running app is not the installed one.' }
    $process | Stop-Process

    powershell -NoProfile -Command "Get-AppxPackage '$name' | Remove-AppxPackage"
}
finally {
    Remove-Item "Cert:\LocalMachine\TrustedPeople\$($certificate.Thumbprint)", "Cert:\LocalMachine\My\$($certificate.Thumbprint)"
    Remove-Item $workPath -Recurse -Force -ErrorAction SilentlyContinue
}
