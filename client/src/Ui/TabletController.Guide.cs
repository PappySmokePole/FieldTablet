using UnityEngine;

namespace FieldTablet
{
    /// <summary>The map guide: what every icon on the map means. Toggled with the Guide button.</summary>
    internal sealed partial class TabletController
    {
        private const float GuideRow = 21f;

        private bool _showGuide;
        private Rect _guideRect;

        private struct GuideEntry
        {
            public Texture2D Icon;
            public float Size;
            public Color Color;
            public bool ItemDot;
            public string Text;
            public MarkerType Type;
        }

        private static readonly Color GuideTeammate = Color.HSVToRGB(0.85f, 0.55f, 1f);

        private static GuideEntry Entry(MarkerType type, Texture2D icon, float size, Color color, string text, bool itemDot = false) =>
            new GuideEntry { Type = type, Icon = icon, Size = size, Color = color, Text = text, ItemDot = itemDot };

        private GuideEntry[] _guideMap, _guideBots;

        private void BuildGuide()
        {
            _guideMap = new[]
            {
                Entry(MarkerType.You, Gfx.ArrowAt(0f), 18f, Gfx.MeColor, "You"),
                Entry(MarkerType.Teammate, Gfx.ArrowAt(0f), 16f, GuideTeammate, "Teammate"),
                Entry(MarkerType.Extract, Gfx.Flag, 18f, Gfx.ExtractColor, "Extract"),
                Entry(MarkerType.Task, Gfx.Diamond, 15f, Gfx.TaskColor, "Task objective"),
                Entry(MarkerType.Task, Gfx.Diamond, 15f, Gfx.TaskColor, "Task item to pick up", true),
                Entry(MarkerType.Task, Gfx.Diamond, 15f, Gfx.TaskDone, "Task objective done"),
                Entry(MarkerType.Airdrop, Gfx.Square, 13f, Gfx.AirdropColor, "Airdrop"),
                Entry(MarkerType.Waypoint, Gfx.Ring, 16f, Gfx.WaypointColor, "Your waypoint"),
                Entry(MarkerType.TeamMarker, Gfx.Pin, 18f, MarkerKinds.ColorOf(MarkerKinds.Rally), "Team marker (colour = type)"),
                Entry(MarkerType.Enemy, Gfx.Triangle, 15f, MarkerKinds.ColorOf(MarkerKinds.Enemy), "Enemy mark (follows them)"),
            };
            _guideBots = new[]
            {
                Entry(MarkerType.Boss, Gfx.Star, 20f, Gfx.BossColor, "Boss (with name)"),
                Entry(MarkerType.Guard, Gfx.Square, 11f, Gfx.BossColor, "Boss guard"),
                Entry(MarkerType.Goon, Gfx.Star, 17f, Gfx.GoonColor, "Goons"),
                Entry(MarkerType.Cultist, Gfx.Triangle, 14f, Gfx.CultistColor, "Cultist"),
                Entry(MarkerType.Raider, Gfx.Diamond, 14f, Gfx.RaiderColor, "Raider or rogue"),
                Entry(MarkerType.Pmc, Gfx.ArrowAt(0f), 15f, Gfx.PmcBotColor, "PMC bot"),
                Entry(MarkerType.Scav, Gfx.Circle, 10f, Gfx.ScavColor, "Scav"),
                Entry(MarkerType.Faction, Gfx.Hexagon, 14f, new Color(0.55f, 0.75f, 1f), "Bot from another mod"),
                Entry(MarkerType.Body, Gfx.Cross, 13f, Gfx.BodyColor, "Body"),
            };
        }

        private void DrawGuide(Rect view)
        {
            if (!_showGuide)
            {
                _guideRect = Rect.zero;
                return;
            }
            if (_guideMap == null) BuildGuide();

            bool botsOff = !Settings.ShowBosses.Value && !Settings.ShowBots.Value && !Settings.ShowBodies.Value;
            float height = 14f + 24f + _guideMap.Length * GuideRow + 10f + 24f + _guideBots.Length * GuideRow + (botsOff ? 40f : 0f)
                           + 10f + 70f + 34f + 8f + 10f + 70f + 10f + 70f;
            var box = _guideRect = new Rect(10f, 10f, 250f, Mathf.Min(height, view.height - ToolbarHeight - 16f));
            GUI.Box(box, GUIContent.none, Gfx.Box);

            float y = box.y + 8f;
            y = GuideSection(box, y, "Map guide", _guideMap);
            y += 10f;
            y = GuideSection(box, y, "Bots and bodies", _guideBots);
            if (botsOff)
            {
                GUI.Label(new Rect(box.x + 12f, y + 2f, box.width - 24f, 36f), "Off right now. Turn them on in the F12 settings (Map section).", Gfx.Wrap);
                y += 40f;
            }

            // Enemy marks are off by default: say how to turn them on and use them.
            y += 10f;
            GUI.Label(new Rect(box.x + 12f, y, box.width - 24f, 22f), "Mark enemies", Gfx.Small);
            string how;
            if (!Settings.MarkEnemies.Value) how = "Off. Turn on 'Mark enemies' in F12 (Markers) to share where you saw an enemy.";
            else
            {
                string you = Settings.MarkEnemyKey.Value.MainKey == KeyCode.None ? null : Settings.MarkEnemyKey.Value.ToString();
                string team = Settings.MarkEnemyTeamKey.Value.MainKey == KeyCode.None ? null : Settings.MarkEnemyTeamKey.Value.ToString();
                how = "Right-click the map: only you or for team.";
                if (you == null && team == null) how += " Set keys in F12 to tag who you aim at.";
                else how += " Keys (aim at them):" + (you != null ? " " + you + " = you" : "") + (team != null ? " " + team + " = team" : "");
            }
            GUI.Label(new Rect(box.x + 12f, y + 22f, box.width - 24f, 48f), how, Gfx.Wrap);
            y += 70f;

            // The minimap is off by default too.
            y += 10f;
            GUI.Label(new Rect(box.x + 12f, y, box.width - 24f, 22f), "Minimap", Gfx.Small);
            GUI.Label(new Rect(box.x + 12f, y + 22f, box.width - 24f, 48f), MinimapOn
                ? "On. Click 'Move minimap' on the toolbar to move or resize it" + (CompassOn ? " ('Move compass' does the same for the compass)." : ".")
                : "Off. Turn on 'Show minimap' in F12 (7. Minimap) for a small map on screen.", Gfx.Wrap);
            y += 70f;

            // Make the custom icons something players can find without reading the code.
            y += 10f;
            GUI.Label(new Rect(box.x + 12f, y, box.width - 24f, 22f), "Change the icons", Gfx.Small);
            GUI.Label(new Rect(box.x + 12f, y + 22f, box.width - 24f, 48f),
                "Pick shapes and sizes in F12 (Marker icons, Marker sizes), or use your own PNGs:", Gfx.Wrap);
            y += 70f;
            if (GUI.Button(new Rect(box.x + 12f, y, box.width - 24f, 30f), "Open my icons folder", Gfx.Btn)) MarkerStyle.OpenFolder();
        }

        private float GuideSection(Rect box, float y, string title, GuideEntry[] entries)
        {
            GUI.Label(new Rect(box.x + 12f, y, box.width - 24f, 22f), title, Gfx.Small);
            y += 24f;
            bool repaint = Event.current.type == EventType.Repaint;
            foreach (var entry in entries)
            {
                if (repaint)
                {
                    var center = new Vector2(box.x + 24f, y + GuideRow / 2f);
                    var custom = MarkerStyle.Custom(entry.Type);
                    if (custom != null) GUI.DrawTexture(new Rect(center.x - entry.Size / 2f, center.y - entry.Size / 2f, entry.Size, entry.Size), custom, ScaleMode.ScaleToFit);
                    else Gfx.Icon(MarkerStyle.Pick(entry.Type, entry.Icon, 0f), center, entry.Size, entry.Color);
                    if (entry.ItemDot) Gfx.Icon(Gfx.Square, center, entry.Size * 0.4f, Gfx.ItemDot);
                }
                GUI.Label(new Rect(box.x + 44f, y, box.width - 54f, GuideRow), entry.Text, Gfx.Small);
                y += GuideRow;
            }
            return y;
        }
    }
}
