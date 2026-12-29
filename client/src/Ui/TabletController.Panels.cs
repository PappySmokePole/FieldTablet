using System.Collections.Generic;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>The tablet frame, toolbar, popups and the task / marker side panel.</summary>
    internal sealed partial class TabletController
    {
        private enum SideTab
        {
            Tasks,
            Markers,
        }

        /// <summary>One task in the side list, with its text heights measured once.</summary>
        private sealed class TaskRow
        {
            public QuestInfo Quest;
            public bool Header;         // a "On Customs" / "Any location" heading instead of a task
            public string HeaderText;
            public bool MapTasks;       // the heading of this map's tasks (carries the compass 'show all' button)
            public string Count;
            public bool AllDone;
            public string Description;
            public float DescriptionHeight;
            public float[] ObjectiveHeights;
            public float Height;
        }

        private const float SidebarWidth = 390f;
        private const float RowHeight = 44f;

        private SideTab _tab;
        private Vector2 _taskScroll;
        private Vector2 _markerScroll;
        private string _scrollToQuest;

        private readonly List<TaskRow> _taskRows = new List<TaskRow>();
        private int _taskListVersion = -1;
        private float _taskListWidth = -1f;
        private bool _taskListAnyMap;
        private float _taskListHeight;

        // Texts that only change with a count, cached so drawing doesn't build strings
        private string _locationName = "";
        private string _closeHint = "";
        private int _mateCountShown = -1;
        private string _mateText;
        private int _taskTabCount = -1, _markerTabCount = -1;
        private string _taskTabText, _markerTabText;

        private void ResetSidebar()
        {
            _tab = SideTab.Tasks;
            _taskScroll = _markerScroll = Vector2.zero;
            _scrollToQuest = null;
            _taskRows.Clear();
            _taskListVersion = -1;
        }

        private void DrawTablet()
        {
            float width = Mathf.Min(1640f, VirtualWidth - 40f);
            float height = Mathf.Min(960f, VirtualHeight - 40f);
            var frame = new Rect((VirtualWidth - width) / 2f, (VirtualHeight - height) / 2f, width, height);
            if (Event.current.type == EventType.Repaint)
            {
                GUI.Box(frame, GUIContent.none, Gfx.BezelStyle);
                Gfx.Icon(Gfx.Circle, new Vector2(frame.center.x, frame.y + 7f), 6f, Gfx.BezelDot);
            }

            var header = new Rect(frame.x + 26f, frame.y + 12f, frame.width - 52f, 36f);
            var body = new Rect(frame.x + 22f, header.yMax + 8f, frame.width - 44f, frame.yMax - header.yMax - 30f);
            var mapArea = new Rect(body.x, body.y, body.width - SidebarWidth - 12f, body.height);
            var side = new Rect(mapArea.xMax + 12f, body.y, SidebarWidth, body.height);

            DrawHeader(header);
            DrawMapArea(mapArea);
            DrawSidebar(side);
        }

        private void DrawHeader(Rect r)
        {
            Gfx.ShadowLabel(new Rect(r.x, r.y, 220f, r.height), "FIELD TABLET", Gfx.Title, Gfx.Accent);
            GUI.Label(new Rect(r.x + 200f, r.y, 380f, r.height), _locationName, Gfx.Header);

            bool linkOk = _markers.SyncError == null;
            Gfx.Icon(Gfx.Circle, new Vector2(r.x + 560f, r.center.y), 10f, linkOk ? Gfx.LinkUp : Gfx.LinkDown);
            GUI.Label(new Rect(r.x + 572f, r.y, 300f, r.height), linkOk ? "Team link OK" : "Team link down: markers not shared", Gfx.Small);

            if (_mateCountShown != _teammates.Count)
            {
                _mateCountShown = _teammates.Count;
                _mateText = _mateCountShown == 0 ? "No teammates in raid"
                    : _mateCountShown == 1 ? "1 teammate in raid" : _mateCountShown + " teammates in raid";
            }
            GUI.Label(new Rect(r.x + 860f, r.y, 220f, r.height), _mateText, Gfx.Small);

            var close = new Rect(r.xMax - 36f, r.y + 2f, 32f, 32f);
            if (GUI.Button(close, "X", Gfx.Btn)) SetOpen(false);
            GUI.Label(new Rect(close.x - 260f, r.y, 250f, r.height), _closeHint, Gfx.RightTiny);
        }

        private static string LocationName(string id)
        {
            switch ((id ?? "").ToLowerInvariant())
            {
                case "bigmap": return "Customs";
                case "factory4_day": return "Factory (day)";
                case "factory4_night": return "Factory (night)";
                case "laboratory": return "The Lab";
                case "rezervbase": return "Reserve";
                case "shoreline": return "Shoreline";
                case "woods": return "Woods";
                case "interchange": return "Interchange";
                case "lighthouse": return "Lighthouse";
                case "tarkovstreets": return "Streets of Tarkov";
                case "sandbox":
                case "sandbox_high": return "Ground Zero";
                case "labyrinth": return "The Labyrinth";
                default: return id ?? "";
            }
        }

        // ---------- toolbar ----------

        private void DrawToolbar(Rect view)
        {
            var bar = new Rect(10f, view.height - 46f, view.width - 20f, 38f);
            if (Event.current.type == EventType.Repaint)
            {
                Gfx.Rect(new Rect(bar.x - 4f, bar.y - 4f, bar.width + 8f, bar.height + 8f), Gfx.ToolbarBack);
            }
            float x = bar.x;

            if (ToolbarButton(ref x, bar, "Move", _tool == MapTool.Move, 70f)) SetTool(MapTool.Move);
            if (ToolbarButton(ref x, bar, "Waypoint", _tool == MapTool.Waypoint, 96f)) SetTool(MapTool.Waypoint);
            if (ToolbarButton(ref x, bar, "Team marker", _tool == MapTool.TeamMarker, 118f)) SetTool(MapTool.TeamMarker);
            x += 14f;
            if (ToolbarButton(ref x, bar, "Center on me", false, 120f))
            {
                _follow = false;
                CenterOn(_me.Position);
            }
            if (ToolbarButton(ref x, bar, "Follow", _follow, 72f)) _follow = !_follow;
            if (_indoorMap)
            {
                x += 14f;
                if (ToolbarButton(ref x, bar, "Surface", !_floorMode, 82f)) _floorMode = false;
                if (ToolbarButton(ref x, bar, "This floor", _floorMode, 98f))
                {
                    _floorMode = true;
                    UpdateFloorMap();
                }
            }
            x += 14f;
            var middle = new Vector2(view.width / 2f, view.height / 2f);
            if (ToolbarButton(ref x, bar, "-", false, 34f)) Zoom(view, middle, 1f / 1.4f);
            if (ToolbarButton(ref x, bar, "+", false, 34f)) Zoom(view, middle, 1.4f);
            x += 14f;
            if (ToolbarButton(ref x, bar, "Guide", _showGuide, 70f)) _showGuide = !_showGuide;
            if (MinimapOn && ToolbarButton(ref x, bar, "Move minimap", false, 124f)) OpenMinimapEditor();
            if (CompassOn && ToolbarButton(ref x, bar, "Move compass", false, 124f)) OpenCompassEditor();

            GUI.Label(new Rect(x + 6f, bar.y, Mathf.Max(0f, bar.xMax - x - 6f), bar.height), ToolHint(), Gfx.Small);
        }

        private static bool ToolbarButton(ref float x, Rect bar, string label, bool on, float width)
        {
            bool pressed = GUI.Button(new Rect(x, bar.y, width, bar.height), label, on ? Gfx.BtnOn : Gfx.Btn);
            x += width + 6f;
            return pressed;
        }

        private void SetTool(MapTool tool)
        {
            _tool = tool;
            CloseMenus();
        }

        private string ToolHint()
        {
            switch (_tool)
            {
                case MapTool.Waypoint: return "Click the map to drop a waypoint (only you see it).";
                case MapTool.TeamMarker: return "Click the map to place a named marker your team can see.";
                default: return "Drag to move, scroll to zoom. Right-click or double-click for waypoints.";
            }
        }

        // ---------- popups ----------

        /// <summary>A popup next to a map point, kept inside the map view.</summary>
        private Rect PopupAt(Rect view, Vector3 world, float width, float height)
        {
            var point = W2S(view, world);
            float x = point.x + 22f + width > view.width - 8f ? point.x - width - 22f : point.x + 22f;
            x = Mathf.Clamp(x, 8f, view.width - width - 8f);
            float y = Mathf.Clamp(point.y - height / 2f, 8f, view.height - height - 56f);
            return new Rect(x, y, width, height);
        }

        private void DrawContextMenu(Rect view)
        {
            bool enemies = Settings.MarkEnemies.Value;
            var box = _popupRect = PopupAt(view, _contextPos, 250f, enemies ? 240f : 160f);
            GUI.Box(box, GUIContent.none, Gfx.Box);
            GUI.Label(new Rect(box.x + 14f, box.y + 6f, box.width - 28f, 24f), "Here:", Gfx.Small);
            GUI.Label(new Rect(box.x + 14f, box.y + 6f, box.width - 28f, 24f), Meters(Vector3.Distance(_me.Position, _contextPos)), Gfx.RightTiny);

            float y = box.y + 32f;
            if (GUI.Button(new Rect(box.x + 10f, y, box.width - 20f, 34f), "Set waypoint (only you)", Gfx.MenuItem))
            {
                AddWaypoint(_contextPos);
                _contextMenuOpen = false;
            }
            y += 40f;
            if (GUI.Button(new Rect(box.x + 10f, y, box.width - 20f, 34f), "Set team waypoint", Gfx.MenuItem))
            {
                _markers.Add(_contextPos, MyName + "'s waypoint", MarkerKinds.Rally, MyName);
                _contextMenuOpen = false;
            }
            y += 40f;
            if (GUI.Button(new Rect(box.x + 10f, y, box.width - 20f, 34f), "Team marker with a name...", Gfx.MenuItem))
            {
                OpenDraft(_contextPos);
            }
            if (enemies)
            {
                y += 40f;
                if (GUI.Button(new Rect(box.x + 10f, y, box.width - 20f, 34f), "Mark enemy (only you)", Gfx.MenuItem))
                {
                    MarkEnemy(_contextPos, true, EnemyNear(_contextPos, 15f));
                    _contextMenuOpen = false;
                }
                y += 40f;
                if (GUI.Button(new Rect(box.x + 10f, y, box.width - 20f, 34f), "Mark enemy for team", Gfx.MenuItem))
                {
                    MarkEnemy(_contextPos, false, EnemyNear(_contextPos, 15f));
                    _contextMenuOpen = false;
                }
            }

            // A click anywhere else on the map closes the menu.
            var e = Event.current;
            if (e.type == EventType.MouseDown && !box.Contains(e.mousePosition) && view.Contains(e.mousePosition))
            {
                _contextMenuOpen = false;
            }
        }

        private void DrawDraftPopup(Rect view)
        {
            const string fieldName = "fieldtablet_marker_name";
            var box = _popupRect = PopupAt(view, _draftPos, 330f, 196f);
            GUI.Box(box, GUIContent.none, Gfx.Box);
            GUI.Label(new Rect(box.x + 14f, box.y + 8f, box.width - 28f, 26f), "New team marker", Gfx.Header);

            var e = Event.current;
            bool enter = e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter);

            GUI.SetNextControlName(fieldName);
            _draftName = GUI.TextField(new Rect(box.x + 14f, box.y + 38f, box.width - 28f, 32f), _draftName ?? "", 40, Gfx.TextField);
            if (_focusDraft)
            {
                GUI.FocusControl(fieldName);
                _focusDraft = false;
            }
            if (_draftName.Length == 0 && GUI.GetNameOfFocusedControl() != fieldName)
            {
                GUI.Label(new Rect(box.x + 24f, box.y + 38f, box.width - 40f, 32f), "Name it, e.g. \"Boss here\"", Gfx.Small);
            }

            for (int i = 0; i < MarkerKinds.Names.Length; i++)
            {
                var button = new Rect(box.x + 14f + i % 3 * 102f, box.y + 78f + i / 3 * 34f, 96f, 30f);
                if (GUI.Button(button, MarkerKinds.ButtonLabels[i], _draftKind == i ? Gfx.BtnOn : Gfx.Btn)) _draftKind = i;
                Gfx.Icon(Gfx.Circle, new Vector2(button.x + 14f, button.center.y), 12f, MarkerKinds.Colors[i]);
            }

            if (GUI.Button(new Rect(box.x + 14f, box.yMax - 42f, 190f, 32f), "Share with team", Gfx.BtnOn) || enter)
            {
                _markers.Add(_draftPos, _draftName, _draftKind, MyName);
                _draftActive = false;
                GUIUtility.keyboardControl = 0;
                if (enter) e.Use();
            }
            if (GUI.Button(new Rect(box.xMax - 114f, box.yMax - 42f, 100f, 32f), "Cancel", Gfx.Btn))
            {
                _draftActive = false;
                GUIUtility.keyboardControl = 0;
            }
        }

        private void DrawSelectedPopup(Rect view)
        {
            switch (_selected)
            {
                case ObjectiveRef objective:
                    DrawObjectivePopup(view, objective);
                    break;
                case SharedMarker marker:
                    DrawMarkerPopup(view, marker);
                    break;
                case Waypoint waypoint:
                    DrawSimplePopup(view, waypoint.Position, waypoint.Label, "Only you see this", canRemove: true, out bool remove);
                    if (remove) RemoveWaypoint(waypoint);
                    break;
                case PlaceRef place:
                    DrawSimplePopup(view, place.Position, place.Name, place.Kind, canRemove: false, out _);
                    break;
            }
        }

        /// <summary>Name, distance, a Waypoint button (or Remove for a waypoint) and a close button.</summary>
        private void DrawSimplePopup(Rect view, Vector3 position, string title, string subtitle, bool canRemove, out bool remove)
        {
            remove = false;
            var box = _popupRect = PopupAt(view, position, 260f, 104f);
            GUI.Box(box, GUIContent.none, Gfx.Box);
            GUI.Label(new Rect(box.x + 14f, box.y + 10f, box.width - 28f, 26f), title, Gfx.Header);
            GUI.Label(new Rect(box.x + 14f, box.y + 36f, box.width - 100f, 20f), subtitle, Gfx.Small);
            GUI.Label(new Rect(box.xMax - 90f, box.y + 36f, 76f, 20f), Meters(Vector3.Distance(_me.Position, position)), Gfx.RightTiny);
            if (canRemove)
            {
                remove = GUI.Button(new Rect(box.x + 14f, box.yMax - 42f, 100f, 30f), "Remove", Gfx.Btn);
            }
            else if (GUI.Button(new Rect(box.x + 14f, box.yMax - 42f, 110f, 30f), "Waypoint", Gfx.Btn))
            {
                AddWaypoint(position);
            }
            if (GUI.Button(new Rect(box.xMax - 50f, box.yMax - 42f, 36f, 30f), "X", Gfx.Btn)) _selected = null;
        }

        private SharedMarker _markerSubtitleFor;
        private string _markerSubtitle;

        private void DrawMarkerPopup(Rect view, SharedMarker marker)
        {
            var box = _popupRect = PopupAt(view, marker.Position, 300f, 128f);
            GUI.Box(box, GUIContent.none, Gfx.Box);
            Gfx.Icon(Gfx.Pin, new Vector2(box.x + 24f, box.y + 24f), 22f, MarkerKinds.ColorOf(marker.kind));
            GUI.Label(new Rect(box.x + 42f, box.y + 10f, box.width - 56f, 26f), marker.name, Gfx.Header);
            if (!ReferenceEquals(_markerSubtitleFor, marker))
            {
                _markerSubtitleFor = marker;
                _markerSubtitle = MarkerKinds.NameOf(marker.kind) + " - by " + marker.ownerName;
            }
            GUI.Label(new Rect(box.x + 14f, box.y + 40f, box.width - 100f, 20f), _markerSubtitle, Gfx.Small);
            GUI.Label(new Rect(box.xMax - 90f, box.y + 40f, 76f, 20f), Meters(Vector3.Distance(_me.Position, marker.Position)), Gfx.RightTiny);

            float y = box.yMax - 44f;
            if (GUI.Button(new Rect(box.x + 14f, y, 110f, 30f), "Waypoint", Gfx.Btn)) AddWaypoint(marker.Position);
            if (_markers.IsMine(marker) && GUI.Button(new Rect(box.x + 132f, y, 100f, 30f), "Remove", Gfx.Btn))
            {
                RemoveMarker(marker);
                return;
            }
            if (GUI.Button(new Rect(box.xMax - 50f, y, 36f, 30f), "X", Gfx.Btn)) _selected = null;
        }

        // Measured once per selected objective
        private ObjectiveRef _measuredObjective;
        private float _objectiveTitleHeight, _objectiveTextHeight;
        private string _objectiveSubtitle;

        private void DrawObjectivePopup(Rect view, ObjectiveRef target)
        {
            const float width = 360f;
            if (!ReferenceEquals(_measuredObjective, target))
            {
                _measuredObjective = target;
                _objectiveTitleHeight = Gfx.HeaderWrap.CalcHeight(new GUIContent(target.Quest.name), width - 28f);
                _objectiveTextHeight = Gfx.Wrap.CalcHeight(new GUIContent(target.Objective.text), width - 28f);
                _objectiveSubtitle = target.Quest.trader + (target.Objective.done ? "  -  objective done" : "");
            }

            var box = _popupRect = PopupAt(view, target.Position, width, 96f + _objectiveTitleHeight + _objectiveTextHeight);
            GUI.Box(box, GUIContent.none, Gfx.Box);
            float y = box.y + 10f;
            GUI.Label(new Rect(box.x + 14f, y, width - 28f, _objectiveTitleHeight), target.Quest.name, Gfx.HeaderWrap);
            y += _objectiveTitleHeight;
            GUI.Label(new Rect(box.x + 14f, y, width - 28f, 20f), _objectiveSubtitle, Gfx.Small);
            y += 24f;
            GUI.Label(new Rect(box.x + 14f, y, width - 28f, _objectiveTextHeight), target.Objective.text, Gfx.Wrap);
            y += _objectiveTextHeight + 10f;

            if (GUI.Button(new Rect(box.x + 14f, y, 150f, 30f), "Show in task list", Gfx.Btn))
            {
                _tab = SideTab.Tasks;
                foreach (var quest in _quests.Quests) quest.Expanded = quest == target.Quest;
                _taskListVersion = -1;
                _scrollToQuest = target.Quest.id;
            }
            if (GUI.Button(new Rect(box.x + 170f, y, 110f, 30f), "Waypoint", Gfx.Btn)) AddWaypoint(target.Position);
            if (GUI.Button(new Rect(box.xMax - 50f, y, 36f, 30f), "X", Gfx.Btn))
            {
                _selected = null;
                _focusQuest = null;
            }
        }

        // ---------- side panel ----------

        private void DrawSidebar(Rect r)
        {
            if (Event.current.type == EventType.Repaint) GUI.Box(r, GUIContent.none, Gfx.Box);

            var tabs = new Rect(r.x + 10f, r.y + 10f, r.width - 20f, 34f);
            float tabWidth = (tabs.width - 6f) / 2f;
            UpdateTabTexts();
            if (GUI.Button(new Rect(tabs.x, tabs.y, tabWidth, tabs.height), _taskTabText, _tab == SideTab.Tasks ? Gfx.TabOn : Gfx.Tab))
            {
                _tab = SideTab.Tasks;
            }
            if (GUI.Button(new Rect(tabs.x + tabWidth + 6f, tabs.y, tabWidth, tabs.height), _markerTabText, _tab == SideTab.Markers ? Gfx.TabOn : Gfx.Tab))
            {
                _tab = SideTab.Markers;
            }

            var content = new Rect(r.x + 10f, tabs.yMax + 10f, r.width - 20f, r.yMax - tabs.yMax - 20f);
            if (_tab == SideTab.Tasks) DrawTaskList(content);
            else DrawMarkerList(content);
        }

        private void UpdateTabTexts()
        {
            int tasks = _quests.Quests.Count;
            if (tasks != _taskTabCount)
            {
                _taskTabCount = tasks;
                _taskTabText = "Tasks (" + tasks + ")";
            }
            int markers = _markers.Visible.Count + _waypoints.Count;
            if (markers != _markerTabCount)
            {
                _markerTabCount = markers;
                _markerTabText = "Markers (" + markers + ")";
            }
        }

        private void DrawTaskList(Rect r)
        {
            if (!_quests.Loaded)
            {
                GUI.Label(r, _quests.Error != null ? "Could not load tasks:\n" + _quests.Error : "Loading tasks...", Gfx.Wrap);
                return;
            }

            float width = r.width - 18f;
            RebuildTaskRowsIfChanged(width);
            if (_taskRows.Count == 0)
            {
                GUI.Label(r, "No started tasks for this map.", Gfx.Wrap);
                return;
            }

            if (_scrollToQuest != null)
            {
                float offset = 0f;
                foreach (var row in _taskRows)
                {
                    if (row.Quest != null && row.Quest.id == _scrollToQuest) break;
                    offset += row.Height;
                }
                _taskScroll.y = offset;
                _scrollToQuest = null;
            }

            _taskScroll = GUI.BeginScrollView(r, _taskScroll, new Rect(0f, 0f, width, _taskListHeight), false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
            float y = 0f;
            foreach (var row in _taskRows)
            {
                // Only rows inside the visible part of the list are drawn.
                if (y + row.Height >= _taskScroll.y && y <= _taskScroll.y + r.height)
                {
                    if (row.Header)
                    {
                        GUI.Label(new Rect(0f, y + (row.Height - 24f), width, 24f), row.HeaderText, Gfx.Small);
                        if (row.MapTasks && CompassOn && AnyCompassPick()
                            && GUI.Button(new Rect(width - 170f, y + (row.Height - 24f), 166f, 22f), "Show all on compass", Gfx.Btn))
                        {
                            CompassPicks.Clear(MapQuestIds());
                        }
                    }
                    else DrawTaskRow(row, y, width);
                }
                y += row.Height;
            }
            GUI.EndScrollView();
        }

        /// <summary>Measures the task list again only when tasks, progress, expanded rows or the panel width changed.</summary>
        private void RebuildTaskRowsIfChanged(float width)
        {
            bool anyMap = Settings.ShowAnyMapTasks.Value;
            if (_taskListVersion == _quests.Version && Mathf.Approximately(_taskListWidth, width) && _taskListAnyMap == anyMap) return;
            _taskListVersion = _quests.Version;
            _taskListWidth = width;
            _taskListAnyMap = anyMap;

            _taskRows.Clear();
            AddTaskSection("On " + _locationName, width, mapTasks: true, topGap: 0f);
            if (anyMap) AddTaskSection("Any location", width, mapTasks: false, topGap: 8f);

            _taskListHeight = 0f;
            foreach (var row in _taskRows) _taskListHeight += row.Height;
        }

        private void AddTaskSection(string title, float width, bool mapTasks, float topGap)
        {
            bool first = true;
            foreach (var quest in _quests.Quests)
            {
                if (quest.anyMap == mapTasks) continue;
                if (first)
                {
                    _taskRows.Add(new TaskRow { Header = true, HeaderText = title, MapTasks = mapTasks, Height = 28f + (_taskRows.Count > 0 ? topGap : 0f) });
                    first = false;
                }
                _taskRows.Add(MeasureTask(quest, width));
            }
        }

        private static TaskRow MeasureTask(QuestInfo quest, float width)
        {
            int done = quest.DoneCount, total = quest.objectives.Count;
            var row = new TaskRow
            {
                Quest = quest,
                Count = done + "/" + total,
                AllDone = total > 0 && done == total,
                Height = 56f,
            };
            if (!quest.Expanded) return row;

            if (!string.IsNullOrEmpty(quest.description))
            {
                row.Description = quest.description.Length <= 700 ? quest.description : quest.description.Substring(0, 700) + "...";
                row.DescriptionHeight = Gfx.DescWrap.CalcHeight(new GUIContent(row.Description), width - 16f);
                row.Height += row.DescriptionHeight + 10f;
            }
            row.ObjectiveHeights = new float[total];
            for (int i = 0; i < total; i++)
            {
                row.ObjectiveHeights[i] = Mathf.Max(24f, Gfx.Wrap.CalcHeight(new GUIContent(quest.objectives[i].text), width - 90f));
                row.Height += row.ObjectiveHeights[i] + 6f;
            }
            row.Height += 10f;
            return row;
        }

        private void DrawTaskRow(TaskRow row, float y, float width)
        {
            var quest = row.Quest;
            if (Event.current.type == EventType.Repaint)
            {
                Gfx.Rect(new Rect(0f, y, width, row.Height - 6f), _focusQuest == quest.id ? Gfx.RowFocused : Gfx.Row);
            }
            // Picks this task for the compass; drawn before the row's own button so it gets the click.
            bool compassButton = CompassOn && !quest.anyMap && Settings.CompassTasks.Value;
            if (compassButton)
            {
                bool picked = CompassPicks.Has(quest.id);
                if (GUI.Button(new Rect(width - 160f, y + 13f, 84f, 24f), picked ? "On compass" : "Compass", picked ? Gfx.BtnOn : Gfx.Btn))
                {
                    CompassPicks.Toggle(quest.id);
                }
            }
            if (GUI.Button(new Rect(0f, y, width, 50f), GUIContent.none, GUIStyle.none))
            {
                quest.Expanded = !quest.Expanded;
                _focusQuest = quest.Expanded ? quest.id : null;
                _taskListVersion = -1;
            }
            Gfx.Icon(Gfx.Diamond, new Vector2(16f, y + 25f), 14f, row.AllDone ? Gfx.TaskDone : Gfx.TaskColor);
            float textWidth = compassButton ? width - 196f : width - 100f;
            GUI.Label(new Rect(32f, y + 4f, textWidth, 24f), quest.name, Gfx.Header);
            GUI.Label(new Rect(32f, y + 26f, textWidth, 20f), quest.trader, Gfx.Small);
            GUI.Label(new Rect(width - 70f, y + 4f, 62f, 24f), row.Count, row.AllDone ? Gfx.CountDone : Gfx.Count);
            GUI.Label(new Rect(width - 70f, y + 26f, 62f, 20f), quest.Expanded ? "less" : "more", Gfx.RightTiny);
            if (!quest.Expanded || row.ObjectiveHeights == null) return;

            float top = y + 56f;
            if (row.Description != null)
            {
                GUI.Label(new Rect(8f, top, width - 16f, row.DescriptionHeight), row.Description, Gfx.DescWrap);
                top += row.DescriptionHeight + 10f;
            }
            for (int i = 0; i < quest.objectives.Count && i < row.ObjectiveHeights.Length; i++)
            {
                var objective = quest.objectives[i];
                float height = row.ObjectiveHeights[i];
                Gfx.Icon(objective.done ? Gfx.Circle : Gfx.Ring, new Vector2(16f, top + 12f), 13f, objective.done ? Gfx.TaskDone : Gfx.Text);
                GUI.Label(new Rect(30f, top, width - 90f, height), objective.text, objective.done ? Gfx.ObjDoneWrap : Gfx.ObjWrap);
                if (objective.Positions.Count > 0 && GUI.Button(new Rect(width - 56f, top, 50f, 24f), "Map", Gfx.Btn))
                {
                    var position = objective.Positions[0];
                    Focus(position, new ObjectiveRef { Quest = quest, Objective = objective, Position = position });
                    _focusQuest = quest.id;
                }
                top += height + 6f;
            }
        }

        private void DrawMarkerList(Rect r)
        {
            var shared = _markers.Visible;
            float width = r.width - 18f;
            float height = 30f + Mathf.Max(1, shared.Count) * RowHeight + 50f + Mathf.Max(1, _waypoints.Count) * RowHeight + 50f;
            _markerScroll = GUI.BeginScrollView(r, _markerScroll, new Rect(0f, 0f, width, height), false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
            float y = 0f;

            GUI.Label(new Rect(0f, y, width, 24f), "Team markers (everyone sees these)", Gfx.Small);
            y += 30f;
            if (shared.Count == 0)
            {
                GUI.Label(new Rect(0f, y, width, RowHeight), "None yet. Right-click the map, or use \"Team marker\".", Gfx.Small);
                y += RowHeight;
            }
            // After a removal the list has changed, so the rest of it waits for the next event.
            for (int i = 0; i < shared.Count; i++)
            {
                var marker = shared[i];
                bool mine = _markers.IsMine(marker);
                var action = MarkerRow(y, width, Gfx.Pin, MarkerKinds.ColorOf(marker.kind), marker.name, marker.ownerName, marker.Position, mine);
                if (action == RowAction.Show) Focus(marker.Position, marker);
                if (action == RowAction.Delete)
                {
                    RemoveMarker(marker);
                    break;
                }
                y += RowHeight;
            }

            y += 20f;
            GUI.Label(new Rect(0f, y, width - 120f, 24f), "My waypoints (only you)", Gfx.Small);
            if (_waypoints.Count > 0 && GUI.Button(new Rect(width - 100f, y, 100f, 24f), "Clear all", Gfx.Btn)) ClearWaypoints();
            y += 30f;
            if (_waypoints.Count == 0)
            {
                GUI.Label(new Rect(0f, y, width, RowHeight), "None. Right-click the map, or use \"Waypoint\".", Gfx.Small);
            }
            for (int i = 0; i < _waypoints.Count; i++)
            {
                var waypoint = _waypoints[i];
                var action = MarkerRow(y, width, Gfx.Ring, Gfx.WaypointColor, waypoint.Label, null, waypoint.Position, true);
                if (action == RowAction.Show) Focus(waypoint.Position, waypoint);
                if (action == RowAction.Delete)
                {
                    RemoveWaypoint(waypoint);
                    break;
                }
                y += RowHeight;
            }
            GUI.EndScrollView();
        }

        private enum RowAction
        {
            None,
            Show,
            Delete,
        }

        private RowAction MarkerRow(float y, float width, Texture2D icon, Color color, string title, string owner, Vector3 position, bool deletable)
        {
            if (Event.current.type == EventType.Repaint)
            {
                Gfx.Rect(new Rect(0f, y, width, RowHeight - 4f), Gfx.Row);
                Gfx.Icon(icon, new Vector2(16f, y + 20f), 20f, color);
            }
            GUI.Label(new Rect(32f, y + 1f, width - 150f, 22f), title, Gfx.Label);
            float textX = 32f;
            if (owner != null)
            {
                GUI.Label(new Rect(textX, y + 20f, 110f, 18f), owner, Gfx.Tiny);
                textX += 114f;
            }
            GUI.Label(new Rect(textX, y + 20f, 80f, 18f), Meters(Vector3.Distance(_me.Position, position)), Gfx.Tiny);

            var action = RowAction.None;
            if (GUI.Button(new Rect(width - (deletable ? 104f : 54f), y + 7f, 48f, 26f), "Map", Gfx.Btn)) action = RowAction.Show;
            if (deletable && GUI.Button(new Rect(width - 52f, y + 7f, 48f, 26f), "Del", Gfx.Btn)) action = RowAction.Delete;
            return action;
        }
    }
}
