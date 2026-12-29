# SPDX-License-Identifier: GPL-3.0-only
$ErrorActionPreference = 'Stop'
$version = ([xml](Get-Content src/DivineTrade.Windows/DivineTrade.Windows.csproj -Raw)).Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Use a three-part app version.' }
if ($env:GITHUB_REF_TYPE -eq 'tag' -and $env:GITHUB_REF_NAME -cne "v$version") { throw 'Tag must match csproj version.' }
$dir = Join-Path $env:RUNNER_TEMP 'DivineTrade-publish'
$arguments = @('pack','--packId','DivineTrade','--packVersion',$version,'--packDir',$dir,
    '--runtime','win-x64','--mainExe','DivineTrade.exe','--icon','Assets/DivineTrade.ico',
    '--outputDir','Releases','--delta','None')
if ($env:HAS_SIGNING_CERT -eq 'true') {
    $arguments += @('--signTemplate',('pwsh -NoProfile -File "' + (Resolve-Path packaging/Sign.ps1).Path + '" -File "{{file}}"'))
}
& vpk @arguments
if ($LASTEXITCODE -ne 0) { throw 'Packaging failed' }
Move-Item Releases/DivineTrade-win-Setup.exe Releases/DivineTrade-Setup-x64.exe
Move-Item Releases/DivineTrade-win-Portable.zip Releases/DivineTrade-Windows-x64.zip
$asset = (Get-Content Releases/releases.win.json -Raw | ConvertFrom-Json).Assets
if ($asset.Count -ne 1 -or $asset[0].FileName -cne "DivineTrade-$version-full.nupkg" -or
    $asset[0].SHA256 -ne (Get-FileHash "Releases/DivineTrade-$version-full.nupkg").Hash) {
    throw 'Unexpected release feed or package hash'
}
