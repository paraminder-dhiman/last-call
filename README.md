# Last Call

A Jellyfin plugin that shows your users what is leaving soon, and lets them vote on what goes next.

- **Leaving soon row:** titles on their way out, on the home page, with the days left on every poster. The lists come from Maintainerr.
- **Voting:** someone who has watched a title can ask to remove it. Others vote remove or keep, and the admin has the last word.
- **Favorites are safe:** a title that anyone has as a favorite can't be voted out.
- **Any theme:** it is built from Jellyfin's own parts, so it takes on the theme you use.

**0.1.0 is a first test version.** Try it, and please report what is off under Issues.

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

1. A user opens a movie or show they have watched and presses the calendar icon.
2. Everyone who can see that title can vote remove or keep. One vote each, and it can be changed or taken back.
3. An admin approves or declines in the Last Call window. An approved title goes on the Leaving soon list of its library, with the days that list gives.
4. After a no, the same title can't be asked for again for three months. You can change that or turn it off in the settings.

Users see how many voted, never who. The votes are kept in `lastcall/votes.json` in Jellyfin's data folder, so updates and restarts leave them alone.

**An approved title is deleted when its time on the list is up**, if that is what your Maintainerr collection does. An admin can take it off again with **Undo** in the Last Call window.

## Good to know

- It shows in Jellyfin's web page, and in the apps that use that page. Apps with their own screens, like the ones for Android TV, Apple TV and Roku, don't show it. Nor does the TV layout of the web page.
- Days are only shown for collections that delete something. With "Do nothing" the titles show without a date.
- If Maintainerr is down, the Leaving soon row is simply not there, and approving waits until it is back.
- Maintainerr has no sign-in of its own. Only Jellyfin's server talks to it, and its address is never sent to your users.
- English only, for now.

## Build

GitHub builds every push, and a tag like `v0.1.0` makes a release. To build it yourself you need the .NET 10 SDK:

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
