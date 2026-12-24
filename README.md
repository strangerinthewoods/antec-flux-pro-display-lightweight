[![Latest Release](https://github.com/archotechna/antec-flux-pro-display-lightweight/actions/workflows/dotnet-build-and-push.yml/badge.svg)](https://github.com/archotechna/antec-flux-pro-display-lightweight/actions/workflows/dotnet-build-and-push.yml)
## Antec Flux Pro Display Service
A small Windows service that gets system CPU and GPU temperature using LibreHardwareMonitor and sends it to your Antec Flux Pro display. An optional tray app shows service state, display connection, and both app and service versions.

The service (`FluxProDisplay`) starts with Windows before anyone logs in. The separate `FluxProDisplayTray.exe` runs in the signed-in user's session.

Requires Administrator privileges to install, in order to register the service and fetch CPU and GPU data from libre hardware monitor's library.

## Installation
1. Extract the files to a folder only administrators can modify, e.g. `C:\Program Files\FluxProDisplay`. The service runs with SYSTEM privileges, so `install` refuses to run from a folder (or with files) that accounts other than Administrators and SYSTEM can modify, and names the account in the error.
2. Run `install.cmd` (or `FluxProDisplay.exe install` from an administrator terminal).
3. You will be asked to either update or install the PawnIO driver. More information can be found in the Dependencies section below.
4. That is it! The service is started and will start automatically with Windows.
5. To see status in the notification area, launch `FluxProDisplayTray.exe` after sign-in. The tray app shows whether the service is responding, whether the display is connected, and the tray/service versions.

If you used an older version, the installer removes its "Start with Windows" scheduled task. Quit the old tray app before installing.

### Managing the service
- Stop / start: `sc stop FluxProDisplay` / `sc start FluxProDisplay`, or use `services.msc` ("Antec Flux Pro Display Service").
- Remove: run `uninstall.cmd` (or `FluxProDisplay.exe uninstall`).
- Status and errors (display connected / not connected, startup problems) are written to the Windows Event Log: Event Viewer > Windows Logs > Application, source `FluxProDisplay`.
- The optional tray app polls a read-only local named pipe for display status and service version; it does not control the service.
- Troubleshooting: stop the service and run `FluxProDisplay.exe` with no arguments from an administrator terminal to run it in the foreground. With `"Debug": true` in `appsettings.json` it prints the CPU and GPU temperature on every update.
- Restart the service after editing `appsettings.json`.

## Notes and Information
### Dependencies
- [**LibreHardwareMonitor**](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor): This project uses LibreHardwareMonitor, the latest nightly release since it gets updated frequently to support the latest CPU and GPUs.
- [**PawnIO**](https://github.com/namazso/PawnIO): LibreHardwareMonitor uses the open-source PawnIO driver in order to fetch CPU temperatures. The reason being that before, LHM would use something called WinRing0 in order to fetch this data. However, WinRing0 has been found to open up your system to vulnerabilities with the way it accesses this data. More information can be found [here](https://support.microsoft.com/en-us/windows/microsoft-defender-antivirus-alert-vulnerabledriver-winnt-winring0-eb057830-d77b-41a2-9a34-015a5d203c42).

### Building Locally
To build and export the project locally, I run this.
`dotnet publish -c Release -p:SelfContained=false`
