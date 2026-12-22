# Changelog

## 1.3.0

New:

- Previous and next buttons around the album cover, and the cover itself is now the play/pause button. Click the title or the lyrics to open Spotify.
- A thin progress line under the artist.
- The album cover fades from song to song, and a note symbol stands in when there is no artwork.
- The right-click menu matches the Windows theme and gained **Open Spotify** and **Edit settings**.
- New settings `showControls` and `showProgress`. The default `maxWidth` is now 690 to make room for the buttons.
- On a crowded taskbar the widget now drops the lyrics and stays visible down to 200 pixels, instead of disappearing below 260.

Lighter:

- Windows now tells the widget when the taskbar or the window in front changes. It used to check four times a second; one slow check per second remains.
- Nothing is drawn, scheduled or looked up while the widget is hidden behind a fullscreen app.
- Album covers are decoded once per song, and other apps' media sessions no longer make the widget read Spotify's again.
- Lyrics downloads are compressed, which makes them about a tenth of the size.

Fixed:

- Asking the widget to close from outside, for example with `taskkill`, left an invisible process that kept a new one from starting.
- Fast song changes could show the previous song or a wrong playing state.
- Podcasts that resume in the middle no longer start their position at zero.
- Lyrics of a different song with a similar length are no longer picked from the search results.
- Lyrics with an offset tag, word timestamps or two lines at the same time are shown correctly, and unusual digits no longer break them.
- A song without lyrics is looked up again after an hour instead of only after a restart, and LRCLIB's request to slow down is respected.
- `maxWidth` values too small to show anything are raised to 200.

## 1.2.0

- The widget no longer closes on unexpected errors, such as album art it cannot decode. Errors are written to `%LOCALAPPDATA%\SpotifyTaskbarWidget\error.log` instead.
- "Lyrics unavailable" is retried after 5, 15, 30 and 60 seconds while the same song is playing.
- A locked or unreadable `config.json` no longer stops the widget from starting. Quoted numbers, comments and trailing commas in it are now accepted.
- A locked or unreadable lyrics cache file is downloaded again instead of leaving the lyrics blank.
- Lyrics found without a known song length are no longer cached, so a wrong match is not kept for good.
- The widget also hides for a fullscreen window on the main monitor when the focus is on another monitor.
- More robust handling of Spotify closing or restarting mid-song.
- Releases are now built, tested and published from the source by GitHub Actions, with a SHA-256 hash for the zip.

## 1.1.1

- Stop polling the Windows theme, and reuse the window class name buffer, to lower CPU and memory use.

## 1.1.0

- Lower resource use, more robust install and taskbar placement.

## 1.0.0

- First release: current Spotify song and synced lyrics from LRCLIB on the Windows 11 taskbar.
