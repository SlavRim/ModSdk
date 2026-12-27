# Migrating an existing mod

`rim-mod-tool setup` does not fully migrate a mod. It assumes the SDK layout already
exists; besides writing local paths and launch settings, it only switches the project
from `Sdk="Microsoft.NET.Sdk"` to `Sdk="SlavRim.ModSdk"` and pins its own version of the
SDK and tool in `global.json` and `.config/dotnet-tools.json` where no pin exists yet.

## Quick path: a mod already in the SDK layout

When the mod already has the layout the SDK expects (one project under `src/`, game files
under `Assets/`, for example a mod built with an earlier version of this SDK) and
`rim-mod-tool` is installed, migration is five steps. Do them on a branch.

1. **Copy `versions.json`** from [`ExampleMod`](https://github.com/SlavRim/ExampleMod/blob/main/versions.json) to the mod root
   and delete the entries for game versions the mod does not support. If you remove the
   version named in `defaultVersion`, set it to one that is left.

2. **Migrate the solution to `.slnx`** (skip this if the mod has no solution):

   ```powershell
   dotnet sln MyMod.sln migrate
   ```

   Then delete `MyMod.sln`. `migrate` keeps the old file, and the tool refuses to run
   with more than one solution in the mod root.

3. **Copy the GitHub workflows** from [ExampleMod's `.github/workflows/`](https://github.com/SlavRim/ExampleMod/tree/main/.github/workflows) to the mod's
   `.github/workflows/`:
   - `build.yml` builds every version and, on a tag, creates the release;
   - `sdk-update.yml` reports or applies SDK updates. It is opt-in through the
     `SDK_UPDATE_CHECK` Actions variable (see [Getting started](getting-started.md#keeping-the-sdk-up-to-date)).

   Neither workflow names the mod, so they work unchanged.

4. **Pin, set up, and regenerate** with the tool:

   ```powershell
   rim-mod-tool update
   rim-mod-tool setup
   rim-mod-tool sync
   ```

   - `update` pins the latest SDK and tool in `global.json` and
     `.config/dotnet-tools.json`, creating them when missing, then runs `sync`
     (skip with `--no-sync`).
   - `setup` switches the project to `Sdk="SlavRim.ModSdk"` if needed and writes the
     local game paths and launch settings.
   - `sync` regenerates the files listed under [What gets regenerated](#what-gets-regenerated),
     including the solution's configurations.

   `setup` changes only the `Sdk` attribute. If the project came from `Microsoft.NET.Sdk`,
   also remove its fixed `<TargetFramework>` and output-path settings (see step 4 of the
   [full migration](#full-migration)): the SDK picks the framework per game version, and a
   fixed `net48` fails to restore against the 1.7 reference assemblies.

5. **Verify** that every version builds and the output is complete:

   ```powershell
   rim-mod-tool verify
   ```

Review the diff before committing: `sync` regenerates `LoadFolders.xml` (keeping extra
entries for listed versions), and replaces `About.xml`
`supportedVersions`, and the solution's configurations (see
[Common migration issues](#common-migration-issues)). `setup` writes machine-specific
files that must not be committed: `LocalPaths.props` and `src/Properties/launchSettings.json`.
If the mod's `.gitignore` does not exclude them (and `build/`), copy the relevant lines
from [ExampleMod's `.gitignore`](https://github.com/SlavRim/ExampleMod/blob/main/.gitignore).

If the mod is not in the SDK layout yet, follow the full steps below.

## Starting from a copy of ExampleMod

Instead of converting the old repository in place, you can take a copy of
[ExampleMod](https://github.com/SlavRim/ExampleMod), which already has everything the SDK
needs (`global.json`, tool manifest, `versions.json`, solution, workflows, `.gitignore`),
move your mod's source and assets into it, and rename it. This works whatever layout the
old mod had.

1. **Copy ExampleMod** to a new folder, for example `MyMod/`. Clone it or download it from
   GitHub (it is also checked out as the `ExampleMod` submodule of the SDK repository).
   Leave out `.git/`, `build/`,
   `bin/`, `obj/`, `LocalPaths.props` and `src/Properties/launchSettings.json` if they
   are there.

2. **Rename ExampleMod to your mod**:

   | File | Change |
   |---|---|
   | `src/ExampleMod.csproj` | Rename to `src/MyMod.csproj`. Set `<ModName>`, `<RootNamespace>`, and `<PackageId>` (your RimWorld packageId, for example `Author.MyMod`) |
   | `ExampleMod.slnx` | Rename to `MyMod.slnx` and change its `<Project Path="src/ExampleMod.csproj" />` to `src/MyMod.csproj` |
   | `Assets/About/About.xml` | Replaced by yours in step 4. If you keep this one, change `<name>` and `<author>`; `packageId` is set from `<PackageId>` by `sync` |
   | `.editorconfig` | Generic code style, kept current by `sync` from ExampleMod's. Keep it as it is (rules for your mod only go in `src/.editorconfig`), or keep your own with `rim-mod-tool ignore editorconfig` |
   | `README.md`, `AGENTS.md` | Replace `README.md` with your mod's. `AGENTS.md` (instructions for AI coding agents) is generic: `sync` keeps it current with ExampleMod's, with `ExampleMod` replaced by your project, solution and mod names. Delete it (and its `<File Path="AGENTS.md" />` line in the solution), or keep your own edits with `rim-mod-tool ignore agents` |

3. **Remove the example content**: `src/Mod.cs`, `src/Definitions.cs`, `src/Translations.cs`,
   `Assets/Languages/`, and `Assets/About/Preview.png` (your own preview may be
   `Preview.png`, `Preview.gif`, or both; see [Publishing](publishing.md)).
   The SDK generates the `BuildMetadata` class (mod version, game version, commit, ...)
   in your `RootNamespace`, see
   [Build metadata](build-and-deploy.md#build-metadata); a `BuildMetadata` class the mod
   already declares replaces it, so delete an old copy to use the generated one.

4. **Copy your mod in**:
   - your C# source into `src/`, without the old `.csproj`, `Properties/AssemblyInfo.cs`,
     or old `bin/` and `obj/` folders;
   - your game files (`About/`, `Defs/`, `Languages/`, `Patches/`, `Textures/`, …) into
     `Assets/`, without old `Assemblies/` or `<version>/Assemblies/` folders: the SDK
     builds those. Keep your `LoadFolders.xml`: `sync` keeps its extra entries for listed
     versions (see [LoadFolders.xml](versions.md#loadfoldersxml)).
   - **Keep `About/PublishedFileId.txt`** if the mod is on the Workshop, so `publish`
     updates the existing item instead of requiring a new one.

5. **Port project settings** from the old `.csproj` into `src/MyMod.csproj`: package
   references (Harmony, …), references to other mods' assemblies, and anything else the
   code needs. Leave out the target framework, output paths, and references to the game's
   assemblies; the SDK sets those per game version.

6. **Trim `versions.json`** to the game versions the mod supports, and make sure
   `defaultVersion` is one of them.

7. **Pin, set up, regenerate, and verify**:

   ```powershell
   rim-mod-tool update
   rim-mod-tool setup
   rim-mod-tool sync
   rim-mod-tool verify
   ```

**Keeping the git history.** A copied folder starts without history. To keep the old
repository's history, prepare the folder as above, then in the old repository delete
every tracked file except `.git/`, copy the prepared folder's contents in, and commit.
Git shows moved files as renames, so `git log --follow` still finds their history.

## Full migration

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
   See [Version definitions](versions.md).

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

## What gets regenerated

`rim-mod-tool sync` rewrites these; do not hand-edit them after migration. Change
`versions.json` (or the README) and run `sync` instead.

- `Generated/Versions.g.props`
- `Generated/VersionSelection.g.props`
- `Assets/LoadFolders.xml`
- `Assets/About/About.xml` `supportedVersions`, and `url` from the git upstream remote (or `origin`)
- `Assets/About/About.xml` `description`, only when the README has DESCRIPTION markers
  (see [Workshop description from the README](workshop-description.md))
- solution configurations
- the README version table, only when the VERSIONS markers exist

## Common migration issues

- A root-level `.csproj` is not discovered; it must be under `src/`.
- `LoadFolders.xml` elements for versions missing from `versions.json` are dropped;
  extra entries for listed versions are kept.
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
