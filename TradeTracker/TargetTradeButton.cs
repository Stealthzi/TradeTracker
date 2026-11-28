using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using FFXIVClientStructs.FFXIV.Component.GUI;
using GameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace TradeTracker;

/// <summary>
/// A "Trade" button for your target when it's a player you can trade: either beside their name in the
/// target bar, or floating beside their head. Each place has its own switch.
/// </summary>
public sealed unsafe class TargetTradeButton : Window
{
    // The game lets you trade within about 4 yalms.
    private const float TradeRange = 4f;

    private readonly Configuration config;
    private readonly TradeHelper helper;
    private readonly bool overHead;

    public TargetTradeButton(Configuration config, TradeHelper helper, bool overHead)
        : base(overHead ? "##TradeTrackerHeadButton" : "##TradeTrackerTargetButton",
            ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove
            | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoBackground
            | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoScrollbar)
    {
        this.config = config;
        this.helper = helper;
        this.overHead = overHead;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        IsOpen = true;
    }

    // The target bar is "_TargetInfoMainTarget" when split into parts, or "_TargetInfo" when not.
    private static AtkUnitBase* TargetBar()
    {
        foreach (var name in new[] { "_TargetInfoMainTarget", "_TargetInfo" })
        {
            var addon = (AtkUnitBase*)Plugin.GameGui.GetAddonByName(name).Address;
            if (addon != null && addon->IsVisible)
                return addon;
        }
        return null;
    }

    private static IPlayerCharacter? Target()
    {
        var me = Plugin.ObjectTable.LocalPlayer;
        if (me == null || Plugin.TargetManager.Target is not IPlayerCharacter pc || pc.GameObjectId == me.GameObjectId)
            return null;
        return pc;
    }

    public override bool DrawConditions()
    {
        if (helper.TradeOpen || (overHead ? !config.ShowHeadTradeButton : !config.ShowTargetTradeButton))
            return false;
        var target = Target();
        if (target == null)
            return false;
        return overHead ? HeadPosition(target, out _) : TargetBar() != null;
    }

    private static bool HeadPosition(IPlayerCharacter target, out Vector2 screen)
    {
        var obj = (GameObject*)target.Address;
        var head = target.Position + new Vector3(0, obj->Height + 0.2f, 0);
        return Plugin.GameGui.WorldToScreen(head, out screen);
    }

    public override void PreDraw()
    {
        if (overHead)
        {
            var target = Target();
            if (target != null && HeadPosition(target, out var screen))
                Position = screen + new Vector2(30 * ImGuiHelpers.GlobalScale, -12 * ImGuiHelpers.GlobalScale);
        }
        else
        {
            var bar = TargetBar();
            if (bar == null)
                return;
            // Just past the right end of the bar, level with the name.
            var width = bar->GetScaledWidth(true);
            Position = ImGuiHelpers.MainViewport.Pos + new Vector2(bar->X + width + 2, bar->Y + 4 * bar->Scale);
        }

        PositionCondition = ImGuiCond.Always;
    }

    public override void Draw()
    {
        var target = Target();
        var me = Plugin.ObjectTable.LocalPlayer;
        if (target == null || me == null)
            return;

        var inRange = Vector3.Distance(me.Position, target.Position) <= TradeRange;
        using (ImRaii.Disabled(!inRange))
        {
            if (ImGui.Button("Trade"))
                helper.RequestTrade(target.Address);
        }

        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(inRange ? $"Ask {target.Name.TextValue} to trade" : "Move closer to trade");
    }
}
