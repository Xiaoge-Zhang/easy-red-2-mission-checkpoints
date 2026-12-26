using System;
using BepInEx.Logging;
using ER2MissionCheckpoints;
using UnityEngine;
using UnityEngine.UI;

internal static partial class Simulation
{
    private static void TankDeploymentChecks()
    {
        const string model = "Type 97 Te-Ke";
        int nativeClicks = 0;
        static void Start()
        {
            Begin(HoldingLine);
            CreateBattle("roi_defense");
            BattleManager.PlayerFaction = "Axis";
            Initialize();
        }
        static VehicleTank Tank(SpawnType type = SpawnType.playerAndAI, string side = "Axis")
        {
            // In ER2 2.1.2 the live Te-Ke and Ha-Go both return IsArtillery=true.
            var v = new VehicleTank { name_id = model, Faction = side, Artillery = true };
            v.transform.position = new Vector3(750 + Vehicle.allVehicles.Count * 20, 4, 20);
            Vehicle.allVehicles.Add(v);
            Assign(v, "jap_snlf_tankcrew_leader", 0);
            Assign(v, "jap_snlf_tankcrew", 1);
            v.Crew.squadCode = "tank_crew";
            LinkVehicle(v, 0).spawnType = type;
            return v;
        }
        static void Refresh()
        {
            Time.realtimeSinceStartupAsDouble += .5;
            GameBridge.UpdateTankDeployment();
        }
        RectTransform OpenList()
        {
            var ui = RespawnPanel.instance;
            RespawnPanel.GUIenabled = true;
            ui.spawnPanel.gameObject.SetActive(true);
            var content = new GameObject("Content").transform;
            content.SetParent(ui.spawnPanel, false);
            content.sizeDelta = new Vector2(300, 96);
            ui.contentPanel = content;
            var prefab = ui.respawnButtonPrefab = new GameObject("spawn_title");
            prefab.transform.pivot = new Vector2(.5f, .5f);
            prefab.AddComponent<RespawnButton>();
            prefab.AddComponent<Button>().onClick.AddListener((Action)(() => nativeClicks++));
            prefab.AddComponent<Text>();
            var image = new GameObject("Image");
            image.AddComponent<Image>();
            image.transform.SetParent(prefab.transform, false);
            var native = UnityEngine.Object.Instantiate(prefab, content, false);
            native.transform.anchoredPosition = new Vector2(0, -22);
            var artillery = new GameObject("ArtilleryCrew_77");
            artillery.AddComponent<Button>();
            artillery.transform.SetParent(content, false);
            artillery.transform.pivot = prefab.transform.pivot;
            artillery.transform.anchoredPosition = new Vector2(0, -70);
            Refresh();
            return content;
        }
        static Button Find(Vehicle v, int seat = -1)
        {
            var name = "CheckpointTank_" + v.GetInstanceID() + (seat < 0 ? "" : "_" + seat);
            return RespawnPanel.instance.contentPanel.Find(name)?.GetComponent<Button>();
        }
        static Button Seat(Vehicle v, int seat)
        {
            if (!Find(v, seat))
            {
                var header = Find(v);
                Check(header && header.interactable, "Eligible tank has an expandable header");
                header.onClick.Invoke();
                Refresh();
            }
            var button = Find(v, seat);
            Check(button && button.interactable, "Living AI seat is selectable");
            return button;
        }

        Start();
        var listed = Tank();
        var prior = battle.phases[0].alliedSpawns[0];
        var ship = PlaceGun("Battleship USA 1", 620, "Axis");
        Assign(ship, "sailor", 0);
        ship.Crew.squadCode = "tank_crew";
        LinkVehicle(ship, 0);
        // Observe the source while the original phase is active.
        Initialize();
        prior.spawnType = SpawnType.None;
        Advance();
        OpenList();
        Check(Find(listed) && !Find(ship), "Te-Ke with an earlier player spawner, broad artillery flag and tank component");

        Start();
        var original = Tank();
        var player = Tank(SpawnType.onlyPlayer);
        var once = Tank(SpawnType.playerAndAIOnlyOnce);
        Tank(SpawnType.onlyAI); Tank(SpawnType.onlyAIOnlyOnce); Tank(SpawnType.None);
        Tank(side: "Allies");
        Tank().AA = true;
        Tank().SPA = true;
        Tank().Locked = true;
        var truck = PlaceGun("Type94 Truck", 300, "Axis");
        Assign(truck, "driver", 0);
        LinkVehicle(truck, 0);
        Advance();
        var list = OpenList();
        Check(Find(original) && Find(player) && Find(once) && list.childCount == 5,
              "Natural phase advance offers only unlocked friendly tanks with player-enabled sources");
        RespawnPanel.availableSpawns.Add(battle.phases[0].alliedSpawns[0]);
        Refresh();
        Check(!Find(original) && Find(player) && Find(once), "Hide only the exact vehicle offered natively");
        RespawnPanel.availableSpawns.Clear();
        original.seats[0].unitSet.IsInjured = true;
        Refresh();
        Seat(original, 1);
        Check(!Find(original, 0), "An injured occupant has no seat choice");
        original.seats[1].unitSet.CurrentVehicle = null;
        Refresh();
        Check(!Find(original), "A stale seat reference cannot offer a dismounted soldier");

        // Invalidate immediately before invoking the existing button, without a UI refresh.
        void Stale(Action<Vehicle> invalidate, string reason)
        {
            Start();
            var v = Tank();
            Advance();
            OpenList();
            var click = Seat(v, 1).onClick;
            invalidate(v);
            click.Invoke();
            Refresh();
            Check(SquadSoldierLabel.Calls == 0, "Reject a stale tank choice after " + reason);
        }
        Stale(v => Assign(v, "replacement", 1), "seat replacement");
        Stale(v => v.LuaVehicle.Destroyed = true, "destruction");
        Stale(v => v.seats[1].unitSet.IsDead = true, "crew death");
        Stale(v => v.seats[1].unitSet.AI = false, "loss of AI control");
        Stale(v => v.seats[1].unitSet.CanSpawn = false, "native eligibility change");
        Stale(v => SquadSoldierLabel.pendingSpawnSoldier = v.seats[0].unitSet, "another pending deployment");
        Stale(_ => RespawnPanel.build_generation++, "native list rebuild");
        Stale(_ => BattleManager.PlayerFaction = "Allies", "side change");
        Stale(_ => BattleManager.instance = null, "scene exit");

        Start();
        Tank();
        Advance(); Press(); GunFixture.Reset(); CreateBattle("roi_defense");
        var prefab = new GameObject(model);
        var prototype = prefab.AddComponent<VehicleTank>();
        prototype.name_id = model;
        prototype.Artillery = true;
        ItemsDatabase.Prefabs[model] = prefab;
        Initialize();
        list = OpenList();
        Check(list.childCount == 2, "No stale tank button before the retry recreates the vehicle");
        ObserveFor(0); ObserveFor(1); ObserveFor(5);
        Refresh();
        Check(VehicleSpawner.Created.Count == 1 && SpawnManager.Created.Count == 1,
              "Checkpoint recreated one tank with one crew");
        var restored = VehicleSpawner.Created[0];
        var seat = Seat(restored, 1);
        Check(!seat.GetComponent<RespawnButton>() && seat.GetComponent<Text>().text.Contains("seat_1") &&
              seat.GetComponentInChildren<Image>().sprite.name == "seat_1",
              "Seat clone uses the vehicle's role label and icon without the native spawn controller");
        var headerRect = Find(restored).gameObject.transform;
        float height = list.sizeDelta.y;
        for (int i = 0; i < 8; i++) Refresh();
        Check(list.childCount == 5 && height > 96 && list.sizeDelta.y == height &&
              headerRect.anchoredPosition.y + headerRect.rect.yMax <= -92 &&
              list.GetChild(0).gameObject.transform.anchoredPosition.y == -22 &&
              list.Find("ArtilleryCrew_77").gameObject.transform.anchoredPosition.y == -70,
              "Tank and two seats fit below native and Artillery Crew rows without height drift");
        seat.onClick.Invoke(); seat.onClick.Invoke(); Refresh();
        Check(SquadSoldierLabel.Calls == 1 && SquadSoldierLabel.LastVehicle == restored &&
              SquadSoldierLabel.LastSeat == 1 && SquadSoldierLabel.LastSoldier == restored.seats[1].unitSet &&
              nativeClicks == 0 && SpawnManager.Created.Count == 1 && VehicleSpawner.Created.Count == 1,
              "One takeover of the exact existing occupant without inherited prefab actions or new spawns");
        SquadSoldierLabel.FailPending();
        Refresh();
        Seat(restored, 1).onClick.Invoke(); Refresh();
        Check(SquadSoldierLabel.Calls == 2, "A declined takeover permits a fresh attempt");
        Soldier.Controlled = SquadSoldierLabel.LastSoldier;
        SquadSoldierLabel.pendingSpawnSoldier = null;
        RespawnPanel.GUIenabled = false;
        Refresh();
        Check(ManualLogSource.Lines.Exists(line => line.Contains("Tank takeover confirmed")),
              "Control of the selected soldier confirms the handoff");
        GameBridge.Reset();
        seat.onClick.Invoke();
        Check(list.childCount == 2 && list.sizeDelta.y == 96 && SquadSoldierLabel.Calls == 2,
              "Closing and resetting removes only tank controls and invalidates old clicks");
        list.GetChild(0).GetComponent<Button>().onClick.Invoke();
        Check(nativeClicks == 1, "Native spawn button still works");
    }
}
