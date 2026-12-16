using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Lumina.Excel.Sheets;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Numerics;
using visland.Helpers;
using visland.IPC;
using static visland.Gathering.GatherRouteDB;

namespace visland.Gathering;

public class GatherWindow : Window {
    private readonly UITree _tree = new();
    private readonly List<System.Action> _postDraw = [];

    public GatherRouteDB RouteDB = null!;
    public GatherRouteExec Exec => Service.RouteExec;
    public GatherDebug _debug = null!;

    private int selectedRouteIndex = -1;
    private static bool loop;

    private Vector4 greenColor = new Vector4(0x5C, 0xB8, 0x5C, 0xFF) / 0xFF;
    private Vector4 redColor = new Vector4(0xD9, 0x53, 0x4F, 0xFF) / 0xFF;

    private string searchString = string.Empty;
    private readonly List<Route> _filteredRoutes = [];
    private bool _searchChanged;
    private readonly HashSet<string> _openGroups = [];
    private HashSet<string> _preSearchOpenGroups = [];
    private List<Route> VisibleRoutes => searchString.Length > 0 ? _filteredRoutes : RouteDB.Routes;
    private FontAwesomeIcon PlayIcon => Exec.CurrentRoute != null && !Exec.Paused ? FontAwesomeIcon.Pause : FontAwesomeIcon.Play;
    private string PlayTooltip => Exec.CurrentRoute == null ? "Start Route" : Exec.Paused ? "Resume Route" : "Pause Route";

    public GatherWindow() : base("采集自动化", ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse) {
        Size = new Vector2(800, 800);
        SizeCondition = ImGuiCond.FirstUseEver;
        RouteDB = Service.Config.Get<GatherRouteDB>();

        _debug = new(Exec);
    }

    public override void Draw() {
        using var tabs = ImRaii.TabBar("Tabs");
        if (tabs) {
            using (var tab = ImRaii.TabItem("开拓向导"))
                if (tab)
                    IslandGuide.Instance.Draw();
            using (var tab = ImRaii.TabItem("路线"))
                if (tab) {
                    DrawExecution();
                    ImGui.Separator();
                    ImGui.Spacing();

                    var cra = ImGui.GetContentRegionAvail();
                    var sidebar = cra with { X = cra.X * 0.40f };
                    var editor = cra with { X = cra.X * 0.60f };

                    DrawSidebar(sidebar);
                    ImGui.SameLine();
                    DrawEditor(editor);

                    foreach (var a in _postDraw)
                        a();
                    _postDraw.Clear();
                }
            using (var tab = ImRaii.TabItem("日志"))
                if (tab)
                    ImGui.TextUnformatted("插件日志可通过 /xllog 或卫月日志窗口查看。");
            using (var tab = ImRaii.TabItem("调试"))
                if (tab)
                    _debug.Draw();
        }
    }

    private void DrawExecution() {
        ImGui.Text("状态：");
        ImGui.SameLine();

        if (Exec.CurrentRoute != null)
            Utils.FlashText($"{(Exec.Paused ? "PAUSED" : Exec.Waiting ? "WAITING" : "RUNNING")}", new Vector4(1.0f, 1.0f, 1.0f, 1.0f), Exec.Paused ? new Vector4(1.0f, 0.0f, 0.0f, 1.0f) : new Vector4(0.0f, 1.0f, 0.0f, 1.0f), 2);
        ImGui.SameLine();

        if (Exec.CurrentRoute == null || Exec.CurrentWaypoint >= Exec.CurrentRoute.Waypoints.Count) {
            ImGui.Text("路线未运行");
            return;
        }

        if (Exec.CurrentRoute != null) // Finish() call could've reset it
        {
            ImGui.SameLine();
            ImGui.Text($"{Exec.CurrentRoute.Name}: Step #{Exec.CurrentWaypoint + 1} {Exec.CurrentRoute.Waypoints[Exec.CurrentWaypoint].Position}");

            if (Exec.Waiting) {
                ImGui.SameLine();
                ImGui.Text($"waiting {Exec.WaitUntil - Environment.TickCount64}ms");
            }
        }

        ImGui.SameLine();
        ImGui.Text($"状态：{Exec.CurrentState}");
    }

    private unsafe void DrawSidebar(Vector2 size) {
        using (ImRaii.Child("Sidebar", size, false)) {
            if (ImGuiComponents.IconButton(FontAwesomeIcon.Plus)) {
                RouteDB.Routes.Add(new() { Name = "Unnamed Route" });
                RouteDB.NotifyModified();
            }

            if (ImGui.IsItemHovered()) ImGui.SetTooltip("新建路线");
            ImGui.SameLine();

            if (ImGuiComponents.IconButton(FontAwesomeIcon.FileImport))
                TryImport(RouteDB);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("从剪贴板导入路线");

            ImGui.SameLine();
            if (ImGuiComponents.IconButton(FontAwesomeIcon.Cog))
                ImGui.OpenPopup("高级选项");
            DrawRouteSettingsPopup();

            ImGui.SameLine();
            RapidImport();

            ImGui.TextV("搜索：");
            ImGui.SameLine();
            ImGui.SetNextItemWidth(-1);
            var wasSearching = searchString.Length > 0;
            if (ImGui.InputText("###RouteSearch", ref searchString, 500)) {
                if (!wasSearching) // restored when the search is cleared
                    _preSearchOpenGroups = [.. _openGroups];
                _searchChanged = true;
                RefreshFilteredRoutes();
            }

            ImGui.Separator();

            using (ImRaii.Child("routes")) {
                var searching = searchString.Length > 0;
                var matchCounts = VisibleRoutes.GroupBy(r => r.Group).ToDictionary(g => g.Key, g => g.Count());
                if (!searching)
                    _openGroups.Clear();

                var groups = GetGroups(RouteDB, true);
                foreach (var group in groups) {
                    var matches = matchCounts.GetValueOrDefault(group);
                    if (_searchChanged) // open groups with hits, or restore the pre-search layout
                        ImGui.SetNextItemOpen(searching ? matches > 0 : _preSearchOpenGroups.Contains(group), ImGuiCond.Always);
                    var groupLabel = searching ? $"{group} ({matches})" : group;
                    var groupColor = searching && matches == 0 ? ImGui.GetColorU32(ImGuiCol.TextDisabled) : 0xffffffff;
                    foreach (var _ in _tree.Node($"{groupLabel}###{groups.IndexOf(group)}", color: groupColor, contextMenu: () => ContextMenuGroup(group))) {
                        if (!searching)
                            _openGroups.Add(group);
                        for (var i = 0; i < VisibleRoutes.Count; i++) {
                            var route = VisibleRoutes[i];
                            var routeGroup = string.IsNullOrEmpty(route.Group) ? "None" : route.Group;
                            if (routeGroup == group) {
                                var routeLabel = $"{route.Name} ({route.Waypoints.Count} steps)";
                                if (searching) { // label drawn by hand so the match can be colored
                                    var textPos = ImGui.GetCursorScreenPos();
                                    if (ImGui.Selectable($"###{i}", i == selectedRouteIndex, ImGuiSelectableFlags.None, new Vector2(0, ImGui.GetTextLineHeight())))
                                        selectedRouteIndex = i;
                                    DrawHighlightedLabel(textPos, routeLabel, route.Name.Length);
                                }
                                else if (ImGui.Selectable($"{routeLabel}###{i}", i == selectedRouteIndex))
                                    selectedRouteIndex = i;
                                //if (ImRaii.ContextPopup($"{route.Name}{i}"))
                                //{
                                //    selectedRouteIndex = i;
                                //    ContextMenuRoute(routeSource[i]);
                                //}
                            }
                        }
                    }
                }
                _searchChanged = false;
            }
        }
    }

    private void RefreshFilteredRoutes() {
        _filteredRoutes.Clear();
        if (searchString.Length == 0)
            return;

        _filteredRoutes.AddRange(RouteDB.Routes.Where(route => route.Name.Contains(searchString, StringComparison.CurrentCultureIgnoreCase) || route.Group.Contains(searchString, StringComparison.CurrentCultureIgnoreCase)));
    }

    // only the first searchableLength chars get matched, so the "(x steps)" suffix never lights up
    private void DrawHighlightedLabel(Vector2 pos, string label, int searchableLength) {
        var drawList = ImGui.GetWindowDrawList();
        var textColor = ImGui.GetColorU32(ImGuiCol.Text);
        var matchColor = ImGui.GetColorU32(ImGuiColors.ParsedGold);
        var underlineY = pos.Y + ImGui.GetTextLineHeight();

        void Segment(string text, bool match) {
            if (text.Length == 0) return;
            var width = ImGui.CalcTextSize(text).X;
            drawList.AddText(pos, match ? matchColor : textColor, text);
            if (match)
                drawList.AddLine(new Vector2(pos.X, underlineY), new Vector2(pos.X + width, underlineY), matchColor);
            pos.X += width;
        }

        var cursor = 0;
        var searchable = label[..searchableLength];
        for (var idx = searchable.IndexOf(searchString, StringComparison.OrdinalIgnoreCase); idx >= 0; idx = searchable.IndexOf(searchString, cursor, StringComparison.OrdinalIgnoreCase)) {
            Segment(label[cursor..idx], false);
            Segment(label.Substring(idx, searchString.Length), true);
            cursor = idx + searchString.Length;
        }
        Segment(label[cursor..], false);
    }

    internal static bool RapidImportEnabled = false;
    private void RapidImport() {
        if (ImGui.Checkbox("开启快速导入", ref RapidImportEnabled))
            ImGui.SetClipboardText("");

        ImGuiComponents.HelpMarker("复制预设即可批量导入。Visland 会读取剪贴板并尝试导入你复制的内容。开启时会清空剪贴板。");
        if (RapidImportEnabled) {
            try {
                var text = ImGui.GetClipboardText();
                if (text != "") {
                    TryImport(RouteDB);
                    ImGui.SetClipboardText("");
                }
            }
            catch (Exception e) {
                Service.Log.Error(e, "Rapid import failed");
            }
        }
    }

    private void DrawRouteSettingsPopup() {
        using var popup = ImRaii.Popup("高级选项");
        if (popup.Success) {
            Utils.DrawSection("全局路线编辑选项", ImGuiColors.ParsedGold);
            if (ImGui.SliderFloat("默认路径点半径", ref RouteDB.DefaultWaypointRadius, 0, 100))
                RouteDB.NotifyModified();
            if (ImGui.SliderFloat("默认交互半径", ref RouteDB.DefaultInteractionRadius, 0, 100))
                RouteDB.NotifyModified();

            Utils.DrawSection("全局路线运行选项", ImGuiColors.ParsedGold);

            if (ImGui.Checkbox("自动开启无人岛采集模式", ref RouteDB.GatherModeOnStart))
                RouteDB.NotifyModified();
            ImGuiComponents.HelpMarker("在无人岛开始跑路线时，自动开启“采集模式”。");

            if (ImGui.Checkbox("始终使用 vnavmesh 寻路 (Always pathfind with vnavmesh)", ref RouteDB.ForceNavmesh))
                RouteDB.NotifyModified();
            ImGuiComponents.HelpMarker("所有路线（包括旧路线/导入路线）在点与点之间都用 vnavmesh 自动寻路绕开障碍。未加载 vnavmesh 时自动退回直线移动。");

            if (ImGui.Button("导入全部无人岛路线（60 条）")) {
                var added = RouteDB.ImportBundledIslandRoutes();
                Service.ChatGui.Print($"已导入 {added} 条无人岛路线（已存在的同名路线会跳过）。", "visland");
            }
            ImGuiComponents.HelpMarker("来自 Visland 官方 wiki 的中文和英文无人岛采集路线。首次加载插件时已自动导入一次，删掉后可用此按钮重新导入。");

            using (ImRaii.Disabled()) {
                if (ImGui.Checkbox("出错时停止路线", ref RouteDB.DisableOnErrors))
                    RouteDB.NotifyModified();
            }
            ImGuiComponents.HelpMarker("背包满导致无法采集时停止路线。");

            if (ImGui.Checkbox("跨地图自动传送", ref RouteDB.TeleportBetweenZones))
                RouteDB.NotifyModified();

            Utils.WorkInProgressIcon();
            ImGui.SameLine();
            if (ImGui.Checkbox("自动采集", ref RouteDB.AutoGather))
                RouteDB.NotifyModified();
            ImGuiComponents.HelpMarker("仅适用于非无人岛路线。会自动采集“目标物品”中设置的物品，并使用最合适的采集技能。");

            Utils.DrawSection("全局路线附加功能", ImGuiColors.ParsedGold);

            if (ImGui.Checkbox("跑路线时精制魔晶石", ref RouteDB.ExtractMateria))
                RouteDB.NotifyModified();
            if (ImGui.Checkbox("跑路线时修理装备", ref RouteDB.RepairGear))
                RouteDB.NotifyModified();
            if (ImGui.SliderFloat("修理耐久阈值（%）", ref RouteDB.RepairPercent, 0, 100))
                RouteDB.NotifyModified();
            if (ImGui.Checkbox("跑路线时精选收藏品", ref RouteDB.PurifyCollectables))
                RouteDB.NotifyModified();
            ImGuiComponents.HelpMarker($"也称为 {Addon.GetRow(2160)!.Value.Text}");
            if (ImGui.Checkbox("跑路线时检查 AutoRetainer", ref RouteDB.AutoRetainerIntegration))
                RouteDB.NotifyModified();
            ImGuiComponents.HelpMarker($"任意已启用角色的雇员或潜水艇返回时开启多角色模式。需要在 AutoRetainer 中把当前角色设为首选角色，并开启传送到部队房屋。");
            if (UICombo.ExcelSheetCombo("##Foods", out Item i, _ => $"[{RouteDB.GlobalFood}] {Item.GetRow((uint)RouteDB.GlobalFood)?.Name}", x => $"[{x.RowId}] {x.Name}", x => x.ItemUICategory.RowId == 46)) {
                RouteDB.GlobalFood = (int)i.RowId;
                RouteDB.NotifyModified();
            }
            if (RouteDB.GlobalFood != 0) {
                ImGui.SameLine();
                if (ImGui.IconButton(FontAwesomeIcon.Undo, "ClearGlobalFood")) {
                    RouteDB.GlobalFood = 0;
                    RouteDB.NotifyModified();
                }
            }
            ImGuiComponents.HelpMarker("此处设置的食物适用于所有路线，除非路线本身另有设置。");
        }
    }

    private void DrawEditor(Vector2 size) {
        if (selectedRouteIndex == -1) return;

        var routeSource = VisibleRoutes;
        if (routeSource.Count == 0) return;
        var route = selectedRouteIndex >= routeSource.Count ? routeSource.Last() : routeSource[selectedRouteIndex];

        using (ImRaii.Child("编辑器", size)) {
            if (ImGuiComponents.IconButton(PlayIcon)) {
                if (Exec.CurrentRoute != null)
                    Exec.Paused = !Exec.Paused;
                if (Exec.CurrentRoute == null && route.Waypoints.Count > 0)
                    Exec.Start(route, 0, true, loop, route.Waypoints[0].Pathfind);
            }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(PlayTooltip);
            ImGui.SameLine();

            ImGui.PushStyleColor(ImGuiCol.Button, loop ? greenColor : redColor);
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, loop ? greenColor : redColor);
            if (ImGuiComponents.IconButton(FontAwesomeIcon.SyncAlt))
                loop ^= true;
            ImGui.PopStyleColor(2);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("循环路线");
            ImGui.SameLine();

            if (Exec.CurrentRoute != null) {
                if (ImGuiComponents.IconButton(FontAwesomeIcon.Stop))
                    Exec.Finish();
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("停止路线");
                ImGui.SameLine();
            }

            var canDelete = !ImGui.GetIO().KeyCtrl;
            using (ImRaii.Disabled(canDelete)) {
                if (ImGuiComponents.IconButton(FontAwesomeIcon.Trash)) {
                    if (Exec.CurrentRoute == route)
                        Exec.Finish();
                    RouteDB.Routes.Remove(route);
                    RefreshFilteredRoutes();
                    selectedRouteIndex = Math.Min(selectedRouteIndex, VisibleRoutes.Count - 1);
                    RouteDB.NotifyModified();
                }
            }
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip("删除路线（按住 Ctrl）");
            ImGui.SameLine();

            if (ImGuiComponents.IconButton(FontAwesomeIcon.FileExport)) {
                ImGui.SetClipboardText(JsonConvert.SerializeObject(route));
            }
            if (ImGui.IsItemHovered()) {
                ImGui.SetTooltip("导出路线（\uE052 Base64）");
                if (ImGui.IsMouseClicked(ImGuiMouseButton.Right))
                    ImGui.SetClipboardText(Utils.ToCompressedBase64(route));
            }

            ImGui.SameLine();
            if (ImGuiComponents.IconButton(FontAwesomeIcon.EllipsisH))
                ImGui.OpenPopup("##MassEditing");
            DrawMassEditContextMenu(route);

            var name = route.Name;
            var group = route.Group;
            var movementType = Service.Condition[ConditionFlag.InFlight] ? Movement.MountFly : Service.Condition[ConditionFlag.Mounted] ? Movement.MountNoFly : Movement.Normal;
            ImGui.TextV("名称：");
            ImGui.SameLine();
            if (ImGui.InputText("##name", ref name, 256)) {
                route.Name = name;
                RouteDB.NotifyModified();
            }
            ImGui.SameLine();
            if (ImGuiComponents.IconButton(FontAwesomeIcon.Plus)) {
                Exec.Finish();
                var player = Service.ObjectTable.LocalPlayer;
                if (player != null) {
                    route.Waypoints.Add(new() { Position = player.Position, Radius = RouteDB.DefaultWaypointRadius, ZoneID = Service.ClientState.TerritoryType, Movement = movementType });
                    RouteDB.NotifyModified();
                }
            }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("添加路径点：当前位置");
            ImGui.SameLine();
            if (ImGuiComponents.IconButton(FontAwesomeIcon.UserPlus)) {
                var target = Service.TargetManager.Target;
                if (target != null) {
                    route.Waypoints.Add(new() { Position = target.Position, Radius = RouteDB.DefaultInteractionRadius, ZoneID = Service.ClientState.TerritoryType, Movement = movementType, InteractWithOID = target.BaseId, InteractWithName = target.Name.ToString().ToLower() });
                    RouteDB.NotifyModified();
                    Exec.Start(route, route.Waypoints.Count - 1, false, false);
                }
            }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("添加路径点：与目标交互");

            ImGui.TextV("分组：");
            ImGui.SameLine();
            if (ImGui.InputText("##group", ref group, 256)) {
                route.Group = group;
                RouteDB.NotifyModified();
            }

            if (RouteDB.AutoGather) {
                ImGui.TextV("目标物品：");
                ImGui.SameLine();
                if (UICombo.ExcelSheetCombo("##Gatherables", out GatheringItem gatherable, _ => $"[{route.TargetGatherItem}] {Item.GetRow((uint)route.TargetGatherItem)?.Name.ToString()}", x => $"[{x.RowId}] {Item.GetRow(x.Item.RowId)?.Name.ToString()}", x => x.Item.RowId != 0)) {
                    route.TargetGatherItem = (int)gatherable.Item.RowId;
                    RouteDB.NotifyModified();
                }
                if (route.TargetGatherItem != 0) {
                    ImGui.SameLine();
                    if (ImGui.IconButton(FontAwesomeIcon.Undo, "ClearItemTarget")) {
                        route.TargetGatherItem = 0;
                        RouteDB.NotifyModified();
                    }
                }
            }

            using (ImRaii.Child("waypoints")) {
                for (var i = 0; i < route.Waypoints.Count; ++i) {
                    var wp = route.Waypoints[i];
                    foreach (var wn in _tree.Node($"#{i + 1}: [x: {wp.Position.X:f0}, y: {wp.Position.Y:f0}, z: {wp.Position.Z:f0}] ({wp.Movement}) {(wp.InteractWithOID != 0 ? $" @ {wp.InteractWithName} ({wp.InteractWithOID:X})" : "")}###{i}", color: wp.IsPhantom ? ImGuiColors.HealerGreen.ToHex() : 0xffffffff, contextMenu: () => ContextMenuWaypoint(route, i)))
                        DrawWaypoint(wp);
                }
            }
        }
    }

    private bool pathfind;
    private uint zoneID;
    private float radius;
    private InteractionType interaction;
    private void DrawMassEditContextMenu(Route route) {
        using var popup = ImRaii.Popup("##MassEditing");
        if (!popup) return;

        Utils.DrawSection("路线设置", ImGuiColors.ParsedGold);
        if (UICombo.ExcelSheetCombo("##Foods", out Item i, _ => $"[{route.Food}] {Item.GetRow((uint)route.Food)?.Name}", x => $"[{x.RowId}] {x.Name}", x => x.ItemUICategory.RowId == 46)) {
            route.Food = (int)i.RowId;
            RouteDB.NotifyModified();
        }
        if (RouteDB.GlobalFood != 0) {
            ImGui.SameLine();
            if (ImGui.IconButton(FontAwesomeIcon.Undo, "ClearLocalFood")) {
                route.Food = 0;
                RouteDB.NotifyModified();
            }
        }
        ImGuiComponents.HelpMarker("此处设置的食物只适用于本路线，并覆盖全局食物设置。");

        Utils.DrawSection("批量编辑", ImGuiColors.ParsedGold);
        ImGui.Checkbox("寻路", ref pathfind);
        ImGui.SameLine();
        if (ImGui.Button("全部应用###Pathfind")) {
            route?.Waypoints.ForEach(x => x.Pathfind = pathfind);
            RouteDB.NotifyModified();
        }

        ImGui.InputUInt("地图", ref zoneID);
        ImGui.SameLine();
        if (ImGui.Button("全部应用###Zone")) {
            route?.Waypoints.ForEach(x => x.ZoneID = zoneID);
            RouteDB.NotifyModified();
        }

        ImGui.InputFloat("半径", ref radius);
        ImGui.SameLine();
        if (ImGui.Button("全部应用###Radius")) {
            route?.Waypoints.ForEach(x => x.Radius = radius);
            RouteDB.NotifyModified();
        }

        UICombo.Enum("交互类型", ref interaction);
        ImGui.SameLine();
        if (ImGui.Button("全部应用###Interaction")) {
            route?.Waypoints.ForEach(x => x.Interaction = interaction);
            RouteDB.NotifyModified();
        }
    }

    private void DrawWaypoint(Waypoint wp) {
        if (ImGui.IconButton(FontAwesomeIcon.MapMarker) && Player.Available) {
            wp.Position = Player.Position;
            wp.ZoneID = Service.ClientState.TerritoryType;
            RouteDB.NotifyModified();
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("位置设为当前");
        ImGui.SameLine();
        if (ImGui.InputFloat3("位置", ref wp.Position))
            RouteDB.NotifyModified();

        if (ImGui.InputUInt("地图 ID", ref wp.ZoneID))
            RouteDB.NotifyModified();

        if (ImGui.InputFloat("半径（米）", ref wp.Radius))
            RouteDB.NotifyModified();

        if (UICombo.Enum("移动方式", ref wp.Movement))
            RouteDB.NotifyModified();

        ImGui.SameLine();
        using (var noNav = ImRaii.Disabled(!Service.Navmesh.IsEnabled)) {
            if (ImGui.Checkbox("寻路？", ref wp.Pathfind))
                RouteDB.NotifyModified();
        }
        if (!Service.Navmesh.IsEnabled)
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip($"此功能需要安装 {NavmeshIPC.Name} to be installed.");

        if (ImGuiComponents.IconButton(FontAwesomeIcon.UserPlus)) {
            if (wp.InteractWithOID == default) {
                var target = Service.TargetManager.Target;
                if (target != null) {
                    wp.Position = target.Position;
                    wp.Radius = RouteDB.DefaultInteractionRadius;
                    wp.InteractWithName = target.Name.ToString().ToLower();
                    wp.InteractWithOID = target.BaseId;
                    RouteDB.NotifyModified();
                }
            }
            else
                wp.InteractWithOID = default;
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("为路径点添加/移除目标");
        ImGui.SameLine();
        if (ImGui.IconButton(FontAwesomeIcon.CommentDots)) {
            wp.showInteractions ^= true;
            RouteDB.NotifyModified();
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("切换交互设置");
        ImGui.SameLine();
        if (ImGui.IconButton(FontAwesomeIcon.Clock)) {
            wp.showWaits ^= true;
            RouteDB.NotifyModified();
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("切换等待设置");

        if (wp.showInteractions) {
            if (UICombo.Enum("交互类型", ref wp.Interaction))
                RouteDB.NotifyModified();
            switch (wp.Interaction) {
                case InteractionType.None: break;
                case InteractionType.Standard: break;
                case InteractionType.StartRoute:
                    if (UICombo.String("路线名称", [.. RouteDB.Routes.Select(r => r.Name)], ref wp.RouteName))
                        RouteDB.NotifyModified();
                    break;
                case InteractionType.NodeScan:
                    ImGui.SameLine();
                    Utils.WorkInProgressIcon();
                    ImGuiComponents.HelpMarker("采集点扫描会先查找附近可交互的采集点，找不到时使用采集职业的探索技能并导航过去。它会生成临时路径点并前往，临时路径点不会保存到路线中。");
                    ImGui.TextUnformatted("此功能目前对陆地采集点支持不佳。");
                    break;
            }
        }

        if (wp.showWaits) {
            if (ImGui.InputFloat2("艾欧泽亚时间等待", ref wp.WaitTimeET))
                RouteDB.NotifyModified();
            if (ImGui.SliderInt("等待（毫秒）", ref wp.WaitTimeMs, 0, 60000))
                RouteDB.NotifyModified();
            if (UICombo.Enum("等待条件", ref wp.WaitForCondition))
                RouteDB.NotifyModified();
        }
    }

    private void ContextMenuGroup(string group) {
        var old = group;
        ImGui.TextV("名称：");
        ImGui.SameLine();
        if (ImGui.InputText("##groupname", ref group, 256)) {
            RouteDB.Routes.Where(r => r.Group == old).ToList().ForEach(r => r.Group = group);
            RouteDB.NotifyModified();
        }
    }

    private void ContextMenuWaypoint(Route r, int i) {
        if (ImGui.MenuItem("只执行这一步"))
            Exec.Start(r, i, false, false, r.Waypoints[i].Pathfind);

        if (ImGui.MenuItem("从此步开始执行一次路线"))
            Exec.Start(r, i, true, false, r.Waypoints[i].Pathfind);

        if (ImGui.MenuItem("从此步开始执行并循环"))
            Exec.Start(r, i, true, true, r.Waypoints[i].Pathfind);

        var movementType = Service.Condition[ConditionFlag.InFlight] ? Movement.MountFly : Service.Condition[ConditionFlag.Mounted] ? Movement.MountNoFly : Movement.Normal;
        var target = Service.TargetManager.Target;

        if (ImGui.MenuItem($"切换为{(r.Waypoints[i].InteractWithOID != default ? "普通路径点" : "交互路径点")}")) {
            _postDraw.Add(() => {
                r.Waypoints[i].InteractWithOID = r.Waypoints[i].InteractWithOID != default ? default : target?.BaseId ?? default;
                RouteDB.NotifyModified();
            });
        }

        if (ImGui.MenuItem("在上方插入一步")) {
            _postDraw.Add(() => {
                if (i > 0 && i < r.Waypoints.Count) {
                    if (Exec.CurrentRoute == r)
                        Exec.Finish();
                    if (Service.ObjectTable.LocalPlayer != null) {
                        r.Waypoints.Insert(i, new() { Position = Player.Position, Radius = RouteDB.DefaultWaypointRadius, ZoneID = Service.ClientState.TerritoryType, Movement = movementType });
                        RouteDB.NotifyModified();
                    }
                }
            });
        }
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) {
            _postDraw.Add(() => {
                if (i > 0 && i < r.Waypoints.Count) {
                    if (Exec.CurrentRoute == r)
                        Exec.Finish();
                    if (target != null) {
                        r.Waypoints.Insert(i, new() { Position = target.Position, Radius = RouteDB.DefaultInteractionRadius, ZoneID = Service.ClientState.TerritoryType, Movement = movementType, InteractWithOID = target.BaseId, InteractWithName = target.Name.ToString().ToLower() });
                        RouteDB.NotifyModified();
                    }
                }
            });
        }

        if (ImGui.MenuItem("在下方插入一步")) {
            _postDraw.Add(() => {
                if (i > 0 && i < r.Waypoints.Count) {
                    if (Exec.CurrentRoute == r)
                        Exec.Finish();
                    if (Service.ObjectTable.LocalPlayer != null) {
                        r.Waypoints.Insert(i + 1, new() { Position = Player.Position, Radius = RouteDB.DefaultWaypointRadius, ZoneID = Service.ClientState.TerritoryType, Movement = movementType });
                        RouteDB.NotifyModified();
                    }
                }
            });
        }
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) {
            _postDraw.Add(() => {
                if (i > 0 && i < r.Waypoints.Count) {
                    if (Exec.CurrentRoute == r)
                        Exec.Finish();
                    if (target != null) {
                        r.Waypoints.Insert(i + 1, new() { Position = target.Position, Radius = RouteDB.DefaultInteractionRadius, ZoneID = Service.ClientState.TerritoryType, Movement = movementType, InteractWithOID = target.BaseId, InteractWithName = target.Name.ToString().ToLower() });
                        RouteDB.NotifyModified();
                    }
                }
            });
        }

        if (ImGui.MenuItem("上移")) {
            _postDraw.Add(() => {
                if (i > 0 && i < r.Waypoints.Count) {
                    if (Exec.CurrentRoute == r)
                        Exec.Finish();
                    var wp = r.Waypoints[i];
                    r.Waypoints.RemoveAt(i);
                    r.Waypoints.Insert(i - 1, wp);
                    RouteDB.NotifyModified();
                }
            });
        }

        if (ImGui.MenuItem("下移")) {
            _postDraw.Add(() => {
                if (i + 1 < r.Waypoints.Count) {
                    if (Exec.CurrentRoute == r)
                        Exec.Finish();
                    var wp = r.Waypoints[i];
                    r.Waypoints.RemoveAt(i);
                    r.Waypoints.Insert(i + 1, wp);
                    RouteDB.NotifyModified();
                }
            });
        }

        if (ImGui.MenuItem("删除")) {
            _postDraw.Add(() => {
                if (i < r.Waypoints.Count) {
                    if (Exec.CurrentRoute == r)
                        Exec.Finish();
                    r.Waypoints.RemoveAt(i);
                    RouteDB.NotifyModified();
                }
            });
        }
    }
}
