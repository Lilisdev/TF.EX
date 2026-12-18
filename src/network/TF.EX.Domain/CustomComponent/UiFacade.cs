using Microsoft.Xna.Framework;
using Monocle;

namespace TF.EX.Domain.CustomComponent
{
    /// <summary>What the netplay logic tells the player. The logic only calls these; the screens
    /// that draw them live in TF.EX.UI, which plugs itself in at load (TF.EX.UI.UiHooks.Install).
    /// Nothing plugged in: nothing is shown, the logic runs the same.</summary>
    public static class Notification
    {
        public static Action<Scene, string, int, int, bool, bool> OnCreate;
        public static Action<Scene, int> OnClear;
        public static Action<bool> OnDeferred;
        public static Action OnClearDeferred;

        public static void Create(Scene scene, string text, int appearDuration = 20, int stayingDuration = 250, bool isSticky = false, bool withoutAnimation = false)
            => OnCreate?.Invoke(scene, text, appearDuration, stayingDuration, isSticky, withoutAnimation);

        public static void Clear(Scene scene, int layerIndex) => OnClear?.Invoke(scene, layerIndex);

        public static bool IsDeferedOn { set => OnDeferred?.Invoke(value); }

        public static void ClearDeferred() => OnClearDeferred?.Invoke();
    }

    /// <summary>A line of the lobby's update feed (see <see cref="Notification"/>).</summary>
    public static class LobbyUpdateFeed
    {
        public static Action<string, Subtexture, Color> OnPush;

        public static void Push(string text, Subtexture icon, Color tint) => OnPush?.Invoke(text, icon, tint);
    }
}
