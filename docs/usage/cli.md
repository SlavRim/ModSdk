# Command reference (`rim-mod-tool`)

Install the packaged tool from nuget.org:

```powershell
dotnet tool install -g SlavRim.ModTool
```

Commands (run `rim-mod-tool <command> --help` for details; `--root MOD_FOLDER` works
with every command):

```text
sync [--check] [--force]
ignore FILE... [--remove|-r]
include FILE...
pull-description [--id ID | --from-file FILE] [--print]
update [--check] [--no-restore] [--package-version VERSION] [-g|--global] [--dotnet PATH]
add-version --version 1.8 --ref-package 1.8.5033 [--harmony VERSION] [--target-framework TFM] [--executable FILE]
            [--managed-subdir PATH] [--local-refs-supported] [--experimental] [--make-default]
setup [--force] [--game-dir PATH]... [--no-restore] [--dotnet PATH]
build [--version 1.6,1.7] [-c Debug|Release] [--no-deploy] [--refs Auto|Local|NuGet] [--dotnet PATH]
dev [--version 1.7] [-c Debug|Release] [--no-deploy] [--no-launch] [--no-tail] [--refs Auto|Local|NuGet]
    [--no-quicktest] [--kill-running] [--dotnet PATH] [-- GAME_ARGUMENTS...]
verify [--version 1.7] [-c Release|Debug] [--no-build] [--no-deploy] [--allow-experimental] [--refs Auto|Local|NuGet] [--dotnet PATH]
matrix [--github-output]
package [--build] [--artifacts PATH] [--output FILE] [--allow-missing] [--allow-experimental] [--dotnet PATH]
publish [--change-note TEXT | --change-note-file FILE] [--create] [--sync-metadata]
        [--sync-preview] [--sync] [--only-sync] [--visibility Public|FriendsOnly|Private|Unlisted] [--no-build] [--no-verify] [--dry-run]
        [--force] [--allow-experimental] [--dotnet PATH]
version X.Y.Z|major|minor|patch [--remote NAME] [--no-push] [--yes|-y] [--no-verify] [--allow-experimental] [--dotnet PATH]
        [--publish [--change-note TEXT|--change-note-file FILE] [--create] [--sync-metadata] [--sync-preview] [--visibility ...]]
```

Defaults: `build` and `dev` use Debug, `verify` uses Release. `verify` builds exactly
like `build`, so it also deploys to the game when a `GameDir` is known; pass `--no-deploy`
to skip that. `--refs Auto` compiles
against the local game when its install is known, matches the version, and
`versions.json` allows it; otherwise against NuGet reference assemblies. `publish` and
`package --build` always build Release with NuGet references.

`verify` also compares translations: for each game version it gathers the `Keyed` keys of
every language from the `Languages/` folders that version loads (per `LoadFolders.xml`) and
prints a `WARN` line for keys missing from a language or not present in English, for
duplicate keys, and for languages with no `Keyed` files. These are warnings only; they do
not fail `verify` or `publish`.

`version` releases a mod version: it fetches the remote's tags, checks that the version is
above the latest `vX.Y.Z` tag, tags the current commit and pushes the tag. `major`,
`minor` and `patch` add one to that part of the latest tag (`1.4.7` becomes `2.0.0`,
`1.5.0` or `1.4.8`; without tags they start from `0.0.0`). The remote is the one the
current branch tracks, else `origin`. Before tagging it verifies the mod as `publish` does:
the generated files must be in sync (`sync --check`) and every game version must build in
Release with NuGet references and pass `verify` (`--allow-experimental` lets experimental
versions fail). If verification fails nothing is tagged; `--no-verify` skips it. When
pushing, it first checks that the remote accepts the tag, so a missing permission fails
before the build. Nothing is tagged until its questions are answered:
after warning about uncommitted changes, if no branch of the remote has the commit it
offers to push the current branch first (to the branch it tracks there, else the same
name). Declining that, or uncommitted changes alone, asks whether to push the tag anyway.
`--yes` answers yes to every question; without a terminal it refuses unless given. If the push fails the tag is deleted again, so the
command can be rerun. `--no-push` only creates the tag locally.

`version` verifies with `-p:ModVersion=X.Y.Z`, so the build it checks already carries the
release version. Once every check has passed and the tag is pushed, when the mod has a
Workshop item (or `--create` is given) and the working tree is clean, it asks whether to
publish the new version; `--publish` publishes without asking. `--yes` does not answer that question and nothing is asked
without a terminal, so those publish only with `--publish`. A mod that was never published
has no `About/PublishedFileId.txt` and is not asked about: publish it once by hand first
(`publish --create`), or pass `--create` to `version`. Publishing uploads that build once the tag is pushed, without
building or verifying again (with `--no-verify`, it builds the tagged commit first). Since
that build is of the working tree, `--publish` refuses uncommitted changes. It takes `publish`'s Workshop options (`--change-note`, `--change-note-file`,
`--create`, `--sync-metadata`, `--sync-preview`, `--visibility`), and right before
uploading asks, as `publish --sync` does, whether to sync the title, description and
preview (not without a terminal; `--yes` answers yes to all three). The options are errors when it
neither publishes with `--publish` nor asks. Those inputs (generated files, About.xml limits, the Workshop item id or
`--create`) are checked before anything is tagged with `--publish`, and after a yes to the
question otherwise, when the tag is already pushed. If they or the upload fail then, the tag
stays pushed; fix the problem and run `publish` from the tagged commit. `--publish` cannot
be combined with `--no-push`.

Unknown options are errors. Set `RIM_MOD_TOOL_DEBUG=1` to print stack traces with errors.

More detail per topic:

- `sync`, `add-version`: [Version definitions](versions.md)
- `build`, `package`, `version`: [Build output and deployment](build-and-deploy.md)
- `publish`: [Publishing to the Steam Workshop](publishing.md)
- `setup`, `update`: [Getting started](getting-started.md), [Migration](migration.md)

To run the tool from source while working on the SDK, see
[Developing the SDK](../maintenance/development.md#build-and-test).
