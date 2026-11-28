using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace TradeTracker;

public sealed class Plugin : IDalamudPlugin
{
    private const string CommandName = "/trades";

    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IObjectTable ObjectTable { get; private set; } = null!;
    [PluginService] internal static ITargetManager TargetManager { get; private set; } = null!;
    [PluginService] internal static IPlayerState PlayerState { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;
    [PluginService] internal static IAddonLifecycle AddonLifecycle { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IKeyState KeyState { get; private set; } = null!;

    private readonly WindowSystem windowSystem = new("TradeTracker");
    private readonly MainWindow mainWindow;
    private readonly TradeWatcher watcher;
    private readonly TradeHelper helper;

    public Plugin()
    {
        var config = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        var store = new TradeStore(PluginInterface.GetPluginConfigDirectory());

        watcher = new TradeWatcher(store, config);
        helper = new TradeHelper(config);
        mainWindow = new MainWindow(store, config);
        windowSystem.AddWindow(mainWindow);
        windowSystem.AddWindow(new TradeBar(config, helper, mainWindow));
        windowSystem.AddWindow(new TargetTradeButton(config, helper, overHead: false));
        windowSystem.AddWindow(new TargetTradeButton(config, helper, overHead: true));

        CommandManager.AddHandler(CommandName, new CommandInfo((_, _) => mainWindow.Toggle())
        {
            HelpMessage = "Open the trade log.",
        });

        PluginInterface.UiBuilder.Draw += windowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi += mainWindow.Toggle;
        PluginInterface.UiBuilder.OpenConfigUi += mainWindow.ShowSettings;
    }

    public void Dispose()
    {
        PluginInterface.UiBuilder.Draw -= windowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi -= mainWindow.Toggle;
        PluginInterface.UiBuilder.OpenConfigUi -= mainWindow.ShowSettings;
        CommandManager.RemoveHandler(CommandName);
        windowSystem.RemoveAllWindows();
        watcher.Dispose();
        helper.Dispose();
    }
}
