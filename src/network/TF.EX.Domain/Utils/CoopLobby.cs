using Monocle;
using TF.EX.Domain.Models.WebSocket;
using TowerFall;

namespace TF.EX.Domain.Utils
{
    /// <summary>
    /// Co-op lobbies, Hyperfold's fork. GameData.Mode = Modes.Quest or Modes.DarkWorld; MapId = the
    /// tower (GameData.QuestLevels or GameData.DarkWorldTowers); MatchLength = the difficulty
    /// (Quest: 0 normal, 1 hardcore; Dark World: 0 normal, 1 hardcore, 2 legendary). Quest: 2
    /// archers; Dark World: 2 to 4. No series. Published only on the co-op servers
    /// (NetplayServers.CoopServers).
    /// </summary>
    public static class CoopLobby
    {
        public const int QUEST_PLAYERS = 2;

        /// <summary>Starts the lobby's co-op tower again on this peer (set by TF.EX.Patchs:
        /// CoopLaunch.Start); run when the server confirms that every player chose RESTART.</summary>
        public static Action Restart;
        public const int DARK_WORLD_MAX_PLAYERS = 4;

        public static bool IsQuest(Lobby lobby) => lobby != null && (TowerFall.Modes)lobby.GameData.Mode == TowerFall.Modes.Quest;

        public static bool IsDarkWorld(Lobby lobby) => lobby != null && (TowerFall.Modes)lobby.GameData.Mode == TowerFall.Modes.DarkWorld;

        public static bool IsCoop(Lobby lobby) => IsQuest(lobby) || IsDarkWorld(lobby);

        public static bool IsHardcore(Lobby lobby) => lobby.GameData.MatchLength == 1;

        public static int TowerCount(Lobby lobby) => IsDarkWorld(lobby)
            ? TowerFall.GameData.DarkWorldTowers?.Count ?? 0
            : TowerFall.GameData.QuestLevels?.Length ?? 0;

        public static int Tower(Lobby lobby) => Math.Clamp(lobby.GameData.MapId, 0, Math.Max(0, TowerCount(lobby) - 1));

        public static string TowerName(Lobby lobby, int id)
        {
            if (id < 0 || id >= TowerCount(lobby))
            {
                return IsDarkWorld(lobby) ? "DARK WORLD" : "QUEST";
            }

            return IsDarkWorld(lobby) ? TowerFall.GameData.DarkWorldTowers[id].Theme.Name : TowerFall.GameData.QuestLevels[id].Theme.Name;
        }

        public static List<Image> TowerGraphics(Lobby lobby, int id)
        {
            id = Math.Clamp(id, 0, Math.Max(0, TowerCount(lobby) - 1));
            return IsDarkWorld(lobby) ? MapButton.InitDarkWorldGraphics(id) : MapButton.InitQuestGraphics(id);
        }

        public static int DifficultyCount(Lobby lobby) => IsDarkWorld(lobby) ? 3 : 2;

        public static int Difficulty(Lobby lobby) => Math.Clamp(lobby.GameData.MatchLength, 0, DifficultyCount(lobby) - 1);

        public static string DifficultyName(Lobby lobby) => Difficulty(lobby) switch
        {
            1 => "HARDCORE",
            2 => "LEGENDARY",
            _ => "NORMAL",
        };

        public static Microsoft.Xna.Framework.Color DifficultyColor(Lobby lobby) => Difficulty(lobby) switch
        {
            1 => QuestDifficultySelect.HardcoreColor,
            2 => QuestDifficultySelect.LegendaryColor,
            _ => QuestDifficultySelect.NormalColor,
        };

        public static string ModeName(Lobby lobby) => IsDarkWorld(lobby) ? "DARK WORLD (CO-OP)" : "QUEST (CO-OP)";

        public static int MinPlayers(Lobby lobby) => Math.Max(2, ServiceCollections.ResolveInputService().GetLocalPlayerCount() + 1);

        /// <summary>Co-op settings of a lobby, applied to the lobby itself.</summary>
        public static void Enforce(Lobby lobby)
        {
            lobby.MaxPlayers = IsQuest(lobby)
                ? QUEST_PLAYERS
                : Math.Clamp(lobby.MaxPlayers, MinPlayers(lobby), DARK_WORLD_MAX_PLAYERS);
            lobby.GameData.BestOf = 0;
            lobby.GameData.MapId = Tower(lobby);
            lobby.GameData.MatchLength = Difficulty(lobby);
        }

        /// <summary>The co-op modes offered: a co-op server exists, Quest for one archer here, Dark World with its DLC.</summary>
        public static IEnumerable<TowerFall.Modes> OfferedModes()
        {
            if (!Models.NetplayServers.HasCoop)
            {
                yield break;
            }

            if ((TowerFall.GameData.QuestLevels?.Length ?? 0) > 0 && ServiceCollections.ResolveInputService().GetLocalPlayerCount() < QUEST_PLAYERS)
            {
                yield return TowerFall.Modes.Quest;
            }

            if (TowerFall.GameData.DarkWorldDLC && (TowerFall.GameData.DarkWorldTowers?.Count ?? 0) > 0)
            {
                yield return TowerFall.Modes.DarkWorld;
            }
        }
    }
}
