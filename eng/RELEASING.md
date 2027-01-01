# Automatic releases

Each push builds its resulting tip once. `main` publishes stable updates on GitHub and Nexus. `dev` publishes GitHub beta prereleases for testers. Merging multiple `dev` commits into `main` builds only the resulting main tip. Other branches do not publish. The version comes from `Version.props`. The full tip commit message supplies the GitHub release notes and the stable Nexus changelog, except for the manually entered 1.2.0.0 changelog. The short Nexus file description is separate in `.github/workflows/release.yml`. Write a combined changelog in the merge commit message when releasing several changes together.

The installed `.githooks/post-commit` and `post-merge` automatically push `main` and `dev` to `origin`. New clones need `git config core.hooksPath .githooks` once. They never force-push or merge branches. If a network error prevents a push, the local commit remains saved; retry with `git push origin main` or `git push origin dev`.

## Tester betas

Dev builds use unique tags such as `1.1.0.1-beta.0123456789ab`, combining the numeric app version with the first twelve source-commit characters. Each beta has its own permanent GitHub release page and ZIP link to share with a tester. It is marked as a prerelease and never marked latest. Betas do not upload to Nexus or change the stable update channel; MFE's existing update checker reads stable releases only. The app's assembly version stays numeric so a later stable version can still be compared normally.

## Pipeline

`.github/workflows/release.yml` runs on a GitHub-hosted Windows runner with the SDK in `global.json`. Both stable and beta ZIPs contain only `MorphFaceEditor.exe` at the root. The [README and guides](../README.md#documentation) stay on GitHub. Users still need the .NET 10 Desktop Runtime for Windows x64.

Release publishing bundles the managed libraries and runtime configuration into the EXE. .NET extracts `TexConverter.dll` and `CompressionWrappers.dll` into its per-user cache at launch. Ordinary development builds keep their existing output layout.

`Build-Release.ps1` checks the SDK's bundle inputs for pinned dependencies, assembly versions, allowed resources and the desktop runtime requirement. It rejects native Debug runtime imports, development tools, game packages, PDBs and the build licence. `New-ReleaseArchive.ps1` rejects extra publish files and verifies the archived EXE against the published file by SHA-256. The workflow retains the ZIP, checksum and source manifest separately.

The GitHub release starts as a draft. Nexus receives the same ZIP with the main file category, archives the previous version and updates the mod version. After Nexus succeeds, GitHub publishes the release and marks it latest. Release runs queue rather than cancel an active upload. Old version numbers are rejected to prevent accidental downgrades. Give every resulting main commit a new four-part version. Stable GitHub tags use the bare version, such as `1.1.0.1`, so Mod Manager can parse them. ZIP names keep the existing `MorphFaceEditor-v` prefix.

Nexus uses the official [`Nexus-Mods/upload-action`](https://github.com/Nexus-Mods/upload-action), pinned to a reviewed commit, with repository secret `NEXUSMODS_API_KEY`. The desktop uploader is not needed on the runner. Target IDs are file `8326725`, mod `15942918606229` (MFE page `3477`); short file ID `b0WPonGD8` is a web identifier, not an action input. Upload keys must never be placed in source files or commit messages.

Use **Actions → Release MFE → Run workflow → Build and verify the package without publishing** on `main` or `dev` to test a clean hosted build. This is enabled by default for manual runs. To retry publication after a fix, rerun the failed job or manually run on the intended branch with that option unchecked. Completed uploads are detected and skipped.

For local packaging validation only:

```powershell
pwsh -File eng/Build-Release.ps1 -AllowDirty -OutputDirectory artifacts/local-release-check
```

Add `-Channel Beta` to validate beta packaging. Dirty validation packages are marked in their manifest and cannot be published. Choose a fresh output directory for another run. Packaging validation does not launch the editor or run the QA harness. A dev beta can be committed and shared to obtain tester confirmation; Audemus's hands-on QA remains before merging a stable public update.

## Interrupted Nexus uploads

An upload attempt is recorded in an HTML comment on the GitHub draft before contacting Nexus. If Nexus fails, reruns stop rather than guess whether a version was created and upload it twice. Inspect the run log and Nexus file versions first:

- If no version was created, remove only `<!-- mfe-nexus:started -->` from the draft notes and rerun.
- If both the file version and changelog were published, append `<!-- mfe-nexus:complete:VERSION_ID -->` using the returned numeric Nexus version ID, then rerun. The original GitHub assets are retained and only the draft publication resumes.
- If the file uploaded but its changelog failed, finish that changelog on Nexus before marking the upload complete.

Keep `<!-- mfe-source:COMMIT_SHA -->` intact. A release or tag attached to other code is never overwritten. A GitHub failure after successful Nexus publication can be retried without repeating the Nexus upload.
