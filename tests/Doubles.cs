// Test executable only. Simulate events and state, never load Unity or a real plugin.
using System;
using System.Collections.Generic;
using System.Reflection;

namespace BepInEx
{
    public sealed class BepInPlugin : Attribute { public BepInPlugin(string id, string name, string version) { } }
    public sealed class BepInProcess : Attribute { public BepInProcess(string file) { } }
}
namespace BepInEx.Logging
{
    public sealed class ManualLogSource
    {
        public static List<string> Lines = new();
        public void LogInfo(string text) => Lines.Add(text);
        public void LogWarning(string text) => Lines.Add("WARN " + text);
    }
}
namespace BepInEx.Configuration
{
    public sealed class ConfigEntry<T> { public T Value; }
    public sealed class ConfigFile
    {
        private readonly Dictionary<(string section, string key), object> entries = new();
        public ConfigEntry<T> Bind<T>(string section, string key, T value, string hint)
        {
            if (entries.TryGetValue((section, key), out var saved)) return (ConfigEntry<T>)saved;
            var entry = new ConfigEntry<T> { Value = value };
            entries.Add((section, key), entry);
            return entry;
        }
    }
}
namespace BepInEx.Unity.IL2CPP
{
    public abstract class BasePlugin
    {
        protected Logging.ManualLogSource Log = new();
        public Configuration.ConfigFile Config { get; } = new();
        public abstract void Load();
        public virtual bool Unload() => true;
        public T AddComponent<T>() => (T)Activator.CreateInstance(typeof(T), IntPtr.Zero);
    }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name) => type.GetMethod(name,
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
    }
    public sealed class HarmonyMethod { public HarmonyMethod(MethodInfo method) { } }
    public sealed class Harmony
    {
        public static int Patches, FailAt;
        public Harmony(string id) { }
        public void Patch(MethodInfo method, HarmonyMethod prefix = null, HarmonyMethod postfix = null)
        {
            if (++Patches == FailAt) throw new InvalidOperationException("Simulated patch failure");
        }
        public void UnpatchSelf() => Patches = 0;
    }
}
namespace UnityEngine
{
    public readonly record struct Vector3(float x, float y, float z);
    public class MonoBehaviour : Object { public MonoBehaviour(IntPtr ptr) { } }
    public static class Time
    {
        public static double realtimeSinceStartupAsDouble, timeAsDouble;
        public static float time => (float)timeAsDouble;
    }
    public static class Application { public static bool isFocused; public static string streamingAssetsPath; }
}
namespace Photon.Pun { public static class PhotonNetwork { public static bool InRoom, OfflineMode; } }
namespace MissionEditorBattleData
{
    public partial class MissionEditorBattle : Handle
    {
        public int startPhase;
        public List<int> vphases = new();
        public BattleManager Unpack(out List<object> data, bool spawn) { data = null; return null; }
    }
}
public class Handle
{
    private static int serial;
    public IntPtr Pointer = new IntPtr(++serial);
    public T TryCast<T>() where T : class => this as T;
}
public class CampaignTreeVanillaStreamingBattleData : Handle { public string filename; }
public class MatchBattle : Handle { public Handle battle_reference; }
public class MatchData : Handle
{
    public static MatchData data;
    public enum EditorAction { None, TestingMission, EditingMission }
    public enum MissionsPlayType { Single, FullCampaign, MultiSelectOrdered }
    public EditorAction editorAction;
    public MissionsPlayType playType;
    public bool isMultiplayer, IsVanillaMission = true, ThrowOnLoad, IgnoreLoad;
    public int currentBattleId, Loads;
    public List<MatchBattle> battles = new();
    public MatchBattle CurrentBattle => battles[currentBattleId];
    public Handle loadedBattle, loadMapData = new();
    public void StartBattleLoading()
    {
        Loads++;
        loadMapData = null;
        if (ThrowOnLoad) throw new InvalidOperationException("Simulated loader exception");
        if (!IgnoreLoad) ResourcesManager.isLoadingScene = true;
    }
}
public enum GameMode { Operation, PushTheFrontline, Custom }
public partial class BattleData
{
    public GameMode gameMode;
    public string battle_id;
    public int invadersTickets;
    public bool IsInvaderFaction(string side) => side == "Allies";
    public bool IsDefenderFaction(string side) => side == "Axis";
}
public partial class BattlePhase { public MissionObjective[] objectives = new MissionObjective[1]; }
public partial class BattleManager : UnityEngine.Object
{
    public static BattleManager instance;
    public static EndBattleGUI endBattleGUI;
    public static bool isBattleEnded;
    public static string PlayerFaction;
    public static void SetPlayerFaction(string side) => PlayerFaction = side;
    public bool spawnsInitialized;
    public bool isPreview, Tutorial;
    public int Id, currentPhaseNum, remainingConquersToMatchEnd = 1000;
    public BattlePhase[] phases;
    public BattlePhase currentPhase => phases[currentPhaseNum];
    public BattleData battleData = new();
    public int GetInstanceID() => Id;
    public bool IsTutorial() => Tutorial;
    public void OnPhaseChange(int id) { }
    public void TryExecutingPhaseScript() { }
    public void OnWin(string winner, bool forced) { }
}
public class Pause : UnityEngine.Object
{
    public static Pause instance;
    public UnityEngine.GameObject pauseMenu, respawnButton;
    public static bool Paused;
    public static bool IsPaused() => Paused;
    public static void SetPause(bool value) => Paused = value;
    public static void BackToMenu() { }
}
public static partial class ResourcesManager
{
    public static bool IsMainMenu, isLoadingScene, Text;
    public static bool UsingTextBoxGUI() => Text;
    public static bool IsEnemyFaction(string a, string b) => a != b;
    public static bool IsUnknown(string side) => side == "Unknown";
}
public static class MiniMapGUI { public static bool MiniMapOpened; }
public static class PlayerGUI
{
    public static UnityEngine.Object instance = new();
    public static bool IsChatOpen;
    public static bool Selecting;
    public static bool IsSelectingSquad() => Selecting;
    public static string Last;
    public static void ShowShortText(string text, bool disabled) => Last = text;
}
namespace MultiPageSelection { public static class MultiPageSelectionMenu
{
    public static bool Open;
    public static bool IsOpen() => Open;
} }
public class PlayerController : UnityEngine.Object
{
    public static PlayerController currentController;
    public bool Controlling;
    public bool IsControllingPlayer() => Controlling;
}
public class RespawnButton : UnityEngine.Component { }
public class RespawnPanel : UnityEngine.Object
{
    public static RespawnPanel instance;
    public static List<SpawnManager> availableSpawns = new();
    public static int build_generation;
    public UnityEngine.Transform contentPanel;
    public UnityEngine.GameObject respawnButtonPrefab;
    public static float GetSquadButtonY(int squadIndex, int expandedSquadIndex, int loadoutCount) =>
        -22 - 48 * (squadIndex + (expandedSquadIndex >= 0 && squadIndex > expandedSquadIndex ? loadoutCount : 0));
    public UnityEngine.Transform spawnPanel = new UnityEngine.GameObject { activeInHierarchy = false }.transform;
    public UnityEngine.Transform FactionGUI = new UnityEngine.GameObject { activeInHierarchy = false }.transform;
    public UnityEngine.GameObject intro_gui = new() { activeInHierarchy = false };
    public static bool GUIenabled, InRespawningView, IsFactionSelectionOpen, ThrowOnEnable;
    public static int Requests;
    public static void SelectPlayerFactionAccepted(string faction)
    {
        BattleManager.SetPlayerFaction(faction);
        EnableRespawnPanel(0.2f);
    }
    public static void EnableRespawnPanel(float duration)
    {
        Requests++;
        if (ThrowOnEnable) throw new InvalidOperationException("Simulated UI exception");
        GUIenabled = true;
        PlayerGUI.Selecting = false;
        IsFactionSelectionOpen = ResourcesManager.IsUnknown(BattleManager.PlayerFaction);
        // Visibility changes asynchronously and is controlled by the test.
    }
}
public enum Languages { English, ChineseSimplified, ChineseTraditional }
public static class Language
{
    public static Languages currentlanguage;
    public static string GetText(string id) => id;
}

// Keep the handoff pending until the test explicitly simulates a game response.
public static class SquadSoldierLabel
{
    public static Soldier pendingSpawnSoldier, LastSoldier;
    public static Vehicle LastVehicle;
    public static int Calls, LastSeat = -1;
    public static Action LastFailure;
    public static Func<Soldier, bool> LastValidation;
    public static bool CanSpawnOnUnit(Soldier soldier) =>
        soldier && soldier.CanSpawn && soldier.IsAlive && !soldier.IsInjured &&
        !soldier.HasSurrended() && soldier.IsAI();

    public static void BeginSpawnOnUnit(Soldier soldier, Action onFailure, Func<Soldier, bool> additionalValidation,
        Vehicle requiredVehicle, int requiredSeat)
    {
        Calls++;
        pendingSpawnSoldier = LastSoldier = soldier;
        LastVehicle = requiredVehicle;
        LastSeat = requiredSeat;
        LastFailure = onFailure;
        LastValidation = additionalValidation;
    }

    public static void FailPending()
    {
        if (pendingSpawnSoldier == null) return;
        pendingSpawnSoldier = null;
        LastFailure?.Invoke();
    }

    public static void Reset()
    {
        Calls = 0;
        LastSeat = -1;
        pendingSpawnSoldier = LastSoldier = null;
        LastVehicle = null;
        LastFailure = null;
        LastValidation = null;
    }
}
