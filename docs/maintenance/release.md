# Releasing

The release workflow is tag-driven. Use a version like `X.Y.Z` (for example `0.2.1`).

## 1. Update the version

The SDK and tool share one version in `Version.props`. CI packs that version for
builds that are not tags.

Do not touch ExampleMod's pins; they move after publication (see
[ExampleMod](development.md#examplemod)). If the release needs ExampleMod changes, have
the submodule point at its `sdk/X.Y.Z` branch.

## 2. Verify before tagging

```powershell
dotnet build ModSDK.slnx -c Release
dotnet test ModSDK.slnx -c Release --no-build
dotnet run --project tools/SlavRim.ModTool -- sync --check --root ExampleMod
```

To test ExampleMod against the unpublished packages, use the local feed (see
[Local SDK development](development.md#local-sdk-development)):

```powershell
Copy-Item NuGet.config.example NuGet.config
$env:NUGET_PACKAGES = "$PWD/artifacts/nuget-packages"
Remove-Item -Recurse -Force artifacts/nuget-packages/slavrim.* -ErrorAction Ignore
dotnet pack src/SlavRim.ModSdk/SlavRim.ModSdk.csproj -c Release -o artifacts/local-packages
dotnet pack tools/SlavRim.ModTool/SlavRim.ModTool.csproj -c Release -o artifacts/local-packages
dotnet build ExampleMod/src/ExampleMod.csproj -c 1.7_DEBUG
dotnet run --project tools/SlavRim.ModTool -- verify --root ExampleMod --version 1.7 --no-build
Remove-Item NuGet.config
```

## 3. Commit and tag

```powershell
git add -A
git commit -m "Release X.Y.Z"
git push origin main

git tag "vX.Y.Z"
git push origin "vX.Y.Z"
```

Pushing the tag runs the full build, packs `SlavRim.ModSdk` and `SlavRim.ModTool`
using the tag version, publishes both to nuget.org with Trusted Publishing,
creates the GitHub release, and notifies every repository the app is installed on. Those
whose `sdk-update` workflow is in `pr` or `merge` mode open (and, for `merge`, merge) the PR
that moves them to the new version.

NuGet versions are immutable. If a release is broken, publish a new version rather
than trying to replace the existing one.

## Requirements

- nuget.org Trusted Publishing policy for `SlavRim/ModSdk` and `build.yml`.
- GitHub Actions secret `NUGET_USER` containing the nuget.org profile name.
- A GitHub App with Contents, Pull requests and Workflows read/write (Workflows lets update
  PRs carry the latest `sdk-update.yml` and `build.yml`), installed on `SlavRim/ModSdk`,
  `SlavRim/ExampleMod`, and every mod that should update automatically (or on all
  repositories); its id in the Actions variable `SDK_BOT_APP_ID` and its private key in the
  secret `SDK_BOT_PRIVATE_KEY`, visible to all of those repositories.
- `SDK_UPDATE_CHECK=merge` as a repository variable of ExampleMod.
- The app as a bypass actor of each `merge`-mode repository's default-branch ruleset (or of
  "Require a pull request" in classic branch protection), so `sdk-update` can merge its own
  PR once CI passes without an approval. Auto-merge is not used: it ignores bypasses and
  would wait for an approval. The bypass must also allow force pushes (classic branch
  protection: list the app under "Allow force pushes"), so an update can replace the
  previous one instead of adding a commit.
