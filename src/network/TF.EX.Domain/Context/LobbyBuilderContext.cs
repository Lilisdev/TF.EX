using TF.EX.Domain.Models.WebSocket;

namespace TF.EX.Domain.Context
{
    public static class LobbyBuilderContext
    {
        public static bool IsPrivate;

        public static bool IsSpectatorHost;

        public static bool IsEditing { get; private set; }

        /// <summary>TowerFall's Variants screen is open from the lobby builder (its back returns to
        /// the builder, which keeps the lobby being created or edited).</summary>
        public static bool InVariants;

        /// <summary>TowerFall's map is open from the lobby builder's level (A): a tower picked there
        /// becomes the lobby's, and the map's back or pick returns to the builder.</summary>
        public static bool InMapPick;

        private static int snapshotMaxPlayers;
        private static GameData snapshotGameData;

        public static void BeginEdit(Lobby lobby)
        {
            IsEditing = true;
            snapshotMaxPlayers = lobby.MaxPlayers;
            snapshotGameData = Clone(lobby.GameData);
        }

        public static void CancelEdit(Lobby lobby)
        {
            if (!IsEditing)
            {
                return;
            }

            lobby.MaxPlayers = snapshotMaxPlayers;
            lobby.GameData = Clone(snapshotGameData);

            EndEdit();
        }

        public static void EndEdit()
        {
            IsEditing = false;
            snapshotGameData = null;
        }

        public static bool HasChanges(Lobby lobby, ICollection<string> variantTitles)
        {
            if (!IsEditing || snapshotGameData == null)
            {
                return false;
            }

            return lobby.MaxPlayers != snapshotMaxPlayers
                || lobby.GameData.MapId != snapshotGameData.MapId
                || lobby.GameData.Mode != snapshotGameData.Mode
                || lobby.GameData.MatchLength != snapshotGameData.MatchLength
                || lobby.GameData.BestOf != snapshotGameData.BestOf
                || !variantTitles.OrderBy(title => title).SequenceEqual(snapshotGameData.Variants.OrderBy(title => title));
        }

        private static GameData Clone(GameData gameData)
        {
            return new GameData
            {
                MapId = gameData.MapId,
                Mode = gameData.Mode,
                MatchLength = gameData.MatchLength,
                Variants = new List<string>(gameData.Variants),
                Seed = gameData.Seed,
                BestOf = gameData.BestOf,
            };
        }
    }
}
