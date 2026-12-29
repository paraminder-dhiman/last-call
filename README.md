# Last Call

A Jellyfin plugin that shows your users what is leaving soon, and lets them vote on what goes next.

- **Leaving soon row:** titles on their way out, on the home page, with the days left. Reads its lists from Maintainerr.
- **Voting:** users ask for a removal, others vote remove or keep, and the admin decides.
- **Any theme:** built from Jellyfin's own parts, so it takes on the theme you use.

Work in progress. Needs Jellyfin 12, Maintainerr and the File Transformation plugin.

## Build

Needs only Docker. In this folder, run:

```
bash build.sh
```

The plugin lands in `dist/`.

## Licence

GPLv3, the same as Jellyfin.
