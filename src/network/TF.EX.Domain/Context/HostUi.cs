namespace TF.EX.Domain.Context
{
    /// <summary>Set by a host that draws its own netplay UI (Hyperfold): TF.EX keeps its logic
    /// and its screens, but skips the overlays it draws on TowerFall's screens (lobby input
    /// delay advisor, server label, EDIT LOBBY / COPY CODE guides, first-run tutorial and changelog, the Quick Play search's loader, title and counts). Default: TF.EX draws them.</summary>
    public static class HostUi
    {
        public static bool OwnOverlays;

        /// <summary>Draws EX's in-game pause (title, options, selected index, footer) in the host's
        /// style, instead of EX's black box; EX keeps its input and actions. Null: EX draws it.</summary>
        public static System.Action<string, string[], int, string> DrawPause;

        /// <summary>Draws EX's end-of-match vote (seconds left; per seat: seat index and its choice,
        /// "" while undecided; whether the local player only spectates) in the host's style.
        /// Null: EX draws it.</summary>
        public static System.Action<int, (int Seat, string Choice)[], bool> DrawEndChoices;

        /// <summary>Draws one of EX's notifications (text, top-left corner of its bubble) in the host's
        /// style. Null: EX draws its speech bubble.</summary>
        public static System.Action<string, Microsoft.Xna.Framework.Vector2> DrawNotification;

        /// <summary>The host's own lines for EX's in-game pause (unranked): RESUME and QUIT keep EX's
        /// meaning (LEAVE MATCH = QUIT), any other line goes to PauseChoose. Null: EX's RESUME / QUIT.</summary>
        public static System.Func<string[]> PauseOptions;

        /// <summary>A host line of the pause was chosen; true closes the pause.</summary>
        public static System.Func<string, bool> PauseChoose;

        /// <summary>Host flags sent with this device's input each frame (bits 1-7 of arrow_pressed,
        /// which TowerFall reads as pressed only when it is exactly 1): every peer sees them on the
        /// same frame, so a host can pause the match or vote in step. 0: nothing.</summary>
        public static int InputFlags;

        /// <summary>A skin message from another device (its peer id, the chunk) the host may take for its own use:
        /// true, and EX does not read it. Called on the network thread. Null: EX reads all.</summary>
        public static System.Func<string, TF.EX.Domain.Models.WebSocket.SkinChunk, bool> HostChunk;

        /// <summary>The session forecasts nothing (lockstep): set by the host, which chooses the prediction window.</summary>
        public static bool NoForecast;

        /// <summary>Steps this device tried and could not take, another device's input not being there yet.</summary>
        public static long InputWaits;

        /// <summary>The host's own panel has the controls: the arrows do not choose a team colour meanwhile.</summary>
        public static System.Func<bool> HoldsRollcall;
    }
}
