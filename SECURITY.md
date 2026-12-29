# Security and privacy

## Reporting a problem

Please do not open a public issue for a security problem. Report it privately instead: open the repository's **Security** tab and choose [**Report a vulnerability**](https://github.com/melementi/SpotifyTaskbarWidget/security/advisories/new).

Only the [latest release](https://github.com/melementi/SpotifyTaskbarWidget/releases/latest) gets fixes.

## What goes over the network

The widget has no analytics or crash reporting and sends nothing to the developer. It needs no Spotify login or API key: it reads the current song from, and sends the buttons' commands to, the Windows media controls.

The only service it contacts is [LRCLIB](https://lrclib.net), over HTTPS, to look up lyrics. It sends:

- the song title and artist name, sometimes with extras such as "Remastered" or featured artists removed;
- the song length in seconds, when known.

As with any web request, LRCLIB also sees your IP address, and a `User-Agent` header that names the widget, its version and this repository.

## What is stored on your PC

Everything is under `%LOCALAPPDATA%\SpotifyTaskbarWidget`:

| Item | Contents |
| --- | --- |
| `config.json` | Your settings. |
| `lyrics\` | Cached lyrics as plain JSON. Each file name is a SHA-256 hash of the artist, title and length. |
| `error.log` | Unexpected errors, limited in size. It is never sent anywhere. |

The install commands in the [README](README.md#install) also copy the program to `%LOCALAPPDATA%\Programs\SpotifyTaskbarWidget` and add it to your sign-in programs. Neither installing nor running the widget needs administrator rights.
