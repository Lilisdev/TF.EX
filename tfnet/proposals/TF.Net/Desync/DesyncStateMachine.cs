using TF.Net.Agreement;

namespace TF.Net.Desync;

// The shared desync state machine (docs/proposals.md §11.4), as a pure class: it receives the digests of every
// seat at a compared frame, resync results and clock ticks, and returns the actions the peer must take.
// It sends nothing and touches no game state. protocol/vectors/desync.json pins its transitions.

public enum DesyncState
{
    InSync,
    Suspected,

    /// <summary>Confirmed under policy log_only: recorded, nothing else.</summary>
    Confirmed,

    Resyncing,
    Aborted,
}

/// <summary>Phases reported to the server in DesyncReport.</summary>
public static class DesyncPhase
{
    public const string Suspected = "suspected";
    public const string Confirmed = "confirmed";
    public const string Resolved = "resolved";
    public const string Aborted = "aborted";
}

public abstract record DesyncEvent(long AtMs);

/// <summary>Digests of every voting seat (bots do not vote) at a compared frame.</summary>
public sealed record DigestsCompared(long AtMs, int Frame, IReadOnlyDictionary<int, string> Digests) : DesyncEvent(AtMs);

/// <summary>The resync state was loaded; <paramref name="Matches"/> = the full digest equals the authority's.</summary>
public sealed record ResyncLoaded(long AtMs, bool Matches) : DesyncEvent(AtMs);

/// <summary>Time passes (checks the resync timeout).</summary>
public sealed record Tick(long AtMs) : DesyncEvent(AtMs);

public abstract record DesyncAction;

/// <summary>Send TFN DesyncNotice for this frame.</summary>
public sealed record SendNotice(int Frame) : DesyncAction;

/// <summary>Send DesyncReport with this phase (ResyncMs only for resolved).</summary>
public sealed record SendReport(string Phase, int Frame, long? ResyncMs = null) : DesyncAction;

/// <summary>Start R1: ResyncPropose, hold at Frame, take the authority's state.</summary>
public sealed record StartResync(int Frame, int AuthoritySeat) : DesyncAction;

/// <summary>R2: TFN Abort + MatchAborted with the scores at the last agreed frame (null: none agreed yet).</summary>
public sealed record AbortMatch(string Reason, int? Frame) : DesyncAction;

public sealed record DesyncConfig(string Policy, int InputDelayFrames, int AuthoritySeat);

public sealed class DesyncStateMachine(DesyncConfig config)
{
    public const long ResyncTimeoutMs = 5000;
    public const long RepeatWindowMs = 30000;

    private int resyncFrame;
    private long resyncStartedAt;
    private long? lastResolvedAt;

    public DesyncState State { get; private set; } = DesyncState.InSync;

    /// <summary>Seats whose digest differs from the right one (majority at ≥ 3 seats, else the authority).</summary>
    public IReadOnlyList<int> DesyncedSeats { get; private set; } = [];

    /// <summary>Last frame where every digest agreed (or the resync frame after a resolved resync).</summary>
    public int? LastAgreedFrame { get; private set; }

    public IReadOnlyList<DesyncAction> Handle(DesyncEvent desyncEvent)
    {
        var actions = new List<DesyncAction>();
        if (State == DesyncState.Aborted) return actions;
        if (State == DesyncState.Resyncing && desyncEvent.AtMs - resyncStartedAt >= ResyncTimeoutMs)
        {
            Abort(resyncFrame, actions);
            return actions;
        }

        switch (desyncEvent)
        {
            case DigestsCompared compared when State != DesyncState.Resyncing:
                Compare(compared, actions);
                break;
            case ResyncLoaded loaded when State == DesyncState.Resyncing:
                if (loaded.Matches)
                {
                    actions.Add(new SendReport(DesyncPhase.Resolved, resyncFrame, loaded.AtMs - resyncStartedAt));
                    LastAgreedFrame = resyncFrame;
                    lastResolvedAt = loaded.AtMs;
                    DesyncedSeats = [];
                    State = DesyncState.InSync;
                }
                else
                {
                    Abort(resyncFrame, actions);
                }

                break;
        }

        return actions;
    }

    private void Compare(DigestsCompared compared, List<DesyncAction> actions)
    {
        if (compared.Digests.Count == 0) return;
        if (compared.Digests.Values.Distinct(StringComparer.Ordinal).Count() == 1)
        {
            DesyncedSeats = [];
            LastAgreedFrame = compared.Frame;
            State = DesyncState.InSync;
            return;
        }

        var right = RightDigest(compared.Digests);
        DesyncedSeats = compared.Digests.Where(p => p.Value != right).Select(p => p.Key).Order().ToList();
        if (State == DesyncState.InSync)
        {
            actions.Add(new SendNotice(compared.Frame));
            if (config.Policy == DesyncPolicies.Abort)
            {
                Confirm(compared, actions);
            }
            else
            {
                State = DesyncState.Suspected;
                actions.Add(new SendReport(DesyncPhase.Suspected, compared.Frame));
            }
        }
        else if (State == DesyncState.Suspected)
        {
            Confirm(compared, actions);
        }
    }

    private void Confirm(DigestsCompared compared, List<DesyncAction> actions)
    {
        actions.Add(new SendReport(DesyncPhase.Confirmed, compared.Frame));
        if (config.Policy == DesyncPolicies.LogOnly)
        {
            State = DesyncState.Confirmed;
        }
        else if (config.Policy == DesyncPolicies.Abort || (lastResolvedAt is { } resolved && compared.AtMs - resolved < RepeatWindowMs))
        {
            Abort(compared.Frame, actions);
        }
        else
        {
            State = DesyncState.Resyncing;
            resyncFrame = compared.Frame + 2 * config.InputDelayFrames;
            resyncStartedAt = compared.AtMs;
            actions.Add(new StartResync(resyncFrame, config.AuthoritySeat));
        }
    }

    private void Abort(int frame, List<DesyncAction> actions)
    {
        actions.Add(new SendReport(DesyncPhase.Aborted, frame));
        actions.Add(new AbortMatch("desync", LastAgreedFrame));
        State = DesyncState.Aborted;
    }

    /// <summary>≥ 3 seats: a strict majority wins; otherwise (2 seats or a tie) the authority seat, or the lowest seat if it did not vote.</summary>
    private string RightDigest(IReadOnlyDictionary<int, string> digests)
    {
        if (digests.Count >= 3)
        {
            var groups = digests.GroupBy(p => p.Value, StringComparer.Ordinal).OrderByDescending(g => g.Count()).ToList();
            if (groups.Count == 1 || groups[0].Count() > groups[1].Count()) return groups[0].Key;
        }

        return digests.TryGetValue(config.AuthoritySeat, out var authority) ? authority : digests[digests.Keys.Min()];
    }
}
