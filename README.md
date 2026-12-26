# SlavRim Mod SDK

Reusable MSBuild SDK and tooling for RimWorld mods: one project builds every supported
game version, packages and deploys the mod, and publishes it to the Steam Workshop.

- **`src/SlavRim.ModSdk`** — the MSBuild SDK (packs to `SlavRim.ModSdk.nupkg`).
- **`src/SlavRim.ModSdk.Generators`** — the source generators and code analyzers the SDK adds
  to every mod (the `BuildMetadata` class, [analyzer warnings](docs/usage/code-analysis.md));
  packed inside `SlavRim.ModSdk`, not published on its own.
- **`tools/SlavRim.ModTool`** — `rim-mod-tool`, a cross-platform C# CLI that manages
  versions, builds, and Workshop uploads.
- **`tools/SlavRim.SdkTool`** — `rim-sdk-tool`, maintainer tooling for this repository:
  local test packs and publishing SDK versions. Published with every release as
  `SlavRim.SdkTool`.
- **`ExampleMod`** — a git submodule pointing at
  [SlavRim/ExampleMod](https://github.com/SlavRim/ExampleMod), a standalone
  user-end mod repository that consumes the packaged SDK from NuGet.
- **`ModSDK.slnx`** — builds the SDK and tool.

## Quick start

Requires the [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0).

**Start from [ExampleMod](https://github.com/SlavRim/ExampleMod)**: copy it and rename it (see
[Starting from a copy of ExampleMod](docs/usage/migration.md#starting-from-a-copy-of-examplemod)),
or [migrate an existing mod](docs/usage/migration.md) onto its layout. Manual setup is
discouraged; for reference, it is:

1. Pin the SDK in `global.json` (`"msbuild-sdks": { "SlavRim.ModSdk": "<latest>" }`).
2. Use it in `src/MyMod.csproj`: `<Project Sdk="SlavRim.ModSdk">` with a `<ModName>`.
3. Describe the supported game versions in `versions.json`.
4. Install the CLI, generate files, and build:

```powershell
dotnet tool install -g SlavRim.ModTool
rim-mod-tool sync
rim-mod-tool build
```

Full walkthrough: [Getting started](docs/usage/getting-started.md).

## Documentation

All docs are in [`docs/`](docs/README.md).

### Usage

For mod authors using the SDK in a mod.

| Topic | What it covers |
|---|---|
| [Getting started](docs/usage/getting-started.md) | Pinning the SDK, the project file, installing the CLI, first build, staying up to date |
| [Migrating an existing mod](docs/usage/migration.md) | A five-step quick path for mods already in the SDK layout, starting from a copy of ExampleMod, the full in-place migration, what gets regenerated, common issues |
| [Version definitions](docs/usage/versions.md) | `versions.json`, generated files, `RW_*` compilation symbols |
| [MSBuild properties](docs/usage/properties.md) | Every property the SDK reads or sets: `ModName`, `Harmony`, `GameDir`, `Deploy`, `UseLocalGameAssemblies`, ... |
| [Build output and deployment](docs/usage/build-and-deploy.md) | `build/<ModName>/`, deploying to the game's Mods folder, zip packages |
| [Publishing to the Steam Workshop](docs/usage/publishing.md) | `rim-mod-tool publish`: creating and updating items, preview, visibility, dry runs |
| [Workshop description from the README](docs/usage/workshop-description.md) | Writing the mod description in Markdown; what converts to Steam BBCode and in-game text, and what does not |
| [Code analysis](docs/usage/code-analysis.md) | The SDK's analyzer warnings and how to turn them off |
| [Command reference](docs/usage/cli.md) | Every `rim-mod-tool` command and option |

### Maintenance

For contributors working on the SDK, the tool, and their releases.

| Topic | What it covers |
|---|---|
| [Developing the SDK](docs/maintenance/development.md) | Cloning, building and testing, ExampleMod, local package feed, CI |
| [Releasing](docs/maintenance/release.md) | Publishing a version with `rim-sdk-tool publish`, and release requirements |

## Highlights

- **Multi-version builds.** Each game version in `versions.json` is a build configuration
  (`1.7`, `1.7_DEBUG`, …) with its own target framework and reference assemblies, and
  `RW_1_7` / `RW_1_7_OR_GREATER` symbols for version-specific code.
- **Generated files.** `rim-mod-tool sync` keeps `LoadFolders.xml`, `About.xml`, solution
  configurations and the README version table in step with `versions.json`;
  `sync --check` catches drift in CI.
- **Deploy on build.** Every build mirrors the packaged mod into the game's Mods folder
  when the game is known.
- **Workshop publishing.** `rim-mod-tool publish` builds, verifies and uploads through the
  Steamworks API. The description can live in `README.md` as Markdown and is converted to
  Steam BBCode ([details](docs/usage/workshop-description.md)).

## License

[MIT](LICENSE)
