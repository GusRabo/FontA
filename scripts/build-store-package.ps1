<#
  Builds the Microsoft Store package (an unsigned .msix) of FontA.

  The three identity values come from Partner Center (Product identity page of the reserved app):
    -IdentityName          e.g. 12345GusRabo.FontA
    -Publisher             e.g. CN=ABCD1234-....   (copy it exactly)
    -PublisherDisplayName  e.g. GusRabo
  The Store re-signs the package, so it does not need your own certificate. Upload the .msix in Partner Center.

  Example:
    .\scripts\build-store-package.ps1 -Version 0.1.14 -IdentityName "12345GusRabo.FontA" `
        -Publisher "CN=ABCD1234-0000-0000-0000-000000000000" -PublisherDisplayName "GusRabo"

  Without the identity parameters it builds a package with placeholder values, which is only good for checking that the
  package builds. The Store would reject it.
#>
param(
    [Parameter(Mandatory)] [string] $Version,
    [string] $IdentityName = 'FontA.Placeholder',
    [string] $Publisher = 'CN=00000000-0000-0000-0000-000000000000',
    [string] $PublisherDisplayName = 'GusRabo'
)
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Version must look like 1.2.3 (the Store needs the fourth number to be 0)." }

$root = Split-Path $PSScriptRoot -Parent
$manifest = Join-Path $root 'src\FontA.App\Package\Package.appxmanifest'
$original = [IO.File]::ReadAllText($manifest)
try {
    $m = $original
    $m = [regex]::Replace($m, '<Identity [^>]*/>', "<Identity Name=`"$IdentityName`" Publisher=`"$Publisher`" Version=`"$Version.0`" ProcessorArchitecture=`"x64`" />")
    $m = [regex]::Replace($m, '<PublisherDisplayName>.*?</PublisherDisplayName>', "<PublisherDisplayName>$PublisherDisplayName</PublisherDisplayName>")
    [IO.File]::WriteAllText($manifest, $m)

    Push-Location $root
    dotnet build src/FontA.App -c Release -p:Platform=x64 -p:StorePackage=true -p:Version=$Version `
        -p:GenerateAppxPackageOnBuild=true -p:AppxPackageSigningEnabled=false -p:UapAppxPackageBuildMode=SideloadOnly -p:AppxBundle=Never `
        --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "The build failed." }
    Pop-Location

    $msix = Get-ChildItem (Join-Path $root 'src\FontA.App\bin\Release') -Recurse -Filter '*.msix' |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $msix) { throw "No .msix was produced." }
    $out = Join-Path $root 'artifacts\store'
    New-Item -ItemType Directory $out -Force | Out-Null
    $dest = Join-Path $out "FontA_${Version}_x64.msix"
    Copy-Item $msix.FullName $dest -Force
    "Built $dest ($([math]::Round((Get-Item $dest).Length / 1MB, 1)) MB)"
    "Identity: $IdentityName / $Publisher / $Version.0"
    if ($IdentityName -eq 'FontA.Placeholder') { Write-Warning "Placeholder identity: the Store will reject this package. Pass the values from Partner Center." }
}
finally {
    [IO.File]::WriteAllText($manifest, $original)   # leave the committed manifest with its placeholders
}
