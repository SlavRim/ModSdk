# Version definitions

`versions.json` is the single source of truth for a mod:

- `defaultVersion`
- one entry per supported game version with `targetFramework`, `refPackage`,
  `executable`, `managedSubdir`, `localRefsSupported`, `experimental`, and optionally
  `harmony`.

Add a version with `rim-mod-tool add-version` (see the [command reference](cli.md)).

## Harmony

`harmony` is the `Lib.Harmony` NuGet version for that game version, for
example `2.2.*` for 1.3 and 1.4, `2.3.*` for 1.5, `2.4.*` for 1.6 and `3.*-*` for 1.7.
A mod opts in with `<Harmony>true</Harmony>` in its project; the SDK then adds the
package reference for the version being built (compile-only, so `0Harmony.dll` is not
shipped).

A version without `harmony` uses the one of the lowest game version that states it, so a
newly added `1.8` gets `2.2.*` until you set it. `add-version --harmony` sets it, and
defaults to the newest existing version's.

`rim-mod-tool update` adds `harmony` to every version that lacks it: `2.2.*` for 1.3 and
1.4, `2.3.*` for 1.5, `2.4.*` for 1.6, `3.*-*` for 1.7, and for any other version the
value of the next lower one. With `--check` it reports them as out of date instead.

## Generated files

`rim-mod-tool sync` generates:

- `Generated/Versions.g.props`
- `Generated/VersionSelection.g.props`
- the solution's configurations (for example `ExampleMod.slnx`)
- `Assets/LoadFolders.xml`
- `Assets/About/About.xml` `supportedVersions`, `packageId`, `url` (the web URL of the
  git remote the current branch tracks, or `origin`; left alone when there is none), and
  `description` (from the README's [DESCRIPTION section](workshop-description.md))
- the version table in the mod README

Optional inputs are updated only when present: `README.md` (when it contains the
`VERSIONS` markers), `Assets/About/About.xml` (its description only when the README
contains the `DESCRIPTION` markers), and the solution file. A solution is
not required to use the tool.

`sync --check` changes nothing and exits with 1 when any of these files is out of date;
use it in CI.

## LoadFolders.xml

Each version in `LoadFolders.xml` always loads `/` and its own folder (`1.6`). Add
more folders, such as DLC or mod-compatibility folders, in either of two ways:

- **Declare them in `versions.json`** with a `loadFolders` list on the version.
  `ifModActive` and `ifModNotActive` take one packageId or a comma-separated list:

  ```json
  {
    "version": "1.6",
    "...": "...",
    "loadFolders": [
      { "path": "1.6/Odyssey", "ifModActive": "Ludeon.Rimworld.Odyssey" },
      { "path": "1.6/DroneFactory", "ifModActive": "vanillaquestsexpanded.dronefactory" }
    ]
  }
  ```

- **Edit `LoadFolders.xml` directly.** `sync` keeps every entry already listed under
  a version in `versions.json`, including its attributes, comments and order. It adds `/` and the
  version folder if they are missing, adds declared entries that are not there yet,
  and drops the elements for versions that are no longer listed.

Because `sync` keeps existing entries, removing a declared entry from `versions.json`
does not remove it from `LoadFolders.xml`. Delete it from both, or run `sync --force`,
which rebuilds `LoadFolders.xml` from `versions.json` alone and discards every entry
added by hand. `sync` stops with an error instead of overwriting a `LoadFolders.xml`
that is not valid XML; `sync --force` replaces it.

## Conditional compilation symbols

Each version defines `RW_<major>_<minor>` (for example `RW_1_7`) and
`RW_<v>_OR_GREATER` for 1.3 and every listed version up to it, so a newly added
`1.8` gets `RW_1_8_OR_GREATER` without an SDK update.
