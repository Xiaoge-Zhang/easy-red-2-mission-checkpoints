using System;
using System.IO;
using BepInEx.Logging;
using ER2MissionCheckpoints;
using UnityEngine;

internal static partial class Simulation
{
    private static Vehicle PlaceGun(string model, float x, string side = "Allies")
    {
        var v = new Vehicle { name_id = model, Faction = side };
        v.transform.position = new Vector3(x, 5, 2);
        v.transform.eulerAngles = new Vector3(3, 90, 4);
        v.Guns[0].Ammo = new short[] { 1, 4, 28 };
        v.Damage = 14;
        Vehicle.allVehicles.Add(v);
        return v;
    }

    private static Soldier Assign(Vehicle v, string loadout, int seat)
    {
        v.Crew ??= new Squad { squadName = "Battery", squadCode = "artilleryCrew" };
        var soldier = new Soldier { faction = v.Faction, joinedSquad = v.Crew, loadoutNameId = loadout };
        v.Crew.units.Add(soldier);
        soldier.transform.position = v.transform.position;
        if (seat >= 0)
        {
            v.seats[seat].unitSet = soldier;
            soldier.CurrentVehicle = v;
        }
        return soldier;
    }

    private static void ObserveFor(double seconds)
    {
        Time.realtimeSinceStartupAsDouble += seconds;
        if (!Pause.IsPaused()) Time.timeAsDouble += seconds;
        GameBridge.UpdateObservation();
    }

    private static void LoadFlyover()
    {
        GunFixture.Reset();
        CreateBattle("anzio_flyover", 4);
        battle.battleData.gameMode = GameMode.Custom;
        foreach (var phase in battle.phases) phase.objectives = Array.Empty<MissionObjective>();
        Initialize();
    }

    private static void GunChecks()
    {
        Plugin.Diagnostics = true;
        Begin(Flyover); Campaign(); LoadFlyover();
        BattleManager.PlayerFaction = "Axis";
        Vehicle first = PlaceGun("Mortar USA", -1046);
        Assign(first, "gunner", 0);
        Assign(first, "loader", 1).IsDead = true;
        Assign(first, "assistant", -1);
        Assign(first, "captured", 2).Surrendered = true;
        PlaceGun("Mortar USA", -1041.4f);
        var howitzer = PlaceGun("Ger 105 Gun", 55, "Axis");
        Assign(howitzer, "germanGunner", 0);
        PlaceGun("Mortar JAP", 90).LuaVehicle.Destroyed = true;
        PlaceGun("M101A1 105mm", 110).vehicleDisabled = true;
        PlaceGun("QF 25-Pounder", 140).AA = true;
        PlaceGun("Wespe", 220);
        PlaceGun("M4 Sherman", 240);
        Advance();
        ObserveFor(0); ObserveFor(5.1);
        first.seats[0].unitSet.IsDead = true;
        first.Guns[0].Ammo[1] = 0;
        first.Damage = 81;
        Press(); LoadFlyover();
        ItemsDatabase.GetPropPrefabCached("Mortar USA").GetComponent<Vehicle>().Guns[0].Ammo = new short[3];
        PlaceGun("Panzer III L", 250);
        battle.spawnsInitialized = false;
        ObserveFor(2);
        Check(VehicleSpawner.Created.Count == 0, "No creation before spawn readiness");
        battle.spawnsInitialized = true;
        ObserveFor(0); ObserveFor(.35);
        Check(VehicleSpawner.Created.Count == 0, "Allow native units to initialize");
        ObserveFor(1); ObserveFor(.03); ObserveFor(.03);
        Check(VehicleSpawner.Created.Count == 3 && SpawnManager.Created.Count == 2,
              "Two surviving Flyover mortars, one howitzer, no dead or unrelated vehicles");
        var restored = VehicleSpawner.Created[0];
        Check(restored.GetDamage() == 14 && restored.Guns[0].Ammo[1] == 4 &&
              restored.transform.position == first.transform.position && restored.transform.eulerAngles == first.transform.eulerAngles,
              "Phase boundary damage, loaded ammunition, placement and rotation");
        Check(restored.Crew.units.Count == 2 && restored.Crew.units[0].loadoutNameId == "gunner" &&
              restored.Crew.units[1].loadoutNameId == "assistant" && restored.Crew.units[0].faction == "Allies" &&
              restored.Crew.units[0].CurrentVehicle == restored,
              "Living crew and dismounted assistant on their own gun");
        Check(VehicleSpawner.Created[1].Crew == null && VehicleSpawner.Created[2].Crew.units[0].faction == "Axis" &&
              BattleManager.PlayerFaction == "Axis", "Empty mortar stays empty, team retained without taking control");
        Check(ResourcesManager.DeletedAreas.Count == 0 && GameBridge.AllowVehicleCleanup(restored.transform.position),
              "Suppress cleanup only inside an explicit restoration");
        ObserveFor(5); ObserveFor(1);
        Check(VehicleSpawner.Created.Count == 3, "No repeated spawn on later frames");
        const string prefix = "Checkpoint comparison: ";
        string path = ManualLogSource.Lines.FindLast(s => s.StartsWith(prefix))?.Substring(prefix.Length);
        Check(path != null && File.Exists(path), "Diagnostic report written");
        string text = File.ReadAllText(path);
        Check(text.Contains("boundary_to_native\tmissing\tgun\tMortar USA") &&
              text.Contains("boundary_to_final\tsame\tgun\tMortar USA") &&
              text.Contains("settled_to_final\tadded\tvehicle\tPanzer III L") &&
              text.Contains("boundary_to_final\tmissing\tvehicle\tM4 Sherman") &&
              text.Contains("surviving crew requested=2") && text.Contains("crew callback"),
              "Report compares native, restored and settled state");
        Check(text.Contains("boundary_to_native\tmissing\tvehicle\tMortar USA\t2\t0") &&
              text.Contains("boundary_to_final\tchanged\tvehicle\tMortar USA\t2\t2") &&
              text.Contains("seated=1 ammo=1,4,28") && text.Contains("seated=2 ammo=1,4,28"),
              "Both mortars retained, dismounted assistant now seated");
        Check(text.Contains("different turret layout Ger 105 Gun") &&
              text.Contains("boundary_to_final\tchanged\tgun\tGer 105 Gun"),
              "Incompatible ammunition is reported and the native layout retained");
        Console.WriteLine("Simulated Flyover report: " + path);

        Plugin.Diagnostics = false;
        Press(); LoadFlyover();
        var existing = PlaceGun("Mortar USA", -1046);
        Assign(existing, "existing", 0);
        var reserve = new VehicleSpawner { vehiclePrefabID = "Mortar USA" };
        reserve.transform.position = new Vector3(-1041.4f, 5, 2);
        battle.phases[1].alliedSpawns = new[] { new SpawnManager { spawnOnVehicle = new[] { reserve } } };
        PlaceGun("Jeep", 57);
        ObserveFor(0); ObserveFor(1); ObserveFor(.01); ObserveFor(.01); ObserveFor(6);
        Check(VehicleSpawner.Created.Count == 0 && SpawnManager.Created.Count == 0 &&
              existing.Crew.units.Count == 1 && Vehicle.allVehicles.Count == 2,
              "Occupied, mission-reserved and obstructed positions left alone on repeat retry");
        End("Allies");

        Begin(); Initialize(); PlaceGun("Mortar USA", 0); Advance(); Press(); GunFixture.Reset(); CreateBattle(); Initialize();
        VehicleSpawner.SimulateFailure = true;
        try { ObserveFor(0); ObserveFor(1); }
        finally { VehicleSpawner.SimulateFailure = false; }
        ObserveFor(2);
        Check(GameBridge.AllowVehicleCleanup(new Vector3(0,5,2)) && VehicleSpawner.Created.Count == 0 &&
              End("Allies"), "Clear scoped protection on failure, preserve practice guard, no retry loop");

        Begin(); Initialize(); PlaceGun("Mortar USA", 0); Advance(); Press(); GunFixture.Reset(); CreateBattle(); Initialize();
        ObserveFor(0); match.isMultiplayer = true; ObserveFor(1); match.isMultiplayer = false; ObserveFor(2);
        Check(VehicleSpawner.Created.Count == 0, "Entering multiplayer permanently cancels gun pass");

        Begin(); Initialize(); var old = PlaceGun("Mortar JAP", 7); Assign(old, "mortar", 0);
        Advance(); Press(); GunFixture.Reset(); CreateBattle(); Initialize();
        var native = PlaceGun("Mortar JAP", 7); ObserveFor(0); ObserveFor(1);
        Check(VehicleSpawner.Created.Count == 0 && native.Crew?.units.Count == 1,
              "Re-crew an empty same-side gun with no pending native spawn");

        Begin(); Initialize(); PlaceGun("Mortar GER", 4); Advance(); Press(); GunFixture.Reset();
        CreateBattle(); Initialize(); ItemsDatabase.Missing.Add("Mortar GER"); ObserveFor(0); ObserveFor(1);
        Check(VehicleSpawner.Created.Count == 0 && ManualLogSource.Lines.Exists(s => s.Contains("missing vehicle prefab")),
              "Missing prefab logged without creating an orphan crew");

        Begin(); Initialize(); PlaceGun("Mortar USA", 0); Advance(); Press(full:true);
        GunFixture.Reset(); CreateBattle(); Initialize(); ObserveFor(0); ObserveFor(1);
        Check(VehicleSpawner.Created.Count == 0 && !End("Allies"), "No survivor carryover on full restart");

        Begin(); Initialize(); PlaceGun("Ger 105 Gun", 0); Advance(); End("Axis"); Press();
        Check(!GameBridge.BeforeMenu(), "Defeat queues checkpoint for gun restoration");
        GunFixture.Reset(); CreateBattle(); Initialize(); ObserveFor(0); ObserveFor(1);
        Check(VehicleSpawner.Created.Count == 1, "Gun restoration works from defeat with diagnostics off");
        Advance(); Press(); GunFixture.Reset(); CreateBattle(); Initialize(); ObserveFor(0); Advance(); ObserveFor(4);
        Check(VehicleSpawner.Created.Count == 0, "No delayed spawn after advancing to another phase");
    }
}
