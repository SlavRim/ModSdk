# Publishing to the Steam Workshop

`rim-mod-tool publish` builds every game version in release, runs `verify`, and uploads
the result to the mod's Workshop item through the Steamworks API, the same way
RimWorld's in-game uploader does.

## Requirements

- the Steam client is running and logged in to an account that owns RimWorld;
- `Assets/About/About.xml` has a `<name>` (at most 128 characters);
- the description is at most 8000 characters: `About.xml`'s `<description>`, or the
  converted BBCode when `README.md` has a
  [description section](workshop-description.md);
- the generated files are up to date (`rim-mod-tool sync`).

`Assets/About/Preview.png` is optional. When present it must be at most 1 MB; it is
uploaded as the Workshop preview when the item is created, and on later updates only
with `--sync-preview`. Otherwise the item keeps its current preview.

## First publication

The first run creates the item and saves its id to
`Assets/About/PublishedFileId.txt`; commit that file. The new item is private
until you change it:

```powershell
rim-mod-tool publish --create --change-note "First release"
```

## Updates

Later publications update the item named in `PublishedFileId.txt`:

```powershell
rim-mod-tool publish --change-note "Fix a crash when loading saves"
rim-mod-tool publish --change-note-file CHANGELOG-latest.md
```

An update uploads the content and the tags (`Mod` plus every supported version, which
RimWorld's Workshop browser filters on). It keeps:

- the title and description edited on Steam, unless `--sync-metadata` is passed;
- the preview image, unless `--sync-preview` is passed;
- the visibility, unless `--visibility Public|FriendsOnly|Private|Unlisted` is passed.

## Description

The Workshop description is `About.xml`'s `<description>`, uploaded as written. To write
it in Markdown in `README.md` instead and have it converted to Steam BBCode, see
[Workshop description from the README](workshop-description.md).

## Dry runs and skipping steps

- `--dry-run` builds, verifies, and lists exactly what would be uploaded, including the
  full description text, without contacting Steam.
- `--no-build` uploads the existing release build.
- `--no-verify` skips the `verify` checks and only builds (unless `--no-build`).

## Steam libraries

The tool ships the Steamworks redistributable libraries (`steam_api64.dll`,
`libsteam_api.so`, `libsteam_api.dylib`) from the
[Steamworks.NET](https://github.com/rlabrecque/Steamworks.NET) standalone release.
They are downloaded when the tool is built and checked against a pinned SHA-256.
On Apple Silicon, run the tool with an x64 .NET runtime.
