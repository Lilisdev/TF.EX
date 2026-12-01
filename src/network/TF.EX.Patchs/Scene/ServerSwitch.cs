using Microsoft.Xna.Framework;
using Monocle;
using TF.EX.Domain;
using TF.EX.Domain.Extensions;
using TF.EX.Domain.Models;
using TowerFall;

namespace TF.EX.Patchs.Scene
{
    /// <summary>
    /// The matchmaking server, shown at the top right of the online screens and switched with the
    /// ARROWS button (Y) when NetplayServers offers more than one:
    /// <list type="bullet">
    /// <item>netplay screen, private screen, lobby builder: the next server is used from then on;</item>
    /// <item>quick play search: the search leaves the old server and starts again on the new one;</item>
    /// <item>lobby browser: lists the new server's lobbies;</item>
    /// <item>own lobby (rollcall): the lobby moves, with its settings, while nobody from another
    /// device is in it (players or spectators). Once someone joins, the server is fixed.</item>
    /// </list>
    /// </summary>
    internal static class ServerSwitch
    {
        private static bool isSwitching;

        private enum Where
        {
            None,
            Screen,
            QuickPlay,
            Browser,
            OwnLobby,
            FixedLobby,
            CoopBuilder,
        }

        private static Where Locate(MainMenu menu)
        {
            var matchmakingService = ServiceCollections.ResolveMatchmakingService();
            var lobby = matchmakingService.GetOwnLobby();

            if (menu.State == MainMenu.MenuState.Rollcall)
            {
                if (lobby.IsEmpty || string.IsNullOrEmpty(lobby.RoomId))
                {
                    return Where.None;
                }

                if (Domain.Utils.CoopLobby.IsQuest(lobby))
                {
                    return Where.FixedLobby;
                }

                return CanMove(matchmakingService, lobby) ? Where.OwnLobby : Where.FixedLobby;
            }

            if (menu.State.ToDomainModel() == Domain.Models.MenuState.LobbyBuilder && Domain.Utils.CoopLobby.IsQuest(lobby))
            {
                return Where.CoopBuilder;
            }

            if (!lobby.IsEmpty)
            {
                return Where.None;
            }

            return menu.State.ToDomainModel() switch
            {
                Domain.Models.MenuState.QuickPlaySearch => Where.QuickPlay,
                Domain.Models.MenuState.LobbyBrowser => Where.Browser,
                Domain.Models.MenuState.LobbyBuilder when !Domain.Context.LobbyBuilderContext.IsEditing => Where.Screen,
                Domain.Models.MenuState.NetplaySelect or Domain.Models.MenuState.PrivateSelect => Where.Screen,
                _ => Where.None,
            };
        }

        /// <summary>Our own lobby, everybody in it from this device: it can still move.</summary>
        private static bool CanMove(Domain.Ports.IMatchmakingService matchmakingService, Domain.Models.WebSocket.Lobby lobby)
        {
            var own = matchmakingService.GetRoomPeerId();

            var members = lobby.Players.Concat(lobby.Spectators).ToList();

            return !string.IsNullOrEmpty(own)
                && !lobby.IsQuickPlay
                && !lobby.IsRanked
                && !lobby.InGame
                && !lobby.IsSeriesInProgress
                && members.Any(pl => pl.IsHost && pl.RoomPeerId == own)
                && members.All(pl => pl.RoomPeerId == own);
        }

        public static void Update(MainMenu menu)
        {
            if (isSwitching || !NetplayServers.CanSwitch || menu.Transitioning || !MenuInput.Arrows)
            {
                return;
            }

            var where = Locate(menu);
            if (where is Where.None or Where.FixedLobby or Where.CoopBuilder)
            {
                return;
            }

            var matchmakingService = ServiceCollections.ResolveMatchmakingService();
            var next = NetplayServers.Next();
            Sounds.ui_move2.Play();

            switch (where)
            {
                case Where.Screen:
                    NetplayServers.Select(next);
                    Drop(matchmakingService);
                    // Connected now, off the game thread: the lobby builder's START would else
                    // connect from the game thread and wait on it.
                    isSwitching = true;
                    Task.Run(() =>
                    {
                        matchmakingService.ConnectToServerAndListen();
                        matchmakingService.RunOnGameThread(() => isSwitching = false);
                    });
                    break;

                case Where.Browser:
                    NetplayServers.Select(next);
                    Drop(matchmakingService);
                    isSwitching = true;
                    menu.AddLoader("FINDING LOBBIES...");
                    // Connecting waits for the socket: never on the game thread (in the browser,
                    // the socket's events come through it).
                    Task.Run(() =>
                    {
                        matchmakingService.ConnectToServerAndListen();
                        matchmakingService.RunOnGameThread(() =>
                        {
                            isSwitching = false;
                            if (menu.State.ToDomainModel() == Domain.Models.MenuState.LobbyBrowser)
                            {
                                MainMenuPatch.RefreshLobbies(menu);
                            }
                        });
                    });
                    break;

                case Where.QuickPlay:
                    isSwitching = true;
                    Task.Run(async () =>
                    {
                        try
                        {
                            await matchmakingService.ExitQuickPlay();
                        }
                        catch
                        {
                            // The old server may already be gone: the search moves anyway.
                        }

                        matchmakingService.RunOnGameThread(() =>
                        {
                            NetplayServers.Select(next);
                            Drop(matchmakingService);
                            isSwitching = false;

                            if (menu.State.ToDomainModel() == Domain.Models.MenuState.QuickPlaySearch)
                            {
                                MainMenuPatch.StartQuickPlaySearch(menu);
                            }
                        });
                    });
                    break;

                case Where.OwnLobby:
                    MoveOwnLobby(menu, matchmakingService, next);
                    break;
            }
        }

        private static void Drop(Domain.Ports.IMatchmakingService matchmakingService)
        {
            matchmakingService.DisconnectFromServer();
            matchmakingService.ResetPeer();
        }

        private static void MoveOwnLobby(MainMenu menu, Domain.Ports.IMatchmakingService matchmakingService, NetplayServer next)
        {
            var lobby = matchmakingService.GetOwnLobby();
            var maxPlayers = lobby.MaxPlayers;
            var gameData = new Domain.Models.WebSocket.GameData
            {
                MapId = lobby.GameData.MapId,
                Mode = lobby.GameData.Mode,
                MatchLength = lobby.GameData.MatchLength,
                Variants = new List<string>(lobby.GameData.Variants),
                Seed = lobby.GameData.Seed,
                BestOf = lobby.GameData.BestOf,
            };
            var isPrivate = lobby.IsPrivate;
            var isSpectatorHosted = lobby.IsSpectatorHosted;

            isSwitching = true;
            menu.AddLoader("MOVING LOBBY TO " + next.Name + "...");

            Task.Run(async () =>
            {
                try
                {
                    await matchmakingService.LeaveLobby(() => { }, () => { });
                }
                catch
                {
                    // Closing the connection removes us from the old server's lobby too.
                }

                NetplayServers.Select(next);
                Drop(matchmakingService);
                var connected = matchmakingService.ConnectToServerAndListen();

                matchmakingService.RunOnGameThread(() =>
                {
                    menu.RemoveLoader();
                    matchmakingService.ResetLobby();
                    ServiceCollections.ResolveNetplayManager().ResetMode();

                    if (!connected)
                    {
                        isSwitching = false;
                        Sounds.ui_invalid.Play();
                        Domain.CustomComponent.Notification.Create(menu, "Cannot reach " + next.Name, 10, 300);
                        menu.State = Domain.Models.MenuState.NetplaySelect.ToTFModel();
                        return;
                    }

                    var fresh = matchmakingService.GetOwnLobby();
                    fresh.MaxPlayers = maxPlayers;
                    fresh.GameData = gameData;

                    Domain.Context.LobbyBuilderContext.IsPrivate = isPrivate;
                    Domain.Context.LobbyBuilderContext.IsSpectatorHost = isSpectatorHosted;

                    isSwitching = false;
                    MainMenuPatch.CreateLobbyOnServer(menu, gameData.Variants.ToList());
                });
            });
        }

        /// <summary>Drawn inside MainMenuPatch.MainMenu_Render's UI batch.</summary>
        public static void Render(MainMenu menu)
        {
            var where = Locate(menu);
            if (where == Where.None)
            {
                return;
            }

            var canSwitch = NetplayServers.CanSwitch && where is not (Where.FixedLobby or Where.CoopBuilder) && !isSwitching;
            var label = "SERVER: " + (where == Where.CoopBuilder ? NetplayServers.CoopServer().Name : NetplayServers.CurrentName);
            // In a lobby, below TF.EX's input delay slider (top right).
            var right = new Vector2(314f, menu.State == MainMenu.MenuState.Rollcall ? 30f : 8f);

            Subtexture icon = null;
            if (canSwitch)
            {
                foreach (var input in TFGame.PlayerInputs)
                {
                    if (input != null)
                    {
                        icon = input.ArrowsIcon;
                        break;
                    }
                }
            }

            if (icon != null)
            {
                Draw.TextureCentered(icon, right + new Vector2(-icon.Width / 2f, 0f), Color.White);
                right.X -= icon.Width + 4f;
            }

            Draw.OutlineTextJustify(TFGame.Font, label, right, canSwitch ? Color.White : Color.Gray, Color.Black, new Vector2(1f, 0.5f));
        }
    }
}
