namespace TF.Netplay.UI;

/// <summary>What a netplay screen may read from the protocols, and what it may ask them for.
///
/// This is the seam the user asked for (14/12: "TF.Netplay.UI (not menus) is uncoupled from
/// TF.Netplay.Protocols"): the screens are written against these two interfaces only, so they can be
/// redrawn, reordered or replaced without touching a rule, and a second implementation may lay them out
/// differently and still interoperate.
///
/// What must NOT appear here, and is checked by the dependency test: a message shape, a field name of the
/// wire format, a timeout, a frame number, a rule about who may act. If a screen needs something the
/// protocols do not state, the answer is a protocol question, not a UI one.</summary>
public interface INetplayView
{
    /// <summary>The phase the client is in, as the protocols name it (finding players, in a lobby, in a
    /// match, after it). The screen displays it; it never decides it.</summary>
    string Phase { get; }

    /// <summary>One line per player or seat the protocols report, already worded for display.</summary>
    IReadOnlyList<string> Lines { get; }

    /// <summary>The actions the protocols allow right now; a screen shows exactly these.</summary>
    IReadOnlyList<string> Actions { get; }

    /// <summary>What the protocols said last, verbatim, for the error and notice areas.</summary>
    string Status { get; }
}

/// <summary>The actions a screen may request. Every one of them is a protocol action the protocols
/// already define; the screen passes a name it got from <see cref="INetplayView.Actions"/>, and the
/// implementation refuses anything else. No screen calls a transport, a socket or a game type.</summary>
public interface INetplayCommands
{
    /// <summary>Requests one of <see cref="INetplayView.Actions"/>; false when it is not allowed now.</summary>
    bool Invoke(string action);

    /// <summary>A free-text entry the protocols asked for (a lobby code, a name), handed to them as-is.</summary>
    void Submit(string field, string value);
}
