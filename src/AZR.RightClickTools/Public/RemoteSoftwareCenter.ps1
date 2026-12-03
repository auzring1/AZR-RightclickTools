# Remote Software Center: the Software Center of a remote device, read and driven through root\ccm\ClientSDK
# (applications, software updates, packages and task sequences) and root\ccm\dcm (configuration baselines).

function Get-AZRRscApplication {
    <# Applications the user/device can see in Software Center, with install state. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$ComputerName, [pscredential]$Credential)
    $null = Assert-AZRComputerName -ComputerName $ComputerName
    Invoke-AZRWithCimSession -ComputerName $ComputerName -Credential $Credential -ScriptBlock {
        param($s)
        Get-AZRCim -Session $s -Namespace 'root\ccm\ClientSDK' -ClassName CCM_Application | ForEach-Object {
            [pscustomobject]@{
                Name = $_.Name; Publisher = $_.Publisher; Version = $_.SoftwareVersion
                InstallState = (ConvertTo-AZRApplicationInstallState -Value $_.InstallState)
                Evaluation = (ConvertTo-AZREvaluationState -Code $_.EvaluationState)
                Deadline = $_.Deadline
                Id = $_.Id; Revision = $_.Revision; Scope = $(if ($_.IsMachineTarget) { 'Device' } else { 'User' })
            }
        } | Sort-Object Name
    }
}

function Get-AZRRscUpdate {
    <# Software updates known to the client (CCM_SoftwareUpdate). #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$ComputerName, [pscredential]$Credential)
    $null = Assert-AZRComputerName -ComputerName $ComputerName
    Invoke-AZRWithCimSession -ComputerName $ComputerName -Credential $Credential -ScriptBlock {
        param($s)
        Get-AZRCim -Session $s -Namespace 'root\ccm\ClientSDK' -ClassName CCM_SoftwareUpdate | ForEach-Object {
            [pscustomobject]@{
                Name = $_.Name; Article = $_.ArticleID; Publisher = $_.Publisher
                State = (ConvertTo-AZREvaluationState -Code $_.EvaluationState); Percent = $_.PercentComplete
                Deadline = $_.Deadline; UpdateId = $_.UpdateID
            }
        } | Sort-Object Name
    }
}

function Get-AZRRscProgram {
    <# Packages, programs and task sequences advertised to the device (CCM_Program). #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$ComputerName, [pscredential]$Credential)
    $null = Assert-AZRComputerName -ComputerName $ComputerName
    Invoke-AZRWithCimSession -ComputerName $ComputerName -Credential $Credential -ScriptBlock {
        param($s)
        Get-AZRCim -Session $s -Namespace 'root\ccm\ClientSDK' -ClassName CCM_Program | ForEach-Object {
            [pscustomobject]@{
                Name = $_.Name; PackageId = $_.PackageID; Program = $_.ProgramID
                LastRun = $_.LastRunTimestamp; LastResult = $_.LastRunStatus; Description = $_.Description
            }
        } | Sort-Object Name
    }
}

function Get-AZRRscCompliance {
    <# Configuration baselines assigned to the device (SMS_DesiredConfiguration). #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$ComputerName, [pscredential]$Credential)
    $null = Assert-AZRComputerName -ComputerName $ComputerName
    Invoke-AZRWithCimSession -ComputerName $ComputerName -Credential $Credential -ScriptBlock {
        param($s)
        Get-AZRCim -Session $s -Namespace 'root\ccm\dcm' -ClassName SMS_DesiredConfiguration | ForEach-Object {
            [pscustomobject]@{ Name = $_.DisplayName; Version = $_.Version; Status = (ConvertTo-AZRBaselineStatus -Code $_.Status); LastEvaluated = $_.LastEvalTime }
        } | Sort-Object Name
    }
}

function Invoke-AZRRscApplicationAction {
    <# Install or Uninstall an application through CCM_Application (the same call Software Center makes). #>
    [CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'High')]
    param(
        [Parameter(Mandatory)][string]$ComputerName,
        [Parameter(Mandatory)][ValidateSet('Install', 'Uninstall')][string]$Action,
        [Parameter(Mandatory)][ValidatePattern('^[A-Za-z0-9_\-\.\{\}/]{1,200}$')][string]$Id,
        [Parameter(Mandatory)][ValidatePattern('^[0-9]{1,9}$')][string]$Revision,
        [bool]$IsMachineTarget = $true,
        [pscredential]$Credential
    )
    $null = Assert-AZRComputerName -ComputerName $ComputerName
    $row = [ordered]@{ ComputerName = $ComputerName; Action = "$Action application $Id"; Success = $false; Message = '' }
    if ($PSCmdlet.ShouldProcess("$ComputerName application $Id", $Action)) {
        try {
            Invoke-AZRWithCimSession -ComputerName $ComputerName -Credential $Credential -ScriptBlock {
                param($s)
                $r = Invoke-AZRCim -Session $s -Namespace 'root\ccm\ClientSDK' -ClassName CCM_Application -MethodName $Action -Arguments @{
                    EnforcePreference = [uint32]0; Id = $Id; IsMachineTarget = $IsMachineTarget; IsRebootIfNeeded = $false; Priority = 'High'; Revision = $Revision
                }
                if ($r.ReturnValue -ne 0) { throw "$Action returned $($r.ReturnValue)" }
            }
            $row.Success = $true; $row.Message = 'Requested'
            Write-AZRLog -Message "$Action application $Id on $ComputerName"
        }
        catch { $row.Message = $_.Exception.Message }
    }
    [pscustomobject]$row
}

function Install-AZRRscUpdate {
    <# Starts installation of the given software updates (by UpdateID) through CCM_SoftwareUpdatesManager. #>
    [CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'High')]
    param(
        [Parameter(Mandatory)][string]$ComputerName,
        [Parameter(Mandatory)][ValidatePattern('^[0-9A-Fa-f\-]{36}$')][string[]]$UpdateId,
        [pscredential]$Credential
    )
    $null = Assert-AZRComputerName -ComputerName $ComputerName
    $row = [ordered]@{ ComputerName = $ComputerName; Action = "Install $(@($UpdateId).Count) update(s)"; Success = $false; Message = '' }
    if ($PSCmdlet.ShouldProcess("$ComputerName", $row.Action)) {
        try {
            Invoke-AZRWithCimSession -ComputerName $ComputerName -Credential $Credential -ScriptBlock {
                param($s)
                $ids = @($UpdateId)
                $all = @(Get-AZRCim -Session $s -Namespace 'root\ccm\ClientSDK' -ClassName CCM_SoftwareUpdate)
                $pick = @($all | Where-Object { $_.UpdateID -in $ids })
                if (-not $pick) { throw 'None of the selected updates is known to the client any more. Refresh the list.' }
                $r = Invoke-AZRCim -Session $s -Namespace 'root\ccm\ClientSDK' -ClassName CCM_SoftwareUpdatesManager -MethodName InstallUpdates -Arguments @{ CCMUpdates = [ciminstance[]]$pick }
                if ($r.ReturnValue -ne 0) { throw "InstallUpdates returned $($r.ReturnValue)" }
            }
            $row.Success = $true; $row.Message = 'Requested'
            Write-AZRLog -Message "Install updates ($(@($UpdateId).Count)) on $ComputerName"
        }
        catch { $row.Message = $_.Exception.Message }
    }
    [pscustomobject]$row
}

function Show-AZRRemoteSoftwareCenter {
    <#
    .SYNOPSIS
        Opens the Remote Software Center window for a device: Applications, Software Updates, Task Sequences and
        Packages, Compliance. Install and uninstall act on the selected rows after confirmation and are audited.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$ComputerName)
    $null = Assert-AZRComputerName -ComputerName $ComputerName
    $tabs = @(
        @{ Name = 'Applications'; Loader = [scriptblock]::Create("Get-AZRRscApplication -ComputerName '$ComputerName'") }
        @{ Name = 'Software Updates'; Loader = [scriptblock]::Create("Get-AZRRscUpdate -ComputerName '$ComputerName'") }
        @{ Name = 'Packages and Task Sequences'; Loader = [scriptblock]::Create("Get-AZRRscProgram -ComputerName '$ComputerName'") }
        @{ Name = 'Compliance'; Loader = [scriptblock]::Create("Get-AZRRscCompliance -ComputerName '$ComputerName'") }
    )
    $actions = @(
        @{ Tab = 'Applications'; Name = 'Install'; NeedsSelection = $true; Risk = 'Change'
            Script = [scriptblock]::Create("param(`$r) Invoke-AZRRscApplicationAction -ComputerName '$ComputerName' -Action Install -Id `$r.Id -Revision `$r.Revision -IsMachineTarget (`$r.Scope -eq 'Device') -Confirm:`$false | Assert-AZRRowSuccess") }
        @{ Tab = 'Applications'; Name = 'Uninstall'; NeedsSelection = $true; Risk = 'Destructive'
            Script = [scriptblock]::Create("param(`$r) Invoke-AZRRscApplicationAction -ComputerName '$ComputerName' -Action Uninstall -Id `$r.Id -Revision `$r.Revision -IsMachineTarget (`$r.Scope -eq 'Device') -Confirm:`$false | Assert-AZRRowSuccess") }
        @{ Tab = 'Software Updates'; Name = 'Install selected'; NeedsSelection = $true; Risk = 'Change'
            Script = [scriptblock]::Create("param(`$r) Install-AZRRscUpdate -ComputerName '$ComputerName' -UpdateId `$r.UpdateId -Confirm:`$false | Assert-AZRRowSuccess") }
    )
    Show-AZRWindow -Title "Remote Software Center: $ComputerName" -Tab $tabs -Action $actions -Target @($ComputerName) -Subtitle "Software Center view of $ComputerName (applications, updates, task sequences, compliance)"
}
