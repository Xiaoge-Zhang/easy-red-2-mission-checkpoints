using System;
using System.Collections.Generic;

namespace ER2MissionCheckpoints;

internal sealed partial class StationaryEquipment
{
    // Verified stationary MG layout: one turret, one (id, loaded, maximum)
    // triple. Carry only values, never a Unity component or IL2CPP array.
    private readonly record struct Belt(short Id, short Loaded, short Maximum);
    private readonly Dictionary<Site, Belt> belts = new();

    private static TurretGun SingleGun(Vehicle vehicle)
    {
        var guns = vehicle.GetComponentsInChildren<TurretGun>(true);
        return guns != null && guns.Length == 1 ? guns[0] : null;
    }

    private static Belt? ReadBelt(TurretGun gun)
    {
        if (!gun || gun.IsReloading()) return null;
        var data = gun.GetNetLoadedAmmoCount();
        if (data == null || data.Length != 3 || data[0] < 0 || data[2] <= 0 ||
            data[1] < 0 || data[1] > data[2]) return null;
        return new Belt(data[0], data[1], data[2]);
    }

    private void RememberBelts(List<Placement> sites)
    {
        foreach (var item in sites)
        {
            if (item.Protected || !MachineGuns.Contains(item.Site.Model)) continue;
            try
            {
                var v = item.Occupant;
                if (!v || v.vehicleDisabled || v.IsDisabled() || v.LuaVehicle?.isDestroyed() == true) continue;
                // An original gun may be manned. Only write to an idle,
                // freshly loaded neutral replacement on the new battlefield.
                if (ReadBelt(SingleGun(v)) is Belt belt && belt.Loaded < belt.Maximum)
                    belts.Add(item.Site, belt);
            }
            catch (Exception ex) { Plugin.Warn($"Skipping machine gun ammo at {item.Site}. {ex.Message}"); }
        }
    }

    private void RestoreBelts(List<Placement> sites, Action<string> note)
    {
        foreach (var (site, saved) in belts)
        {
            try
            {
                var item = sites.Find(p => p.Site == site);
                if (item == null || item.Protected || !EmptyMapProp(item.Occupant))
                {
                    note("no eligible idle machine gun at " + site);
                    continue;
                }
                var gun = SingleGun(item.Occupant);
                if (ReadBelt(gun) is not Belt current || gun.IsFiring() ||
                    saved.Id != current.Id || saved.Maximum != current.Maximum)
                {
                    note("skipped busy or incompatible machine gun at " + site);
                    continue;
                }
                if (current == saved) continue;
                if (current.Loaded != current.Maximum)
                {
                    note("kept already used machine gun at " + site);
                    continue;
                }
                gun.SetNetLoadedAmmoCount(new short[] { current.Id, saved.Loaded, current.Maximum });
                if (ReadBelt(gun) == saved)
                    note($"restored machine gun ammo {site} loaded={saved.Loaded}/{saved.Maximum}");
                else
                    note("machine gun ammo write unconfirmed at " + site);
            }
            catch (Exception ex) { note($"failed machine gun ammo at {site}. {ex.Message}"); }
        }
    }
}
