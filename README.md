# Trade Tracker

A Dalamud plugin for FFXIV that keeps a log of every player-to-player trade: who it was with, their world, gil given and received, and the items that changed hands.

- **People** tab: one row per player with trade count, gil given, gil received, net gil and last trade. Click a name to see every trade with them.
- **History** tab: every trade, newest first, searchable by player, world or item.
- **Export CSV** to open the log in Excel or Google Sheets.
- Optional one-line chat message after each trade.
- Cancelled trades are not logged. A trade only counts once your gil or inventory actually changes to match it.

## Shortcuts

Each one can be switched off in the **Settings** tab of `/trades`. Hold **Shift** to skip any of them and choose yourself.

- **Full stack:** adding an item to a trade fills in the max and presses OK, so the quantity box never stops you.
- **Trade button on your target** (off by default): target a player and a **Trade** button appears next to their name in the target bar, beside their head, or both. Click it to ask them to trade.
- **Trade window buttons:** a small bar beside the trade window with **All gil** (puts in all your gil and confirms), an **Auto-confirm** switch, and **Log** (your past trades with that player).
- **All your gil:** clicking your gil box in a trade fills in all your gil, up to the 1,000,000 trade limit. You still press OK.
- **Complete trade:** "Complete trade?" is answered Yes for you.
- **Shift + left-click to trade:** while trading, Shift + left-click an item in your bags to put the whole stack in.
- **Shift + left-click to retrieve:** Shift + left-click an item in your retainer's inventory to take the whole stack back.
- **Shift + left-click to entrust:** with your retainer's inventory open, Shift + left-click an item in your bags to give them the whole stack.

Shift + right-click does the same as Shift + left-click for these. A plain right-click still opens the normal menu.

These shortcuts look for the English menu wording, so they only work with the game set to English.

## Install

1. In game, type `/xlsettings` and open the **Experimental** tab.
2. Under **Custom Plugin Repositories**, paste this into the empty row, click **+**, then **Save**:

   ```
   https://raw.githubusercontent.com/Stealthzi/TradeTracker/main/repo.json
   ```

3. Type `/xlplugins`, search for **Trade Tracker** and click **Install**.
4. Type `/trades` to open the log.

## Your data

The log stays on your PC at `%AppData%\XIVLauncher\pluginConfigs\TradeTracker\trades.json`. The plugin never sends anything anywhere. Apart from the shortcuts above, which press buttons for you, it only reads the game's memory.

Third-party tools are against the FFXIV terms of service, like every Dalamud plugin. Use at your own risk.
