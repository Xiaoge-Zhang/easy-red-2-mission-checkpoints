using System.Collections.Generic;
using System.IO;
using BepInEx.Logging;
using ER2MissionCheckpoints;
using UnityEngine;

internal static partial class Simulation
{
    private static SpawnManager LinkVehicle(Vehicle vehicle, int phase, bool release = false)
    {
        var source = new SpawnManager { Faction = vehicle.Faction, spawnOnVehicle = new[]
        {
            new VehicleSpawner { vehiclePrefabID = vehicle.name_id, spawnedVehicle = release ? null : vehicle }
        }};
        source.spawnOnVehicle[0].transform.position = new Vector3(-999, 1, 2);
        var entries = new List<SpawnManager>(battle.phases[phase].alliedSpawns) { source };
        battle.phases[phase].alliedSpawns = entries.ToArray();
        return source;
    }

    private static void VehicleChecks()
    {
        const string tank = "M3 Stuart v1", ship = "Battleship USA 1", plane = "ZeroDrivable";
        void Load()
        {
            GunFixture.Reset();
            CreateBattle("kwaj_north");
            var planePrefab = new GameObject(plane);
            planePrefab.AddComponent<VehiclePlane>().name_id = plane;
            ItemsDatabase.Prefabs[plane] = planePrefab;
            ItemsDatabase.GetPropPrefabCached(tank).GetComponent<Vehicle>().Guns[0].Ammo = new short[3];
            Initialize();
        }
        void FinishPass()
        {
            ObserveFor(0); ObserveFor(1);
            for (int i = 0; i < 12; i++) ObserveFor(.02);
            ObserveFor(5);
        }
        Begin("ME_Kwajalein_0f76s025");
        Load();
        var battleship = PlaceGun(ship, -275);
        Assign(battleship, "captain", 0);
        Assign(battleship, "loader", 1);
        LinkVehicle(battleship, 0);
        Advance(); Advance();
        var stuart = PlaceGun(tank, 422);
        Assign(stuart, "tank_commander", 0);
        Assign(stuart, "tank_driver", 1);
        Assign(stuart, "casualty", 2).IsDead = true;
        LinkVehicle(stuart, 2, true);
        var fighter = new VehiclePlane { name_id = plane, Faction = "Axis", Damage = 230 };
        fighter.transform.position = new Vector3(-626, 417, -1473);
        var speed = fighter.Body.velocity = new Vector3(77, -1, 25);
        Vehicle.allVehicles.Add(fighter);
        Assign(fighter, "pilot", 0);
        LinkVehicle(fighter, 1);
        var noPilot = new VehiclePlane { name_id = plane, Faction = "Axis" };
        Vehicle.allVehicles.Add(noPilot);
        LinkVehicle(noPilot, 1);
        var wreck = PlaceGun("Destroyed", 110);
        wreck.LuaVehicle.Destroyed = true;
        LinkVehicle(wreck, 2);
        var current = PlaceGun("Douglas SBD Dauntless", 360);
        Assign(current, "pilot", 0);
        LinkVehicle(current, 3);
        var future = PlaceGun("Future", 540);
        LinkVehicle(future, 4);
        PlaceGun(tank, 50); // unlinked, no crew
        PlaceGun("Type94 Truck", 210, "Civilian");
        Advance();
        stuart.Damage = 1;
        fighter.Body.velocity = default;
        Press(); Load(); FinishPass();
        Check(battle.currentPhaseNum == 3 && VehicleSpawner.Created.Count == 3 &&
              VehicleSpawner.Created[0].name_id == ship && VehicleSpawner.Created[1].name_id == tank &&
              VehicleSpawner.Created[2].name_id == plane, "Earlier phase vehicles only, live links and released sources");
        var returned = VehicleSpawner.Created[1];
        Check(returned.Crew.units.Count == 2 && returned.Damage == 14 && returned.Guns[0].Ammo[1] == 4 &&
              returned.transform.position == stuart.transform.position && returned.Faction == "Allies",
              "Preserve tank, surviving crew, condition and ammunition");
        Check(VehicleSpawner.Created[2].Crew.units[0].faction == "Axis" &&
              VehicleSpawner.Created[2].Body.velocity == speed && ResourcesManager.DeletedAreas.Count == 0,
              "Crewed aircraft speed and side, no automatic vehicle clearance");

        // Advance the restored battle again. Sources are gone and the tank moved.
        returned.transform.position = new Vector3(700, 2, -40);
        Advance(); Press(); Load(); FinishPass();
        Check(battle.currentPhaseNum == 4 && VehicleSpawner.Created.Count == 3 &&
              VehicleSpawner.Created[1].transform.position == returned.transform.position,
              "Provenance survives later phase and movement without a stale vehicle reference");
        Press(); Load();
        var replacement = PlaceGun(tank, 650);
        Assign(replacement, "native_driver", 0);
        PlaceGun("obstruction", -274);
        PlaceGun("obstruction", 250).transform.position = new Vector3(-626, 417, -1471);
        FinishPass();
        Check(VehicleSpawner.Created.Count == 0 && replacement.Crew.units.Count == 1,
              "Current-phase replacements and nearby vehicles protected");
        Press(full:true); Load(); FinishPass();
        Check(VehicleSpawner.Created.Count == 0 && battle.currentPhaseNum == 0,
              "No vehicle replay on full restart");

        Begin(); Initialize();
        var first = PlaceGun(tank, 100);
        LinkVehicle(first, 0); Assign(first, "driver", 0);
        var second = PlaceGun(tank, 220);
        LinkVehicle(second, 0); Assign(second, "driver", 0);
        Advance(); Press(); GunFixture.Reset(); CreateBattle(); Initialize();
        var moved = PlaceGun(tank, 410); Assign(moved, "driver", 0);
        FinishPass();
        Check(VehicleSpawner.Created.Count == 1 && Vehicle.allVehicles.Count == 2,
              "Count each native replacement at most once");
        Press(); GunFixture.Reset(); CreateBattle(); Initialize();
        var atSecond = PlaceGun(tank, 220); Assign(atSecond, "driver", 0);
        FinishPass();
        Check(VehicleSpawner.Created.Count == 1 && VehicleSpawner.Created[0].transform.position.x == 100 &&
              Vehicle.allVehicles.Count == 2, "The native tank at B must not also count against missing tank A");
        Press(); GunFixture.Reset(); CreateBattle(); Initialize();
        var delayed = new VehicleSpawner { vehiclePrefabID = tank };
        delayed.transform.position = new Vector3(850, 5, 0);
        battle.phases[1].alliedSpawns = new[] { new SpawnManager { Faction = "Allies", spawnOnVehicle = new[] { delayed } } };
        FinishPass();
        Check(VehicleSpawner.Created.Count == 1, "Reserve one survivor for one pending vehicle of the same side and model");
        Plugin.RestoreVehicles = false;
        Press(); GunFixture.Reset(); CreateBattle(); Initialize(); FinishPass();
        Check(VehicleSpawner.Created.Count == 0, "Vehicle opt-out independent of gun setting");
        Plugin.RestoreVehicles = true;
        Begin(); Initialize();
        var prop = PlaceGun(tank, 540);
        Assign(prop, "driver", 0); LinkVehicle(prop, 0, true);
        mission.placed_objects.Add(new MissionEditorBattleData.MissionEditorProp { prop_id = tank, position = new() { x = 55 } });
        Advance(); Press(); GunFixture.Reset(); CreateBattle(); Initialize(); FinishPass();
        Check(VehicleSpawner.Created.Count == 0, "Unlinked map vehicle is not proof of an earlier-phase spawn");

        Begin(); Initialize();
        var savedGun = PlaceGun("Mortar JAP", 40, "Axis");
        Assign(savedGun, "gunner", 0);
        Advance(); Press(); GunFixture.Reset(); CreateBattle(); Initialize();
        var neutral = PlaceGun("Mortar JAP", 40, "Civilian");
        neutral.Damage = 90; neutral.Guns[0].Ammo[1] = 27;
        FinishPass();
        Check(VehicleSpawner.Created.Count == 0 && neutral.Crew?.units.Count == 1 &&
              neutral.Faction == "Axis" && neutral.Damage == 14 && neutral.Guns[0].Ammo[1] == 4,
              "Existing neutral map mortar gets saved crew and condition without duplication");

        AnzioAircraftChecks();
        KwajaleinVehicleChecks();
    }

    private static VehiclePlane Airborne(string name, string side, float x)
    {
        var aircraft = new VehiclePlane { name_id = name, Faction = side, Damage = 230 };
        aircraft.transform.position = new Vector3(x, 472, 1842);
        aircraft.Body.velocity = new Vector3(77, -1, 25);
        Vehicle.allVehicles.Add(aircraft);
        Assign(aircraft, "pilot", 0);
        return aircraft;
    }

    private static void AnzioAircraftChecks()
    {
        const string model = "BF-109";
        static void Load()
        {
            GunFixture.Reset();
            CreateBattle("anzio_forest");
            var prefab = new GameObject(model);
            var plane = prefab.AddComponent<VehiclePlane>();
            plane.name_id = model;
            plane.Guns[0].Ammo = new short[3];
            ItemsDatabase.Prefabs[model] = prefab;
            Initialize();
        }

        // A phase-1 fighter with depleted ammunition survives the push. The
        // phase-2 spawner may produce another fighter, or remain vacant.
        bool diagnostics = Plugin.Diagnostics;
        Plugin.Diagnostics = false;
        Begin(Forest); Load();
        var veteran = Airborne(model, "Axis", -1075);
        veteran.Guns[0].Ammo = new short[] { 0, 12, 40 };
        LinkVehicle(veteran, 0);
        LinkVehicle(veteran, 1, true);
        var deadPilot = Airborne(model, "Axis", 200);
        deadPilot.seats[0].unitSet.IsDead = true;
        Assign(deadPilot, "passenger", 1);
        LinkVehicle(deadPilot, 0);
        var parked = Airborne(model, "Axis", 300);
        parked.Body.velocity = default;
        LinkVehicle(parked, 0);
        var invalid = Airborne(model, "Axis", 400);
        invalid.Body.velocity = new Vector3(float.NaN, 0, 0);
        LinkVehicle(invalid, 0);
        Advance();

        foreach (int arrival in new[] { -1, 0, 18 })
        {
            Press(); Load();
            var slot = LinkVehicle(veteran, 1, true).spawnOnVehicle[0];
            slot.transform.position = new Vector3(-480, 63, -135);
            if (arrival == 0) slot.spawnedVehicle = Airborne(model, "Axis", -470);
            ObserveFor(0); ObserveFor(.76);
            Check(VehicleSpawner.Created.Count == 1, "Restore Anzio survivor independently of the next fighter slot");
            var restored = VehicleSpawner.Created[0];
            Check(restored.HasDriverAlive && restored.Faction == "Axis" && restored.Crew.units.Count == 1 &&
                  restored.transform.position == veteran.transform.position && restored.Body.velocity == veteran.Body.velocity &&
                  restored.Guns[0].Ammo[1] == 12, "Anzio survivor retains pilot, faction, position, speed and ammunition");
            for (int i = 0; i < 3; ++i) ObserveFor(.02);
            ObserveFor(5); ObserveFor(12.18);
            if (arrival == 18) slot.spawnedVehicle = Airborne(model, "Axis", -470);
            ObserveFor(12); ObserveFor(65);
            Check(VehicleSpawner.Created.Count == 1 && SpawnManager.Created.Count == 1 &&
                  Vehicle.allVehicles.Count == (arrival < 0 ? 1 : 2) && Vehicle.allVehicles.Contains(restored) &&
                  (arrival < 0 ? !slot.spawnedVehicle : slot.spawnedVehicle != restored && slot.spawnedVehicle.HasDriverAlive),
                  "No extra restoration after delayed reinforcement, vacant slot, dead pilot or invalid speed");
        }

        foreach (bool reservedSite in new[] { false, true })
        {
            Press(); Load();
            var edge = new Vector3(-1060, 472, 1842); // Exactly 15 m from the saved position.
            if (reservedSite) LinkVehicle(veteran, 1, true).spawnOnVehicle[0].transform.position = edge;
            else PlaceGun("obstruction", 0).transform.position = edge;
            ObserveFor(0); ObserveFor(1); ObserveFor(6); ObserveFor(30);
            Check(VehicleSpawner.Created.Count == 0 && SpawnManager.Created.Count == 0 &&
                  ResourcesManager.DeletedAreas.Count == 0, "Aircraft clearance protects nearby vehicles and spawn sites");
        }
        Plugin.RestoreVehicles = false;
        Press(); Load(); ObserveFor(0); ObserveFor(1); ObserveFor(6);
        Check(VehicleSpawner.Created.Count == 0, "Vehicle opt-out includes airborne survivors");
        Plugin.RestoreVehicles = true;
        Press(); Load(); ObserveFor(0); Advance(); ObserveFor(1); ObserveFor(6);
        Check(VehicleSpawner.Created.Count == 0, "An intervening phase cancels the old aircraft replay");

        // A matching total can hide a missing pilot. Check the actual report
        // with a native reinforcement and a survivor of the same model.
        Plugin.Diagnostics = true;
        Begin(Forest); Load();
        var original = Airborne(model, "Axis", -1075);
        LinkVehicle(original, 0);
        Advance(); ObserveFor(0); ObserveFor(5); ObserveFor(25);
        Press(); Load();
        var reinforcement = Airborne(model, "Axis", -470);
        LinkVehicle(reinforcement, 1);
        ObserveFor(0); ObserveFor(1); ObserveFor(5);
        string report = LastReport();
        string early = File.ReadAllText(report);
        Check(early.Contains("source=native-p1 side=Axis intact=True pilot=True") &&
              early.Contains("source=restored-p1 side=Axis intact=True pilot=True") &&
              early.Contains("source=native-p2 side=Axis intact=True pilot=True"),
              "Flight report distinguishes the restored pilot and the new native pilot");
        var plane = VehicleSpawner.Created[0];
        plane.seats[0].unitSet.IsInjured = true;
        Assign(plane, "gunner", 1);
        ObserveFor(25);
        string late = File.ReadAllText(report);
        Check(late.Contains("original30_to_retry30") &&
              late.Contains("source=restored-p1 side=Axis intact=True pilot=False") &&
              VehicleSpawner.Created.Count == 1, "A passenger cannot conceal an injured pilot or trigger a second spawn");
        Plugin.Diagnostics = diagnostics;
    }

    private static void KwajaleinVehicleChecks()
    {
        const string file = "ME_Kwajalein_p4wn2gax", ship = "Battleship USA 1", zero = "ZeroDrivable";
        const string sbd = "Douglas SBD Dauntless", asset = "douglas_sbd_dauntless";
        static void Load()
        {
            GunFixture.Reset();
            CreateBattle("kwaj_finish", 6);
            battle.battleData.gameMode = GameMode.PushTheFrontline;
            battle.currentPhaseNum = mission.startPhase = 2;
            foreach (var model in new[] { asset, zero })
            {
                var prefab = new GameObject(model);
                prefab.AddComponent<VehiclePlane>().name_id = model == asset ? sbd : model;
                ItemsDatabase.Prefabs[model] = prefab;
            }
            ItemsDatabase.Missing.Add(sbd);
            Initialize();
        }

        // A previous-phase ship can be unlinked after a retreat. Three other
        // battleships of that model are map props away from the crewed vessel.
        foreach (bool overlap in new[] { false, true })
        {
            Begin(file); Load();
            battle.currentPhaseNum = 1;
            GameBridge.AfterPhase(battle, 1);
            Advance();
            var survivor = PlaceGun(ship, 1546.5f);
            Assign(survivor, "tank_crew", 0);
            survivor.transform.position = new Vector3(1546.5f, 0, 656.1f);
            var link = LinkVehicle(survivor, 1, true);
            link.spawnOnVehicle[0].transform.position = survivor.transform.position;
            mission.placed_objects.Add(new() { prop_id = ship, position = new() { x = 1407.4f, z = 1036.9f } });
            if (overlap) mission.placed_objects.Add(new() { prop_id = ship, position = new() { x = 1546.5f, z = 656.1f } });
            PlaceGun("Parachute_BASE", 518, "Civilian");
            Advance(); Press(); Load();
            ObserveFor(0); ObserveFor(1); ObserveFor(5);
            Check(VehicleSpawner.Created.Count == (overlap ? 0 : 1) &&
                  (overlap || VehicleSpawner.Created[0].name_id == ship),
                  "Released ship matched only at the previous exact non-map spawn, no empty parachute");
        }

        // Both Zeros survived the original push. A distinct reinforcement
        // arrives between the two restoration frames.
        Begin(file); Load();
        var first = Airborne(zero, "Axis", 1241.5f);
        var second = Airborne(zero, "Axis", 1814.5f);
        LinkVehicle(first, 1, true); LinkVehicle(second, 2, true);
        LinkVehicle(first, 3, true);
        Advance(); Press(); Load();
        var delayed = LinkVehicle(first, 3, true).spawnOnVehicle[0];
        ObserveFor(0); ObserveFor(1);
        Check(VehicleSpawner.Created.Count == 1 && VehicleSpawner.Created[0].HasDriverAlive &&
              VehicleSpawner.Created[0].transform.position == first.transform.position,
              "A vacant phase 4 slot does not replace the first Zero");
        delayed.spawnedVehicle = Airborne(zero, "Axis", -219.4f);
        ObserveFor(.02); ObserveFor(6);
        Check(Vehicle.allVehicles.Count == 3 && VehicleSpawner.Created.Count == 2 &&
              VehicleSpawner.Created[1].transform.position == second.transform.position &&
              VehicleSpawner.Created[1].HasDriverAlive && delayed.spawnedVehicle.HasDriverAlive,
              "A separate native reinforcement cannot consume the second Zero");
        Press(); Load();
        var boarding = new VehiclePlane { name_id = zero, Faction = "Axis" };
        boarding.transform.position = new Vector3(-390, 26, 1113);
        Vehicle.allVehicles.Add(boarding);
        LinkVehicle(boarding, 3);
        ObserveFor(0); ObserveFor(1); ObserveFor(.02); ObserveFor(6);
        Check(VehicleSpawner.Created.Count == 2 && Vehicle.allVehicles.Count == 3 &&
              boarding.IsEmpty() && boarding.Crew == null,
              "Preserve both survivors without assigning their pilots to an uncrewed native plane");

        // The phase 4 reinforcement is the only surviving Zero at the phase 5 boundary.
        Begin(file); Load(); Advance();
        var veteran = Airborne(zero, "Axis", 674.6f);
        veteran.Damage = 211;
        LinkVehicle(veteran, 3);
        LinkVehicle(veteran, 4, true);
        Advance(); Press(); Load();
        var fresh = Airborne(zero, "Axis", -339);
        LinkVehicle(fresh, 4);
        ObserveFor(0); ObserveFor(1); ObserveFor(5); ObserveFor(25);
        Check(battle.currentPhaseNum == 4 && VehicleSpawner.Created.Count == 1 && Vehicle.allVehicles.Count == 2 &&
              VehicleSpawner.Created[0].Damage == 211 && VehicleSpawner.Created[0].HasDriverAlive &&
              fresh.Damage == 230 && fresh.HasDriverAlive,
              "Phase 5 preserves the earlier Zero and the independently spawned reinforcement");
        Press(); Load(); ObserveFor(0);
        CreateBattle("cas_railway"); ObserveFor(1); ObserveFor(6);
        Check(VehicleSpawner.Created.Count == 0, "A different battle cannot inherit a pending fighter restoration");

        Begin(file); Load();
        var bomber = Airborne(sbd, "Allies", 1480.3f);
        LinkVehicle(bomber, 2).spawnOnVehicle[0].vehiclePrefabID = asset;
        Advance(); Press(); Load();
        LinkVehicle(bomber, 3, true).spawnOnVehicle[0].vehiclePrefabID = asset;
        ObserveFor(0); ObserveFor(1); ObserveFor(6);
        Check(VehicleSpawner.Created.Count == 1 && VehicleSpawner.Created[0].name_id == asset &&
              VehicleSpawner.Created[0].HasDriverAlive && VehicleSources.SameModel(asset, sbd),
              "A vacant slot with the Dauntless editor ID does not consume the airborne survivor");
        Press(); Load(); ObserveFor(0); ObserveFor(1); ObserveFor(6);
        Check(VehicleSpawner.Created.Count == 1 && VehicleSpawner.Created[0].name_id == asset &&
              VehicleSpawner.Created[0].Body.velocity == bomber.Body.velocity,
              "When native slot absent restore with the actual asset ID and original speed");
        Check(!VehicleSources.SameModel("M3 Stuart v1", "M3_Stuart_v1") &&
              !VehicleSources.SameModel("M3 Stuart v1", "M3 Stuart v2"), "Do not infer aliases for unrelated models");
    }

    private static string LastReport()
    {
        const string prefix = "Checkpoint comparison: ";
        string path = ManualLogSource.Lines.FindLast(s => s.StartsWith(prefix))?.Substring(prefix.Length);
        Check(path != null && File.Exists(path), "Report exists in the test folder");
        return path;
    }

    private static void FollowUpChecks()
    {
        Plugin.Diagnostics = true;
        Begin(); Initialize();
        PlaceGun("M3 Stuart v1", 200);
        Advance(); ObserveFor(0); ObserveFor(5.1);
        PlaceGun("F4F Wildcat", 340);
        ObserveFor(25);
        Press(); GunFixture.Reset(); CreateBattle(); Initialize();
        ObserveFor(0); ObserveFor(1); ObserveFor(4.2);
        string path = LastReport();
        string early = File.ReadAllText(path);
        Check(early.Contains("settled_to_final\tmissing\tvehicle\tM3 Stuart v1") &&
              !early.Contains("final_to_30s"), "Early sample is written before follow-up");
        Pause.Paused = true; ObserveFor(130); Pause.Paused = false;
        ObserveFor(21);
        Check(File.ReadAllText(path) == early, "Paused time neither completes nor cancels comparison");
        PlaceGun("F4F Wildcat", 340);
        ObserveFor(4);
        string late = File.ReadAllText(path);
        Check(late.Contains("final_to_30s\tadded\tvehicle\tF4F Wildcat") &&
              late.Contains("original30_to_retry30\tsame\tvehicle\tF4F Wildcat") &&
              late.Contains("boundary_to_30s\tmissing\tvehicle\tM3 Stuart v1") &&
              late.Contains("complete"), "Distinguish delayed arrival from still missing at 30s");
        ObserveFor(60);
        Check(File.ReadAllText(path) == late, "No extra writes or late vehicle intervention");

        Begin(); Initialize(); Advance(); ObserveFor(0); ObserveFor(6);
        Press(); GunFixture.Reset(); CreateBattle(); Initialize(); ObserveFor(0); ObserveFor(1); ObserveFor(5); ObserveFor(25);
        string unmatched = File.ReadAllText(LastReport());
        Check(unmatched.Contains("final_to_30s") && !unmatched.Contains("original30_to_retry30") &&
              unmatched.Contains("No matched 30s baseline"), "No invented baseline after an early retry");

        Begin(); Initialize(); Advance(); ObserveFor(0); ObserveFor(6);
        Press(); GunFixture.Reset(); CreateBattle(); Initialize(); ObserveFor(0); ObserveFor(1); ObserveFor(5);
        path = LastReport();
        Advance(); ObserveFor(40);
        string shortReport = File.ReadAllText(path);
        Check(shortReport.Contains("phase changed") && shortReport.Contains("30-second comparison unavailable") &&
              !shortReport.Contains("final_to_30s"), "Never compare across phases");
        Plugin.Diagnostics = false;
    }
}
