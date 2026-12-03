using HarmonyLib;
using TF.EX.Domain;
using TF.EX.Domain.Extensions;
using TF.EX.Domain.Interop;
using TF.EX.Domain.Models;
using TowerFall;

namespace TF.EX.Patchs.Scene
{
    [HarmonyPatch(typeof(MapScene))]
    internal class MapScenePatch
    {
        [HarmonyPrefix]
        [HarmonyPatch("StartSession")]
        public static void StartSession_Prefix()
        {
            var mode = MainMenu.VersusMatchSettings?.Mode;
            if (mode == null || !mode.Value.IsNetplay())
            {
                return;
            }

            PrepareNetplaySession();
        }

        /// <summary>Before a netplay session starts (Versus map scene, or a Quest lobby's launch).</summary>
        internal static void PrepareNetplaySession()
        {
            NetplayOptions.Apply();

            var netplayManager = ServiceCollections.ResolveNetplayManager();
            var matchmakingService = ServiceCollections.ResolveMatchmakingService();
            var archerService = ServiceCollections.ResolveArcherService();

            matchmakingService.RestoreArchersFromLobbyIfNeeded();

            var lobby = matchmakingService.GetOwnLobby();
            netplayManager.UpdatePlayers(lobby.SessionPlayers, lobby.Spectators);
            netplayManager.UpdateNumPlayers(lobby.SessionPlayers.Count);

            if (lobby.IsEmpty)
            {
                return;
            }

            archerService.CompactSeatsToHandles();
            archerService.ApplyToGame();
            matchmakingService.ApplyTeamsToMatchSettings();
        }

        [HarmonyPostfix]
        [HarmonyPatch("StartSession")]
        public static void StartSession_Postfix()
        {
            var mode = MainMenu.VersusMatchSettings?.Mode;
            if (mode == null || !mode.Value.IsNetplay())
            {
                return;
            }

            AfterNetplaySessionStart();
        }

        /// <summary>Right after a netplay session's StartGame.</summary>
        internal static void AfterNetplaySessionStart()
        {
            var inputService = ServiceCollections.ResolveInputService();

            StateApi.Current.ResetRng();
            inputService.EnsureRemoteController(Math.Max(2, ServiceCollections.ResolveMatchmakingService().GetOwnLobby().SessionPlayers.Count));
            inputService.EnsureEveryControllerSlot();
            StateApi.Current.PurgeCache();
        }

        [HarmonyPrefix]
        [HarmonyPatch("InitVersusButtons")]
        public static void InitVersusButtons_Prefix(out bool[] __state)
        {
            __state = null;

            var mode = MainMenu.VersusMatchSettings?.Mode;
            if (mode == null || !mode.Value.IsNetplay())
            {
                return;
            }

            var unlocks = SaveData.Instance.Unlocks;
            __state = [unlocks.SunkenCity, unlocks.Moonstone, unlocks.TowerForge, unlocks.Ascension];

            unlocks.SunkenCity = true;
            unlocks.Moonstone = true;
            unlocks.TowerForge = true;
            unlocks.Ascension = true;
        }

        [HarmonyPostfix]
        [HarmonyPatch("InitVersusButtons")]
        public static void InitVersusButtons_Postfix(bool[] __state)
        {
            if (__state == null)
            {
                return;
            }

            var unlocks = SaveData.Instance.Unlocks;
            unlocks.SunkenCity = __state[0];
            unlocks.Moonstone = __state[1];
            unlocks.TowerForge = __state[2];
            unlocks.Ascension = __state[3];
        }

        [HarmonyPostfix]
        [HarmonyPatch("Begin")]
        public static void Begin_Postfix(MapScene __instance)
        {
            var matchmakingService = ServiceCollections.ResolveMatchmakingService();

            var currentMode = MainMenu.VersusMatchSettings?.Mode ?? Modes.LastManStanding;
            if (currentMode.IsNetplay())
            {
                __instance.Selection.OnDeselect();

                var mapId = matchmakingService.GetOwnLobby().GameData.MapId;

                //TODO: && button is not AdventureChaoticRandomSelect

                var target = __instance.Buttons.FirstOrDefault(button => mapId == -1 ? (button is VersusRandomSelect) : mapId == button.Data?.ID.X);

                if (target == null)
                {
                    target = __instance.Buttons.FirstOrDefault(button => button is VersusRandomSelect);
                }

                if (target != null)
                {
                    __instance.Selection = target;
                    __instance.Selection.OnSelect();
                    __instance.ScrollToButton(__instance.Selection);
                }
            }
        }

        /// <summary>
        /// Almost the same as original, but with a custom shuffle method and netplay safe (aka can work online).
        /// </summary>
        /// 
        [HarmonyPostfix]
        [HarmonyPatch("GetRandomVersusTower")]
        public static void MapScene_GetRandomVersusTower(TowerFall.MapScene __instance, ref TowerFall.MapButton __result)
        {
            var mode = MainMenu.VersusMatchSettings?.Mode;
            if (mode == null || !mode.Value.IsNetplay())
            {
                return;
            }

            List<MapButton> list = new List<MapButton>(__instance.Buttons);
            list.RemoveAll((MapButton b) => b is not VersusMapButton);
            list.RemoveAll((MapButton b) => !IsNetplaySafe(b.Title));
            if (!GameData.DarkWorldDLC)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].Locked)
                    {
                        list.RemoveAt(i);
                        i--;
                    }
                }
            }

            if (list.Count((MapButton b) => b is VersusMapButton && !(b as VersusMapButton).NoRandom) > 0)
            {
                list.RemoveAll((MapButton b) => (b as VersusMapButton).NoRandom);
            }
            else
            {
                foreach (MapButton item in list)
                {
                    if (item.HasAltAction)
                    {
                        item.AltAction();
                    }
                }
            }

            StateApi.Current.ResetRng();

            Monocle.Calc.Shuffle(list, new Random(StateApi.Current.GetSeed()));

            __result = list[0];
        }

        private static bool IsNetplaySafe(string title)
        {
            return Constants.NETPLAY_SAFE_MAP.Contains(title);
        }
    }

    /// <summary>Hyperfold's fork: the map opened from the lobby builder's level
    /// (LobbyVersusMapButton) only picks the lobby's tower, then goes back to the builder.</summary>
    internal static class LobbyMapPick
    {
        internal static bool Active => TF.EX.Domain.Context.LobbyBuilderContext.InMapPick;

        internal static void Pick(MapButton button, int mapId)
        {
            if (mapId >= TF.EX.Domain.Models.Constants.NETPLAY_SAFE_MAP.Count())
            {
                button.Shake();
                return;
            }

            ServiceCollections.ResolveMatchmakingService().GetOwnLobby().GameData.MapId = mapId;
            Sounds.ui_click.Play();
            Back();
        }

        internal static void Back()
        {
            TF.EX.Domain.Context.LobbyBuilderContext.InMapPick = false;
            Monocle.Engine.Instance.Scene = new MainMenu(TF.EX.Domain.Models.MenuState.LobbyBuilder.ToTFModel());
        }
    }

    [HarmonyPatch(typeof(VersusMapButton), nameof(VersusMapButton.OnConfirm))]
    internal class LobbyMapPickTowerPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(VersusMapButton __instance)
        {
            if (!LobbyMapPick.Active)
            {
                return true;
            }

            __instance.Map.MatchStarting = false;
            LobbyMapPick.Pick(__instance, __instance.Data.ID.X);
            return false;
        }
    }

    [HarmonyPatch(typeof(VersusRandomSelect), nameof(VersusRandomSelect.OnConfirm))]
    internal class LobbyMapPickRandomPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(VersusRandomSelect __instance)
        {
            if (!LobbyMapPick.Active)
            {
                return true;
            }

            __instance.Map.MatchStarting = false;
            LobbyMapPick.Pick(__instance, -1);
            return false;
        }
    }

    /// <summary>The map's back (to the Versus options for a local match) returns to the lobby builder.</summary>
    [HarmonyPatch(typeof(MainMenu), MethodType.Constructor, [typeof(MainMenu.MenuState)])]
    internal class LobbyMapPickBackPatch
    {
        [HarmonyPrefix]
        public static void Prefix(ref MainMenu.MenuState state)
        {
            if (LobbyMapPick.Active && state == MainMenu.MenuState.VersusOptions)
            {
                TF.EX.Domain.Context.LobbyBuilderContext.InMapPick = false;
                state = TF.EX.Domain.Models.MenuState.LobbyBuilder.ToTFModel();
            }
        }
    }
}
