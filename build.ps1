<#
.SYNOPSIS
  Builds the plugin and creates the Thunderstore package at dist/AlloyCraftingBazaar-<version>.zip.

.DESCRIPTION
  Reads the version from src/AlloyCraftingBazaar/AlloyCraftingBazaar.csproj, checks that it matches the
  plugin's Version constant, writes it into the manifest, and zips the DLL with manifest.json,
  README.md and icon.png.

  Needs local.props (see local.props.example) so the build can find the game and your profile.
#>
param([string]$Configuration = 'Release')

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$proj = Join-Path $root 'src\AlloyCraftingBazaar\AlloyCraftingBazaar.csproj'
$plugin = Join-Path $root 'src\AlloyCraftingBazaar\AlloyCraftingBazaarPlugin.cs'

$version = ([xml](Get-Content $proj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$pluginVersion = [regex]::Match((Get-Content $plugin -Raw), 'Version = "([^"]+)"').Groups[1].Value
if ($version -ne $pluginVersion) {
    throw "Version mismatch: csproj says $version, AlloyCraftingBazaarPlugin.Version says $pluginVersion."
}

dotnet build $proj -c $Configuration
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

$stage = Join-Path $root 'dist\package'
Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory $stage -Force | Out-Null

Copy-Item (Join-Path $root "src\AlloyCraftingBazaar\bin\$Configuration\netstandard2.1\AlloyCraftingBazaar.dll") $stage
Copy-Item (Join-Path $root 'thunderstore\icon.png') $stage
Copy-Item (Join-Path $root 'thunderstore\README.md') $stage

# Write the real version into the manifest copy, leaving the committed file untouched.
$manifest = Get-Content (Join-Path $root 'thunderstore\manifest.json') -Raw | ConvertFrom-Json
$manifest.version_number = $version
$manifest | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $stage 'manifest.json') -Encoding UTF8

$zip = Join-Path $root "dist\AlloyCraftingBazaar-$version.zip"
Remove-Item $zip -ErrorAction SilentlyContinue
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip)
Write-Host "Created $zip"
