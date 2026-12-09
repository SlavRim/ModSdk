# ExampleMod

Standalone example mod repository for **SlavRim.ModSdk**. It demonstrates the layout
a normal mod uses when it consumes the SDK from NuGet: C# source, assets, translations,
multi-version configuration, local path setup, deployment, and verification.

This folder is self-contained. It does not reference the SDK source tree, so you can
copy it out of this repository and use it as the starting point for your own mod.

## Package pins

- `global.json` and `src/ExampleMod.csproj` pin `SlavRim.ModSdk` `0.1.0`.
- `.config/dotnet-tools.json` pins `SlavRim.ModTool` `0.1.0`.
- Keep the SDK and tool versions in sync when upgrading.

They are restored from NuGet, so no `Directory.Build.props` or manual SDK import is
required.

For local SDK development, pack the packages from the SDK repository into
`artifacts/local-packages` and use the repository's `NuGet.config`.

## How the SDK is wired

- `global.json` pins the .NET SDK and the MSBuild SDK package.
- `src/ExampleMod.csproj` uses the SDK as its project SDK:
  `<Project Sdk="SlavRim.ModSdk">`.
- `versions.json` defines the supported game versions.
- `Generated/` contains files produced by `rim-mod-tool sync-versions`.

The SDK finds the mod root by walking up to `versions.json`, so no
`Directory.Build.props` or manual import is required.

## Prerequisites

- [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0)
- Optional: an installed game for local references, deployment, and F5.

Restore the CLI once after cloning:

```powershell
dotnet tool restore
```

## Quick start

```powershell
dotnet build                  # default version from versions.json, Debug configuration
dotnet build -c 1.6_DEBUG     # a specific game version
```

To discover the installed game and generate local paths / Visual Studio profiles:

```powershell
.\rim-mod-tool.cmd setup
```

On Unix use `./rim-mod-tool setup`.

## Supported versions

<!-- VERSIONS:START -->
| Configuration | Game | Target framework | Reference package |
|---|---|---|---|
| `1.3` / `1.3_DEBUG` | 1.3 | `net48` | `Krafs.Rimworld.Ref 1.3.3389` |
| `1.4` / `1.4_DEBUG` | 1.4 | `net48` | `Krafs.Rimworld.Ref 1.4.3901` |
| `1.5` / `1.5_DEBUG` | 1.5 | `net48` | `Krafs.Rimworld.Ref 1.5.4409` |
| `1.6` / `1.6_DEBUG` | 1.6 | `net48` | `Krafs.Rimworld.Ref 1.6.4871` |
| `1.7` / `1.7_DEBUG` | 1.7 (experimental) | `net10.0` | `Krafs.Rimworld.Ref 1.7.5028` |
<!-- VERSIONS:END -->

1.7 is **experimental**: the game moved to a .NET 10 runtime (WaylithCLR), and the
1.7 reference packages are still marked unstable. Treat that build as optional until
the reference packages stabilize.

## Daily development

```powershell
.\rim-mod-tool.cmd dev --version 1.7                 # build, deploy, launch, tail Player.log
.\rim-mod-tool.cmd dev --version 1.7 --no-launch --no-tail
.\rim-mod-tool.cmd build                             # build every supported version (Debug)
.\rim-mod-tool.cmd build --release                   # build every supported version (Release)
.\rim-mod-tool.cmd verify                            # build all versions and validate output
.\rim-mod-tool.cmd verify --version 1.7 --no-build
```

On Unix, use `./rim-mod-tool` instead of `.\rim-mod-tool.cmd`.

`dev` automatically uses local game assemblies where supported. 1.7 uses the
NuGet reference assemblies because the game now loads a curated set of .NET 10
assemblies.

The wrappers restore the pinned tool from `.config/dotnet-tools.json` and then run
`rim-mod-tool`. If you prefer a global installation, use `dotnet tool install -g
SlavRim.ModTool` and run `rim-mod-tool` directly.

## Paths and precedence

Paths are resolved in this order:

1. MSBuild properties (`-p:RimWorldDir=...`, `-p:GameDir=...`)
2. Environment variables (`RIMWORLD_DIR`, `GAME_DIR`)
3. `LocalPaths.props` (`RimWorldInstall` items plus per-version `Choose` blocks)
4. Steam auto-detection in the SDK

`GameDir` defaults to `RimWorldDir` when not set. Deployment refuses to copy a
build into a game directory whose `Version.txt` does not match the selected game
version.

`rim-mod-tool setup` writes both `LocalPaths.props` and `Properties/launchSettings.json`
(git-ignored), or edit `LocalPaths.props.example` by hand.

## Output layout

Every build produces a complete, game-ready mod folder:

```
ExampleMod/build/ExampleMod/
  About/
  Languages/
  LoadFolders.xml
  1.3/Assemblies/ExampleMod.dll
  1.4/Assemblies/ExampleMod.dll
  1.5/Assemblies/ExampleMod.dll
  1.6/Assemblies/ExampleMod.dll
  1.7/Assemblies/ExampleMod.dll
  1.7/build-info.json
```

`LoadFolders.xml` selects the matching version folder at runtime. Each version
folder also contains `build-info.json` with the game version, target framework,
configuration, git commit, and UTC build time.

At startup the mod logs:

```
[ExampleMod] target 1.7 (net10.0), 1.7_DEBUG, commit 846d66f
```

The same values are embedded as `AssemblyMetadataAttribute`s and read by
`src/Core/BuildMetadata.cs`.

## Version definitions

`versions.json` is the only file you edit to add, remove, or update a game version:

- `version`
- `targetFramework` (`net48` or `net10.0`)
- `refPackage` (`Krafs.Rimworld.Ref` version)
- `executable`
- `managedSubdir` (empty for 1.7+)
- `localRefsSupported`
- `experimental`

`defaultVersion` selects the target of a bare `dotnet build` and of `Debug`/`Release`.

`rim-mod-tool sync-versions` generates:

- `Generated/Versions.g.props`
- `Generated/VersionSelection.g.props`
- `ExampleMod.sln` configurations
- `Assets/LoadFolders.xml`
- `Assets/About/About.xml` `supportedVersions`
- `Properties/launchSettings.example.json`
- the table above

Do not edit generated files by hand. Run:

```powershell
.\rim-mod-tool.cmd sync-versions
```

To remove a version, delete its entry and run the same command.

## Adding a new game version

```powershell
.\rim-mod-tool.cmd add-version --version 1.8 --ref-package 1.8.5033
```

The command adds one entry to `versions.json` and regenerates all derived files.

Options:

- `--experimental` — allow CI to fail this version.
- `--make-default` — make it the target of a bare `dotnet build`.
- `--target-framework`, `--executable`, `--managed-subdir`, `--local-refs` — legacy
  `Managed`-based versions.

Then add `Assets/1.8/` only if that version needs its own XML:

```powershell
.\rim-mod-tool.cmd verify --version 1.8
```

## Version-specific code

Use the generated configuration symbols instead of checking configuration names:

```csharp
#if RW_1_7_OR_GREATER
// 1.7+ API
#endif

#if RW_1_6
// exactly 1.6
#endif
```

Available symbols: `RW_1_3` … `RW_1_7`, and `RW_1_3_OR_GREATER` … `RW_1_7_OR_GREATER`.
`DEBUG` is defined for `_DEBUG` configurations.

## Repository files

- `global.json` — .NET SDK and MSBuild SDK package pins.
- `.config/dotnet-tools.json` — pinned `rim-mod-tool` CLI.
- `ExampleMod.sln` — solution with one configuration per game version.
- `src/` — C# mod project.
- `Assets/` — `About`, translations, and `LoadFolders.xml`.
- `Generated/` — version metadata generated by `rim-mod-tool`.
- `LocalPaths.props.example` — local game path template.
- `rim-mod-tool.cmd`, `rim-mod-tool` — CLI wrappers.
