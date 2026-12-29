# Last Call

A Jellyfin plugin that shows your users what is leaving soon, and lets them vote on what goes next.

- **Leaving soon row:** titles on their way out, on the home page, with the days left on every poster. The lists come from Maintainerr.
- **Voting:** someone who has watched a title can ask to remove it. Others vote remove or keep, and the admin has the last word.
- **Keep it:** users can ask to keep a title that is leaving. The admin decides.
- **In Jellyfin's own menu:** right click a poster, or press its three dots, to ask, vote or keep.
- **For the admin:** the space each title frees, a history of what left and why, and optional messages to Discord.
- **Favorites are safe:** a title that anyone has as a favorite can't be voted out.
- **Any theme:** it is built from Jellyfin's own parts, so it takes on the theme you use.

**This is an early test version.** Try it, and please report what is off under Issues.

## What it needs

- Jellyfin 12.4 or newer in the 12 series
- [Maintainerr](https://github.com/Maintainerr/Maintainerr) 3.36 or newer, set up with Jellyfin, with one or more collections named "Leaving soon"
- The [File Transformation](https://github.com/IAmParadox27/jellyfin-plugin-file-transformation) plugin. It puts Last Call on the page without changing any of Jellyfin's files.

## Install

1. In Jellyfin, open **Dashboard**, then **Plugins**, then **Manage Repositories**.
2. Add a repository with this address:

   ```
   https://github.com/paraminder-dhiman/last-call/releases/latest/download/manifest.json
   ```

3. Go back to **Plugins**, find **Last Call** and install it.
4. Restart Jellyfin.
5. Open **Last Call** in the Dashboard, enter the address of your Maintainerr, press **Test**, then **Save**.
6. Reload Jellyfin in your browser.

Until an address is saved, nothing changes for your users.

## How voting works

1. A user opens a movie they have watched, or a show of which they have watched at least one episode, and presses the calendar icon. The same is in the right click menu.
2. Everyone who can see that title can vote remove or keep. One vote each, and it can be changed or taken back.
3. An admin approves or declines in the Last Call window. An approved title goes on the Leaving soon list of its library, with the days that list gives.
4. After a no, the same title can't be asked for again for 90 days. You can change that or turn it off in the settings.
5. Whoever asked or voted sees in the window what came of it, for a week.

A vote on a show is always about the whole show, never about one season or episode, and Last Call says so before anyone asks.

Each user can have 5 asks open at the same time. Voting on what others asked for doesn't count, and admins have no limit. The number is in the settings, and 0 turns it off.

Users see how many voted, never who.

**An approved title is deleted when its time on the list is up**, if that is what your Maintainerr collection does. An admin can take it off again with **Undo** in the Last Call window.

## Keep it

A user who still wants to see a title that is leaving presses **Keep it** on its page, in the window or in the right click menu. The admin sees how many want it, and chooses:

- **Keep** takes it off the list and tells the rules of that list in Maintainerr to leave it alone. It then shows under **Kept** in the admin's window. **Stop keeping** undoes that, and only that: an exclusion you made in Maintainerr yourself stays.
- **Let it go** closes the question, and the title leaves as planned.

## History

The settings page lists what left, when, how much space it freed, and whether a vote or one of Maintainerr's rules put it on the list. Approvals, declines, undos and keeps are there too. It names no users and holds the last 1000 lines.

A title counts as left when it was on a Leaving soon list and is gone from Jellyfin some time later. A title that was only taken off the list doesn't count, and neither does one whose disk is away or that was replaced by a better copy. Last Call looks every 15 minutes.

## Messages to Discord

Off until you enter a webhook. In Discord, open the settings of a channel, then **Integrations**, **Webhooks**, **New Webhook**, **Copy Webhook URL**, and paste it on the settings page of Last Call. You choose which messages you want: a new ask, a title with three days left, a title that has left.

- The messages have the title, the days and the size. Never who asked or voted, and they never ring anyone.
- Whoever has the address can post in that channel, so treat it like a password. Jellyfin keeps it in the plugin's settings file on your server. Last Call never sends it to a user or writes it into a log.

## What is stored

Everything stays on your server, in the folder `lastcall` inside Jellyfin's data folder, so updates and restarts leave it alone.

- `votes.json`: votes, asks, decisions and kept titles, with the ids of the users, so everyone can change their own vote and see what came of it
- `history.json`: the history, what is on the lists now, and messages that still have to go out. No users

## Good to know

- It shows in Jellyfin's web page, and in the apps that use that page. Apps with their own screens, like the ones for Android TV, Apple TV and Roku, don't show it. Nor does the TV layout of the web page.
- Days are only shown for collections that delete something. With "Do nothing" the titles show without a date.
- If Maintainerr is down, the Leaving soon row is simply not there, and approving waits until it is back.
- Maintainerr has no sign-in of its own. Only Jellyfin's server talks to it, and its address is never sent to your users.
- English only, for now.

## Build

GitHub builds every push, and a tag like `v0.4.0` makes a release. To build it yourself you need the .NET 10 SDK:

```
dotnet build Jellyfin.Plugin.LastCall -c Release -o out
```

To install a build by hand, put `Jellyfin.Plugin.LastCall.dll` in a new folder called `Last Call` inside Jellyfin's `plugins` folder and restart Jellyfin. Don't leave an empty folder of a plugin behind when you remove one by hand, because Jellyfin can mix it up with the real one.

## Support Last Call

If Last Call is useful to you, you can support it on [GitHub Sponsors](https://github.com/sponsors/paraminder-dhiman). Bug reports help just as much.

## Credits

Built with AI assistance. Not affiliated with Jellyfin or Maintainerr.

## Licence

GPLv3, the same as Jellyfin.
