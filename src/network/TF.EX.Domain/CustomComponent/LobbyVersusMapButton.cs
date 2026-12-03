using Microsoft.Xna.Framework;
using TF.EX.Domain.Models;
using Monocle;
using TF.EX.Domain.Utils;
using TowerFall;

namespace TF.EX.Domain.CustomComponent
{
    public class LobbyVersusMapButton : LobbyBorderButton
    {
        private Image block;

        private Image icon;

        private OutlineText _title;

        public LobbyVersusMapButton(Vector2 position, Vector2 tweenFrom) : base(position, tweenFrom, 200, 30)
        {
            UpdateMapIcon();
            UpdateTitle();
            UpdateSide();
        }

        public override void Update()
        {
            base.Update();

            if (Utils.CoopLobby.IsCoop(ownLobby))
            {
                UpdateQuest();
                return;
            }

            if (ownLobby.IsSeriesLobby)
            {
                ownLobby.GameData.MapId = -1;
            }
            else if (base.Selected)
            {
                var limit = Constants.NETPLAY_SAFE_MAP.Count();

                if (MenuInput.Right)
                {
                    if (ownLobby.GameData.MapId + 1 >= limit)
                    {
                        MapButton.PlayTowerSound(MapButton.TowerType.Cataclysm);
                        return;
                    }

                    ownLobby.GameData.MapId = Math.Min(limit - 1, ownLobby.GameData.MapId + 1);
                    MapButton.PlayTowerSound(new TowerMapData(GameData.VersusTowers[ownLobby.GameData.MapId]).IconTile);
                }
                else if (MenuInput.Left)
                {
                    if (ownLobby.GameData.MapId - 1 < -1)
                    {
                        MapButton.PlayTowerSound(MapButton.TowerType.Cataclysm);
                        return;
                    }

                    ownLobby.GameData.MapId = Math.Max(-1, ownLobby.GameData.MapId - 1);

                    if (ownLobby.GameData.MapId == -1)
                    {
                        MapButton.PlayTowerSound(MapButton.TowerType.Random);
                    }
                    else
                    {
                        MapButton.PlayTowerSound(new TowerMapData(GameData.VersusTowers[ownLobby.GameData.MapId]).IconTile);
                    }
                }
            }

            shownQuestTower = -2;
            UpdateMapIcon();
            UpdateTitle();
            UpdateSide();
        }

        private int shownQuestTower = -2;

        /// <summary>Hyperfold's fork (user, 03/12: "clicking A on a selected level in a netplay lobby
        /// should open the map, only seen by the lobby crowned player"): A on the level opens
        /// TowerFall's own Versus map, on the lobby's tower; the lobby builder is the crowned
        /// player's screen only. Not in a series (its towers are drawn) nor in co-op.</summary>
        protected override void OnConfirm()
        {
            base.OnConfirm();

            if (Utils.CoopLobby.IsCoop(ownLobby) || ownLobby.IsSeriesLobby || base.MainMenu == null || base.MainMenu.Transitioning)
            {
                return;
            }

            Context.LobbyBuilderContext.InMapPick = true;
            Sounds.ui_click.Play();
            base.MainMenu.FadeAction = MainMenu.GotoVersusLevelSelect;
            base.MainMenu.State = TowerFall.MainMenu.MenuState.Fade;
        }

        private void UpdateQuest()
        {
            var count = Utils.CoopLobby.TowerCount(ownLobby);
            var id = Utils.CoopLobby.Tower(ownLobby);

            if (base.Selected)
            {
                if (MenuInput.Right && id < count - 1)
                {
                    id++;
                    Sounds.ui_move2.Play();
                    base.OnConfirm();
                }
                else if (MenuInput.Left && id > 0)
                {
                    id--;
                    Sounds.ui_move2.Play();
                    base.OnConfirm();
                }
            }

            ownLobby.GameData.MapId = id;
            DrawLeft = id > 0;
            DrawRight = id < count - 1;

            var shown = id + (Utils.CoopLobby.IsDarkWorld(ownLobby) ? 1000 : 0);
            if (shownQuestTower == shown)
            {
                return;
            }

            shownQuestTower = shown;
            RemoveComponents();
            var imgs = Utils.CoopLobby.TowerGraphics(ownLobby, id);
            block = imgs[0];
            icon = imgs[1];
            Add(block);
            Add(icon);
            _title = new OutlineText(TFGame.Font, Utils.CoopLobby.TowerName(ownLobby, id))
            {
                Scale = Vector2.One * 2f,
                Color = base.DrawColor,
                OutlineColor = Color.Black
            };
            _title.Position.Y += 20;
            Add(_title);
        }

        private void UpdateSide()
        {
            var locked = ownLobby.IsSeriesLobby;

            DrawRight = !locked && ownLobby.GameData.MapId < Math.Min(Constants.NETPLAY_SAFE_MAP.Count() - 1, ownLobby.GameData.MapId + 1);
            DrawLeft = !locked && ownLobby.GameData.MapId > Math.Max(-1, ownLobby.GameData.MapId - 1);
        }

        public override void Removed()
        {
            base.Removed();
            RemoveComponents();
        }

        private void RemoveComponents()
        {
            if (block != null)
            {
                block.RemoveSelf();
                Remove(block);
            }

            if (icon != null)
            {
                icon.RemoveSelf();
                Remove(icon);
            }

            if (_title != null)
            {
                _title.RemoveSelf();
                Remove(_title);
            }
        }

        private void UpdateMapIcon()
        {
            var imgs = ownLobby.GameData.MapId == -1 ? MapButton.InitRandomVersusGraphics() : VersusGraphics.GetVersusGraphics(ownLobby.GameData.MapId);

            if (block != null)
            {
                block.RemoveSelf();
            }

            if (icon != null)
            {
                icon.RemoveSelf();
            }

            block = imgs[0];
            icon = imgs[1];

            Add(block);
            Add(icon);
        }

        private void UpdateTitle()
        {
            var towerName = ownLobby.GameData.MapId == -1 ? "RANDOM" : GameData.VersusTowers[ownLobby.GameData.MapId].Theme.Name;

            if (_title != null)
            {
                _title.RemoveSelf();
            }

            _title = new OutlineText(TFGame.Font, towerName)
            {
                Scale = Vector2.One * 2f,
                Color = base.DrawColor,
                OutlineColor = Color.Black
            };

            _title.Position.Y += 20;

            Add(_title);
        }
    }
}
