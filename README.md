# Nebulock for Archipelago

Play [Nebulock](https://store.steampowered.com/app/3444480/) in an
[Archipelago](https://archipelago.gg) multiworld.

Buying upgrades no longer makes you stronger — it sends a check. Your actual
power arrives as items from the multiworld, and the levels stay locked until
someone finds their unlocks.

**214 checks:** 189 upgrade purchases + 25 level completions.

---

## What you need

* [Nebulock](https://store.steampowered.com/app/3444480/) on Steam
* [Archipelago](https://github.com/ArchipelagoMW/Archipelago/releases) 0.6.4+
* [BepInEx 5.4.x **x64**](https://github.com/BepInEx/BepInEx/releases)
* `nebulock.apworld` and `NebulockAP.dll` from
  [Releases](../../releases)

## Install

**The world** (whoever generates the seed):

```
Archipelago\custom_worlds\nebulock.apworld
```

**BepInEx** (every Nebulock player, once):

1. In Steam: right-click Nebulock → **Manage** → **Browse local files**.
2. Download **`BepInEx_win_x64_5.4.x.zip`** from
   [BepInEx releases](https://github.com/BepInEx/BepInEx/releases) — the
   `win_x64` one, version 5, not the IL2CPP build.
3. Drag the zip's **contents** into that folder, so `winhttp.dll` ends up next
   to `Nebulock.exe`.
4. Run the game once from Steam, then quit. `BepInEx\LogOutput.log` should now
   exist — if it doesn't, BepInEx isn't loading.

**The mod:**

Put `NebulockAP.dll` and `Archipelago.MultiClient.Net.dll` into
`Nebulock\BepInEx\plugins\`.

To uninstall, delete `BepInEx\`, `winhttp.dll` and `doorstop_config.ini`.

Stuck? The [Setup Guide](docs/SETUP.md) has the long version, including the
exact folder layout and troubleshooting.

## Play

Copy [`examples/Nebulock.yaml`](examples/Nebulock.yaml) into Archipelago's
`Players` folder, change `name`, and generate as usual.

> **Start the game from Steam**, not by double-clicking `Nebulock.exe` — a
> direct launch can't initialise Steam and the game never really starts.

On the main menu, click the small **`AP: connect...`** tab in the top-left,
enter the server address and your slot name, and hit **Connect**. Do this
*before* starting a run — the panel is only on the main menu.

Full walkthrough: **[Setup Guide](docs/SETUP.md)**

## Options

| Option | Default | What it does |
|---|---|---|
| `goal_level` | 25 | Level you must clear to win. Lower it for a shorter game. |
| `shuffle_levels` | true | Lock levels behind unlock items. Off = whole map open. |
| `upgrade_requirement` | standard | How much power logic thinks you need per level. |
| `resource_filler_weight` | 100 | How much filler becomes Resource Caches. |
| `death_link` | false | Share deaths with other players. |

## Notes

* Starting a new save is fine on any difficulty — the mod re-applies everything
  Archipelago has given you.
* Upgrades bought while *disconnected* work normally. Once you connect,
  Archipelago becomes the source of truth, so your stats may drop to match what
  it has actually sent you.

## Building it yourself

```
plugin\build.bat
```

Uses the Roslyn compiler from MSBuild Build Tools — no .NET SDK needed.
Reference assemblies aren't included in this repo; see
[How it works](docs/HOW-IT-WORKS.md#building) for the list.

## Docs

* **[Setup Guide](docs/SETUP.md)** — install and troubleshooting
* **[How it works](docs/HOW-IT-WORKS.md)** — the design, the hooks, and the
  things that went wrong
* [`docs/checks.tsv`](docs/checks.tsv) — every check and its id
