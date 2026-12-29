# Changes

## 0.4.1

- Fixed: the admin's window now shows how much space each title frees, and the total

## 0.4.0

New

- Last Call has its own part at the end of Jellyfin's right click menu: ask for a removal, vote, or keep a title that is leaving
- **Keep it:** users can ask to keep a title that is leaving. The admin keeps it or lets it go, and a kept title stays off the list until the admin says otherwise
- The admin sees how much space each title frees, and the total
- Users see what came of their asks and votes, for a week
- A title you have started and not finished comes first in your Leaving soon row, with a note
- A limit on how many asks one user can have open. 5 at first, 0 turns it off
- A history on the settings page: what left, when, how much space it freed and why, and what was decided
- Optional messages to Discord through a webhook

Changed

- For a show, one watched episode is enough to ask for its removal
- Wherever a show is up for a vote, it says that the whole show goes
- Approve is a filled button in the theme's accent colour. The other buttons have a clear fill, a clear edge and more room, and your own vote has a tick
- The Last Call window is only as tall as what is in it
- The wait before a declined title can be asked for again is set in days, 90 at first. A number of months you had saved is carried over
- The settings page is in groups, and its Lists box looks like the other fields

Fixed

- The icon at the top right now shows in Jellyfin's Modern layout, and comes back after a film
- The settings page gives a clear hint when the address starts with https but Maintainerr uses http

## 0.1.0

First test version.

- Leaving soon row on the home page, with the days left on every poster
- A notice on the page of a title that is leaving
- Voting: ask for a removal, vote remove or keep, and the admin approves or declines
- The Last Call window, with open votes and everything that is leaving
- Each user picks the home row or an icon at the top right for open votes
- Settings page with a connection test
