using System;
using System.Collections.Generic;

namespace ER2MissionCheckpoints;

// Soldier.loadoutNameId describes a role. For example, the custom Japanese
// mortar team's two 'loadout_squadleader' roles both hide a full SNLF kit.
// Only copy values across a reload, never a CustomSquad or its native arrays.
internal sealed class CrewRestore
{
    private sealed record Kit(string Role, string Uniform, string Vest, string Helmet,
        string Primary, string Secondary, string Scope, string Bipod, string Bayonet, string[] Items)
    {
        internal static Kit FromDefinition(CustomSquadMember m)
        {
            var ids = m.otherItems_ids;
            var items = new string[ids?.Length ?? 0];
            for (int i = 0; i < items.Length; i++) items[i] = ids[i];
            return new Kit(m.loadout_type, m.uniform_id, m.vest_id, m.headgear_id, m.weap1_id,
                m.weap2_id, m.weap1_scope, m.weap1_bipod, m.weap1_bayonet, items);
        }

        // ER2 checks for null before looking up each weapon. An empty string
        // is treated as an actual item ID and aborts the whole spawn coroutine.
        private static string Optional(string id) => string.IsNullOrWhiteSpace(id) ? null : id;

        internal CustomSquadMember Create() => new()
        {
            loadout_type = Role, uniform_id = Optional(Uniform), vest_id = Optional(Vest),
            headgear_id = Optional(Helmet), weap1_id = Optional(Primary), weap2_id = Optional(Secondary),
            weap1_scope = Optional(Scope), weap1_bipod = Optional(Bipod), weap1_bayonet = Optional(Bayonet),
            otherItems_ids = Array.FindAll(Items, id => !string.IsNullOrWhiteSpace(id))
        };
    }

    private readonly List<Kit> members = new();
    private readonly List<Kit> templates = new();
    internal sealed record Stock(string Id, string Role, string[] Items);
    internal sealed record RestoredCrew(string Model, string Side, string Script, Stock[] Loadouts, HashSet<int> Soldiers);
    private readonly List<Stock> stockRoster = new();
    private readonly List<Stock> selected = new();
    private string name, customId;
    internal string Script { get; private set; } = "";

    // SpawnVehicleGlobal doesn't reconnect the vehicle to its original spawner.
    // Keep the known loadouts only for soldiers ER2 actually spawned in this battle.
    // Match by role and equipment at the next boundary, never by seat or callback order.
    internal void RememberStock(BattleRun owner, GunState saved, Vehicle vehicle, Squad squad)
    {
        if (!vehicle || selected.Count == 0 || selected.Contains(null)) return;
        var units = squad?.units;
        if (units == null || units.Count != selected.Count) return;
        var soldiers = new HashSet<int>();
        for (int i = 0; i < units.Count; ++i)
        {
            var soldier = units[i];
            if (!soldier || !soldiers.Add(soldier.GetInstanceID())) return;
        }
        owner.RestoredCrews[vehicle.GetInstanceID()] =
            new RestoredCrew(saved.Model, saved.Side, Script, selected.ToArray(), soldiers);
    }

    private void ReadDefinition(SpawnManager source, Vehicle vehicle, string faction)
    {
        if (!source || source.GetFaction() != faction) return;
        Script = source.script_file ?? "";
        var definition = source.UsesCustomSquad() ? source.custom_squad : null;
        if (definition == null)
        {
            var squad = source.GetSquadData(vehicle);
            definition = squad?.TryCast<CustomSquad>();
            if (definition == null)
            {
                // A standard crew uses concrete IDs. Soldier.loadoutNameId is
                // its localized role key, e.g. loadout_rifleman on kwaj_finish.
                var ids = squad?.GetLoadoutIDs();
                for (int i = 0; ids != null && i < ids.Length; ++i)
                {
                    if (string.IsNullOrWhiteSpace(ids[i])) continue;
                    var loadout = squad.GetLoadout(i);
                    if (string.IsNullOrWhiteSpace(loadout?.loadout_name_id)) continue;
                    var items = loadout.inventory_items;
                    var copy = new string[items?.Length ?? 0];
                    for (int j = 0; j < copy.Length; ++j) copy[j] = items[j];
                    stockRoster.Add(new Stock(ids[i], loadout.loadout_name_id, copy));
                }
                return;
            }
        }
        var roster = definition?.members;
        if (roster == null) return;
        name = definition.squad_name_private;
        customId = definition.squad_id;
        for (int i = 0; i < roster.Length; i++)
        {
            var entry = roster[i];
            if (entry != null) templates.Add(Kit.FromDefinition(entry));
        }
    }

    // A casualty can leave a later crew seat occupied. Match by role and
    // equipment, and use live gear when distinct IDs remain tied.
    private Stock TakeStock(string role, string uniform, string helmet, string primary)
    {
        int best = -1, score = -1;
        bool tied = false;
        for (int i = 0; i < stockRoster.Count; ++i)
        {
            var m = stockRoster[i];
            if (m.Role != role) continue;
            bool Has(string id) => !string.IsNullOrEmpty(id) && Array.IndexOf(m.Items, id) >= 0;
            int match = (Has(uniform) ? 4 : 0) + (Has(primary) ? 2 : 0) + (Has(helmet) ? 1 : 0);
            if (match > score) { score = match; best = i; tied = false; }
            else if (match == score && m.Id != stockRoster[best].Id) tied = true;
        }
        if (best < 0 || tied) return null;
        var matchStock = stockRoster[best];
        stockRoster.RemoveAt(best);
        return matchStock;
    }

    // Match survivors individually. A crew can have two members with the
    // same role and different equipment, and a casualty can leave seat 0 empty.
    private Kit TakeTemplate(string role, string uniform, string helmet, string primary)
    {
        int best = -1, score = -1;
        for (int i = 0; i < templates.Count; ++i)
        {
            var m = templates[i];
            if (m.Role != role) continue;
            int match = (!string.IsNullOrEmpty(uniform) && uniform == m.Uniform ? 4 : 0)
                + (!string.IsNullOrEmpty(primary) && primary == m.Primary ? 2 : 0)
                + (!string.IsNullOrEmpty(helmet) && helmet == m.Helmet ? 1 : 0);
            if (match > score) { score = match; best = i; }
        }
        if (best < 0) return null;
        var selected = templates[best];
        templates.RemoveAt(best);
        return selected;
    }

    // A gun restored by a previous retry may no longer have a mission
    // spawner. Build a fresh custom member from the live soldier in that case.
    private static Kit Live(Soldier person, string uniform, string helmet, string primary, string secondary)
    {
        string vest = person.vest_ref?.item_id ?? "";
        if (uniform.Length == 0 && vest.Length == 0 && primary.Length == 0 && secondary.Length == 0)
            return null;
        var extra = new List<string>();
        var inventory = person.inventory ? person.inventory.inventory?.items : null;
        for (int i = 0; inventory != null && i < inventory.Count; i++)
        {
            string id = inventory[i]?.item_id;
            if (!string.IsNullOrEmpty(id)) extra.Add(id);
        }
        // Each worn item can also have a virtual inventory entry. Remove one
        // copy per slot and keep duplicate magazines, grenades and supplies.
        foreach (var id in new[] { uniform, vest, helmet, primary, secondary })
            if (id.Length > 0) extra.Remove(id);
        return new Kit(person.loadoutNameId, uniform, vest, helmet, primary, secondary,
            null, null, null, extra.ToArray());
    }

    internal void Capture(Soldier person, SpawnManager source, Vehicle vehicle, Battlefield state,
        string key, bool saveKit = true, RestoredCrew previous = null)
    {
        if (saveKit && members.Count == 0)
        {
            try
            {
                if (previous != null) stockRoster.AddRange(previous.Loadouts);
                else ReadDefinition(source, vehicle, person.faction);
            }
            catch (Exception ex) { state.Add("read_error", key + " crew template", ex.Message); }
        }
        bool eligible = previous == null || (previous.Side == person.faction &&
            previous.Soldiers.Contains(person.GetInstanceID()));
        Kit kit = null;
        Stock stock = null;
        try
        {
            var slots = person.wearedItems;
            string Held(int i) => slots != null && i < slots.Length
                ? slots[i]?.inventoryReference?.item_id ?? slots[i]?.itemInstance?.item_id ?? "" : "";
            string primary = Held(0), secondary = Held(1);
            string uniform = person.uniform_ref?.item_id ?? "", helmet = person.headgear_ref?.item_id ?? "";
            if (saveKit)
            {
                if (eligible) stock = TakeStock(person.loadoutNameId, uniform, helmet, primary);
                kit = TakeTemplate(person.loadoutNameId, uniform, helmet, primary) ??
                    Live(person, uniform, helmet, primary, secondary);
            }
            if (Plugin.Diagnostics)
                state.Add("crew_equipment", key + "/" + person.faction + "/" + person.loadoutNameId,
                    $"uniform={uniform} vest={person.vest_ref?.item_id} helmet={helmet} primary={primary} secondary={secondary}");
        }
        catch (Exception ex)
        {
            if (saveKit && eligible) stock ??= TakeStock(person.loadoutNameId, "", "", "");
            kit ??= TakeTemplate(person.loadoutNameId, "", "", "");
            state.Add("read_error", key + " crew equipment", ex.Message);
        }
        if (saveKit)
        {
            if (stock != null && previous != null) Script = previous.Script;
            members.Add(kit);
            selected.Add(stock);
        }
    }

    internal SquadData Create(GunState saved, Action<string> note)
    {
        // squadName can be a runtime callsign like "T" or "E". The native
        // constructor expects a localization key instead.
        string code = string.IsNullOrWhiteSpace(saved.Code) ? "infantry_fireteam" : saved.Code;
        string[] roles = saved.Kits.ToArray();
        if (selected.Count == roles.Length && !selected.Contains(null))
        {
            var stockIds = selected.ConvertAll(m => m.Id).ToArray();
            note($"crew equipment {saved.Key} stock IDs={string.Join(",", stockIds)}");
            return new SquadData(code, stockIds) { squadCode_id = code };
        }
        if (members.Count != roles.Length || members.Contains(null))
        {
            // Never feed an unresolved display role into the native ID lookup.
            // Preserve the readable survivors even when one kit was unavailable.
            var ids = new List<string>();
            for (int i = 0; i < roles.Length; ++i)
            {
                string id = i < selected.Count ? selected[i]?.Id : null;
                if (id != null) ids.Add(id);
                else if (!roles[i].StartsWith("loadout_", StringComparison.Ordinal)) ids.Add(roles[i]);
                else if (i == 0 && saved.Aircraft) break; // Never substitute a passenger for the pilot.
            }
            if (ids.Count == roles.Length || ids.Count > members.FindAll(m => m != null).Count)
            {
                note($"crew equipment {saved.Key} native IDs={ids.Count}/{roles.Length}");
                return new SquadData(code, ids.ToArray()) { squadCode_id = code };
            }
            note($"crew equipment incomplete for {saved.Key}, skipping unresolved members");
        }
        // Validate before handing a squad to ER2. Once the coroutine starts,
        // a single invalid member can prevent every other soldier from spawning.
        var roster = new List<CustomSquadMember>();
        var customRoles = new List<string>();
        foreach (var kit in members)
        {
            if (kit == null)
            {
                if (saved.Aircraft && roster.Count == 0) return null;
                continue;
            }
            try
            {
                var member = kit.Create();
                if (member.ToLoadout() == null) throw new InvalidOperationException("no loadout");
                roster.Add(member);
                customRoles.Add(kit.Role);
            }
            catch (Exception ex)
            {
                note($"skipped invalid crew loadout {saved.Key} role={kit.Role} " +
                     $"primary={kit.Primary} secondary={kit.Secondary}: {ex.Message}");
                if (saved.Aircraft && roster.Count == 0) return null;
            }
        }
        if (roster.Count == 0) return null;
        var result = new CustomSquad(code, customRoles.ToArray())
        {
            squadCode_id = code, squad_name_private = name ?? code, squad_id = customId ?? code,
            members = roster.ToArray()
        };
        note($"crew equipment {saved.Key} custom members={roster.Count}");
        return result;
    }
}
