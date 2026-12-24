# GSP

Game Server Picker. Pick your server in games that don't let you.

![GSP](screenshots/main.png)

> **Use at your own risk.** GSP blocks servers with Windows Firewall and the hosts file. It doesn't touch game files or memory, but game companies don't support this. It could break a game's rules, cause disconnects or leaver penalties, and could get your account banned.

## Games
- **Deadlock**, **Counter-Strike 2**, **Dota 2**, **Team Fortress 2**: Valve relays, list comes from Steam.
- **Overwatch**: Blizzard + cloud ranges. Blizzard can change servers, so open an issue if one is missing.
- **Dead by Daylight**: AWS GameLift regions. GSP picks where you queue, so joining a friend's lobby can still put you in their region.
- **Any other game**: Add Game, then pick Valve relays, AWS GameLift or your own list.

## How to use
- **Add Game**: pick the game's exe. **Find my games** finds the ones GSP knows.
- Tick the servers you want, hit **Play on selected**. Restart the game if it's open.
- **Unblock** puts a game back to normal. **Unblock everything** removes all of GSP's rules.

Needs admin.

If it helped, leave a star ⭐
