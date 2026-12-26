using System;
using System.Collections.Generic;
using System.IO;
using ER2MissionCheckpoints;
using UnityEngine;

internal static partial class Simulation
{
    private const string HoldingLine = "ME_Roi Namur Tuah_z3z23ad5";

    // Selected map sites, loaded counts and limit changes from the Roi Namur
    // phase 4 report. No test reads a user's logs or starts the game.
    private static void HoldingLineChecks()
    {
        const string browning = "Browning 30Cal Stationary", tripod = "Browning_M1917_Tripod";
        const string armed = "GMC CCKW cage MG", truck = "Type94 Truck", amphibian = "DUKW";
        var survivors = new (string Model, Vector3 Position, short Rounds)[] {
            (browning, new(845, 4.8f, 52.9f), 47), (tripod, new(745.1f, 4, 42.6f), 38),
            (tripod, new(752.5f, 4.2f, 36.5f), 26), (tripod, new(979.5f, 5.8f, -273.3f), 54),
            (browning, new(1021.7f, 6.5f, -357.9f), 250), (browning, new(1041.6f, 6.5f, -381.8f), 250),
            (amphibian, new(1123.7f, 6.8f, -333.7f), -1), (amphibian, new(1124.1f, 7.1f, -316.4f), -1),
            ("37mm_M3", new(756.4f, 3.9f, 48.3f), -1), ("QF6 Pounder", new(844.3f, 4.1f, 27.9f), -1),
            ("GMC CCKW open", new(870.9f, 4.9f, 23), -1)
        };
        // The DUKW still has two distant survivors. The other three
        // transport models have none. Seven destroyed weapon sites are nearby.
        var missing = new (string Model, Vector3 Position)[] {
            (amphibian, new(857.3f, 5.1f, -67.8f)), ("GMC CCKW cage", new(862.7f, 4.7f, 27.4f)),
            (armed, new(755.3f, 4.2f, 27.9f)), (armed, new(760.5f, 4.1f, 35.8f)),
            (truck, new(865.3f, 4.5f, 42.3f)), (truck, new(868.5f, 4.7f, 44.4f)),
            (tripod, new(1020.5f, 5.7f, -251.3f)), (tripod, new(859.7f, 4.5f, 55.1f)),
            (tripod, new(881.2f, 7.5f, 39.2f)), (tripod, new(936.3f, 7.2f, -82.6f)),
            (tripod, new(948.7f, 5.8f, -100.7f)),
            ("37mm_M3", new(875.9f, 5.7f, 33.9f)), ("37mm_M3", new(916.2f, 6, -107.6f))
        };
        bool diagnostics = Plugin.Diagnostics, equipment = Plugin.RestoreEquipment;
        short prior = BattleManager.overrideTickets;
        var original = new List<Vehicle>();
        var extras = new List<Vehicle>();
        void Load(bool fresh)
        {
            GunFixture.Reset();
            CreateBattle("roi_defense");
            battle.battleData.invadersTickets = BattleManager.overrideTickets = 160;
            original.Clear();
            extras.Clear();
            foreach (var (model, p, rounds) in survivors)
            {
                var v = PlaceGun(model, p.x, "Civilian");
                v.transform.position = p;
                if (rounds >= 0) v.Guns[0].Ammo = new short[] { 0, fresh ? (short)250 : rounds, 250 };
                original.Add(v);
                mission.placed_objects.Add(new() { prop_id = model, position = new() { x = p.x, y = p.y, z = p.z } });
            }
            foreach (var (model, p) in missing)
            {
                mission.placed_objects.Add(new() { prop_id = model, position = new() { x = p.x, y = p.y, z = p.z } });
                if (!fresh) continue;
                var v = PlaceGun(model, p.x, "Civilian");
                v.transform.position = p;
                extras.Add(v);
            }
            // Spawn enumeration order is independent of authored placement.
            if (fresh) Vehicle.allVehicles.Reverse();
            Initialize();
        }
        try
        {
            Plugin.Diagnostics = Plugin.RestoreEquipment = true;
            Begin(HoldingLine);
            Load(false);
            Advance(); Advance();
            BattleManager.overrideTickets = 212;
            battle.battleData.InvaderLosses = 72;
            Advance();
            BattleManager.overrideTickets += 24;
            original[0].Guns[0].Ammo[1] = 3; // firing after capture cannot mutate the snapshot
            for (int attempt = 0; attempt < 2; ++attempt)
            {
                if (attempt == 1) End("Axis");
                Press(); // first click precedes the first observation
                if (attempt == 1) Check(!GameBridge.BeforeMenu(), "Holding the Line defeat retry accepted");
                Load(true);
                ObserveFor(0); ObserveFor(.7);
                Check(original[0].Guns[0].Ammo[1] == 250 && extras.TrueForAll(v => v.gameObject.activeInHierarchy),
                      "Native sample precedes corrections");
                ObserveFor(.1); ObserveFor(4.3);
                Check(battle.currentPhaseNum == 3 && battle.battleData.GetRemainingInvaderTickets() == 164,
                      "Holding the Line phase four gets the exact 140 + 24 opening balance");
                Check(extras.Count == 13 && extras.TrueForAll(v => !v.gameObject) &&
                      original.TrueForAll(v => v.gameObject.activeInHierarchy),
                      "Removed six extra transports and seven returned weapons, keeping original survivors");
                for (int i = 0; i < original.Count; ++i)
                {
                    var gun = original[i].Guns[0];
                    short rounds = survivors[i].Rounds;
                    Check(gun.AmmoWrites == (rounds >= 0 && rounds < 250 ? 1 : 0) &&
                          (rounds < 0 || (gun.Ammo[0] == 0 && gun.Ammo[1] == rounds && gun.Ammo[2] == 250)),
                          "Holding the Line loaded ammo, site " + i);
                }
                string path = LastReport(), text = File.ReadAllText(path);
                Check(text.Contains("boundary_to_native\tadded\tvehicle\tDUKW\t2\t3") &&
                      text.Contains("boundary_to_final\tsame\tvehicle\tDUKW\t2\t2") &&
                      text.Contains("boundary_to_final\tsame\tvehicle\tBrowning_M1917_Tripod\t3\t3") &&
                      text.Contains("boundary_to_final\tsame\tvehicle\tBrowning 30Cal Stationary\t3\t3") &&
                      text.Contains("limit_delta=24 phase_start=164") && text.Contains("sample=pause") &&
                      text.Split("confirmed by same model").Length == 2 &&
                      text.Split("confirmed by two nearby weapon models").Length == 6 &&
                      text.Split("restored machine gun ammo ").Length == 5,
                      "Report distinguishes the native scene, restored ammo and early bonus");
                Console.WriteLine("Simulated Holding the Line report: " + path);
                original[0].Guns[0].Ammo[1] = 12;
                BattleManager.overrideTickets += 17;
                ObserveFor(25);
                Check(original[0].Guns[0].Ammo[1] == 12 && BattleManager.overrideTickets == 181,
                      "No continuous correction during play");
            }

            Press(full: true); Load(true);
            ObserveFor(0); ObserveFor(.8); ObserveFor(5);
            Check(battle.currentPhaseNum == 0 && BattleManager.overrideTickets == 160 &&
                  extras.TrueForAll(v => v.gameObject.activeInHierarchy) && original[0].Guns[0].Ammo[1] == 250,
                  "Restart Mission starts fresh without any checkpoint adjustments");

            Plugin.RestoreEquipment = Plugin.Diagnostics = false;
            Begin(HoldingLine); Load(false); Advance(); Press(); Load(true);
            ObserveFor(0); ObserveFor(.8); ObserveFor(5);
            Check(extras.TrueForAll(v => v.gameObject.activeInHierarchy) && original[0].Guns[0].Ammo[1] == 250,
                  "Equipment opt-out covers transports and ammo");
        }
        finally
        {
            Plugin.Diagnostics = diagnostics;
            Plugin.RestoreEquipment = equipment;
            BattleManager.overrideTickets = prior;
        }
    }
}
