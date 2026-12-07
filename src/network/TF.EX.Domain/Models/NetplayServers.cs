namespace TF.EX.Domain.Models
{
    public sealed class NetplayServer
    {
        public string Name { get; init; } = "";
        public string Url { get; init; } = "";
    }

    /// <summary>
    /// The matchmaking servers a player can switch between from the online screens (quick play
    /// search, lobby browser, lobby builder, own lobby while alone in it).
    /// <para>
    /// TFEX_SERVERS lists them, "NAME|wss://host;NAME|wss://host", first = default. Without it:
    /// the official server, plus the settings' server when it is another one. The choice lasts
    /// for the session; TF.EX's SERVER setting stays the start-up server.
    /// </para>
    /// </summary>
    public static class NetplayServers
    {
        private static List<NetplayServer> choices;

        public static IReadOnlyList<NetplayServer> Choices => choices ??= Load();

        public static bool CanSwitch => Choices.Count > 1;

        public static NetplayServer Current =>
            Choices.FirstOrDefault(server => Same(server.Url, NetplayPreferences.Server))
            ?? new NetplayServer { Name = NetplayPreferences.IsOfficialServer ? "OFFICIAL" : "CUSTOM", Url = NetplayPreferences.Server };

        public static string CurrentName => Current.Name;

        /// <summary>The server after the current one in the list (wraps).</summary>
        public static NetplayServer Next()
        {
            var list = Choices;
            var index = list.ToList().FindIndex(server => Same(server.Url, NetplayPreferences.Server));
            return list[(index + 1) % list.Count];
        }

        /// <summary>
        /// The servers where co-op (Quest) lobbies may be published: TFEX_COOP_SERVERS, URLs
        /// separated by ';'. Without it, no co-op online (TF.EX's own behaviour).
        /// </summary>
        public static IReadOnlyList<string> CoopServers => coopServers ??= (Environment.GetEnvironmentVariable("TFEX_COOP_SERVERS") ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(url => url.TrimEnd('/'))
            .ToList();

        private static List<string> coopServers;

        public static bool HasCoop => CoopServers.Count > 0;

        public static bool IsCoopServer => CoopServers.Any(url => Same(url, NetplayPreferences.Server));

        /// <summary>The co-op server to publish on: the current one if allowed, else the first.</summary>
        public static NetplayServer CoopServer()
        {
            var url = IsCoopServer ? NetplayPreferences.Server : CoopServers[0];
            return Choices.FirstOrDefault(server => Same(server.Url, url)) ?? new NetplayServer { Name = "CO-OP", Url = url };
        }

        public static void Select(NetplayServer server)
        {
            NetplayPreferences.Server = server.Url;
        }

        /// <summary>Called once the settings are applied: the settings' server is offered too.</summary>
        public static void Reset()
        {
            choices = null;
        }

        private static List<NetplayServer> Load()
        {
            var list = new List<NetplayServer>();
            var raw = Environment.GetEnvironmentVariable("TFEX_SERVERS") ?? "";

            foreach (var entry in raw.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var parts = entry.Split('|', 2, StringSplitOptions.TrimEntries);
                if (parts.Length == 2 && parts[0].Length > 0 && Uri.TryCreate(parts[1], UriKind.Absolute, out _))
                {
                    list.Add(new NetplayServer { Name = parts[0].ToUpperInvariant(), Url = parts[1].TrimEnd('/') });
                }
            }

            if (list.Count == 0)
            {
                list.Add(new NetplayServer { Name = "OFFICIAL", Url = NetplayPreferences.OfficialServer });

                if (!string.IsNullOrEmpty(NetplayPreferences.Server) && !NetplayPreferences.IsOfficialServer)
                {
                    list.Add(new NetplayServer { Name = "CUSTOM", Url = NetplayPreferences.Server });
                }
            }

            return list;
        }

        private static bool Same(string a, string b)
        {
            return string.Equals((a ?? "").TrimEnd('/'), (b ?? "").TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
        }
    }
}
