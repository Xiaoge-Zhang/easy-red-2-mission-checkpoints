param(
    [Parameter(Mandatory)][string]$GameRoot,
    [Parameter(Mandatory)][string]$Plugin
)
$ErrorActionPreference = 'Stop'
[void][Reflection.Assembly]::LoadFrom((Join-Path $GameRoot 'BepInEx\core\Mono.Cecil.dll'))

# Read metadata only. No plugin or game code runs in the verifier.
function Assert-CheckpointHook($owner, $method, $target, $handler, $callback, $names, [bool]$prefix) {
    $gameMethods = @($api.GetType($owner).Methods | Where-Object Name -CEQ $method)
    $handlers = @($bridge.Methods | Where-Object Name -CEQ $handler)
    if ($gameMethods.Count -ne 1 -or $gameMethods[0].FullName -cne $target -or
        $gameMethods[0].IsStatic -ne ($owner -in 'Pause','Lua_API','ResourcesManager') -or
        ($method -eq 'Unpack' -and !$gameMethods[0].Parameters[0].IsOut)) {
        throw "Missing, ambiguous or incompatible game method $owner.$method"
    }
    if ($handlers.Count -ne 1 -or !$handlers[0].IsStatic -or
        $handlers[0].FullName -cne $callback -or
        (($handlers[0].Parameters | ForEach-Object Name) -join ',') -cne $names) {
        throw "Incompatible Harmony callback $handler"
    }
    # Plugin.Load passes typeof(owner), target name, handler name and prefix flag to Hook.
    $calls = @($hooks | Where-Object {
        $i = $il.IndexOf($_)
        $il[$i-5].Operand.FullName -ceq $owner -and
        $il[$i-3].Operand -ceq $method -and
        $il[$i-2].Operand -ceq $handler -and
        $il[$i-1].OpCode.Name -ceq ('ldc.i4.' + [int]$prefix)
    })
    if ($calls.Count -ne 1) { throw "Incorrect patch registration for $owner.$method" }
}

$mod = [Mono.Cecil.ModuleDefinition]::ReadModule($Plugin)
try {
    $api = [Mono.Cecil.ModuleDefinition]::ReadModule((Join-Path $GameRoot 'BepInEx\interop\Assembly-CSharp.dll'))
    $identity = $mod.Assembly.Name
    $info = $mod.Assembly.CustomAttributes | Where-Object { $_.AttributeType.FullName -eq 'System.Reflection.AssemblyInformationalVersionAttribute' }
    if ($info.ConstructorArguments[0].Value -cne '0.1.0-beta.1') {
        throw 'Expected the Public Beta 1 build'
    }
    $entry = $mod.GetType('ER2MissionCheckpoints.Plugin')
    $bridge = $mod.GetType('ER2MissionCheckpoints.GameBridge')
    $attr = $entry.CustomAttributes | Where-Object { $_.AttributeType.FullName -eq 'BepInEx.BepInPlugin' }
    if ($identity.Name -cne 'ER2MissionCheckpoints' -or $identity.Version.ToString() -ne '0.1.0.0' -or
        ($attr.ConstructorArguments.Value -join '|') -cne 'er2.mission.checkpoints|Mission Checkpoints|0.1.0') {
        throw 'Unexpected assembly identity or BepInEx plugin metadata'
    }
    if ($mod.AssemblyReferences.Name -match 'Artillery' -or $entry.CustomAttributes.AttributeType.FullName -contains 'BepInEx.BepInDependency') {
        throw 'Checkpoint plugin must remain independent'
    }
    if ($mod.AssemblyReferences.Name -match '^Unity(Engine\.InputLegacyModule|\.InputSystem)$' -or
        ($mod.GetMemberReferences() | Where-Object { $_.DeclaringType.FullName -eq 'UnityEngine.Input' })) {
        throw 'Retry must only be triggered through the menu buttons'
    }

    $load = $entry.Methods | Where-Object Name -CEQ 'Load'
    $il = $load.Body.Instructions
    $hooks = @($il | Where-Object { $_.OpCode.Name -eq 'call' -and $_.Operand.Name -ceq 'Hook' })
    if ($hooks.Count -ne 8) { throw 'Expected eight Harmony registrations' }
    $mission = 'MissionEditorBattleData.MissionEditorBattle'
    $outList = 'Il2CppSystem.Collections.Generic.List`1<RoomObjectSpawnData>&'
    $type = $bridge.FullName
    Assert-CheckpointHook $mission Unpack "BattleManager ${mission}::Unpack($outList,System.Boolean)" `
        AfterUnpack "System.Void ${type}::AfterUnpack($mission,BattleManager)" '__instance,__result' $false
    Assert-CheckpointHook BattleManager OnPhaseChange 'System.Void BattleManager::OnPhaseChange(System.Int32)' `
        AfterPhase "System.Void ${type}::AfterPhase(BattleManager,System.Int32)" '__instance,__0' $false
    Assert-CheckpointHook BattleManager OnWin 'System.Void BattleManager::OnWin(System.String,System.Boolean)' `
        BeforeResult "System.Void ${type}::BeforeResult(BattleManager,System.String,System.Boolean&)" '__instance,__0,__1' $true
    Assert-CheckpointHook Pause BackToMenu 'System.Void Pause::BackToMenu()' `
        BeforeMenu "System.Boolean ${type}::BeforeMenu()" '' $true
    Assert-CheckpointHook BattleManager TryExecutingPhaseScript 'System.Void BattleManager::TryExecutingPhaseScript()' `
        BeforePhaseScript "System.Void ${type}::BeforePhaseScript(BattleManager)" '__instance' $true
    Assert-CheckpointHook Lua_API destroyAll 'System.Void Lua_API::destroyAll(UnityEngine.Vector3,System.Single,System.Boolean)' `
        RecordBridge "System.Void ${type}::RecordBridge(UnityEngine.Vector3,System.Single,System.Boolean)" '__0,__1,__2' $false
    Assert-CheckpointHook Lua_API achievement 'System.Void Lua_API::achievement(System.String,System.Single)' `
        AllowScriptAchievement "System.Boolean ${type}::AllowScriptAchievement(System.String)" '__0' $true
    Assert-CheckpointHook ResourcesManager DeleteUnusuedVehiclesInArea 'System.Void ResourcesManager::DeleteUnusuedVehiclesInArea(UnityEngine.Vector3)' `
        AllowVehicleCleanup "System.Boolean ${type}::AllowVehicleCleanup(UnityEngine.Vector3)" '__0' $true

    $refs = @($mod.GetMemberReferences() | Where-Object { $_.DeclaringType.Scope.Name -ceq 'Assembly-CSharp' })
    if (!$refs.Count) { throw 'No game references found' }
    foreach ($ref in $refs) {
        $owner = $api.GetType($ref.DeclaringType.FullName)
        if (!$owner -or ($owner.Methods.FullName -cnotcontains $ref.FullName -and
                         $owner.Fields.FullName -cnotcontains $ref.FullName)) {
            throw "Game member missing or changed: $($ref.FullName)"
        }
    }
    Write-Output "Verified plugin identity, independence, no Unity input polling, 8 Harmony registrations and $($refs.Count) game member references."
}
finally {
    if ($api) { $api.Dispose() }
    $mod.Dispose()
}
