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
- the generated files are up to date (`rim-mod-tool sync`);
- the build is a release version: every game version was built from a commit tagged
  `vX.Y.Z` (see [Mod version](build-and-deploy.md#mod-version)). Untagged commits
  (`1.2.1-dev.3`, `0.0.0-dev`), builds that record no version, and game versions built at
  different versions are refused. `--force` publishes them anyway, with a warning.

The Workshop preview image is optional: `Assets/About/Preview.png`, or
`Assets/About/Preview.gif` for an animated one. RimWorld shows only `Preview.png` in its
mod list, so you can keep both; the GIF is then the one uploaded. The uploaded image
must be at most 1 MB. It is uploaded when the item is created, and on later updates
only with `--sync-preview`. Otherwise the item keeps its current preview.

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

To never touch the description of an existing item (for example a large, custom Steam
page), run `rim-mod-tool ignore description` (it creates an empty `description.ignore` file in the mod root). Publishing then
neither sends nor checks the description, even with `--sync-metadata` or `--sync`, which
still sync the title and tags. New items (`--create`) still get one. `rim-mod-tool ignore -r description` deletes it to
sync descriptions again.

`--sync` asks whether to sync the title and description and whether to replace the
preview image (only when there is one), instead of passing `--sync-metadata` and
`--sync-preview`. It asks once the build is verified and staged, right before the upload. 
The metadata and preview limits are still checked up front. 
An option already given is not asked about. New items always get both, 
so `--create` asks nothing. Without a terminal it refuses: pass the options instead.

```powershell
rim-mod-tool publish --sync --change-note "Fix a crash when loading saves"
```

## Updating only the Workshop page

`--only-sync` edits the page of an already published item, as editing it on Steam would,
without building, verifying or uploading the mod. It is not a new version: it sends no
change note, so nothing is added to the item's change log. It can change its title, description and tags (`--sync-metadata`), its preview
image (`--sync-preview`) and its visibility (`--visibility`). With neither
`--sync-metadata` nor `--sync-preview` it asks about each, as `--sync` does; with one of
them it does just that. It takes no change note and cannot be combined with `--create`,
and the build options (`--no-build`, `--no-verify`, `--force`) do not apply. `--dry-run`
prints what would be sent. It first reads the item from Steam and sends only what differs
(the preview counts as unchanged when its size matches); when nothing is chosen or
nothing differs, nothing is sent. If Steam stays at "preparing" for two minutes, it stops
with an error instead of waiting forever.

```powershell
rim-mod-tool publish --only-sync                  # asks what to sync
rim-mod-tool publish --only-sync --sync-preview   # only the preview image
rim-mod-tool publish --only-sync --visibility Public
```

To release and publish in one step, tag with `version`. It verifies (building at the new
version), tags and pushes. Then, once every check has passed and the tag is on the remote,
it asks whether to publish that version when the mod has a Workshop item
(`About/PublishedFileId.txt`, or `--create`); a yes uploads the verified build with the same
options. `--publish` publishes without asking, and checks the Workshop inputs before
anything is tagged; after a yes they are checked then, so a problem leaves the tag pushed
and you run `publish` from the tagged commit once it is fixed. The working tree must be
clean: with uncommitted changes `--publish` refuses to start, and the question is not
asked. `--yes` does not answer this question, and without a terminal nothing is asked, so
scripts publish only with `--publish`.

When `version` publishes, it always asks the `--sync` questions right before the upload,
so a release can update the Workshop page as well. `--sync-metadata` and `--sync-preview`
answer them up front; `--yes` answers yes to both, and without a terminal nothing is asked
and only those options decide.

A mod that has never been published has no `PublishedFileId.txt`, so `version` does not ask.
Publish it once by hand first (`rim-mod-tool publish --create`, which saves the new item's
id), or pass `--create` to `version` to create the item as part of the release (with
`--publish`, or answering the question it then asks). Commit the `PublishedFileId.txt` it
writes; from then on every `version` asks.

```powershell
rim-mod-tool version patch --publish --change-note "Fix a crash when loading saves"
```

The first release of a new mod, creating its Workshop item:

```powershell
rim-mod-tool version 1.0.0 --publish --create --change-note "First release"
```

## Description

The Workshop description is `About.xml`'s `<description>`, uploaded as written. To write
it in Markdown in `README.md` instead and have it converted to Steam BBCode, see
[Workshop description from the README](workshop-description.md).

## Dry runs and skipping steps

- `--dry-run` builds, verifies, and lists exactly what would be uploaded, including the
  full description text, without contacting Steam.
- `--no-build` uploads the existing release build.
- `--no-verify` skips the `verify` checks and only builds (unless `--no-build`).
- `--force` publishes a build that is not a release version.

## Steam libraries

The tool ships the Steamworks redistributable libraries (`steam_api64.dll`,
`libsteam_api.so`, `libsteam_api.dylib`) from the
[Steamworks.NET](https://github.com/rlabrecque/Steamworks.NET) standalone release.
They are downloaded when the tool is built and checked against a pinned SHA-256.
On Apple Silicon, run the tool with an x64 .NET runtime.
