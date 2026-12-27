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

Run `rim-mod-tool --help` for the list and `rim-mod-tool <command> --help` for each
command's options. Unknown options are errors.

```text
sync            regenerate files derived from versions.json and the project
ignore          keep ExampleMod workflows (sdk-update, build), AGENTS.md or .editorconfig from being replaced by sync
include         add the ExampleMod workflows, AGENTS.md or .editorconfig a mod lacks, which sync then keeps current
pull-description  read the Steam Workshop description, convert it to Markdown and put it in README.md
add-version     add a game version to versions.json
update          pin the latest SlavRim.ModSdk and SlavRim.ModTool
setup           switch the project to the mod SDK; pin missing SDK/tool versions; detect RimWorld installs; write LocalPaths.props and launch profiles
build           build game versions into build/<ModName>/
dev             build, deploy, start the game, and stream Player.log
verify          build (and deploy, like build) and check the packaged output
matrix          print the versions as a GitHub Actions matrix
package         zip every built version into build/<ModName>.zip
publish         build, verify (unless --no-verify), and upload to the Steam Workshop
version         verify, then tag the current commit vX.Y.Z (or bump major/minor/patch) and push the tag; asks whether to publish it (--publish: without asking)
```

`rim-mod-tool` looks for the mod root by walking up to `versions.json`, so it can be run
from the mod root or any subdirectory.

`setup` switches the project to the mod SDK, replacing `Sdk="Microsoft.NET.Sdk"` with
`Sdk="SlavRim.ModSdk"` in `src/<Project>.csproj` (other SDKs are left alone with a warning). Where `global.json` has no `SlavRim.ModSdk` pin
or the local tool manifest has no `SlavRim.ModTool` pin, it adds one at the running tool's own
version (creating the files if needed) and runs `dotnet tool restore` unless `--no-restore`
is given. Existing pins are kept; use `update` to move them to the latest release.
It also writes `src/Properties/launchSettings.json` with profiles that run `dev`
for the installed game versions. The file is git-ignored local configuration.

`dev` builds the selected version's `_DEBUG` configuration by default (`-c Release`
for the release one) and deploys it to the install it launches. It refuses to run while the game is
already running (pass `--kill-running` to close it), starts the game with `-quicktest`
(`--no-quicktest` to skip it), passes arguments after `--` to the game, and streams the
new `Player.log`.

`publish` builds every version in release, verifies it, and uploads it to the mod's
Workshop item through the Steamworks API. It needs the Steam client running and logged
in to an account that owns RimWorld. The first run needs `--create`; it saves the new
item's id to `Assets/About/PublishedFileId.txt`. Later runs update that item. Use
`--dry-run` to see what would be uploaded, and `--no-verify` to skip the `verify` checks
and only build before publishing. It refuses a build that is not a release version (the
built commit has no `vX.Y.Z` tag) unless `--force` is passed. `--sync` asks, right
before the upload, whether to also update the item's title and description and its preview
image; `version` always asks this when it publishes. `--only-sync` updates
only those (and `--visibility`) on an already published item, without building or
uploading the mod; it asks what to sync unless `--sync-metadata` or `--sync-preview` says.

When `README.md` wraps part of itself in `<!-- DESCRIPTION:START -->` and
`<!-- DESCRIPTION:END -->`, that Markdown becomes the mod description: `sync` writes it to
`About.xml` as Unity rich text for the in-game mod list, and `publish` sends it to the
Workshop converted to Steam BBCode (with `--create` or `--sync-metadata`).

`update` queries NuGet for the latest stable `SlavRim.ModSdk` and `SlavRim.ModTool`
versions and updates `global.json` and the local tool manifest, creating them when
missing. It does not downgrade a pin that is already newer than the latest published
version.
After updating the pins, `update` runs `sync` (when `versions.json` exists); `--no-sync` skips it.

Use `update --check` in CI to fail when the pins are out of date.

`update --package-version X.Y.Z` pins exactly that version of both packages without
querying NuGet, even an unpublished one (to test against a local feed) or an older one.
With `--check`, it fails unless both pins equal it.

`update -g` also updates the global `rim-mod-tool`. When the global tool is the one running
the command, it cannot replace itself, so the update runs silently in a separate process
once the command exits.
