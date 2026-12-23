namespace TF.EX.Domain.Services
{
    public static class SteamIdentity
    {
        private static string _id;
        private static bool _tried;

        // Reflection to find steam id when possible
        public static string TryGet()
        {
            // One look only (Hyperfold's fork): in the browser there is no Steam id, and the
            // lookup ran again on each matchmaking request, from a worker. Listing the loaded
            // assemblies there while another thread loads one crashed the multithreaded runtime
            // ("null function", "unaligned accesses" in mono_mem_manager_lock). Warm() makes the
            // one look on the game thread at start.
            if (_id != null || _tried)
            {
                return _id;
            }
            _tried = true;

            try
            {
                var assembly = AppDomain.CurrentDomain.GetAssemblies()
                    .FirstOrDefault(a => a.GetName().Name == "Steamworks.NET");
                var getSteamId = assembly?.GetType("Steamworks.SteamUser")?.GetMethod("GetSteamID");
                var cSteamId = getSteamId?.Invoke(null, null);
                var raw = cSteamId?.GetType().GetField("m_SteamID")?.GetValue(cSteamId);

                if (raw is ulong steamId && steamId != 0)
                {
                    _id = $"steam:{steamId}";
                }
            }
            catch
            {
            }

            return _id;
        }

        public static void Warm() => TryGet();
    }
}
