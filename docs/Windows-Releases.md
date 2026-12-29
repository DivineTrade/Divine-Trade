# Windows releases

## First release

Use PowerShell 7.2+ and GitHub CLI with permission to manage Actions secrets in DivineTrade/Divine-Trade. Run from the repository root.

```powershell
gh auth status
pwsh -NoProfile -File .\packaging\Initialize-Updates.ps1
```

This creates a P-256 key and pipes it directly to the repository secret UPDATE_SIGNING_KEY. The script refuses to overwrite an existing secret. It makes no backup. If you need recovery, provision a securely backed-up Base64 PKCS#8 P-256 key as that secret instead. Do not commit any private key. Losing or replacing the key requires a manual reinstall for existing clients. Limit who can edit release workflows and push version tags.

Use **Actions → Windows release → Run workflow** on main to build a test artifact without publishing. This replaces Inno Setup. Exit and uninstall any previous Inno test installation before running the new setup. Keep your personal settings and rules. Old portable copies require a one-time installer launch to join app updates.

Optional Windows publisher signing still uses WINDOWS_SIGNING_PFX_BASE64 and WINDOWS_SIGNING_PFX_PASSWORD. The feed signature authenticates updates after installation. It does not establish trust in the first download or remove Windows warnings.

## Publish an app

1. Set the three-part Version in src/DivineTrade.Windows/DivineTrade.Windows.csproj. Start with 0.6.4. Use a strictly increasing version for each release.
2. Commit, push and verify the checks. Test the installer on Windows before tagging.
3. Push the matching tag, for example `git tag v0.6.4` followed by `git push origin v0.6.4`. This publishes to the public latest channel. Do not tag experiments.
4. Keep the installer, portable ZIP, full nupkg, releases.win.json, releases.win.json.sig and SHA256SUMS.txt together. Update checks use the latest regular GitHub release. Do not mark unrelated releases as latest.

For Windows acceptance testing, install the previous version, create a personal rule, disable a default rule and change your league. Launch with a newer version available. Test exit and relaunch, then verify the app version and personal state. Repeat with automatic updates disabled and with a portable copy. Test an offline launch too. An interrupted update can be retried on a later check.

## Publish rules separately

Increment packVersion in data/community-rules.json, commit the reviewed data and run **DivineTrade community data** manually on main. Keep community-v1 separate from latest. This data-only path uses HTTPS, size limits, version checks and local validation. It does not execute packages or use the app signing key. Existing personal entries take precedence over defaults with matching IDs. New IDs are added unless personally deleted. The app does not rewrite existing personal rules when a default changes.
