# Scripts Directory

Release and developer scripts for **ISLAND**:

- `package-portable.ps1`: Publishes both a self-contained single-file portable Windows archive (`ISLAND-v<version>-win-x64-portable.zip`) and a framework-dependent archive (`ISLAND-v<version>-win-x64-framework-dependent.zip`) plus `checksums.txt` into `artifacts/` (gitignored).

Usage:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/package-portable.ps1 -Version 1.0.0
```
