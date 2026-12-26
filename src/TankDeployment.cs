using System;
using System.Collections.Generic;
using UnityEngine;

namespace ER2MissionCheckpoints;

internal static partial class GameBridge
{
    private static readonly TankDeployment tanks = new();

    // This continues after RetryDeployment has confirmed the panel. The player
    // can open deployment repeatedly, and AI crews board after the list opens.
    internal static bool TankMenuOpen(BattleRun owner)
    {
        if (owner == null || owner != run || !owner.Confirmed || !Plugin.Active || !Plugin.RestoreVehicles ||
            owner.Tanks.Count == 0 || pending.HasValue || BattleManager.isBattleEnded ||
            ResourcesManager.isLoadingScene || ResourcesManager.IsMainMenu || !RespawnPanel.GUIenabled ||
            RespawnPanel.InRespawningView || RespawnPanel.IsFactionSelectionOpen || Pause.IsPaused() ||
            PlayerGUI.IsSelectingSquad()) return false;

        var battle = BattleManager.instance;
        var panel = RespawnPanel.instance;
        var controller = PlayerController.currentController;
        return panel && panel.spawnPanel && panel.spawnPanel.gameObject.activeInHierarchy &&
            panel.contentPanel && panel.contentPanel.gameObject.activeInHierarchy && panel.respawnButtonPrefab &&
            controller && !controller.IsControllingPlayer() && SameBattle(battle, MatchData.data) &&
            battle.spawnsInitialized && battle.currentPhaseNum == owner.CurrentPhase &&
            !owner.Mission.Epilogue(owner.CurrentPhase) &&
            RetryDeployment.ValidSide(battle.battleData, BattleManager.PlayerFaction);
    }

    internal static void UpdateTankDeployment()
    {
        try
        {
            tanks.CheckHandoff();
            if (TankMenuOpen(run)) tanks.Show(run, RespawnPanel.instance);
            else tanks.Close();
        }
        catch (Exception ex) { tanks.Fault(ex); }
    }
}

internal sealed class TankDeployment
{
    private readonly TankRows rows = new();
    private readonly List<TankRows.Option> options = new();
    private readonly HashSet<int> native = new();
    private BattleRun owner;
    private string faction;
    private int? expanded;
    private double refreshAt, timeout;
    private bool failed;
    private double inspectAt;
    private TankRows.Option? joining;

    // Keep only managed identities on the battle. No live object from the saved
    // scene can be used for a takeover after reloading the checkpoint.
    internal static void Track(BattleRun run, Vehicle vehicle, GunState saved)
    {
        if (run == null || saved.Origin is not VehicleOrigin origin || !run.EarlierPhases.Contains(origin.Phase)) return;
        try
        {
            // ER2 2.1.2 reports IsArtillery() for the Te-Ke and Ha-Go too.
            // Use the actual tank component and the specific AA and SPA flags.
            if (!origin.PlayerCrew || !vehicle.TryCast<VehicleTank>() || vehicle.IsAA() || vehicle.IsSPA()) return;
            run.Tanks[vehicle.GetInstanceID()] = origin;
            if (Plugin.Diagnostics) Plugin.Info($"Surviving tank {origin.Model} #{vehicle.GetInstanceID()} from phase {origin.Phase + 1} ({origin.Side}).");
        }
        catch (Exception ex) { Plugin.Warn("Could not identify a surviving tank. " + ex.Message); }
    }

    // Compare actual vehicles, since two different tanks can share a model.
    private void ReadNativeChoices()
    {
        native.Clear();
        var spawns = RespawnPanel.availableSpawns;
        for (int i = 0; spawns != null && i < spawns.Count; ++i)
        {
            var spawn = spawns[i];
            if (!spawn || !(spawn.spawnOnVehicle?.Length > 0)) continue;
            var vehicle = spawn.GetControllableVehicle();
            if (vehicle) native.Add(vehicle.GetInstanceID());
        }
    }

    private bool Eligible(Vehicle tank)
    {
        if (!tank || !owner.Tanks.TryGetValue(tank.GetInstanceID(), out var origin) ||
            origin.Side != faction || native.Contains(tank.GetInstanceID()) ||
            !VehicleSources.SameModel(tank.name_id, origin.Model) || !tank.gameObject.activeInHierarchy ||
            tank.vehicleDisabled || tank.IsDisabled() || tank.LuaVehicle?.isDestroyed() == true ||
            tank.IsLocked() || tank.GetVehicleFaction() != faction) return false;
        var seats = tank.seats;
        for (int i = 0; seats != null && i < seats.Length; ++i)
        {
            var soldier = seats[i]?.unitSet;
            if (soldier && !soldier.IsDead && soldier.faction != faction) return false;
        }
        return true;
    }

    private Soldier Member(Vehicle tank, int seat)
    {
        var seats = tank.seats;
        if (seats == null || seat < 0 || seat >= seats.Length) return null;
        var s = seats[seat]?.unitSet;
        return s && s.faction == faction && s.IsAlive && !s.IsDead && !s.IsInjured &&
            !s.HasSurrended() && s.IsAI() && s.GetCurrentVehicle() == tank &&
            SquadSoldierLabel.CanSpawnOnUnit(s) ? s : null;
    }

    private void ReadSeats()
    {
        int previous = options.Count;
        options.Clear();
        ReadNativeChoices();
        var all = Vehicle.allVehicles;
        bool stillOpen = false;
        bool inspect = Plugin.Diagnostics && previous == 0 && Time.realtimeSinceStartupAsDouble >= inspectAt;
        if (inspect) inspectAt = double.PositiveInfinity;
        for (int i = 0; all != null && i < all.Count; ++i)
        {
            var tank = all[i];
            if (inspect && tank && owner.Tanks.TryGetValue(tank.GetInstanceID(), out var source) && source.Side == faction)
            {
                Plugin.Info($"Deployment check {source.Model} #{tank.GetInstanceID()}: native={native.Contains(tank.GetInstanceID())}, " +
                            $"faction={tank.GetVehicleFaction()}, locked={tank.IsLocked()}, disabled={tank.IsDisabled()}.");
                var crew = tank.seats;
                for (int j = 0; crew != null && j < crew.Length; j++)
                {
                    var unit = crew[j]?.unitSet;
                    if (unit && unit.IsAlive && !unit.IsDead && unit.faction == faction)
                        Plugin.Info($"Seat {j}: AI={unit.IsAI()}, injured={unit.IsInjured}, seated={unit.GetCurrentVehicle() == tank}, " +
                                    $"available={SquadSoldierLabel.CanSpawnOnUnit(unit)}.");
                }
            }
            if (!Eligible(tank)) continue;
            int id = tank.GetInstanceID();
            bool showSeats = expanded == id;
            var seats = tank.seats;
            bool added = false;
            for (int s = 0; seats != null && s < seats.Length; ++s)
            {
                var member = Member(tank, s);
                if (!member) continue;
                if (!added)
                {
                    added = true;
                    native.Add(id);
                    options.Add(new(tank, -1, 0, showSeats));
                    if (!showSeats) break;
                    stillOpen = true;
                }
                options.Add(new(tank, s, member.GetInstanceID(), false));
            }
        }
        if (!stillOpen) expanded = null;
        if (Plugin.Diagnostics && previous != options.Count)
            Plugin.Info($"Tank deployment rows={options.Count}, expanded={expanded}, faction={faction}.");
    }

    internal void Show(BattleRun current, RespawnPanel panel)
    {
        if (failed) return;
        if (owner != current || faction != BattleManager.PlayerFaction || !rows.Attached(panel))
        {
            Close();
            owner = current;
            faction = BattleManager.PlayerFaction;
            rows.Attach(panel);
            inspectAt = Time.realtimeSinceStartupAsDouble + 4;
        }
        double now = Time.realtimeSinceStartupAsDouble;
        if (now >= refreshAt)
        {
            refreshAt = now + .35;
            ReadSeats();
        }
        rows.Draw(panel, options, joining.HasValue || SquadSoldierLabel.pendingSpawnSoldier, Click);
    }

    private void Click(TankRows.Option option)
    {
        try
        {
            if (joining.HasValue || SquadSoldierLabel.pendingSpawnSoldier || !Application.isFocused ||
                !GameBridge.TankMenuOpen(owner) || !rows.Attached(RespawnPanel.instance) ||
                faction != BattleManager.PlayerFaction) return;
            refreshAt = 0;
            ReadNativeChoices();
            var tank = option.Tank;
            if (!Eligible(tank)) return;
            int id = tank.GetInstanceID();
            if (option.Seat < 0)
            {
                expanded = expanded == id ? null : id;
                return;
            }
            // Do not redirect the click to another soldier if seats changed.
            var member = Member(tank, option.Seat);
            if (expanded != id || !member || member.GetInstanceID() != option.SoldierId) return;
            joining = option;
            timeout = Time.realtimeSinceStartupAsDouble + 10;
            Action declined = () =>
            {
                if (joining != option) return;
                joining = null;
                refreshAt = 0;
                Plugin.Info($"ER2 declined tank takeover #{id} seat {option.Seat}.");
            };
            Plugin.Info($"Joining {tank.name_id} #{id} seat {option.Seat}, soldier #{option.SoldierId}.");
            SquadSoldierLabel.BeginSpawnOnUnit(member, declined, null, tank, option.Seat);
        }
        catch (Exception ex) { joining = null; Fault(ex); }
    }

    internal void CheckHandoff()
    {
        if (joining is not TankRows.Option selected) return;
        if (!selected.Tank || ResourcesManager.isLoadingScene || BattleManager.isBattleEnded ||
            Time.realtimeSinceStartupAsDouble >= timeout)
        {
            joining = null;
            Plugin.Info("Tank takeover ended without confirmation.");
            return;
        }
        var soldier = Soldier.CurrentControlledSoldierOrNull();
        if (!soldier || soldier.GetInstanceID() != selected.SoldierId ||
            soldier.GetCurrentVehicle() != selected.Tank || selected.Tank.seats?[selected.Seat]?.unitSet != soldier) return;
        joining = null;
        Plugin.Info($"Tank takeover confirmed: {selected.Tank.name_id} #{selected.Tank.GetInstanceID()} seat {selected.Seat}, soldier #{selected.SoldierId}.");
    }

    internal void Fault(Exception ex)
    {
        Reset();
        failed = true;
        Plugin.Warn("Surviving tank buttons unavailable for this menu. " + ex);
    }

    internal void Close()
    {
        failed = false;
        if (owner == null) return;
        owner = null;
        expanded = null;
        refreshAt = 0;
        options.Clear();
        rows.Clear();
    }

    internal void Reset()
    {
        joining = null;
        Close();
    }
}
