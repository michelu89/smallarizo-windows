# Contributing to Smallarizo for Windows

Thank you for your interest! Bug reports, ideas and pull requests are welcome.

## Before you start

- Open an issue first for larger changes, so we can agree on the direction.
- Keep the fixed rules of the project: fully offline, no network code or telemetry, only the `runFullTrust` package capability, permissive third-party licences only, originals are never changed, and no comments in the code – names should speak for themselves.
- Run `dotnet test Smallarizo.slnx` and the self test of a published build before opening a pull request. Compression results must stay unchanged unless your change is about compression on purpose.
- Format with `dotnet format Smallarizo.slnx`; the rules are in `.editorconfig`.
- UI texts are written in English (source language) with a German translation. Windows-only texts go into `tools/strings.windows.json`; the `.resw` files are generated from it.

## License of contributions

By submitting a contribution (code, documentation, images or other material), you confirm that you wrote it yourself or have the right to submit it, and you agree that:

1. your contribution is licensed under the GNU General Public License v3.0 (GPL-3.0), like the rest of the project, and
2. you grant the project owner a perpetual, worldwide, non-exclusive, royalty-free, irrevocable right to use, modify, sublicense and distribute your contribution under other license terms as well, including commercial licenses, and to transfer this right together with the project.
