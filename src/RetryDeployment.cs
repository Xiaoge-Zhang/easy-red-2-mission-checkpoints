using System;
using MultiPageSelection;
using UnityEngine;

namespace ER2MissionCheckpoints;

// Lives on a single restored BattleRun. Never stores Unity objects between frames.
internal sealed class RetryDeployment
{
    private readonly int phase;
    private readonly string faction;
    private double expires;
    private bool requested;

    internal RetryDeployment(int phase, string faction)
    {
        this.phase = phase;
        this.faction = faction;
    }

    internal static bool ValidSide(BattleData data, string side) =>
        !string.IsNullOrWhiteSpace(side) && !ResourcesManager.IsUnknown(side) &&
        (data.IsInvaderFaction(side) || data.IsDefenderFaction(side));

    // Run after the game's own Update. Return true to permanently relinquish
    // the panel, including when the player has already chosen a spawn.
    internal bool Finished(BattleManager battle)
    {
        if (battle.currentPhaseNum != phase || BattleManager.isBattleEnded || ResourcesManager.IsMainMenu)
            return true;
        double now = Time.realtimeSinceStartupAsDouble;
        if (expires == 0) expires = now + 45;
        if (now >= expires)
        {
            Plugin.Warn($"Phase {phase + 1}: could not confirm deployment. Leaving control with ER2.");
            return true;
        }
        if (ResourcesManager.isLoadingScene || !battle.spawnsInitialized) return false;

        var controller = PlayerController.currentController;
        if (controller && controller.IsControllingPlayer())
        {
            Plugin.Info("Player already in control. Deployment check ended.");
            return true;
        }
        var panel = RespawnPanel.instance;
        if (!panel || !panel.spawnPanel || !panel.FactionGUI) return false;
        if (RespawnPanel.InRespawningView) return requested;
        var side = BattleManager.PlayerFaction;
        bool unassigned = string.IsNullOrWhiteSpace(side) || ResourcesManager.IsUnknown(side);
        if (!unassigned && side != faction)
        {
            // Never reverse a deliberate switch or pick an arbitrary team.
            Plugin.Warn("Player faction changed during deployment. Leaving control with ER2.");
            return true;
        }
        if (!unassigned && RespawnPanel.GUIenabled && !RespawnPanel.IsFactionSelectionOpen &&
            panel.spawnPanel.gameObject.activeInHierarchy && !PlayerGUI.IsSelectingSquad())
        {
            Plugin.Info($"Deployment ready for {faction}, phase {phase + 1}. Waiting for player choice.");
            return true;
        }
        if (requested || !controller || !PlayerGUI.instance || !Application.isFocused ||
            Pause.IsPaused() || (panel.intro_gui && panel.intro_gui.activeInHierarchy) ||
            MultiPageSelectionMenu.IsOpen() || ResourcesManager.UsingTextBoxGUI() ||
            PlayerGUI.IsChatOpen || MiniMapGUI.MiniMapOpened) return false;

        // Same entry point and transition duration as BattleManager.Update.
        // It closes squad selection and rebuilds the list without spawning.
        requested = true;
        Plugin.Info($"Opening native deployment for {faction}, phase {phase + 1}.");
        // If the UI reset the side after Unpack, use ER2's solo faction
        // acceptance path. It sets the side and opens the panel in one call.
        if (unassigned) RespawnPanel.SelectPlayerFactionAccepted(faction);
        else RespawnPanel.EnableRespawnPanel(0.2f);
        return false;
    }
}
