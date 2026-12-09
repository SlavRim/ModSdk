# SlavRim Mod SDK

Reusable MSBuild SDK and tooling for RimWorld mods.

- **`src/SlavRim.ModSdk`** — the MSBuild SDK (packs to `SlavRim.ModSdk.nupkg`).
- **`tools/SlavRim.ModTool`** — cross-platform C# CLI that manages versions and builds.
- **`ExampleMod`** — a standalone user-end mod repository that consumes the packaged SDK from NuGet.
- **`ModSDK.sln`** — builds the SDK and tool.

## Requirements

- [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0)

## Build the SDK

```powershell
dotnet build ModSDK.sln
dotnet pack src/SlavRim.ModSdk/SlavRim.ModSdk.csproj -c Release -o artifacts/packages
dotnet pack tools/SlavRim.ModTool/SlavRim.ModTool.csproj -c Release -o artifacts/packages
```

## How a mod uses the SDK

A mod root contains `versions.json`, `Assets/`, `src/`, and generated files in `Generated/`.

### Packaged SDK

Pin the SDK in `global.json`:

```json
{
  "msbuild-sdks": {
    "SlavRim.ModSdk": "0.1.0"
  }
}
```

Use it as the project SDK:

```xml
<Project Sdk="SlavRim.ModSdk">
	<PropertyGroup>
		<ModName>MyMod</ModName>
	</PropertyGroup>
</Project>
```

### ExampleMod

`ExampleMod` is the standalone consumer template. It has its own `global.json`,
`.config/dotnet-tools.json`, solution, and wrappers; it does not import anything from
this repository's source tree.

It pins the published packages:

- `SlavRim.ModSdk` `0.1.0` in `ExampleMod/global.json` and `ExampleMod/src/ExampleMod.csproj`
- `SlavRim.ModTool` `0.1.0` in `ExampleMod/.config/dotnet-tools.json`

Keep those versions in sync when releasing a new SDK/tool version.

### Local SDK development

To build `ExampleMod` against the SDK and tool from source, pack them into the local
feed referenced by the root `NuGet.config`:

```powershell
dotnet pack src/SlavRim.ModSdk/SlavRim.ModSdk.csproj -c Release -o artifacts/local-packages
dotnet pack tools/SlavRim.ModTool/SlavRim.ModTool.csproj -c Release -o artifacts/local-packages
dotnet build ExampleMod/ExampleMod.sln
```

CI uses the same local feed by downloading the freshly packed `sdk-packages` artifact
before building `ExampleMod`.

## Version definitions

`versions.json` is the single source of truth for a mod:

- `defaultVersion`
- one entry per supported game version with `targetFramework`, `refPackage`,
  `executable`, `managedSubdir`, `localRefsSupported`, and `experimental`.

The tool generates:

- `Generated/Versions.g.props`
- `Generated/VersionSelection.g.props`
- `ExampleMod.sln` configurations
- `Assets/LoadFolders.xml`
- `Assets/About/About.xml` `supportedVersions`
- `Properties/launchSettings.example.json`
- the version table in the mod README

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
dotnet tool install -g SlavRim.ModTool --add-source artifacts/packages --version 0.1.0
rim-mod-tool sync-versions --root ExampleMod
```

From the SDK root, pass the mod root explicitly:

```powershell
dotnet run --project tools/SlavRim.ModTool -- sync-versions --root ExampleMod
```

Commands:

```text
sync-versions [--check]
add-version --version 1.8 --ref-package 1.8.5033 [--experimental] [--make-default]
setup [--force] [--rimworld-dir PATH]...
build [--release] [--version 1.7] [--deploy] [--local-refs]
dev [--version 1.7] [--release] [--no-deploy] [--no-launch] [--no-tail]
verify [--version 1.7] [--no-build] [--release]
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

Pushing a tag such as `v0.1.0` runs the full build, packs `SlavRim.ModSdk` and
`SlavRim.ModTool`, publishes both to nuget.org with Trusted Publishing, and creates
the GitHub release.

Requirements:

- nuget.org Trusted Publishing policy for `SlavRim/ModSdk` and `build.yml`.
- GitHub Actions secret `NUGET_USER` containing the nuget.org profile name.
- The package versions in `ExampleMod/global.json` and
  `ExampleMod/.config/dotnet-tools.json` must match the tag version.
