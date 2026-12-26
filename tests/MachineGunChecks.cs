using System;
using System.Collections.Generic;
using ER2MissionCheckpoints;

internal static partial class Simulation
{
    private static void MachineGunChecks()
    {
        const string mg = "Type92 Stationary Bunker";
        Begin();
        Vehicle Place(int i, short count)
        {
            var v = PlaceGun(mg, i * 10, "Civilian");
            v.Guns[0].Ammo = new short[] { 2, count, 30 };
            return v;
        }
        const int count = 22;
        var guns = new Vehicle[count];
        for (int i = 0; i < count; ++i)
        {
            mission.placed_objects.Add(new() { prop_id = mg, position = new() { x = i * 10, y = 5, z = 2 } });
            guns[i] = Place(i, 7);
        }
        guns[0].Guns[0].Ammo[1] = 0;
        guns[1].Guns[0].Ammo[1] = -1;
        guns[2].Guns[0].Ammo[1] = 31;
        guns[3].Guns[0].Ammo = new short[] { 2, 5 };
        guns[4].Guns[0].Reloading = true;
        guns[5].Guns.Add(new TurretGun());
        mission.placed_objects[6].script = "managed";
        Assign(guns[21], "gunner", 0);
        var state = StationaryEquipment.Capture(battle);
        GunFixture.Reset();
        for (int i = 0; i < count; ++i) guns[i] = Place(i, 30);
        guns[7].Guns[0].Ammo[0] = 1;
        guns[8].Guns[0].Ammo = new short[] { 2, 47, 47 };
        guns[9].Guns[0].Ammo[1] = 12;
        guns[10].Guns[0].Reloading = true;
        guns[11].Guns[0].Firing = true;
        Assign(guns[12], "gunner", 0);
        guns[13].Faction = "Axis";
        guns[14].Guns.Add(new TurretGun());
        guns[15].Guns[0].Ammo = new short[] { 2, 30, 30, 1, 30, 30 };
        guns[16].Guns[0].Ammo[1] = 7;
        guns[17].LuaVehicle.Destroyed = true;
        Place(18, 30);
        guns[19].Guns[0].FailWrite = true;
        guns[20].Guns[0].IgnoreWrite = true;
        var notes = new List<string>();
        state.Reconcile(battle, notes.Add);
        Check(guns[0].Guns[0].Ammo[1] == 0 && guns[0].Guns[0].AmmoWrites == 1, "Empty belt stays empty");
        for (int i = 1; i <= 18; ++i)
            Check(guns[i].Guns[0].AmmoWrites == 0 && guns[i].gameObject.activeInHierarchy,
                  "Unsafe or unnecessary belt write skipped at site " + i);
        Check(notes.Exists(s => s.Contains("failed machine gun ammo")) &&
              notes.Exists(s => s.Contains("machine gun ammo write unconfirmed")) &&
              notes.FindAll(s => s.StartsWith("restored machine gun ammo ")).Count == 2,
              "Failed and unconfirmed writes are distinguished from successful ones");
        Check(guns[21].Guns[0].Ammo[1] == 7 && guns[21].Guns[0].AmmoWrites == 1,
              "Other sites still restore after an error, including a formerly crewed weapon");
    }
}
