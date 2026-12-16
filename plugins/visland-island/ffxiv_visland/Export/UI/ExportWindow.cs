using Dalamud.Interface.Utility.Raii;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Dalamud.Bindings.ImGui;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using visland.Helpers;

namespace visland.Export;

unsafe class ExportWindow : UIAttachedWindow {
    private readonly ExportConfig _config;
    private readonly ExportDebug _debug = new();
    private readonly Throttle _exportThrottle = new(); // export seems to close & reopen window?..

    public ExportWindow() : base("出口自动化", "MJIDisposeShop", new(400, 600)) {
        _config = Service.Config.Get<ExportConfig>();
    }

    public override void PreOpenCheck() {
        base.PreOpenCheck();
        var agent = AgentMJIDisposeShop.Instance();
        IsOpen &= agent != null && agent->Data != null && agent->Data->DataInitialized;
    }

    public override void OnOpen() {
        if (_config.AutoSell) {
            _exportThrottle.Exec(AutoExport, 2);
        }
    }

    public override void Draw() {
        using var tabs = ImRaii.TabBar("Tabs");
        if (tabs) {
            using (var tab = ImRaii.TabItem("主页"))
                if (tab)
                    DrawMain();
            using (var tab = ImRaii.TabItem("调试"))
                if (tab)
                    _debug.Draw();
        }
    }

    private void DrawMain() {
        if (ImGui.Checkbox("自动出口", ref _config.AutoSell))
            _config.NotifyModified();
        ImGui.PushItemWidth(150);
        if (ImGui.SliderInt("普通素材超过此数时卖出", ref _config.NormalLimit, 0, 999))
            _config.NotifyModified();
        if (ImGui.SliderInt("仓库产物超过此数时卖出", ref _config.GranaryLimit, 0, 999))
            _config.NotifyModified();
        if (ImGui.SliderInt("农田产物超过此数时卖出", ref _config.FarmLimit, 0, 999))
            _config.NotifyModified();
        if (ImGui.SliderInt("牧场产物超过此数时卖出", ref _config.PastureLimit, 0, 999))
            _config.NotifyModified();
        ImGui.PopItemWidth();

        if (ImGui.Button("卖出超过设定上限的全部物品"))
            AutoExport();
    }

    private void AutoExport() {
        try {
            var data = AgentMJIDisposeShop.Instance()->Data;
            int seafarerCowries = data->CurrencyCounts[0], islanderCowries = data->CurrencyCounts[1];
            AutoExportCategory(0, _config.NormalLimit, ref seafarerCowries, ref islanderCowries);
            AutoExportCategory(1, _config.GranaryLimit, ref seafarerCowries, ref islanderCowries);
            AutoExportCategory(2, _config.FarmLimit, ref seafarerCowries, ref islanderCowries);
            AutoExportCategory(3, _config.PastureLimit, ref seafarerCowries, ref islanderCowries);
        }
        catch (Exception ex) {
            Service.Log.Error($"Error: {ex}");
            Service.ChatGui.PrintError($"自动出口出错：{ex.Message}");
        }
    }

    private void AutoExportCategory(int category, int limit, ref int seafarerCowries, ref int islanderCowries) {
        if (limit >= 999)
            return;
        var agent = AgentMJIDisposeShop.Instance();
        var data = agent->Data;
        List<AtkValue> args =
        [
            new() { Type = AtkValueType.UInt },
            new() { Type = AtkValueType.UInt, Int = limit }
        ];
        var numItems = 0;
        foreach (var item in data->PerCategoryItems[category].AsSpan()) {
            var count = Utils.NumItems(item.Value->ItemId);
            if (count <= limit)
                continue;

            var export = count - limit;
            var value = item.Value->CowriesPerItem * export;
            if (item.Value->UseIslanderCowries) {
                islanderCowries += value;
                if (islanderCowries > data->CurrencyStackSizes[1])
                    throw new Exception($"Islander cowries would overcap");
            }
            else {
                seafarerCowries += value;
                if (seafarerCowries > data->CurrencyStackSizes[0])
                    throw new Exception($"Seafarer cowries would overcap");
            }

            args.Add(new() { Type = AtkValueType.UInt, UInt = item.Value->ShopItemRowId });
            args.Add(new() { Type = AtkValueType.UInt, Int = export });
            if (++numItems > 64)
                throw new Exception($"Too many items to export, please report this as a bug!");
        }
        var argsSpan = CollectionsMarshal.AsSpan(args);
        argsSpan[0].Int = numItems;

        Service.Log.Info($"Exporting {numItems} items above {limit} limit...");
        var listener = *(AgentInterface**)((nint)agent + 0x18);
        Utils.SynthesizeEvent(listener, 0, argsSpan);
    }
}
