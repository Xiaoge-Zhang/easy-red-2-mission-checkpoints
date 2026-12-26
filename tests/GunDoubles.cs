// Simulation only. Spawned vehicles and source prefabs are distinct.
// The simulation completes crew boarding synchronously, without Unity frames.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace BepInEx
{
    public static class Paths { public static string BepInExRootPath => AppContext.BaseDirectory; }
}

namespace UnityEngine
{
    public class Coroutine : Object { }
    public sealed class Rigidbody : Object { public Vector3 velocity; }
    public sealed class GunTransform : Transform
    {
        public Vector3 position, eulerAngles;
    }
    public sealed class Collider : Component
    {
        public Vehicle Owner;
        public T GetComponentInParent<T>() where T : Component => Owner as T;
    }
    public static class Physics
    {
        public static int SyncCount;
        public static void SyncTransforms() => SyncCount++;
        public static Collider[] OverlapSphere(Vector3 pos, float radius)
        {
            var found = new List<Collider>();
            foreach (var vehicle in Vehicle.allVehicles)
            {
                if (!vehicle || !vehicle.gameObject.activeInHierarchy) continue;
                var p = vehicle.transform.position;
                float x = pos.x - p.x, y = pos.y - p.y, z = pos.z - p.z;
                if (x*x + y*y + z*z <= radius*radius)
                    found.Add(new Collider { Owner = vehicle, gameObject = vehicle.gameObject });
            }
            return found.ToArray();
        }
    }
}

public static class GunFixture
{
    public static void Reset()
    {
        Vehicle.allVehicles.Clear();
        VehicleSpawner.Created.Clear();
        SpawnManager.Created.Clear();
        RespawnPanel.availableSpawns = new();
        RespawnPanel.build_generation = 0;
        SquadSoldierLabel.Reset();
        Soldier.Controlled = null;
        ItemsDatabase.Missing.Clear();
        ItemsDatabase.Prefabs.Clear();
        ResourcesManager.DeletedAreas.Clear();
        Physics.SyncCount = 0;
        Time.timeAsDouble = 0;
    }
}

public partial class BattlePhase
{
    public SpawnManager[] alliedSpawns = Array.Empty<SpawnManager>(), axisSpawns = Array.Empty<SpawnManager>();
}

public partial class BattleManager
{
    public Coroutine StartCoroutine(IEnumerator routine)
    {
        while (routine.MoveNext()) { }
        return new Coroutine();
    }
}

public static partial class ResourcesManager
{
    public static readonly List<Vector3> DeletedAreas = new();
    public static void DeleteUnusuedVehiclesInArea(Vector3 position) => DeletedAreas.Add(position);
    public static bool IsSameFaction(string a, string b) => !string.IsNullOrEmpty(a) && a == b;
}

public static class ItemsDatabase
{
    public static readonly HashSet<string> Missing = new();
    public static readonly Dictionary<string, GameObject> Prefabs = new();
    public static GameObject GetPropPrefabCached(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || Missing.Contains(id)) return null;
        if (!Prefabs.TryGetValue(id, out var prefab))
        {
            prefab = new GameObject(id);
            prefab.AddComponent<Vehicle>().name_id = id;
            Prefabs[id] = prefab;
        }
        return prefab;
    }
}

public abstract class GunComponent : Component
{
    private static int next;
    private readonly int id = ++next;
    public int GetInstanceID() => id;
    public IntPtr Pointer => new(id);
    public new GunTransform transform { get; } = new();
    protected GunComponent()
    {
        gameObject = new GameObject();
        transform.gameObject = gameObject;
    }
}

public sealed class Lua_Vehicle
{
    public bool Destroyed;
    public bool isDestroyed() => Destroyed;
}

public sealed class Seats { public Soldier unitSet; }

public sealed class TurretGun : GunComponent
{
    public short[] Ammo = Array.Empty<short>();
    public bool Reloading, Firing, IgnoreWrite, FailWrite;
    public int AmmoWrites;
    public bool IsReloading() => Reloading;
    public bool IsFiring() => Firing;
    public short[] GetNetLoadedAmmoCount() => (short[])Ammo.Clone();
    public void SetNetLoadedAmmoCount(short[] data)
    {
        AmmoWrites++;
        if (FailWrite) throw new InvalidOperationException("Simulated ammo error");
        if (!IgnoreWrite) Ammo = (short[])data.Clone();
    }
}

public class Vehicle : GunComponent
{
    public T TryCast<T>() where T : class => this as T;
    public bool IsAirVehicle() => this is VehiclePlane;
    public bool HasDriverAlive => seats[0]?.unitSet && !seats[0].unitSet.IsDead;
    public Soldier GetDriver() => seats[0]?.unitSet;
    public Rigidbody Body = new();
    public Rigidbody GetRigidbody() => Body;
    public static readonly List<Vehicle> allVehicles = new();
    public string name_id, Faction = "Unknown";
    public bool AA, Disabled, vehicleDisabled, Locked, SPA, Artillery;
    public Lua_Vehicle LuaVehicle = new();
    public short Damage;
    public Squad Crew;
    public Seats[] seats = { new(), new(), new(), new() };
    public List<TurretGun> Guns = new() { new TurretGun() };
    public new T[] GetComponentsInChildren<T>(bool inactive) where T : Component =>
        Guns.ConvertAll(gun => gun as T).ToArray();
    public short GetDamage() => Damage;
    public void SetDamage(short damage, bool sync) => Damage = damage;
    public string GetVehicleFaction() => Faction;
    public void SetFaction(string faction) => Faction = faction;
    public bool IsAA() => AA;
    public bool IsLocked() => Locked;
    public bool IsSPA() => SPA;
    public bool IsArtillery() => Artillery;
    public string GetSeatRoleLocalizationKey(int seatID) => "seat_" + seatID;
    public Sprite GetSeatSprite(int seatID) => new() { name = "seat_" + seatID };
    public Sprite GetSpawnIcon() => new() { name = name_id };
    public bool IsDisabled() => Disabled;
    public bool IsEmpty() => !Array.Exists(seats, s => s?.unitSet && !s.unitSet.IsDead);
    public Squad GetSquadInside() => Crew;
}

public sealed class VehicleTank : Vehicle { }

public sealed class VehiclePlane : Vehicle
{
    public bool isGrounded;
    public void SetSpeed(Vector3 velocity) => Body.velocity = velocity;
}

public sealed class VehicleSpawner : GunComponent
{
    public static bool SimulateFailure;
    public static readonly List<Vehicle> Created = new();
    public int camoId;
    public string vehiclePrefabID;
    public Vehicle spawnedVehicle;
    public string GetVehicleId() => vehiclePrefabID;
    public Vehicle GetSpawnedVehicle() => spawnedVehicle;
    public static Vehicle SpawnVehicleGlobal(string id, Vector3 position, Vector3 rotation, int camo)
    {
        if (ER2MissionCheckpoints.GameBridge.AllowVehicleCleanup(position))
            ResourcesManager.DeleteUnusuedVehiclesInArea(position);
        if (SimulateFailure) throw new InvalidOperationException("simulated spawn failure");
        var prefab = ItemsDatabase.GetPropPrefabCached(id)?.GetComponent<Vehicle>();
        if (!prefab) return null;
        Vehicle gun = prefab is VehicleTank ? new VehicleTank() :
                      prefab.IsAirVehicle() ? new VehiclePlane() : new Vehicle();
        gun.name_id = id;
        gun.AA = prefab.AA;
        gun.Locked = prefab.Locked;
        gun.SPA = prefab.SPA;
        gun.Artillery = prefab.Artillery;
        gun.seats = Array.ConvertAll(prefab.seats, _ => new Seats());
        gun.Guns = prefab.Guns.ConvertAll(t => new TurretGun { Ammo = t.GetNetLoadedAmmoCount() });
        gun.transform.position = position;
        gun.transform.eulerAngles = rotation;
        Created.Add(gun);
        Vehicle.allVehicles.Add(gun);
        return gun;
    }
}

public sealed partial class Soldier : GunComponent
{
    public static Soldier Controlled;
    public static Soldier CurrentControlledSoldierOrNull() => Controlled;
    public string faction, loadoutNameId;
    public Squad joinedSquad;
    public Vehicle CurrentVehicle;
    public bool IsDead, Surrendered, IsInjured;
    public bool AI = true, CanSpawn = true;
    public bool IsAI() => AI;
    public bool IsAlive => !IsDead;
    public bool HasSurrended() => Surrendered;
    public Vehicle GetCurrentVehicle() => CurrentVehicle;
}

public sealed class Squad : Handle
{
    public readonly List<Soldier> units = new();
    public string squadCode, squadName;
    public bool IsVehicleCrew = true, WasCollected;
}

public partial class SquadData : Handle
{
    public string squadName, squadCode_id;
    private readonly string[] loadouts;
    public SquadData(string name, string[] ids) { squadName = name; loadouts = (string[])ids.Clone(); }
    public string[] GetLoadoutIDs() => (string[])loadouts.Clone();
}

public enum SpawnType { playerAndAI, onlyPlayer, onlyAI, onlyAIOnlyOnce, playerAndAIOnlyOnce, None }

public sealed partial class SpawnManager : GunComponent
{
    public static readonly List<Squad> Created = new();
    public string Faction;
    public SpawnType spawnType;
    public float respawnDelay, nextAvailableSpawn_time;
    public VehicleSpawner[] spawnOnVehicle = Array.Empty<VehicleSpawner>();
    public List<Squad> spawnedSquads = new();
    public string GetFaction() => Faction;
    public Vehicle GetControllableVehicle()
    {
        if (spawnOnVehicle != null)
            foreach (var slot in spawnOnVehicle)
                if (slot && slot.spawnedVehicle) return slot.spawnedVehicle;
        return null;
    }
    public static IEnumerator SpawnAISquadGlobal(string faction, string script, SquadData data,
        Vector3 position, float radius, Vehicle gun, Action<Squad> callback, int playerPos)
    {
        var squad = new Squad { squadName = data.squadName, squadCode = data.squadCode_id };
        foreach (string id in data.GetLoadoutIDs())
        {
            var soldier = new Soldier { faction = faction, loadoutNameId = id, joinedSquad = squad };
            if (data is CustomSquad custom && custom.members != null)
            {
                var kit = custom.members[squad.units.Count];
                soldier.loadoutNameId = kit.ToLoadout().loadout_name_id;
                soldier.uniform_ref = new VirtualItem { item_id = kit.uniform_id };
                soldier.vest_ref = new VirtualItem { item_id = kit.vest_id };
                soldier.headgear_ref = new VirtualItem { item_id = kit.headgear_id };
                soldier.wearedItems = new[] { new WearedItem { inventoryReference = new VirtualItem { item_id = kit.weap1_id } } };
            }
            else if (id == "loadout_squadleader") soldier.loadoutNameId = "loadout_unarmed";
            soldier.transform.position = position;
            squad.units.Add(soldier);
            var seat = Array.Find(gun.seats, s => s != null && !s.unitSet);
            if (seat == null) continue;
            seat.unitSet = soldier;
            soldier.CurrentVehicle = gun;
        }
        gun.Crew = squad;
        Created.Add(squad);
        callback?.Invoke(squad);
        yield break;
    }
}
