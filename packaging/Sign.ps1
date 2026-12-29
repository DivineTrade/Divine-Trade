# SPDX-License-Identifier: GPL-3.0-only
param([Parameter(Mandatory)][string]$File)
$ErrorActionPreference = 'Stop'
$certPath = Join-Path $env:RUNNER_TEMP 'signing.pfx'
try {
  [IO.File]::WriteAllBytes($certPath, [Convert]::FromBase64String($env:SIGNING_PFX))
  $signtool = Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\bin' -Recurse -Filter signtool.exe | Where-Object { $_.FullName -match '\\x64\\' } | Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
  if (!$signtool) { throw 'signtool.exe not found' }
  & $signtool sign /f $certPath /p $env:SIGNING_PASSWORD /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 $File
  if ($LASTEXITCODE -ne 0) { throw 'Signing failed' }
  & $signtool verify /pa $File
  if ($LASTEXITCODE -ne 0) { throw 'Signature verification failed' }
} finally {
  Remove-Item $certPath -Force -ErrorAction SilentlyContinue
}
