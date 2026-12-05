# SideGrip-X

SideGrip for Mac rebuilt for Windows and Linux, in C# with .NET 10 and Avalonia 12. Read `HANDOVER.md` first.

## Rules

- Keep it matching SideGrip for Mac (`~/Documents/SideGrip`): the same pages, functions, action IDs and settings format.
- Never reuse or renumber an action ID in `Actions.cs`. They're saved in people's settings, on every system.
- New optional functions start off, with their own switch on the Functions page.
- Test with `. ./env.sh && dotnet test tests`. Check the window with `SGX_SHOTS=$PWD/shots`.
- Never commit or upload anything from SideGrip's `evoluent-originals/`, or code decompiled from Evoluent's software.
- Downloads go on the GitHub Releases page, built by the workflow from a `v*` tag, not in Git.
- Commit as `Amar Rassam <88061124+AmarNL@users.noreply.github.com>`. Don't add AI co-author or "Generated with" lines to commits or pull requests.
- Pushing to GitHub and publishing releases need Amar's OK first.
