using TF.EX.Domain;
using Microsoft.Xna.Framework;
using Monocle;
using TowerFall;

namespace TF.EX.UI.CustomComponent
{
    public class LobbyHostRoleButton : LobbyBorderButton
    {
        public LobbyHostRoleButton(Vector2 position, Vector2 tweenFrom) : base(position, tweenFrom, 168, 34)
        {
            UpdateSides();
        }

        public override void Update()
        {
            base.Update();

            if (!base.Selected)
            {
                return;
            }

            if (MenuInput.Right && !TF.EX.Domain.Context.LobbyBuilderContext.IsSpectatorHost)
            {
                UpdateHost(true);
            }
            else if (MenuInput.Left && TF.EX.Domain.Context.LobbyBuilderContext.IsSpectatorHost)
            {
                UpdateHost(false);
            }
        }

        public override void Render()
        {
            var detail = TF.EX.Domain.Context.LobbyBuilderContext.IsSpectatorHost ? "SPECTATOR" : "PLAYER";

            Draw.OutlineTextCentered(TFGame.Font, "JOIN AS", Position + new Vector2(0f, -6f), base.DrawColor, 2f);
            Draw.OutlineTextCentered(TFGame.Font, detail, Position + new Vector2(0f, 6f), base.DrawColor, 1f);

            base.Render();
        }

        private void UpdateHost(bool isSpectatorHost)
        {
            Sounds.ui_move2.Play();
            TF.EX.Domain.Context.LobbyBuilderContext.IsSpectatorHost = isSpectatorHost;
            base.OnConfirm();
            UpdateSides();
        }

        private void UpdateSides()
        {
            DrawLeft = TF.EX.Domain.Context.LobbyBuilderContext.IsSpectatorHost;
            DrawRight = !TF.EX.Domain.Context.LobbyBuilderContext.IsSpectatorHost;
        }
    }
}
