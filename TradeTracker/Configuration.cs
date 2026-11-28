using System;
using Dalamud.Configuration;

namespace TradeTracker;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 0;

    /// <summary>Print a one-line summary in chat whenever a trade is logged.</summary>
    public bool PrintToChat { get; set; } = true;

    /// <summary>Fill the trade quantity box with the full stack and press OK.</summary>
    public bool AutoMaxQuantity { get; set; } = true;

    /// <summary>Answer Yes to "Complete trade?".</summary>
    public bool AutoConfirmTrade { get; set; } = true;

    /// <summary>Shift + right-click a bag item during a trade to put it in.</summary>
    public bool ShiftClickTrade { get; set; } = true;

    /// <summary>Shift + right-click a retainer item to take the whole stack back.</summary>
    public bool ShiftClickRetrieve { get; set; } = true;

    /// <summary>Shift + right-click a bag item while your retainer's inventory is open to hand them the whole stack.</summary>
    public bool ShiftClickEntrust { get; set; } = true;

    /// <summary>The trade gil box starts at all your gil (you still press OK).</summary>
    public bool GilMax { get; set; } = true;

    /// <summary>Show the All gil / Auto-confirm / Log buttons beside the trade window.</summary>
    public bool ShowTradeBar { get; set; } = true;

    /// <summary>Shift + left-click does the same as Shift + right-click on bag and retainer items.</summary>
    public bool ShiftLeftClick { get; set; } = true;

    /// <summary>Show a Trade button beside your target's name in the target bar.</summary>
    public bool ShowTargetTradeButton { get; set; } = false;

    /// <summary>Show a Trade button floating beside your target's head.</summary>
    public bool ShowHeadTradeButton { get; set; } = false;

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
