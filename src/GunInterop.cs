using System;
using System.Collections.Generic;
using UnityEngine;

namespace ER2MissionCheckpoints;

// Managed values only. A new scene must never use the previous scene's
// Vehicle, Soldier, Squad, SpawnManager or IL2CPP array.
internal sealed class GunState
{
    internal string Model, Side, CrewName, Code;
    internal Vector3 Position, Rotation;
    internal int Camo;
    internal short Damage;
    internal readonly List<string> Kits = new();
    internal readonly CrewRestore Crew = new();
    internal VehicleOrigin? Origin;
    internal Vector3? Velocity;
    internal bool Aircraft, PilotRecorded;
    internal readonly List<short[]> Ammo = new();
    internal string Key => Model + " " + GunInterop.Location(Position);
}

internal static class GunInterop
{
    // Stationary indirect-fire weapons in ER2 2.1.2. Exclude AA, AT,
    // ordinary vehicles and self-propelled guns.
    private static readonly HashSet<string> Models = new(StringComparer.OrdinalIgnoreCase)
    {
        "Ger 105 Gun", "M101A1 105mm", "QF 25-Pounder", "QF 25-Pounder LW",
        "Type92 10cm", "M1A1 75mm", "Type38_75mm", "Type92 BG", "I5cm Sig33",
        "15mm GPF", "Mortar GER", "Mortar USA", "Mortar JAP", "SpigotMortar"
    };

    internal static string Location(Vector3 p) =>
        FormattableString.Invariant($"({p.x:0.0},{p.y:0.0},{p.z:0.0})");

    internal static float Distance2(Vector3 a, Vector3 b)
    {
        float x = a.x - b.x, y = a.y - b.y, z = a.z - b.z;
        return x*x + y*y + z*z;
    }

    private static bool Intact(Vehicle gun) =>
        gun && gun.gameObject.activeInHierarchy && !gun.vehicleDisabled && !gun.IsDisabled() &&
        gun.LuaVehicle?.isDestroyed() != true;

    private static bool Living(Soldier s) => s && !s.IsDead && !s.HasSurrended();

    internal static void Spawners(BattlePhase phase, Action<SpawnManager, VehicleSpawner> accept)
    {
        if (phase == null) return;
        for (int side = 0; side < 3; ++side)
        {
            var spawns = side == 0 ? phase.alliedSpawns : side == 1 ? phase.axisSpawns : phase.civilianSpawns;
            for (int i = 0; spawns != null && i < spawns.Length; i++)
            {
                var source = spawns[i];
                var vehicles = source ? source.spawnOnVehicle : null;
                for (int j = 0; vehicles != null && j < vehicles.Length; j++)
                    if (vehicles[j]) accept(source, vehicles[j]);
            }
        }
    }

    internal static void Capture(BattleManager battle, Battlefield state, BattleRun boundaryOwner, BattleRun observed = null)
    {
        var all = Vehicle.allVehicles;
        if (all == null) { state.Add("read_error", "vehicles", "list unavailable"); return; }
        var seen = new HashSet<int>();
        var crew = new HashSet<int>();
        var sources = new VehicleSources(battle, state);

        for (int i = 0; i < all.Count; i++)
        {
            try
            {
                var v = all[i];
                if (!v || !seen.Add(v.GetInstanceID()) || !v.gameObject.activeInHierarchy) continue;
                string model = v.name_id?.Trim() ?? "";
                bool weapon = Models.Contains(model) && !v.IsAA();
                if (!weapon && !Plugin.Diagnostics && (!Plugin.RestoreVehicles || boundaryOwner == null)) continue;
                var gun = new GunState { Model = model, Position = v.transform.position,
                    Rotation = v.transform.eulerAngles, Side = v.GetVehicleFaction(), Damage = v.GetDamage() };
                var alive = Intact(v);
                int occupied = 0;
                var seats = v.seats;
                for (int s = 0; seats != null && s < seats.Length; s++)
                    if (Living(seats[s]?.unitSet)) occupied++;
                if (alive)
                {
                    var link = sources.Find(v, gun, boundaryOwner, occupied, weapon);
                    if (link.spawn) gun.Camo = link.spawn.camoId;
                    if (link.source && !RetryDeployment.ValidSide(battle.battleData, gun.Side))
                        gun.Side = link.source.GetFaction();
                    if (weapon || gun.Origin.HasValue || (Plugin.Diagnostics && occupied > 0))
                    {
                        bool saveKit = boundaryOwner != null && (weapon ? Plugin.RestoreGuns : gun.Origin.HasValue);
                        CrewRestore.RestoredCrew previous = null;
                        if (saveKit && !link.source && boundaryOwner.RestoredCrews.TryGetValue(v.GetInstanceID(), out var prior) &&
                            VehicleSources.SameModel(prior.Model, gun.Model)) previous = prior;
                        try { ReadCrew(v, link.source, gun, battle.battleData, crew, state, saveKit, previous); }
                        catch (Exception ex) { state.Add("read_error", gun.Key + " crew", ex.Message); }
                    }
                    if (weapon)
                    {
                        gun.Origin = null;
                        state.Guns.Add(gun);
                    }
                    else if (gun.Origin.HasValue && VehicleSources.CanCarry(v, gun, battle, state))
                    {
                        state.Vehicles.Add(gun);
                        TankDeployment.Track(boundaryOwner, v, gun);
                    }
                }
                if (!Plugin.Diagnostics && !weapon && !gun.Origin.HasValue) continue;
                string ammo = ReadAmmo(v, gun, state);
                if (!Plugin.Diagnostics) continue;
                string detail = $"side={gun.Side} pos={Location(gun.Position)} rotation={Location(gun.Rotation)} " +
                    $"damage={gun.Damage} seated={occupied} ammo={ammo}";
                state.Add(alive ? "vehicle" : "wreck", model, detail);
                if (v.IsAirVehicle()) sources.RecordFlight(v, gun, state, observed, alive, occupied);
                if (!weapon || !alive) continue;
                state.Add("gun", gun.Key, detail);
                foreach (string kit in gun.Kits)
                    state.Add("crew", gun.Key + "/" + gun.Side + "/" + kit, gun.Code);
            }
            catch (Exception ex) { state.Add("read_error", "vehicle", ex.Message); }
        }
    }

    private static void ReadCrew(Vehicle v, SpawnManager source, GunState gun, BattleData data,
        HashSet<int> assigned, Battlefield state, bool saveKit, CrewRestore.RestoredCrew previous)
    {
        var seats = v.seats;
        if (seats == null) return;
        var squad = v.GetSquadInside();
        void Remember(Soldier person, bool seated)
        {
            if (!Living(person) || !RetryDeployment.ValidSide(data, person.faction)) return;
            if (!seated)
            {
                var vehicle = person.GetCurrentVehicle();
                if (vehicle && vehicle != v) return;
                if (!vehicle && Distance2(person.transform.position, gun.Position) > 25f * 25f) return;
            }
            if (gun.Kits.Count > 0 && gun.Side != person.faction) return;
            if (string.IsNullOrWhiteSpace(person.loadoutNameId))
            {
                state.Add("read_error", gun.Key, "living crew member has no loadout ID");
                return;
            }
            if (!assigned.Add(person.GetInstanceID())) return;
            gun.Side = person.faction;
            gun.Kits.Add(person.loadoutNameId);
            gun.Crew.Capture(person, source, v, state, gun.Key, saveKit, previous);
            squad ??= person.joinedSquad;
        }
        // Capture the driver first. The pilot and rear gunner can share a
        // loadout name, and seat IDs on these aircraft can both be -1.
        if (saveKit && v.IsAirVehicle())
        {
            var plane = v.TryCast<VehiclePlane>();
            var pilot = plane ? plane.GetDriver() : null;
            if (Living(pilot) && pilot.IsAlive && !pilot.IsInjured && pilot.GetCurrentVehicle() == v)
            {
                Remember(pilot, true);
                gun.PilotRecorded = gun.Kits.Count == 1;
            }
        }
        for (int i = 0; i < seats.Length; i++) Remember(seats[i]?.unitSet, true);
        // A dedicated crew may be temporarily dismounted. Never pull an
        // unrelated squad off a shared spawn or another gun.
        if (squad == null && source && source.spawnOnVehicle?.Length == 1 &&
            source.spawnedSquads?.Count == 1) squad = source.spawnedSquads[0];
        if (squad == null || squad.WasCollected) return;
        gun.Code = squad.squadCode;
        gun.CrewName = squad.squadName;
        if (!squad.IsVehicleCrew && !CrewCode(gun.Code)) return;
        var members = squad.units;
        for (int i = 0; members != null && i < members.Count; ++i)
            Remember(members[i], false);
    }

    private static bool CrewCode(string code) => code != null &&
        (code.Contains("artillery", StringComparison.OrdinalIgnoreCase) ||
         code.Contains("mortar", StringComparison.OrdinalIgnoreCase));

    private static string ReadAmmo(Vehicle vehicle, GunState gun, Battlefield state)
    {
        var display = new List<string>();
        try
        {
            foreach (var turret in vehicle.GetComponentsInChildren<TurretGun>(true))
            {
                var counts = turret ? turret.GetNetLoadedAmmoCount() : null;
                var values = new short[counts?.Length ?? 0];
                for (int j = 0; j < values.Length; j++) values[j] = counts[j];
                gun.Ammo.Add(values);
                display.Add(string.Join(",", values));
            }
        }
        catch (Exception ex)
        {
            gun.Ammo.Clear();
            state.Add("read_error", gun.Key + " ammo", ex.Message);
            return "unavailable";
        }
        return display.Count == 0 ? "none" : string.Join("/", display);
    }

    // SpawnVehicleGlobal normally destroys vehicles near its spawn point.
    // Suppress only the synchronous cleanup call for our own exact location.
    [ThreadStatic] private static Vector3? protectedPosition;
    internal static bool AllowCleanup(Vector3 position) =>
        !protectedPosition.HasValue || Distance2(protectedPosition.Value, position) > .0001f;

    internal static void Restore(BattleManager battle, GunState saved, Action<string> note, Action<int> pending, BattleRun owner)
    {
        string key = saved.Key;
        bool carried = saved.Origin.HasValue;
        if (!carried && !Models.Contains(saved.Model)) { note("unsupported " + key); return; }
        if (carried && !owner.EarlierPhases.Contains(saved.Origin.Value.Phase))
        { note("unverified earlier phase " + key); return; }
        float clearance = saved.Aircraft ? 15f : carried ? 5f : 3.5f;
        bool reserved = false;
        Spawners(battle.phases[battle.currentPhaseNum], (_, spawn) =>
        {
            if (Distance2(spawn.transform.position, saved.Position) <= clearance * clearance) reserved = true;
        });
        var all = Vehicle.allVehicles;
        if (all == null) { note("unverified vehicle registry " + key); return; }
        for (int i = 0; i < all.Count; i++)
        {
            var v = all[i];
            if (!v || !v.gameObject.activeInHierarchy) continue;
            float distance = Distance2(v.transform.position, saved.Position);
            if (distance > clearance * clearance) continue;
            note($"retained existing {v.name_id} near {key}, no second spawn");
            // A mission-owned spawner may still have an incoming crew. Never
            // compete with it or replace native occupants or a nearby wreck.
            if (!carried && !reserved && distance <= 1f && Intact(v) && !v.IsAA() && v.IsEmpty() &&
                VehicleSources.SameModel(v.name_id, saved.Model) &&
                v.GetSquadInside() == null && (v.GetVehicleFaction() == saved.Side || v.GetVehicleFaction() == "Civilian"))
            {
                ApplyCondition(battle, saved, v, note);
                RestoreCrew(battle, owner, saved, v, note, pending);
            }
            if (carried && VehicleSources.SameModel(v.name_id, saved.Model))
                owner.NativeMatches.Add(v.GetInstanceID());
            return;
        }
        if (reserved) { note("reserved for native mission spawn " + key); return; }
        if (carried && VehicleSources.NativeReplacement(battle, owner, saved))
        { note("native vehicle present or reserved for " + key); return; }
        Physics.SyncTransforms();
        foreach (var collider in Physics.OverlapSphere(saved.Position, clearance))
        {
            if (!collider || !collider.GetComponentInParent<Vehicle>()) continue;
            note("blocked by nearby vehicle collider " + key);
            return;
        }
        string prefabId = VehicleSources.PrefabId(saved);
        var prefab = ItemsDatabase.GetPropPrefabCached(prefabId);
        if (!prefab || !prefab.GetComponent<Vehicle>()) { note("missing vehicle prefab " + key); return; }
        SquadData prepared = null;
        if (saved.Aircraft)
        {
            if (!saved.PilotRecorded || !saved.Velocity.HasValue ||
                !prefab.GetComponent<Vehicle>().TryCast<VehiclePlane>() || saved.Kits.Count == 0 ||
                (prepared = saved.Crew.Create(saved, note)) == null)
            { note("unverified aircraft or pilot " + key); return; }
            if (Plugin.Diagnostics) VehicleSources.DescribeReinforcements(battle, saved, note);
        }
        Vehicle created;
        protectedPosition = saved.Position;
        try { created = VehicleSpawner.SpawnVehicleGlobal(prefabId, saved.Position, saved.Rotation, saved.Camo); }
        finally { protectedPosition = null; }
        if (!Intact(created)) { note("vehicle spawn failed " + key); return; }
        if (carried)
        {
            owner.Recreated[created.GetInstanceID()] = saved.Origin.Value;
            TankDeployment.Track(owner, created, saved);
            note($"earlier phase {saved.Origin.Value.Phase + 1} vehicle {key}");
        }
        try
        {
            if (saved.Aircraft)
            {
                // Round-trip the same Unity velocity property (m/s). ER2's
                // SetSpeed takes speedKmh. Never steer a plane after handoff.
                var body = created.GetRigidbody();
                if (!body || !created.TryCast<VehiclePlane>())
                    throw new InvalidOperationException("new aircraft has no flight body");
                body.velocity = saved.Velocity.Value;
                note($"aircraft survivor {key} velocity={Location(body.velocity)} side={saved.Side}");
            }
            note($"restored {key}, surviving crew requested={saved.Kits.Count}");
            ApplyCondition(battle, saved, created, note);
            RestoreCrew(battle, owner, saved, created, note, pending, prepared);
        }
        catch
        {
            if (saved.Aircraft && created && created.IsEmpty() && created.GetSquadInside() == null)
            {
                owner.Recreated.Remove(created.GetInstanceID());
                created.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(created.gameObject);
                note("retired newly created aircraft after failed pilot spawn " + key);
            }
            throw;
        }
    }

    private static void ApplyCondition(BattleManager battle, GunState saved, Vehicle created, Action<string> note)
    {
        string key = saved.Key;
        try
        {
            if (RetryDeployment.ValidSide(battle.battleData, saved.Side)) created.SetFaction(saved.Side);
            if (saved.Damage > 0) created.SetDamage(saved.Damage, false);
            int index = 0;
            foreach (var turret in created.GetComponentsInChildren<TurretGun>(true))
            {
                if (index >= saved.Ammo.Count) break;
                var values = saved.Ammo[index++];
                if (values.Length == 0) continue;
                var target = turret ? turret.GetNetLoadedAmmoCount() : null;
                if (target == null || values.Length != target.Length || values.Length % 3 != 0)
                { note("different turret layout " + key); continue; }
                for (int j = 0; j < values.Length; j++) target[j] = values[j];
                turret.SetNetLoadedAmmoCount(target);
            }
        }
        catch (Exception ex) { note($"could not restore vehicle condition {key} {ex.Message}"); }
    }

    private static void RestoreCrew(BattleManager battle, BattleRun owner, GunState saved, Vehicle created,
        Action<string> note, Action<int> pending, SquadData prepared = null)
    {
        string key = saved.Key;
        if (saved.Kits.Count == 0 || !Intact(created) || !created.IsEmpty()) return;
        if (!RetryDeployment.ValidSide(battle.battleData, saved.Side))
        { note("unknown crew side " + key); return; }
        var template = prepared ?? saved.Crew.Create(saved, note);
        if (template == null) return;
        bool waiting = true;
        void Complete()
        {
            if (!waiting) return;
            waiting = false;
            pending(-1);
        }
        Action<Squad> ready = squad =>
        {
            Complete();
            try { note($"crew callback {key} side={saved.Side} expected={saved.Kits.Count} spawned={squad?.units?.Count ?? 0}"); }
            catch (Exception ex) { Plugin.Warn("Crew callback unavailable. " + ex.Message); }
            try { saved.Crew.RememberStock(owner, saved, created, squad); }
            catch (Exception ex) { Plugin.Warn($"Could not retain crew IDs for {key}. {ex.Message}"); }
        };
        pending(1);
        try
        {
            var spawnCrew = SpawnManager.SpawnAISquadGlobal(saved.Side, saved.Crew.Script, template, created.transform.position, 2f, created, ready, -1);
            battle.StartCoroutine(spawnCrew);
        }
        catch { Complete(); throw; }
    }
}
