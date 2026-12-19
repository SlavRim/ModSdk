# SlavRim Mod SDK

Reusable MSBuild SDK and tooling for RimWorld mods.

- **`src/SlavRim.ModSdk`** — the MSBuild SDK (packs to `SlavRim.ModSdk.nupkg`).
- **`tools/SlavRim.ModTool`** — cross-platform C# CLI that manages versions and builds.
- **`ExampleMod`** — a git submodule pointing at
  [SlavRim/ExampleMod](https://github.com/SlavRim/ExampleMod), a standalone
  user-end mod repository that consumes the packaged SDK from NuGet.
- **`ModSDK.slnx`** — builds the SDK and tool.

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

## Use the SDK in your mod

### 1. Pin the SDK

Create `global.json` in the mod root:

```json
{
  "sdk": {
    "version": "10.0.100",
    "rollForward": "latestFeature"
  },
  "msbuild-sdks": {
    "SlavRim.ModSdk": "<latest>"
  }
}
```

Replace `<latest>` with the latest version from nuget.org. You can find it with:

```powershell
dotnet package search SlavRim.ModSdk --exact-match
```

### 2. Use it as the project SDK

`src/MyMod.csproj`:

```xml
<Project Sdk="SlavRim.ModSdk">
	<PropertyGroup>
		<ModName>MyMod</ModName>
		<RootNamespace>MyMod</RootNamespace>
	</PropertyGroup>
</Project>
```

The mod root must contain `versions.json`. A typical layout is `versions.json`,
`Assets/`, `src/`, and generated files in `Generated/`. See
[Version definitions](#version-definitions).

Game assemblies are publicized by default with `Krafs.Publicizer`. Disable it with:

```powershell
dotnet build src/MyMod.csproj -p:PublicizeGameAssemblies=false
```

### 3. Install the CLI

```powershell
dotnet tool install -g SlavRim.ModTool
```

To update the pinned SDK and tool versions later (`-g` also updates the global tool):

```powershell
rim-mod-tool update -g
```

### 4. Generate files and build

```powershell
rim-mod-tool sync
dotnet build src/MyMod.csproj
```

When building a solution directly, pass the configuration explicitly:

```powershell
dotnet build MyMod.slnx -c 1.7_DEBUG
```

Optional commands:

```powershell
rim-mod-tool setup
rim-mod-tool build
rim-mod-tool dev --version 1.7
rim-mod-tool verify
rim-mod-tool publish --dry-run
```

Every command has `--help`, for example `rim-mod-tool publish --help`.

The easiest starting point is to copy [`ExampleMod`](ExampleMod/) and rename it. Its
`.github/workflows/sdk-update.yml` comes along and is opt-in through the Actions variable
`SDK_UPDATE_CHECK`: `issue` for a weekly "SDK update available" issue, `pr` for an update PR
after each SDK release, `merge` to also merge it once CI passes (see
[ExampleMod's README](ExampleMod/README.md#ci)). Set it once for an organization to cover every
mod. Without it, run the workflow by hand to check, and `rim-mod-tool update` (then `sync` and
`verify`) to update.

## Migrating an existing mod

`rim-mod-tool setup` does not fully migrate a mod. It assumes the SDK layout already
exists; besides writing local paths and launch settings, it only switches the project
from `Sdk="Microsoft.NET.Sdk"` to `Sdk="SlavRim.ModSdk"` and pins its own version of the
SDK and tool in `global.json` and `.config/dotnet-tools.json` where no pin exists yet.

Do the migration on a branch:

1. Back up the mod or create a migration branch.

2. Move the mod project under `src/`:
   ```text
   src/MyMod.csproj
   ```

3. Make sure the tool can discover the repository:
   - exactly one `.csproj` under `src/`
   - at most one `.sln` or `.slnx`
   - a `versions.json` in the mod root

   Multiple projects under `src/` are not supported. Move helper projects out of
   `src/` or keep a separate solution for them.

4. Change the project SDK (`rim-mod-tool setup` in step 8 does this for a
   `Microsoft.NET.Sdk` project) and remove old build settings that conflict with the SDK:
   ```xml
   <Project Sdk="SlavRim.ModSdk">
       <PropertyGroup>
           <ModName>MyMod</ModName>
           <RootNamespace>MyMod</RootNamespace>
       </PropertyGroup>
   </Project>
   ```

   In particular, remove a fixed `<TargetFramework>` and old output-path settings.
   The SDK selects those from `versions.json`.

5. Create `global.json` and pin the SDK:
   ```json
   {
     "sdk": {
       "version": "10.0.100",
       "rollForward": "latestFeature"
     },
     "msbuild-sdks": {
       "SlavRim.ModSdk": "<latest>"
     }
   }
   ```

6. Create `versions.json`. There is no automatic detection from the existing project.
   Start with one entry and add more with `add-version`:
   ```json
   {
     "defaultVersion": "1.7",
     "versions": [
       {
         "version": "1.7",
         "targetFramework": "net10.0",
         "refPackage": "1.7.5028",
         "executable": "RimWorld.exe",
         "managedSubdir": "",
         "localRefsSupported": true,
         "experimental": false
       }
     ]
   }
   ```

   Use the matching `Krafs.Rimworld.Ref` version and framework for each game version.

7. Move game-facing files under `Assets/`:
   ```text
   Assets/About/About.xml
   Assets/Languages/...
   ```

   Remove legacy `Assets/<version>/Assemblies` folders or symlinks. Assemblies are
   copied from the build output; the SDK ignores that folder under `Assets/`.

8. Install the CLI, create the pins, and generate the SDK files:

   ```powershell
   dotnet tool install -g SlavRim.ModTool
   rim-mod-tool update
   rim-mod-tool setup
   rim-mod-tool sync
   dotnet build src/MyMod.csproj
   rim-mod-tool verify
   ```

   `rim-mod-tool update` fills in the latest SDK/tool versions and creates
   `.config/dotnet-tools.json` if it is missing.

### What gets regenerated

- `Generated/Versions.g.props`
- `Generated/VersionSelection.g.props`
- `Assets/LoadFolders.xml`
- `Assets/About/About.xml` `supportedVersions`
- solution configurations
- the README version table, only when the VERSIONS markers exist

Do not hand-edit these after migration; change `versions.json` and run
`sync`.

### Common migration issues

- A root-level `.csproj` is not discovered; it must be under `src/`.
- Existing custom `LoadFolders.xml` content is replaced by generated content.
- Existing `About.xml` `supportedVersions` is replaced by the `versions.json` list.
- Existing `Debug`/`Release` solution configurations are replaced by version
  configurations.
- Relative asset paths change when files move under `Assets/`.
- Legacy `Assets/<version>/Assemblies` folders or symlinks are ignored; remove them
  so they do not confuse tooling.
- Existing `Directory.Build.props` or `Directory.Packages.props` files can override
  SDK settings; remove or reconcile conflicting values.
- Existing custom MSBuild settings can conflict with SDK defaults; review them after
  the first build.

## Build output and deployment

A build packages the mod into `build/<ModName>/`, the folder RimWorld loads:

- the root mirrors `Assets/`: changed files are copied, and files deleted from
  `Assets/` are removed;
- `<version>/Assemblies/` mirrors the built version's output;
- the output of other game versions is never touched, so building only 1.7 keeps
  the last 1.6 build in place. `build/<ModName>/` always holds every version built so far.

Only changed files are copied, so a build with no changes leaves the folder untouched.
`build-info.json` records the compile time of the assembly, not the time of the build.

Every build, from the CLI or an IDE, then mirrors the packaged mod into
`<GameDir>/Mods/<ModName>/` the same way when a `GameDir` is known for the version.
Without one, deploying is skipped silently. Opt out with `<Deploy>false</Deploy>`,
`-p:Deploy=false`, or `rim-mod-tool build --no-deploy`. The SDK refuses
to deploy, or to clean with `CleanDeployedMod=true`, when that folder contains or is
inside the mod source, contains the build output, or holds a `.git` folder or
`versions.json`. Deploying would otherwise delete a repository cloned into the game's
Mods folder.

## Publishing to the Steam Workshop

`rim-mod-tool publish` builds every game version in release, runs `verify`, and uploads
the result to the mod's Workshop item through the Steamworks API, the same way
RimWorld's in-game uploader does.

Requirements:

- the Steam client is running and logged in to an account that owns RimWorld;
- `Assets/About/About.xml` has a `<name>` (at most 128 characters) and a
  `<description>` (at most 8000 characters);
- the generated version files are up to date (`rim-mod-tool sync`).

`Assets/About/Preview.png` is optional. When present it must be at most 1 MB; it is
uploaded as the Workshop preview when the item is created, and on later updates only
with `--sync-preview`. Otherwise the item keeps its current preview.

First publication creates the item and saves its id to
`Assets/About/PublishedFileId.txt`; commit that file. The new item is private
until you change it:

```powershell
rim-mod-tool publish --create --change-note "First release"
```

Later publications update the item named in `PublishedFileId.txt`:

```powershell
rim-mod-tool publish --change-note "Fix a crash when loading saves"
rim-mod-tool publish --change-note-file CHANGELOG-latest.md
```

An update uploads the content and the tags (`Mod` plus every supported version, which
RimWorld's Workshop browser filters on). It keeps the title and description edited on
Steam unless `--sync-metadata` is passed, keeps the preview image unless
`--sync-preview` is passed, and keeps the
visibility unless `--visibility Public|FriendsOnly|Private|Unlisted` is passed.

Use `--dry-run` to build, verify, and list exactly what would be uploaded without
contacting Steam, and `--no-build` to upload the existing release build. `--no-verify`
skips the `verify` checks and only builds (unless `--no-build`) before publishing.

The tool ships the Steamworks redistributable libraries (`steam_api64.dll`,
`libsteam_api.so`, `libsteam_api.dylib`) from the
[Steamworks.NET](https://github.com/rlabrecque/Steamworks.NET) standalone release.
They are downloaded when the tool is built and checked against a pinned SHA-256.
On Apple Silicon, run the tool with an x64 .NET runtime.

## Build the SDK

```powershell
dotnet build ModSDK.slnx
dotnet test ModSDK.slnx
dotnet pack src/SlavRim.ModSdk/SlavRim.ModSdk.csproj -c Release -o artifacts/packages
dotnet pack tools/SlavRim.ModTool/SlavRim.ModTool.csproj -c Release -o artifacts/packages
```

## ExampleMod

`ExampleMod` is the standalone consumer template. It is a git submodule of
[`SlavRim/ExampleMod`](https://github.com/SlavRim/ExampleMod), with its own
`global.json`, `.config/dotnet-tools.json`, and solution; it does not import
anything from this repository's source tree.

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

### Local SDK development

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

## Version definitions

`versions.json` is the single source of truth for a mod:

- `defaultVersion`
- one entry per supported game version with `targetFramework`, `refPackage`,
  `executable`, `managedSubdir`, `localRefsSupported`, and `experimental`.

The tool generates:

- `Generated/Versions.g.props`
- `Generated/VersionSelection.g.props`
- `ExampleMod.slnx` configurations
- `Assets/LoadFolders.xml`
- `Assets/About/About.xml` `supportedVersions`
- the version table in the mod README

Each version defines `RW_<major>_<minor>` (for example `RW_1_7`) and
`RW_<v>_OR_GREATER` for 1.3 and every listed version up to it, so a newly added
`1.8` gets `RW_1_8_OR_GREATER` without an SDK update.

Optional inputs are updated only when present: `README.md` (when it contains the
`VERSIONS` markers), `Assets/About/About.xml`, and the solution file. A solution is
not required to use the tool.

## Tool

Run the tool from the SDK root against a mod:

```powershell
dotnet run --project tools/SlavRim.ModTool -- sync --root ExampleMod
```

Install the packaged tool:

```powershell
dotnet tool install -g SlavRim.ModTool --add-source artifacts/packages
rim-mod-tool sync --root ExampleMod
```

From the SDK root, pass the mod root explicitly:

```powershell
dotnet run --project tools/SlavRim.ModTool -- sync --root ExampleMod
```

Commands (run `rim-mod-tool <command> --help` for details; `--root MOD_FOLDER` works
with every command):

```text
sync [--check]
update [--check] [--no-restore] [--package-version VERSION] [--dotnet PATH]
add-version --version 1.8 --ref-package 1.8.5033 [--target-framework TFM] [--executable FILE]
            [--managed-subdir PATH] [--local-refs-supported] [--experimental] [--make-default]
setup [--force] [--game-dir PATH]... [--no-restore] [--dotnet PATH]
build [--version 1.6,1.7] [-c Debug|Release] [--no-deploy] [--refs Auto|Local|NuGet] [--dotnet PATH]
dev [--version 1.7] [-c Debug|Release] [--no-deploy] [--no-launch] [--no-tail] [--refs Auto|Local|NuGet]
    [--no-quicktest] [--kill-running] [--dotnet PATH] [-- GAME_ARGUMENTS...]
verify [--version 1.7] [-c Release|Debug] [--no-build] [--no-deploy] [--allow-experimental] [--refs Auto|Local|NuGet] [--dotnet PATH]
matrix [--github-output]
package [--build] [--artifacts PATH] [--output FILE] [--allow-missing] [--allow-experimental] [--dotnet PATH]
publish [--change-note TEXT | --change-note-file FILE] [--create] [--sync-metadata]
        [--sync-preview] [--visibility Public|FriendsOnly|Private|Unlisted] [--no-build] [--no-verify] [--dry-run]
        [--allow-experimental] [--dotnet PATH]
```

Defaults: `build` and `dev` use Debug, `verify` uses Release. `verify` builds exactly
like `build`, so it also deploys to the game when a `GameDir` is known; pass `--no-deploy`
to skip that. `--refs Auto` compiles
against the local game when its install is known, matches the version, and
`versions.json` allows it; otherwise against NuGet reference assemblies. `publish` and
`package --build` always build Release with NuGet references.

`package` writes `build/<ModName>.zip` from `build/<ModName>/` by default. It fails if a
non-experimental version was not built, or was built in Debug; `--build` builds every
version in Release first.

Unknown options are errors. Set `RIM_MOD_TOOL_DEBUG=1` to print stack traces with errors.

## ExampleMod

See [`ExampleMod/README.md`](ExampleMod/README.md) for the complete mod layout,
commands, generated files, local paths, and version workflow.

## CI

The root workflow builds, tests, and packs the SDK and tool. Its ExampleMod compatibility job
then checks out the submodule revision pinned by this repository, rewrites ExampleMod's pins
to the packed version (`update --package-version`, workspace only), restores the packages
from a local feed, checks generated files with `sync --check`, builds and verifies every
supported game version, and assembles `ExampleMod.zip` as a build artifact. A release needs
this job to pass, but not ExampleMod's committed pins to match.

## Release

The release workflow is tag-driven. Use a version like `X.Y.Z`:

```powershell
# Example: X.Y.Z = 0.2.1
```

### 1. Update the version

The SDK and tool share one version in `Version.props`. CI packs that version for
builds that are not tags.

Do not touch ExampleMod's pins; they move after publication (see [ExampleMod](#examplemod)).
If the release needs ExampleMod changes, have the submodule point at its `sdk/X.Y.Z` branch.

### 2. Verify before tagging

```powershell
dotnet build ModSDK.slnx -c Release
dotnet test ModSDK.slnx -c Release --no-build
dotnet run --project tools/SlavRim.ModTool -- sync --check --root ExampleMod
```

To test ExampleMod against the unpublished packages, use the local feed (see
[Local SDK development](#local-sdk-development)):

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

### 3. Commit and tag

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

### Requirements

- nuget.org Trusted Publishing policy for `SlavRim/ModSdk` and `build.yml`.
- GitHub Actions secret `NUGET_USER` containing the nuget.org profile name.
- A GitHub App with Contents and Pull requests read/write, installed on `SlavRim/ModSdk`,
  `SlavRim/ExampleMod`, and every mod that should update automatically (or on all
  repositories); its id in the Actions variable `SDK_BOT_APP_ID` and its private key in the
  secret `SDK_BOT_PRIVATE_KEY`, visible to all of those repositories.
- `SDK_UPDATE_CHECK=merge` as a repository variable of ExampleMod.
- The app as a bypass actor of each `merge`-mode repository's default-branch ruleset (or of
  "Require a pull request" in classic branch protection), so `sdk-update` can merge its own
  PR once CI passes without an approval. Auto-merge is not used: it ignores bypasses and
  would wait for an approval.

NuGet versions are immutable. If a release is broken, publish a new version rather
than trying to replace the existing one.
