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
| `IskPowerPoint.psm1` | session start/stop (never touches a running PowerPoint), mouse, screenshots, model reading, checks |
| `Invoke-IskScenarios.ps1` | runs the scenarios, one fresh PowerPoint each, prints a summary |
| `scenarios/*.ps1` | one scenario per file; first line `# Scenario: …` describes it |

## Verify a PPTX returned by LibreOffice

After the LibreOffice exchange test saves its edited copy, run the following from the repository root with PowerPoint closed.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\powerpoint-com\Invoke-IskReturnedCopy.ps1 -Fixture .\local-resources\libreoffice-tests\calc6-mirror-r1\from-powerpoint-edited.pptx
```

The standalone check selects the resistor on each slide and reads the current from its open value card. It expects 2 A and 4 A. It changes slide 2 to 5 A in a separate copy, saves and reopens that copy, then checks 2 A and 5 A. The command prints the path to its JSON report and screenshots. Use `-OutDir` for a specific output directory.
