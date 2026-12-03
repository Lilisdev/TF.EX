using TF.EX.Common.Extensions;
using TF.EX.Domain;
using TF.EX.Domain.CustomComponent;
using TF.EX.Domain.Extensions;
using TF.EX.Domain.Models.WebSocket;
using TowerFall;

namespace TF.EX.Patchs.Scene
{
    /// <summary>Hyperfold's fork: what a mod needs to draw its own netplay screens (user, 03/12:
    /// "i want our own lobbies and netplay menus... Netplay in main menu should go to our own page
    /// to see lobbies and create / join with code"). TF.EX keeps the network side (server, lobbies,
    /// rollback); the mod owns the drawing. Set Hub to replace TF.EX's netplay screen (QUICK PLAY,
    /// RANKED, LOBBIES, PRIVATE) by the mod's page.</summary>
    public static class HyperfoldNetplay
    {
        /// <summary>The mod's page: Create(menu) when TF.EX's netplay screen opens, Destroy(menu)
        /// when it closes. Null: TF.EX's own screen.</summary>
        public interface IHub
        {
            void Create(MainMenu menu);
            void Destroy(MainMenu menu);
        }

        public static IHub Hub;

        public static bool LoadingLobbies { get; private set; }

        internal static bool HubCreated(MainMenu menu)
        {
            if (Hub == null)
            {
                return false;
            }

            Hub.Create(menu);
            return true;
        }

        internal static void HubDestroyed(MainMenu menu) => Hub?.Destroy(menu);

        /// <summary>The lobbies of the current server, as last fetched (RefreshLobbies).</summary>
        public static IReadOnlyList<Lobby> Lobbies() => ServiceCollections.ResolveMatchmakingService().GetLobbies().ToList();

        /// <summary>Fetches the lobbies of the current server, off the game thread; done(true) on
        /// the game thread when they are in, done(false) when the server could not be reached.</summary>
        public static void RefreshLobbies(Action<bool> done)
        {
            if (LoadingLobbies)
            {
                return;
            }

            LoadingLobbies = true;
            var matchmakingService = ServiceCollections.ResolveMatchmakingService();
            matchmakingService.ResetLobbies();

            Task.Run(async () =>
            {
                try
                {
                    await matchmakingService.GetLobbies(
                        () => { LoadingLobbies = false; done(true); },
                        () => { LoadingLobbies = false; done(false); });
                }
                catch (Exception ex)
                {
                    ServiceCollections.ResolveLogger().LogError<MainMenuPatch>("Hyperfold lobbies refresh", ex);
                    matchmakingService.RunOnGameThread(() => { LoadingLobbies = false; done(false); });
                }
            });
        }

        /// <summary>Why this device cannot join the lobby (null: it can). Same checks as TF.EX's
        /// lobby browser: mods, Wider Set, custom variants, seats for the local players.</summary>
        public static string CannotJoin(Lobby lobby)
        {
            if (lobby.IsSpectateOnly)
            {
                return lobby.InGame ? "MATCH IN PROGRESS" : lobby.IsSeriesInProgress ? "SERIES IN PROGRESS" : "LOBBY FULL";
            }

            var (canJoin, reason) = MainMenuPatch.EvaluateLobbyCompatibility(lobby);
            if (!canJoin)
            {
                return reason;
            }

            var known = MainMenu.VersusMatchSettings?.Variants?.Variants?.Select(v => v.Title).ToHashSet() ?? [];
            var missing = lobby.GameData.Variants.Where(title => !known.Contains(title)).ToList();
            if (missing.Count > 0)
            {
                return MainMenuPatch.GetMissingVariantsMessage(missing);
            }

            var localPlayers = ServiceCollections.ResolveInputService().GetLocalPlayerCount();
            if (lobby.MaxPlayers - lobby.Players.Count < localPlayers)
            {
                return $"NOT ENOUGH SEATS FOR {localPlayers} PLAYERS";
            }

            return null;
        }

        /// <summary>Joins a listed lobby as a player (TF.EX's lobby browser's A): its rollcall opens.</summary>
        public static void Join(MainMenu menu, Lobby lobby)
        {
            var reason = CannotJoin(lobby);
            if (reason != null)
            {
                Notification.Create(menu, "CAN'T JOIN - " + reason, 10, 300);
                Sounds.ui_invalid.Play();
                return;
            }

            var matchmakingService = ServiceCollections.ResolveMatchmakingService();
            var inputService = ServiceCollections.ResolveInputService();
            inputService.DisableAllControllers();
            menu.AddLoader("JOINING LOBBY");
            Sounds.ui_click.Play();
            menu.BackState = Domain.Models.MenuState.NetplaySelect.ToTFModel();
            matchmakingService.JoinLobby(lobby.RoomId, true,
                () => MainMenuPatch.OnJoinSuccess(menu, lobby, true),
                () => MainMenuPatch.OnFailedToJoinLobby(menu));
        }

        /// <summary>Joins a private lobby by its 5-letter code (A-Z without I and O, 2-9).</summary>
        public static void JoinWithCode(MainMenu menu, string code) => MainMenuPatch.SubmitJoinCode(menu, code.ToUpperInvariant(), true);

        public const int CodeLength = 5;

        public static bool IsCodeChar(char character) =>
            (character >= 'A' && character <= 'Z' && character != 'I' && character != 'O') || (character >= '2' && character <= '9');

        /// <summary>Opens TF.EX's lobby builder for a new lobby: Versus (LAST MAN STANDING), or
        /// co-op (QUEST) when coop; private keeps it out of the lists (joined by its code).</summary>
        public static void Create(MainMenu menu, bool coop, bool isPrivate)
        {
            var lobby = ServiceCollections.ResolveMatchmakingService().GetOwnLobby();
            lobby.GameData.Mode = (int)(coop ? Modes.Quest : Modes.LastManStanding);
            lobby.GameData.MapId = coop ? 0 : -1;
            lobby.GameData.MatchLength = coop ? 0 : (int)MatchSettings.MatchLengths.Standard;
            Domain.Context.LobbyBuilderContext.IsPrivate = isPrivate;
            menu.State = Domain.Models.MenuState.LobbyBuilder.ToTFModel();
        }

        /// <summary>The server lobbies are listed from (TF.EX's server choice).</summary>
        public static string ServerName => Domain.Models.NetplayServers.CurrentName;
    }
}
