using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace TradeTracker;

public sealed class MainWindow : Window
{
    private static readonly string[] SortNames = ["Last traded", "Most trades", "Most gil given", "Most gil received", "Name"];
    private static readonly Vector4 Green = new(0.45f, 0.85f, 0.45f, 1f);
    private static readonly Vector4 Red = new(0.95f, 0.45f, 0.45f, 1f);
    private static readonly Vector4 TargetText = new(1f, 0.85f, 0.35f, 1f);
    private static readonly Vector4 TargetRow = new(0.85f, 0.65f, 0.15f, 0.30f);

    private readonly TradeStore store;
    private readonly Configuration config;

    private string search = string.Empty;
    private int sortMode;
    private bool jumpToHistory;
    private PlayerName? target;
    private PlayerName? lastTarget;
    private bool scrollToTarget;

    public MainWindow(TradeStore store, Configuration config)
        : base("Trade Tracker###TradeTracker")
    {
        this.store = store;
        this.config = config;
        Size = new Vector2(780, 460);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(480, 260),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
    }

    /// <summary>Opens the window on the History tab, filtered to one player.</summary>
    public void ShowPlayer(string name)
    {
        search = name ?? string.Empty;
        jumpToHistory = search.Length > 0;
        IsOpen = true;
        BringToFront();
    }

    private sealed record Person(
        string Key, string Name, string World, int Trades, long GilGiven, long GilReceived, int ItemsGiven, int ItemsReceived, DateTimeOffset Last)
    {
        public long Net => GilReceived - GilGiven;
    }

    private sealed record PlayerName(string Name, string World)
    {
        // Older entries can lack a world if the partner wasn't loaded nearby; match those on name alone.
        public bool Matches(string name, string world) =>
            Name == name && (world.Length == 0 || World.Length == 0 || World == world);
    }

    public override void Draw()
    {
        target = Plugin.TargetManager.Target is IPlayerCharacter pc
            ? new PlayerName(pc.Name.TextValue, pc.HomeWorld.ValueNullable?.Name.ExtractText() ?? string.Empty)
            : null;
        if (target != lastTarget)
        {
            scrollToTarget = target != null;
            lastTarget = target;
        }

        var trades = Filtered();
        DrawToolbar(trades);
        ImGui.Separator();

        using var tabs = ImRaii.TabBar("##tabs");
        if (!tabs)
            return;

        using (var tab = ImRaii.TabItem("People"))
        {
            if (tab)
                DrawPeople(trades);
        }

        var historyFlags = jumpToHistory ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
        jumpToHistory = false;
        if (ImGui.BeginTabItem("History", historyFlags))
        {
            DrawHistory(trades);
            ImGui.EndTabItem();
        }

        var settingsFlags = jumpToSettings ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
        jumpToSettings = false;
        if (ImGui.BeginTabItem("Settings", settingsFlags))
        {
            using (var child = ImRaii.Child("##settings"))
            {
                if (child)
                    DrawSettings();
            }
            ImGui.EndTabItem();
        }
    }

    private bool jumpToSettings;

    /// <summary>Opens the window on the Settings tab.</summary>
    public void ShowSettings()
    {
        jumpToSettings = true;
        IsOpen = true;
        BringToFront();
    }

    private void DrawSettings()
    {
        Toggle("Announce trades in chat",
            "A one-line message in chat after each trade is logged.",
            config.PrintToChat, v => config.PrintToChat = v);

        ImGui.Separator();
        ImGui.TextUnformatted("Shortcuts");
        ImGui.TextWrapped("Hold Shift to skip any of these and choose yourself.");
        ImGui.Spacing();

        Toggle("Show a Trade button next to your target's name in the target bar",
            "Target a player and click it to ask them to trade. Greyed out until you're close enough.",
            config.ShowTargetTradeButton, v => config.ShowTargetTradeButton = v);
        Toggle("Show a Trade button next to your target's head",
            "Same button, floating beside the player you've targeted.",
            config.ShowHeadTradeButton, v => config.ShowHeadTradeButton = v);
        Toggle("Show buttons next to the trade window",
            "All gil, an Auto-confirm switch, and Log to see your past trades with that player.",
            config.ShowTradeBar, v => config.ShowTradeBar = v);

        Toggle("Fill in the full stack when adding an item to a trade",
            "Skips the quantity box: the max is entered and OK pressed for you.",
            config.AutoMaxQuantity, v => config.AutoMaxQuantity = v);
        Toggle("Gil box starts at all your gil",
            "Click your gil box in a trade and it's filled with all your gil, up to the 1,000,000 trade limit. You still press OK, since it's money.",
            config.GilMax, v => config.GilMax = v);
        Toggle("Answer Yes to \"Complete trade?\"",
            "Pressing Trade finishes the trade straight away. Hold Shift when pressing Trade to see the box.",
            config.AutoConfirmTrade, v => config.AutoConfirmTrade = v);
        Toggle("Shift + right-click a bag item to put it in the trade",
            "Only while a trade window is open. The full stack goes in.",
            config.ShiftClickTrade, v => config.ShiftClickTrade = v);
        Toggle("Shift + right-click a retainer item to take the whole stack back",
            "Works in your retainer's inventory window.",
            config.ShiftClickRetrieve, v => config.ShiftClickRetrieve = v);
        Toggle("Shift + right-click a bag item to give the whole stack to your retainer",
            "Works while your retainer's inventory window is open.",
            config.ShiftClickEntrust, v => config.ShiftClickEntrust = v);
        Toggle("Shift + left-click works too",
            "Lets you use Shift + left-click for the three right-click shortcuts above.",
            config.ShiftLeftClick, v => config.ShiftLeftClick = v);
    }

    private void Toggle(string label, string help, bool value, Action<bool> set)
    {
        if (ImGui.Checkbox(label, ref value))
        {
            set(value);
            config.Save();
        }

        using (ImRaii.PushIndent())
        using (ImRaii.PushColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled)))
            Wrapped(help);
        ImGui.Spacing();
    }

    private List<TradeRecord> Filtered()
    {
        if (string.IsNullOrWhiteSpace(search))
            return store.Trades;

        var q = search.Trim();
        return store.Trades.Where(t =>
                t.PartnerName.Contains(q, StringComparison.OrdinalIgnoreCase)
                || t.PartnerWorld.Contains(q, StringComparison.OrdinalIgnoreCase)
                || t.MyCharacter.Contains(q, StringComparison.OrdinalIgnoreCase)
                || t.ItemsGiven.Concat(t.ItemsReceived).Any(i => i.Name.Contains(q, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    private void DrawToolbar(List<TradeRecord> trades)
    {
        ImGui.SetNextItemWidth(220 * ImGuiHelpers.GlobalScale);
        ImGui.InputTextWithHint("##search", "Search player, world or item", ref search, 64);
        if (search.Length > 0)
        {
            ImGui.SameLine();
            if (ImGui.Button("Clear"))
                search = string.Empty;
        }

        ImGui.SameLine();
        if (ImGui.Button("Export CSV"))
        {
            var path = store.ExportCsv();
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        }

        var people = trades.Select(t => t.PartnerKey).Distinct().Count();
        ImGui.TextUnformatted(
            $"{trades.Count:N0} trades with {people:N0} people   |   gave {trades.Sum(t => t.GilGiven):N0} gil   |   received {trades.Sum(t => t.GilReceived):N0} gil");
    }

    private void DrawPeople(List<TradeRecord> trades)
    {
        ImGui.SetNextItemWidth(160 * ImGuiHelpers.GlobalScale);
        using (var combo = ImRaii.Combo("Sort by", SortNames[sortMode]))
        {
            if (combo)
            {
                for (var i = 0; i < SortNames.Length; i++)
                {
                    if (ImGui.Selectable(SortNames[i], i == sortMode))
                        sortMode = i;
                }
            }
        }

        var people = trades
            .GroupBy(t => t.PartnerKey)
            .Select(g => new Person(
                g.Key,
                g.First().PartnerName,
                g.First().PartnerWorld,
                g.Count(),
                g.Sum(t => t.GilGiven),
                g.Sum(t => t.GilReceived),
                g.Sum(t => t.ItemsGiven.Sum(i => i.Quantity)),
                g.Sum(t => t.ItemsReceived.Sum(i => i.Quantity)),
                g.Max(t => t.Time)));

        people = sortMode switch
        {
            1 => people.OrderByDescending(p => p.Trades),
            2 => people.OrderByDescending(p => p.GilGiven),
            3 => people.OrderByDescending(p => p.GilReceived),
            4 => people.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase),
            _ => people.OrderByDescending(p => p.Last),
        };

        using var table = ImRaii.Table("##people", 8,
            ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.ScrollY | ImGuiTableFlags.Resizable);
        if (!table)
            return;

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Player");
        ImGui.TableSetupColumn("World");
        ImGui.TableSetupColumn("Trades");
        ImGui.TableSetupColumn("Gil given");
        ImGui.TableSetupColumn("Gil received");
        ImGui.TableSetupColumn("Net gil");
        ImGui.TableSetupColumn("Items given / got");
        ImGui.TableSetupColumn("Last trade");
        ImGui.TableHeadersRow();

        foreach (var p in people)
        {
            var targeted = target?.Matches(p.Name, p.World) == true;
            ImGui.TableNextRow();
            if (targeted)
                ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg1, ImGui.GetColorU32(TargetRow));

            ImGui.TableNextColumn();
            bool clicked;
            using (ImRaii.PushColor(ImGuiCol.Text, TargetText, targeted))
                clicked = ImGui.Selectable($"{p.Name}##{p.Key}", false, ImGuiSelectableFlags.SpanAllColumns);
            if (clicked)
            {
                search = p.Name;
                jumpToHistory = true;
            }

            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(targeted ? "Your current target. Click to see every trade with them" : "Show every trade with this player");

            if (targeted && scrollToTarget)
            {
                ImGui.SetScrollHereY(0.5f);
                scrollToTarget = false;
            }

            ImGui.TableNextColumn();
            ImGui.TextUnformatted(p.World);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{p.Trades:N0}");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{p.GilGiven:N0}");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{p.GilReceived:N0}");
            ImGui.TableNextColumn();
            using (ImRaii.PushColor(ImGuiCol.Text, p.Net >= 0 ? Green : Red, p.Net != 0))
                ImGui.TextUnformatted($"{p.Net:+#,0;-#,0;0}");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{p.ItemsGiven:N0} / {p.ItemsReceived:N0}");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(p.Last.LocalDateTime.ToString("yyyy-MM-dd HH:mm"));
        }
    }

    private void DrawHistory(List<TradeRecord> trades)
    {
        var showMine = trades.Select(t => t.MyCharacter).Distinct().Count() > 1;
        using var table = ImRaii.Table("##history", showMine ? 6 : 5,
            ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.ScrollY | ImGuiTableFlags.Resizable);
        if (!table)
            return;

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("When", ImGuiTableColumnFlags.WidthFixed);
        if (showMine)
            ImGui.TableSetupColumn("Your character", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("Player", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("You gave", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("You got", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn(string.Empty, ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableHeadersRow();

        TradeRecord? toDelete = null;
        foreach (var t in trades.OrderByDescending(t => t.Time))
        {
            ImGui.TableNextRow();
            if (target?.Matches(t.PartnerName, t.PartnerWorld) == true)
                ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg1, ImGui.GetColorU32(TargetRow));

            ImGui.TableNextColumn();
            ImGui.TextUnformatted(t.Time.LocalDateTime.ToString("yyyy-MM-dd HH:mm"));
            if (showMine)
            {
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(t.MyCharacter);
            }

            ImGui.TableNextColumn();
            ImGui.TextUnformatted(t.PartnerKey);
            ImGui.TableNextColumn();
            Wrapped(t.DescribeGiven());
            ImGui.TableNextColumn();
            Wrapped(t.DescribeReceived());
            ImGui.TableNextColumn();
            if (ImGui.SmallButton($"Delete##{t.Id}") && ImGui.GetIO().KeyCtrl)
                toDelete = t;
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Hold Ctrl and click to delete this entry");
        }

        if (toDelete != null)
            store.Remove(toDelete);
    }

    // Names come from the game, so never pass them as an ImGui format string; wrap unformatted text instead.
    private static void Wrapped(string text)
    {
        ImGui.PushTextWrapPos(0);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
    }
}
