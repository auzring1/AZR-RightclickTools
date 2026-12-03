# Pure helpers for the Remote Software Center (state code mapping) and window action results.

function ConvertTo-AZREvaluationState {
    <# CCM_SoftwareUpdate / CCM_Application EvaluationState code to readable text. #>
    [CmdletBinding()]
    param($Code)
    $map = @{
        0 = 'None'; 1 = 'Available'; 2 = 'Submitted'; 3 = 'Detecting'; 4 = 'Pre-download'; 5 = 'Downloading'; 6 = 'Waiting to install'
        7 = 'Installing'; 8 = 'Pending soft reboot'; 9 = 'Pending hard reboot'; 10 = 'Waiting for reboot'; 11 = 'Verifying'
        12 = 'Install complete'; 13 = 'Error'; 14 = 'Waiting retry'; 15 = 'Waiting for install window'; 16 = 'Waiting user logon'
        17 = 'Waiting user logoff'; 18 = 'Waiting job user logon'; 19 = 'Waiting user reconnect'; 20 = 'Waiting user logoff'
        21 = 'Waiting job user logon'; 22 = 'Waiting user reconnect'; 23 = 'Waiting for service window'; 24 = 'Waiting for update'
        25 = 'Waiting for retry'; 26 = 'Waiting for reboot'; 27 = 'Download complete'
    }
    if ($null -eq $Code) { return $null }
    $key = [int]$Code
    if ($map.ContainsKey($key)) { $map[$key] } else { "State $key" }
}

function ConvertTo-AZRApplicationInstallState {
    [CmdletBinding()]
    param($Value)
    if ($null -eq $Value -or $Value -eq '') { return 'Unknown' }
    switch -Regex ([string]$Value) {
        '^Installed$' { 'Installed'; break }
        '^NotInstalled$' { 'Not installed'; break }
        '^(Unknown|)$' { 'Unknown'; break }
        default { ([string]$Value -creplace '([a-z])([A-Z])', '$1 $2') }
    }
}

function ConvertTo-AZRBaselineStatus {
    <# SMS_DesiredConfiguration.Status. Values follow the DCM compliance state enumeration; unknown codes stay visible. #>
    [CmdletBinding()]
    param($Code)
    if ($null -eq $Code) { return 'Unknown' }
    switch ([int]$Code) { 0 { 'Non-compliant' } 1 { 'Compliant' } 2 { 'Submitted' } 3 { 'Unknown' } 4 { 'Detecting' } 5 { 'Not evaluated' } default { "Status $Code" } }
}

function Assert-AZRRowSuccess {
    <# Throws the row message when an action result row reports failure, so window actions show the error. #>
    param([Parameter(ValueFromPipeline)]$Row)
    process { if ($Row -and -not $Row.Success) { throw $Row.Message } }
}

