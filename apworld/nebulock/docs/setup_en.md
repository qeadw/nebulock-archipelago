# Nebulock — Archipelago Setup Guide

## What you need

| | |
|---|---|
| **Nebulock** | Steam, app id `3444480` |
| **Archipelago** | 0.6.4 or newer ([releases](https://github.com/ArchipelagoMW/Archipelago/releases)) |
| **BepInEx** | 5.4.x, **x64** ([releases](https://github.com/BepInEx/BepInEx/releases)) |
| **`NebulockAP.dll`** | this repo — `plugin/build/NebulockAP.dll` |
| **`nebulock.apworld`** | this repo — `nebulock.apworld` |

---

## 1. Install the world (host / whoever generates)

Copy `nebulock.apworld` into your Archipelago install:

```
Archipelago\custom_worlds\nebulock.apworld
```

Default install path is `C:\ProgramData\Archipelago`.

## 2. Install BepInEx (every Nebulock player)

BepInEx is the mod loader. You only do this once.

### Find your Nebulock folder

In Steam, right-click **Nebulock** → **Manage** → **Browse local files**. That
opens the folder containing `Nebulock.exe`. Everything below goes *there*.

### Download the right file

Go to the [BepInEx releases page](https://github.com/BepInEx/BepInEx/releases)
and get the **5.4.x** asset named:

```
BepInEx_win_x64_5.4.23.5.zip
```

The exact version number will change. What matters:

* **`win`** and **`x64`** — Nebulock is 64-bit Windows
* **5.x**, not 6.x — 6 is a different, unstable line
* not the `IL2CPP` build — Nebulock is Mono

### Extract it into the game folder

Open the zip and drag its **contents** into the Nebulock folder — not the zip
folder itself. When you're done, `Nebulock.exe` and `winhttp.dll` sit side by
side:

```
Nebulock/
  Nebulock.exe
  winhttp.dll            <- from BepInEx
  doorstop_config.ini    <- from BepInEx
  BepInEx/               <- from BepInEx
  Nebulock_Data/
```

If you ended up with `Nebulock\BepInEx_win_x64_5.4.23.5\`, you went one level
too deep — move the contents up.

### Let it set itself up

Launch Nebulock once **from Steam**, wait for the main menu, then quit. BepInEx
creates its folders on that first run.

Check that it worked — this file should now exist:

```
Nebulock\BepInEx\LogOutput.log
```

If it doesn't, BepInEx isn't loading. The usual cause is the wrong build
(x86 instead of x64) or files extracted one folder too deep.

## 3. Install the mod

Copy both files into `Nebulock\BepInEx\plugins\`:

```
NebulockAP.dll
Archipelago.MultiClient.Net.dll
```

Both are in the [release](../../releases) zip. If you're building from source
instead, `Archipelago.MultiClient.Net.dll` comes from the
[NuGet package](https://www.nuget.org/packages/Archipelago.MultiClient.Net) —
a `.nupkg` is just a zip, so rename it to `.zip`, open it, and take
`lib/netstandard2.0/Archipelago.MultiClient.Net.dll`.

Launch the game from Steam. You should see `AP: connect...` on the main menu.

To uninstall everything, delete `BepInEx\`, `winhttp.dll` and
`doorstop_config.ini`. The game is untouched.

## 4. Make your YAML

Copy [`examples/Nebulock.yaml`](../examples/Nebulock.yaml) into Archipelago's
`Players` folder and change `name`. Every option has a default, so the minimum
viable file is:

```yaml
name: YourName
game: Nebulock
Nebulock: {}
```

## 5. Generate and host

Generate as normal (`ArchipelagoGenerate.exe`, or the website). Host the
resulting `.archipelago` file.

## 6. Connect

> **Launch Nebulock through Steam**, not by double-clicking `Nebulock.exe`.
> A direct launch fails `SteamAPI_Init()` and the game never reaches a normal
> frame loop — the mod loads but nothing else works. Use the Steam library or
> `steam://rungameid/3444480`.

On the **main menu** you will see a small `AP: connect...` tab in the top-left.
Click it, fill in:

* **Server** — `host:port`, e.g. `archipelago.gg:38281`
* **Slot** — your `name` from the YAML
* **Password** — only if the room has one

and press **Connect**. The panel shows your goal level and unlock counts once
connected.

The panel only appears on the main menu, so **connect before starting a run**.

---

## Playing

* **Buying an upgrade sends a check** — and grants you nothing. All power comes
  from Archipelago items.
* **Clearing a level sends a check.**
* **Levels stay locked** until their unlock item arrives (unless you turned
  `shuffle_levels` off). Level 1 is always open.
* Starting a new save is fine — the mod re-applies everything Archipelago has
  granted after the game wipes its stats. Any difficulty works.

## Troubleshooting

**Nothing appears on the main menu.**
Check `Nebulock\BepInEx\LogOutput.log` for
`Nebulock Archipelago 1.0.0 loaded.`. If it is missing, BepInEx did not load the
plugin — confirm you used the **x64** build and that the DLL is in
`BepInEx\plugins\`.

**The panel is there but nothing is gated.**
You are not connected. Without a connection the mod deliberately stays inert
and the game behaves exactly like vanilla.

**I want to see the log live.**
In `BepInEx\config\BepInEx.cfg` set `[Logging.Console] Enabled = true`.

**My stats dropped after connecting.**
Expected. Upgrades bought while disconnected grant their normal effect; once
connected, Archipelago becomes the sole authority and your stats reflect only
what it has actually given you.
