using TF.EX.Domain;
using Facade = TF.EX.Domain.CustomComponent;

namespace TF.EX.UI
{
    /// <summary>Plugs TF.EX's screens into the netplay logic's messages (TF.EX.Domain.CustomComponent).</summary>
    public static class UiHooks
    {
        public static void Install()
        {
            Facade.Notification.OnCreate = (scene, text, appear, stay, sticky, still) => CustomComponent.Notification.Create(scene, text, appear, stay, sticky, still);
            Facade.Notification.OnClear = CustomComponent.Notification.Clear;
            Facade.Notification.OnDeferred = on => CustomComponent.Notification.IsDeferedOn = on;
            Facade.Notification.OnClearDeferred = CustomComponent.Notification.ClearDeferred;
            Facade.LobbyUpdateFeed.OnPush = CustomComponent.LobbyUpdateFeed.Push;
        }
    }
}
