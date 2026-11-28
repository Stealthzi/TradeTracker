using System;
using System.Collections.Generic;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace TradeTracker;

/// <summary>
/// Shortcuts for trading: fills the quantity box with the full stack, answers "Complete trade?",
/// and lets Shift + right-click put an item into a trade or take it back from a retainer.
/// Holding Shift skips the automatic answers so you can choose yourself.
/// </summary>
public sealed unsafe class TradeHelper : IDisposable
{
    private readonly Configuration config;

    // Each box is answered on its first update, not during setup.
    private nint pendingNumeric;
    private uint pendingNumericValue;
    private nint pendingYesno;
    private nint pendingMenu;
    private int pendingMenuIndex;

    // Set when we picked a menu entry ourselves, so the quantity box that follows is filled too.
    private DateTime menuPickedAt = DateTime.MinValue;

    // Set by the "All gil" button, so the gil box that follows is filled and confirmed.
    private DateTime allGilAt = DateTime.MinValue;

    // Set by the target bar's Trade button, so the player menu that opens gets "Trade" picked.
    private DateTime tradeRequestAt = DateTime.MinValue;

    public bool TradeOpen => IsOpen("Trade");

    /// <summary>Opens the player menu for this character, then "Trade" is picked from it.</summary>
    public void RequestTrade(nint gameObject)
    {
        if (gameObject == 0)
            return;
        var obj = (FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject*)gameObject;
        var targets = FFXIVClientStructs.FFXIV.Client.Game.Control.TargetSystem.Instance();
        tradeRequestAt = DateTime.Now;
        targets->OpenObjectInteraction(obj);
    }

    /// <summary>Opens your gil box in the trade window; it's then filled with all your gil and confirmed.</summary>
    public void RequestAllGil()
    {
        var trade = (AtkUnitBase*)Plugin.GameGui.GetAddonByName("Trade").Address;
        if (trade == null || !trade->IsVisible)
            return;

        // Same as clicking your own gil box.
        var values = stackalloc AtkValue[2];
        values[0] = new AtkValue { Type = AtkValueType.Int, Int = 2 };
        values[1] = new AtkValue { Type = AtkValueType.Int, Int = 0 };
        allGilAt = DateTime.Now;
        trade->FireCallback(2, values, true);
    }

    public TradeHelper(Configuration config)
    {
        this.config = config;
        var lifecycle = Plugin.AddonLifecycle;
        lifecycle.RegisterListener(AddonEvent.PreSetup, "InputNumeric", NumericSetup);
        lifecycle.RegisterListener(AddonEvent.PostSetup, "SelectYesno", YesnoSetup);
        lifecycle.RegisterListener(AddonEvent.PostSetup, "ContextMenu", MenuSetup);
        lifecycle.RegisterListener(AddonEvent.PostUpdate, ["InputNumeric", "SelectYesno", "ContextMenu"], Update);
        lifecycle.RegisterListener(AddonEvent.PreFinalize, ["InputNumeric", "SelectYesno", "ContextMenu"], Closing);
        lifecycle.RegisterListener(AddonEvent.PreReceiveEvent, BagGrids, BagClick);
        lifecycle.RegisterListener(AddonEvent.PostReceiveEvent, BagGrids, BagClickDone);
        lifecycle.RegisterListener(AddonEvent.PostSetup, AnySetup);
    }

    public void Dispose()
    {
        Plugin.AddonLifecycle.UnregisterListener(NumericSetup, YesnoSetup, MenuSetup, Update, Closing, BagClick, BagClickDone, AnySetup);
    }

    // The windows that hold the item slots of your bags and your retainer's bags.
    private static readonly string[] BagGrids =
    [
        "InventoryGrid", "InventoryGrid0E", "InventoryGrid1E", "InventoryGrid2E", "InventoryGrid3E",
        "InventoryGrid0", "InventoryGrid1", "InventoryGrid2", "InventoryGrid3", "InventoryCrystalGrid",
        "RetainerGrid", "RetainerGrid0", "RetainerGrid1", "RetainerGrid2", "RetainerGrid3", "RetainerGrid4",
        "RetainerCrystalGrid",
        "Inventory", "InventoryLarge", "InventoryExpansion", "InventoryRetainer", "InventoryRetainerLarge",
    ];

    // ---- Shift + left-click: turned into a right-click, so the menu shortcuts below pick the entry ----

    private void BagClick(AddonEvent type, AddonArgs args)
    {
        if (args is not AddonReceiveEventArgs e)
            return;
        if (!Shift || !(IsOpen("Trade") || RetainerBagOpen()))
            return;

        var data = (AtkEventData*)e.AtkEventData;
        var isDragDrop = e.AtkEventType is >= Dalamud.Game.Addon.Events.AddonEventType.DragDropBegin
            and <= Dalamud.Game.Addon.Events.AddonEventType.DragDropClick;

        // Temporary: shows which window and event a Shift + click arrives as, to find the right one.
        if (e.AtkEventType is not (Dalamud.Game.Addon.Events.AddonEventType.DragDropRollOver
                or Dalamud.Game.Addon.Events.AddonEventType.DragDropRollOut
                or Dalamud.Game.Addon.Events.AddonEventType.MouseOver
                or Dalamud.Game.Addon.Events.AddonEventType.MouseOut
                or Dalamud.Game.Addon.Events.AddonEventType.MouseMove))
        {
            Plugin.Log.Information(
                $"Shift click: {args.AddonName} {e.AtkEventType} param={e.EventParam}"
                + (isDragDrop && data != null ? $" button={data->DragDropData.MouseButtonId} mod={data->DragDropData.MouseModifier}" : string.Empty));
        }

        if (data == null || !isDragDrop || data->DragDropData.MouseButtonId != 0)
            return;

        // A left-click on an item starts a drag: remember where, and when it's let go on the same
        // slot, send the game a right-click there instead (see BagClickDone).
        if (e.AtkEventType == Dalamud.Game.Addon.Events.AddonEventType.DragDropBegin)
        {
            leftClickAddon = args.Addon.Address;
            leftClickParam = e.EventParam;
        }
        else if (e.AtkEventType == Dalamud.Game.Addon.Events.AddonEventType.DragDropClick)
        {
            data->DragDropData.MouseButtonId = 1;
            Plugin.Log.Information($"Shift + left-click in {args.AddonName} turned into a right-click");
            leftClickMenuAt = DateTime.Now;
        }
    }

    private nint leftClickAddon;
    private int leftClickParam;

    // Set when a Shift + left-click opened the item menu, so only that menu gets an entry picked.
    private DateTime leftClickMenuAt = DateTime.MinValue;

    private void BagClickDone(AddonEvent type, AddonArgs args)
    {
        if (args is not AddonReceiveEventArgs e
            || e.AtkEventType != Dalamud.Game.Addon.Events.AddonEventType.DragDropEnd
            || leftClickAddon == 0)
            return;

        var sameSlot = leftClickAddon == args.Addon.Address && leftClickParam == e.EventParam;
        leftClickAddon = 0;
        if (!sameSlot || e.AtkEventData == 0 || !Shift)
            return;

        var click = *(AtkEventData*)e.AtkEventData;
        click.DragDropData.MouseButtonId = 1;
        click.DragDropData.MouseModifier = ModifierFlag.Shift;
        var addon = (AtkUnitBase*)args.Addon.Address;
        Plugin.Log.Information($"Shift + left-click in {args.AddonName} slot {e.EventParam}: sending a right-click");
        leftClickMenuAt = DateTime.Now;
        addon->ReceiveEvent(AtkEventType.DragDropClick, e.EventParam, (AtkEvent*)e.AtkEvent, &click);
    }

    // Temporary: names every window that opens while Shift is held, to find the item menu.
    private void AnySetup(AddonEvent type, AddonArgs args)
    {
        if (Shift)
            Plugin.Log.Information($"Shift held, window opened: {args.AddonName}");
    }

    private static bool Shift => Plugin.KeyState[VirtualKey.SHIFT];

    private static bool IsOpen(string name)
    {
        var addon = (AtkUnitBase*)Plugin.GameGui.GetAddonByName(name).Address;
        return addon != null && addon->IsVisible;
    }

    private static string Text(AtkValue* value)
    {
        if (value->Type is not (AtkValueType.String or AtkValueType.ManagedString or AtkValueType.ConstString))
            return string.Empty;
        if (value->String.Value == null)
            return string.Empty;
        return value->String.AsReadOnlySeStringSpan().ExtractText().Trim();
    }

    // ---- Quantity box: fill in the max, then press OK ----

    private void NumericSetup(AddonEvent type, AddonArgs args)
    {
        pendingNumeric = 0;
        var fromMenu = (DateTime.Now - menuPickedAt).TotalSeconds < 3;
        var fromGilButton = (DateTime.Now - allGilAt).TotalSeconds < 3;
        menuPickedAt = allGilAt = DateTime.MinValue;
        var trading = IsOpen("Trade");
        if (!fromMenu && !trading)
            return;

        var addon = (AtkUnitBase*)args.Addon.Address;
        if (addon == null || addon->AtkValuesCount < 5)
            return;

        var max = addon->AtkValues + 3;
        var def = addon->AtkValues + 4;
        if (max->Type != AtkValueType.UInt || def->Type != AtkValueType.UInt)
            return;

        // The gil box goes up to all your gil (the game caps a trade at 1,000,000).
        // It only starts at the max; you still press OK yourself, since it's money.
        if (fromGilButton)
        {
            def->UInt = max->UInt;
            pendingNumeric = args.Addon.Address;
            pendingNumericValue = max->UInt;
            return;
        }

        if (!fromMenu && IsGilBox(max->UInt))
        {
            if (config.GilMax)
                def->UInt = max->UInt;
            return;
        }

        if (!fromMenu && !config.AutoMaxQuantity)
            return;

        def->UInt = max->UInt;

        // Shift keeps the box open, except right after our own Shift + right-click pick.
        if (Shift && !fromMenu)
            return;
        pendingNumeric = args.Addon.Address;
        pendingNumericValue = max->UInt;
    }

    private static bool IsGilBox(uint max)
    {
        var im = InventoryManager.Instance();
        if (im == null)
            return false;
        var gil = (uint)Math.Min(im->GetGil(), 1_000_000u);
        return gil > 0 && max == gil;
    }

    // ---- "Complete trade?": press Yes ----

    private void YesnoSetup(AddonEvent type, AddonArgs args)
    {
        pendingYesno = 0;
        if (!config.AutoConfirmTrade || Shift || !IsOpen("Trade"))
            return;

        var addon = (AtkUnitBase*)args.Addon.Address;
        if (addon == null || addon->AtkValuesCount < 1)
            return;

        if (Text(addon->AtkValues).StartsWith("Complete trade", StringComparison.OrdinalIgnoreCase))
            pendingYesno = args.Addon.Address;
    }

    // ---- Shift + right-click: pick Trade / Retrieve from the item menu ----

    private static bool IsRetainerBag(InventoryType t) =>
        t is >= InventoryType.RetainerPage1 and <= InventoryType.RetainerPage7 or InventoryType.RetainerCrystals;

    private static bool IsPlayerBag(InventoryType t) =>
        t is >= InventoryType.Inventory1 and <= InventoryType.Inventory4 or InventoryType.Crystals;

    private static bool RetainerBagOpen() =>
        IsOpen("InventoryRetainer") || IsOpen("InventoryRetainerLarge");

    private void MenuSetup(AddonEvent type, AddonArgs args)
    {
        pendingMenu = 0;
        var tradeRequested = (DateTime.Now - tradeRequestAt).TotalSeconds < 2;
        var fromLeftClick = (DateTime.Now - leftClickMenuAt).TotalSeconds < 1;
        tradeRequestAt = leftClickMenuAt = DateTime.MinValue;
        // Without Shift, right-click always gets the normal menu.
        if (!tradeRequested && !fromLeftClick && !Shift)
            return;

        string[] wanted;
        InventoryType bag = default;
        if (!tradeRequested)
        {
            var agent = AgentInventoryContext.Instance();
            if (agent == null || agent->TargetInventorySlot == null)
            {
                Plugin.Log.Information($"Shift menu: no item slot (agent {(agent == null ? "missing" : "has no slot")})");
                return;
            }
            bag = agent->TargetInventorySlot->Container;
            Plugin.Log.Information($"Shift menu: item in {bag} slot {agent->TargetInventorySlot->Slot}, trade open {IsOpen("Trade")}, retainer open {RetainerBagOpen()}");
        }

        if (tradeRequested)
            wanted = ["Trade"];
        else if (config.ShiftClickTrade && IsPlayerBag(bag) && IsOpen("Trade"))
            wanted = ["Trade"];
        else if (config.ShiftClickEntrust && IsPlayerBag(bag) && RetainerBagOpen())
            // Whole stack first; "Entrust Quantity" gets the max filled in anyway.
            wanted = ["Entrust to Retainer", "Entrust All from Stack", "Entrust", "Entrust Quantity"];
        else if (config.ShiftClickRetrieve && IsRetainerBag(bag))
            // Whole stack first; "Retrieve Quantity" gets the max filled in anyway.
            wanted = ["Retrieve All from Stack", "Retrieve from Retainer", "Retrieve", "Retrieve Quantity"];
        else
        {
            Plugin.Log.Information("Shift menu: no shortcut for this item here");
            return;
        }

        var addon = (AtkUnitBase*)args.Addon.Address;
        if (addon == null || addon->AtkValuesCount < 9)
        {
            Plugin.Log.Information($"Shift menu: menu too short ({(addon == null ? 0 : addon->AtkValuesCount)} values)");
            return;
        }

        // Menu layout: AtkValues[0] is the entry count, entry texts start at AtkValues[8].
        var count = (int)addon->AtkValues[0].UInt;
        var entries = new List<string>();
        for (var i = 0; i < count && 8 + i < addon->AtkValuesCount; i++)
            entries.Add(Text(addon->AtkValues + 8 + i));

        Plugin.Log.Information(tradeRequested
            ? $"Trade button: menu = [{string.Join(" | ", entries)}]"
            : $"Shift right-click on {bag}: menu = [{string.Join(" | ", entries)}]");

        foreach (var want in wanted)
        {
            var index = entries.FindIndex(e => e.Equals(want, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
                continue;
            pendingMenu = args.Addon.Address;
            pendingMenuIndex = index;
            Plugin.Log.Information($"Picking \"{entries[index]}\"");
            return;
        }

        Plugin.Log.Information("No matching entry, menu left open.");
    }

    // ---- Answer on first update ----

    private void Update(AddonEvent type, AddonArgs args)
    {
        var address = args.Addon.Address;
        if (address == 0)
            return;
        var addon = (AtkUnitBase*)address;

        if (address == pendingNumeric)
        {
            pendingNumeric = 0;
            if (!addon->IsVisible)
                return;
            var value = new AtkValue { Type = AtkValueType.Int, Int = (int)pendingNumericValue };
            addon->FireCallback(1, &value, true);
        }
        else if (address == pendingYesno)
        {
            pendingYesno = 0;
            if (addon->IsVisible && !Shift)
                addon->FireCallbackInt(0);
        }
        else if (address == pendingMenu)
        {
            pendingMenu = 0;
            if (!addon->IsVisible)
                return;
            var values = stackalloc AtkValue[3];
            values[0] = new AtkValue { Type = AtkValueType.Int, Int = 0 };
            values[1] = new AtkValue { Type = AtkValueType.Int, Int = pendingMenuIndex };
            values[2] = new AtkValue { Type = AtkValueType.Int, Int = 0 };
            menuPickedAt = DateTime.Now;
            addon->FireCallback(3, values, true);
        }
    }

    private void Closing(AddonEvent type, AddonArgs args)
    {
        var address = args.Addon.Address;
        if (address == pendingNumeric)
            pendingNumeric = 0;
        if (address == pendingYesno)
            pendingYesno = 0;
        if (address == pendingMenu)
            pendingMenu = 0;
    }
}
