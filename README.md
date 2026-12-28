# Race Flag RGB

A SimHub plugin that shows race flags on your PC's RGB lighting. Yellow, blue, green, white, black, red,
chequered, meatball, debris, full course yellow and one lap to green, from any game SimHub supports.

Project page: https://jonesyj83.github.io/race-flag-rgb · Licence: MIT

<a href="https://buymeacoffee.com/jonesy"><img src="docs/support.svg" alt="Buy me a beer" height="46"></a>

## How it works

```
Game -> SimHub -> Race Flag RGB plugin -> output -> your lights
                  (picks one flag,        SignalRGB, OpenRGB
                   decides the look)      WLED, Hue... (later)
```

- **`src/RaceFlagRGB/Core`**: the flag logic. No SimHub code, so it's easy to test and reuse.
  `FlagEngine` picks the most important flag, `FlagStyles` decides how each flag looks.
- **`src/RaceFlagRGB/Outputs`**: lighting systems. Each implements `IRgbOutput`.
  - `SignalRgbOutput`: rewrites the SignalRGB effect file with the current look built in, whenever it changes.
    SignalRGB reloads a changed effect in about 60 ms. Effects can't be fed over the network instead:
    SignalRGB runs them in an HTTPS page that blocks `http://127.0.0.1`, `ws://` and `file://`, and its
    control API needs SignalRGB Pro.
  - `OpenRgbOutput` / `OpenRgbClient`: talks to OpenRGB's SDK server (protocol version 0, port 6742) and
    animates every device itself at about 30 frames a second, using `Core/LightRenderer`, which mirrors the
    SignalRGB effect's drawing so both look the same.
- **`effects/SignalRGB/Race Flag Lights.html`**: the SignalRGB effect. It's built into the plugin DLL,
  and the plugin copies it to `Documents\WhirlwindFX\Effects` for the user.

Flag priority, highest first: red, black, chequered, full course yellow, yellow, debris, meatball, blue,
white, one lap to green, green. Green stays lit until another flag comes out, and chequered stays lit until
you leave the session. While racing with no flag out the lights go off; your idle colour only shows outside
a race (you can switch that off on the plugin's SimHub page).

## Build and install

Needs the .NET SDK and SimHub installed.

```powershell
.\scripts\install.ps1 -StartSimHub
```

Close SimHub first. The script builds, copies `RaceFlagRGB.dll` into SimHub's folder (asks for admin), and restarts SimHub.
SimHub will ask to enable the new plugin the first time.

## Use

1. In SimHub, open **Race Flag RGB** in the left menu. Use **Test a flag** to try each flag.
2. **SignalRGB:** choose the **Race Flag Lights** effect. Set your idle colour in its settings.
   If the lights ever go dark, select another effect and then Race Flag Lights again.
3. **OpenRGB:** in OpenRGB open Settings, SDK Server, Start Server. Then on the plugin's SimHub page set
   **Lighting app** to **OpenRGB** and set the idle colour there. The plugin drives one lighting app at a
   time, so SignalRGB and OpenRGB never fight over the same devices.
4. Drive. The SimHub page shows what's on and each output's status.

**Updates:** the plugin checks this repo's GitHub releases when SimHub starts and every 12 hours (you can
switch that off). When there's a newer version, a banner at the top of its SimHub page offers **Install update**:
it downloads the release's `RaceFlagRGB.dll`, checks it against GitHub's SHA-256 and its version number, and
swaps it in; restart SimHub to finish. If SimHub isn't running as administrator, use the download link instead.

To publish an update: bump `<Version>` in `RaceFlagRGB.csproj`, build, and create a GitHub release tagged
`vX.Y.Z` with `RaceFlagRGB.dll` attached (that exact file name).

The plugin also adds SimHub properties (`RaceFlagRgbPlugin.CurrentFlag`) and actions (`TestYellow`, `StopTest`, ...)
that you can map to a button box or Stream Deck.

## Support

Race Flag RGB is free. If it's useful to you, [buy me a beer](https://buymeacoffee.com/jonesy). No obligation,
and nothing in the plugin is locked behind it.

## Roadmap

- More outputs: WLED, Philips Hue, Corsair iCUE, Razer Chroma
- Custom colours and styles per flag
- More events: pit limiter, shift lights on the case, start lights, damage
