param(
    [Parameter(Mandatory)]
    [ValidateSet('win-x64', 'linux-x64', 'osx-x64', 'osx-arm64')]
    [string]$Runtime,
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version = '1.0.0',
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '../artifacts/packages')
)

$ErrorActionPreference = 'Stop'
if (($IsWindows -and !$Runtime.StartsWith('win-')) -or ($IsLinux -and !$Runtime.StartsWith('linux-')) -or ($IsMacOS -and !$Runtime.StartsWith('osx-'))) {
    throw 'Create release archives on their target OS so executable permissions and native bundles are preserved.'
}
$repository = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$stagingRoot = [IO.Path]::GetFullPath((Join-Path $repository 'artifacts/staging'))
$staging = Join-Path $stagingRoot "$Runtime-$([Guid]::NewGuid().ToString('N'))"
$package = Join-Path $staging 'package'
$null = New-Item -ItemType Directory -Path $package -Force
$null = New-Item -ItemType Directory -Path $OutputDirectory -Force
$OutputDirectory = (Resolve-Path $OutputDirectory).Path
$desktop = if ($Runtime.StartsWith('osx-')) { Join-Path $package 'Adidas GPX Exporter.app/Contents/MacOS' } else { Join-Path $package 'desktop' }

try {
    dotnet publish (Join-Path $repository 'src/AdidasGpx.Desktop') -c Release -r $Runtime --self-contained true -o $desktop "-p:Version=$Version" -p:PublishTrimmed=false -p:DebugType=None -p:DebugSymbols=false
    if ($LASTEXITCODE -ne 0) { throw 'Desktop publish failed.' }
    dotnet publish (Join-Path $repository 'src/AdidasGpx') -c Release -r $Runtime --self-contained true -o (Join-Path $package 'cli') "-p:Version=$Version" -p:PublishTrimmed=false -p:DebugType=None -p:DebugSymbols=false
    if ($LASTEXITCODE -ne 0) { throw 'CLI publish failed.' }
    Copy-Item -LiteralPath (Join-Path $repository 'README.md'), (Join-Path $repository 'LICENSE'), (Join-Path $repository 'THIRD_PARTY_NOTICES.md') -Destination $package
    $licences = Join-Path $package 'licenses'
    $null = New-Item -ItemType Directory -Path $licences
    Copy-Item -LiteralPath (Join-Path $repository 'packaging/THIRD-PARTY-LICENSES.txt') -Destination $licences
    $assets = Get-Content -LiteralPath (Join-Path $repository 'src/AdidasGpx.Desktop/obj/project.assets.json') -Raw | ConvertFrom-Json
    $packagePaths = @($assets.libraries.PSObject.Properties | Where-Object { $_.Value.type -eq 'package' } | ForEach-Object { $_.Value.path })
    $runtimeVersion = ((Get-Content -LiteralPath (Join-Path $desktop 'AdidasGpx.Desktop.runtimeconfig.json') -Raw | ConvertFrom-Json).runtimeOptions.includedFrameworks | Where-Object name -eq 'Microsoft.NETCore.App').version
    $packagePaths += "microsoft.netcore.app.runtime.$Runtime/$runtimeVersion"
    foreach ($packagePath in $packagePaths) {
        foreach ($packageFolder in $assets.packageFolders.PSObject.Properties.Name) {
            $installed = Join-Path $packageFolder $packagePath
            if (!(Test-Path -LiteralPath $installed)) { continue }
            foreach ($notice in Get-ChildItem -LiteralPath $installed -Recurse -File | Where-Object Name -Match '^(LICENSE|LICENCE|COPYING|THIRD.PARTY.NOTICES)') {
                $target = Join-Path (Join-Path $licences $packagePath) ([IO.Path]::GetRelativePath($installed, $notice.FullName))
                $null = New-Item -ItemType Directory -Path (Split-Path $target) -Force
                Copy-Item -LiteralPath $notice.FullName -Destination $target
            }
            break
        }
    }

    if ($Runtime.StartsWith('osx-')) {
        $plist = (Get-Content -LiteralPath (Join-Path $repository 'packaging/macos/Info.plist') -Raw).Replace('@VERSION@', $Version)
        Set-Content -LiteralPath (Join-Path $package 'Adidas GPX Exporter.app/Contents/Info.plist') -Value $plist -Encoding utf8
    }
    if (!$IsWindows) {
        chmod +x (Join-Path $desktop 'AdidasGpx.Desktop') (Join-Path $package 'cli/AdidasGpx')
        if ($LASTEXITCODE -ne 0) { throw 'Could not set executable permissions.' }
    }

    $name = "adidas-gpx-exporter-$Version-$Runtime"
    if ($Runtime.StartsWith('win-')) {
        $archive = Join-Path $OutputDirectory "$name.zip"
        Compress-Archive -Path (Join-Path $package '*') -DestinationPath $archive -Force
    } else {
        $archive = Join-Path $OutputDirectory "$name.tar.gz"
        tar -czf $archive -C $package .
        if ($LASTEXITCODE -ne 0) { throw 'Archive creation failed.' }
    }
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath "$archive.sha256" -Value "$hash  $([IO.Path]::GetFileName($archive))" -Encoding ascii
    Write-Output "Created $archive"
} finally {
    $resolvedStaging = [IO.Path]::GetFullPath($staging)
    if (!$resolvedStaging.StartsWith($stagingRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::Ordinal)) {
        throw 'Refusing to clean a staging directory outside artifacts/staging.'
    }
    Remove-Item -LiteralPath $resolvedStaging -Recurse -Force
}
