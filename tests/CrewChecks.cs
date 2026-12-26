using System;
using ER2MissionCheckpoints;

internal static partial class Simulation
{
    private static void CrewChecks()
    {
        GunFixture.Reset();
        const string role = "loadout_squadleader", code = "infantry_fireteam";
        var gun = PlaceGun("Mortar JAP", 623, "Axis");
        var source = new SpawnManager
        {
            Faction = "Axis", script_file = "unit-script",
            custom_squad = new CustomSquad(code, new[] { code, code })
            {
                squad_name_private = "snlf arty", squad_id = "squad_5469", members = new[]
                {
                    new CustomSquadMember { loadout_type = role, uniform_id = "other", weap1_id = "other" },
                    new CustomSquadMember
                    {
                        loadout_type = role, uniform_id = "jap_snlf_uniform_1", headgear_id = "jap_snlf_hat_1",
                        vest_id = "jap_infantry_gear_2", weap1_id = "arisaka", weap1_bayonet = "bayonet",
                        otherItems_ids = new[] { "mag", "mag", "medic" }
                    }
                }
            }
        };
        var soldier = Assign(gun, role, 1);
        soldier.uniform_ref = new VirtualItem { item_id = "jap_snlf_uniform_1" };
        soldier.wearedItems = new[] { new WearedItem { inventoryReference = new VirtualItem { item_id = "arisaka" } } };
        var saved = new GunState { Model = gun.name_id, Code = code, CrewName = "T" };
        saved.Kits.Add(role);
        var state = new Battlefield();
        saved.Crew.Capture(soldier, source, gun, state, saved.Key);
        source.custom_squad.members[1].otherItems_ids[0] = "edited";
        source.custom_squad.members[1].weap1_id = "lost";
        source.custom_squad = null;
        Check(saved.Crew.Script == "unit-script", "Preserve the original crew spawn script");
        for (int i = 0; i < 2; ++i)
        {
            var definition = saved.Crew.Create(saved, _ => { }) as CustomSquad;
            Check(definition?.members.Length == 1 && definition.squad_id == "squad_5469" &&
                  definition.squad_name_private == "snlf arty" && definition.squadName == code,
                  "Pushing North survivor only, with the crew template instead of a runtime callsign");
            var m = definition.members[0];
            Check(m.loadout_type == role && m.weap1_id == "arisaka" && m.headgear_id == "jap_snlf_hat_1" &&
                  m.vest_id == "jap_infantry_gear_2" && m.weap1_bayonet == "bayonet" && m.otherItems_ids[0] == "mag",
                  "Repeated roles matched by equipment, isolated from the previous mission and retry");
            m.weap1_id = "modified";
            m.otherItems_ids[0] = "modified";
        }

        // No mission spawner survives a reload for a previously recreated gun.
        soldier.inventory = new CrewInventoryManager();
        foreach (string item in new[] { "jap_snlf_uniform_1", "arisaka", "mag", "mag", "medic" })
            soldier.inventory.inventory.items.Add(new VirtualItem { item_id = item });
        var next = new GunState { Model = gun.name_id, Code = code };
        next.Kits.Add(role);
        next.Crew.Capture(soldier, null, gun, state, next.Key);
        soldier.inventory.inventory.items.Clear();
        soldier.uniform_ref.item_id = "modified";
        var kit = (next.Crew.Create(next, _ => { }) as CustomSquad)?.members[0];
        Check(kit?.uniform_id == "jap_snlf_uniform_1" && kit.weap1_id == "arisaka" &&
              string.Join(",", kit.otherItems_ids) == "mag,mag,medic",
              "Recreate live kit without a spawner, keeping repeated supplies without duplicating equipped items");
        Check(kit.vest_id == null && kit.headgear_id == null && kit.weap2_id == null &&
              kit.weap1_scope == null && kit.weap1_bipod == null && kit.weap1_bayonet == null,
              "Missing optional equipment uses null instead of an empty item lookup key");
        Check(!state.Rows.Exists(r => r.Category == "read_error"), "No crew snapshot errors");
        GunFixture.Reset();
        TeKeCrewChecks();
        InvalidCrewWeaponChecks();
    }

    // Holding the Line. A phase 1 tank survives a phase 2 retry, then moves
    // into phase 3 without its original vehicle spawner.
    private static void TeKeCrewChecks()
    {
        const string leader = "jap_snlf_tankcrew_leader", driver = "jap_snlf_tankcrew";
        const string leaderRole = "loadout_squadleader", driverRole = "loadout_tankcrew";
        static Vehicle RetryTank(bool advance = true)
        {
            if (advance) Advance();
            Press(); GunFixture.Reset(); CreateBattle("roi_defense"); Initialize();
            ObserveFor(0); ObserveFor(1); ObserveFor(5);
            Check(VehicleSpawner.Created.Count == 1 && VehicleSpawner.Created[0].Crew != null,
                  "Retry restores one crewed Te-Ke");
            return VehicleSpawner.Created[0];
        }
        // The fake spawner exposes the stock ID. ER2 shows the role on a live soldier.
        static void Equip(Soldier soldier, string role, string pistol)
        {
            soldier.loadoutNameId = role;
            soldier.uniform_ref = new VirtualItem { item_id = "jap_snlf_uniform_1" };
            soldier.wearedItems = new[] { new WearedItem { inventoryReference = new VirtualItem { item_id = pistol } } };
        }
        foreach (string scenario in new[] { "swapped", "casualty", "captured", "replacement" })
        {
            Begin(HoldingLine); CreateBattle("roi_defense"); Initialize();
            var tank = PlaceGun("Type 97 Te-Ke", 753.8f, "Axis");
            Equip(Assign(tank, leaderRole, 0), leaderRole, "nambu");
            Equip(Assign(tank, driverRole, 1), driverRole, "type_26_revolver");
            tank.Crew.squadCode = "tank_crew";
            LinkVehicle(tank, 0).VehicleSquad = new SquadData("tank_crew", new[] { leader, driver })
            {
                Stock = new[] { new Loadout { loadout_name_id = leaderRole }, new Loadout { loadout_name_id = driverRole } }
            };
            var restored = RetryTank();
            var crew = restored.Crew.units;
            Check(crew.Count == 2 && crew[0].loadoutNameId == leader && crew[1].loadoutNameId == driver,
                  "First retry resolves both stock tank crew IDs");
            Equip(crew[0], leaderRole, "nambu");
            Equip(crew[1], driverRole, "type_26_revolver");
            restored.transform.position = new UnityEngine.Vector3(914.6f, 6, -111.1f);
            (restored.seats[0], restored.seats[1]) = (restored.seats[1], restored.seats[0]);
            if (scenario == "casualty") crew[0].IsDead = true;
            if (scenario is "captured" or "replacement")
            {
                if (scenario == "captured") restored.Faction = "Allies";
                restored.Crew = null;
                restored.seats[1].unitSet = null;
                var replacement = Assign(restored, driverRole, 0);
                restored.Crew.squadCode = "tank_crew";
                replacement.uniform_ref = new VirtualItem { item_id = "replacement_uniform" };
                replacement.wearedItems = new[] { new WearedItem { inventoryReference = new VirtualItem { item_id = "colt1911" } } };
            }
            for (int attempt = 0; attempt < 2; ++attempt)
            {
                var next = RetryTank(advance: attempt == 0).Crew.units;
                Check(battle.currentPhaseNum == 2 && SpawnManager.Created.Count == 1,
                      "Each phase 3 retry creates exactly one crew");
                if (scenario is "captured" or "replacement")
                    Check(next.Count == 1 && next[0].faction == restored.Faction &&
                          next[0].uniform_ref?.item_id == "replacement_uniform",
                          "Replacement soldiers keep their own equipment even when roles match: " + scenario);
                else
                    Check(next.Count == (scenario == "casualty" ? 1 : 2) && next.Exists(s => s.loadoutNameId == driver) &&
                          next.Exists(s => s.loadoutNameId == leader) == (scenario == "swapped"),
                          "Later retry retains only the surviving stock IDs after seat changes: " + scenario);
            }
        }
        GunFixture.Reset();
    }

    private static void InvalidCrewWeaponChecks()
    {
        const string role = "loadout_tankcrew";
        var vehicle = PlaceGun("Type 97 Te-Ke", 914.6f, "Axis");
        var state = new Battlefield();
        var saved = new GunState { Model = vehicle.name_id, Code = "tank_crew" };
        var notes = new System.Collections.Generic.List<string>();
        foreach (string weapon in new[] { "missing_pistol", "nambu" })
        {
            var person = Assign(vehicle, role, saved.Kits.Count);
            person.wearedItems = new[]
            {
                new WearedItem { inventoryReference = new VirtualItem { item_id = weapon } },
                new WearedItem { inventoryReference = new VirtualItem { item_id = " " } }
            };
            saved.Kits.Add(role);
            saved.Crew.Capture(person, null, vehicle, state, saved.Key);
        }
        ItemsDatabase.Missing.Add("missing_pistol");
        var usable = saved.Crew.Create(saved, notes.Add) as CustomSquad;
        Check(usable?.members.Length == 1 && usable.GetLoadoutIDs().Length == 1 &&
              usable.members[0].weap1_id == "nambu" && usable.members[0].weap2_id == null &&
              notes.Exists(s => s.Contains("skipped invalid crew loadout") && s.Contains("missing_pistol")),
              "A bad weapon is diagnosed before spawning and does not block a valid crewmate");
        ItemsDatabase.Missing.Add("nambu");
        Check(saved.Crew.Create(saved, notes.Add) == null, "Do not submit an empty squad after validation");
        ItemsDatabase.Missing.Clear();
        Check((saved.Crew.Create(saved, notes.Add) as CustomSquad)?.members.Length == 2,
              "Validation on one retry never mutates the checkpoint");
        GunFixture.Reset();
    }
}
