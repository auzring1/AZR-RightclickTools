# Lab test checklist (M1 to M3)

Everything below needs a real lab: a ConfigMgr site, a console, a few test clients, an AD domain, and optionally an Entra ID tenant. CI cannot cover it. Tick items as you go and note the console/ConfigMgr/Windows versions. Report what failed together with the newest `azr-*.log` and `audit-*.jsonl` lines (never paste key or password values).

Use a **dedicated test collection** with two or three disposable VMs. Take snapshots before the destructive items.

## 0. Install and menu
- [ ] Extract the `AZR-Tools` zip (not GitHub's source zip), open an elevated PowerShell, run `.\installer\Install-AZRRightClickTools.ps1`; see `Module check OK`, two `Menu XML:` lines and a green `AZR.exe installed: ... menu entries open it` line (red `NOT installed` means the zip had no `app` folder)
- [ ] `.\tools\Get-AZRConsoleNodes.ps1` lists the Device and Device Collection GUIDs from `src\Nodes.psd1`; note any difference and the placeholders it shows (`Name`, `ResourceID`, `CollectionID`, `__Server`, `__Namespace` must appear for the right nodes)
- [ ] Restart the console: **AZR Tools** appears on a device and on a collection, with the groups from the README, `&&` shown as `&`
- [ ] A device item runs (try *Ping / WinRM Test*): the launcher window does not flash errors, result window opens, **Export CSV/JSON/Copy** work, filter box filters
- [ ] `%LOCALAPPDATA%\AZR-RightClickTools\Logs` has `azr-*.log` and `audit-*.jsonl` with the run

## 1. Client actions and tools (device, then collection of 2-3)
- [ ] Each schedule action succeeds and the matching client log shows it (InventoryAgent, PolicyAgent, ScanAgent...). Confirm the schedule IDs `…0010, …0031, …0032, …0071, …0111` do what the menu says
- [ ] Collection run asks for a count confirmation, shows one result row per device, honours `MaxParallel`
- [ ] Run Client Health Check starts the *Configuration Manager Health Evaluation* task (CcmEval.log)
- [ ] View Client Cache lists the cache config and content; Set Client Cache Size changes the size (verify in Control Panel > Configuration Manager > Cache); Clear Client Cache empties it (CacheMgr.log)
- [ ] Repair Client: `SMS_Client.RepairClient` accepted (or falls back to `ccmrepair.exe`); asks for the typed device name
- [ ] Uninstall Client (on a throwaway VM): typed confirmation, `ccmsetup.exe /uninstall` runs
- [ ] Stop and Restart ConfigMgr Client Service
- [ ] `Reset-AZRExecutionHistory -ComputerName <vm> -PackageId <ID>`: backup JSON appears in the log folder, the package runs again after policy retrieval

## 2. Power and messages
- [ ] Wake-on-LAN for a powered-off VM/PC on the same subnet (needs WoL enabled and the MAC in ConfigMgr); for another subnet use `Send-AZRWakeOnLan -BroadcastAddress <subnet broadcast>`
- [ ] Restart and Shut Down: typed confirmation; the user sees the 60 s warning with the message; Cancel Pending Restart/Shutdown aborts it
- [ ] Group Policy Update; Send Message to User shows a message on a logged-on session (check `msg` is allowed and the session is reachable)
- [ ] Collection restart asks to type the device count

## 3. Collections and status
- [ ] Show Collections of Device matches the console
- [ ] Add to Collection / Remove from Collection (direct rule) on a test collection; membership changes after evaluation; user collections are refused
- [ ] Status Messages shows recent messages for the device (check `SMS_StatMsgWithInsStrings` severity mapping: Error/Warning/Informational)
- [ ] Collection Health Summary numbers match the console; Export Members to CSV opens a sane file
- [ ] Delete Device from ConfigMgr on a throwaway record: typed confirmation, record gone

## 4. System information window
- [ ] Each tab loads (Software, Services, Processes, Updates, Profiles, Sessions, LocalAdmins, Batteries, Disks, Network) and matches the machine; note the load time of *Software* on a client with many apps
- [ ] Start/Stop service, End process, Delete profile (not loaded; refused if signed in), Uninstall (MSI) each confirm and audit

## 5. Security (use test accounts and a test device; never share real keys/passwords)
- [ ] BitLocker Details shows volumes, protectors, method; TPM state is correct
- [ ] BitLocker Recovery Key from **AD** (RSAT installed, rights to read `msFVE-RecoveryInformation`): asks Yes/No then a reason, shows key ID and key in the secret window, Copy works, clipboard clears after 30 s and on close; audit shows reason and count but no key; log has no key
- [ ] Same from **Entra ID** (`Microsoft.Graph.Authentication` installed, `BitLockerKey.Read.All` + `Device.Read.All` consented): device found by display name, key shown
- [ ] LAPS Status for Windows LAPS and (if present) legacy LAPS; LAPS Password shows the password in the secret window only (also test Entra LAPS with `DeviceLocalCredential.Read.All`); Force LAPS Password Rotation changes the expiry and the client rotates at its next policy cycle
- [ ] Windows Security window tabs: Summary, Defender (a test VM with real-time protection off shows it), Exclusions, Firewall, Firewall rules, Device Guard, Boot (Secure Boot/UEFI), BitLocker
- [ ] Local Administrators on a device and on a collection; CSV export OK
- [ ] BitLocker Compliance (live) on a collection shows plausible statuses, including `Unreachable` for a powered-off VM

## 6. Foundations
- [ ] Machine policy file overrides user settings (set `RequireReasonForSecrets` false in user, true in machine; the reason prompt still appears)
- [ ] `Save-AZRCredential` + `DefaultCredentialName` makes CIM sessions use the stored credential (test against a device in another domain if available)
- [ ] `UseAdminService = true` with `AdminServiceServer` set returns collection members via the AdminService; stop the service to see the SMS Provider fallback
- [ ] Windows PowerShell 5.1 and PowerShell 7 both work for the module functions; WPF windows open from both

## 7. Console dashboards (AZR.exe, from the Home page or `--page bitlocker|updates|adcleanup|content|hardware`)
The dashboards read the SMS Provider, so class and property names below are the main things to confirm. Where a class is missing the page shows an empty list instead of an error.
- [ ] First start asks for the site server, finds the site code from `SMS_ProviderLocation`, and remembers both in `%APPDATA%\AZR-RightClickTools\settings.json` (`SiteServer`, `SiteCode`); `--server`/`--sitecode` override them
- [ ] **BitLocker Compliance**: `SMS_G_System_ENCRYPTABLE_VOLUME` is enabled in hardware inventory; states match the console for an encrypted, an unencrypted and a never-inventoried client; "no key in AD" lists a machine whose recovery object you removed (the dashboard reads only object names, never `msFVE-RecoveryPassword`)
- [ ] **Software Update Deployment Status**: `SMS_DeploymentSummary` (FeatureType 5) totals match the console's deployment monitoring; `SMS_SUMDeploymentAssetDetails` property names (`DeviceName`, `StatusType`, `AssignmentID`) are right and the device list matches; *Scan for updates* triggers `…0113` on the device (ScanAgent.log)
- [ ] **Active Directory Cleanup**: names match between AD and `SMS_R_System`; *Disable in AD* disables the account and refuses an active computer; *Remove from ConfigMgr* deletes only the ConfigMgr record and refuses an active computer
- [ ] **Content Distribution Monitor**: `SMS_PackageStatusDistPointsSummarizer` state codes (0 installed, 1 pending, 2 retrying, 3 failed) match the console; *Redistribute* sets `SMS_DistributionPoint.RefreshNow` and the console shows the content in progress again
- [ ] **Hardware and Firmware Audit**: `SMS_G_System_FIRMWARE` (UEFI, SecureBoot) and `SMS_G_System_TPM` are in hardware inventory; chassis, manufacturer and BIOS date look right, and devices without the classes show "Unknown"

## 8. User, Application and Distribution Point tools (AZR.exe)
The menu entries are in the console on the node folders found with `tools\Get-AZRConsoleNodes.ps1` (2026-12-07). The node kind was inferred from the menu entries other extensions already have there, and the placeholder names are candidates, so check them first. You can also open each window directly with `AZR.exe --page user --user DOMAIN\name`, `--page app --app "<application name>"` and `--page dp --dp <server>`.
- [ ] Reinstall (`Install-AZRRightClickTools.ps1`), restart the console, and right-click a user (Assets and Compliance > Users), an application and a distribution point: the **AZR Tools** menu appears on each and opens the window with the right object. If a window says "the console did not pass the user/application/distribution point", send the node and the placeholders `Get-AZRConsoleNodes.ps1` shows for it
- [ ] Each node has more than one folder (the console keeps one per view); note which views show the menu and which do not
- [ ] **User**: Account shows state, options and dates matching *Active Directory Users and Computers*; Groups matches `memberOf`; *Unlock account* clears a lockout; *Disable account* and *Enable account* flip the disabled flag and keep other options; *Expire password* makes the next sign-in ask for a new password
- [ ] **User, Devices**: `SMS_UserMachineRelationship` property names (`ResourceName`, `Types`, `CreationTime`) are right and the list matches the console's *User Device Affinity*
- [ ] **User, Collections**: `SMS_FullCollectionMembership` by `ResourceID` shows the right Yes and No; *Add to collection* adds a direct rule (refused for query-based collections) and the member appears after the next evaluation
- [ ] **Application**: `SMS_DeploymentSummary` with `FeatureType = 1` and `SoftwareName` returns the deployments you see in the console, with matching counts and Required or Available
- [ ] **Distribution Point**: content for the named server matches *Content Status*; *Redistribute* queues the content again

## 9. Kiosk Manager (AZR.exe `--page kiosk --computer <device>`)
Use a disposable test device with the Unified Write Filter feature turned on (Windows Enterprise, Education or IoT: *Turn Windows features on or off > Device Lockdown > Unified Write Filter*). Everything here goes through `root\standardcimv2\embedded`, so the class, property and method names are the main thing to confirm.
- [ ] A device without the feature shows the "not available" message instead of an unhandled error
- [ ] Overview: filter state, overlay type and maximum size, overlay in use and free match `uwfmgr.exe get-config` and `get-overlay` on the device
- [ ] *Turn on* and *Turn off* change the next-session state ("Turns on after restart"), and the state is right after a restart
- [ ] Volumes: *Protect* and *Unprotect* match `uwfmgr volume get-config C:`; the "Changing at restart" text is right before and after a restart
- [ ] Exclusions: *Add file or folder* (try `C:\ProgramData\Test`) and *Add registry key* (`HKLM\SOFTWARE\Test`) appear in the list as "After restart", then "Yes" after a restart; compare with `uwfmgr file get-exclusions` and `uwfmgr registry get-exclusions`. The `GetExclusions` out parameter names (`ExcludedFiles`, `ExcludedKeys`) and the `FileName` and `RegistryKey` properties are the most likely to differ. *Remove* takes the exclusion away
- [ ] Adding `C:\Windows` is refused; a path with `..` or a UNC path is refused
- [ ] *Reset* and *Restart* ask for the typed device name; restart really restarts and the overlay is gone afterwards
- [ ] Not done yet: overlay size and type, committing a file or registry change, and kiosk profiles (Assigned Access and Shell Launcher)

## 10. Workflow Builder and Runner (AZR.exe `--page workflows [--computer <device>]`)
Use two or three disposable test devices. Workflows are JSON files in `%LOCALAPPDATA%\AZR-RightClickTools\Workflows` (or `AZR_WORKFLOW_DIR`); run history is `workflow-runs-yyyyMM.jsonl` next to the audit log.
- [ ] *Samples* adds four workflows; *Open*, then *Steps* shows them; *Add*, *Edit*, *Remove*, *Up* and *Down* change the JSON file and the list; a file edited by hand and dropped in the folder shows up after *Refresh*, and a broken file shows as "Cannot be read" with the reason
- [ ] *Dry run* on a device list marks every step as succeeded with "Dry run: not run" and changes nothing on the devices
- [ ] *Run client action*: the schedule triggers (compare with the client's `InventoryAgent.log` or `PolicyAgent.log`)
- [ ] *Check free disk space*: fails with the numbers when the free space is under the limit, passes otherwise
- [ ] *Start*, *Stop* and *Restart service* (try `Spooler`): the state is right, and a wrong name fails with "was not found"
- [ ] *Restart device* uses `Win32_OperatingSystem.Reboot`; then *Wait for device to come back* returns only after the device has really rebooted (new boot time) and answers again, and gives up with a clear message after the limit
- [ ] *Run command* starts the command through `Win32_Process.Create` (try `cmd /c echo hi > C:\Temp\azr.txt`); it is not interactive and runs without a window
- [ ] A step that fails stops that device only ("Skipped because step N failed" for the rest) unless it is set to *Carry on*; other devices in the same run are unaffected; several devices at once respects *Devices at once*
- [ ] *Run* of a workflow with a restart or command asks for the typed device name (one device) or the device count (several); *Dry run* does not ask
- [ ] The Runs page shows the newest run first with the chart, and the audit file has one line per run with the device list
- [ ] Known limit: a long run keeps the window busy (overlay) until it finishes; it cannot be cancelled from the window yet

## Known assumptions to confirm
Node GUIDs and `ResourceID`/`CollectionID` placeholders; `SMS_Client.RepairClient` method name; client cache classes under `root\ccm\SoftMgmtAgent`; status message severity bits; Graph endpoints `informationProtection/bitlocker/recoveryKeys` and `directory/deviceLocalCredentials`; tab loaders run on the UI thread, so large tabs freeze the window until loaded.

## 11. Everything in AZR.exe, including collections (no PowerShell window)
Run these with the AZR-Tools zip installed. The installer must end with `0 still use PowerShell`. No PowerShell window should flash for any item below.
- [ ] Device: Restart (60 s), Cancel Pending Restart/Shutdown, Shut Down, Group Policy Update, Send Message to User, Run Client Health Check, Clear Client Cache, Set Client Cache Size, Repair and Uninstall Client each ask first (destructive ones ask you to type the device name) and say what happened
- [ ] Device: Ping / WinRM Test shows the ping reply and whether ports 5985 and 135 are open; RDP, RDP (Admin), Browse C$, Computer Management, Open Client Logs and Remote PowerShell open the right tool for that device
- [ ] Device: Show Collections of Device and Status Messages (last 24 h) open a grid; Add to Collection and Remove from Collection offer a list of device collections (direct rule only, a user collection is never offered); Wake-on-LAN says how many MAC addresses it sent (the packet must reach the device's subnet); Delete Device from ConfigMgr asks you to type the name and refuses a name with duplicate records
- [ ] Device: LAPS Status shows Windows or legacy LAPS and the expiry (never a password); Force LAPS Password Rotation sets the expiry to now and the client rotates at its next policy run
- [ ] Collection of 2-3 test devices: right-click shows the same Client Actions; running Hardware Inventory asks once, opens a result window that fills in when the run finishes, with one Done/Failed row per device, and an unreachable or powered-off VM shows Failed with the reason
- [ ] Collection: Restart asks you to type the device count; Ping, Local Administrators, LAPS Status and BitLocker Compliance (live) show a one-line answer per device
- [ ] Collection: Collection Health Summary numbers match the console (Summary and Members tabs); Export Members to CSV asks where to save and the file opens in Excel
- [ ] Every run that changes something is in `%LOCALAPPDATA%\AZR-RightClickTools\Logs\audit-YYYYMM.jsonl` with all target names and the outcome (Success, Partial or Failure)
- [ ] Unconfirmed names this relies on: `SMS_FullCollectionMembership` (`CollectionID`, `Name`, `ResourceID`, `IsClient`, `IsActive`), `SMS_Collection` (`CollectionType`, `MemberCount`, `LimitToCollectionID`, `LastMemberChangeTime`), `SMS_CollectionRuleDirect` with `AddMembershipRule`/`DeleteMembershipRule`, `SMS_StatMsgWithInsStrings`, `SMS_R_System.MACAddresses`, and the AD attributes `msLAPS-PasswordExpirationTime` and `ms-Mcs-AdmPwdExpirationTime` (written as text)

## 12. Round 2 fixes (from the section 11 lab run)
- [ ] The installer prints `Collection menu goes to: <guid> and ...`. Restart the console: right-clicking a device collection (in the list, and inside a folder of collections) shows **AZR Tools**. If it still does not, run `tools\Get-AZRConsoleNodes.ps1 | Where-Object Placeholders -contains CollectionID` and send the output
- [ ] The six dashboards open from the AZR Tools console node (section 15) or from the AZR Tools Start menu entry; the right-click menu no longer has a Dashboards submenu (0.6.6)
- [ ] BitLocker Compliance > **Inventory check** page: `SMS_G_System_ENCRYPTABLE_VOLUME` shows how many devices reported it. If it says none have, enable *Encryptable Volume* (`Win32_EncryptableVolume`, `root\cimv2\Security\MicrosoftVolumeEncryption`) in Client Settings > Hardware Inventory, wait for inventory, and use BitLocker Compliance (live) on a collection meanwhile
- [ ] Hardware audit > **Inventory check** page: shows the raw chassis and Secure Boot values and their types; Chassis and Secure Boot should now be filled in if the classes have data
- [ ] User Information opens from a user row (`DOMAIN\sam (Last, First)` is accepted); the user menu has Information, Group Memberships, Primary Devices, User Collections, Unlock, Enable, Disable and Require Password Change
- [ ] Application menu: Deployments and Content Distribution. Distribution point menu: Content, Failed Content, Redistribute Failed Content (asks first)

## 13. Setup program
- [ ] Double-click `AZR-Tools-Setup-x.y.z.exe` on the console computer: it asks for the install folder and the console folder (pre-filled), finishes with a note that the menu was added, and **AZR Tools** is in the Start menu and in Apps & features
- [ ] After restarting the console the right-click menus are there; `install-menu.log` in the install folder shows `Collection menu goes to:` and `0 still use PowerShell`
- [ ] Running the setup again upgrades in place; uninstalling from Apps & features removes the menus from the console and the install folder
- [ ] SmartScreen shows "More info > Run anyway" (the setup is unsigned) and nothing else gets in the way (antivirus, AppLocker, a PowerShell execution policy set by Group Policy)

## 14. Menu icons and the AZR Tools welcome page
- [ ] After the setup and a console restart, **AZR Tools** and each submenu (Client Actions, Client Tools, Console Tools, Security Tools, Remote Tools; User, Application, Distribution Point, Kiosk and Automation Tools) show a small icon next to their name. `install-menu.log` has an `Icons: ...AZRIcons.dll (N icons)` line and `AdminConsole\bin\AZRIcons.dll` exists. If the log says `Icons: none`, send that line
- [ ] The icons are stored as real `.ico` icons (16 and 32 px) since 0.6.4: 0.6.3 stored bitmaps and the console showed none. Still no icon, or the console logs errors when you open a menu: that means it wants yet another format. Send the console log (`%ProgramFiles(x86)%\Microsoft Endpoint Manager\AdminConsole\AdminUILog\SmsAdminUI.log`) and the XML in `XmlStorage\Extensions\Actions\<guid>\AZR-RightClickTools.xml`. Deleting `bin\AZRIcons.dll` and running the setup with the console closed puts the menu back without icons
- [ ] The welcome page (Start menu > AZR Tools, or the AZR Tools console node's Configure button) opens with installation information (version, install folder, console folder, menu and icon status), site settings, the dashboards and help links
- [ ] Settings: type the site server (and optionally the site code), **Test connection** says which SMS Provider and site it found, **Save** keeps them (the dashboards stop asking). Changing the theme applies at once
- [ ] The console tree node (an "AZR Tools" node in Assets and Compliance with this welcome page, like the Recast Software one): see section 15
- [ ] Every item in every submenu has its own icon (Client Actions, Client Tools, Console Tools, Security Tools, Remote Tools, and the user, application, distribution point, kiosk and automation menus), not only the submenu names

## 15. AZR Tools node in the console tree (experimental, off by default)
Setup 0.6.2/0.6.3 added a node whose tile was a plain WPF control. Opening it closed the console: `SmsAdminUI.log` shows a `NullReferenceException` in `HomePageView.OverviewPageControl.CreateContent()` (2026-12-10). The third console report shows why: `OverviewPageControl.CreateInstance(TileDescription)` returns a `HomepageTileControlBase` (AdminUI.ViewCommon), which every tile of the console's own nodes derives from, so a plain control came back as null. The tile now derives from that class and is compiled against the console's own `AdminUI.ViewCommon.dll`. Nothing has been seen in a real console since.
- [ ] Run the setup and tick **Add an AZR Tools node (welcome page) to Assets and Compliance** (silent: `/TASKS="consolenode"`). `install-menu.log` ends with `Console node: added`, and `XmlStorage\Extensions\Nodes\f10d0965-4b26-4e37-aab5-5400fbbc8eaa\AZR Tools Node.xml` plus `bin\AZRNode.dll` exist. If it says `Console node: not added (csc.exe failed: ...)`, send that line
- [ ] Restart the console and click **Assets and Compliance > Overview > AZR Tools**: the welcome page shows (header, dashboard cards, installation information, a **Configure AZR Tools** button; the cards open the dashboards in AZR.exe) and the console stays open
- [ ] If it closes the console again: reopen it, send the end of `AdminUILog\SmsAdminUI.log`, and remove the node with `tools\Remove-AZRConsoleNode.ps1 -ConsoleDir "<console folder>"` or by running the setup with the task unticked. The right-click menu and icons do not depend on the node
