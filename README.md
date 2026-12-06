# Controller Logoff — v1.1.0 Compact source

This archive contains the complete, unchanged source from the v1.1.0 Compact release:

- `source/Plugin` — vatSys plugin, native compact UTC field, and host integration.
- `source/Core` — logoff state, controller-information responses, and query handling.
- `source/Installer` — Windows installer source.
- `source/Checks` — offline checks using the vatSys network assembly.
- `source/Build.ps1` — builds the plugin, runs checks, then builds the installer.

## Build

Requirements: Windows, the .NET 8 SDK or later, and your installed vatSys files.
The plugin and installer target .NET Framework 4.7.2.

Extract the ZIP, open PowerShell in this folder, and run:

```powershell
.\source\Build.ps1 -VatsysExe "C:\Program Files (x86)\vatSys\bin\vatSys.exe"
```

Change the executable path to match your vatSys installation. If vatSys is in one
of the standard locations, the script can locate it automatically:

```powershell
.\source\Build.ps1
```

Build outputs:

- `source/Plugin/bin/Release/net472/ControllerLogoff.dll`
- `source/Installer/bin/Release/net472/InstallControllerLogoff.exe`

The installer embeds the newly built plugin. Close vatSys before installing or
replacing its plugin DLL. Only one copy should be installed in the active profile.

The official vatSys executable and its libraries are referenced from your local
installation; they are not included in this source archive. Package references
are restored by the .NET SDK during the build.

All 14 original source/build files are preserved byte for byte. This is a source
export of the compact release, with no plugin code changes.
