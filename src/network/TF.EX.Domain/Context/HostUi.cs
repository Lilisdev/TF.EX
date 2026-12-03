namespace TF.EX.Domain.Context
{
    /// <summary>Set by a host that draws its own netplay UI (Hyperfold): TF.EX keeps its logic
    /// and its screens, but skips the overlays it draws on TowerFall's screens (lobby input
    /// delay advisor, server label, EDIT LOBBY / COPY CODE guides, first-run tutorial and changelog). Default: TF.EX draws them.</summary>
    public static class HostUi
    {
        public static bool OwnOverlays;
    }
}
