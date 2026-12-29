# Changelog fragments

Each pull request adds **one fragment file** to this folder instead of editing `CHANGELOG.md` directly. Parallel pull requests then never touch the same lines of `CHANGELOG.md`, so they do not conflict there.

## Adding a fragment

- Name the file `<issue-or-PR#>-short-slug.md`, for example `42-add-replay-speed.md`. Use the issue number when there is one, otherwise the pull request number.
- Write the changelog bullet or bullets the pull request would have added under `## Unreleased` (start with `* `).
- Do not edit `CHANGELOG.md` in a feature or fix pull request.

## Folding at release time

On a `release/X.Y.Z` branch, bump `bundleVersion` in `Project/ProjectSettings/ProjectSettings.asset` and fold the fragments into `CHANGELOG.md`:

```bash
scripts/changelog-fold.sh X.Y.Z "Short summary of the release."
```

The script adds a `## vX.Y.Z (in release PR)` heading right below `## Unreleased`, lists the fragments (sorted by file name) followed by anything still under `## Unreleased`, and deletes the consumed fragment files. This `README.md` stays. When the release ships, replace `(in release PR)` with the release date.
