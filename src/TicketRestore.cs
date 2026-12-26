using System;

namespace ER2MissionCheckpoints;

// The native invader balance and the scripted defender pool are independent.
// CampaignScripts carries the latter across waves in the defend.lua missions.
internal sealed class TicketRestore
{
    private readonly record struct Reading(short Limit, short Remaining)
    {
        internal static Reading Read(BattleManager battle) =>
            new(BattleManager.overrideTickets, battle.battleData.GetRemainingInvaderTickets());

        // Zero/negative overrides can represent uninitialized or unlimited play.
        internal bool Valid => Limit > 0 && Remaining >= 0 && Remaining <= Limit;
    }

    private Reading? boundary, settled;
    private string lastSample;
    private int? appliedInstance;

    // Only the original phase's observation may refresh this snapshot. Never
    // base a second retry on tickets consumed in a previous retry.
    internal void Capture(BattleManager battle, bool afterSpawn, string exitSource = null)
    {
        try
        {
            var sample = Reading.Read(battle);
            if (!sample.Valid) return;
            if (afterSpawn)
            {
                settled = sample;
                lastSample = exitSource ?? "observation";
            }
            else boundary = sample;
        }
        catch (Exception ex) { Plugin.Warn("Ticket reading unavailable. " + ex.Message); }
    }

    internal void Apply(BattleManager battle, Action<string> note)
    {
        try
        {
            int instance = battle.GetInstanceID();
            if (appliedInstance == instance) return;
            appliedInstance = instance;
            if (boundary == null && settled == null)
            {
                note("No valid phase ticket reading. Keeping native tickets.");
                return;
            }

            var start = boundary ?? settled.Value;
            var end = settled ?? start;
            // ER2 can award a conquest bonus after OnPhaseChange. The change
            // in the limit isolates that bonus from deaths during sampling.
            // Pushing North: 131 + (270 - 240) = 161, even when 160 remained
            // after a casualty five seconds into the original phase.
            int delta = end.Limit - start.Limit;
            int target = start.Remaining + delta;
            var native = Reading.Read(battle);
            if (!native.Valid || target <= 0 || target > short.MaxValue)
            {
                note($"Skipped unsafe ticket adjustment: target={target} native={native.Remaining}/{native.Limit}.");
                return;
            }
            int spent = native.Limit - native.Remaining;
            int expected = target - spent;
            string detail = $"boundary={boundary?.Remaining.ToString() ?? "unavailable"} " +
                $"settled={settled?.Remaining.ToString() ?? "unavailable"} limit_delta={delta} " +
                $"phase_start={target} native={native.Remaining}/{native.Limit} retry_spent={spent} " +
                $"sample={lastSample ?? "boundary"}";
            // Change only this running battle's override. Its casualty counter
            // stays live, and future native bonuses still accumulate normally.
            if (native.Limit != target)
            {
                bool verified = false;
                try
                {
                    BattleManager.overrideTickets = (short)target;
                    var check = Reading.Read(battle);
                    verified = check.Limit == target && (check.Remaining == expected ||
                        (expected < 0 && check.Remaining == 0));
                    if (!verified)
                    {
                        note($"Ticket verification failed, reverting. {detail} read={check.Remaining}/{check.Limit}");
                        return;
                    }
                    expected = check.Remaining;
                }
                finally
                {
                    if (!verified) BattleManager.overrideTickets = native.Limit;
                }
            }
            note($"Invader tickets restored: {detail} remaining={expected}");
        }
        catch (Exception ex) { note("Ticket restoration unavailable. " + ex.Message); }
    }
}
