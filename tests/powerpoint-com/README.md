# PowerPoint UI scenarios

Scripted checks of the installed COM add-in in real PowerPoint (Windows PowerShell 5.1, PowerPoint desktop).
Close PowerPoint, install the current build, then:

```powershell
.\tests\powerpoint-com\Invoke-IskScenarios.ps1 -List
.\tests\powerpoint-com\Invoke-IskScenarios.ps1 -Name explode-linkages
```

Screenshots go to `local-resources/powerpoint-tests/` (git-ignored). Details: [docs/en/hosts/powerpoint-com.md](../../docs/en/hosts/powerpoint-com.md#ui-scenarios-powerpoint-run-locally)
(German: [docs/de/hosts/powerpoint-com.md](../../docs/de/hosts/powerpoint-com.md#ui-szenarien-powerpoint-lokal-ausführen)).

| File | Purpose |
| --- | --- |
| `IskPowerPoint.psm1` | session start/stop (never touches a running PowerPoint), mouse (no click or drag starts where another program's window covers PowerPoint), screenshots, model reading, checks |
| `Invoke-IskScenarios.ps1` | runs the scenarios, one fresh PowerPoint each, prints a summary |
| `scenarios/*.ps1` | one scenario per file; first line `# Scenario: …` describes it |

The `review-*` scenarios exercise model recovery, window and sidebar context, numbering, drawing rollback and
selected-slide export. Build `tests/InventaSketch.AddIn.Tests` in Release before running them. The export scenario
opens its generated PPTX as a ZIP and checks the embedded model data. The sidebar scenario uses the built web UI.

The lock scenarios click the real lock badges: `side-locks` (gears in mesh, planet carrier), `mount-lock-cycle` (robot
tool, motor shaft) and `module-lock-cycle` (one element per module). Set `ISK_TEST_MODULES` to a comma-separated list
of modules to limit the last one.

On Windows, `Test-IskRegistration.ps1` exercises registry updates against an in-memory registry. `Test-IskInstaller.ps1`
checks file replacement and rollback in a temporary profile. Pass `-PackageDirectory dist\InventaSketch-AddIn` to
the latter to check the generated package's installation helper and uninstaller.

## Verify a PPTX returned by LibreOffice

After the LibreOffice exchange test saves its edited copy, run the following from the repository root with PowerPoint closed.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\powerpoint-com\Invoke-IskReturnedCopy.ps1 -Fixture .\local-resources\libreoffice-tests\calc6-release-255\from-powerpoint-edited.pptx
```

Pass the actual path produced by the LibreOffice exchange run. The check selects the resistor on each slide and reads its entered current through the running COM add-in. It also reads the two independent model properties in the saved PPTX. Both checks must find 2 A and 4 A in the return file, then 2 A and 5 A after editing slide 2 in a working copy and reopening it. The command prints the JSON report path. Use `-OutDir` for a specific output directory and `-CardScreenshot` to capture the visible card after the exchange checks pass.
