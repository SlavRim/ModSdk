# SlavRim.ModTool

Installs the `rim-mod-tool` command for building, deploying, and packaging
multi-version RimWorld mods with
[`SlavRim.ModSdk`](https://www.nuget.org/packages/SlavRim.ModSdk).

## Install

As a global tool:

```powershell
dotnet tool install -g SlavRim.ModTool
rim-mod-tool --help
```

As a local tool in a mod repository:

```powershell
dotnet new tool-manifest
dotnet tool install SlavRim.ModTool
dotnet tool run rim-mod-tool --help
```

A local tool manifest is the recommended setup because every clone can restore the
same `rim-mod-tool` version with `dotnet tool restore`.

## Requirements

- [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0)

## Commands

Run `rim-mod-tool <command> --help` for details.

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

`rim-mod-tool` looks for the mod root by walking up to `versions.json`, so it can be run
from the mod root or any subdirectory.

`setup` writes `src/Properties/launchSettings.json` with profiles that run `dev`
for the installed game versions. The file is git-ignored local configuration.

`dev` builds the selected version's `_DEBUG` configuration by default; pass
`--release` to use the release configuration.

`update` queries NuGet for the latest stable `SlavRim.ModSdk` and `SlavRim.ModTool`
versions and updates `global.json` and the local tool manifest, creating them when
missing. It does not downgrade a pin that is already newer than the latest published
version.

Use `update --check` in CI to fail when the pins are out of date.
