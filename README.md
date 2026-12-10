# AZR-RightClickTools

Free, open-source right-click tools for the Microsoft Configuration Manager (SCCM / ConfigMgr) console, MIT licensed. Everything is plain PowerShell, so you can read, audit and extend it. It is an independent project and is not affiliated with or derived from any commercial product.

> **Status: v0.2.0.** Logic is unit-tested in CI, but the code was written without access to a Windows/ConfigMgr lab: **nothing has been run against a real site yet.** Use [docs/LAB-TESTS.md](docs/LAB-TESTS.md) to verify it step by step in a lab before using it in production.

## What you get today

Right-click a **device** or a **device collection** and use the **AZR Tools** menu. Bulk-capable items run across all collection members with throttled concurrency (8 at a time in AZR.exe, `MaxParallel` in the PowerShell windows) after a confirmation.

| Group | Actions |
|---|---|
| Client Actions | All ConfigMgr client cycles: machine/user policy, hardware and software inventory, discovery, software updates scan/evaluation, application evaluation, file collection, metering, installer source list, state messages, compliance evaluation |
| Client Tools | **Remote Software Center** (applications, updates, packages and task sequences, compliance), client health check, view/clear/resize cache, restart/stop CcmExec, repair/uninstall client, show/add/remove collections, status messages, collection summary, export members, client logs |
| Console Tools | Wake-on-LAN, restart/shut down, cancel pending shutdown, gpupdate, send message, ping/WinRM test, RDP, remote PowerShell, C$, Computer Management, **System Information window**, live device info, delete device from ConfigMgr |
| Security Tools | BitLocker details and recovery key (AD / Entra ID), LAPS status/password/rotation, **Windows Security window**, local administrators, BitLocker compliance |
| Remote Tools | Services, recent System errors (remote file explorer, registry and event viewer windows are planned) |

**Desktop app.** The new UI is a compiled .NET 10 WPF app, `AZR.exe` (source in `dotnet/`). Download the `AZR-Tools` zip from the latest CI run, extract it and run `installer\Install-AZRRightClickTools.ps1`; it installs the app, and menu items that have an app page (Remote Software Center, Client Information, System Information, Remote Windows Security, Remote File Explorer, Remote Registry and Event Viewer) open in it. The Home page opens the console dashboards (LAPS, BitLocker Compliance, Software Update Status, AD Cleanup, Content Distribution Monitor, Hardware and Firmware Audit); the ConfigMgr ones ask once for your site server and remember it (`SiteServer` and `SiteCode` in `settings.json`). The User, Application and Distribution Point windows open with `--page user --user DOMAIN\name`, `--page app --app Name` and `--page dp --dp server`; their console menu entries switch on once the node GUIDs are added to `src\Nodes.psd1`. The **Workflow Builder and Runner** (Home page, `--page workflows`, or *Automation Tools > Workflows* on a device) saves lists of steps (client actions, restart and wait, services, a command, a disk check) as JSON files and runs them on one or many devices, as a dry run or for real, with a history of every step. Run `AZR.exe --demo` to preview the windows with sample data. With the app installed, **every** menu item on a device and on a device collection opens `AZR.exe`, with no PowerShell window. Actions that need no window of their own (client cycles, health check, cache, repair, restart, Wake-on-LAN, add to collection, LAPS status and so on) run through `--page action --action <name>` with `--computer` or `--collection`, ask first when they change something, and show a short result. On a collection the action runs on every member, up to 8 devices at a time, after one confirmation, and a result window lists each device as Done or Failed with the reason (the run is limited to 2000 devices). The console dashboards are also in the right-click menu of a device or collection (**AZR Tools > Dashboards**), because the console extension mechanism cannot add a node to the console tree; the Start menu shortcut opens the same Home page. The user, application and distribution point menus have several items too: user account actions (unlock, enable, disable, require a password change), groups, primary devices, user collections, application content distribution, failed content and redistribute failed content. The BitLocker and Hardware dashboards have an **Inventory check** page that shows which hardware inventory class is empty on your site and how to switch it on. Remote PowerShell is the one tool that is a PowerShell session by design: `AZR.exe` starts it directly. Without the app, the PowerShell windows are used.

**Look and feel.** Every window uses the AZR theme: dark header band, left navigation, flat tables, light or dark following Windows (set `"Theme": "Light"` or `"Dark"` in settings to force one). **Dashboards:** run the *AZR Tools* shortcut in the Start Menu (or `Invoke-AZRLauncher.ps1 -Page Home`) for the home page; the **LAPS Dashboard** shows three charts above the computer list. The dashboards open as their own windows: from the **AZR Tools** node in Assets and Compliance when the setup's console node task is ticked, or from the Start menu entry. The right-click menu has no Dashboards submenu.

Every result window can be filtered and exported (CSV, JSON, clipboard). Secrets (recovery keys, LAPS passwords) are shown only in a dedicated window, are never logged or exported, and every reveal asks for a reason and is written to the audit log. The roadmap for what comes next is in [docs/ROADMAP-FULL.md](docs/ROADMAP-FULL.md); what is verified versus lab-only is in [docs/LAB-TESTS.md](docs/LAB-TESTS.md).

**Out of scope by design:** no agent, no management server, no web dashboards or trends, no role enforcement (anyone who can run the tool can do what their own Windows/ConfigMgr rights allow), no commercial support.

## Architecture

```
ConfigMgr console right-click
  -> XmlStorage\Extensions\Actions\<node GUID>\AZR-RightClickTools.xml   (generated)
  -> powershell.exe Launcher\Invoke-AZRLauncher.ps1 -Action X -ComputerName ##SUB:Name## ...
  -> Module AZR.RightClickTools :: Invoke-AZRAction (validate -> dispatch -> log)
  -> CIM/WMI (WSMan, DCOM fallback), WinRM, SMS Provider, mstsc/explorer
```

* `src/Actions.psd1` is the single manifest of menu items; `tools/Build-ConsoleExtension.ps1` turns it into console XML, so adding an action means one manifest entry plus one function.
* `src/AZR.RightClickTools` is the module (`Public/` = tools, `Private/` = CIM sessions, input validation, logging, UI helpers). Everything also works from a normal PowerShell prompt, e.g. `Invoke-AZRClientAction -ComputerName PC01 -Action HardwareInventory`.
* No agent, server component, database or extra service. Operations run as the console user, so ConfigMgr RBAC and Windows permissions on the target still apply.
* Each action has a **Risk** class in the manifest (`Read`, `Change`, `Destructive`, `Secret`) that drives confirmation: nothing for single-device reads, Yes/No for changes and any bulk run, a typed device name (or device count) for destructive actions, and Yes/No plus a reason for secrets.
* Security: every value coming from the console is validated against strict allow-lists (host names, collection IDs, site codes, MACs, product codes, message text) before use. Remote commands are built only from fixed templates plus validated parameters. Actions are logged to `%LOCALAPPDATA%\AZR-RightClickTools\Logs` (diagnostic log plus a JSON-lines audit file `audit-YYYYMM.jsonl`).

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for details and known assumptions.

## Install

On a workstation with the ConfigMgr console:

1. Download **`AZR-Tools-Setup-x.y.z.exe`** from the latest [release](../../releases/latest) and double-click it. It is a normal Windows setup: it asks for an install folder and for the ConfigMgr console folder (it fills in the one it finds), installs `AZR.exe`, adds the **AZR Tools** right-click menu to the console, creates a Start menu entry and appears in **Apps & features**, where you can also uninstall it. Close and reopen the ConfigMgr console afterwards.
2. For a silent install: `AZR-Tools-Setup-x.y.z.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CONSOLEDIR="C:\Program Files (x86)\Microsoft Configuration Manager\AdminConsole"` (add `/DIR="..."` for another install folder). Running the setup again upgrades in place.
3. The setup program is not code-signed, so Windows SmartScreen may show "Windows protected your PC": choose **More info**, then **Run anyway**. The menu step runs Windows PowerShell hidden once during setup; if it fails, the reason is in `install-menu.log` in the install folder.

The setup also builds a small icon assembly (`AZRIcons.dll`, using the C# compiler that ships with Windows) into the console's `bin` folder, so the AZR Tools menu, its submenus and every item in them show original AZR icons. If that step fails the menu is written without icons and `install-menu.log` says why. The Start menu entry (and the **Configure AZR Tools** button on the console node) opens the welcome page: installation information, site settings and links to the dashboards.

**Experimental console node:** the setup has an unchecked task, *Add an AZR Tools node (welcome page) to Assets and Compliance* (silent install: `/TASKS="consolenode"`). It compiles a small welcome-page control with the C# compiler that ships with Windows, against the console's own `AdminUI.ViewCommon.dll`, into the console's `bin` folder (`AZRNode.dll`), and adds an **AZR Tools** node under Assets and Compliance built on the console's home page view. It shows installation information, the dashboards and a button for the settings. Setup 0.6.2 and 0.6.3 wrote a node whose tile did not derive from the console's tile base class, and opening it closed the console; that is fixed in the code but not yet seen in a real console, so the task stays off by default. Running the setup again with the task unchecked, or uninstalling, removes the node. If the console closes whenever it shows the AZR Tools node, close it, run `tools\Remove-AZRConsoleNode.ps1 -ConsoleDir "<console folder>"` (or run this setup without the task), and open the console again.

Without the setup program (advanced, for example to change the source): download the **`AZR-Tools` zip** (same files, no setup program), extract it, open an **elevated** PowerShell and run `.\installer\Install-AZRRightClickTools.ps1` **as a file** (add `-WhatIf` to preview; with script execution blocked use `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\installer\Install-AZRRightClickTools.ps1`). Do **not** use GitHub's "Source code (zip)": it has no `AZR.exe`, so every menu item would fall back to the slower PowerShell windows. To build the app yourself: `dotnet publish dotnet\src\AZR.Desktop -c Release -r win-x64 --self-contained -o app`; to build the setup program, run `tools\Build-Setup.ps1` (it installs Inno Setup with Chocolatey when needed).

The script installer ends with a self-check (it loads the installed module and lists the menu XML files it wrote). A healthy run prints `Module check OK`, a `Collection menu goes to:` line (the installer adds the collection menu to every console folder that looks like a device collection node and lists them), two `Menu XML:` lines and a green `AZR.exe installed: N menu entries open it, 0 still use PowerShell` line. A red `AZR.exe NOT installed` line means the menu will use PowerShell for everything: install from the zip above. **Close and reopen the ConfigMgr console**, then right-click a device.

Use `-ConsoleDir` if the console is not auto-detected. Remove with `.\installer\Uninstall-AZRRightClickTools.ps1`.

Requirements: Windows PowerShell 5.1+, ConfigMgr console, and on targets: WinRM or DCOM/RPC reachable plus admin rights, as for any remote WMI tooling. Optional: RSAT *ActiveDirectory* module (AD key/LAPS lookups), the Windows LAPS module (Windows LAPS), `Microsoft.Graph.Authentication` (Entra ID keys/LAPS; `Install-Module Microsoft.Graph.Authentication -Scope CurrentUser`).

### Troubleshooting

| Symptom | Fix |
|---|---|
| `must be run as a file` | You pasted the script into a console. Run it from the cloned folder, as above. |
| `running scripts is disabled` | Use the `-ExecutionPolicy Bypass -File` form shown above, and `Unblock-File` for a ZIP download. |
| `ConfigMgr console not found` | Install the console first or pass `-ConsoleDir 'C:\Program Files (x86)\Microsoft Endpoint Manager\AdminConsole'` (the folder that contains `XmlStorage`). |
| Installed, but no **AZR Tools** menu | Fully close the console and reopen it. If still missing, the node GUIDs differ on your console version: run `.\tools\Get-AZRConsoleNodes.ps1`, compare with `src\Nodes.psd1`, fix the GUID, run the installer again. Generated XML is in `<Console>\XmlStorage\Extensions\Actions\<GUID>\AZR-RightClickTools.xml`. |
| Menu is there but an item does nothing | Open `%LOCALAPPDATA%\AZR-RightClickTools\Logs\azr-<date>.log` (diagnostics) and `audit-<month>.jsonl` (what was run, by whom, outcome). |
| `Module check FAILED` | Read the warning text; usually a blocked file (`Get-ChildItem -Recurse | Unblock-File`) or PowerShell older than 5.1. |

## Settings

Optional JSON file per user (`%APPDATA%\AZR-RightClickTools\settings.json`) and an optional machine policy file (`%ProgramData%\AZR-RightClickTools\settings.json`, or a UNC path in the `AZR_SETTINGS_MACHINE` environment variable) that overrides the user file. Invalid values are ignored and logged. Keys: `MaxParallel` (1-64, default 10), `BulkConfirmThreshold`, `UseWpfResults`, `ExportDirectory`, `AuditToFile`, `AuditPath`, `AuditToEventLog`, `RequireReasonForSecrets` (default true), `SecretClipboardClearSeconds` (default 30), `DefaultCredentialName`, `UseAdminService`, `AdminServiceServer`, `AdServer`. Alternate credentials: `Save-AZRCredential -Name Corp -Credential (Get-Credential)` (stored DPAPI-encrypted for your user on your machine only), then set `DefaultCredentialName` to `Corp`.

## Testing

```powershell
Install-Module Pester -MinimumVersion 5.5 -Scope CurrentUser
Invoke-Pester -Path tests -Output Detailed
```

The Pester suite covers validation, manifest and generated XML, settings, credentials, audit redaction, the parallel runner, exports, the AdminService and Graph clients (mocked), command templates, the confirmation policy, the dispatcher, and every feature's logic with mocked CIM/AD/Graph calls, including checks that secrets never reach logs, audit entries or exports. CI (`.github/workflows/test.yml`) runs it on Windows with PSScriptAnalyzer. **Calls against real ConfigMgr, clients, AD and Entra ID are lab-only**; the checklist is [docs/LAB-TESTS.md](docs/LAB-TESTS.md).

## Contributing

Issues and PRs welcome. Please write original code and keep new actions behind the manifest and validation helpers.
