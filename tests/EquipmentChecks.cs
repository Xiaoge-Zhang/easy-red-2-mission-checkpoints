using System;
using System.Collections.Generic;
using ER2MissionCheckpoints;
using MissionEditorBattleData;
using UnityEngine;

namespace MissionEditorBattleData
{
    public partial class MissionEditorBattle
    {
        public List<MissionEditorProp> placed_objects = new();
    }

    public sealed class MissionEditorProp
    {
        public string prop_id, script;
        public bool indestructible;
        public sbyte[] destructiblePhases;
        public EditorVector3 position;
    }

    public sealed class EditorVector3
    {
        public float x, y, z;
        public Vector3 ToVector3() => new(x, y, z);
    }
}

public partial class BattlePhase
{
    public SpawnManager[] civilianSpawns = Array.Empty<SpawnManager>();
}

internal static partial class Simulation
{
    private static void EquipmentChecks()
    {
        static MissionEditorProp Map(string model, float x)
        {
            var prop = new MissionEditorProp { prop_id = model, position = new() { x = x, y = 5, z = 2 } };
            mission.placed_objects.Add(prop);
            return prop;
        }
        static Vehicle Park(string model, float x) => PlaceGun(model, x, "Civilian");
        const string mortar = "Mortar JAP", aa = "Type98_AA", mg = "Type92_LMG_Tripod", truck = "Type94 Truck";

        // Model the Pushing North discrepancy. The two crewed weapons were
        // mission spawns elsewhere, not the missing map-placed mortar.
        Begin();
        Map(mortar, -41);
        Map(aa, 10); Map(aa, 20); Map(aa, 30);
        Map(mg, 40); Map(mg, 50);
        Park(aa, 10); Park(aa, 20);
        Park(mg, 40); Park(mg, 50).LuaVehicle.Destroyed = true;
        PlaceGun(mortar, 623, "Axis"); PlaceGun(mortar, 628, "Axis");
        for (int i = 0; i < 16; ++i)
        {
            Map(truck, 100 + 10*i);
            if (i < 8) Park(truck, 100.1f + 10*i);
        }
        var snapshot = StationaryEquipment.Capture(battle);
        Check(snapshot != null, "Pushing North placed equipment captured");
        GunFixture.Reset();
        var empty = Park(mortar, -41);
        var intact = Park(aa, 10);
        Park(aa, 20);
        var extraAA = Park(aa, 30);
        Park(mg, 40);
        var extraMG = Park(mg, 50);
        var trucks = new Vehicle[16];
        for (int i = 0; i < trucks.Length; ++i) trucks[i] = Park(truck, 100 + 10*i);
        var notes = new List<string>();
        snapshot.Reconcile(battle, notes.Add);
        Check(!empty.gameObject && !extraAA.gameObject && !extraMG.gameObject && intact.gameObject &&
              notes.FindAll(n => n.StartsWith("suppressed missing map equipment ")).Count == 11 &&
              ResourcesManager.DeletedAreas.Count == 0, "Only missing or destroyed emplacements suppressed");
        for (int i = 0; i < trucks.Length; ++i)
            Check(trucks[i].gameObject.activeInHierarchy == (i < 8), "Correct parked truck at site " + i);

        Begin();
        Map(aa, 0); Park(aa, 0);
        for (int i = 1; i <= 10; ++i) Map(mortar, i*10);
        Map(mortar, 40.8f);
        Map(mortar, 110).script = "controlled";
        Map(mortar, 120).indestructible = true;
        Map(mortar, 130).destructiblePhases = new sbyte[] { 1 };
        Map(truck, 150); Map(truck, 160);
        Park(truck, 150); Park(truck, 184); // displaced survivor
        Map("M3 Stuart v1", 190);
        snapshot = StationaryEquipment.Capture(battle);
        mission.placed_objects.RemoveAt(8); // placement changed on fresh load
        var occupied = Park(mortar, 10); Assign(occupied, "gunner", 0);
        var reserved = new VehicleSpawner { vehiclePrefabID = mortar };
        reserved.transform.position = new Vector3(20, 5, 2);
        battle.phases[1].civilianSpawns = new[] { new SpawnManager { spawnOnVehicle = new[] { reserved } } };
        Park(mortar, 20);
        PlaceGun(mortar, 30, "Axis");
        Park(mortar, 40);
        Park(mortar, 50).gameObject.AddComponent<Soldier>();
        Park(mortar, 60).gameObject.AddComponent<Vehicle>();
        Park(mortar, 70).Crew = new Squad();
        Park(mortar, 80);
        Park(mortar, 90); Park(mortar, 90.3f);
        Park(mortar, 100).vehicleDisabled = true;
        Park(mortar, 110); Park(mortar, 120); Park(mortar, 130);
        Park(truck, 160); Park("M3 Stuart v1", 190);
        snapshot.Reconcile(battle, notes.Add);
        Check(Vehicle.allVehicles.TrueForAll(v => v.gameObject.activeInHierarchy),
              "Protect crew, squads, spawners, scripted, changed, nested, mobile and ambiguous targets");
        GunFixture.Reset();
        Check(StationaryEquipment.Capture(battle) == null, "No absence inference from an empty registry");
        PlaceGun(mortar, 654);
        Check(StationaryEquipment.Capture(battle) == null, "No evidence of authored props in an unrelated registry");

        const string cage = "GMC CCKW cage";

        void PreserveTransport(string reason, Action before, Action<Vehicle> after)
        {
            Begin();
            Map(cage, 10); Map(aa, 0); Map(mg, 20);
            Park(aa, 0); Park(mg, 20);
            before?.Invoke();
            var saved = StationaryEquipment.Capture(battle);
            GunFixture.Reset();
            Park(aa, 0); Park(mg, 20);
            var target = Park(cage, 10);
            after?.Invoke(target);
            saved.Reconcile(battle, notes.Add);
            Check(target.gameObject.activeInHierarchy, "No transport cleanup with " + reason);
        }
        PreserveTransport("an incomplete registry", () => Vehicle.allVehicles.Add(null), null);
        PreserveTransport("only one surviving local weapon", () => Vehicle.allVehicles.RemoveAt(1), null);
        PreserveTransport("two copies of a single weapon model", () => {
            mission.placed_objects[2].prop_id = aa;
            Vehicle.allVehicles[1].name_id = aa;
        }, _ => Vehicle.allVehicles[1].name_id = aa);
        PreserveTransport("a distant second witness", () => {
            mission.placed_objects[2].position.x = 75;
            Vehicle.allVehicles[1].transform.position = new Vector3(75, 5, 2);
        }, _ => Vehicle.allVehicles[1].transform.position = new Vector3(75, 5, 2));
        PreserveTransport("a shifted survivor at capture", () => Park(cage, 250), null);
        PreserveTransport("a shifted survivor at retry", null, _ => Park(cage, 250));
        PreserveTransport("a moving truck", null, v => v.Body.velocity = new Vector3(3, 0, 0));
        PreserveTransport("a scripted witness", () => mission.placed_objects[1].script = "controlled", null);
        PreserveTransport("a replaced witness", null, _ => {
            Vehicle.allVehicles.RemoveAt(1);
            Map(mortar, 22); Park(mortar, 22);
        });
        PreserveTransport("indestructible equipment", () => mission.placed_objects[0].indestructible = true, null);
        PreserveTransport("an occupied truck", null, v => Assign(v, "driver", 0));
        PreserveTransport("an overlapping placement", null, _ => Map(cage, 10.3f));
        PreserveTransport("a spawn-linked vehicle", null, v => {
            var spawn = new VehicleSpawner { vehiclePrefabID = cage, spawnedVehicle = v };
            battle.phases[1].axisSpawns = new[] { new SpawnManager { spawnOnVehicle = new[] { spawn } } };
        });
    }
}
