# rim-sdk-tool

Maintainer tooling for this repository. Not for mods (that is `rim-mod-tool`). It is
published to nuget.org as `SlavRim.SdkTool` with every release. It works only inside a
clone of this repository, from any folder in it:

```
dotnet tool install -g SlavRim.SdkTool    # once; dotnet tool update -g SlavRim.SdkTool for a newer one
rim-sdk-tool <command>
```

To run the tool from source instead (when changing it), use `dotnet run`:

```
dotnet run --project tools/SlavRim.SdkTool -- <command>
```

| Command | What it does |
| --- | --- |
| `pack` | Pack the SDK and tool into `~/nuget-local` for testing in mods on this machine |
| `pack --release` | Build the packages to publish, checked like CI checks a release |
| `test` | Build the solution in Release and run all its tests, as CI does |
| `publish` | Check, build and validate a release, then push its `vX.Y.Z` tag |

Every command takes `--repo DIR` (default: the nearest folder with `ModSDK.slnx`) and
`--dotnet PATH`.

## pack

Packs `SlavRim.ModSdk` and `SlavRim.ModTool` into a local NuGet feed and makes every mod
on this machine that pins that version use them, with no `NuGet.config` or environment
changes in the mod.

```
rim-sdk-tool pack                   # latest vX.Y.Z tag's version, into ~/nuget-local
rim-sdk-tool pack --no-tool         # without installing the global tools
rim-sdk-tool pack --version 0.4.7   # an unpublished version
rim-sdk-tool pack --reset           # back to the published packages
```

It:

1. creates the feed folder (`--feed`, default `~/nuget-local`) and registers it in the
   user-level NuGet config if it is not there yet (`--source-name`, default `nuget-local`),
   or enables it if it is registered but disabled;
2. packs both packages into it, at the latest `vX.Y.Z` tag's version (the version mods
   pin) unless `--version` names another;
3. replaces that version in the global packages folder by restoring it from the local feed
   only: NuGet always prefers a cached package to any feed, so a copy restored from
   nuget.org earlier would otherwise still be used;
4. stops the build servers, so no MSBuild node keeps the old SDK loaded;
5. installs the packed tool as the global `rim-mod-tool`, unless `--no-tool`;
6. then packs this tool at the same version and, once `rim-sdk-tool` has exited,
   installs it (from a detached process, as the running executable cannot replace itself) as the global
   `rim-sdk-tool`, unless `--no-tool`.

Rerun it after every change. Until `--reset`, every mod on the machine pinned to that
version uses the local build. `--reset` also puts back the published global
`rim-mod-tool` of that version, if one is installed (`--no-tool` leaves it alone).

## pack --release

Builds the packages to publish (`-r` for short):

```
rim-sdk-tool pack --release                    # next patch version
rim-sdk-tool pack -r --version minor           # or major, or X.Y.Z
rim-sdk-tool pack -r --output D:\packages      # default artifacts/packages
```

The checks are the ones CI runs before a release, except the tests (`rim-sdk-tool test`,
which `publish` runs first): build the solution in Release,
pack `SlavRim.ModSdk`, `SlavRim.ModTool` and `SlavRim.SdkTool` at the release version
into `--output`, then build and verify every
game version of ExampleMod (a clean copy at the commit the submodule points at, pinned to
the new packages) including `sync --check`. The local feed is not used; the release
version is removed from the NuGet cache afterwards, so the published package replaces it.

## test

```
rim-sdk-tool test
```

Builds `ModSDK.slnx` in Release and runs all its tests.

## publish

```
rim-sdk-tool publish patch            # or minor, major, or X.Y.Z
rim-sdk-tool publish minor --dry-run  # everything but the tag
```

1. Fetches the remote's tags and resolves the version above the latest `vX.Y.Z` tag.
2. Refuses, before anything slow, when the working tree has uncommitted changes or you
   cannot push tags to the remote (checked with `git push --dry-run`; it needs write
   access to the repository).
3. Runs `test`, then `pack --release` at that version.
4. Tags `HEAD` and pushes the tag, which starts the release workflow. If the commit is on no
   branch of the remote, it offers to push the current branch first. If the push is
   rejected (a protected-tag rule, which a dry run cannot detect), the tag is deleted again.

`--dry-run` stops before the tag and reports step 2's problems as warnings. `--remote NAME`
picks the remote (default: the branch's remote, then `origin`); `--yes` answers every
question with yes. See [Releasing](../../docs/maintenance/release.md).
