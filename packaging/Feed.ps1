# SPDX-License-Identifier: GPL-3.0-only
param([string]$Feed)
$ErrorActionPreference = 'Stop'
if (!$env:UPDATE_SIGNING_KEY) { throw 'Run packaging/Initialize-Updates.ps1 once before building a release.' }
$key = [System.Security.Cryptography.ECDsa]::Create()
try {
    $key.ImportPkcs8PrivateKey([Convert]::FromBase64String($env:UPDATE_SIGNING_KEY),[ref]$null)
    $public = [Convert]::ToBase64String($key.ExportSubjectPublicKeyInfo())
    if (!$Feed) {
        "UpdatePublicKey=$public" >> $env:GITHUB_ENV
    } else {
        if ($public -cne $env:UpdatePublicKey) { throw 'Signing identity changed during the build.' }
        $bytes = [IO.File]::ReadAllBytes((Resolve-Path $Feed).Path)
        $signature = $key.SignData($bytes,[System.Security.Cryptography.HashAlgorithmName]::SHA256)
        [IO.File]::WriteAllBytes((Resolve-Path $Feed).Path + '.sig',$signature)
    }
} finally { $key.Dispose() }
