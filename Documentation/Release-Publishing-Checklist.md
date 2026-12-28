# 2.0.0 publishing checklist (maintainer)

Keep the final v2.0.0 source, documentation, installer and checksum in sync. Use [GitHub release notes](GitHub-Release-Notes-2.0.0.md) for the release-description text (copy the Markdown directly; the main heading matches the suggested release title). The [illustrated release notes](Release-2.0.0.md) stay in the repository.

## Merge the documentation package

1. Preserve the existing v1.x documentation, changelog, source and screenshots in the existing tagged version/archival branch or a separate archive before replacing current files. GitHub history and older releases remain available. The package does not include or modify a v1 archive.
2. Extract the supplied Markdown overlay into the solution/repository root. Replace corresponding 2.x documents with the new versions. Keep existing source, license, and historical milestone documents.
3. Copy the 55 screenshots from your existing `Screenshots.zip` into `Documentation/Screenshots/` (not a nested Screenshots/Screenshots directory). Do not rename them. TCE-16 (optional About), TCE-24 (redundant) and Setup-12 (not an implemented prompt) are intentionally omitted.
4. Preview the README, both user guides and installation guide in GitHub; check image paths and links, and inspect screenshots for any sensitive folder names or other personal information you do not intend to publish.
5. Review the deployed `Installer/THIRD-PARTY-NOTICES.txt`. The consolidated source copy still had a "private beta" sentence; if your working copy still has it, update that wording while completing the exact component notice review. Because the notice is included in the installer, any such change requires rebuilding the installer and checksum.

## Publish only the final tested build

- Confirm final Release build includes the destination page and optional session association/command-line loading fixes, and that TCE opens a valid `.tce` session by double-click.
- Complete the [release acceptance checklist](Release-2.0.0-Acceptance.md) and review the exact third-party components, required notice/source materials and clean-machine setup. Do not treat screenshots as proof of the full audit.
- Generate the production installer and checksum using [the build instructions](../BUILD.md), verify SHA-256 after copying and keep the matching pair together.
- Commit the current source, Markdown and 55 PNG files. Do not commit private media, user data, build caches, temporary staging or personal logs.
- Create the v2.0.0 GitHub release using a tag on that commit. Suggested title: **TrailCam Suite 2.0.0 — Complete C# / WPF Rewrite**. Paste the [GitHub release notes](GitHub-Release-Notes-2.0.0.md), attach the final online installer and its `.sha256.txt`, and optionally the verified offline pair if you intend to distribute it.
- Verify the GitHub release assets and preview the documentation as a reader. Keep the existing 1.x release assets available if desired.
