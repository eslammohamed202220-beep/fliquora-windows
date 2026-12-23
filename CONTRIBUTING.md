# Contributing

Contributions of every size are welcome: bug reports, documentation, translations, tests and code. You can write issues in English or Arabic.

## Set up

You need Windows 10/11 x64 and the .NET 10 SDK.

```powershell
dotnet restore Fliquora.slnx
dotnet build Fliquora.slnx -c Release
./Installer/Prepare-Media.ps1
$env:FLIQUORA_MEDIA_TOOLS = "$PWD\tools"
$env:FLIQUORA_DESKTOP_EXE = "$PWD\bin\Release\net10.0-windows\Fliquora.exe"
dotnet test test/Fliquora.Tests/Fliquora.Tests.csproj -c Release --no-build
```

`Prepare-Media.ps1` downloads FFmpeg for the video and audio tests. The two variables tell the tests where FFmpeg and the built app are. Microsoft Office tests skip when Office is absent. See [test/README.md](test/README.md).

Start the desktop project with `--preview` to review the UI without global drag shortcuts.

## Ground rules

- **Stay offline.** File processing must never upload user data.
- **Protect originals.** They must survive failure, cancellation and retries. Publish results through the staging helpers and never overwrite an existing file.
- **Test real output.** Conversion changes need assertions on the decoded result, not only on file existence.
- **Check the UI** in dark and light themes, with keyboard focus, long file names, errors and small screens. For shell changes, see the [Windows test matrix](docs/WINDOWS-TEST-MATRIX.md).
- **Use synthetic files only.** Never commit personal documents, local paths, secrets or full crash logs.
- **Keep licenses.** Add the license of any new third-party code or binary to `Notices`.

## Pull requests

Describe the change a user will notice, the checks you ran and any remaining limits. For a large change, open an issue first so we can agree on the approach. By contributing, you agree that your work is released under the [MIT License](LICENSE).
