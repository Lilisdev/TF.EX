using System;

namespace TF.EX.Domain.Interop
{
    public static class ReplayApi
    {
        private static Func<ITfReplayApi> _resolver;
        private static ITfReplayApi _current;

        public static void Configure(Func<ITfReplayApi> resolver)
        {
            _resolver = resolver;
            _current = null;
        }

        public static ITfReplayApi Current => _current ??= _resolver?.Invoke() ?? (_resolver != null ? Missing : null);

        /// <summary>TF.Replay is optional (Hyperfold ships without it): a stand-in that does nothing.</summary>
        static readonly ITfReplayApi Missing = new NoReplayApi();

        /// <summary>True when TF.Replay is loaded (replays can be recorded and played).</summary>
        public static bool Installed => Current != null && Current is not NoReplayApi;
    }
}
