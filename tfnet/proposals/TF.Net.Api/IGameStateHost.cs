namespace TF.Net.Api;

/// <summary>
/// What the peer implementation (TF.State + the game binding, not TF.Net) provides over the game state.
/// TF.Net defines the schema and the digests; it never captures, restores or digests a state itself.
/// </summary>
public interface IGameStateHost
{
    /// <summary>State schema base, e.g. "TF.State/0" (docs/proposals.md §11.1).</summary>
    string SchemaBase { get; }

    int Frame { get; }

    /// <summary>The captured state, opaque to TF.Net (today: TF.State MessagePack + LZ4).</summary>
    byte[] Capture();

    bool Restore(byte[] state);

    /// <summary>xxHash64 (seed 0) over the gameplay fields of the schema, encoded as TF.Net.State.DigestWriter does.</summary>
    ulong LightDigest();

    /// <summary>xxHash64 (seed 0) of <see cref="Capture"/>'s bytes.</summary>
    ulong FullDigest(byte[] captured);
}
