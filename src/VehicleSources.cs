using System;
using System.Collections.Generic;
using MissionEditorBattleData;
using UnityEngine;

namespace ER2MissionCheckpoints;

internal readonly record struct VehicleOrigin(int Phase, string Model, string Side, string AssetId, bool PlayerCrew = false);

// This index is local to a single snapshot. Only the phase number, model and
// side survive the scene change. A vehicle can move far from its spawn point.
internal sealed class VehicleSources
{
    private readonly record struct Source(int Phase, SpawnManager SourceManager, VehicleSpawner Spawner);
    private readonly Dictionary<int, Source> linked = new();
    private readonly List<Source> definitions = new();
    private bool complete = true;

    // kwaj_finish stores this vehicle as an editor ID, while v.name_id is
    // the display spelling. Keep aliases explicit to avoid merging variants.
    private static string ModelKey(string id) =>
        string.Equals(id?.Trim(), "douglas_sbd_dauntless", StringComparison.OrdinalIgnoreCase)
            ? "Douglas SBD Dauntless" : id?.Trim();

    internal static bool SameModel(string left, string right) =>
        !string.IsNullOrWhiteSpace(left) && string.Equals(ModelKey(left), ModelKey(right), StringComparison.OrdinalIgnoreCase);

    private static bool SlotMatches(VehicleSpawner slot, string model) =>
        SameModel(slot.vehiclePrefabID, model) || SameModel(slot.GetVehicleId(), model);

    private static bool VerifiedPilot(VehiclePlane plane, string side)
    {
        var driver = plane ? plane.GetDriver() : null;
        return driver && driver.IsAlive && !driver.IsDead && !driver.IsInjured &&
            !driver.HasSurrended() && driver.GetCurrentVehicle() == plane && driver.faction == side;
    }

    // These are observations, never inputs to the spawn decision. Look up
    // runtime identity only inside this battle and store value data in reports.
    internal void RecordFlight(Vehicle v, GunState saved, Battlefield state, BattleRun owner, bool intact, int seated)
    {
        try
        {
            var plane = v.TryCast<VehiclePlane>();
            if (!plane) return;
            int id = v.GetInstanceID();
            string source = "unlinked";
            if (owner != null && owner.Recreated.TryGetValue(id, out var restored) && SameModel(restored.Model, saved.Model))
                source = $"restored-p{restored.Phase + 1}";
            else if (linked.TryGetValue(id, out var native)) source = $"native-p{native.Phase + 1}";
            bool pilot = VerifiedPilot(plane, saved.Side);
            var body = plane.GetRigidbody();
            string velocity = body ? GunInterop.Location(body.velocity) : "unknown";
            state.Add("flight", saved.Model, $"source={source} side={saved.Side} intact={intact} pilot={pilot} " +
                $"seated={seated} grounded={plane.isGrounded} pos={GunInterop.Location(saved.Position)} velocity={velocity}");
        }
        catch (Exception ex) { state.Add("read_error", saved.Key + " flight", ex.Message); }
    }

    internal static void DescribeReinforcements(BattleManager battle, GunState saved, Action<string> note)
    {
        try
        {
            GunInterop.Spawners(battle.phases[battle.currentPhaseNum], (source, slot) =>
            {
                if (source.GetFaction() != saved.Side || !SlotMatches(slot, saved.Model)) return;
                var current = slot.GetSpawnedVehicle();
                string status = !current ? "vacant" :
                    VerifiedPilot(current.TryCast<VehiclePlane>(), saved.Side) ? "piloted" : "pilot unverified";
                note($"independent aircraft slot {saved.Model} at {GunInterop.Location(slot.transform.position)} " +
                    $"status={status} type={source.spawnType} respawn={source.respawnDelay:0.00} next={source.nextAvailableSpawn_time:0.00}");
            });
        }
        catch (Exception ex) { note("Could not read reinforcement slot for " + saved.Key + ": " + ex.Message); }
    }

    internal static bool AllowsPlayer(SpawnManager source) => source.spawnType is
        SpawnType.playerAndAI or SpawnType.onlyPlayer or SpawnType.playerAndAIOnlyOnce;

    private static bool AllowsPlayer(Source source, BattleRun owner) =>
        owner.PlayerSpawners.Contains(source.SourceManager.GetInstanceID()) || AllowsPlayer(source.SourceManager);

    private static VehicleOrigin Origin(Source source, string model, string side, bool allowed)
    {
        string id = source.Spawner.vehiclePrefabID;
        if (!SameModel(id, model)) id = source.Spawner.GetVehicleId();
        return new VehicleOrigin(source.Phase, model, side, SameModel(id, model) ? id.Trim() : model, allowed);
    }

    internal static string PrefabId(GunState saved)
    {
        string id = saved.Origin?.AssetId;
        if (id == saved.Model || !SameModel(id, saved.Model)) return saved.Model;
        var prefab = ItemsDatabase.GetPropPrefabCached(id);
        var vehicle = prefab ? prefab.GetComponent<Vehicle>() : null;
        return vehicle && (string.IsNullOrEmpty(vehicle.name_id) || SameModel(vehicle.name_id, saved.Model)) &&
               (!saved.Aircraft || vehicle.TryCast<VehiclePlane>()) ? id : saved.Model;
    }

    internal VehicleSources(BattleManager battle, Battlefield state)
    {
        var phases = battle.phases;
        for (int i = 0; i < phases.Length; ++i)
        {
            int phase = i;
            try
            {
                GunInterop.Spawners(phases[i], (source, spawn) =>
                {
                    var entry = new Source(phase, source, spawn);
                    definitions.Add(entry);
                    var vehicle = spawn.GetSpawnedVehicle();
                    if (vehicle && (!linked.TryGetValue(vehicle.GetInstanceID(), out var old) ||
                                    old.Phase != battle.currentPhaseNum))
                        linked[vehicle.GetInstanceID()] = entry;
                });
            }
            catch (Exception ex)
            {
                complete = false;
                state.Add("read_error", "spawn sources", ex.Message);
            }
        }
    }

    internal (SpawnManager source, VehicleSpawner spawn) Find(Vehicle v, GunState saved, BattleRun owner, int occupied, bool weapon)
    {
        int id = v.GetInstanceID();
        bool track = owner != null && Plugin.RestoreVehicles;
        if (linked.TryGetValue(id, out var exact))
        {
            if (track && exact.Phase != owner.CurrentPhase && owner.EarlierPhases.Contains(exact.Phase))
                saved.Origin = Origin(exact, saved.Model, exact.SourceManager.GetFaction(), AllowsPlayer(exact, owner));
            return (exact.SourceManager, exact.Spawner);
        }
        if (weapon)
        {
            // A mortar can outlive its spawner's reference. Its fixed location
            // still identifies the custom squad even if the map also places
            // another mortar of the same type elsewhere.
            Source? site = null;
            foreach (var candidate in definitions)
            {
                if (GunInterop.Distance2(candidate.Spawner.transform.position, saved.Position) > 4f ||
                    !SlotMatches(candidate.Spawner, saved.Model) ||
                    candidate.SourceManager.GetFaction() != saved.Side) continue;
                if (site.HasValue) return default;
                site = candidate;
            }
            return site is Source original ? (original.SourceManager, original.Spawner) : default;
        }
        if (!track) return default;
        if (owner.Recreated.TryGetValue(id, out var restored) && SameModel(restored.Model, saved.Model))
        {
            saved.Origin = restored;
            if (!RetryDeployment.ValidSide(BattleManager.instance.battleData, saved.Side)) saved.Side = restored.Side;
            return default;
        }
        // A deactivated spawner can lose the back-reference. Require a living
        // crew and a visited phase. A released airborne survivor may share
        // its model with an independent source in the new phase.
        // Never infer the origin of an empty map prop from its name alone.
        if (!complete || occupied == 0 || string.IsNullOrEmpty(saved.Model)) return default;
        Source? prior = null;
        bool ambiguous = false, sharedAircraft = false, playerCrew = true;
        foreach (var candidate in definitions)
        {
            if (!SlotMatches(candidate.Spawner, saved.Model) ||
                candidate.SourceManager.GetFaction() != saved.Side) continue;
            if (candidate.Phase == owner.CurrentPhase)
            {
                if (!v.IsAirVehicle()) return default;
                sharedAircraft = true;
                continue;
            }
            if (!owner.EarlierPhases.Contains(candidate.Phase)) continue;
            // A released vehicle may have several matching earlier spawners.
            // Only offer it if every possible source permitted the player.
            playerCrew &= AllowsPlayer(candidate, owner);
            if (prior.HasValue) ambiguous = true;
            prior = candidate;
        }
        if (!prior.HasValue) return default;
        var match = prior.Value;
        // Without a live back-reference an occupied map prop could have
        // driven away from its original location. Do not treat it as a spawn.
        var props = MatchData.data?.loadedBattle?.TryCast<MissionEditorBattle>()?.placed_objects;
        if (props == null) return default;
        for (int i = 0; i < props.Count; i++)
        {
            var prop = props[i];
            if (!SameModel(prop?.prop_id, saved.Model)) continue;
            // Kwajalein also places three unrelated empty hulls. An occupied
            // fourth at the exact earlier spawn is distinct from those props.
            if (!SameModel(saved.Model, "Battleship USA 1") || ambiguous ||
                GunInterop.Distance2(match.Spawner.transform.position, saved.Position) > 1f ||
                GunInterop.Distance2(prop.position.ToVector3(), saved.Position) <= 25f) return default;
        }
        saved.Origin = Origin(match, saved.Model, saved.Side, playerCrew);
        // Different historical units can use different custom uniforms.
        // In that case use live equipment instead of guessing the template.
        return ambiguous || sharedAircraft ? default : (match.SourceManager, match.Spawner);
    }

    private static bool Finite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);

    internal static bool CanCarry(Vehicle v, GunState saved, BattleManager battle, Battlefield state)
    {
        if (string.IsNullOrWhiteSpace(saved.Model) || !Finite(saved.Position) || !Finite(saved.Rotation) ||
            !RetryDeployment.ValidSide(battle.battleData, saved.Side))
        {
            state.Add("read_error", saved.Key, "unverified vehicle placement or side");
            return false;
        }
        saved.Aircraft = v.IsAirVehicle();
        if (saved.Aircraft)
        {
            // Do not drop an empty or motionless aircraft into the world.
            var body = v.GetRigidbody();
            if (!body || !saved.PilotRecorded || saved.Kits.Count == 0 || !v.TryCast<VehiclePlane>())
            {
                state.Events.Add("Skipped " + saved.Key + " without live pilot or supported aircraft motion.");
                return false;
            }
            var speed = body.velocity;
            if (!Finite(speed) || speed.x*speed.x + speed.y*speed.y + speed.z*speed.z < 1f)
            {
                state.Events.Add("Skipped " + saved.Key + " without usable aircraft velocity.");
                return false;
            }
            saved.Velocity = speed;
        }
        state.Events.Add($"Saved {saved.Key} from phase {saved.Origin.Value.Phase + 1} side={saved.Side} crew={saved.Kits.Count}");
        return true;
    }

    // A current-sector aircraft slot is an independent reinforcement. Its
    // presence, even if filled, says nothing about a previous-sector plane.
    // Keep the existing vehicle replacement policy for non-aircraft only.
    internal static bool NativeReplacement(BattleManager battle, BattleRun owner, GunState saved)
    {
        if (saved.Aircraft) return false;
        var candidates = owner.Latest.Value.Inventory.Boundary.Vehicles;
        var vehicles = Vehicle.allVehicles;
        // A reserved slot may finish spawning between two restore frames.
        // Its new object must not offset a second original survivor.
        int? vacant = null;
        GunInterop.Spawners(battle.phases[battle.currentPhaseNum], (source, slot) =>
        {
            if (source.GetFaction() != saved.Side || !SlotMatches(slot, saved.Model)) return;
            int id = slot.GetInstanceID();
            var active = slot.GetSpawnedVehicle();
            if (owner.ReservedSlots.Contains(id))
            {
                if (active) owner.NativeMatches.Add(active.GetInstanceID());
                return;
            }
            // ER2 can instantiate a vehicle one frame before its native
            // squad boards. Treat an intact, empty vehicle as pending too.
            if (vacant.HasValue || (active && (!active.gameObject.activeInHierarchy ||
                active.vehicleDisabled || active.IsDisabled() || active.LuaVehicle?.isDestroyed() == true ||
                !active.IsEmpty() || !SameModel(active.name_id, saved.Model)))) return;
            const float radius = 5f;
            foreach (var candidate in candidates)
                if (candidate.Side == saved.Side && SameModel(candidate.Model, saved.Model) &&
                    GunInterop.Distance2(slot.transform.position, candidate.Position) <= radius * radius)
                    return;
            vacant = id;
        });
        for (int i = 0; i < vehicles.Count; ++i)
        {
            var other = vehicles[i];
            if (!other || !other.gameObject.activeInHierarchy || other.vehicleDisabled || other.IsDisabled() ||
                other.LuaVehicle?.isDestroyed() == true || other.IsEmpty() ||
                !SameModel(other.name_id, saved.Model) ||
                other.GetVehicleFaction() != saved.Side) continue;
            int id = other.GetInstanceID();
            if (owner.Recreated.ContainsKey(id) || owner.NativeMatches.Contains(id)) continue;
            // The local clearance check will already count it at that site.
            // Do not also credit it against a more distant saved vehicle.
            bool local = false;
            foreach (var slot in candidates)
            {
                if (!SameModel(slot.Model, saved.Model)) continue;
                float radius = slot.Aircraft ? 15f : 5f;
                if (GunInterop.Distance2(other.transform.position, slot.Position) <= radius * radius)
                { local = true; break; }
            }
            if (local) continue;
            owner.NativeMatches.Add(id);
            return true;
        }
        // A delayed native ground vehicle can still be pending at 0.75 s.
        // Reserve at most one survivor per vacant current-phase spawn.
        return vacant.HasValue && owner.ReservedSlots.Add(vacant.Value);
    }
}
