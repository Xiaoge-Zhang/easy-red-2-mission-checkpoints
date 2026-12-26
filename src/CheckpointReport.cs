using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;

namespace ER2MissionCheckpoints;

// No Unity references or transient scene IDs in the saved inventory.
internal sealed class Battlefield
{
    internal readonly List<GunState> Guns = new();
    internal readonly List<GunState> Vehicles = new();
    internal readonly List<string> Events = new();
    internal readonly List<Reading> Rows = new();
    internal readonly record struct Reading(string Category, string Key, string Details);
    internal void Add(string category, string key, string details) =>
        Rows.Add(new Reading(category, key ?? "", details ?? ""));

    internal static Battlefield Capture(BattleManager battle, BattleRun boundaryOwner = null, BattleRun observed = null)
    {
        var state = new Battlefield();
        // A failed diagnostic must never interfere with checkpoint creation.
        try { GunInterop.Capture(battle, state, boundaryOwner, observed ?? boundaryOwner); }
        catch (Exception ex) { state.Add("read_error", "vehicles", ex.Message); }
        if (Plugin.Diagnostics)
        {
            try { BattleReadings.Capture(battle, state.Add); }
            catch (Exception ex) { state.Add("read_error", "battle", ex.Message); }
        }
        return state;
    }
}

internal sealed class PhaseInventory
{
    internal readonly Battlefield Boundary;
    internal readonly TicketRestore Tickets = new();
    internal StationaryEquipment Equipment;
    internal FrontlineDelay Delay;
    internal int[] EarlierPhases;
    // Never use the rosters seen during live play to create units.
    internal Battlefield Settled, AtThirty;
    internal double SettledTime, AtThirtyTime;
    internal PhaseInventory(Battlefield boundary) { Boundary = boundary; }
}

internal sealed class CheckpointReport
{
    private readonly StringBuilder rows = new();
    private readonly string file;
    private readonly string eventCategory;
    internal string FileName => file;

    internal CheckpointReport(BattleRun owner, bool restart = false)
    {
        string folder = Path.Combine(Paths.BepInExRootPath, "MissionCheckpoints", "Diagnostics");
        Directory.CreateDirectory(folder);
        string kind = restart ? "restart" : "retry";
        eventCategory = restart ? "restart" : "checkpoint";
        string suffix = restart ? "-" + Guid.NewGuid().ToString("N").Substring(0, 8) : "";
        file = Path.Combine(folder, $"{kind}-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-p{owner.CurrentPhase + 1}-{owner.Instance}{suffix}.tsv");
        rows.AppendLine("comparison\tstatus\tcategory\tidentity\tbefore_count\tafter_count\tbefore\tafter");
        Note($"UTC {DateTime.UtcNow:O} | {owner.Mission.BattleId} | {owner.Mission.File} | phase {owner.CurrentPhase+1}/{owner.Mission.Count} | battle {owner.Instance}");
        Note($"{Plugin.Release}. Boundary is the phase callback. Comparisons use elapsed game time after spawn readiness. Repeated identities represent groups.");
        Write();
        Plugin.Info((restart ? "Mission restart comparison: " : "Checkpoint comparison: ") + file);
    }

    private static string Clean(string value)
    {
        string s = (value ?? "").Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
        return s.Length > 0 && "=+-@".IndexOf(s[0]) >= 0 ? "'" + s : s;
    }
    internal void Note(string text) => rows.Append("event\tinfo\t").Append(eventCategory)
        .Append("\t\t\t\t\t").AppendLine(Clean(text));
    internal void Write()
    {
        try { File.WriteAllText(file, rows.ToString(), new UTF8Encoding(true)); }
        catch (Exception e) { Plugin.Warn("Diagnostic write failed. " + e.Message); }
    }

    internal void Status(string message)
    {
        Note(message);
        Write();
    }

    // The 30s observation may have finished many minutes ago. Retain only
    // its path, never the original battle or the full report buffer.
    internal static void RecordResult(BattleRun owner, string winner, string player, bool forced, bool effectiveForced)
    {
        string path = owner.ResultFile;
        owner.ResultFile = null;
        if (path == null || !Plugin.Diagnostics) return;
        try
        {
            if (!File.Exists(path)) return;
            string outcome = forced ? "forced" : string.IsNullOrWhiteSpace(winner) || string.IsNullOrWhiteSpace(player)
                ? "unknown" : owner.Defeated ? "defeat" : winner == player ? "victory" : "unknown";
            string details = $"UTC {DateTime.UtcNow:O} OnWin outcome={outcome} phase={owner.CurrentPhase + 1}/{owner.Mission.Count} " +
                $"winner={winner} player_side={player} practice={owner.Resumed} incoming_forced={forced} effective_forced={effectiveForced}";
            File.AppendAllText(path, "event\tinfo\tresult\t\t\t\t\t" + Clean(details) + Environment.NewLine, new UTF8Encoding(false));
        }
        catch (Exception e) { Plugin.Warn("Could not append the battle result. " + e.Message); }
    }

    // If the first playthrough ended before a sample, retain the new data
    // without calling every current unit an addition.
    internal void Unmatched(string label, Battlefield sample)
    {
        Note($"No matching original {label} sample. Current observations only.");
        foreach (var row in sample.Rows)
            rows.Append(label).Append("\tunverified\t").Append(Clean(row.Category)).Append('\t')
                .Append(Clean(row.Key)).Append("\t\t1\t\t").AppendLine(Clean(row.Details));
    }

    private sealed class Group
    {
        internal readonly List<string> Before = new(), After = new();
    }

    internal void Compare(string label, Battlefield before, Battlefield after)
    {
        var groups = new SortedDictionary<(string category, string key), Group>();
        void Index(Battlefield state, bool first)
        {
            foreach (var row in state.Rows)
            {
                var key = (row.Category, row.Key);
                if (!groups.TryGetValue(key, out var group)) groups.Add(key, group = new Group());
                (first ? group.Before : group.After).Add(row.Details);
            }
        }
        Index(before, true);
        Index(after, false);
        var totals = new SortedDictionary<string, (int missing, int added, int changed)>();
        foreach (var pair in groups)
        {
            string category = pair.Key.category;
            var left = pair.Value.Before;
            var right = pair.Value.After;
            left.Sort(StringComparer.Ordinal);
            right.Sort(StringComparer.Ordinal);
            string a = string.Join(" | ", left), b = string.Join(" | ", right);
            int delta = right.Count - left.Count;
            string status = delta < 0 ? "missing" : delta > 0 ? "added" : a != b ? "changed" : "same";
            if (category == "read_error") status = "unverified";
            totals.TryGetValue(category, out var tally);
            totals[category] = (tally.missing + Math.Max(0, -delta), tally.added + Math.Max(0, delta),
                tally.changed + (status == "changed" ? 1 : 0));
            rows.Append(label).Append('\t').Append(status).Append('\t').Append(Clean(category)).Append('\t')
                .Append(Clean(pair.Key.key)).Append('\t').Append(left.Count).Append('\t').Append(right.Count)
                .Append('\t').Append(Clean(a)).Append('\t').AppendLine(Clean(b));
        }
        foreach (var item in totals)
        {
            var v = item.Value;
            string line = $"{label} {item.Key}: missing={v.missing}, added={v.added}, changed groups={v.changed}";
            Note(line);
            if (item.Key is "gun" or "vehicle" or "crew" or "objective" or "soldier" or "read_error")
                Plugin.Info(line);
        }
    }
}
