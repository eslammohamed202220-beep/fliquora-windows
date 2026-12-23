# Tests

Run from the project root:

```powershell
dotnet test Fliquora.slnx -c Release
./test/Release.Tests.ps1
./test/InstallCommand.Compatibility.ps1
```

Conversion tests create temporary synthetic fixtures and verify real output, cancellation, original preservation and clear failures. Desktop checks open real WPF views and submit jobs only to Microsoft Print to PDF. Physical printing is not automated. Office-dependent tests report skips when the required Microsoft application is unavailable.

Set FLIQUORA_MEDIA_TOOLS to the local tools directory and FLIQUORA_DESKTOP_EXE to the compiled app when exercising media/Office workflows. FLIQUORA_UI_QA_DIR and FLIQUORA_QA_DIR optionally retain synthetic screenshots/documents. Never upload personal files or unredacted logs.

Source files are small. The large folders are generated bin/obj outputs; they are ignored by Git and are unnecessary for keeping the test source. Rebuilding restores them when needed.
