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
```

To run everything CI checks before a release, use the repository's maintainer tool,
[`rim-sdk-tool`](../../tools/SlavRim.SdkTool/README.md), published to nuget.org with every
release. Install it once with `dotnet tool install -g SlavRim.SdkTool` (or run it from
source with `dotnet run --project tools/SlavRim.SdkTool -- <command>`), then:

```powershell
rim-sdk-tool pack --release
```

It builds the solution in Release, packs `SlavRim.ModSdk`, `SlavRim.ModTool` and
`SlavRim.SdkTool` at the next patch version (`--version` to choose) into `artifacts/packages`, and builds and verifies every game
version of ExampleMod against them.

Run the tool from source against a mod with `--root`:

```powershell
dotnet run --project tools/SlavRim.ModTool -- sync --root ExampleMod
```

`sync` replaces a mod's `sdk-update.yml`, `build.yml`, `AGENTS.md` and `.editorconfig` with the ones on
ExampleMod's `main`, ExampleMod's own included. While changing them in ExampleMod, push them
before running `sync`, or add `sdk-update.ignore` / `build.ignore` / `AGENTS.ignore` / `editorconfig.ignore`
(without committing them) to keep the local edits. Write `AGENTS.md` with the `ExampleMod` names
(`src/ExampleMod.csproj`, `ExampleMod.slnx`, `build/ExampleMod/`): `sync` replaces them with
each mod's.

Or use the global `rim-mod-tool`, which `pack` installs from source (see
[Local SDK development](#local-sdk-development)):

```powershell
rim-sdk-tool pack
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

To test the SDK and tool from source in ExampleMod, or any other mod on this machine:

```powershell
rim-sdk-tool pack                   # latest vX.Y.Z tag's version, into ~/nuget-local
rim-sdk-tool pack --no-tool         # without installing the global rim-mod-tool
rim-sdk-tool pack --version 0.4.7   # an unpublished version
rim-sdk-tool pack --reset           # back to the published packages
```

`pack` creates `~/nuget-local` and registers it as a user-level NuGet source if needed,
packs both packages into it, replaces that version in the global packages folder with
the new builds, and installs the packed tool as the global `rim-mod-tool` (unless
`--no-tool`). Mods pinned to that version use the local builds with no `NuGet.config`
or environment changes, until `--reset`, which also puts back the published global tool.
Rerun it after every change.

The local packages have the same version as the published ones, which is why the global
packages folder matters: NuGet always prefers a package already there, even one restored
from nuget.org earlier, to any feed. `pack` replaces that copy by restoring from the local
feed only, so nuget.org never gets the chance to supply its own.

`NuGet.config.example` is the per-repository alternative that CI uses. Copy it to
`NuGet.config` (git-ignored) to test ExampleMod against locally packed SDK and tool packages:

```powershell
rim-sdk-tool pack --release --version X.Y.Z --output artifacts/local-packages
rim-mod-tool update --package-version X.Y.Z   # pin that version in ExampleMod
```

Without `NuGet.config`, ExampleMod restores from nuget.org. The file's source mapping makes
`SlavRim.*` resolve only from `artifacts/local-packages`, even when nuget.org has the same
version. NuGet still prefers its global packages folder, so also point `NUGET_PACKAGES` at a
separate folder. For other mods on this machine, `rim-sdk-tool pack` above is simpler.

## CI

The root workflow builds, tests, and packs the SDK and both tools. Its ExampleMod compatibility job
then checks out the submodule revision pinned by this repository, rewrites ExampleMod's pins
to the packed version (`update --package-version`, workspace only), restores the packages
from a local feed, checks generated files with `sync --check`, builds and verifies every
supported game version, and assembles `ExampleMod.zip` as a build artifact. A release needs
this job to pass, but not ExampleMod's committed pins to match.

## Publishing a version

Releases are tag-driven, and `rim-sdk-tool publish` creates and pushes the tag after
validating the release:

```powershell
rim-sdk-tool publish patch            # or minor, major, or X.Y.Z
rim-sdk-tool publish minor --dry-run  # everything but the tag
```

It:

1. fetches the remote's tags and resolves the version: `patch`, `minor` or `major` bumps the
   latest `vX.Y.Z` tag, and an explicit `X.Y.Z` must be above it;
2. refuses, before anything slow, when the working tree has uncommitted changes (it
   validates the working tree but tags `HEAD`) or you cannot push tags to the remote
   (checked with `git push --dry-run`; it needs write access to the repository);
3. runs `test` (builds the solution and runs the tests), then `pack --release` at that version, the same checks CI runs before a release;
4. tags `HEAD` and pushes the tag, which starts the release workflow that publishes
   `SlavRim.ModSdk`, `SlavRim.ModTool` and `SlavRim.SdkTool` to nuget.org. If the commit is
   on no branch of the remote, it offers to push the current branch first; if the tag push
   is rejected (a protected-tag rule, which a dry run cannot detect), the local tag is
   deleted again so you can rerun.

`--dry-run` stops before the tag and reports step 2's problems as warnings instead of
failing. `--remote NAME` picks the remote (default: the branch's remote, then `origin`), and
`--yes` (`-y`) answers every question with yes.

Leave ExampleMod's pins alone; they move after publication (see [ExampleMod](#examplemod)).
For preparation, what the tag does, and the repository requirements, see
[Releasing](release.md).
