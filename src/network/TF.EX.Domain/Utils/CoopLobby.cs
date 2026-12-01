using Monocle;
using TF.EX.Domain.Models.WebSocket;
using TowerFall;

namespace TF.EX.Domain.Utils
{
    /// <summary>
    /// Co-op (Quest) lobbies, Hyperfold's fork. GameData.Mode = Modes.Quest; MapId = the Quest
    /// tower (GameData.QuestLevels); MatchLength = the difficulty (0 normal, 1 hardcore); two
    /// players, no series. Published only on the co-op servers (NetplayServers.CoopServers).
    /// </summary>
    public static class CoopLobby
    {
        public const int PLAYERS = 2;

        public static bool IsQuest(Lobby lobby) => lobby != null && (TowerFall.Modes)lobby.GameData.Mode == TowerFall.Modes.Quest;

        public static bool IsHardcore(Lobby lobby) => lobby.GameData.MatchLength == 1;

        public static int TowerCount => TowerFall.GameData.QuestLevels?.Length ?? 0;

        public static int Tower(Lobby lobby) => Math.Clamp(lobby.GameData.MapId, 0, Math.Max(0, TowerCount - 1));

        public static string TowerName(int id) => id >= 0 && id < TowerCount ? TowerFall.GameData.QuestLevels[id].Theme.Name : "QUEST";

        public static List<Image> TowerGraphics(int id) => MapButton.InitQuestGraphics(Math.Clamp(id, 0, Math.Max(0, TowerCount - 1)));

        public static string DifficultyName(Lobby lobby) => IsHardcore(lobby) ? "HARDCORE" : "NORMAL";

        /// <summary>Quest settings of a lobby, applied to the lobby itself.</summary>
        public static void Enforce(Lobby lobby)
        {
            lobby.MaxPlayers = PLAYERS;
            lobby.GameData.BestOf = 0;
            lobby.GameData.MapId = Tower(lobby);
            lobby.GameData.MatchLength = IsHardcore(lobby) ? 1 : 0;
        }

        /// <summary>Quest is offered when a co-op server exists and at most one archer plays here.</summary>
        public static bool CanOffer => Models.NetplayServers.HasCoop
            && TowerCount > 0
            && ServiceCollections.ResolveInputService().GetLocalPlayerCount() < PLAYERS;
    }
}
