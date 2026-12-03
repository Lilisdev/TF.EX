using Microsoft.Xna.Framework;
using Monocle;
using TowerFall;

namespace TF.EX.Domain.CustomComponent
{
    /// <summary>Hyperfold's fork (user, 03/12: "Variants should open the original TowerFall variant
    /// selection page"): the lobby builder's VARIANTS, drawn as TowerFall's own VersusVariantsButton
    /// (title and the icons of the variants on). A opens TowerFall's Variants screen on the lobby's
    /// settings; its DONE (back) comes back to the lobby builder.</summary>
    public class LobbyVariantsButton : LobbyBorderButton
    {
        public LobbyVariantsButton(Vector2 position, Vector2 tweenFrom) : base(position, tweenFrom, 180, 34)
        {
        }

        public override void Render()
        {
            var images = MainMenu.VersusMatchSettings?.Variants?.GetIcons() ?? [];

            if (images.Length == 0)
            {
                Draw.OutlineTextCentered(TFGame.Font, "VARIANTS", Position, DrawColor, 2f);
            }
            else
            {
                Draw.OutlineTextCentered(TFGame.Font, "VARIANTS", Position + new Vector2(0f, -8f), DrawColor, 2f);

                // Up to ten icons in one row, as the original; more are cut at the button's edges.
                var shown = Math.Min(images.Length, 10);
                var x0 = -(16f * (shown - 1)) / 2f;
                for (int i = 0; i < shown; i++)
                {
                    Draw.OutlineTextureCentered(images[i], Position + new Vector2(x0 + i * 16f, 6f), Color.White);
                }
            }

            base.Render();
        }

        protected override void OnConfirm()
        {
            base.OnConfirm();
            Context.LobbyBuilderContext.InVariants = true;
            MainMenu.State = TowerFall.MainMenu.MenuState.Variants;
        }
    }
}
