# Developing the SDK

Working on the SDK and tool themselves, in this repository.

## Requirements

- [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0)
- Git with submodule support

## Clone

`ExampleMod` is a submodule, so clone recursively:

```powershell
git clone --recurse-submodules https://github.com/SlavRim/ModSdk
```

For an existing checkout, initialize or update the submodule:

```powershell
git submodule update --init --recursive
```

## Build and test

```powershell
dotnet build ModSDK.slnx
dotnet test ModSDK.slnx
dotnet pack src/SlavRim.ModSdk/SlavRim.ModSdk.csproj -c Release -o artifacts/packages
dotnet pack tools/SlavRim.ModTool/SlavRim.ModTool.csproj -c Release -o artifacts/packages
```

Run the tool from source against a mod with `--root`:

```powershell
dotnet run --project tools/SlavRim.ModTool -- sync --root ExampleMod
```

`sync` replaces a mod's `sdk-update.yml` and `build.yml` with the ones on ExampleMod's `main`,
ExampleMod's own included. While changing ExampleMod's workflows, push them before running
`sync`, or add `sdk-update.ignore` / `build.ignore` (without committing them) to keep the local edits.

Or install the locally packed tool:

```powershell
dotnet tool install -g SlavRim.ModTool --add-source artifacts/packages
rim-mod-tool sync --root ExampleMod
```

For using the SDK in a mod, see the [usage docs](../README.md#usage).

## ExampleMod

`ExampleMod` is the standalone consumer template. It is a git submodule of
[`SlavRim/ExampleMod`](https://github.com/SlavRim/ExampleMod), with its own
`global.json`, `.config/dotnet-tools.json`, and solution; it does not import
anything from this repository's source tree. See
[its README](https://github.com/SlavRim/ExampleMod#readme) for the complete mod layout, commands, generated
files, local paths, and version workflow.

It pins the published packages:

- `SlavRim.ModSdk` in `ExampleMod/global.json`
- `SlavRim.ModTool` in `ExampleMod/.config/dotnet-tools.json`

ExampleMod is kept consistent with the SDK in two directions:

- **Before a release**, this repository's CI builds the ExampleMod commit the submodule
  points at against the SDK and tool built from source, overriding the pins in the CI
  workspace only (see [CI](#ci)). A change here that breaks the example, or changes the
  files `sync` generates, fails CI.
- **After a release**, the ModSdk release job notifies every repository the GitHub App is
  installed on. ExampleMod (`SDK_UPDATE_CHECK=merge`) and any other mod in `pr` or `merge`
  mode then pins the new version, regenerates files, verifies, and opens a PR; in `merge`
  mode it merges the PR once CI passes. Dependabot then moves this repository's submodule
  pointer to ExampleMod's merged commit.

The pins never have to name an unpublished version, so a release never waits on ExampleMod.

### SDK changes that need ExampleMod changes

When an SDK change needs ExampleMod changes beyond the pins (a project change, a new
feature to show, new generated output), make them in ExampleMod on a branch named
`sdk/<version>`, e.g. `sdk/0.4.0`, and point the submodule at it:

```powershell
cd ExampleMod
git checkout -b sdk/0.4.0
# ...edit, run sync with the tool from source, commit, push...
cd ..
git add ExampleMod
git commit -m "ExampleMod for 0.4.0"
```

ExampleMod's own CI fails on that branch until 0.4.0 is published (its pins still name the
old version); that is expected. On release, `sdk-update` commits the pin bump onto
`sdk/0.4.0` and proposes it, so the changes and the bump merge together. Merge it with a
merge commit (the workflow does), so the commit the submodule pointed at stays on `main`.
Plain `sdk-update` PRs, which hold only the generated pin bump, land as one commit on `main`.
When `main`'s last commit is already an earlier update, that commit is replaced instead
(force-pushed), so consecutive updates leave one commit. The replaced commit, which an earlier
ModSdk release's submodule may point at, stays fetchable through its PR's `refs/pull/<n>/head`;
an update without such a ref (a squash merge) is never replaced.

## Local SDK development

`ExampleMod` restores `SlavRim.ModSdk` and `SlavRim.ModTool` from nuget.org by default.
To build it against the SDK and tool from source, copy the example local feed config
and pack the packages into it:

```powershell
Copy-Item NuGet.config.example NuGet.config
$env:NUGET_PACKAGES = "$PWD/artifacts/nuget-packages"
Remove-Item -Recurse -Force artifacts/nuget-packages/slavrim.* -ErrorAction Ignore
dotnet pack src/SlavRim.ModSdk/SlavRim.ModSdk.csproj -c Release -o artifacts/local-packages
dotnet pack tools/SlavRim.ModTool/SlavRim.ModTool.csproj -c Release -o artifacts/local-packages
dotnet build ExampleMod/src/ExampleMod.csproj
```

The local packages have the same version as the published ones (from `Version.props`),
which matters in two ways:

- `NuGet.config.example` maps `SlavRim.*` to the local feed only, so nuget.org can never
  supply them.
- NuGet always prefers a package already in its global packages folder, even one
  restored from nuget.org earlier. The separate `NUGET_PACKAGES` folder avoids that, and
  clearing `slavrim.*` from it before each pack makes the next build use the new package.

Delete `NuGet.config` and unset `NUGET_PACKAGES` to return to restoring from nuget.org.

CI uses the same local feed by copying `NuGet.config.example` after downloading the
freshly packed `sdk-packages` artifact.

## CI

The root workflow builds, tests, and packs the SDK and tool. Its ExampleMod compatibility job
then checks out the submodule revision pinned by this repository, rewrites ExampleMod's pins
to the packed version (`update --package-version`, workspace only), restores the packages
from a local feed, checks generated files with `sync --check`, builds and verifies every
supported game version, and assembles `ExampleMod.zip` as a build artifact. A release needs
this job to pass, but not ExampleMod's committed pins to match.

To cut a release, see [Releasing](release.md).
