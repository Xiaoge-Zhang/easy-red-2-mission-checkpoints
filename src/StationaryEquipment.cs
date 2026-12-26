using System;
using System.Collections.Generic;
using MissionEditorBattleData;
using UnityEngine;

namespace ER2MissionCheckpoints;

// A retry instantiates the mission's placed_objects again. Track missing
// equipment and loaded belts by authored site, never by scene object ID.
internal sealed partial class StationaryEquipment
{
    private readonly record struct Site(string Model, Vector3 Position)
    {
        public override string ToString() => Model + " " + GunInterop.Location(Position);
    }

    private readonly List<Site> missing = new();
    private HashSet<Site> transportWitnesses;

    // Exact prop keys from the shipped 2.1.2 missions. "Static" alone would
    // include unrelated map objects and temporarily immobilized vehicles.
    private static readonly HashSet<string> Emplacements = new(StringComparer.Ordinal)
    {
        "Mortar GER", "Mortar USA", "Mortar JAP", "SpigotMortar", "Ger 105 Gun",
        "M101A1 105mm", "QF 25-Pounder", "QF 25-Pounder LW", "Type92 10cm",
        "M1A1 75mm", "Type38_75mm", "Type92 BG", "I5cm Sig33", "15mm GPF",
        "TbtsK 150mm", "Type10 12cm", "Type10 12cm Shield", "Type98_AA",
        "Type98_AA_Wheeled", "Type 96 aa", "Flak38 AA", "Ger Flak 88", "Bofors 40mm",
        "M45Quadmount", "37mm_M3", "Ger Pak 36", "Ger Pak 38", "Ger Pak 40",
        "M1 Gun 57mm", "Jap 47mm", "QF6 Pounder", "QF6 Pounder MkV", "M1937 19-K",
        "M1937 53-K", "Zis-2", "Zis-3"
    };

    private static readonly HashSet<string> MachineGuns = new(StringComparer.Ordinal)
    {
        "Breda37_Tripod", "Breda37_Tripod_AA",
        "Browning 30Cal Stationary", "Browning 30Cal Stationary Bunker",
        "Browning 30Cal Stationary Ground", "Browning M2 Stationary", "Browning_M1917_Tripod",
        "Hotchkiss Stationary Ground", "MG30_31M Tripod", "MG34 Stationary",
        "MG34 Stationary Ground", "MG34 Stationary Bunker", "MG42 Stationary",
        "MG42 Stationary Ground", "MG42 Stationary Bunker", "Madsen_M1924H_Tripod",
        "MaximMG Static", "MaximMG Tripod", "MaximMG Bunker", "MaximMG_AA",
        "Schwarzlose 31M", "Type24HMG", "Type92 Stationary", "Type92 Stationary Bunker",
        "Type92 Stationary Bunker2", "Type92 Stationary Bunker2 Scope", "Type92_LMG_Tripod",
        "Type97 Stationary", "Vickers_MG_EW", "Vickers_MG_LW", "ZB37_Tripod", "ZB37_Tripod_Romanian"
    };

    private static readonly HashSet<string> Transports = new(StringComparer.Ordinal)
    {
        "Type94 Truck", "Type94 Truck Cover", "Bedford MW", "Bedford MW Cover",
        "Citroen 23R", "Citroen 23R Cover", "Fiat626", "Fiat626_nocover1", "Fiat626_nocover2",
        "DUKW", "GMC CCKW cage", "GMC CCKW cage MG", "GMC CCKW cover", "GMC CCKW open", "Opel Blitz",
        "Opel Blitz Cage", "Opel Blitz Cover", "WC 51 Dodge Cargo", "ZisTruck"
    };

    private static bool Recognized(string model) =>
        Emplacements.Contains(model) || MachineGuns.Contains(model) || Transports.Contains(model);

    private static bool Near(Vector3 a, Vector3 b, float radius)
    {
        float x = a.x - b.x, y = a.y - b.y, z = a.z - b.z;
        return x*x + y*y + z*z <= radius*radius;
    }

    // Temporary references exist for this scan only. Both old and new
    // scenes have to agree that a site is unique and not a spawn point.
    private sealed class Placement
    {
        internal Site Site;
        internal bool Protected;
        internal Vehicle Occupant;
    }

    private static List<Placement> Inspect(BattleManager battle)
    {
        var props = MatchData.data?.loadedBattle?.TryCast<MissionEditorBattle>()?.placed_objects;
        var all = Vehicle.allVehicles;
        if (props == null || all == null || all.Count == 0 || battle.phases == null) return null;
        var sites = new List<Placement>();
        for (int i = 0; i < props.Count; ++i)
        {
            var prop = props[i];
            string model = prop?.prop_id?.Trim();
            if (!Recognized(model)) continue;
            var site = new Site(model, prop.position.ToVector3());
            var item = new Placement { Site = site, Protected = prop.indestructible ||
                !string.IsNullOrWhiteSpace(prop.script) || prop.destructiblePhases?.Length > 0 };
            foreach (var other in sites)
                if (other.Site.Model == model && Near(other.Site.Position, site.Position, 2f))
                    item.Protected = other.Protected = true;
            sites.Add(item);
        }
        if (sites.Count == 0) return sites;

        var shifted = new HashSet<string>(StringComparer.Ordinal);
        bool anchored = false, incomplete = false;
        for (int i = 0; i < all.Count; ++i)
        {
            var vehicle = all[i];
            if (!vehicle) { incomplete = true; continue; }
            string model = vehicle.name_id?.Trim();
            if (string.IsNullOrEmpty(model)) return null;
            if (!Recognized(model)) continue;
            var position = vehicle.transform.position;
            bool matched = false;
            foreach (var item in sites)
            {
                if (item.Site.Model != model || !Near(item.Site.Position, position, 1f)) continue;
                matched = true;
                if (item.Occupant || !vehicle.gameObject.activeInHierarchy)
                {
                    item.Protected = true;
                    shifted.Add(model);
                }
                item.Occupant = vehicle;
                if (vehicle.gameObject.activeInHierarchy) anchored = true;
            }
            if (!matched || (Transports.Contains(model) && vehicle.LuaVehicle?.isDestroyed() != true &&
                !Parked(vehicle))) shifted.Add(model);
        }
        // A truck may have driven away. Only consider parking spots if
        // every same-model survivor is accounted for at a distinct site.
        foreach (var item in sites)
        {
            string model = item.Site.Model;
            if (Transports.Contains(model) && (incomplete || shifted.Contains(model)))
                item.Protected = true;
        }

        foreach (var phase in battle.phases)
        {
            if (phase == null) return null;
            for (int side = 0; side < 3; ++side)
            {
                var points = side == 0 ? phase.alliedSpawns : side == 1 ? phase.axisSpawns : phase.civilianSpawns;
                for (int i = 0; points != null && i < points.Length; ++i)
                {
                    var spawns = points[i] ? points[i].spawnOnVehicle : null;
                    for (int j = 0; spawns != null && j < spawns.Length; ++j)
                    {
                        var spawn = spawns[j];
                        if (!spawn) continue;
                        var current = spawn.GetSpawnedVehicle();
                        var origin = spawn.transform.position;
                        foreach (var item in sites)
                            if (Near(item.Site.Position, origin, 3.5f) || (current && item.Occupant == current))
                                item.Protected = true;
                    }
                }
            }
        }
        return anchored ? sites : null;
    }

    private static bool Parked(Vehicle vehicle)
    {
        if (!EmptyMapProp(vehicle)) return false;
        var body = vehicle.GetRigidbody();
        return !body || Near(body.velocity, default, .5f);
    }

    // Only carry authored coordinates across scenes. A new vehicle on reload
    // cannot be its own witness, nor can two other newly recreated props.
    private static HashSet<Site> Witnesses(List<Placement> sites)
    {
        var result = new HashSet<Site>();
        foreach (var item in sites)
            if (!item.Protected && item.Occupant && EmptyMapProp(item.Occupant))
                result.Add(item.Site);
        return result;
    }

    private static string ParkingEvidence(Site target, HashSet<Site> witnesses)
    {
        if (witnesses == null) return null;
        foreach (var site in witnesses)
            if (site.Model == target.Model) return "same model";

        // When all transports of this type are gone, require a local cluster
        // of two different fixed weapon models at their authored positions.
        string nearbyModel = null;
        foreach (var site in witnesses)
        {
            if (Transports.Contains(site.Model) || !Near(site.Position, target.Position, 35f)) continue;
            if (nearbyModel != null && nearbyModel != site.Model) return "two nearby weapon models";
            nearbyModel = site.Model;
        }
        return null;
    }

    internal static StationaryEquipment Capture(BattleManager battle)
    {
        try
        {
            var sites = Inspect(battle);
            if (sites == null) return null;
            var state = new StationaryEquipment();
            state.RememberBelts(sites);
            foreach (var item in sites)
            {
                if (item.Protected || (item.Occupant && item.Occupant.LuaVehicle?.isDestroyed() != true)) continue;
                if (Transports.Contains(item.Site.Model) &&
                    ParkingEvidence(item.Site, state.transportWitnesses ??= Witnesses(sites)) == null) continue;
                state.missing.Add(item.Site);
            }
            return state;
        }
        catch (Exception ex)
        {
            Plugin.Warn("Skipping map equipment snapshot. " + ex.Message);
            return null;
        }
    }

    private static bool EmptyMapProp(Vehicle v)
    {
        if (!v || !v.gameObject.activeInHierarchy || v.vehicleDisabled || v.IsDisabled() ||
            v.LuaVehicle?.isDestroyed() == true || v.GetVehicleFaction() != "Civilian" ||
            !v.IsEmpty() || v.GetSquadInside() != null) return false;
        var seats = v.seats;
        if (seats == null || seats.Length == 0) return false;
        foreach (var seat in seats)
            if (seat?.unitSet) return false;
        foreach (var child in v.gameObject.GetComponentsInChildren<Vehicle>(true))
            if (child && child != v) return false;
        return v.gameObject.GetComponentsInChildren<Soldier>(true).Length == 0;
    }

    internal void Reconcile(BattleManager battle, Action<string> note)
    {
        if (missing.Count == 0 && belts.Count == 0) return;
        try
        {
            var sites = Inspect(battle);
            if (sites == null) { note("map equipment registry could not be verified"); return; }
            var witnesses = transportWitnesses == null ? null : Witnesses(sites);
            witnesses?.IntersectWith(transportWitnesses);
            RestoreBelts(sites, note);
            foreach (var site in missing)
            {
                var candidate = sites.Find(p => p.Site == site);
                if (candidate == null || candidate.Protected || !EmptyMapProp(candidate.Occupant))
                {
                    note("no eligible empty map prop at " + site);
                    continue;
                }
                string evidence = "";
                if (Transports.Contains(site.Model))
                {
                    var reason = ParkingEvidence(site, witnesses);
                    if (reason == null)
                    {
                        note("parking site no longer corroborated at " + site);
                        continue;
                    }
                    evidence = " confirmed by " + reason;
                }
                // In this verified offline scene only, retire this single
                // object without damage, explosions or area cleanup.
                var obj = candidate.Occupant.gameObject;
                obj.SetActive(false);
                UnityEngine.Object.Destroy(obj);
                note("suppressed missing map equipment " + site + evidence);
            }
        }
        catch (Exception ex) { note("stopped map equipment pass. " + ex.Message); }
    }
}
