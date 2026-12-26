# Releasing

Releases are tag-driven: pushing a `vX.Y.Z` tag runs the release workflow. Create and push
the tag with `rim-sdk-tool publish`, which validates the release first.

## 1. Prepare

Commit and push everything that goes into the release; `publish` refuses uncommitted
changes, because it validates the working tree but tags `HEAD`.

Move the rules in `src/SlavRim.ModSdk.Generators/AnalyzerReleases.Unshipped.md` to a
`## Release X.Y.Z` section of `AnalyzerReleases.Shipped.md` (Roslyn's
[analyzer release tracking](https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md)).

Do not touch ExampleMod's pins; they move after publication (see
[ExampleMod](development.md#examplemod)). If the release needs ExampleMod changes, have
the submodule point at its `sdk/X.Y.Z` branch.

## 2. Publish

```powershell
rim-sdk-tool publish patch      # or minor, major, or X.Y.Z
```

`rim-sdk-tool` is the [`SlavRim.SdkTool`](../../tools/SlavRim.SdkTool/README.md) global
tool (`dotnet tool install -g SlavRim.SdkTool`). To run it from source instead (when
changing it): `dotnet run --project tools/SlavRim.SdkTool -- publish patch`.

`publish`:

1. **Resolves the version.** `patch`, `minor` or `major` bumps the latest `vX.Y.Z` tag; an
   explicit `X.Y.Z` must be above it. The remote's tags are fetched first, so tags pushed
   from elsewhere count.
2. **Checks that you can publish**, before anything slow: no uncommitted changes, and push
   access to the remote (a `git push --dry-run` of the tag). Without write access to the
   repository it stops here; ask a maintainer to publish.
3. **Builds and validates the release packages** the way CI does: runs `rim-sdk-tool test` (builds the solution in
   Release and runs the tests), then packs `SlavRim.ModSdk`, `SlavRim.ModTool` and `SlavRim.SdkTool`
   at the release version into `artifacts/packages`, then builds and verifies every game version of
   ExampleMod (a clean copy at the commit the submodule points at) against those packages,
   including `sync --check`. The ExampleMod submodule is not changed, and the unpublished
   version is removed from the NuGet cache afterwards.
4. **Tags and pushes.** If the commit is not on any branch of the remote, it offers to push
   the current branch first. If the tag push is rejected (a protected-tag rule, for
   example, which the dry run cannot detect), the local tag is deleted again so you can
   simply rerun.

Step 3 is `rim-sdk-tool pack --release` at the release version, and leaves the packages in
`artifacts/packages`. To check a release without publishing it, run that alone, or add
`--dry-run` to `publish`, which also runs the checks of step 2 but reports uncommitted
changes and missing push access as warnings and tags nothing.

Other options: `--remote NAME` (default: the branch's remote, then `origin`), `--yes` to
answer every question with yes. `Version.props` is not involved: it only sets the version
CI packs for builds that are not tags.

## 3. What the tag does

Pushing the tag runs the full build, packs `SlavRim.ModSdk`, `SlavRim.ModTool` and
`SlavRim.SdkTool` using the tag version, publishes all three to nuget.org with Trusted Publishing,
creates the GitHub release, and notifies every repository the app is installed on. Those
whose `sdk-update` workflow is in `pr` or `merge` mode open (and, for `merge`, merge) the PR
that moves them to the new version.

NuGet versions are immutable. If a release is broken, publish a new version rather
than trying to replace the existing one.

## Requirements

- nuget.org Trusted Publishing policy for `SlavRim/ModSdk` and `build.yml`.
- GitHub Actions secret `NUGET_USER` containing the nuget.org profile name.
- A GitHub App with Contents, Pull requests and Workflows read/write (Workflows lets update
  PRs carry the latest `sdk-update.yml` and `build.yml`), installed on `SlavRim/ModSdk`,
  `SlavRim/ExampleMod`, and every mod that should update automatically (or on all
  repositories); its id in the Actions variable `SDK_BOT_APP_ID` and its private key in the
  secret `SDK_BOT_PRIVATE_KEY`, visible to all of those repositories.
- `SDK_UPDATE_CHECK=merge` as a repository variable of ExampleMod.
- The app as a bypass actor of each `merge`-mode repository's default-branch ruleset (or of
  "Require a pull request" in classic branch protection), so `sdk-update` can merge its own
  PR once CI passes without an approval. Auto-merge is not used: it ignores bypasses and
  would wait for an approval. The bypass must also allow force pushes (classic branch
  protection: list the app under "Allow force pushes"), so an update can replace the
  previous one instead of adding a commit.
