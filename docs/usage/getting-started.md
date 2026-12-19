# Getting started

How to use SlavRim.ModSdk in a new mod. To convert an existing mod, see
[Migrating an existing mod](migration.md).

The easiest starting point is to copy [`ExampleMod`](../../ExampleMod/) and rename it.

## Requirements

- [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0)

## 1. Pin the SDK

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

## 2. Use it as the project SDK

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
[Version definitions](versions.md).

Game assemblies are publicized by default with `Krafs.Publicizer`. Disable it with:

```powershell
dotnet build src/MyMod.csproj -p:PublicizeGameAssemblies=false
```

## 3. Install the CLI

```powershell
dotnet tool install -g SlavRim.ModTool
```

To update the pinned SDK and tool versions later (`-g` also updates the global tool):

```powershell
rim-mod-tool update -g
```

## 4. Generate files and build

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

Every command has `--help`, for example `rim-mod-tool publish --help`. See the
[command reference](cli.md).

## Keeping the SDK up to date

A copy of ExampleMod brings its `.github/workflows/sdk-update.yml` along. It is opt-in
through the Actions variable `SDK_UPDATE_CHECK`:

- `issue` for a weekly "SDK update available" issue;
- `pr` for an update PR after each SDK release;
- `merge` to also merge it once CI passes.

See [ExampleMod's README](../../ExampleMod/README.md#ci). Set the variable once for an
organization to cover every mod. Without it, run the workflow by hand to check, and
`rim-mod-tool update` (then `sync` and `verify`) to update.
