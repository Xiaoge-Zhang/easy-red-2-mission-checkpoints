using System;
using System.Collections.Generic;
using ER2MissionCheckpoints;
using UnityEngine;

internal static partial class Simulation
{
    // The Last of Kwajalein used the stock jap_artilleryCrew_1937. Its report
    // exposes roles, not the game's private loadout IDs. Use synthetic IDs
    // here to make a role/ID mix-up and a stale object reference observable.
    private static void KwajCrewChecks()
    {
        const string file = "ME_Kwajalein_p4wn2gax", id = "kwaj_finish";
        const string code = "artillery_crew", role = "loadout_rifleman";
        Begin(file);
        CreateBattle(id, 6);
        battle.battleData.gameMode = GameMode.PushTheFrontline;
        mission.startPhase = battle.currentPhaseNum = 2;
        Initialize();
        var owner = new BattleRun(new MissionKey(match.Pointer, match.CurrentBattle.Pointer, 0, false,
            file, id, 6, GameMode.PushTheFrontline, 2), battle.GetInstanceID(), null);
        owner.Observe(2, 3);
        var sources = new List<SpawnManager>();
        foreach (var position in new[] { new Vector3(905.7f, 4.1f, 1254.8f), new Vector3(901.8f, 4.1f, 1257.5f) })
        {
            var gun = PlaceGun("Mortar JAP", position.x, "Axis");
            gun.transform.position = position;
            Assign(gun, role, 0);
            Assign(gun, role, 1);
            gun.Crew.squadCode = code;
            gun.Crew.squadName = sources.Count == 0 ? "B" : "C";
            var source = LinkVehicle(gun, 2, release: sources.Count == 1);
            source.spawnOnVehicle[0].transform.position = position;
            source.VehicleSquad = new SquadData(code, new[] { "test_rifle", "test_rifle" })
            {
                Stock = new[] { new Loadout { loadout_name_id = role }, new Loadout { loadout_name_id = role } }
            };
            sources.Add(source);
        }
        // One spawner still tracks the gun. The other has released it.
        battle.phases[2].axisSpawns = sources.ToArray();
        battle.phases[2].alliedSpawns = Array.Empty<SpawnManager>();
        battle.currentPhaseNum = 3;
        owner.Observe(3, 2);
        var snapshot = new Battlefield();
        GunInterop.Capture(battle, snapshot, owner);
        Check(snapshot.Guns.Count == 2 && !snapshot.Rows.Exists(row => row.Category == "read_error"),
              "Kwajalein two stock mortars at the phase 4 boundary");
        foreach (var source in sources) source.VehicleSquad = null;
        var notes = new List<string>();
        foreach (var gun in snapshot.Guns)
        {
            Check(gun.Kits.Count == 2 && gun.Kits.TrueForAll(r => r == role), "Crew diagnostics retain roles");
            for (int i = 0; i < 2; ++i)
            {
                var template = gun.Crew.Create(gun, notes.Add);
                Check(template != null && template is not CustomSquad && template.squadName == code &&
                      string.Join(",", template.GetLoadoutIDs()) == "test_rifle,test_rifle",
                      "Kwajalein stock crew uses native IDs on both retries instead of call signs and display roles");
            }
        }

        // Same role, different equipment, first soldier dead. Match the
        // surviving rifle rather than selecting the first member by position.
        var vehicle = Vehicle.allVehicles[0];
        var survivor = vehicle.seats[1].unitSet;
        survivor.wearedItems = new[] { new WearedItem { inventoryReference = new VirtualItem { item_id = "rifle_b" } } };
        sources[0].VehicleSquad = new SquadData(code, new[] { "test_a", "test_b" })
        {
            Stock = new[]
            {
                new Loadout { loadout_name_id = role, inventory_items = new[] { "rifle_a" } },
                new Loadout { loadout_name_id = role, inventory_items = new[] { "rifle_b" } }
            }
        };
        vehicle.seats[0].unitSet.IsDead = true;
        snapshot = new Battlefield();
        GunInterop.Capture(battle, snapshot, owner);
        var one = snapshot.Guns[0];
        Check(one.Kits.Count == 1 && string.Join(",", one.Crew.Create(one, notes.Add).GetLoadoutIDs()) == "test_b",
              "Only the surviving stock crew member and correct rifle return");
        var unreadable = snapshot.Guns[1];
        Check(unreadable.Crew.Create(unreadable, notes.Add) == null, "Never pass loadout_rifleman as a stock ID");
        GunFixture.Reset();
    }
}
