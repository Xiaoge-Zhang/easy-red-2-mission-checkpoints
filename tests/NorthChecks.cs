using System;
using System.IO;
using ER2MissionCheckpoints;

// Exercise the features together using the phase-4 discrepancies recorded in
// the December 25 Pushing North playtest. These are simulated callbacks.
internal static partial class Simulation
{
    private static void NorthChecks()
    {
        const string mortar = "Mortar JAP", truck = "Type94 Truck", aa = "Type98_AA";
        const string rifle = "arisaka", role = "loadout_squadleader", uniform = "jap_snlf_uniform_1";
        const string tank = "M3 Stuart v1", mg = "Type92_LMG_Tripod";
        Plugin.Diagnostics = true;
        Begin("ME_Kwajalein_0f76s025");
        void Load(bool retry)
        {
            GunFixture.Reset();
            CreateBattle("kwaj_north");
            BattleManager.overrideTickets = 170;
            battle.battleData.invadersTickets = 170;
            ItemsDatabase.GetPropPrefabCached(mortar).GetComponent<Vehicle>().Guns[0].Ammo = new short[] { 0, 1, 1 };
            var hull = ItemsDatabase.GetPropPrefabCached(tank).GetComponent<Vehicle>();
            hull.Guns[0].Ammo = new short[6];
            hull.Guns.Add(new TurretGun { Ammo = new short[3] });
            void Place(string model, float x, bool present)
            {
                mission.placed_objects.Add(new() { prop_id = model, position = new() { x = x, y = 5, z = 2 } });
                if (present || retry) PlaceGun(model, x, "Civilian");
            }
            Place(mortar, -41.7f, false);
            Place(aa, 343.6f, true); Place(aa, 35.5f, true); Place(aa, 512.3f, false);
            Place(mg, 30.2f, true); Place(mg, 340.2f, false);
            for (int i = 0; i < 16; ++i) Place(truck, 110 + i*10, i < 8);
            Initialize();
        }

        Load(false);
        foreach (float x in new[] { 623.3f, 627.8f })
        {
            var gun = PlaceGun(mortar, x, "Axis");
            gun.Damage = 100;
            gun.Guns[0].Ammo = new short[] { 0, 0, 1 };
            var origin = LinkVehicle(gun, 0, x > 625);
            origin.spawnOnVehicle[0].transform.position = gun.transform.position;
            var member = new CustomSquadMember
            {
                loadout_type = role, weap1_id = rifle, uniform_id = uniform,
                vest_id = "jap_infantry_gear_2", headgear_id = "jap_snlf_hat_1"
            };
            origin.custom_squad = new CustomSquad("infantry_fireteam", new[] { role, role })
            {
                squad_name_private = "snlf arty", members = new[] { member, member }
            };
            for (int i = 0; i < 2; ++i)
            {
                var person = Assign(gun, role, i);
                person.uniform_ref = new VirtualItem { item_id = uniform };
                person.vest_ref = new VirtualItem { item_id = member.vest_id };
                person.headgear_ref = new VirtualItem { item_id = member.headgear_id };
                person.wearedItems = new[] { new WearedItem { inventoryReference = new VirtualItem { item_id = rifle } } };
            }
        }
        Advance(); Advance();
        var stuart = PlaceGun(tank, 422);
        stuart.Damage = 510;
        stuart.Guns[0].Ammo = new short[] { 1, 1, 1, 0, 22, 250 };
        stuart.Guns.Add(new TurretGun { Ammo = new short[] { 0, 129, 250 } });
        for (int i = 0; i < 4; ++i)
        {
            var person = Assign(stuart, i == 0 ? role : "loadout_tankcrew", i);
            person.uniform_ref = new VirtualItem { item_id = "test_tank_uniform" };
        }
        LinkVehicle(stuart, 2);
        BattleManager.overrideTickets = 240;
        battle.battleData.InvaderLosses = 109;
        Advance(); ObserveFor(0);
        BattleManager.overrideTickets += 30; battle.battleData.InvaderLosses++;
        ObserveFor(5.1); ObserveFor(25);

        for (int attempt = 0; attempt < 2; ++attempt)
        {
            if (attempt == 1) End("Axis");
            Press();
            if (attempt == 1) Check(!GameBridge.BeforeMenu(), "Queued Pushing North defeat retry");
            Load(true);
            ObserveFor(0); ObserveFor(.8); ObserveFor(.1); ObserveFor(.1); ObserveFor(4.1);
            int Active(string id) => Vehicle.allVehicles.FindAll(v => v.gameObject.activeInHierarchy && v.name_id == id).Count;
            Check(battle.currentPhaseNum == 3 && Active(mortar) == 2 && Active(aa) == 2 && Active(mg) == 1 &&
                  Active(truck) == 8 && Active(tank) == 1, "Pushing North map and previous-phase vehicles");
            Check(VehicleSpawner.Created.Count == 3 && SpawnManager.Created.Count == 3 &&
                  battle.battleData.GetRemainingInvaderTickets() == 161, "Exactly one replay, no duplicated crews or awards");
            var tankCrew = VehicleSpawner.Created.Find(v => v.name_id == tank).Crew;
            Check(tankCrew.units.Count == 4 && tankCrew.units[0].loadoutNameId == role &&
                  tankCrew.units.TrueForAll(u => u.uniform_ref?.item_id == "test_tank_uniform"),
                  "Tank equipment from live crew without a custom mission squad");
            foreach (var gun in VehicleSpawner.Created.FindAll(v => v.name_id == mortar))
                Check(gun.Crew.units.Count == 2 && gun.Crew.units.TrueForAll(person => person.faction == "Axis" &&
                      person.loadoutNameId == role && person.uniform_ref.item_id == uniform &&
                      person.wearedItems[0].inventoryReference.item_id == rifle), "Both Japanese mortar crews retain kit");
            ObserveFor(25);
            string path = LastReport(), text = File.ReadAllText(path);
            Check(text.Contains("boundary_to_native\tadded\tvehicle\tType94 Truck\t8\t16") &&
                  text.Contains("boundary_to_final\tsame\tvehicle\tType94 Truck\t8\t8") &&
                  text.Contains("boundary_to_final\tsame\tvehicle\tMortar JAP\t2\t2") &&
                  text.Contains("boundary_to_final\tsame\tvehicle\tM3 Stuart v1\t1\t1") &&
                  text.Contains("original30_to_retry30\tsame\tcrew_equipment\tMortar JAP") &&
                  text.Contains("phase_start=161") && !text.Contains("loadout_unarmed") && !text.Contains("read_error"),
                  "Integrated report distinguishes the native problems from the corrected roster");
            Console.WriteLine("Simulated Pushing North report: " + path);
        }
        Plugin.Diagnostics = false;
        BattleManager.overrideTickets = 0;
    }
}
