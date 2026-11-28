using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace TradeTracker;

/// <summary>A small button bar that sits on the right edge of the game's trade window while it's open.</summary>
public sealed unsafe class TradeBar : Window
{
    private readonly Configuration config;
    private readonly TradeHelper helper;
    private readonly MainWindow mainWindow;

    public TradeBar(Configuration config, TradeHelper helper, MainWindow mainWindow)
        : base("##TradeTrackerBar",
            ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove
            | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings
            | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoScrollbar)
    {
        this.config = config;
        this.helper = helper;
        this.mainWindow = mainWindow;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        IsOpen = true;
    }

    private static AtkUnitBase* TradeAddon()
    {
        var addon = (AtkUnitBase*)Plugin.GameGui.GetAddonByName("Trade").Address;
        return addon != null && addon->IsVisible ? addon : null;
    }

    public override bool DrawConditions() => config.ShowTradeBar && TradeAddon() != null;

    public override void PreDraw()
    {
        var addon = TradeAddon();
        if (addon == null)
            return;

        var width = addon->GetScaledWidth(true);
        Position = ImGuiHelpers.MainViewport.Pos + new Vector2(addon->X + width + 4, addon->Y + 8);
        PositionCondition = ImGuiCond.Always;
    }

    public override void Draw()
    {
        if (ImGui.Button("All gil"))
            helper.RequestAllGil();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Put all your gil in the trade (up to the 1,000,000 limit)");

        var auto = config.AutoConfirmTrade;
        if (ImGui.Checkbox("Auto-confirm", ref auto))
        {
            config.AutoConfirmTrade = auto;
            config.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Answer Yes to \"Complete trade?\" for you");

        if (ImGui.Button("Log"))
        {
            var partner = InventoryManager.Instance()->TradePartnerNameString;
            mainWindow.ShowPlayer(partner);
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Open Trade Tracker with your past trades with this player");
    }
}
