using HarmonyLib;
using TF.EX.Common.Extensions;
using TF.EX.Domain;
using TF.EX.Domain.Extensions;
using TF.EX.Domain.Utils;
using TowerFall;

namespace TF.EX.Patchs.Scene
{
    /// <summary>
    /// Co-op online (Hyperfold's fork): the lobby's START goes straight into the lobby's Quest or
    /// Dark World tower (no map screen), on every peer, with the same preparation as a Versus
    /// netplay session. The netplay session starts once the level is loaded (the co-op round logic
    /// has spawned the players, in the same way on every peer); the game waits for the peers before
    /// its first step.
    /// </summary>
    internal static class CoopLaunch
    {
        static CoopLaunch()
        {
            CoopLobby.Restart = Start;
        }

        /// <summary>Registers the restart hook (CoopLobby.Restart) before any co-op run.</summary>
        internal static void Register() => CoopLobby.Restart ??= Start;

        public static void Start()
        {
            var lobby = ServiceCollections.ResolveMatchmakingService().GetOwnLobby();
            var tower = CoopLobby.Tower(lobby);
            MatchSettings settings;

            if (CoopLobby.IsDarkWorld(lobby))
            {
                MainMenu.DarkWorldMatchSettings ??= MatchSettings.GetDefaultDarkWorld();
                settings = MainMenu.DarkWorldMatchSettings;
                settings.LevelSystem = GameData.DarkWorldTowers[tower].GetLevelSystem();
                settings.DarkWorldDifficulty = (DarkWorldDifficulties)CoopLobby.Difficulty(lobby);
                MainMenu.RollcallMode = MainMenu.RollcallModes.DarkWorld;
            }
            else
            {
                MainMenu.QuestMatchSettings ??= MatchSettings.GetDefaultQuest();
                settings = MainMenu.QuestMatchSettings;
                settings.LevelSystem = GameData.QuestLevels[tower].GetLevelSystem();
                settings.QuestHardcoreMode = CoopLobby.IsHardcore(lobby);
                MainMenu.RollcallMode = MainMenu.RollcallModes.Quest;
            }

            MainMenu.CurrentMatchSettings = settings;

            ServiceCollections.ResolveLogger().LogDebug<MainMenu>($"Co-op online: {CoopLobby.ModeName(lobby)}, tower {tower} ({CoopLobby.TowerName(lobby, tower)}), {CoopLobby.DifficultyName(lobby)}");

            MapScenePatch.PrepareNetplaySession();
            new Session(settings).StartGame();
            MapScenePatch.AfterNetplaySessionStart();
        }

        internal static void InitSession(RoundLogic roundLogic)
        {
            var mode = MainMenu.VersusMatchSettings?.Mode;
            var lobby = ServiceCollections.ResolveMatchmakingService().GetOwnLobby();
            var netplayManager = ServiceCollections.ResolveNetplayManager();

            if (mode?.IsNetplay() != true || !CoopLobby.IsCoop(lobby) || netplayManager.IsInit())
            {
                return;
            }

            netplayManager.Init(roundLogic);
            ServiceCollections.ResolveReplayService().Initialize(lobby.GameData, lobby.Mods);
            TFGame.ConsoleEnabled = false;
        }
    }

    [HarmonyPatch(typeof(QuestRoundLogic))]
    internal static class CoopLaunchQuest
    {
        [HarmonyPostfix]
        [HarmonyPatch("OnLevelLoadFinish")]
        public static void OnLevelLoadFinish_Postfix(QuestRoundLogic __instance) => CoopLaunch.InitSession(__instance);
    }

    [HarmonyPatch(typeof(DarkWorldRoundLogic))]
    internal static class CoopLaunchDarkWorld
    {
        [HarmonyPostfix]
        [HarmonyPatch("OnLevelLoadFinish")]
        public static void OnLevelLoadFinish_Postfix(DarkWorldRoundLogic __instance) => CoopLaunch.InitSession(__instance);
    }
}
