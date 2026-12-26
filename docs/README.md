# Documentation

## Usage

For mod authors using the SDK in a mod.

- [Getting started](usage/getting-started.md) — pin the SDK, set up the project, install the CLI, first build
- [Migrating an existing mod](usage/migration.md) — quick path, starting from ExampleMod, full in-place migration
- [Version definitions](usage/versions.md) — `versions.json`, generated files, `RW_*` symbols
- [MSBuild properties](usage/properties.md) — every property the SDK reads or sets: project settings, layout, game install, deployment
- [Build output and deployment](usage/build-and-deploy.md) — `build/<ModName>/`, mod version from git tags, deploying to the game, zip packages
- [Code analysis](usage/code-analysis.md) — the SDK's analyzer warnings (`SRSDK001` translation key literals) and how to turn them off
- [Publishing to the Steam Workshop](usage/publishing.md) — `rim-mod-tool publish`
- [Workshop description from the README](usage/workshop-description.md) — Markdown to Steam BBCode and in-game text: what is supported and what is not
- [Command reference](usage/cli.md) — every `rim-mod-tool` command and option

## Maintenance

For contributors working on the SDK, the tool, and their releases.

- [Developing the SDK](maintenance/development.md) — clone, build and test, ExampleMod, local package feed, CI
- [Releasing](maintenance/release.md) — publishing a version with `rim-sdk-tool publish`, release requirements
