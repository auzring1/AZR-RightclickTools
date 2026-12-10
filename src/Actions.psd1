# Action manifest (schema v2): drives generation of the ConfigMgr console extension XML and the confirmation / audit policy.
#   Id          unique, must have a handler in the module (Private\ActionRegistry.ps1)
#   Targets     nodes from Nodes.psd1: Device, Collection (others once their GUIDs are discovered)
#   Risk        Read (default) | Change | Destructive | Secret   - drives confirmation and audit (see docs\ARCHITECTURE.md)
#   Confirm     Auto (default) | None  - None skips the single-device Yes/No prompt for harmless Change actions
#   Requires    optional: AD, Graph, AdminSvc, ConfigMgrModule, SmsProvider (prerequisites shown in the docs and errors)
#   AppOnly     optional: true when there is no PowerShell fallback, so the item is only generated when AZR.exe is installed
#   Ui          optional: None | Grid | Window:<name>
#   App         optional: page of the C# desktop app (AZR.exe) that replaces the PowerShell window when the app is installed.
#               'action' runs a client cycle without a window and needs AppAction (an id in dotnet\src\AZR.Core\QuickActions.cs).
#   AppSection  optional: the page of the AZR.exe window to open (for example Cache), passed as --section
#   Icon        optional on a group or an action, and MenuIcon on the manifest: the name of a PNG in branding\icons (without .png). The menu shows it when the
#               setup could build the icon assembly (installer\Register-AZRMenu.ps1); without it the menu simply has no icons.
#   BulkAction  optional: the quick action (an id in QuickActions.cs) that runs on every member when the menu is on a collection, for
#               actions whose device version is a window (App = 'sysinfo'). Collections only ever open App = 'action' items.
@{
    SchemaVersion = 2
    Menu = 'AZR Tools'
    MenuIcon = 'Azr'
    Groups = @(
        @{
            Name = 'Client Actions'
            Icon = 'ClientActions'
            Actions = @(
                @{ Id = 'MachinePolicyRetrieval'; Icon = 'Policy';    Name = 'Machine Policy Retrieval && Evaluation'; Targets = 'Device', 'Collection'; Risk = 'Change'; Confirm = 'None'; App = 'action'; AppAction = 'MachinePolicyRetrieval'; Description = 'Triggers machine policy retrieval and evaluation.' }
                @{ Id = 'UserPolicyRetrieval'; Icon = 'Policy';       Name = 'User Policy Retrieval';       Targets = 'Device', 'Collection'; Risk = 'Change'; Confirm = 'None'; App = 'action'; AppAction = 'UserPolicyRetrieval'; Description = 'Triggers user policy retrieval.' }
                @{ Id = 'HardwareInventory'; Icon = 'Inventory';         Name = 'Hardware Inventory';          Targets = 'Device', 'Collection'; Risk = 'Change'; Confirm = 'None'; App = 'action'; AppAction = 'HardwareInventory'; Description = 'Triggers a hardware inventory cycle.' }
                @{ Id = 'SoftwareInventory'; Icon = 'Inventory';         Name = 'Software Inventory';          Targets = 'Device', 'Collection'; Risk = 'Change'; Confirm = 'None'; App = 'action'; AppAction = 'SoftwareInventory'; Description = 'Triggers a software inventory cycle.' }
                @{ Id = 'DiscoveryDataCollection'; Icon = 'Discovery';   Name = 'Discovery Data Collection';   Targets = 'Device', 'Collection'; Risk = 'Change'; Confirm = 'None'; App = 'action'; AppAction = 'DiscoveryDataCollection'; Description = 'Triggers a heartbeat discovery.' }
                @{ Id = 'SoftwareUpdatesScan'; Icon = 'Scan';       Name = 'Software Updates Scan';       Targets = 'Device', 'Collection'; Risk = 'Change'; Confirm = 'None'; App = 'action'; AppAction = 'SoftwareUpdatesScan'; Description = 'Triggers a software updates scan.' }
                @{ Id = 'SoftwareUpdatesEvaluation'; Icon = 'Evaluate'; Name = 'Software Updates Evaluation'; Targets = 'Device', 'Collection'; Risk = 'Change'; Confirm = 'None'; App = 'action'; AppAction = 'SoftwareUpdatesEvaluation'; Description = 'Triggers software update deployment evaluation.' }
                @{ Id = 'ApplicationEvaluation'; Icon = 'Evaluate';     Name = 'Application Deployment Evaluation'; Targets = 'Device', 'Collection'; Risk = 'Change'; Confirm = 'None'; App = 'action'; AppAction = 'ApplicationEvaluation'; Description = 'Triggers application deployment evaluation.' }
                @{ Id = 'FileCollection'; Icon = 'FileCollect';            Name = 'File Collection';             Targets = 'Device', 'Collection'; Risk = 'Change'; Confirm = 'None'; App = 'action'; AppAction = 'FileCollection'; Description = 'Triggers the file collection cycle.' }
                @{ Id = 'SoftwareMeteringUsage'; Icon = 'Metering';     Name = 'Software Metering Usage Report'; Targets = 'Device', 'Collection'; Risk = 'Change'; Confirm = 'None'; App = 'action'; AppAction = 'SoftwareMeteringUsage'; Description = 'Triggers the software metering usage report cycle.' }
                @{ Id = 'WindowsInstallerSource'; Icon = 'Evaluate';    Name = 'Windows Installer Source List Update'; Targets = 'Device', 'Collection'; Risk = 'Change'; Confirm = 'None'; App = 'action'; AppAction = 'WindowsInstallerSource'; Description = 'Triggers the Windows Installer source list update cycle.' }
                @{ Id = 'SendUnsentStateMessages'; Icon = 'Send';   Name = 'Send Unsent State Messages';  Targets = 'Device', 'Collection'; Risk = 'Change'; Confirm = 'None'; App = 'action'; AppAction = 'SendUnsentStateMessages'; Description = 'Sends state messages the client has not yet delivered.' }
                @{ Id = 'ComplianceEvaluation'; Icon = 'Policy';      Name = 'Compliance (Baseline) Evaluation'; Targets = 'Device', 'Collection'; Risk = 'Change'; Confirm = 'None'; App = 'action'; AppAction = 'ComplianceEvaluation'; Description = 'Triggers configuration baseline evaluation.' }
                @{ Id = 'RefreshUpdateCompliance'; Icon = 'Updates';   Name = 'Refresh Update Compliance State'; Targets = 'Device', 'Collection'; Risk = 'Change'; Confirm = 'None'; App = 'action'; AppAction = 'RefreshUpdateCompliance'; Description = 'Software updates scan, deployment evaluation and state message send, in order.' }
            )
        }
        @{
            Name = 'Client Tools'
            Icon = 'ClientTools'
            Actions = @(
                @{ Id = 'RemoteSoftwareCenter'; Icon = 'Store'; Name = 'Remote Software Center'; Targets = 'Device'; Risk = 'Read'; Ui = 'Window:RemoteSoftwareCenter'; App = 'rsc'; Description = 'Software Center of the device: applications, software updates, packages and task sequences, and compliance baselines, with install and uninstall.' }
                @{ Id = 'ClientInformation'; Icon = 'Info'; Name = 'Client Information'; Targets = 'Device'; Risk = 'Read'; Ui = 'Window:ClientInformation'; App = 'client'; Description = 'Client version, site and management point, last inventory cycles, all client actions, cache contents and components.' }
                @{ Id = 'ClientHealthCheck'; Icon = 'Health';  Name = 'Run Client Health Check';   Targets = 'Device', 'Collection'; Risk = 'Change'; App = 'action'; AppAction = 'ClientHealthCheck'; Description = 'Starts the Configuration Manager Health Evaluation task on the client.' }
                @{ Id = 'ClientCache'; Icon = 'Cache';        Name = 'View Client Cache';         Targets = 'Device'; Risk = 'Read'; Ui = 'Grid'; App = 'client'; AppSection = 'Cache'; Description = 'Shows cache size, location and cached content.' }
                @{ Id = 'ClearClientCache'; Icon = 'Clear';   Name = 'Clear Client Cache';        Targets = 'Device', 'Collection'; Risk = 'Change'; App = 'action'; AppAction = 'ClearClientCache'; Description = 'Deletes cached content on the client (it is downloaded again when needed).' }
                @{ Id = 'SetClientCacheSize'; Icon = 'Sliders'; Name = 'Set Client Cache Size...';  Targets = 'Device', 'Collection'; Risk = 'Change'; App = 'action'; AppAction = 'SetClientCacheSize'; Description = 'Changes the client cache size in MB.' }
                @{ Id = 'RestartCcmExec'; Icon = 'Restart';     Name = 'Restart ConfigMgr Client Service'; Targets = 'Device'; Risk = 'Change'; App = 'action'; AppAction = 'RestartCcmExec'; Description = 'Restarts the CcmExec service.' }
                @{ Id = 'StopCcmExec'; Icon = 'Stop';        Name = 'Stop ConfigMgr Client Service'; Targets = 'Device'; Risk = 'Change'; App = 'action'; AppAction = 'StopCcmExec'; Description = 'Stops the CcmExec service (stops all client activity until it is started again).' }
                @{ Id = 'RepairClient'; Icon = 'ClientTools';       Name = 'Repair ConfigMgr Client';   Targets = 'Device', 'Collection'; Risk = 'Destructive'; App = 'action'; AppAction = 'RepairClient'; Description = 'Starts a client repair.' }
                @{ Id = 'UninstallClient'; Icon = 'Uninstall';    Name = 'Uninstall ConfigMgr Client'; Targets = 'Device', 'Collection'; Risk = 'Destructive'; App = 'action'; AppAction = 'UninstallClient'; Description = 'Uninstalls the client; the device stops being managed until it is reinstalled.' }
                @{ Id = 'ShowCollections'; Icon = 'Collections';       Name = 'Show Collections of Device'; Targets = 'Device'; Risk = 'Read'; Requires = 'SmsProvider'; Ui = 'Grid'; App = 'action'; AppAction = 'ShowCollections'; Description = 'Lists the collections the device is a member of.' }
                @{ Id = 'AddToCollection'; Icon = 'Add';       Name = 'Add to Collection...';       Targets = 'Device'; Risk = 'Change'; Requires = 'SmsProvider'; App = 'action'; AppAction = 'AddToCollection'; Description = 'Adds the device to a device collection with a direct rule.' }
                @{ Id = 'RemoveFromCollection'; Icon = 'Remove';  Name = 'Remove from Collection...';  Targets = 'Device'; Risk = 'Change'; Requires = 'SmsProvider'; App = 'action'; AppAction = 'RemoveFromCollection'; Description = 'Removes the device direct membership rule from a collection.' }
                @{ Id = 'StatusMessages'; Icon = 'Messages';        Name = 'Status Messages (last 24 h)'; Targets = 'Device'; Risk = 'Read'; Requires = 'SmsProvider'; Ui = 'Grid'; App = 'action'; AppAction = 'StatusMessages'; Description = 'Shows recent status messages for the device.' }
                @{ Id = 'CollectionSummary'; Icon = 'Collections';     Name = 'Collection Health Summary';  Targets = 'Collection'; Risk = 'Read'; Requires = 'SmsProvider'; Ui = 'Grid'; App = 'action'; AppAction = 'CollectionSummary'; Description = 'Members, clients, active clients and last membership change.' }
                @{ Id = 'ExportMembers'; Icon = 'Export';         Name = 'Export Members to CSV';      Targets = 'Collection'; Risk = 'Read'; Requires = 'SmsProvider'; App = 'action'; AppAction = 'ExportMembers'; Description = 'Writes the member list to a CSV file.' }
                @{ Id = 'ClientLogs'; Icon = 'Logs';         Name = 'Open ConfigMgr Client Logs'; Targets = 'Device'; Risk = 'Read'; App = 'action'; AppAction = 'ClientLogs'; Description = 'Opens C:\Windows\CCM\Logs.' }
            )
        }
        @{
            Name = 'Console Tools'
            Icon = 'ConsoleTools'
            Actions = @(
                @{ Id = 'WakeOnLan'; Icon = 'Wake';       Name = 'Wake-on-LAN';              Targets = 'Device', 'Collection'; Risk = 'Change'; Requires = 'SmsProvider'; App = 'action'; AppAction = 'WakeOnLan'; Description = 'Sends a magic packet using the MAC address stored in ConfigMgr.' }
                @{ Id = 'Restart'; Icon = 'Restart';         Name = 'Restart (60 s warning)';   Targets = 'Device', 'Collection'; Risk = 'Destructive'; App = 'action'; AppAction = 'Restart'; Description = 'Restarts the computer after a 60 second warning.' }
                @{ Id = 'Shutdown'; Icon = 'Power';        Name = 'Shut Down (60 s warning)'; Targets = 'Device', 'Collection'; Risk = 'Destructive'; App = 'action'; AppAction = 'Shutdown'; Description = 'Shuts the computer down after a 60 second warning.' }
                @{ Id = 'AbortShutdown'; Icon = 'Stop';   Name = 'Cancel Pending Restart/Shutdown'; Targets = 'Device', 'Collection'; Risk = 'Change'; Confirm = 'None'; App = 'action'; AppAction = 'AbortShutdown'; Description = 'Cancels a delayed restart or shutdown.' }
                @{ Id = 'GpUpdate'; Icon = 'Evaluate';        Name = 'Group Policy Update';      Targets = 'Device', 'Collection'; Risk = 'Change'; Confirm = 'None'; App = 'action'; AppAction = 'GpUpdate'; Description = 'Runs gpupdate /force.' }
                @{ Id = 'SendNotification'; Icon = 'Send'; Name = 'Send Message to User...'; Targets = 'Device', 'Collection'; Risk = 'Change'; App = 'action'; AppAction = 'SendNotification'; Description = 'Shows a message to the logged-on users.' }
                @{ Id = 'DeviceInfo'; Icon = 'Info'; Name = 'Live Device Info'; Targets = 'Device'; Risk = 'Read'; Ui = 'Grid'; App = 'sysinfo'; AppSection = 'Overview'; Description = 'Logged-on user, last boot, IP, disk, client version, pending reboot, BitLocker.' }
                @{ Id = 'Ping'; Icon = 'Ping';               Name = 'Ping / WinRM Test';       Targets = 'Device', 'Collection'; Risk = 'Read'; Ui = 'Grid'; App = 'action'; AppAction = 'Ping'; Description = 'Checks ping and WinRM reachability.' }
                @{ Id = 'Rdp'; Icon = 'RemoteTools';                Name = 'Remote Desktop (RDP)';    Targets = 'Device'; Risk = 'Read'; App = 'action'; AppAction = 'Rdp'; Description = 'Opens an RDP session.' }
                @{ Id = 'RdpAdmin'; Icon = 'RemoteTools';           Name = 'Remote Desktop (Admin Console)'; Targets = 'Device'; Risk = 'Read'; App = 'action'; AppAction = 'RdpAdmin'; Description = 'Opens an RDP admin session.' }
                @{ Id = 'RemoteShell'; Icon = 'ConsoleTools';        Name = 'Remote PowerShell';       Targets = 'Device'; Risk = 'Read'; App = 'action'; AppAction = 'RemoteShell'; Description = 'Opens an interactive PowerShell remoting session.' }
                @{ Id = 'BrowseC'; Icon = 'Folder';            Name = 'Browse C$';               Targets = 'Device'; Risk = 'Read'; App = 'action'; AppAction = 'BrowseC'; Description = 'Opens the administrative C$ share.' }
                @{ Id = 'ComputerManagement'; Icon = 'Gear'; Name = 'Computer Management';     Targets = 'Device'; Risk = 'Read'; App = 'action'; AppAction = 'ComputerManagement'; Description = 'Opens Computer Management for the device.' }
                @{ Id = 'SystemInfo'; Icon = 'Computer';         Name = 'System Information'; Targets = 'Device'; Risk = 'Read'; Ui = 'Window:SystemInfo'; App = 'sysinfo'; Description = 'Software, services, processes, updates, profiles, sessions, local admins, disks and network, with service/process/profile/software actions.' }
            )
        }
        @{
            Name = 'Dashboards'
            Icon = 'Dashboards'
            Actions = @(
                @{ Id = 'DashboardLaps'; Icon = 'Key';        Name = 'LAPS Dashboard';                 Targets = 'Device', 'Collection'; Risk = 'Read'; Requires = 'AD'; Ui = 'Window:Dashboard'; App = 'laps'; AppOnly = $true; Description = 'Which computers have a LAPS password in AD, which flavor, and whether the expiry is within policy.' }
                @{ Id = 'DashboardBitLocker'; Icon = 'Lock';   Name = 'BitLocker Compliance Dashboard'; Targets = 'Device', 'Collection'; Risk = 'Read'; Requires = 'SmsProvider'; Ui = 'Window:Dashboard'; App = 'bitlocker'; AppOnly = $true; Description = 'ConfigMgr BitLocker inventory compared with recovery keys in AD, for every device.' }
                @{ Id = 'DashboardUpdates'; Icon = 'Updates';     Name = 'Software Update Status Dashboard'; Targets = 'Device', 'Collection'; Risk = 'Read'; Requires = 'SmsProvider'; Ui = 'Window:Dashboard'; App = 'updates'; AppOnly = $true; Description = 'Update deployment compliance by deployment and by device, with a scan action.' }
                @{ Id = 'DashboardAdCleanup'; Icon = 'Directory';   Name = 'Active Directory Cleanup Dashboard'; Targets = 'Device', 'Collection'; Risk = 'Read'; Requires = 'AD', 'SmsProvider'; Ui = 'Window:Dashboard'; App = 'adcleanup'; AppOnly = $true; Description = 'Devices only in ConfigMgr, only in AD, or in both, with stale and misplaced objects.' }
                @{ Id = 'DashboardContent'; Icon = 'Cache';     Name = 'Content Distribution Dashboard'; Targets = 'Device', 'Collection'; Risk = 'Read'; Requires = 'SmsProvider'; Ui = 'Window:Dashboard'; App = 'content'; AppOnly = $true; Description = 'Distribution point health, failed and in-progress content, with redistribute.' }
                @{ Id = 'DashboardHardware'; Icon = 'Chip';    Name = 'Hardware and Firmware Audit';    Targets = 'Device', 'Collection'; Risk = 'Read'; Requires = 'SmsProvider'; Ui = 'Window:Dashboard'; App = 'hardware'; AppOnly = $true; Description = 'Devices by manufacturer, model, chassis, BIOS, Secure Boot, UEFI and TPM.' }
                @{ Id = 'AzrHome';              Name = 'AZR Tools Home and Settings';    Targets = 'Device', 'Collection'; Risk = 'Read'; Ui = 'Window:Dashboard'; App = 'home'; AppOnly = $true; Icon = 'Azr'; Description = 'The AZR Tools welcome page: install information, site settings, and the dashboards.' }
            )
        }
        @{
            Name = 'Security Tools'
            Icon = 'SecurityTools'
            Actions = @(
                @{ Id = 'BitLockerDetail'; Icon = 'Lock';      Name = 'BitLocker Details';              Targets = 'Device'; Risk = 'Read'; Ui = 'Grid'; App = 'security'; AppSection = 'BitLocker'; Description = 'Volumes, protection state, encryption method and protector types.' }
                @{ Id = 'BitLockerRecoveryKey'; Icon = 'Key'; Name = 'BitLocker Recovery Key...';      Targets = 'Device'; Risk = 'Secret'; Requires = 'AD', 'Graph'; Ui = 'Window:Secret'; App = 'bitlocker-key'; Description = 'Looks up recovery keys in Active Directory and Entra ID. Asks for a reason and is audited.' }
                @{ Id = 'LapsStatus'; Icon = 'Key';           Name = 'LAPS Status';                    Targets = 'Device', 'Collection'; Risk = 'Read'; Requires = 'AD'; Ui = 'Grid'; App = 'action'; AppAction = 'LapsStatus'; Description = 'LAPS flavor, account, last change and expiry. No passwords.' }
                @{ Id = 'LapsPassword'; Icon = 'Key';         Name = 'LAPS Password...';               Targets = 'Device'; Risk = 'Secret'; Requires = 'AD', 'Graph'; Ui = 'Window:Secret'; App = 'laps-password'; Description = 'Shows the local administrator password. Asks for a reason and is audited.' }
                @{ Id = 'LapsRotate'; Icon = 'Evaluate';           Name = 'Force LAPS Password Rotation';   Targets = 'Device'; Risk = 'Change'; Requires = 'AD'; App = 'action'; AppAction = 'LapsRotate'; Description = 'Sets the LAPS expiry to now so the client rotates the password.' }
                @{ Id = 'WindowsSecurity'; Icon = 'SecurityTools';      Name = 'Remote Windows Security';      Targets = 'Device'; Risk = 'Read'; Ui = 'Window:WindowsSecurity'; App = 'security'; Description = 'Defender, firewall, Device Guard, Secure Boot, TPM and BitLocker state.' }
                @{ Id = 'LocalAdmins'; Icon = 'Users';          Name = 'Local Administrators';           Targets = 'Device', 'Collection'; Risk = 'Read'; Ui = 'Grid'; App = 'sysinfo'; AppSection = 'Local Administrators'; BulkAction = 'LocalAdmins'; Description = 'Members of the local Administrators group.' }
                @{ Id = 'BitLockerCompliance'; Icon = 'Lock';  Name = 'BitLocker Compliance (live)';    Targets = 'Collection'; Risk = 'Read'; Requires = 'AD'; Ui = 'Grid'; App = 'action'; AppAction = 'BitLockerCompliance'; Description = 'OS volume protection, recovery protector and AD key escrow per member.' }
            )
        }
        @{
            Name = 'Remote Tools'
            Icon = 'RemoteTools'
            Actions = @(
                @{ Id = 'Services'; Icon = 'Gear';           Name = 'View Services';           Targets = 'Device'; Risk = 'Read'; Ui = 'Grid'; App = 'sysinfo'; AppSection = 'Services'; Description = 'Lists services in a grid.' }
                @{ Id = 'RemoteFileExplorer'; Icon = 'Folder'; Name = 'Remote File Explorer';    Targets = 'Device'; Risk = 'Read'; Ui = 'Window:FileExplorer'; App = 'files'; Description = 'Browse the device through its admin shares: open, download, upload, rename and delete files, with the client logs one click away.' }
                @{ Id = 'RemoteRegistry'; Icon = 'Registry';     Name = 'Remote Registry';         Targets = 'Device'; Risk = 'Read'; Ui = 'Window:Registry'; App = 'registry'; Description = 'Browse and edit the device registry over CIM: values, new keys and values, delete.' }
                @{ Id = 'EventLog'; Icon = 'Logs';           Name = 'Event Viewer';            Targets = 'Device'; Risk = 'Read'; Ui = 'Grid'; App = 'events'; Description = 'System, Application, Security and Setup events filtered by level and time, plus every other log on the device.' }
            )
        }
        @{
            Name = 'User Tools'
            Icon = 'UserTools'
            Actions = @(
                @{ Id = 'UserInformation'; Icon = 'User'; Name = 'User Information'; Targets = 'User'; Risk = 'Read'; Ui = 'Window:UserInformation'; App = 'user'; AppOnly = $true; Description = 'Account state from Active Directory, with unlock, enable, disable and expire password.' }
                @{ Id = 'UserGroups'; Icon = 'Users';      Name = 'Group Memberships'; Targets = 'User'; Risk = 'Read'; Requires = 'AD'; Ui = 'Grid'; App = 'user'; AppSection = 'Groups'; AppOnly = $true; Description = 'Active Directory groups the user is a member of.' }
                @{ Id = 'UserDevices'; Icon = 'Computer';     Name = 'Primary Devices'; Targets = 'User'; Risk = 'Read'; Requires = 'SmsProvider'; Ui = 'Grid'; App = 'user'; AppSection = 'Devices'; AppOnly = $true; Description = 'Devices ConfigMgr records as primary devices of the user.' }
                @{ Id = 'UserCollections'; Icon = 'Collections'; Name = 'User Collections'; Targets = 'User'; Risk = 'Read'; Requires = 'SmsProvider'; Ui = 'Grid'; App = 'user'; AppSection = 'Collections'; AppOnly = $true; Description = 'User collections the user is in, with add to collection.' }
                @{ Id = 'UnlockUser'; Icon = 'Unlock';          Name = 'Unlock Account';                       Targets = 'User'; Risk = 'Change'; Requires = 'AD'; App = 'action'; AppAction = 'UnlockUser'; AppOnly = $true; Description = 'Unlocks the Active Directory account.' }
                @{ Id = 'EnableUser'; Icon = 'Check';          Name = 'Enable Account';                       Targets = 'User'; Risk = 'Change'; Requires = 'AD'; App = 'action'; AppAction = 'EnableUser'; AppOnly = $true; Description = 'Enables a disabled Active Directory account.' }
                @{ Id = 'DisableUser'; Icon = 'Block';         Name = 'Disable Account';                      Targets = 'User'; Risk = 'Destructive'; Requires = 'AD'; App = 'action'; AppAction = 'DisableUser'; AppOnly = $true; Description = 'Disables the Active Directory account.' }
                @{ Id = 'ExpireUserPassword'; Icon = 'Clock';  Name = 'Require Password Change at Next Logon'; Targets = 'User'; Risk = 'Change'; Requires = 'AD'; App = 'action'; AppAction = 'ExpireUserPassword'; AppOnly = $true; Description = 'Forces a password change at the next sign-in.' }
            )
        }
        @{
            Name = 'Application Tools'
            Icon = 'ApplicationTools'
            Actions = @(
                @{ Id = 'ApplicationDeployments'; Icon = 'Deploy'; Name = 'Deployments'; Targets = 'Application'; Risk = 'Read'; Ui = 'Window:ApplicationDeployments'; App = 'app'; AppOnly = $true; Description = 'Where the application is deployed and how many devices installed it, are in progress, failed or are unknown.' }
                @{ Id = 'ApplicationDistribution'; Icon = 'Cache'; Name = 'Content Distribution'; Targets = 'Application'; Risk = 'Read'; Requires = 'SmsProvider'; Ui = 'Grid'; App = 'app'; AppSection = 'Distribution'; AppOnly = $true; Description = 'Which distribution points have the application content and in what state, with redistribute.' }
            )
        }
        @{
            Name = 'Distribution Point Tools'
            Icon = 'DistributionPointTools'
            Actions = @(
                @{ Id = 'DistributionPointContent'; Icon = 'Server'; Name = 'Content on this Distribution Point'; Targets = 'DistributionPoint'; Risk = 'Read'; Ui = 'Window:DistributionPointContent'; App = 'dp'; AppOnly = $true; Description = 'All content on the distribution point with its state, failed items first, and a redistribute action.' }
                @{ Id = 'DistributionPointFailed'; Icon = 'Warning'; Name = 'Failed Content'; Targets = 'DistributionPoint'; Risk = 'Read'; Requires = 'SmsProvider'; Ui = 'Grid'; App = 'dp'; AppSection = 'Failed'; AppOnly = $true; Description = 'Only the content that failed or is retrying on this distribution point.' }
                @{ Id = 'RedistributeFailed'; Icon = 'Evaluate'; Name = 'Redistribute Failed Content'; Targets = 'DistributionPoint'; Risk = 'Change'; Requires = 'SmsProvider'; App = 'action'; AppAction = 'RedistributeFailed'; AppOnly = $true; Description = 'Asks ConfigMgr to redistribute every failed package to this distribution point.' }
            )
        }
        @{
            Name = 'Kiosk Tools'
            Icon = 'KioskTools'
            Actions = @(
                @{ Id = 'KioskManager'; Icon = 'KioskTools'; Name = 'Kiosk Manager'; Targets = 'Device'; Risk = 'Change'; Ui = 'Window:KioskManager'; App = 'kiosk'; AppOnly = $true; Description = 'Unified Write Filter: turn it on or off, protect volumes, manage file and registry exclusions, restart the device.' }
            )
        }
        @{
            Name = 'Automation Tools'
            Icon = 'AutomationTools'
            Actions = @(
                @{ Id = 'Workflows'; Icon = 'AutomationTools'; Name = 'Workflows'; Targets = 'Device'; Risk = 'Change'; Ui = 'Window:Workflows'; App = 'workflows'; AppOnly = $true; Description = 'Build a list of steps, try it as a dry run and run it on this device or a list of devices. The device name is filled in.' }
            )
        }
    )
}
