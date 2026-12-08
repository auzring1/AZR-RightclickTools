function New-AZRCimSession {
    <#
    .SYNOPSIS
        Opens a CIM session to a computer, trying WSMan first and falling back to DCOM (or the other way round with -Protocol Dcom).
        When no -Credential is given the DefaultCredentialName setting (if any) is used.
    .PARAMETER Protocol
        Auto: WSMan, then DCOM. Dcom: DCOM only. Wsman: WSMan only. A DCOM session is encrypted (packet privacy) and does not
        connect until the first call, so a device that blocks RPC shows up on that call and not here.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$ComputerName,
        [pscredential]$Credential,
        [ValidateSet('Auto', 'Dcom', 'Wsman')][string]$Protocol = 'Auto'
    )
    if (-not $Credential) { $Credential = Get-AZRDefaultCredential }
    $common = @{ ComputerName = $ComputerName; ErrorAction = 'Stop' }
    if ($Credential) { $common.Credential = $Credential }
    if ($Protocol -eq 'Dcom') {
        return (New-CimSession @common -SessionOption (New-CimSessionOption -Protocol Dcom) -OperationTimeoutSec 30)
    }
    try {
        New-CimSession @common -OperationTimeoutSec 30
    }
    catch {
        if ($Protocol -eq 'Wsman') { throw }
        Write-AZRLog -Level Warn -Message "WSMan CIM session to $ComputerName failed ($($_.Exception.Message)); trying DCOM."
        $opt = New-CimSessionOption -Protocol Dcom
        New-CimSession @common -SessionOption $opt -OperationTimeoutSec 30
    }
}

function Close-AZRCimSession {
    param($Session)
    try { if ($Session) { Remove-CimSession -CimSession $Session -ErrorAction SilentlyContinue } } catch { Write-Verbose "Session close failed: $_" }
}

function Test-AZRWmiRefusal {
    <# True when the message means the device refused the caller (not "not found" or "unreachable"). #>
    param([string]$Message)
    $Message -match 'denied|0x80041003|0x80070005|0x8004101e'
}

function Invoke-AZRWithCimSession {
    <#
    .SYNOPSIS
        Runs a script block with a CIM session, always disposing the session.
    .PARAMETER PreferDcom
        For namespaces that refuse WinRM callers but accept an encrypted DCOM session (BitLocker, the ConfigMgr client cache):
        DCOM is tried first. Either way, when the device refuses the caller over one protocol the whole script block is run once
        more over the other, and if both refuse the error names both.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$ComputerName,
        [Parameter(Mandatory)][scriptblock]$ScriptBlock,
        [pscredential]$Credential,
        [switch]$PreferDcom
    )
    $first = if ($PreferDcom) { 'Dcom' } else { 'Auto' }
    $session = New-AZRCimSession -ComputerName $ComputerName -Credential $Credential -Protocol $first
    $firstProtocol = if ($PreferDcom) { 'DCOM' } else { 'WinRM' }
    try { return (& $ScriptBlock $session) }
    catch {
        $firstError = $_.Exception.Message
        $retryable = (Test-AZRWmiRefusal -Message $firstError) -or ($PreferDcom -and $firstError -match 'RPC server|0x800706BA')
        if (-not $retryable) { throw }
        Write-AZRLog -Level Warn -Message "$firstProtocol call to $ComputerName failed ($firstError); trying the other protocol."
    }
    finally { Close-AZRCimSession -Session $session }

    $otherProtocol = if ($PreferDcom) { 'WinRM' } else { 'DCOM' }
    $second = $null
    try {
        $second = New-AZRCimSession -ComputerName $ComputerName -Credential $Credential -Protocol $(if ($PreferDcom) { 'Wsman' } else { 'Dcom' })
        & $ScriptBlock $second
    }
    catch {
        throw "${firstProtocol}: ${firstError} | ${otherProtocol}: $($_.Exception.Message). The account needs local administrator rights and remote WMI access on $ComputerName; this part of WMI can also be restricted by the device's own WMI namespace security."
    }
    finally { Close-AZRCimSession -Session $second }
}

# Thin wrappers around the CIM cmdlets so every remote read/write funnels through two functions
# (easy to mock in tests, one place to add logging or throttling later).
function Get-AZRCim {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]$Session,
        [Parameter(Mandatory)][string]$ClassName,
        [string]$Namespace = 'root\cimv2',
        [string]$Filter
    )
    $p = @{ CimSession = $Session; Namespace = $Namespace; ClassName = $ClassName; ErrorAction = 'Stop' }
    if ($Filter) { $p.Filter = $Filter }
    Get-CimInstance @p
}

function Invoke-AZRCim {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]$Session,
        [Parameter(Mandatory)][string]$ClassName,
        [Parameter(Mandatory)][string]$MethodName,
        [string]$Namespace = 'root\cimv2',
        [hashtable]$Arguments = @{}
    )
    Invoke-CimMethod -CimSession $Session -Namespace $Namespace -ClassName $ClassName -MethodName $MethodName -Arguments $Arguments -ErrorAction Stop
}

function Get-AZRCimQuery {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]$Session,
        [Parameter(Mandatory)][string]$Query,
        [string]$Namespace = 'root\cimv2'
    )
    Get-CimInstance -CimSession $Session -Namespace $Namespace -Query $Query -ErrorAction Stop
}

function Get-AZRCimAssociated {
    [CmdletBinding()]
    param([Parameter(Mandatory)]$Session, [Parameter(Mandatory)]$InputObject, [Parameter(Mandatory)][string]$Association)
    Get-CimAssociatedInstance -CimSession $Session -InputObject $InputObject -Association $Association -ErrorAction Stop
}

function Set-AZRCimProperty {
    [CmdletBinding()]
    param([Parameter(Mandatory)]$Session, [Parameter(Mandatory)]$InputObject, [Parameter(Mandatory)][hashtable]$Property)
    Set-CimInstance -CimSession $Session -InputObject $InputObject -Property $Property -ErrorAction Stop
}

function Remove-AZRCimInstance {
    [CmdletBinding()]
    param([Parameter(Mandatory)]$Session, [Parameter(Mandatory)]$InputObject)
    Remove-CimInstance -CimSession $Session -InputObject $InputObject -ErrorAction Stop
}

function Invoke-AZRCimOnInstance {
    <# Calls a method on a CIM instance (e.g. Win32_UserProfile.Delete, Win32_Process.Terminate). #>
    [CmdletBinding()]
    param([Parameter(Mandatory)]$Session, [Parameter(Mandatory)]$InputObject, [Parameter(Mandatory)][string]$MethodName, [hashtable]$Arguments = @{})
    Invoke-CimMethod -CimSession $Session -InputObject $InputObject -MethodName $MethodName -Arguments $Arguments -ErrorAction Stop
}

# Remote registry through the StdRegProv CIM class: no Remote Registry service and no extra firewall rule needed.
function Invoke-AZRReg {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]$Session,
        [Parameter(Mandatory)][ValidateSet('EnumKey', 'EnumValues', 'GetStringValue', 'GetDWORDValue', 'DeleteKey')][string]$Method,
        [Parameter(Mandatory)][string]$SubKey,
        [string]$ValueName
    )
    $regArgs = @{ hDefKey = [uint32]2147483650; sSubKeyName = $SubKey }   # HKEY_LOCAL_MACHINE
    if ($ValueName) { $regArgs.sValueName = $ValueName }
    Invoke-AZRCim -Session $Session -Namespace 'root\default' -ClassName StdRegProv -MethodName $Method -Arguments $regArgs
}

function Get-AZRRegSubKey {
    param($Session, [string]$SubKey)
    $r = Invoke-AZRReg -Session $Session -Method EnumKey -SubKey $SubKey
    if ($r.ReturnValue -eq 0 -and $r.sNames) { @($r.sNames) } else { @() }
}

function Get-AZRRegString {
    param($Session, [string]$SubKey, [string]$ValueName)
    $r = Invoke-AZRReg -Session $Session -Method GetStringValue -SubKey $SubKey -ValueName $ValueName
    if ($r.ReturnValue -eq 0) { $r.sValue } else { $null }
}

function Get-AZRRegDword {
    param($Session, [string]$SubKey, [string]$ValueName)
    $r = Invoke-AZRReg -Session $Session -Method GetDWORDValue -SubKey $SubKey -ValueName $ValueName
    if ($r.ReturnValue -eq 0) { $r.uValue } else { $null }
}
