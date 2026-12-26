using System;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using MissionEditorBattleData;
using UnityEngine;

[assembly: AssemblyTitle("Mission Checkpoints for Easy Red 2")]
[assembly: AssemblyProduct("Mission Checkpoints")]
[assembly: AssemblyVersion("0.1.0.0")]
[assembly: AssemblyInformationalVersion("0.1.0-beta.1")]

namespace ER2MissionCheckpoints;

[BepInPlugin(Id, "Mission Checkpoints", "0.1.0")]
[BepInProcess("Easy Red 2.exe")]
public sealed class Plugin : BasePlugin
{
    internal const string Id = "er2.mission.checkpoints";
    internal const string Release = "0.1.0 Public Beta 1";
    private static ManualLogSource logger;
    private Harmony hooks;
    private CheckpointDriver driver;
    internal static bool Active { get; private set; }
    internal static bool Diagnostics { get; set; }
    internal static bool RestoreGuns { get; set; }
    internal static bool RestoreVehicles { get; set; }
    internal static bool RestoreEquipment { get; set; }
    internal static bool RestoreTickets { get; set; }
    internal static bool RestoreFrontlineDelay { get; set; }
    internal static void Info(string message) => logger.LogInfo(message);
    internal static void Warn(string message) => logger.LogWarning(message);

    public override void Load()
    {
        logger = Log;
        if (!Config.Bind("General", "Enabled", true, "Enable on game startup.").Value) return;
        Diagnostics = Config.Bind("General", "Diagnostics", false, "Write local TSV reports for retries and restarts in BepInEx/MissionCheckpoints/Diagnostics. Enable for troubleshooting only.").Value;
        RestoreFrontlineDelay = Config.Bind("General", "RestoreFrontlineDelay", true, "Restore the capture delay when retrying a Push the Frontline phase.").Value;
        RestoreGuns = Config.Bind("General", "RestoreGuns", true, "Restore missing stationary artillery, mortars and surviving crews.").Value;
        RestoreVehicles = Config.Bind("General", "RestoreVehicles", true, "Carry surviving vehicles from earlier mission phases into a checkpoint retry.").Value;
        RestoreEquipment = Config.Bind("General", "RestoreEquipment", true, "Restore loaded stationary machine gun ammo and suppress verified extra empty emplacements and parked transports.").Value;
        RestoreTickets = Config.Bind("General", "RestoreTickets", true, "Restore the invader ticket balance including phase bonuses.").Value;
        hooks = new Harmony(Id);
        try
        {
            Hook(typeof(MissionEditorBattle), nameof(MissionEditorBattle.Unpack), nameof(GameBridge.AfterUnpack), false);
            Hook(typeof(BattleManager), nameof(BattleManager.OnPhaseChange), nameof(GameBridge.AfterPhase), false);
            Hook(typeof(BattleManager), nameof(BattleManager.OnWin), nameof(GameBridge.BeforeResult), true);
            Hook(typeof(Pause), nameof(Pause.BackToMenu), nameof(GameBridge.BeforeMenu), true);
            Hook(typeof(BattleManager), nameof(BattleManager.TryExecutingPhaseScript), nameof(GameBridge.BeforePhaseScript), true);
            Hook(typeof(Lua_API), nameof(Lua_API.destroyAll), nameof(GameBridge.RecordBridge), false);
            Hook(typeof(Lua_API), nameof(Lua_API.achievement), nameof(GameBridge.AllowScriptAchievement), true);
            if (RestoreGuns || RestoreVehicles)
            {
                try
                {
                    Hook(typeof(ResourcesManager), nameof(ResourcesManager.DeleteUnusuedVehiclesInArea), nameof(GameBridge.AllowVehicleCleanup), true);
                }
                catch (Exception ex)
                {
                    RestoreGuns = RestoreVehicles = false;
                    Warn("Vehicle cleanup protection unavailable. Skipping gun and vehicle reconstruction. " + ex.Message);
                }
            }
            driver = AddComponent<CheckpointDriver>();
            Active = true;
            Info($"{Release} ready. Diagnostics={Diagnostics}, RestoreGuns={RestoreGuns}, " +
                 $"RestoreVehicles={RestoreVehicles}, RestoreEquipment={RestoreEquipment}, RestoreTickets={RestoreTickets}, " +
                 $"RestoreFrontlineDelay={RestoreFrontlineDelay}.");
        }
        catch (Exception ex)
        {
            Warn("Disabled because setup failed. " + ex);
            Unload();
        }
    }

    private void Hook(Type type, string method, string handler, bool prefix)
    {
        var target = AccessTools.Method(type, method) ?? throw new MissingMethodException(type.FullName, method);
        var callback = AccessTools.Method(typeof(GameBridge), handler) ?? throw new MissingMethodException(handler);
        var patch = new HarmonyMethod(callback);
        if (prefix) hooks.Patch(target, prefix: patch);
        else hooks.Patch(target, postfix: patch);
    }

    public override bool Unload()
    {
        Active = false;
        GameBridge.Reset();
        if (driver) UnityEngine.Object.Destroy(driver);
        hooks?.UnpatchSelf();
        return true;
    }
}

public sealed class CheckpointDriver : MonoBehaviour
{
    public CheckpointDriver(IntPtr pointer) : base(pointer) { }
    public void Update()
    {
        if (!Plugin.Active) return;
        try { GameBridge.Tick(); }
        catch (Exception ex) { GameBridge.Fail("Update", ex); }
    }

    // Let ER2 finish its normal deployment work in Update first.
    public void LateUpdate()
    {
        if (!Plugin.Active) return;
        GameBridge.UpdateObservation();
        GameBridge.CheckDeployment();
        GameBridge.UpdateTankDeployment();
        GameBridge.UpdateRetryControl();
    }

    public void OnDisable() => GameBridge.CancelRun();
}
