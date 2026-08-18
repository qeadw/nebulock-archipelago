# How it works

Two halves. A **Python APWorld** that tells Archipelago what the game contains,
and a **C# BepInEx plugin** that makes the running game obey it.

```
  Archipelago server
        │  websocket (Archipelago.MultiClient.Net)
        ▼
  NebulockAP.dll  ──Harmony──►  Assembly-CSharp.dll
   · sends checks                (Nebulock's own code)
   · applies items
   · gates levels
```

---

## Why this game is easy to mod

Nebulock is Unity **Mono**, not IL2CPP, and ships an unobfuscated
`Assembly-CSharp.dll` with plain English type names. Every hook below was found
by reading the shipped assembly with Mono.Cecil — no reverse engineering of
machine code, no struct offsets, no memory scanning.

`MonoBleedingEdge/` present and no `GameAssembly.dll` is the tell.

---

## The item / location model

Upgrade nodes are **multi-level**: 87 nodes hold **189 purchasable levels**
between them (31 are single-level, one goes to 6). So:

```
214 locations = 189 upgrade levels + 25 level completions
213 items     = 189 upgrade levels + 24 level unlocks   (level 1 is free)
```

Every *level* is a location and every *level* is an item. An earlier design used
one item per node, which gave 88 levels of power against vanilla's 189 — players
would have finished at roughly half strength.

Nodes sharing a base name collapse into one **Progressive** item with one copy
per level, so the pool reads meaningfully:

```
Progressive Damage       x21   across 7 nodes
Progressive Max Health   x15   across 8 nodes
Drones Unlock            x1    (single-level, keeps its own name)
```

**Location ids** are `BASE_ID + node*8 + (level-1)`. Node ids reach 89 and levels
reach 6, so the largest offset is 713 — clear of `LEVEL_OFFSET` at 1000.

The flattened node order per group ships in `slot_data`, so the client knows the
Nth `Progressive Damage` applies one level to a specific node. There is no
duplicate table in C# to drift out of sync.

### Tables come from the runtime, not the assets

The shipped `resources.assets` defines upgrade ids **62 and 63 that the game
never registers**, and omits **88, which it does**. Building the tables from the
asset names would have produced two permanently unreachable locations — an
unbeatable seed. The tables are therefore derived from the live
`UpgradesManager.UpgradesDatas` dictionary.

---

## Logic

Only two things gate progress:

* **Access** — a level needs its unlock item (when `shuffle_levels` is on).
* **Power** — a level needs enough *mechanic* upgrades to survive.

"Power" counts only the ~15 groups that unlock a **capability** (extra bullets,
bounce, shields, drones, explosives, usable items), not the ones that scale a
number. Those are the progression items; everything else is `useful`.

Because buying is decoupled from unlocking, the upgrade tree is open as soon as
you can play a level. Sphere 1 has ~16 reachable locations. When purchases
required their own unlock item the world was a 1:1 chain of about two.

**Levels never gate levels.** Fill will otherwise place *Level 5 Unlock* on
*Complete Level 25*, which is solvable but nonsense to play. Level completion
locations carry an `item_rule` excluding level unlocks.

---

## The hooks

All signatures read from the shipped assembly with Mono.Cecil.

| Method | Patch | Purpose |
|---|---|---|
| `UpgradesManager.TryUpgrade(string, Transform) -> bool` | postfix | buying sends a check |
| `LevelEndScreen.StartLevelEnd(bool isWin)` | postfix | clearing sends a check; goal ends the run |
| `LevelSelectInfoBox.IsLevelOpened(int) -> bool` | postfix | Archipelago owns level access |
| `UpgradesManager.UpgradeData.UpdateUpgradeValuesFromScrObj(int)` | **prefix** | suppresses the purchase's own benefit |
| `SaveManager.ClearLoadedValues()` | postfix | re-apply grants after a save wipe |
| `AudioManager.Update()` | postfix | per-frame anchor (see below) |

### Buying grants nothing

`UpgradeData.UpdateUpgradeValuesFromScrObj` is the *single* method that applies
every stat change — it walks the ScriptableObject's value pairs calling
`ValuesManager.AddInt` / `AddFloat`. The IL makes this unambiguous:

```
BuyUpgrade():
  SetUpgradeLevel(current+1)              bookkeeping
  UpdateUpgradeValuesFromScrObj(1)        the entire benefit
  SubtractResourceAndRisePrice()          the cost
```

A prefix blocks it while connected, so a purchase is a pure check. The plugin
then calls that same method itself when an item arrives. It stays blocked during
save loading too — Archipelago is the sole authority on what you have.

### Node identity

Node ids come from the ScriptableObject's **asset name** (`1-Damage-1` → 1),
**not** from `UpgradeKey`, which is an authored string like
`Upgrade_BulletDamage` with no number in it. Reading the wrong field silently
breaks both check-sending and item-granting, with no error.

### Level access must be able to open, not only close

The game's own rule is `IsLevelOpened(id) -> CompletedLevelID >= id - 1`. A
postfix that only ever sets `__result = false` can close a level but never open
one, so a received unlock does nothing. The patch sets the result outright:
open iff level 1, or the unlock has been received.

### Saves wipe everything

`MenuManager.LoadNewGame` and `SaveManager.LoadSaveGameData` both call
`ClearLoadedValues`, which runs `ValuesManager.ClearValues()` and reloads base
values. Anything applied dies with it. On that signal the plugin re-queues every
granted level and re-applies once the upgrade tree is rebuilt — which also
handles ordering, since the tree is rebuilt *after* the wipe. Difficulty is
irrelevant; all of them take this path.

### Items arriving before slot data

Items stream in during login, before `TryConnectAndLogin` returns and the group
map has been parsed. Those are buffered and drained once the map exists.
Dropping them silently cost two `Progressive Damage` in testing.

### Checks are idempotent

`LevelManager.Update` starts the `ILevelEnded` coroutine and can do so on more
than one frame, so a single win fires `StartLevelEnd` repeatedly. Sent locations
are tracked per session.

---

## Getting the UI to render at all

Three stacked problems, each masking the next, all with the identical symptom:
plugin loads, patches apply, no errors, nothing on screen.

1. **Launch through Steam.** Running `Nebulock.exe` directly fails
   `SteamAPI_Init()` and the game never reaches a normal frame loop.

2. **The game destroys our GameObject.** One created during BepInEx's `Awake`,
   before the first scene finishes loading, is torn down by that scene
   transition — `DontDestroyOnLoad` notwithstanding. `EnsureUi()` re-creates it,
   driven from the `AudioManager.Update` hook, the one callback that reliably
   runs in every scene. In practice it respawns exactly once.

3. **`Plugin.Instance` is itself a destroyed MonoBehaviour**, which is why the
   plugin's own `Update`/`OnGUI` never fire. Unity's overloaded `==` reports
   destroyed objects as null, so a `Plugin.Instance != null` guard silently
   skipped the draw call forever. All menu state and methods are `static`.

The panel is also gated on `MenuManager.singleton`, a static field pointing at a
scene object — it reads null the moment that scene unloads, which is exactly
"left the main menu", with no scene names hardcoded.

Legacy `UnityEngine.Input` throws in this game because `Unity.InputSystem` is the
active handler, so the menu never depends on a hotkey; F5 is a bonus that
disables itself.

---

## Building

```
plugin\build.bat
```

Compiles with the Roslyn `csc.exe` that ships with MSBuild Build Tools — no .NET
SDK required. References live in `plugin\lib\` and are **not** in this repo: they
are the game's own assemblies plus BepInEx, Harmony and
`Archipelago.MultiClient.Net`. Gather them yourself:

| From | Files |
|---|---|
| `Nebulock_Data\Managed\` | `Assembly-CSharp.dll`, `UnityEngine*.dll`, `mscorlib.dll`, `netstandard.dll`, `Newtonsoft.Json.dll` |
| BepInEx 5 x64 release | `BepInEx.dll`, `0Harmony.dll` |
| NuGet | `Archipelago.MultiClient.Net.dll` (netstandard2.0) |

## Known gaps

* Received-item state lives in memory for the session. The server re-sends on
  reconnect so nothing is lost, but the plugin does not persist it alongside the
  save.
* The AP client warns it does not support compressed websockets — an artifact of
  the netstandard2.0 build. The `net45` build with `websocket-sharp` would clear
  that and the `400 Bad Request` retry seen on connect.
* `AchievementsManager.AddAchievment` is unhooked — an easy source of extra
  locations if the pool ever needs widening.
