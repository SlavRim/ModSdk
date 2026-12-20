# Command reference (`rim-mod-tool`)

Install the packaged tool from nuget.org:

```powershell
dotnet tool install -g SlavRim.ModTool
```

Commands (run `rim-mod-tool <command> --help` for details; `--root MOD_FOLDER` works
with every command):

```text
sync [--check] [--force]
ignore WORKFLOW... [--remove|-r]
update [--check] [--no-restore] [--package-version VERSION] [--dotnet PATH]
add-version --version 1.8 --ref-package 1.8.5033 [--target-framework TFM] [--executable FILE]
            [--managed-subdir PATH] [--local-refs-supported] [--experimental] [--make-default]
setup [--force] [--game-dir PATH]... [--no-restore] [--dotnet PATH]
build [--version 1.6,1.7] [-c Debug|Release] [--no-deploy] [--refs Auto|Local|NuGet] [--dotnet PATH]
dev [--version 1.7] [-c Debug|Release] [--no-deploy] [--no-launch] [--no-tail] [--refs Auto|Local|NuGet]
    [--no-quicktest] [--kill-running] [--dotnet PATH] [-- GAME_ARGUMENTS...]
verify [--version 1.7] [-c Release|Debug] [--no-build] [--no-deploy] [--allow-experimental] [--refs Auto|Local|NuGet] [--dotnet PATH]
matrix [--github-output]
package [--build] [--artifacts PATH] [--output FILE] [--allow-missing] [--allow-experimental] [--dotnet PATH]
publish [--change-note TEXT | --change-note-file FILE] [--create] [--sync-metadata]
        [--sync-preview] [--visibility Public|FriendsOnly|Private|Unlisted] [--no-build] [--no-verify] [--dry-run]
        [--force] [--allow-experimental] [--dotnet PATH]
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

Unknown options are errors. Set `RIM_MOD_TOOL_DEBUG=1` to print stack traces with errors.

More detail per topic:

- `sync`, `add-version`: [Version definitions](versions.md)
- `build`, `package`: [Build output and deployment](build-and-deploy.md)
- `publish`: [Publishing to the Steam Workshop](publishing.md)
- `setup`, `update`: [Getting started](getting-started.md), [Migration](migration.md)

To run the tool from source while working on the SDK, see
[Developing the SDK](../maintenance/development.md#build-and-test).
