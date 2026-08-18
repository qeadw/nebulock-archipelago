// NebulockAP.cs -- Archipelago client plugin for Nebulock (BepInEx 5 / Harmony).
//
// Nebulock is Unity + Mono with an unobfuscated Assembly-CSharp, so this is
// ordinary managed interop -- no reverse engineering required. Everything
// below is patched against signatures read out of the shipped assembly:
//
//   UpgradesManager.TryUpgrade(string upgradeKey, Transform) -> bool
//   UpgradesManager.UpgradeData.IsAvaliableToUpgrade()       -> bool
//   LevelSelectInfoBox.IsLevelOpened(int levelID)            -> bool
//   LevelEndScreen.StartLevelEnd(bool isWin)
//
// The two "gate" patches are what make randomisation real: an upgrade is not
// purchasable and a level is not enterable until Archipelago has sent the
// matching item, regardless of what the save file says.
//
// Id scheme mirrors the APWorld's Data.py exactly so both sides agree without
// a translation table:
//     upgrade id N -> BASE_ID + N          (game's own ScriptableObject number)
//     level    id N -> BASE_ID + 1000 + N

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.MultiClient.Net.BounceFeatures.DeathLink;
using Archipelago.MultiClient.Net.Packets;

namespace NebulockAP
{
    [BepInPlugin(GUID, NAME, VERSION)]
    public class Plugin : BaseUnityPlugin
    {
        public const string GUID = "com.qeadw.nebulockap";
        public const string NAME = "Nebulock Archipelago";
        public const string VERSION = "1.0.0";

        public const long BASE_ID = 8270000L;
        public const long LEVEL_OFFSET = 1000L;
        public const long ITEM_OFFSET = 2000L;

        internal static Plugin Instance;
        internal static ManualLogSource Log;

        // Items Archipelago has granted us this session.
        internal static readonly HashSet<int> UnlockedUpgrades = new HashSet<int>();
        internal static readonly HashSet<int> UnlockedLevels = new HashSet<int>();
        internal static bool Connected;

        // Level 1 is always playable; it is never an item.
        internal const int FIRST_LEVEL = 1;

        internal static ArchipelagoSession Session;
        internal static DeathLinkService DeathLink;
        internal static int GoalLevel = 25;
        internal static bool ShuffleLevels = true;
        internal static bool DeathLinkOn;

        private static ConfigEntry<string> _host, _slot, _password;
        private static string _status = "Not connected";
        private static bool _guiSeen;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            _host = Config.Bind("Archipelago", "Server", "archipelago.gg:38281",
                "Server address as host:port.");
            _slot = Config.Bind("Archipelago", "SlotName", "",
                "Your player/slot name in the multiworld.");
            _password = Config.Bind("Archipelago", "Password", "",
                "Room password, if the room has one.");

            var h = new Harmony(GUID);
            h.PatchAll(typeof(Patches));
            PatchNested();
            foreach (var m in h.GetPatchedMethods())
                Log.LogInfo("harmony patched: " + m.DeclaringType?.FullName
                             + "." + m.Name);

            EnsureUi();
            Log.LogInfo(NAME + " " + VERSION + " loaded.");
        }

        // UpgradeData is a nested type (UpgradesManager+UpgradeData), so it is
        // patched manually rather than by attribute.
        private void PatchNested()
        {
            var t = AccessTools.TypeByName("UpgradesManager+UpgradeData");
            if (t == null)
            {
                Log.LogError("UpgradesManager+UpgradeData not found; "
                             + "upgrade gating disabled.");
                return;
            }
            UpgradeDataType = t;
            ApplyValues = AccessTools.Method(t, "UpdateUpgradeValuesFromScrObj");
            if (ApplyValues == null)
            {
                Log.LogError("UpdateUpgradeValuesFromScrObj not found; "
                             + "upgrades would still grant their own benefit.");
                return;
            }
            // This one method applies every stat change (ValuesManager.AddInt /
            // AddFloat over the ScriptableObject's value pairs). Blocking it
            // makes buying an upgrade a pure location check, and lets the
            // benefit arrive as an Archipelago item instead.
            var pre = AccessTools.Method(typeof(Patches),
                                         nameof(Patches.ApplyValues_Pre));
            new Harmony(GUID).Patch(ApplyValues, prefix: new HarmonyMethod(pre));
            Log.LogInfo("Patched UpgradeData.UpdateUpgradeValuesFromScrObj "
                        + "(purchases no longer grant their benefit)");
        }

        internal static MenuHost Ui;
        internal static Type UpgradeDataType;
        internal static MethodInfo ApplyValues;
        // item id -> the game's upgrade node ids, in tree order (from slot data)
        internal static readonly Dictionary<long, List<int>> Groups =
            new Dictionary<long, List<int>>();
        // how many copies of each progressive item we have received
        internal static readonly Dictionary<long, int> Received =
            new Dictionary<long, int>();
        // set only while we deliberately apply an upgrade's values
        internal static bool Granting;
        // items received before slot data arrived
        private static readonly List<KeyValuePair<long, string>> _early =
            new List<KeyValuePair<long, string>>();
        private static int _uiSpawns;

        /// <summary>
        /// Creates (or re-creates) the object that hosts the menu.
        /// Something in this game tears down our GameObject, so this is
        /// called from the per-frame Harmony hook as well as from Awake --
        /// the spawn counter tells us how often it is being lost.
        /// </summary>
        internal static void EnsureUi()
        {
            if (Ui != null) return;
            var go = new GameObject("NebulockAP_UI");
            UnityEngine.Object.DontDestroyOnLoad(go);
            Ui = go.AddComponent<MenuHost>();
            _uiSpawns++;
            if (_uiSpawns <= 5)
                Log.LogDebug($"UI host created (spawn #{_uiSpawns}).");
        }

        // ------------------------------------------------------------ ids

        /// <summary>
        /// Upgrade nodes are multi-level (87 nodes, 189 levels), so every level
        /// is its own location: BASE_ID + node*8 + (level-1). Node ids reach 89
        /// and levels reach 6, so the largest offset is 713 -- comfortably below
        /// LEVEL_OFFSET.
        /// </summary>
        internal static long UpgradeLocationId(int node, int level)
            => BASE_ID + node * 8 + (level - 1);

        internal static long LevelLocationId(int level)
            => BASE_ID + LEVEL_OFFSET + level;

        /// <summary>
        /// The node id is the leading integer of the ScriptableObject's ASSET
        /// name ("1-Damage-1" -> 1). Note this is NOT UpgradeKey: that field is
        /// an authored string like "Upgrade_BulletDamage" with no number in it.
        /// Reading the wrong one silently breaks both checks and grants.
        /// </summary>
        internal static bool TryUpgradeNumber(string upgradeKey, out int number)
        {
            number = 0;
            if (string.IsNullOrEmpty(upgradeKey)) return false;
            int dash = upgradeKey.IndexOf('-');
            string head = dash > 0 ? upgradeKey.Substring(0, dash) : upgradeKey;
            return int.TryParse(head, NumberStyles.Integer,
                                CultureInfo.InvariantCulture, out number);
        }

        // ----------------------------------------------------- connection

        internal static void Connect()
        {
            try
            {
                var parts = _host.Value.Split(':');
                string host = parts[0];
                int port = parts.Length > 1 ? int.Parse(parts[1]) : 38281;

                Session = ArchipelagoSessionFactory.CreateSession(host, port);
                Session.Items.ItemReceived += OnItemReceived;
                Session.Socket.ErrorReceived += (e, msg) =>
                    Log.LogError("AP socket error: " + msg);
                Session.Socket.SocketClosed += _ =>
                {
                    Connected = false;
                    _status = "Disconnected";
                };

                var result = Session.TryConnectAndLogin(
                    "Nebulock", _slot.Value, ItemsHandlingFlags.AllItems,
                    new Version(0, 6, 4), null, null,
                    string.IsNullOrEmpty(_password.Value) ? null : _password.Value);

                if (result is LoginSuccessful ok)
                {
                    Connected = true;
                    ClearSentCache();
                    _status = "Connected as " + _slot.Value;
                    ReadSlotData(ok.SlotData);
                    if (DeathLinkOn)
                    {
                        DeathLink = Session.CreateDeathLinkService();
                        DeathLink.EnableDeathLink();
                        DeathLink.OnDeathLinkReceived += _ => Patches.PendingDeath = true;
                    }
                    Log.LogInfo(_status);
                }
                else
                {
                    var fail = (LoginFailure)result;
                    _status = "Failed: " + string.Join("; ", fail.Errors);
                    Log.LogError(_status);
                }
            }
            catch (Exception e)
            {
                _status = "Error: " + e.Message;
                Log.LogError(e.ToString());
            }
        }

        private static void ReadSlotData(Dictionary<string, object> slot)
        {
            if (slot == null) return;
            object v;
            if (slot.TryGetValue("goal_level", out v))
                GoalLevel = Convert.ToInt32(v);
            if (slot.TryGetValue("shuffle_levels", out v))
                ShuffleLevels = Convert.ToBoolean(v);
            if (slot.TryGetValue("death_link", out v))
                DeathLinkOn = Convert.ToBoolean(v);

            Groups.Clear();
            if (slot.TryGetValue("groups", out v) && v != null)
            {
                // {"8272000": [1,12,14,...], ...} -- item id to node ids
                var raw = v as Newtonsoft.Json.Linq.JObject;
                if (raw != null)
                {
                    foreach (var kv in raw)
                    {
                        long id;
                        if (!long.TryParse(kv.Key, out id)) continue;
                        var list = new List<int>();
                        foreach (var n in kv.Value) list.Add((int)n);
                        Groups[id] = list;
                    }
                }
                Log.LogInfo($"slot data: {Groups.Count} upgrade groups");
                if (_early.Count > 0)
                {
                    Log.LogInfo($"draining {_early.Count} item(s) that arrived "
                                + "before slot data");
                    var copy = new List<KeyValuePair<long, string>>(_early);
                    _early.Clear();
                    foreach (var kv in copy)
                        if (Groups.ContainsKey(kv.Key))
                            GrantUpgrade(kv.Key, kv.Value);
                        else
                            Log.LogWarning($"unrecognised early item {kv.Key}");
                }
            }
            Log.LogInfo($"slot data: goal={GoalLevel} shuffleLevels={ShuffleLevels} "
                        + $"deathlink={DeathLinkOn}");
        }

        private static void OnItemReceived(Archipelago.MultiClient.Net.Helpers.IReceivedItemsHelper helper)
        {
            while (helper.Any())
            {
                var item = helper.DequeueItem();
                long id = item.ItemId;
                if (id >= BASE_ID + LEVEL_OFFSET && id < BASE_ID + ITEM_OFFSET)
                {
                    int lvl = (int)(id - BASE_ID - LEVEL_OFFSET);
                    UnlockedLevels.Add(lvl);
                    Log.LogInfo("Received Level " + lvl + " Unlock");
                }
                else if (Groups.Count == 0)
                {
                    // Items stream in during login, before slot data (and with
                    // it the group map) has been read. Buffer rather than drop:
                    // silently discarding these cost two Progressive Damage.
                    _early.Add(new KeyValuePair<long, string>(id, item.ItemName));
                }
                else if (Groups.ContainsKey(id))
                {
                    GrantUpgrade(id, item.ItemName);
                }
                else
                {
                    Log.LogWarning($"unrecognised item id {id} "
                                   + $"('{item.ItemName}') -- ignored");
                }
            }
        }

        /// <summary>
        /// Applies the next tier of a progressive upgrade group by calling the
        /// game's own value-application method on the matching UpgradeData.
        /// The Nth copy of "Progressive Damage" applies the Nth node id that
        /// the APWorld listed for that group.
        /// </summary>
        private static void GrantUpgrade(long itemId, string itemName)
        {
            int have;
            Received.TryGetValue(itemId, out have);
            Received[itemId] = have + 1;

            var nodes = Groups[itemId];
            if (have >= nodes.Count)
            {
                Log.LogWarning($"{itemName}: received more copies than the "
                               + $"group has nodes ({nodes.Count}); ignoring.");
                return;
            }
            int node = nodes[have];
            UnlockedUpgrades.Add(node);
            Log.LogInfo($"Received {itemName} #{have + 1} -> upgrade node {node}");
            // One received copy == one level applied. Nodes are multi-level, so
            // the same node legitimately repeats: "Progressive Damage" x3 all
            // target node 1. Deduplicating by node here silently dropped every
            // copy after the first.
            Pending.Add(node);
        }

        /// <summary>
        /// Starting a save wipes every stat: MenuManager.LoadNewGame and
        /// SaveManager.LoadSaveGameData both call ClearLoadedValues, which
        /// runs ValuesManager.ClearValues + LoadBaseValues. Anything we had
        /// applied dies with it, so on that signal we forget what we applied
        /// and re-queue the entire set Archipelago has granted. The frame hook
        /// then re-applies them once the upgrade tree exists again, which also
        /// takes care of the ordering (the tree is rebuilt *after* the wipe).
        /// Difficulty is irrelevant -- this is the same path for all of them.
        /// </summary>
        internal static void RebuildPending(string reason)
        {
            Pending.Clear();
            foreach (var kv in Received)
            {
                List<int> nodes;
                if (!Groups.TryGetValue(kv.Key, out nodes)) continue;
                int n = Math.Min(kv.Value, nodes.Count);
                for (int i = 0; i < n; i++) Pending.Add(nodes[i]);
            }
            Log.LogInfo($"{reason}: re-applying {Pending.Count} granted upgrade(s)");
        }

        internal static readonly List<int> Pending = new List<int>();

        private static void ApplyNode(object data, int node, string label)
        {
            try
            {
                Granting = true;
                ApplyValues.Invoke(data, new object[] { 1 });
                Log.LogInfo($"Applied {label} -> upgrade node {node}");
            }
            catch (Exception e) { Log.LogError("grant failed: " + e); }
            finally { Granting = false; }
        }

        /// <summary>Replays grants that arrived before the tree existed.</summary>
        internal static void ApplyPending()
        {
            if (Pending.Count == 0) return;
            for (int i = Pending.Count - 1; i >= 0; i--)
            {
                int node = Pending[i];
                var data = FindUpgradeData(node);
                if (data == null) continue;          // tree not built yet
                ApplyNode(data, node, "granted upgrade");
                Pending.RemoveAt(i);
            }
        }

        /// <summary>Finds the UpgradeData whose key starts with this node id.</summary>
        private static object FindUpgradeData(int node)
        {
            var f = AccessTools.Field(typeof(UpgradesManager), "UpgradesDatas");
            var dict = f?.GetValue(null) as System.Collections.IDictionary;
            if (dict == null) return null;
            foreach (var val in dict.Values)
                if (NodeIdOf(val) == node) return val;
            return null;
        }

        /// <summary>Node id of an UpgradeData, from its asset name.</summary>
        internal static int LevelOf(object upgradeData)
        {
            if (upgradeData == null || UpgradeDataType == null) return 0;
            var f = AccessTools.Field(UpgradeDataType, "UpgradeLevel_Current");
            return f == null ? 0 : (int)f.GetValue(upgradeData);
        }

        internal static int NodeIdOf(object upgradeData)
        {
            if (upgradeData == null || UpgradeDataType == null) return 0;
            var soF = AccessTools.Field(UpgradeDataType, "upgradeScrObj");
            var so = soF?.GetValue(upgradeData) as UnityEngine.Object;
            if (so == null) return 0;
            int n;
            return TryUpgradeNumber(so.name, out n) ? n : 0;
        }

        private static bool _dumped;

        /// <summary>
        /// Logs how the game actually identifies upgrades. We key everything on
        /// the numeric prefix of the ScriptableObject asset name ("1-Damage-1"),
        /// but UpgradeKey is a separate authored field and may not match --
        /// which would break both check-sending and item-granting.
        /// </summary>
        internal static void DumpKeysOnce()
        {
            if (_dumped || UpgradeDataType == null) return;
            var f = AccessTools.Field(typeof(UpgradesManager), "UpgradesDatas");
            var dict = f?.GetValue(null) as System.Collections.IDictionary;
            if (dict == null || dict.Count == 0) return;
            _dumped = true;
            var keyF = AccessTools.Field(UpgradeDataType, "UpgradeKey");
            var soF = AccessTools.Field(UpgradeDataType, "upgradeScrObj");
            int totalLevels = 0;
            var maxF0 = AccessTools.Field(UpgradeDataType, "UpgradeLevel_Max");
            foreach (System.Collections.DictionaryEntry e0 in dict)
                totalLevels += (int)maxF0.GetValue(e0.Value);
            Log.LogInfo($"--- upgrade identity dump ({dict.Count} nodes, "
                        + $"{totalLevels} total purchasable levels) ---");
            int i = 0;
            foreach (System.Collections.DictionaryEntry e in dict)
            {
                if (i++ >= 200) break;
                var so = soF.GetValue(e.Value) as UnityEngine.Object;
                var maxF = AccessTools.Field(UpgradeDataType, "UpgradeLevel_Max");
                var curF = AccessTools.Field(UpgradeDataType, "UpgradeLevel_Current");
                Log.LogInfo($"    asset='{(so == null ? "null" : so.name)}'  "
                            + $"level={curF.GetValue(e.Value)}/{maxF.GetValue(e.Value)}");
            }
        }

        private static readonly HashSet<long> _sent = new HashSet<long>();

        /// <summary>
        /// Idempotent. LevelManager.Update starts the ILevelEnded coroutine and
        /// can do so on more than one frame, so StartLevelEnd fires repeatedly
        /// for a single win; likewise a multi-level upgrade node is bought
        /// several times but is only ever one location. The server ignores
        /// duplicates, but sending them is still wrong and makes the log lie.
        /// </summary>
        internal static void SendCheck(long locationId)
        {
            if (!Connected || Session == null) return;
            if (!_sent.Add(locationId)) return;
            Session.Locations.CompleteLocationChecks(locationId);
            Log.LogInfo("Sent check " + locationId);
        }

        internal static void ClearSentCache() { _sent.Clear(); }

        internal static void SendGoal()
        {
            if (!Connected || Session == null) return;
            Session.SetGoalAchieved();
            Log.LogInfo("Goal reached, notified server.");
        }

        // ------------------------------------------------------------- ui

        private static bool _legacyInputBroken;
        private static bool _expanded;

        internal static void TickInput()
        {
            // This game ships Unity.InputSystem, and when that is the active
            // handler every access to the legacy UnityEngine.Input class
            // throws. The menu therefore never depends on a hotkey -- the
            // hotkey is a bonus that disables itself if unavailable.
            if (_legacyInputBroken) return;
            try
            {
                if (Input.GetKeyDown(KeyCode.F5)) _expanded = !_expanded;
            }
            catch (Exception e)
            {
                _legacyInputBroken = true;
                Log.LogWarning("Legacy Input unavailable (Input System package "
                               + "is active); use the on-screen button. ["
                               + e.GetType().Name + "]");
            }
        }

        internal static void DrawMenu()
        {
            if (!_guiSeen) { _guiSeen = true;
                Log.LogDebug($"menu drawing. screen={Screen.width}x{Screen.height}"); }

            // Only show on the main menu. MenuManager.singleton is a static
            // field pointing at a scene object, so it reads as null (Unity's
            // overloaded ==) the moment that scene unloads -- which is exactly
            // "the player left the main menu", with no scene names hardcoded.
            // An established AP session deliberately survives; only the UI goes.
            if (MenuManager.singleton == null)
            {
                _expanded = false;   // reopen collapsed next time we're back
                return;
            }

            GUI.depth = -9999;
            // Collapsed: a single small tab, so it never covers the game.
            if (!_expanded)
            {
                if (GUI.Button(new Rect(10, 10, 150, 26),
                               Connected ? "AP: connected" : "AP: connect..."))
                    _expanded = true;
                return;
            }

            const int w = 360, h = 232;
            GUILayout.BeginArea(new Rect(10, 10, w, h), GUI.skin.box);

            GUILayout.BeginHorizontal();
            GUILayout.Label("<b>Archipelago</b>");
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("hide", GUILayout.Width(50))) _expanded = false;
            GUILayout.EndHorizontal();

            GUILayout.Label(_status);
            GUILayout.Space(4);

            GUI.enabled = !Connected;
            Row("Server", _host);
            Row("Slot", _slot);
            Row("Password", _password);
            GUI.enabled = true;

            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            if (!Connected)
            {
                if (GUILayout.Button("Connect")) Connect();
            }
            else
            {
                if (GUILayout.Button("Disconnect")) Disconnect();
            }
            GUILayout.EndHorizontal();

            if (Connected)
            {
                GUILayout.Space(4);
                GUILayout.Label($"goal: level {GoalLevel}    "
                                + $"levels shuffled: {(ShuffleLevels ? "yes" : "no")}");
                GUILayout.Label($"unlocked -- upgrades {UnlockedUpgrades.Count}/88   "
                                + $"levels {UnlockedLevels.Count + 1}/25");
            }

            GUILayout.EndArea();
        }

        private static void Row(string label, ConfigEntry<string> entry)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(70));
            entry.Value = GUILayout.TextField(entry.Value ?? "");
            GUILayout.EndHorizontal();
        }

        internal static void Disconnect()
        {
            try
            {
                if (Session != null) Session.Socket.DisconnectAsync();
            }
            catch (Exception e) { Log.LogWarning("disconnect: " + e.Message); }
            Connected = false;
            Session = null;
            UnlockedUpgrades.Clear();
            UnlockedLevels.Clear();
            _status = "Not connected";
        }
    }

    /// <summary>
    /// Drives the menu. The plugin's own MonoBehaviour receives Awake in this
    /// game but never Update or OnGUI, so the UI is hosted on a GameObject we
    /// create and mark DontDestroyOnLoad ourselves.
    /// </summary>
    public class MenuHost : MonoBehaviour
    {
        private bool _alive;

        private void Update()
        {
            if (!_alive) { _alive = true; Plugin.Log.LogDebug("MenuHost ticking."); }
            Plugin.TickInput();
        }

        private void OnGUI()
        {
            Plugin.DrawMenu();
        }
    }

    // ------------------------------------------------------------- patches

    public static class Patches
    {
        internal static bool PendingDeath;
        private static bool _tickSeen;
        private static int _suppressed;

        /// <summary>
        /// Per-frame anchor. AudioManager.Update runs in every scene, which
        /// makes it the one dependable heartbeat for keeping the menu host
        /// alive -- see Plugin.EnsureUi for why that is necessary.
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(typeof(AudioManager), "Update")]
        public static void AudioTick_Post()
        {
            // Load-bearing, not a probe: this is the only reliable per-frame
            // callback available to us, and it is what keeps the menu host
            // alive after the game tears our GameObject down.
            Plugin.EnsureUi();
            // items can arrive before the upgrade tree is built (e.g. while
            // still on the menu); replay those once it exists
            if (Plugin.Connected && Plugin.Pending.Count > 0) Plugin.ApplyPending();
            Plugin.DumpKeysOnce();
            if (_tickSeen) return;
            _tickSeen = true;
            Plugin.Log.LogDebug("frame tick observed; menu host maintained.");
        }

        /// <summary>Buying an upgrade is a location check.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(typeof(UpgradesManager), "TryUpgrade")]
        public static void TryUpgrade_Post(string upgradeKey, bool __result)
        {
            if (!__result) return;
            var data = UpgradesManager.GetUpgradeData(upgradeKey);
            int node = Plugin.NodeIdOf(data);
            int level = Plugin.LevelOf(data);   // already incremented by BuyUpgrade
            if (node > 0 && level > 0)
                Plugin.SendCheck(Plugin.UpgradeLocationId(node, level));
            else
                Plugin.Log.LogWarning($"bought '{upgradeKey}' (node {node} "
                                      + $"level {level}) -- could not resolve a "
                                      + "location, no check sent");
        }

        /// <summary>
        /// Suppresses the stat effect of buying an upgrade. This is the only
        /// method that applies upgrade values, so blocking it turns a purchase
        /// into a pure location check. Runs for save loading too, deliberately:
        /// Archipelago is the sole authority on what the player actually has.
        /// </summary>
        public static bool ApplyValues_Pre()
        {
            if (Plugin.Granting) return true;     // our own grant, let it run
            if (!Plugin.Connected) return true;   // offline: behave normally
            if (_suppressed++ < 3)
                Plugin.Log.LogInfo("suppressed an upgrade's own stat effect "
                                   + "(benefit comes from Archipelago)");
            return false;
        }

        /// <summary>
        /// Starting or loading a save wipes all stats; re-apply what
        /// Archipelago has granted. Covers new games on any difficulty.
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(typeof(SaveManager), "ClearLoadedValues")]
        public static void ClearLoadedValues_Post()
        {
            if (!Plugin.Connected) return;
            Plugin.RebuildPending("save reset");
        }

        /// <summary>A level stays locked until Archipelago sends its unlock.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(typeof(LevelSelectInfoBox), "IsLevelOpened")]
        public static void IsLevelOpened_Post(int levelID, ref bool __result)
        {
            if (!Plugin.Connected || !Plugin.ShuffleLevels) return;
            // Archipelago fully owns level access: it must be able to OPEN a
            // level the game would still have locked, not merely close ones.
            // Only removing access meant a received unlock did nothing, because
            // the game's own "beat the previous level" rule still applied.
            __result = levelID <= Plugin.FIRST_LEVEL
                       || Plugin.UnlockedLevels.Contains(levelID);
        }

        /// <summary>Clearing a level is a location check; the goal ends the run.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(typeof(LevelEndScreen), "StartLevelEnd")]
        public static void StartLevelEnd_Post(bool isWin)
        {
            if (!Plugin.Connected) return;
            // CurrentLevelID is a static field on LevelManager, not per-instance.
            int id = LevelManager.CurrentLevelID;

            if (isWin)
            {
                Plugin.SendCheck(Plugin.LevelLocationId(id));
                if (id >= Plugin.GoalLevel) Plugin.SendGoal();
            }
            else if (Plugin.DeathLinkOn && Plugin.DeathLink != null && !PendingDeath)
            {
                Plugin.DeathLink.SendDeathLink(
                    new Archipelago.MultiClient.Net.BounceFeatures.DeathLink.DeathLink(
                        Plugin.Session.Players.GetPlayerAlias(Plugin.Session.ConnectionInfo.Slot)
                        ?? "Nebulock", "died in Nebulock"));
            }
            PendingDeath = false;
        }
    }
}
