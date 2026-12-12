# SlavRim Mod SDK

Reusable MSBuild SDK and tooling for RimWorld mods.

- **`src/SlavRim.ModSdk`** — the MSBuild SDK (packs to `SlavRim.ModSdk.nupkg`).
- **`tools/SlavRim.ModTool`** — cross-platform C# CLI that manages versions and builds.
- **`ExampleMod`** — a standalone user-end mod repository that consumes the packaged SDK from NuGet.
- **`ModSDK.slnx`** — builds the SDK and tool.

## Requirements

- [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0)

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

To update the pinned SDK and tool versions later:

```powershell
rim-mod-tool update
```

### 4. Generate files and build

```powershell
rim-mod-tool sync-versions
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
```

The easiest starting point is to copy [`ExampleMod`](ExampleMod/) and rename it.

## Build the SDK

```powershell
dotnet build ModSDK.slnx
dotnet pack src/SlavRim.ModSdk/SlavRim.ModSdk.csproj -c Release -o artifacts/packages
dotnet pack tools/SlavRim.ModTool/SlavRim.ModTool.csproj -c Release -o artifacts/packages
```

## ExampleMod

`ExampleMod` is the standalone consumer template. It has its own `global.json`,
`.config/dotnet-tools.json`, solution, and wrappers; it does not import anything from
this repository's source tree.

It pins the published packages:

- `SlavRim.ModSdk` in `ExampleMod/global.json` and `ExampleMod/src/ExampleMod.csproj`
- `SlavRim.ModTool` in `ExampleMod/.config/dotnet-tools.json`

Keep them in sync when upgrading.

### Local SDK development

`ExampleMod` restores `SlavRim.ModSdk` and `SlavRim.ModTool` from nuget.org by default.
To build it against the SDK and tool from source, copy the example local feed config
and pack the packages into it:

```powershell
Copy-Item NuGet.config.example NuGet.config
dotnet pack src/SlavRim.ModSdk/SlavRim.ModSdk.csproj -c Release -o artifacts/local-packages
dotnet pack tools/SlavRim.ModTool/SlavRim.ModTool.csproj -c Release -o artifacts/local-packages
dotnet build ExampleMod/src/ExampleMod.csproj
```

Delete `NuGet.config` to return to restoring from nuget.org.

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
- `src/Properties/launchSettings.example.json`
- the version table in the mod README

Optional inputs are updated only when present: `README.md` (when it contains the
`VERSIONS` markers), `Assets/About/About.xml`, and the solution file. A solution is
not required to use the tool.

## Tool

Run the tool from the SDK root against a mod:

```powershell
dotnet run --project tools/SlavRim.ModTool -- sync-versions --root ExampleMod
```

Inside `ExampleMod`, use its wrappers:

```powershell
cd ExampleMod
.\rim-mod-tool.cmd sync-versions
```

Or install the packaged tool:

```powershell
dotnet tool install -g SlavRim.ModTool --add-source artifacts/packages
rim-mod-tool sync-versions --root ExampleMod
```

From the SDK root, pass the mod root explicitly:

```powershell
dotnet run --project tools/SlavRim.ModTool -- sync-versions --root ExampleMod
```

Commands:

```text
sync-versions [--check]
update [--check] [--no-restore]
add-version --version 1.8 --ref-package 1.8.5033 [--experimental] [--make-default]
setup [--force] [--rimworld-dir PATH]...
build [--release] [--version 1.7] [--deploy] [--local-refs]
dev [--version 1.7] [--release] [--no-deploy] [--no-launch] [--no-tail]
verify [--version 1.7] [--no-build] [--release] [--allow-experimental]
matrix [--github-output]
package [--artifacts artifacts] [--output ExampleMod.zip]
```

`ExampleMod` also has `rim-mod-tool.cmd` (Windows) and `./rim-mod-tool` (Unix) wrappers.

## ExampleMod

See [`ExampleMod/README.md`](ExampleMod/README.md) for the complete mod layout,
commands, generated files, local paths, and version workflow.

## CI

The root workflow builds and packs the SDK, checks generated example files, builds
the example across all supported game versions, verifies the packaged output, and
assembles a universal `ExampleMod.zip`.

## Release

The release workflow is tag-driven. Use a version like `X.Y.Z`:

```powershell
# Example: X.Y.Z = 0.2.1
```

### 1. Update the version

Update the SDK and tool together:

- `src/SlavRim.ModSdk/SlavRim.ModSdk.csproj`
- `tools/SlavRim.ModTool/SlavRim.ModTool.csproj`

Update the example pins, which the release workflow validates:

- `ExampleMod/global.json` → `SlavRim.ModSdk`
- `ExampleMod/.config/dotnet-tools.json` → `SlavRim.ModTool`

Update the non-tag fallback version in `.github/workflows/build.yml` to the new
version:

```powershell
'X.Y.Z'
```

`rim-mod-tool update` only sees versions already published to NuGet, so update
these pins manually before the first publication of a new version.

### 2. Verify before tagging

```powershell
dotnet build ModSDK.slnx -c Release
dotnet run --project tools/SlavRim.ModTool -- sync-versions --check --root ExampleMod
```

To test ExampleMod against the unpublished packages, use the local feed:

```powershell
Copy-Item NuGet.config.example NuGet.config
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
using the tag version, publishes both to nuget.org with Trusted Publishing, and
creates the GitHub release.

### Requirements

- nuget.org Trusted Publishing policy for `SlavRim/ModSdk` and `build.yml`.
- GitHub Actions secret `NUGET_USER` containing the nuget.org profile name.
- The SDK/tool versions in `ExampleMod/global.json` and
  `ExampleMod/.config/dotnet-tools.json` must match the tag version.

NuGet versions are immutable. If a release is broken, publish a new version rather
than trying to replace the existing one.
