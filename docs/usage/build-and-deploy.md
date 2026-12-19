# Build output and deployment

A build packages the mod into `build/<ModName>/`, the folder RimWorld loads:

- the root mirrors `Assets/`: changed files are copied, and files deleted from
  `Assets/` are removed;
- `<version>/Assemblies/` mirrors the built version's output;
- the output of other game versions is never touched, so building only 1.7 keeps
  the last 1.6 build in place. `build/<ModName>/` always holds every version built so far.

Only changed files are copied, so a build with no changes leaves the folder untouched.
`build-info.json` records the compile time of the assembly, not the time of the build.

## Deploying to the game

Every build, from the CLI or an IDE, then mirrors the packaged mod into
`<GameDir>/Mods/<ModName>/` the same way when a `GameDir` is known for the version.
Without one, deploying is skipped silently. Opt out with `<Deploy>false</Deploy>`,
`-p:Deploy=false`, or `rim-mod-tool build --no-deploy`.

The SDK refuses to deploy, or to clean with `CleanDeployedMod=true`, when that folder
contains or is inside the mod source, contains the build output, or holds a `.git`
folder or `versions.json`. Deploying would otherwise delete a repository cloned into the
game's Mods folder.

## Packaging

`rim-mod-tool package` writes `build/<ModName>.zip` from `build/<ModName>/` by default.
It fails if a non-experimental version was not built, or was built in Debug; `--build`
builds every version in Release first.
