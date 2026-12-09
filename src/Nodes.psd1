# Console nodes the generator can add the AZR menu to.
# Guid         : folder name under <Console>\XmlStorage\Extensions\Actions. $null = node not discovered yet (skipped).
# TargetArgs   : launcher arguments that pass the selected object. Every ##SUB:x## used must be listed in Placeholders.
# Placeholders : substitution names this node supports on the console version we verified. Run
#                tools\Get-AZRConsoleNodes.ps1 on a console to list what your version ships.
# Verified     : $true only after a lab check on a real console; the GUIDs below come from published community
#                examples and are still assumptions (see docs\ARCHITECTURE.md).
@{
    Device = @{
        Guid         = 'ed9dee86-eadd-4ac8-82a1-7234a4646e62'
        Verified     = $false
        TargetArgs   = '-ComputerName "##SUB:Name##"'
        Placeholders = @('Name', 'ResourceID', '__Server', '__Namespace')
    }
    Collection = @{
        Guid         = '3fd01cd1-9e01-461e-92cd-94866b8d1f39'
        Verified     = $false
        TargetArgs   = '-CollectionId "##SUB:CollectionID##"'
        Placeholders = @('CollectionID', 'Name', '__Server', '__Namespace')
        # AZR.exe runs the action on every member and shows one result row per device. Quick actions (--page action) and the dashboards (which ignore the collection) work on a collection.
        AppArgs      = '--page {0} --collection "##SUB:CollectionID##" --server "##SUB:__Server##" --namespace "##SUB:__Namespace##"'
        AppPages     = @('action', 'laps', 'bitlocker', 'updates', 'adcleanup', 'content', 'hardware', 'home')
    }
    # Nodes found with tools\Get-AZRConsoleNodes.ps1 on Austin's console (2026-12-07). The folder exists on that console and the
    # node kind was inferred from the menu entries other extensions already have on it, so Verified stays $false until a
    # right-click on the real node shows the AZR menu. AlsoGuids are further folders for the same kind of node (the console
    # keeps one per view). The user, application and DP placeholders are candidates: a console fills in the ones that exist
    # and leaves the others as literal text, and AZR.exe uses the first filled-in value (see LaunchOptions).
    User              = @{ Guid = 'a2560e1f-dd80-4280-8e8e-cbd9c6794ba7'; AlsoGuids = @('baaa6910-892f-4d20-9082-b392e5a28a53'); Verified = $false; TargetArgs = $null
                           Placeholders = @('UniqueUserName', 'Name', '__Server', '__Namespace')
                           AppArgs = '--page {0} --user "##SUB:UniqueUserName##" --user "##SUB:Name##" --server "##SUB:__Server##" --namespace "##SUB:__Namespace##"' }
    UserCollection    = @{ Guid = '34446c89-5a0d-4287-88e5-9c87d832a946'; AlsoGuids = @('9270f88a-b739-4e3a-9fea-5a2af31154b2'); Verified = $false; TargetArgs = $null; Placeholders = @() }
    Application       = @{ Guid = '968164ab-af86-459c-b89e-d3a49c05d367'; Verified = $false; TargetArgs = $null
                           Placeholders = @('LocalizedDisplayName', 'Name', '__Server', '__Namespace')
                           AppArgs = '--page {0} --app "##SUB:LocalizedDisplayName##" --app "##SUB:Name##" --server "##SUB:__Server##" --namespace "##SUB:__Namespace##"' }
    DistributionPoint = @{ Guid = 'aaf6fdee-9cf8-419c-8a5d-b4c4ab66dd55'; AlsoGuids = @('d8718784-99d5-4449-bc28-a26631fafc07'); Verified = $false; TargetArgs = $null
                           Placeholders = @('ServerName', 'Name', '__Server', '__Namespace')
                           AppArgs = '--page {0} --dp "##SUB:ServerName##" --dp "##SUB:Name##" --server "##SUB:__Server##" --namespace "##SUB:__Namespace##"' }
    # Still unknown: GUIDs are discovered with the tool; until Guid is set the generator writes nothing for the node.
    SoftwareUpdate    = @{ Guid = $null; Planned = $true; Verified = $false; TargetArgs = $null; Placeholders = @() }
    DPGroup           = @{ Guid = $null; Planned = $true; Verified = $false; TargetArgs = $null; Placeholders = @() }
}
