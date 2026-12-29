# SPDX-License-Identifier: GPL-3.0-only
# Run once with PowerShell 7 and an authenticated GitHub CLI.
#requires -Version 7.2
$ErrorActionPreference = 'Stop'
$repo = 'DivineTrade/Divine-Trade'
$names = gh api "repos/$repo/actions/secrets" --paginate --jq ".secrets[].name"
if ($LASTEXITCODE -ne 0) { throw 'Check GitHub CLI access.' }
if ($names -contains 'UPDATE_SIGNING_KEY') { throw 'Existing signing key preserved. Do not rotate without a migration.' }
$key = [System.Security.Cryptography.ECDsa]::Create([System.Security.Cryptography.ECCurve+NamedCurves]::nistP256)
try {
    [Convert]::ToBase64String($key.ExportPkcs8PrivateKey()) | gh secret set UPDATE_SIGNING_KEY --repo $repo
    if ($LASTEXITCODE -ne 0) { throw 'Could not store signing key.' }
    Write-Host "Configured $repo. Keep the GitHub secret for all future releases."
} finally { $key.Dispose() }
