# Controller Logoff — v1.1.2

Open **Settings → Connection** in vatSys and enter your planned logoff time (UTC) as four digits, for example `1430`. The connection status is centred between the time field and the Connect or Disconnect button.

## Source

- `source/Plugin` — vatSys plugin, native compact UTC field, and host integration.
- `source/Core` — logoff state, controller-information responses, and query handling.
- `source/Installer` — Windows installer source.
- `source/Checks` — offline checks using the vatSys network assembly.
- `source/LayoutChecks` — checks for clipping and alignment on the vatSys Connection form.
- `source/Build.ps1` — builds the plugin, runs checks, then builds the installer.

## Build

Requirements: Windows, the .NET 8 SDK or later, and your installed vatSys files.
The plugin and installer target .NET Framework 4.7.2.

From the repository root, run the following in PowerShell:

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
