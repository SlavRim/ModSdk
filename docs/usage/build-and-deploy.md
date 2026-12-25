# Build output and deployment

A build packages the mod into `build/<ModName>/`, the folder RimWorld loads:

- the root mirrors `Assets/`: changed files are copied, and files deleted from
  `Assets/` are removed;
- `<version>/Assemblies/` mirrors the built version's output;
- the output of other game versions is never touched, so building only 1.7 keeps
  the last 1.6 build in place. `build/<ModName>/` always holds every version built so far.

Only changed files are copied, so a build with no changes leaves the folder untouched.
`build-info.json` records the mod version, game version, target framework, configuration,
git commit, and the compile time of the assembly (not the time of the build).

## Mod version

The mod version is never written in the project: it comes from git tags. A build takes the
nearest `vX.Y.Z` tag in the history of the commit being built:

| Commit being built | Mod version |
|---|---|
| The commit tagged `v1.2.0` | `1.2.0` |
| N commits after it | `1.2.1-dev.N` |
| No `vX.Y.Z` tag in its history, or no git checkout | `0.0.0-dev` |

To release, tag the commit and push the tag:

```powershell
rim-mod-tool version 1.2.0   # or: rim-mod-tool version patch|minor|major
```

It refuses a version that is not above the latest `vX.Y.Z` tag (the remote's tags
included), and `patch`, `minor` or `major` bump that tag. Before tagging it runs the
same checks as `publish` (generated files in sync, every version built in Release and
verified) and tags nothing if they fail; `--no-verify` skips them. Once the tag is pushed,
when the mod has a Workshop item, it asks whether to upload the tagged build to the Steam
Workshop; `--publish` uploads it without asking. A mod with no Workshop item
yet is not asked: publish it once by hand first (`rim-mod-tool publish --create`), or pass
`--create` (see [Publishing](publishing.md)). If the working tree has
uncommitted changes it warns; if the commit is not on any branch of the remote yet, it
offers to push the current branch first. Either way it asks before tagging (`--yes`
answers yes). The equivalent by hand:

```powershell
git tag v1.2.0
git push origin v1.2.0
```

Pass `-p:ModVersion=1.2.3` to set the version explicitly. Uncommitted changes are not
considered: a build of the tagged commit with local edits is still `1.2.0`.

The version is used for:

- `AssemblyVersion` and `AssemblyFileVersion` (`1.2.1.0`, without the pre-release part) and
  `AssemblyInformationalVersion` (`1.2.1-dev.3+<full commit hash>`);
- the `AssemblyMetadata` attribute `<AssemblyName>.Version`, read at runtime like the other
  build metadata by `BuildMetadata.Version` (see [Build metadata](#build-metadata));
- `"version"` in `build-info.json`.

CI needs the full history and tags, or every build is `0.0.0-dev`: check out with
`actions/checkout`'s `fetch-depth: 0`.

## Build metadata

Every build embeds `AssemblyMetadata` attributes named `<AssemblyName>.<Key>` and generates a
static `BuildMetadata` class in the project's `RootNamespace` that reads them:

| Member | Value |
|---|---|
| `ModName` | `<ModName>` |
| `PackageId` | `<PackageId>`, or `packageId` in `About/About.xml` when the project sets none |
| `Version` | the [mod version](#mod-version) |
| `GameVersion`, `TargetFramework`, `Configuration` | what the build targets |
| `Commit` | the short commit hash |
| `Summary` | `1.2.1-dev.3, target 1.7 (net10.0), 1.7_DEBUG, commit 846d66f` |

```csharp
Log.Message($"[{BuildMetadata.ModName}] {BuildMetadata.Summary}");
var harmony = new Harmony(BuildMetadata.PackageId);
```

The class is `partial`, so a mod can add members to it (`partial class BuildMetadata` in the
`RootNamespace`, in any file). A source generator in the SDK adds it, so the IDE knows it too. A project that declares a
`BuildMetadata` type of its own, in any file and namespace, keeps that one and gets no
generated class, so mods that copied ExampleMod's `src/BuildMetadata.cs` build as before;
delete it to switch to the generated one. The exception is a `partial class BuildMetadata` in
the `RootNamespace`, which extends the generated class. The generator reads the code as the
compiler parses it: comments, strings, code in inactive `#if` blocks and nested types do not
count. Set `<GenerateBuildMetadataClass>false</GenerateBuildMetadataClass>` to leave the class
out without adding a file; the attributes are embedded, and the SDK's
[code analyzers](code-analysis.md) run, either way.

## Deploying to the game

Every build, from the CLI or an IDE, then mirrors the packaged mod into
`<GameDir>/Mods/<ModName>/` the same way when a `GameDir` is known for the version.
Without one, or when that folder does not exist, deploying is skipped silently. Opt out
with `<Deploy>false</Deploy>`, `-p:Deploy=false`, or `rim-mod-tool build --no-deploy`.

`GameDir` comes from `-p:GameDir`, then `LocalPaths.props` (one `GameDir` per game version),
then the `GAME_DIR` environment variable, then Steam auto-detection. `GAME_DIR` names a
single install, so it only fits the version installed there: building another version
still compiles, but does not deploy into it, and prints `GameDir '...' is game 1.7..., not 1.6;
skipping deploy of the 1.6 build` (the build does not fail). That version's output stays in
`build/<ModName>/` and is included in the next deploy of a matching version. Put a `GameDir` per
installed version in `LocalPaths.props` (`rim-mod-tool setup` writes it) to deploy every version.

### Windows paths on Linux

A Windows `GameDir` (`E:\dev\RimWorld`, from a shared `LocalPaths.props`, `GAME_DIR` or `-p:GameDir`) is converted when building on Linux or macOS, so WSL and sandbox builds deploy to the same game. `E:\dev\RimWorld` becomes `/e/dev/RimWorld` when `/e` exists, otherwise `/mnt/e/dev/RimWorld`. Set `WindowsDriveMount` (for example `/mnt/`) to force a mount root. `rim-mod-tool` applies the same conversion. Every build with a converted path prints a line such as `GameDir 'E:/dev/RimWorld/' is a Windows path; using '/e/dev/RimWorld/' (drive mount '/', exists: True)`; the mount root is also available as the `GameDirDriveMount` property (`/` or `/mnt/`).

The SDK refuses to deploy, or to clean with `CleanDeployedMod=true`, when that folder
contains or is inside the mod source, contains the build output, or holds a `.git`
folder or `versions.json`. Deploying would otherwise delete a repository cloned into the
game's Mods folder.

## Packaging

`rim-mod-tool package` writes `build/<ModName>.zip` from `build/<ModName>/` by default.
It fails if a non-experimental version was not built, or was built in Debug; `--build`
builds every version in Release first.
