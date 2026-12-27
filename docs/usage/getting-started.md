# Getting started

How to use SlavRim.ModSdk in a new mod. To convert an existing mod, see
[Migrating an existing mod](migration.md).

> [!IMPORTANT]
> **Start from [ExampleMod](https://github.com/SlavRim/ExampleMod).** Copy it and rename it, as described in
> [Starting from a copy of ExampleMod](migration.md#starting-from-a-copy-of-examplemod).
> It already has everything the SDK needs: `global.json`, the tool manifest,
> `versions.json`, the solution, the GitHub workflows, and `.gitignore`. For an existing
> mod, [migrate it](migration.md) onto the same layout.
>
> Setting a mod up by hand, as below, is discouraged: it is easy to miss a file, and you
> do not get ExampleMod's CI and SDK update workflows. The steps are kept here to explain
> what each part does.

## Requirements

- [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0)

## Manual setup (not recommended)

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
[Version definitions](versions.md).

Game assemblies are publicized by default with `Krafs.Publicizer`. Disable it with:

```powershell
dotnet build src/MyMod.csproj -p:PublicizeGameAssemblies=false
```

### 3. Install the CLI

```powershell
dotnet tool install -g SlavRim.ModTool
```

To update later, use `update` (recommended): it updates the pinned SDK and tool versions and then runs `sync` (`-g` also updates the global tool; `--no-sync` skips the sync):

```powershell
rim-mod-tool update -g
```

On Windows a running program cannot replace its own files, so when the global `rim-mod-tool` runs this command it finishes the global update just after it exits and prints the result below the command's output.

### 4. Generate files and build

```powershell
rim-mod-tool sync
rim-mod-tool build
```

`rim-mod-tool build` builds every game version in `versions.json`; `dotnet build src/MyMod.csproj`
builds only the default one. When building a solution directly, pass the configuration explicitly:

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

See [ExampleMod's README](https://github.com/SlavRim/ExampleMod#ci). Set the variable once for an
organization to cover every mod. Without it, run the workflow by hand to check, and
`rim-mod-tool update` (recommended; it runs `sync`, then run `verify`) to update.

`rim-mod-tool sync` keeps the workflows themselves current: it replaces the mod's
`.github/workflows/sdk-update.yml` and `build.yml` with the latest ones from
[ExampleMod](https://github.com/SlavRim/ExampleMod/tree/main/.github/workflows). Only the
workflows a mod already has are updated; a mod never gets one it lacks. So the update PR
carries workflow changes along with the new pins; for that, the GitHub App needs the
**Workflows** read/write permission, otherwise the PR leaves the workflows as they are.
An update onto an `sdk/<version>` branch keeps that branch's workflows, so changes prepared
for the release are not undone; the next update syncs them.

`sync` likewise replaces the mod's `AGENTS.md` (instructions for AI coding agents) with
[ExampleMod's](https://github.com/SlavRim/ExampleMod/blob/main/AGENTS.md), with `ExampleMod`
replaced by the mod's project file, solution, build folder and mod name; lines naming the
solution are dropped when the mod has none. The same goes for `.editorconfig`, the code style
of ExampleMod and the mods built from it (4-space indent in every file type, and in C# Allman
braces, `var`, file-scoped namespaces and no braces around single statements),
which `sync` copies as it is from
[ExampleMod](https://github.com/SlavRim/ExampleMod/blob/main/.editorconfig). Put rules for one mod
in `src/.editorconfig` rather than in the synced file: it applies on top of it. `rim-mod-tool update` (and `include editorconfig`) also adds
JetBrains' `jb` tool to the mod's tool manifest when missing (for `dotnet jb cleanupcode`, which wraps and aligns
code as the file asks and `dotnet format` cannot). As with the workflows, a mod without
`AGENTS.md` or `.editorconfig` does not get one from `sync`: `rim-mod-tool include agents` adds it (and
`include editorconfig`, `include workflows`, or `include build`, the others), after which `sync` keeps it
current. `include` leaves a file the mod already has as it is, and adds nothing when a download fails.

To keep a customized file, add an empty ignore file named after it to the mod's root:
`sdk-update.ignore` keeps `sdk-update.yml`, `build.ignore` keeps `build.yml`,
`AGENTS.ignore` keeps `AGENTS.md`, and `editorconfig.ignore` keeps `.editorconfig`. `sync` then leaves that file alone, locally and in the
update job (commit the ignore file). `rim-mod-tool ignore workflows agents` creates them
(`workflows` stands for both workflows; `ignore build` names one); `ignore -r build` (`--remove`) deletes one again. Otherwise do not edit these files by
hand, since `sync` overwrites them. A failed download (offline) is only a warning, and
`sync --check` ignores them. In ExampleMod itself (`ModName` `ExampleMod`), the source of these
files, `sync` never touches them, so its own changes are not overwritten.

An `sdk-update.yml` from before this feature keeps the workflows as they are inside GitHub
Actions: its update job cannot leave workflow changes out of its PR when the token may not
push them. Run `rim-mod-tool update` locally once and commit the new workflows; later updates
keep them current. `AGENTS.md` and `.editorconfig` are still updated there.
