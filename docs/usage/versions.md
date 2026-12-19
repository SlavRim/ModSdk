# Version definitions

`versions.json` is the single source of truth for a mod:

- `defaultVersion`
- one entry per supported game version with `targetFramework`, `refPackage`,
  `executable`, `managedSubdir`, `localRefsSupported`, and `experimental`.

Add a version with `rim-mod-tool add-version` (see the [command reference](cli.md)).

## Generated files

`rim-mod-tool sync` generates:

- `Generated/Versions.g.props`
- `Generated/VersionSelection.g.props`
- the solution's configurations (for example `ExampleMod.slnx`)
- `Assets/LoadFolders.xml`
- `Assets/About/About.xml` `supportedVersions` and `packageId` (and `description` from
  the README's [DESCRIPTION section](workshop-description.md))
- the version table in the mod README

Optional inputs are updated only when present: `README.md` (when it contains the
`VERSIONS` markers), `Assets/About/About.xml` (its description only when the README
contains the `DESCRIPTION` markers), and the solution file. A solution is
not required to use the tool.

`sync --check` changes nothing and exits with 1 when any of these files is out of date;
use it in CI.

## Conditional compilation symbols

Each version defines `RW_<major>_<minor>` (for example `RW_1_7`) and
`RW_<v>_OR_GREATER` for 1.3 and every listed version up to it, so a newly added
`1.8` gets `RW_1_8_OR_GREATER` without an SDK update.
