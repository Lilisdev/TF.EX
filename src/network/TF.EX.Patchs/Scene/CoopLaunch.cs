using HarmonyLib;
using TF.EX.Common.Extensions;
using TF.EX.Domain;
using TF.EX.Domain.Extensions;
using TF.EX.Domain.Utils;
using TowerFall;

namespace TF.EX.Patchs.Scene
{
    /// <summary>
    /// Quest online (Hyperfold's fork): the lobby's START goes straight into the lobby's Quest tower
    /// (no map screen), on every peer, with the same preparation as a Versus netplay session. The
    /// netplay session starts once the level is loaded (QuestRoundLogic has spawned the players, in
    /// the same way on every peer); the game waits for the peers before its first step.
    /// </summary>
    [HarmonyPatch(typeof(QuestRoundLogic))]
    internal static class CoopLaunch
    {
        public static void StartQuest()
        {
            var matchmakingService = ServiceCollections.ResolveMatchmakingService();
            var lobby = matchmakingService.GetOwnLobby();
            var tower = CoopLobby.Tower(lobby);

            MainMenu.QuestMatchSettings ??= MatchSettings.GetDefaultQuest();
            var settings = MainMenu.QuestMatchSettings;
            settings.LevelSystem = GameData.QuestLevels[tower].GetLevelSystem();
            settings.QuestHardcoreMode = CoopLobby.IsHardcore(lobby);
            MainMenu.CurrentMatchSettings = settings;
            MainMenu.RollcallMode = MainMenu.RollcallModes.Quest;

            ServiceCollections.ResolveLogger().LogDebug<MainMenu>($"Quest online: tower {tower} ({CoopLobby.TowerName(tower)}), {CoopLobby.DifficultyName(lobby)}");

            MapScenePatch.PrepareNetplaySession();
            new Session(settings).StartGame();
            MapScenePatch.AfterNetplaySessionStart();
        }

        [HarmonyPostfix]
        [HarmonyPatch("OnLevelLoadFinish")]
        public static void OnLevelLoadFinish_Postfix(QuestRoundLogic __instance)
        {
            var mode = MainMenu.VersusMatchSettings?.Mode;
            var matchmakingService = ServiceCollections.ResolveMatchmakingService();
            var lobby = matchmakingService.GetOwnLobby();
            var netplayManager = ServiceCollections.ResolveNetplayManager();

            if (mode?.IsNetplay() != true || !CoopLobby.IsQuest(lobby) || netplayManager.IsInit())
            {
                return;
            }

            netplayManager.Init(__instance);
            ServiceCollections.ResolveReplayService().Initialize(lobby.GameData, lobby.Mods);
            TFGame.ConsoleEnabled = false;
        }
    }
}
