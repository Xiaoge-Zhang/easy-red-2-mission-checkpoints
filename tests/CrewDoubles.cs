using System.Collections.Generic;

public sealed class Loadout
{
    public string loadout_name_id;
    public string[] inventory_items;
}

public partial class SquadData
{
    public Loadout[] Stock;
    public Loadout GetLoadout(int index) => Stock?[index];
}

// Minimal stand-ins for custom mission members and a live soldier's worn kit.
public sealed class CustomSquadMember
{
    public string loadout_type, uniform_id, vest_id, headgear_id, weap1_id, weap2_id,
        weap1_scope, weap1_bipod, weap1_bayonet;
    public string[] otherItems_ids;

    // ER2 2.1.2 looks up both non-null weapons, including empty strings.
    public Loadout ToLoadout()
    {
        foreach (string id in new[] { weap1_id, weap2_id })
            if (id != null && (id.Length == 0 || ItemsDatabase.Missing.Contains(id)))
                throw new KeyNotFoundException($"Unknown weapon '{id}'");
        return new Loadout { loadout_name_id = loadout_type };
    }
}

public sealed class CustomSquad : SquadData
{
    public string squad_name_private, squad_id;
    public CustomSquadMember[] members;
    public CustomSquad(string name, string[] ids) : base(name, ids) { }
}

public sealed partial class SpawnManager
{
    public string script_file;
    public CustomSquad custom_squad;
    public SquadData VehicleSquad;
    public bool UsesCustomSquad() => custom_squad != null;
    public SquadData GetSquadData(Vehicle vehicle) => VehicleSquad;
}

public sealed class VirtualItem { public string item_id; }
public sealed class WearedItem { public VirtualItem inventoryReference, itemInstance; }
public sealed class CrewInventory { public readonly List<VirtualItem> items = new(); }
public sealed class CrewInventoryManager : GunComponent { public CrewInventory inventory = new(); }

public sealed partial class Soldier
{
    public VirtualItem uniform_ref, vest_ref, headgear_ref;
    public WearedItem[] wearedItems;
    public CrewInventoryManager inventory;
}
