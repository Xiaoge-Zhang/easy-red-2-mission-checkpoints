using System;
using System.Collections.Generic;
using ER2MissionCheckpoints;

public partial class BattleManager
{
    public static short overrideTickets;
}

public partial class BattleData
{
    public int InvaderLosses;
    public short IgnoreOverride, ThrowOnOverride;
    public short GetRemainingInvaderTickets()
    {
        int limit = BattleManager.overrideTickets;
        if (limit > 0 && limit == ThrowOnOverride) throw new InvalidOperationException("Simulated ticket error");
        return (short)Math.Max(0, (limit > 0 && limit != IgnoreOverride ? limit : invadersTickets) - InvaderLosses);
    }
}

internal static partial class Simulation
{
    private static void EarlyTicketChecks()
    {
        bool diagnostics = Plugin.Diagnostics, enabled = Plugin.RestoreTickets;
        short prior = BattleManager.overrideTickets;
        try
        {
            Plugin.RestoreTickets = true;
            void Load()
            {
                GunFixture.Reset();
                CreateBattle("roi_defense");
                battle.battleData.invadersTickets = BattleManager.overrideTickets = 160;
                Initialize();
            }
            void Start()
            {
                Begin(HoldingLine); Load();
                BattleManager.overrideTickets = 212;
                battle.battleData.InvaderLosses = 72;
                Advance();
            }
            void Verify(int expected, string label)
            {
                Load(); ObserveFor(0); ObserveFor(.8);
                battle.battleData.InvaderLosses = 1;
                ObserveFor(4.3);
                Check(battle.currentPhaseNum == 1 && BattleManager.overrideTickets == expected &&
                      battle.battleData.GetRemainingInvaderTickets() == expected - 1, label);
            }
            Plugin.Diagnostics = false;
            Start();
            BattleManager.overrideTickets += 24;
            battle.battleData.InvaderLosses += 2;
            End("Axis"); Press();
            Check(!GameBridge.BeforeMenu(), "Immediate defeat queued");
            Verify(164, "Defeat before LateUpdate keeps bonus and separates original and retry losses");

            Start(); ObserveFor(0);
            BattleManager.overrideTickets += 13;
            ObserveFor(.1); Press();
            Verify(153, "Early pause reads the actual bonus between periodic samples");

            Start();
            battle.spawnsInitialized = false;
            BattleManager.overrideTickets += 17;
            Press();
            Verify(157, "Exit before spawn readiness still includes a live award");

            Start(); Press(); Load();
            BattleManager.overrideTickets += 38; Press();
            Verify(140, "Immediate retry of a retry cannot replace the saved limit");

            Start(); BattleManager.overrideTickets += 11; ObserveFor(0);
            BattleManager.overrideTickets = -1; Press();
            Verify(151, "Invalid exit reading retains the last valid sample");

            Plugin.Diagnostics = true;
            Start(); BattleManager.overrideTickets += 6;
            ObserveFor(0); ObserveFor(5.1);
            BattleManager.overrideTickets += 40; Press();
            Verify(146, "An active 30-second report cannot extend the ticket window");

            Start(); ObserveFor(0);
            UnityEngine.Time.timeAsDouble += 8;
            BattleManager.overrideTickets += 40; Press();
            Verify(140, "A late click between frames cannot extend the ticket window");
        }
        finally
        {
            Plugin.Diagnostics = diagnostics;
            Plugin.RestoreTickets = enabled;
            BattleManager.overrideTickets = prior;
        }
    }

    private static void TicketChecks()
    {
        bool diagnostics = Plugin.Diagnostics, enabled = Plugin.RestoreTickets, guns = Plugin.RestoreGuns;
        short prior = BattleManager.overrideTickets;
        try
        {
            Plugin.Diagnostics = Plugin.RestoreGuns = false;
            Plugin.RestoreTickets = true;
            Begin("ME_Kwajalein_0f76s025");
            void LoadNorth()
            {
                CreateBattle("kwaj_north");
                battle.battleData.invadersTickets = BattleManager.overrideTickets = 170;
                Initialize();
            }
            LoadNorth();
            Advance(); Advance();
            BattleManager.overrideTickets = 240;
            battle.battleData.InvaderLosses = 109;
            Advance();
            ObserveFor(0);
            BattleManager.overrideTickets += 30;
            battle.battleData.InvaderLosses++;
            ObserveFor(5.1);
            Check(battle.battleData.GetRemainingInvaderTickets() == 160, "Original post-bonus sample is read only");
            battle.battleData.InvaderLosses += 28;
            Press(); LoadNorth();
            ObserveFor(0); ObserveFor(1);
            battle.battleData.InvaderLosses = 2;
            ObserveFor(4.2);
            Check(BattleManager.overrideTickets == 161 && battle.battleData.GetRemainingInvaderTickets() == 159 &&
                  battle.battleData.invadersTickets == 170, "Pushing North phase 4 bonus and new deaths with diagnostics off");
            BattleManager.overrideTickets += 38;
            ObserveFor(31);
            Check(battle.battleData.GetRemainingInvaderTickets() == 197, "Later awards are not clobbered");
            Press(); LoadNorth();
            ObserveFor(0); ObserveFor(1);
            BattleManager.overrideTickets += 30;
            ObserveFor(4.2);
            Check(battle.battleData.GetRemainingInvaderTickets() == 161, "Repeated retry cannot double grant the phase bonus");
            Press(full: true); LoadNorth();
            ObserveFor(0); ObserveFor(1); ObserveFor(5);
            Check(battle.currentPhaseNum == 0 && BattleManager.overrideTickets == 170, "Full restart retains native budget");

            // Exercise a very early retry where no settled reading exists, and
            // simulate an incompatible getter to check both revert paths.
            var messages = new List<string>();
            var snapshot = new TicketRestore();
            battle.battleData.InvaderLosses = 16;
            snapshot.Capture(battle, false);
            LoadNorth();
            snapshot.Apply(battle, messages.Add);
            Check(BattleManager.overrideTickets == 154 && messages[^1].Contains("settled=unavailable"),
                  "Early retry falls back to the phase boundary");
            BattleManager.overrideTickets += 11;
            snapshot.Apply(battle, messages.Add);
            Check(BattleManager.overrideTickets == 165, "At most one application per battle");
            LoadNorth();
            battle.battleData.IgnoreOverride = 154;
            snapshot.Apply(battle, messages.Add);
            Check(BattleManager.overrideTickets == 170 && messages[^1].Contains("reverting"),
                  "An unexpected ticket reading reverts the override");
            LoadNorth();
            battle.battleData.ThrowOnOverride = 154;
            snapshot.Apply(battle, messages.Add);
            Check(BattleManager.overrideTickets == 170 && messages[^1].Contains("unavailable"),
                  "A getter exception reverts the override");
            LoadNorth();
            BattleManager.overrideTickets = -1;
            snapshot.Apply(battle, messages.Add);
            Check(BattleManager.overrideTickets == -1, "Do not change sentinel balances");
            LoadNorth();
            Plugin.RestoreTickets = false;
            battle.battleData.InvaderLosses = 30;
            Advance(); ObserveFor(0); ObserveFor(5.1);
            Press(); LoadNorth(); ObserveFor(0); ObserveFor(1); ObserveFor(5.1);
            Check(BattleManager.overrideTickets == 170, "Restoration opt-out leaves the native budget intact");
        }
        finally
        {
            BattleManager.overrideTickets = prior;
            Plugin.Diagnostics = diagnostics;
            Plugin.RestoreTickets = enabled;
            Plugin.RestoreGuns = guns;
        }
    }
}
