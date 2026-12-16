using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using I2.Loc;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Wish;

namespace Polygamy;

public enum ModLanguage
{
    Auto,
    English,
    Spanish
}

public enum RotationMode
{
    Manual,
    Sequential,
    Random
}

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public class PolygamyPlugin : BaseUnityPlugin
{
    public const string PluginGuid = "vurawnica.sunhaven.polygamy";
    public const string PluginName = "Polygamy";
    public const string PluginVersion = "0.0.6";

    internal static ManualLogSource Log;
    private static Harmony _harmony;

    // 1. General
    internal static ConfigEntry<ModLanguage> Language;
    internal static ConfigEntry<bool> MarryEveryoneAgain;
    internal static ConfigEntry<bool> AllSpousesActMarried;

    // 2. Daily Rotation & Immersion
    internal static ConfigEntry<RotationMode> DailyRotationMode;
    internal static ConfigEntry<bool> MorningNotifications;
    internal static ConfigEntry<bool> AnniversaryPriority;
    internal static ConfigEntry<string> RotationWhitelist;
    internal static ConfigEntry<string> RotationBlacklist;

    // 3. Shortcuts
    internal static ConfigEntry<KeyboardShortcut> StatusHotkey;

    // Internal state
    internal static bool BypassMarriedPatch = false;
    internal static bool SkipNextRotation;
    internal static float NextDayCheckTime;
    internal static string LastCheckedDayKey = "";

    private static readonly System.Random Rng = new();

    private void Awake()
    {
        Log = Logger;

        Language = Config.Bind("1. General", "Language", ModLanguage.Auto,
            "Mod menu language (Auto detects Sun Haven's active language). / Idioma de los menús del mod.");
        MarryEveryoneAgain = Config.Bind("1. General", "MarryEveryoneAgain", false,
            "Allow renewing vows (marrying again) with characters you are already married to. / Permitir renovar votos con cónyuges actuales.");
        AllSpousesActMarried = Config.Bind("1. General", "AllSpousesActMarried", true,
            "All married spouses treat you as married in town (dialogues & gifts), not just the main spouse at home. / Todos tus cónyuges te tratan como casado en el pueblo.");

        DailyRotationMode = Config.Bind("2. Daily Rotation", "RotationMode", RotationMode.Manual,
            "Automatic daily rotation of the spouse living at home: Manual, Sequential, or Random. / Rotación diaria automática del cónyuge en casa.");
        MorningNotifications = Config.Bind("2. Daily Rotation", "MorningNotifications", true,
            "Show a morning notification when the spouse at home changes or on anniversaries. / Mostrar aviso matutino al cambiar de cónyuge o en aniversarios.");
        AnniversaryPriority = Config.Bind("2. Daily Rotation", "AnniversaryPriority", true,
            "Prioritize a spouse at home on your wedding anniversary day. / Priorizar en casa al cónyuge en su día de aniversario.");
        RotationWhitelist = Config.Bind("2. Daily Rotation", "RotationWhitelist", "",
            "Optional comma-separated list of spouses allowed in auto-rotation (leave empty for all). Example: Anne, Lucia, Jun");
        RotationBlacklist = Config.Bind("2. Daily Rotation", "RotationBlacklist", "",
            "Optional comma-separated list of spouses excluded from auto-rotation. Example: Darius, Wesley");

        StatusHotkey = Config.Bind("3. Shortcuts", "StatusHotkey", KeyboardShortcut.Empty,
            "Optional hotkey to display your current home spouse and married list on screen. / Tecla rápida opcional para ver tus cónyuges.");

        try
        {
            _harmony = new Harmony(PluginGuid);
            _harmony.PatchAll();

            // Optional dynamic patches (safe if game version changes signatures)
            TryPatchPlayerUpdate();
            TryPatchIsMarriedToPlayer();

            Log.LogInfo($"Polygamy v{PluginVersion} loaded. Harmony patches applied successfully.");
        }
        catch (Exception ex)
        {
            Log.LogError($"Error initializing Polygamy v{PluginVersion}: {ex}");
        }
    }

    private static void TryPatchPlayerUpdate()
    {
        try
        {
            MethodInfo updateMethod = AccessTools.Method(typeof(Player), "Update");
            if (updateMethod != null)
            {
                _harmony.Patch(updateMethod, postfix: new HarmonyMethod(typeof(PolygamyRuntimeHooks), nameof(PolygamyRuntimeHooks.PlayerUpdatePostfix)));
            }
        }
        catch (Exception ex)
        {
            Log.LogWarning($"Could not patch Player.Update: {ex.Message}");
        }
    }

    private static void TryPatchIsMarriedToPlayer()
    {
        try
        {
            MethodInfo isMarriedMethod = AccessTools.Method(typeof(NPCAI), "IsMarriedToPlayer");
            if (isMarriedMethod != null)
            {
                _harmony.Patch(isMarriedMethod, postfix: new HarmonyMethod(typeof(PolygamyRuntimeHooks), nameof(PolygamyRuntimeHooks.IsMarriedToPlayerPostfix)));
            }
        }
        catch (Exception ex)
        {
            Log.LogWarning($"Could not patch NPCAI.IsMarriedToPlayer: {ex.Message}");
        }
    }

    // ---------------------------------------------------------
    // Localization Helper (Auto ES / EN)
    // ---------------------------------------------------------
    internal static bool IsSpanish()
    {
        if (Language.Value == ModLanguage.Spanish) return true;
        if (Language.Value == ModLanguage.English) return false;

        try
        {
            Type locType = AccessTools.TypeByName("I2.Loc.LocalizationManager");
            if (locType != null)
            {
                string code = AccessTools.Property(locType, "CurrentLanguageCode")?.GetValue(null) as string;
                if (!string.IsNullOrEmpty(code) && code.StartsWith("es", StringComparison.OrdinalIgnoreCase))
                    return true;

                string lang = AccessTools.Property(locType, "CurrentLanguage")?.GetValue(null) as string;
                if (!string.IsNullOrEmpty(lang) && lang.IndexOf("span", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
        }
        catch { }

        return false;
    }

    internal static string T(string es, string en) => IsSpanish() ? es : en;

    // ---------------------------------------------------------
    // Spouse & Calendar Helpers
    // ---------------------------------------------------------
    internal static List<string> GetMarriedSpouses()
    {
        var result = new List<string>();
        if ((SingletonBehaviour<GameSave>.Instance == null || SingletonBehaviour<GameSave>.Instance.CurrentSave == null)) return result;

        string main = SingletonBehaviour<GameSave>.Instance.GetProgressStringCharacter("MarriedWith");
        if (!string.IsNullOrEmpty(main))
            result.Add(main);

        if (SingletonBehaviour<NPCManager>.Instance != null && SingletonBehaviour<NPCManager>.Instance._npcs != null)
        {
            foreach (var kvp in SingletonBehaviour<NPCManager>.Instance._npcs)
            {
                var npc = kvp.Value;
                if (npc == null || string.IsNullOrEmpty(npc.OriginalName)) continue;
                if (SingletonBehaviour<GameSave>.Instance.GetProgressBoolCharacter("MarriedTo" + npc.OriginalName))
                {
                    if (!result.Contains(npc.OriginalName))
                        result.Add(npc.OriginalName);
                }
            }
        }

        // Fallback check against known romanceables if NPCManager hasn't spawned everyone yet
        foreach (string name in AllRomanceables)
        {
            if (SingletonBehaviour<GameSave>.Instance.GetProgressBoolCharacter("MarriedTo" + name) && !result.Contains(name))
                result.Add(name);
        }

        return result;
    }

    internal static void SetMainSpouse(string newMain, bool refreshPaths = true)
    {
        if ((SingletonBehaviour<GameSave>.Instance == null || SingletonBehaviour<GameSave>.Instance.CurrentSave == null) || string.IsNullOrEmpty(newMain)) return;

        string oldMain = SingletonBehaviour<GameSave>.Instance.GetProgressStringCharacter("MarriedWith");
        if (string.Equals(oldMain, newMain, StringComparison.OrdinalIgnoreCase)) return;

        SingletonBehaviour<GameSave>.Instance.SetProgressStringCharacter("MarriedWith", newMain);
        SingletonBehaviour<GameSave>.Instance.SetProgressBoolCharacter("MarriedTo" + newMain, true);

        if (refreshPaths && SingletonBehaviour<NPCManager>.Instance != null)
        {
            try
            {
                if (!string.IsNullOrEmpty(oldMain))
                {
                    SingletonBehaviour<GameSave>.Instance.SetProgressBoolCharacter(oldMain + "MarriedWalkPath", false);
                    var oldNpc = SingletonBehaviour<NPCManager>.Instance.GetRealNPC(oldMain);
                    if (oldNpc != null)
                    {
                        oldNpc.GeneratePath();
                    }
                }

                SingletonBehaviour<GameSave>.Instance.SetProgressBoolCharacter(newMain + "MarriedWalkPath", true);
                var newNpc = SingletonBehaviour<NPCManager>.Instance.GetRealNPC(newMain);
                if (newNpc != null)
                {
                    newNpc.GeneratePath();
                }
            }
            catch (Exception ex)
            {
                Log.LogWarning($"Could not refresh NPC paths for {newMain}: {ex.Message}");
            }
        }
    }

    internal static (int year, string season, int day) GetCurrentDate()
    {
        int year = 1;
        string season = "Spring";
        int day = 1;

        try
        {
            if (SingletonBehaviour<DayCycle>.Instance != null)
            {
                object dc = SingletonBehaviour<DayCycle>.Instance;
                Type t = dc.GetType();

                object yObj = AccessTools.Property(t, "Year")?.GetValue(dc) ?? AccessTools.Field(t, "year")?.GetValue(dc);
                if (yObj is int y) year = y;

                object sObj = AccessTools.Property(t, "Season")?.GetValue(dc) ?? AccessTools.Field(t, "season")?.GetValue(dc);
                if (sObj != null) season = sObj.ToString();

                object dObj = AccessTools.Property(t, "Day")?.GetValue(dc) ?? AccessTools.Field(t, "day")?.GetValue(dc);
                if (dObj is int d) day = d;
            }
        }
        catch { }

        return (year, season, day);
    }

    internal static bool IsRainingToday()
    {
        try
        {
            if (SingletonBehaviour<DayCycle>.Instance != null)
            {
                object dc = SingletonBehaviour<DayCycle>.Instance;
                Type t = dc.GetType();
                object rain = AccessTools.Property(t, "Raining")?.GetValue(dc)
                           ?? AccessTools.Property(t, "IsRaining")?.GetValue(dc)
                           ?? AccessTools.Field(t, "raining")?.GetValue(dc);
                if (rain is bool b) return b;
            }
        }
        catch { }
        return false;
    }

    internal static void SaveAnniversary(string npcName)
    {
        if ((SingletonBehaviour<GameSave>.Instance == null || SingletonBehaviour<GameSave>.Instance.CurrentSave == null) || string.IsNullOrEmpty(npcName)) return;
        var (_, season, day) = GetCurrentDate();
        string key = "PolygamyAnniv_" + npcName;
        if (string.IsNullOrEmpty(SingletonBehaviour<GameSave>.Instance.GetProgressStringCharacter(key)))
        {
            SingletonBehaviour<GameSave>.Instance.SetProgressStringCharacter(key, $"{season}:{day}");
            Log.LogInfo($"Saved wedding anniversary for {npcName}: {season} Day {day}");
        }
    }

    internal static void SendGameNotification(string message)
    {
        if (string.IsNullOrEmpty(message)) return;
        Log.LogInfo($"[Notification] {message}");

        try
        {
            Type stackType = AccessTools.TypeByName("Wish.NotificationStack");
            if (stackType == null) return;

            object instance = AccessTools.Property(stackType, "Instance")?.GetValue(null)
                           ?? AccessTools.Property(stackType.BaseType, "Instance")?.GetValue(null);
            if (instance == null) return;

            MethodInfo method = AccessTools.GetDeclaredMethods(stackType)
                .FirstOrDefault(m => m.Name == "SendNotification" && m.GetParameters().Length >= 1 && m.GetParameters()[0].ParameterType == typeof(string));

            if (method != null)
            {
                ParameterInfo[] p = method.GetParameters();
                object[] args = new object[p.Length];
                args[0] = message;
                for (int i = 1; i < p.Length; i++)
                {
                    args[i] = p[i].HasDefaultValue ? p[i].DefaultValue : (p[i].ParameterType.IsValueType ? Activator.CreateInstance(p[i].ParameterType) : null);
                }
                method.Invoke(instance, args);
            }
        }
        catch (Exception ex)
        {
            Log.LogWarning($"Notification fallback (log only): {ex.Message}");
        }
    }

    internal static void ProcessNewDay(string dayKey, string season, int day)
    {
        if ((SingletonBehaviour<GameSave>.Instance == null || SingletonBehaviour<GameSave>.Instance.CurrentSave == null)) return;

        string savedDay = SingletonBehaviour<GameSave>.Instance.GetProgressStringCharacter("PolygamyLastDay");
        if (savedDay == dayKey) return;

        SingletonBehaviour<GameSave>.Instance.SetProgressStringCharacter("PolygamyLastDay", dayKey);

        List<string> spouses = GetMarriedSpouses();
        if (spouses.Count == 0) return;

        string currentMain = SingletonBehaviour<GameSave>.Instance.GetProgressStringCharacter("MarriedWith");
        string todayDate = $"{season}:{day}";

        // 1. Check wedding anniversaries
        var anniversarySpouses = spouses
            .Where(s => SingletonBehaviour<GameSave>.Instance.GetProgressStringCharacter("PolygamyAnniv_" + s) == todayDate)
            .ToList();

        if (anniversarySpouses.Count > 0)
        {
            string celeb = anniversarySpouses[0];
            if (AnniversaryPriority.Value && !SkipNextRotation)
            {
                SetMainSpouse(celeb, true);
                currentMain = celeb;
            }

            if (MorningNotifications.Value)
            {
                string names = string.Join(", ", anniversarySpouses);
                SendGameNotification(T(
                    $"¡Feliz aniversario de boda con {names}!",
                    $"Happy wedding anniversary with {names}!"
                ));
            }
            SkipNextRotation = false;
            return;
        }

        // 2. Respect one-day pause from Marriage Bed
        if (SkipNextRotation)
        {
            SkipNextRotation = false;
            if (MorningNotifications.Value && !string.IsNullOrEmpty(currentMain))
            {
                SendGameNotification(T(
                    $"Hoy te quedas en casa con {currentMain}.",
                    $"Staying home with {currentMain} today."
                ));
            }
            return;
        }

        // 3. Auto-rotation
        if (DailyRotationMode.Value == RotationMode.Manual || spouses.Count <= 1)
            return;

        List<string> pool = FilterRotationPool(spouses);
        if (pool.Count == 0) return;

        string nextSpouse = currentMain;
        if (DailyRotationMode.Value == RotationMode.Sequential)
        {
            int idx = pool.FindIndex(s => string.Equals(s, currentMain, StringComparison.OrdinalIgnoreCase));
            nextSpouse = pool[(idx + 1) % pool.Count];
        }
        else if (DailyRotationMode.Value == RotationMode.Random)
        {
            var others = pool.Where(s => !string.Equals(s, currentMain, StringComparison.OrdinalIgnoreCase)).ToList();
            nextSpouse = others.Count > 0 ? others[Rng.Next(others.Count)] : pool[0];
        }

        if (!string.Equals(nextSpouse, currentMain, StringComparison.OrdinalIgnoreCase))
        {
            SetMainSpouse(nextSpouse, true);
            if (MorningNotifications.Value)
            {
                bool rain = IsRainingToday();
                string msg = rain
                    ? T($"Día lluvioso en casa junto a {nextSpouse}.", $"Cozy rainy day at home with {nextSpouse}.")
                    : T($"Hoy te acompaña {nextSpouse} en casa.", $"{nextSpouse} is spending the day at home with you.");
                SendGameNotification(msg);
            }
        }
    }

    private static List<string> FilterRotationPool(List<string> spouses)
    {
        var whitelist = ParseNameList(RotationWhitelist.Value);
        var blacklist = ParseNameList(RotationBlacklist.Value);

        IEnumerable<string> filtered = spouses;
        if (whitelist.Count > 0)
            filtered = filtered.Where(s => whitelist.Contains(s));
        if (blacklist.Count > 0)
            filtered = filtered.Where(s => !blacklist.Contains(s));

        return filtered.ToList();
    }

    private static HashSet<string> ParseNameList(string raw)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(raw)) return set;
        foreach (string part in raw.Split(','))
        {
            string trimmed = part.Trim();
            if (!string.IsNullOrEmpty(trimmed))
                set.Add(trimmed);
        }
        return set;
    }

    internal static void ClearPendingMarriageQuests()
    {
        if (Player.Instance?.QuestList?.questLog == null) return;
        foreach (string q in Player.Instance.QuestList.questLog.Keys.ToList())
        {
            if (q.IndexOf("MarriageQuest", StringComparison.OrdinalIgnoreCase) >= 0)
                Player.Instance.QuestList.AbandonQuest(q);
        }
    }

    // ---------------------------------------------------------
    // Romanceable NPC Data & Localization Lookups (All 25 NPCs)
    // ---------------------------------------------------------
    internal static readonly string[] AllRomanceables =
    {
        "Anne", "Catherine", "Claude", "Darius", "Donovan", "Elyssia", "Iris",
        "Jun", "Kai", "Karish", "Kitty", "Liam", "Lucia", "Lucius", "Lynn",
        "Miyeon", "Nathaniel", "Shang", "Thorian", "Vaan", "Vivi", "Wesley",
        "Wornhardt", "Xyla", "Zaria"
    };

    internal static bool IsCycleUnlocked(string npcName)
    {
        if ((SingletonBehaviour<GameSave>.Instance == null || SingletonBehaviour<GameSave>.Instance.CurrentSave == null)) return false;
        string progress = npcName switch
        {
            "Anne" => "Anne Cycle 10",
            "Catherine" => "Catherine Cycle 9",
            "Claude" => "Claude Cycle 11",
            "Darius" => "Darius Cycle 11",
            "Donovan" => "Donovan Cycle 8",
            "Elyssia" => "Elyssia Cycle 5",
            "Iris" => "Iris Cycle 11",
            "Jun" => "Jun Cycle 7",
            "Kai" => "Kai Cycle 5",
            "Karish" => "Karish Cycle 5",
            "Kitty" => "Kitty Cycle 8",
            "Liam" => "Liam Cycle 10",
            "Lucia" => "Lucia Cycle 9",
            "Lucius" => "Lucius Cycle 5",
            "Lynn" => "Lynn Cycle 9",
            "Miyeon" => "Miyeon Cycle 5",
            "Nathaniel" => "Nathaniel Cycle 9",
            "Shang" => "Shang Cycle 5",
            "Thorian" => "Thorian Cycle 5",
            "Vaan" => "Vaan Cycle 8",
            "Vivi" => "Vivi Cycle 5",
            "Wesley" => "Wesley Cycle 5",
            "Wornhardt" => "Wornhardt Cycle 10",
            "Xyla" => "Xyla Cycle 11",
            "Zaria" => "Zaria Cycle 5",
            _ => npcName + " Cycle 5"
        };
        return SingletonBehaviour<GameSave>.Instance.GetProgressBoolCharacter(progress);
    }

    internal static string GetAcceptProposal(string name) => name switch
    {
        "Anne" => ScriptLocalization.RNPC_Anne_AcceptProposal,
        "Catherine" => ScriptLocalization.RNPC_Catherine_AcceptProposal,
        "Claude" => ScriptLocalization.RNPC_Claude_AcceptProposal,
        "Darius" => ScriptLocalization.RNPC_Darius_AcceptProposal,
        "Donovan" => ScriptLocalization.RNPC_Donovan_AcceptProposal,
        "Elyssia" => ScriptLocalization.RNPC_Elyssia_AcceptProposal,
        "Iris" => ScriptLocalization.RNPC_Iris_AcceptProposal,
        "Jun" => ScriptLocalization.RNPC_Jun_AcceptProposal,
        "Kai" => ScriptLocalization.RNPC_Kai_AcceptProposal,
        "Karish" => ScriptLocalization.RNPC_Karish_AcceptProposal,
        "Kitty" => ScriptLocalization.RNPC_Kitty_AcceptProposal,
        "Liam" => ScriptLocalization.RNPC_Liam_AcceptProposal,
        "Lucia" => ScriptLocalization.RNPC_Lucia_AcceptProposal,
        "Lucius" => ScriptLocalization.RNPC_Lucius_AcceptProposal,
        "Lynn" => ScriptLocalization.RNPC_Lynn_AcceptProposal,
        "Miyeon" => ScriptLocalization.RNPC_Miyeon_AcceptProposal,
        "Nathaniel" => ScriptLocalization.RNPC_Nathaniel_AcceptProposal,
        "Shang" => ScriptLocalization.RNPC_Shang_AcceptProposal,
        "Thorian" => ScriptLocalization.RNPC_Thorian_AcceptProposal,
        "Vaan" => ScriptLocalization.RNPC_Vaan_AcceptProposal,
        "Vivi" => ScriptLocalization.RNPC_Vivi_AcceptProposal,
        "Wesley" => ScriptLocalization.RNPC_Wesley_AcceptProposal,
        "Wornhardt" => ScriptLocalization.RNPC_Wornhardt_AcceptProposal,
        "Xyla" => ScriptLocalization.RNPC_Xyla_AcceptProposal,
        "Zaria" => ScriptLocalization.RNPC_Zaria_AcceptProposal,
        _ => ScriptLocalization.RNPC_Generic_AcceptProposal
    };

    internal static string GetDeclineProposal00(string name) => name switch
    {
        "Anne" => ScriptLocalization.RNPC_Anne_DeclineProposal_00,
        "Elyssia" => ScriptLocalization.RNPC_Elyssia_DeclineProposal_00,
        "Kai" => ScriptLocalization.RNPC_Kai_DeclineProposal_00,
        "Karish" => ScriptLocalization.RNPC_Karish_DeclineProposal_00,
        "Lucius" => ScriptLocalization.RNPC_Lucius_DeclineProposal_00,
        "Lynn" => ScriptLocalization.RNPC_Lynn_DeclineProposal_00,
        "Miyeon" => ScriptLocalization.RNPC_Miyeon_DeclineProposal_00,
        "Shang" => ScriptLocalization.RNPC_Shang_DeclineProposal_00,
        "Thorian" => ScriptLocalization.RNPC_Thorian_DeclineProposal_00,
        "Vivi" => ScriptLocalization.RNPC_Vivi_DeclineProposal_00,
        "Wesley" => ScriptLocalization.RNPC_Wesley_DeclineProposal_00,
        "Zaria" => ScriptLocalization.RNPC_Zaria_DeclineProposal_00,
        _ => ""
    };

    internal static string GetDeclineProposal01(string name) => name switch
    {
        "Anne" => ScriptLocalization.RNPC_Anne_DeclineProposal_01,
        "Elyssia" => ScriptLocalization.RNPC_Elyssia_DeclineProposal_01,
        "Kai" => ScriptLocalization.RNPC_Kai_DeclineProposal_01,
        "Karish" => ScriptLocalization.RNPC_Karish_DeclineProposal_01,
        "Lucius" => ScriptLocalization.RNPC_Lucius_DeclineProposal_01,
        "Lynn" => ScriptLocalization.RNPC_Lynn_DeclineProposal_01,
        "Miyeon" => ScriptLocalization.RNPC_Miyeon_DeclineProposal_01,
        "Shang" => ScriptLocalization.RNPC_Shang_DeclineProposal_01,
        "Thorian" => ScriptLocalization.RNPC_Thorian_DeclineProposal_01,
        "Vivi" => ScriptLocalization.RNPC_Vivi_DeclineProposal_01,
        "Wesley" => ScriptLocalization.RNPC_Wesley_DeclineProposal_01,
        "Zaria" => ScriptLocalization.RNPC_Zaria_DeclineProposal_01,
        _ => ""
    };

    internal static string GetMLPDialogue(string name, bool married) => (name, married) switch
    {
        ("Anne", true) => ScriptLocalization.RNPC_Anne_MLP_Married,
        ("Anne", false) => ScriptLocalization.RNPC_Anne_MLP,
        ("Catherine", true) => ScriptLocalization.RNPC_Catherine_MLP_Married,
        ("Catherine", false) => ScriptLocalization.RNPC_Catherine_MLP,
        ("Claude", true) => ScriptLocalization.RNPC_Claude_MLP_Married,
        ("Claude", false) => ScriptLocalization.RNPC_Claude_MLP,
        ("Darius", true) => ScriptLocalization.RNPC_Darius_MLP_Married,
        ("Darius", false) => ScriptLocalization.RNPC_Darius_MLP,
        ("Donovan", true) => ScriptLocalization.RNPC_Donovan_MLP_Married,
        ("Donovan", false) => ScriptLocalization.RNPC_Donovan_MLP,
        ("Elyssia", true) => ScriptLocalization.RNPC_Elyssia_MLP_Married,
        ("Elyssia", false) => ScriptLocalization.RNPC_Elyssia_MLP,
        ("Iris", true) => ScriptLocalization.RNPC_Iris_MLP_Married,
        ("Iris", false) => ScriptLocalization.RNPC_Iris_MLP,
        ("Jun", true) => ScriptLocalization.RNPC_Jun_MLP_Married,
        ("Jun", false) => ScriptLocalization.RNPC_Jun_MLP,
        ("Kai", true) => ScriptLocalization.RNPC_Kai_MLP_Married,
        ("Kai", false) => ScriptLocalization.RNPC_Kai_MLP,
        ("Karish", true) => ScriptLocalization.RNPC_Karish_MLP_Married,
        ("Karish", false) => ScriptLocalization.RNPC_Karish_MLP,
        ("Kitty", true) => ScriptLocalization.RNPC_Kitty_MLP_Married,
        ("Kitty", false) => ScriptLocalization.RNPC_Kitty_MLP,
        ("Liam", true) => ScriptLocalization.RNPC_Liam_MLP_Married,
        ("Liam", false) => ScriptLocalization.RNPC_Liam_MLP,
        ("Lucia", true) => ScriptLocalization.RNPC_Lucia_MLP_Married,
        ("Lucia", false) => ScriptLocalization.RNPC_Lucia_MLP,
        ("Lucius", true) => ScriptLocalization.RNPC_Lucius_MLP_Married,
        ("Lucius", false) => ScriptLocalization.RNPC_Lucius_MLP,
        ("Lynn", true) => ScriptLocalization.RNPC_Lynn_MLP_Married,
        ("Lynn", false) => ScriptLocalization.RNPC_Lynn_MLP,
        ("Miyeon", true) => ScriptLocalization.RNPC_Miyeon_MLP_Married,
        ("Miyeon", false) => ScriptLocalization.RNPC_Miyeon_MLP,
        ("Nathaniel", true) => ScriptLocalization.RNPC_Nathaniel_MLP_Married,
        ("Nathaniel", false) => ScriptLocalization.RNPC_Nathaniel_MLP,
        ("Shang", true) => ScriptLocalization.RNPC_Shang_MLP_Married,
        ("Shang", false) => ScriptLocalization.RNPC_Shang_MLP,
        ("Thorian", true) => ScriptLocalization.RNPC_Thorian_MLP_Married,
        ("Thorian", false) => ScriptLocalization.RNPC_Thorian_MLP,
        ("Vaan", true) => ScriptLocalization.RNPC_Vaan_MLP_Married,
        ("Vaan", false) => ScriptLocalization.RNPC_Vaan_MLP,
        ("Vivi", true) => ScriptLocalization.RNPC_Vivi_MLP_Married,
        ("Vivi", false) => ScriptLocalization.RNPC_Vivi_MLP,
        ("Wesley", true) => ScriptLocalization.RNPC_Wesley_MLP_Married,
        ("Wesley", false) => ScriptLocalization.RNPC_Wesley_MLP,
        ("Wornhardt", true) => ScriptLocalization.RNPC_Wornhardt_MLP_Married,
        ("Wornhardt", false) => ScriptLocalization.RNPC_Wornhardt_MLP,
        ("Xyla", true) => ScriptLocalization.RNPC_Xyla_MLP_Married,
        ("Xyla", false) => ScriptLocalization.RNPC_Xyla_MLP,
        ("Zaria", true) => ScriptLocalization.RNPC_Zaria_MLP_Married,
        ("Zaria", false) => ScriptLocalization.RNPC_Zaria_MLP,
        _ => ScriptLocalization.RNPC_Generic_DeclineProposal
    };
}

// ---------------------------------------------------------
// Dynamic Runtime Hooks (Day Check, Status Hotkey, All-Spouses-Married)
// ---------------------------------------------------------
internal static class PolygamyRuntimeHooks
{
    public static void PlayerUpdatePostfix()
    {
        if ((SingletonBehaviour<GameSave>.Instance == null || SingletonBehaviour<GameSave>.Instance.CurrentSave == null)) return;

        // 1. Optional status hotkey
        if (PolygamyPlugin.StatusHotkey.Value.MainKey != KeyCode.None && PolygamyPlugin.StatusHotkey.Value.IsDown())
        {
            var spouses = PolygamyPlugin.GetMarriedSpouses();
            string main = SingletonBehaviour<GameSave>.Instance.GetProgressStringCharacter("MarriedWith");
            if (spouses.Count == 0)
            {
                PolygamyPlugin.SendGameNotification(PolygamyPlugin.T(
                    "Aún no estás casado con nadie.",
                    "You are not married to anyone yet."
                ));
            }
            else
            {
                string list = string.Join(", ", spouses);
                PolygamyPlugin.SendGameNotification(PolygamyPlugin.T(
                    $"En casa: {main} | Cónyuges ({spouses.Count}): {list}",
                    $"At home: {main} | Spouses ({spouses.Count}): {list}"
                ));
            }
        }

        // 2. Throttled daily rotation / anniversary check
        if (Time.unscaledTime < PolygamyPlugin.NextDayCheckTime) return;
        PolygamyPlugin.NextDayCheckTime = Time.unscaledTime + 1.5f;

        var (year, season, day) = PolygamyPlugin.GetCurrentDate();
        string dayKey = $"{year}-{season}-{day}";
        if (dayKey != PolygamyPlugin.LastCheckedDayKey)
        {
            PolygamyPlugin.LastCheckedDayKey = dayKey;
            PolygamyPlugin.ProcessNewDay(dayKey, season, day);
        }
    }

    public static void IsMarriedToPlayerPostfix(NPCAI __instance, ref bool __result)
    {
        if (__result || PolygamyPlugin.BypassMarriedPatch || !PolygamyPlugin.AllSpousesActMarried.Value) return;
        if (__instance == null || (SingletonBehaviour<GameSave>.Instance == null || SingletonBehaviour<GameSave>.Instance.CurrentSave == null) || string.IsNullOrEmpty(__instance.OriginalName)) return;

        if (SingletonBehaviour<GameSave>.Instance.GetProgressBoolCharacter("MarriedTo" + __instance.OriginalName))
        {
            __result = true;
        }
    }
}

// ---------------------------------------------------------
// Harmony Patches (Love Letter, Wedding Ring, MLP, Marriage, Bed, Divorce)
// ---------------------------------------------------------
[HarmonyPatch(typeof(NPCAI), "HandleLoveLetter")]
internal static class HarmonyPatch_NPCAI_HandleLoveLetter
{
    private static bool Prefix(NPCAI __instance, ref bool response, ref string __result)
    {
        if (__instance == null || !__instance.Romanceable || (SingletonBehaviour<GameSave>.Instance == null || SingletonBehaviour<GameSave>.Instance.CurrentSave == null))
            return true;

        if (__instance.OriginalName == "Wesley" && !SingletonBehaviour<GameSave>.Instance.GetProgressBoolCharacter("UnlockedWesley"))
        {
            __result = ScriptLocalization.RNPC_Welsey_LoveLetter_Reject;
            response = false;
            return false;
        }

        if (SingletonBehaviour<GameSave>.Instance.GetProgressBoolCharacter("MarriedTo" + __instance.OriginalName) || __instance.IsDatingPlayer())
        {
            __result = ScriptLocalization.RNPC_Generic_LoveLetter_Reject_00;
            response = false;
            return false;
        }

        float rel = 0f;
        SingletonBehaviour<GameSave>.Instance.CurrentSave.characterData.Relationships.TryGetValue(__instance.OriginalName, out rel);
        if (rel < 25f)
        {
            __result = ScriptLocalization.RNPC_Generic_LoveLetter_Reject_01;
            response = false;
            return false;
        }

        __instance.DatePlayer();
        __result = ScriptLocalization.RNPC_Generic_LoveLetter_Accept;
        response = true;
        return false;
    }
}

[HarmonyPatch(typeof(NPCAI), "HandleWeddingRing")]
internal static class HarmonyPatch_NPCAI_HandleWeddingRing
{
    private static bool Prefix(NPCAI __instance, ref bool response, ref string __result)
    {
        if (__instance == null || !__instance.Romanceable || (SingletonBehaviour<GameSave>.Instance == null || SingletonBehaviour<GameSave>.Instance.CurrentSave == null))
            return true;

        string name = __instance.OriginalName;
        bool alreadyMarried = SingletonBehaviour<GameSave>.Instance.GetProgressBoolCharacter("MarriedTo" + name);

        if (alreadyMarried && !PolygamyPlugin.MarryEveryoneAgain.Value)
        {
            string decline = PolygamyPlugin.GetDeclineProposal00(name);
            __result = string.IsNullOrEmpty(decline) ? ScriptLocalization.RNPC_Generic_DeclineProposal : decline;
            response = false;
            return false;
        }

        float rel = 0f;
        SingletonBehaviour<GameSave>.Instance.CurrentSave.characterData.Relationships.TryGetValue(name, out rel);
        bool cycleOk = PolygamyPlugin.IsCycleUnlocked(name);
        bool dating = __instance.IsDatingPlayer();

        if (!alreadyMarried && (!dating || rel < 75f || !cycleOk))
        {
            string decline = PolygamyPlugin.GetDeclineProposal01(name);
            __result = string.IsNullOrEmpty(decline) ? ScriptLocalization.RNPC_Generic_DeclineProposal : decline;
            response = false;
            return false;
        }

        // Clear any stuck marriage quest so the new ceremony starts cleanly
        PolygamyPlugin.ClearPendingMarriageQuests();

        SingletonBehaviour<GameSave>.Instance.SetProgressStringCharacter("EngagedToRNPC", name);
        Player.Instance?.QuestList?.StartQuest(name + "MarriageQuest");

        __result = PolygamyPlugin.GetAcceptProposal(name);
        response = true;
        return false;
    }
}

[HarmonyPatch(typeof(NPCAI), "MarryPlayer")]
internal static class HarmonyPatch_NPCAI_MarryPlayer
{
    private static bool Prefix(NPCAI __instance)
    {
        if (__instance == null || (SingletonBehaviour<GameSave>.Instance == null || SingletonBehaviour<GameSave>.Instance.CurrentSave == null)) return true;

        string name = __instance.OriginalName;
        SingletonBehaviour<GameSave>.Instance.SetProgressBoolCharacter("MarriedTo" + name, true);
        SingletonBehaviour<GameSave>.Instance.SetProgressStringCharacter("MarriedWith", name);
        SingletonBehaviour<GameSave>.Instance.SetProgressStringCharacter("EngagedToRNPC", "");
        SingletonBehaviour<GameSave>.Instance.SetProgressBoolCharacter(name + "MarriedWalkPath", true);

        PolygamyPlugin.SaveAnniversary(name);
        PolygamyPlugin.ClearPendingMarriageQuests();

        try { Utilities.UnlockAcheivement(85); } catch { }

        __instance.GenerateCycle();
        return false;
    }
}

[HarmonyPatch(typeof(NPCAI), "HandleMemoryLossPotion")]
internal static class HarmonyPatch_NPCAI_HandleMemoryLossPotion
{
    private static bool Prefix(NPCAI __instance, ref string __result)
    {
        if (__instance == null || !__instance.Romanceable || (SingletonBehaviour<GameSave>.Instance == null || SingletonBehaviour<GameSave>.Instance.CurrentSave == null))
            return true;

        string name = __instance.OriginalName;
        bool wasMarried = SingletonBehaviour<GameSave>.Instance.GetProgressBoolCharacter("MarriedTo" + name)
                       || SingletonBehaviour<GameSave>.Instance.GetProgressStringCharacter("MarriedWith") == name;

        __result = PolygamyPlugin.GetMLPDialogue(name, wasMarried);

        SingletonBehaviour<GameSave>.Instance.SetProgressBoolCharacter("MarriedTo" + name, false);
        SingletonBehaviour<GameSave>.Instance.SetProgressBoolCharacter(name + "MarriedWalkPath", false);
        SingletonBehaviour<GameSave>.Instance.SetProgressStringCharacter("PolygamyAnniv_" + name, "");

        if (SingletonBehaviour<GameSave>.Instance.GetProgressStringCharacter("MarriedWith") == name)
        {
            var remaining = PolygamyPlugin.GetMarriedSpouses().Where(s => s != name).ToList();
            string nextMain = remaining.Count > 0 ? remaining[0] : "";
            SingletonBehaviour<GameSave>.Instance.SetProgressStringCharacter("MarriedWith", nextMain);
            if (!string.IsNullOrEmpty(nextMain))
                PolygamyPlugin.SetMainSpouse(nextMain, true);
        }

        __instance.PlatonicPlayer();
        __instance.GeneratePath();
        return false;
    }
}

[HarmonyPatch(typeof(Player), "RequestSleep")]
internal static class HarmonyPatch_Player_RequestSleep
{
    private static bool Prefix(Bed bed, bool isMarriageBed, MarriageOvernightCutscene marriageOvernightCutscene, bool isCutsceneComplete)
    {
        if (!isMarriageBed || (SingletonBehaviour<GameSave>.Instance == null || SingletonBehaviour<GameSave>.Instance.CurrentSave == null))
            return true;

        var spouses = PolygamyPlugin.GetMarriedSpouses();
        if (spouses.Count <= 1)
            return true;

        string currentMain = SingletonBehaviour<GameSave>.Instance.GetProgressStringCharacter("MarriedWith");
        bool tooEarly = SingletonBehaviour<DayCycle>.Instance != null && SingletonBehaviour<DayCycle>.Instance.Time.Hour < 18;

        var tree = new LocalizedDialogueTree();
        var mainResponses = new Dictionary<int, Response>();
        int idx = 1;

        if (!tooEarly)
        {
            mainResponses[idx++] = new Response
            {
                responseText = () => ScriptLocalization.Sleep,
                action = () =>
                {
                    DialogueController.Instance.CancelDialogue(false);
                    Player.Instance.RequestSleep(bed, false, marriageOvernightCutscene, isCutsceneComplete);
                }
            };
        }

        mainResponses[idx++] = new Response
        {
            responseText = () => string.IsNullOrEmpty(currentMain)
                ? PolygamyPlugin.T("Invitar a un cónyuge a casa", "Invite a spouse home")
                : PolygamyPlugin.T($"Invitar a otro cónyuge a casa (Hoy: {currentMain})", $"Invite another spouse home (Today: {currentMain})"),
            action = () => tree.Talk("SpousePage0")
        };

        if (PolygamyPlugin.DailyRotationMode.Value != RotationMode.Manual && !string.IsNullOrEmpty(currentMain))
        {
            mainResponses[idx++] = new Response
            {
                responseText = () => PolygamyPlugin.SkipNextRotation
                    ? PolygamyPlugin.T($"Reanudar rotación mañana ({currentMain} pausado)", $"Resume rotation tomorrow ({currentMain} paused)")
                    : PolygamyPlugin.T($"Quedarme con {currentMain} mañana también", $"Stay with {currentMain} tomorrow too"),
                action = () =>
                {
                    PolygamyPlugin.SkipNextRotation = !PolygamyPlugin.SkipNextRotation;
                    DialogueController.Instance.CancelDialogue(false);
                    PolygamyPlugin.SendGameNotification(PolygamyPlugin.SkipNextRotation
                        ? PolygamyPlugin.T($"Mañana también te quedarás con {currentMain}.", $"You'll stay with {currentMain} tomorrow as well.")
                        : PolygamyPlugin.T("Rotación diaria reanudada.", "Daily rotation resumed."));
                }
            };
        }

        mainResponses[idx++] = new Response
        {
            responseText = () => PolygamyPlugin.T("Nada", "Nothing"),
            action = () => DialogueController.Instance.CancelDialogue(false)
        };

        tree.AddNode("Main", new DialogueNode
        {
            dialogueText = new List<string>
            {
                tooEarly
                    ? ScriptLocalization.TooEarlyToSleep + "\n" + PolygamyPlugin.T("¿Qué te gustaría hacer?", "What would you like to do?")
                    : PolygamyPlugin.T("¿Qué te gustaría hacer?", "What would you like to do?")
            },
            responses = mainResponses
        });

        // Paginated spouse selector (3 spouses per page + Next + Cancel)
        const int perPage = 3;
        int totalPages = Mathf.Max(1, (int)Math.Ceiling(spouses.Count / (float)perPage));
        for (int p = 0; p < totalPages; p++)
        {
            int pageIdx = p;
            var pageResponses = new Dictionary<int, Response>();
            int rIdx = 1;

            foreach (string spouse in spouses.Skip(pageIdx * perPage).Take(perPage))
            {
                string chosen = spouse;
                string label = chosen == currentMain
                    ? chosen + PolygamyPlugin.T(" (En casa)", " (At home)")
                    : chosen;

                pageResponses[rIdx++] = new Response
                {
                    responseText = () => label,
                    action = () =>
                    {
                        PolygamyPlugin.SetMainSpouse(chosen, true);
                        DialogueController.Instance.CancelDialogue(false);
                        PolygamyPlugin.SendGameNotification(PolygamyPlugin.T(
                            $"Has invitado a {chosen} a casa hoy.",
                            $"You invited {chosen} home today."
                        ));
                    }
                };
            }

            if (totalPages > 1)
            {
                int nextPage = (pageIdx + 1) % totalPages;
                pageResponses[rIdx++] = new Response
                {
                    responseText = () => PolygamyPlugin.T("Siguiente", "Next"),
                    action = () => tree.Talk("SpousePage" + nextPage)
                };
            }

            pageResponses[rIdx++] = new Response
            {
                responseText = () => PolygamyPlugin.T("Cancelar", "Nevermind"),
                action = () => DialogueController.Instance.CancelDialogue(false)
            };

            tree.AddNode("SpousePage" + pageIdx, new DialogueNode
            {
                dialogueText = new List<string>
                {
                    PolygamyPlugin.T("¿A quién quieres invitar a casa hoy?", "Who would you like to invite home today?")
                },
                responses = pageResponses
            });
        }

        tree.Talk("Main");
        return false;
    }
}

[HarmonyPatch(typeof(LocalizedDialogueTree), "BernardHandleDivorce")]
internal static class HarmonyPatch_BernardHandleDivorce
{
    private static bool Prefix()
    {
        if ((SingletonBehaviour<GameSave>.Instance == null || SingletonBehaviour<GameSave>.Instance.CurrentSave == null)) return true;
        var spouses = PolygamyPlugin.GetMarriedSpouses();
        if (spouses.Count <= 1) return true;

        var tree = new LocalizedDialogueTree();
        const int perPage = 3;
        int totalPages = Mathf.Max(1, (int)Math.Ceiling(spouses.Count / (float)perPage));

        for (int p = 0; p < totalPages; p++)
        {
            int pageIdx = p;
            var pageResponses = new Dictionary<int, Response>();
            int rIdx = 1;

            foreach (string spouse in spouses.Skip(pageIdx * perPage).Take(perPage))
            {
                string target = spouse;
                pageResponses[rIdx++] = new Response
                {
                    responseText = () => target,
                    action = () =>
                    {
                        tree.AddNode("Confirm_" + target, new DialogueNode
                        {
                            dialogueText = new List<string>
                            {
                                PolygamyPlugin.T(
                                    $"¿Seguro que quieres divorciarte de {target}?",
                                    $"Are you sure you want to divorce {target}?"
                                )
                            },
                            responses = new Dictionary<int, Response>
                            {
                                [1] = new Response
                                {
                                    responseText = () => ScriptLocalization.Yes,
                                    action = () =>
                                    {
                                        SingletonBehaviour<GameSave>.Instance.SetProgressBoolCharacter("MarriedTo" + target, false);
                                        SingletonBehaviour<GameSave>.Instance.SetProgressBoolCharacter(target + "MarriedWalkPath", false);
                                        SingletonBehaviour<GameSave>.Instance.SetProgressStringCharacter("PolygamyAnniv_" + target, "");

                                        if (SingletonBehaviour<GameSave>.Instance.GetProgressStringCharacter("MarriedWith") == target)
                                        {
                                            var remaining = PolygamyPlugin.GetMarriedSpouses().Where(s => s != target).ToList();
                                            string nextMain = remaining.Count > 0 ? remaining[0] : "";
                                            SingletonBehaviour<GameSave>.Instance.SetProgressStringCharacter("MarriedWith", nextMain);
                                            if (!string.IsNullOrEmpty(nextMain))
                                                PolygamyPlugin.SetMainSpouse(nextMain, true);
                                        }

                                        var npc = SingletonBehaviour<NPCManager>.Instance?.GetRealNPC(target);
                                        if (npc != null)
                                        {
                                            npc.PlatonicPlayer();
                                            npc.GeneratePath();
                                        }

                                        DialogueController.Instance.CancelDialogue(false);
                                    }
                                },
                                [2] = new Response
                                {
                                    responseText = () => ScriptLocalization.No,
                                    action = () => DialogueController.Instance.CancelDialogue(false)
                                }
                            }
                        });
                        tree.Talk("Confirm_" + target);
                    }
                };
            }

            if (totalPages > 1)
            {
                int nextPage = (pageIdx + 1) % totalPages;
                pageResponses[rIdx++] = new Response
                {
                    responseText = () => PolygamyPlugin.T("Siguiente", "Next"),
                    action = () => tree.Talk("DivorcePage" + nextPage)
                };
            }

            pageResponses[rIdx++] = new Response
            {
                responseText = () => PolygamyPlugin.T("Cancelar", "Nevermind"),
                action = () => DialogueController.Instance.CancelDialogue(false)
            };

            tree.AddNode("DivorcePage" + pageIdx, new DialogueNode
            {
                dialogueText = new List<string>
                {
                    PolygamyPlugin.T("¿De quién quieres divorciarte?", "Who do you want to divorce?")
                },
                responses = pageResponses
            });
        }

        tree.Talk("DivorcePage0");
        return false;
    }
}
