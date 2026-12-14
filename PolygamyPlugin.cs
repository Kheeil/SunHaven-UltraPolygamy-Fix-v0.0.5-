using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using I2.Loc;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TinyJson;
using UnityEngine;
using UnityEngine.Events;
using Wish;

namespace Polygamy;

[BepInPlugin(pluginGuid, pluginName, pluginVersion)]
public class PolygamyPlugin : BaseUnityPlugin
{
    private const string pluginGuid = "vurawnica.sunhaven.polygamy";
    private const string pluginName = "Polygamy";
    private const string pluginVersion = "0.0.5";

    private static string jsonUltraPolyGamySpoutsPath = Path.Combine(Paths.ConfigPath, "ultra_polygamy_spoutes.json");
    private static Dictionary<string, string> ultraPolyGamySpouts = new Dictionary<string, string>();
    private Harmony m_harmony = new Harmony(pluginGuid);
    public static ManualLogSource logger;

    private static ConfigEntry<bool> marryEveryoneAgainConfig;

    private static string lastScene = null;
    private static Vector3 lastLocation;

    public static void write_exception_to_console(Exception ex)
    {
        logger?.LogError($"[{pluginName}] {ex}");
    }

    private void Awake()
    {
        logger = this.Logger;
        marryEveryoneAgainConfig = Config.Bind(
            "General.Toggles",
            "polyGamyModMarryEveryoneAgain",
            true,
            "Allow marrying (renewing vows with) characters you are already married to."
        );

        logger.LogInfo($"Plugin {pluginName} v{pluginVersion} loaded.");

        try
        {
            HarmonyPatch_ScenePortalSpot_EnterHouse.Patch(this.m_harmony);
            this.m_harmony.PatchAll();
            logger.LogInfo($"Harmony patches applied successfully.");
        }
        catch (Exception ex)
        {
            write_exception_to_console(ex);
        }
    }

    private static void SaveAndReloadHouse()
    {
        lastScene = ScenePortalManager.ActiveSceneName;
        lastLocation = Player.Instance.transform.position;
        UnityAction returnAction = () =>
        {
            if (!string.IsNullOrEmpty(lastScene))
            {
                ScenePortalManager.Instance.ChangeScene(lastLocation, lastScene);
            }
        };
        ScenePortalManager.Instance.ChangeScene(new Vector2(361.236755f, 124.104744f), "2playerfarm", returnAction);
    }

    private static List<string> GetMarriedSpouses()
    {
        var spouses = new List<string>();
        if (SingletonBehaviour<NPCManager>.Instance == null || SingletonBehaviour<GameSave>.Instance == null)
            return spouses;

        foreach (var npcai in SingletonBehaviour<NPCManager>.Instance._npcs.Values)
        {
            if (npcai == null || !npcai.Romanceable) continue;
            if (SingletonBehaviour<GameSave>.Instance.GetProgressBoolCharacter("MarriedTo" + npcai.OriginalName))
            {
                if (!spouses.Contains(npcai.OriginalName))
                    spouses.Add(npcai.OriginalName);
            }
        }
        return spouses;
    }

    [HarmonyPatch(typeof(NPCAI), "HandleLoveLetter")]
    class HarmonyPatch_NPCAI_HandleLoveLetter
    {
        private static bool NPCAI_CycleUnlocked(NPCAI npc)
        {
            string progressID = npc.OriginalName switch
            {
                "Catherine" => "Catherine Cycle 9",
                "Claude" => "Claude Cycle 11",
                "Darius" => "Darius Cycle 11",
                "Donovan" => "Donovan Cycle 8",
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
                "Vaan" => "Vaan Cycle 8",
                "Vivi" => "Vivi Cycle 5",
                "Wesley" => "Wesley Cycle 5",
                "Wornhardt" => "Wornhardt Cycle 10",
                "Xyla" => "Xyla Cycle 11",
                "Zaria" => "Zaria Cycle 5",
                "Elyssia" => "Elyssia Cycle 5",
                "Thorian" => "Thorian Cycle 5",
                _ => "Anne Cycle 10"
            };
            return SingletonBehaviour<GameSave>.Instance.GetProgressBoolCharacter(progressID);
        }

        private static bool Prefix(ref string __result, out bool response, NPCAI __instance)
        {
            response = false;
            if (__instance == null) return true;

            if (__instance.OriginalName.Equals("Wesley") &&
                !SingletonBehaviour<GameSave>.Instance.GetProgressBoolCharacter("UnlockedWesley"))
            {
                Player.Instance.Inventory.AddItem(502);
                __result = ScriptLocalization.RNPC_Welsey_LoveLetter_Reject;
                return false;
            }

            if (__instance.IsMarriedToPlayer() || __instance.IsDatingPlayer())
            {
                Player.Instance.Inventory.AddItem(502);
                __result = ScriptLocalization.RNPC_Generic_LoveLetter_Reject_01 + "[]" + ScriptLocalization.RNPC_Generic_LoveLetter_Reject_02;
                return false;
            }

            if (!SingletonBehaviour<GameSave>.Instance.CurrentSave.characterData.Relationships.TryGetValue(__instance.OriginalName, out float num) ||
                num < 25.0f ||
                !NPCAI_CycleUnlocked(__instance))
            {
                Player.Instance.Inventory.AddItem(502);
                __result = ScriptLocalization.RNPC_Generic_LoveLetter_Reject_00 + "[]" + ScriptLocalization.RNPC_Generic_LoveLetter_Reject_02;
                return false;
            }

            response = true;
            __instance.DatePlayer();
            __result = ScriptLocalization.RNPC_Generic_LoveLetter_Accept;
            return false;
        }
    }

    [HarmonyPatch(typeof(NPCAI), "HandleWeddingRing")]
    class HarmonyPatch_NPCAI_HandleWeddingRing
    {
        private static string GetDeclineProposal00(string name) => name switch
        {
            "Anne" => ScriptLocalization.RNPC_Anne_DeclineProposal_00,
            "Kai" => ScriptLocalization.RNPC_Kai_DeclineProposal_00,
            "Karish" => ScriptLocalization.RNPC_Karish_DeclineProposal_00,
            "Lucius" => ScriptLocalization.RNPC_Lucius_DeclineProposal_00,
            "Lynn" => ScriptLocalization.RNPC_Lynn_DeclineProposal_00,
            "Miyeon" => ScriptLocalization.RNPC_Miyeon_DeclineProposal_00,
            "Shang" => ScriptLocalization.RNPC_Shang_DeclineProposal_00,
            "Vivi" => ScriptLocalization.RNPC_Vivi_DeclineProposal_00,
            "Wesley" => ScriptLocalization.RNPC_Wesley_DeclineProposal_00,
            "Zaria" => ScriptLocalization.RNPC_Zaria_DeclineProposal_00,
            "Elyssia" => ScriptLocalization.RNPC_Elyssia_DeclineProposal_00,
            "Thorian" => ScriptLocalization.RNPC_Thorian_DeclineProposal_00,
            _ => ""
        };

        private static string GetDeclineProposal01(string name) => name switch
        {
            "Anne" => ScriptLocalization.RNPC_Anne_DeclineProposal_01,
            "Kai" => ScriptLocalization.RNPC_Kai_DeclineProposal_01,
            "Karish" => ScriptLocalization.RNPC_Karish_DeclineProposal_01,
            "Lucius" => ScriptLocalization.RNPC_Lucius_DeclineProposal_01,
            "Lynn" => ScriptLocalization.RNPC_Lynn_DeclineProposal_01,
            "Miyeon" => ScriptLocalization.RNPC_Miyeon_DeclineProposal_01,
            "Shang" => ScriptLocalization.RNPC_Shang_DeclineProposal_01,
            "Vivi" => ScriptLocalization.RNPC_Vivi_DeclineProposal_01,
            "Wesley" => ScriptLocalization.RNPC_Wesley_DeclineProposal_01,
            "Zaria" => ScriptLocalization.RNPC_Zaria_DeclineProposal_01,
            "Elyssia" => ScriptLocalization.RNPC_Elyssia_DeclineProposal_01,
            "Thorian" => ScriptLocalization.RNPC_Thorian_DeclineProposal_01,
            _ => ""
        };

        private static string GetAcceptProposal(string name) => name switch
        {
            "Anne" => ScriptLocalization.RNPC_Anne_AcceptProposal,
            "Catherine" => ScriptLocalization.RNPC_Catherine_AcceptProposal,
            "Claude" => ScriptLocalization.RNPC_Claude_AcceptProposal,
            "Darius" => ScriptLocalization.RNPC_Darius_AcceptProposal,
            "Donovan" => ScriptLocalization.RNPC_Donovan_AcceptProposal,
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
            "Vaan" => ScriptLocalization.RNPC_Vaan_AcceptProposal,
            "Vivi" => ScriptLocalization.RNPC_Vivi_AcceptProposal,
            "Wesley" => ScriptLocalization.RNPC_Wesley_AcceptProposal,
            "Wornhardt" => ScriptLocalization.RNPC_Wornhardt_AcceptProposal,
            "Xyla" => ScriptLocalization.RNPC_Xyla_AcceptProposal,
            "Zaria" => ScriptLocalization.RNPC_Zaria_AcceptProposal,
            "Elyssia" => ScriptLocalization.RNPC_Elyssia_AcceptProposal,
            "Thorian" => ScriptLocalization.RNPC_Thorian_AcceptProposal,
            _ => ScriptLocalization.RNPC_Generic_AcceptProposal
        };

        private static bool Prefix(ref string __result, out bool response, NPCAI __instance)
        {
            response = false;
            if (__instance == null) return true;

            string npcName = __instance.OriginalName;
            bool alreadyMarriedToThis = __instance.IsMarriedToPlayer();

            if (alreadyMarriedToThis && !marryEveryoneAgainConfig.Value)
            {
                Player.Instance.Inventory.AddItem(6107);
                string decline = GetDeclineProposal01(npcName);
                __result = string.IsNullOrEmpty(decline)
                    ? ScriptLocalization.RNPC_Generic_DeclineProposal
                    : decline + "[]" + ScriptLocalization.RNPC_Generic_DeclineProposal;
                return false;
            }

            if (!alreadyMarriedToThis)
            {
                bool isDating = __instance.IsDatingPlayer();
                bool cycle14 = SingletonBehaviour<GameSave>.Instance.GetProgressBoolCharacter(npcName + " Cycle 14");
                bool hasHearts = SingletonBehaviour<GameSave>.Instance.CurrentSave.characterData.Relationships.TryGetValue(npcName, out float value) && value >= 75.0f;

                if (!isDating || !cycle14 || !hasHearts)
                {
                    Player.Instance.Inventory.AddItem(6107);
                    string decline = GetDeclineProposal00(npcName);
                    __result = string.IsNullOrEmpty(decline)
                        ? ScriptLocalization.RNPC_Generic_DeclineProposal
                        : decline + "[]" + ScriptLocalization.RNPC_Generic_DeclineProposal;
                    return false;
                }
            }

            // Clear any pending marriage quests to avoid conflicts
            foreach (string quest in Player.Instance.QuestList.questLog.Keys.ToList())
            {
                if (quest.Contains("MarriageQuest"))
                {
                    Player.Instance.QuestList.AbandonQuest(quest);
                }
            }

            response = true;
            SingletonBehaviour<GameSave>.Instance.SetProgressBoolCharacter("EngagedToRNPC", true);
            Player.Instance.QuestList.StartQuest(npcName + "MarriageQuest");
            __result = GetAcceptProposal(npcName);
            return false;
        }
    }

    class HarmonyPatch_ScenePortalSpot_EnterHouse
    {
        public static UnityAction onChangeScene = null;
        public static PlayerHouse playerHouse = null;
        public static DecorationPositionData oldMeta = null;
        private static MethodInfo onChangeSceneMethod = null;
        private static bool patched = false;

        private static void SetMetaPostfix(DecorationPositionData decorationData, PlayerHouse __instance)
        {
            if (onChangeSceneMethod == null)
            {
                onChangeSceneMethod = __instance.GetType().GetMethod("OnChangeScene", BindingFlags.NonPublic | BindingFlags.Instance);
            }
            onChangeSceneMethod?.Invoke(__instance, null);
            decorationData.meta = __instance.meta;
            oldMeta = decorationData;
            playerHouse = __instance;
        }

        public static void OnChangeScenePrefix(ScenePortalSpot __instance)
        {
            UnityAction action = __instance.onChangeScene ?? onChangeScene;
            if (action == null) return;

            if (action.Method?.ReflectedType?.Name == "PlayerHouse")
            {
                onChangeScene = action;
            }
        }

        public static void Patch(Harmony harmony)
        {
            if (patched) return;

            var baseSetMeta = AccessTools.Method(typeof(PlayerHouse), "SetMeta");
            var prefixSetMeta = AccessTools.Method(typeof(HarmonyPatch_ScenePortalSpot_EnterHouse), nameof(SetMetaPostfix));
            if (baseSetMeta != null && prefixSetMeta != null)
            {
                harmony.Patch(baseSetMeta, postfix: new HarmonyMethod(prefixSetMeta));
            }

            var scene = AccessTools.Method(typeof(ScenePortalSpot), "OnChangeScene");
            var scenePrefix = AccessTools.Method(typeof(HarmonyPatch_ScenePortalSpot_EnterHouse), nameof(OnChangeScenePrefix));
            if (scene != null && scenePrefix != null)
            {
                harmony.Patch(scene, prefix: new HarmonyMethod(scenePrefix));
            }

            patched = true;
        }
    }

    [HarmonyPatch(typeof(NPCAI), "HandleMemoryLossPotion")]
    class HarmonyPatch_NPCAI_HandleMemoryLossPotion
    {
        private static string GetMLPDialogue(string name, bool married)
        {
            if (married)
            {
                return name switch
                {
                    "Wornhardt" => ScriptLocalization.RNPC_Wornhardt_MLP_Married,
                    "Zaria" => ScriptLocalization.RNPC_Zaria_MLP_Married,
                    "Donovan" => ScriptLocalization.RNPC_Donovan_MLP_Married,
                    "Karish" => ScriptLocalization.RNPC_Karish_MLP_Married,
                    "Claude" => ScriptLocalization.RNPC_Claude_MLP_Married,
                    "Jun" => ScriptLocalization.RNPC_Jun_MLP_Married,
                    "Vivi" => ScriptLocalization.RNPC_Vivi_MLP_Married,
                    "Lynn" => ScriptLocalization.RNPC_Lynn_MLP_Married,
                    "Liam" => ScriptLocalization.RNPC_Liam_MLP_Married,
                    "Anne" => ScriptLocalization.RNPC_Anne_MLP_Married,
                    "Miyeon" => ScriptLocalization.RNPC_Miyeon_MLP_Married,
                    "Kitty" => ScriptLocalization.RNPC_Kitty_MLP_Married,
                    "Lucius" => ScriptLocalization.RNPC_Lucius_MLP_Married,
                    "Shang" => ScriptLocalization.RNPC_Shang_MLP_Married,
                    "Wesley" => ScriptLocalization.RNPC_Wesley_MLP_Married,
                    "Darius" => ScriptLocalization.RNPC_Darius_MLP_Married,
                    "Xyla" => ScriptLocalization.RNPC_Xyla_MLP_Married,
                    "Catherine" => ScriptLocalization.RNPC_Catherine_MLP_Married,
                    "Lucia" => ScriptLocalization.RNPC_Lucia_MLP_Married,
                    "Iris" => ScriptLocalization.RNPC_Iris_MLP_Married,
                    "Kai" => ScriptLocalization.RNPC_Kai_MLP_Married,
                    "Vaan" => ScriptLocalization.RNPC_Vaan_MLP_Married,
                    "Nathaniel" => ScriptLocalization.RNPC_Nathaniel_MLP_Married,
                    "Elyssia" => ScriptLocalization.RNPC_Elyssia_MLP_Married,
                    "Thorian" => ScriptLocalization.RNPC_Thorian_MLP_Married,
                    _ => ScriptLocalization.RNPC_Anne_MLP_Married
                };
            }

            return name switch
            {
                "Wornhardt" => ScriptLocalization.RNPC_Wornhardt_MLP,
                "Zaria" => ScriptLocalization.RNPC_Zaria_MLP,
                "Donovan" => ScriptLocalization.RNPC_Donovan_MLP,
                "Karish" => ScriptLocalization.RNPC_Karish_MLP,
                "Claude" => ScriptLocalization.RNPC_Claude_MLP,
                "Jun" => ScriptLocalization.RNPC_Jun_MLP,
                "Vivi" => ScriptLocalization.RNPC_Vivi_MLP,
                "Lynn" => ScriptLocalization.RNPC_Lynn_MLP,
                "Liam" => ScriptLocalization.RNPC_Liam_MLP,
                "Anne" => ScriptLocalization.RNPC_Anne_MLP,
                "Miyeon" => ScriptLocalization.RNPC_Miyeon_MLP,
                "Kitty" => ScriptLocalization.RNPC_Kitty_MLP,
                "Lucius" => ScriptLocalization.RNPC_Lucius_MLP,
                "Shang" => ScriptLocalization.RNPC_Shang_MLP,
                "Wesley" => ScriptLocalization.RNPC_Wesley_MLP,
                "Darius" => ScriptLocalization.RNPC_Darius_MLP,
                "Xyla" => ScriptLocalization.RNPC_Xyla_MLP,
                "Catherine" => ScriptLocalization.RNPC_Catherine_MLP,
                "Lucia" => ScriptLocalization.RNPC_Lucia_MLP,
                "Iris" => ScriptLocalization.RNPC_Iris_MLP,
                "Kai" => ScriptLocalization.RNPC_Kai_MLP,
                "Vaan" => ScriptLocalization.RNPC_Vaan_MLP,
                "Nathaniel" => ScriptLocalization.RNPC_Nathaniel_MLP,
                "Elyssia" => ScriptLocalization.RNPC_Elyssia_MLP,
                "Thorian" => ScriptLocalization.RNPC_Thorian_MLP,
                _ => ScriptLocalization.RNPC_Anne_MLP
            };
        }

        private static bool Prefix(ref string __result, out bool response, NPCAI __instance)
        {
            response = true;
            try
            {
                List<string> spouses = GetMarriedSpouses();
                if (spouses.Count <= 1)
                {
                    return true;
                }

                string npcName = __instance.OriginalName;
                bool wasMarried = __instance.IsMarriedToPlayer();
                __instance.PlatonicPlayer();

                if (GameSave.CurrentCharacter.Relationships.ContainsKey(npcName))
                {
                    GameSave.CurrentCharacter.Relationships[npcName] = Mathf.Max(0f, GameSave.CurrentCharacter.Relationships[npcName]);
                }

                string currentMain = SingletonBehaviour<GameSave>.Instance.GetProgressStringCharacter("MarriedWith");
                if (currentMain == npcName)
                {
                    string newMain = spouses.FirstOrDefault(s => s != npcName) ?? "";
                    SingletonBehaviour<GameSave>.Instance.SetProgressStringCharacter("MarriedWith", newMain);
                    SingletonBehaviour<GameSave>.Instance.SetProgressBoolCharacter("MarriedTo" + npcName, false);
                    SingletonBehaviour<GameSave>.Instance.SetProgressBoolWorld(npcName + "MarriedWalkPath", false, true);

                    NPCAI realNPC = SingletonBehaviour<NPCManager>.Instance.GetRealNPC(npcName);
                    if (realNPC != null)
                    {
                        realNPC.GeneratePath();
                        SingletonBehaviour<NPCManager>.Instance.StartNPCPath(realNPC);
                    }
                }

                __instance.GenerateCycle(false);
                __result = GetMLPDialogue(npcName, wasMarried);
                return false;
            }
            catch (Exception e)
            {
                write_exception_to_console(e);
                return true;
            }
        }
    }

    [HarmonyPatch(typeof(NPCAI), "MarryPlayer")]
    class HarmonyPatch_Player_MarryPlayer
    {
        public static void Prefix(NPCAI __instance)
        {
            try
            {
                string currentSpouse = SingletonBehaviour<GameSave>.Instance.GetProgressStringCharacter("MarriedWith");
                if (!string.IsNullOrEmpty(currentSpouse) && currentSpouse != __instance.OriginalName)
                {
                    SingletonBehaviour<GameSave>.Instance.SetProgressBoolWorld(currentSpouse + "MarriedWalkPath", false, true);
                    NPCAI oldNpc = SingletonBehaviour<NPCManager>.Instance.GetRealNPC(currentSpouse);
                    if (oldNpc != null)
                    {
                        oldNpc.GeneratePath();
                        SingletonBehaviour<NPCManager>.Instance.StartNPCPath(oldNpc);
                    }
                }
            }
            catch (Exception e)
            {
                write_exception_to_console(e);
            }
        }
    }

    [HarmonyPatch(typeof(Player), "RequestSleep")]
    class HarmonyPatch_Player_RequestSleep
    {
        public static bool Prefix(Bed bed, bool isMarriageBed = false, MarriageOvernightCutscene marriageOvernightCutscene = null, bool isCutsceneComplete = false)
        {
            try
            {
                if (!isMarriageBed || isCutsceneComplete)
                {
                    return true;
                }

                List<string> spouses = GetMarriedSpouses();
                if (spouses.Count <= 1)
                {
                    return true;
                }

                string marriedWith = SingletonBehaviour<GameSave>.Instance.GetProgressStringCharacter("MarriedWith");
                string mainSpouseText = string.IsNullOrEmpty(marriedWith)
                    ? "Change main spouse"
                    : $"Change main spouse ({marriedWith})";

                string sleepNode = (SingletonBehaviour<DayCycle>.Instance.Time.Hour >= 18 || SingletonBehaviour<DayCycle>.Instance.Time.Hour < 6)
                    ? "Sleep"
                    : "Early";

                var tree = new LocalizedDialogueTree { npc = null };

                tree.AddNode("Bed", new DialogueNode
                {
                    dialogueText = new List<string> { "What do you want to do?" },
                    responses = new Dictionary<int, Response>
                    {
                        [0] = new Response { responseText = () => ScriptLocalization.Sleep, action = () => tree.Talk(sleepNode, true, null) },
                        [1] = new Response { responseText = () => mainSpouseText, action = () => tree.Talk("ChangeMainSpouse1", true, null) },
                        [2] = new Response { responseText = () => "Nothing", action = () => DialogueController.Instance.CancelDialogue() }
                    }
                });

                tree.AddNode("Sleep", new DialogueNode
                {
                    dialogueText = new List<string> { ScriptLocalization.SleepRequestSpouse },
                    responses = new Dictionary<int, Response>
                    {
                        [0] = new Response
                        {
                            responseText = () => ScriptLocalization.Yes,
                            action = () =>
                            {
                                marriageOvernightCutscene?.Begin();
                                DialogueController.Instance.CancelDialogue();
                            }
                        },
                        [1] = new Response
                        {
                            responseText = () => ScriptLocalization.No,
                            action = () => DialogueController.Instance.CancelDialogue()
                        }
                    }
                });

                tree.AddNode("Early", new DialogueNode
                {
                    dialogueText = new List<string> { ScriptLocalization.TooEarlyToSleep }
                });

                var pageResponses = new Dictionary<int, Response>();
                int i = 0;
                int page = 1;

                foreach (string spouseName in spouses)
                {
                    if (i == 3)
                    {
                        string currentPage = "ChangeMainSpouse" + page;
                        page++;
                        string nextPage = "ChangeMainSpouse" + page;
                        pageResponses[i] = new Response
                        {
                            responseText = () => "Next",
                            action = () => tree.Talk(nextPage, true, null)
                        };
                        tree.AddNode(currentPage, new DialogueNode
                        {
                            dialogueText = new List<string> { "Who will be your main spouse?" },
                            responses = pageResponses
                        });
                        i = 0;
                        pageResponses = new Dictionary<int, Response>();
                    }

                    string targetName = spouseName;
                    pageResponses[i] = new Response
                    {
                        responseText = () => targetName,
                        action = () =>
                        {
                            string current = SingletonBehaviour<GameSave>.Instance.GetProgressStringCharacter("MarriedWith");
                            if (!string.IsNullOrEmpty(current) && current != targetName)
                            {
                                SingletonBehaviour<GameSave>.Instance.SetProgressBoolWorld(current + "MarriedWalkPath", false, true);
                                NPCAI oldNpc = SingletonBehaviour<NPCManager>.Instance.GetRealNPC(current);
                                if (oldNpc != null)
                                {
                                    oldNpc.GeneratePath();
                                    SingletonBehaviour<NPCManager>.Instance.StartNPCPath(oldNpc);
                                }
                            }

                            SingletonBehaviour<GameSave>.Instance.SetProgressStringCharacter("MarriedWith", targetName);
                            if (SingletonBehaviour<GameSave>.Instance.GetProgressBoolWorld("Tier3House"))
                            {
                                SingletonBehaviour<GameSave>.Instance.SetProgressBoolWorld(targetName + "MarriedWalkPath", true, true);
                                NPCAI newNpc = SingletonBehaviour<NPCManager>.Instance.GetRealNPC(targetName);
                                if (newNpc != null)
                                {
                                    newNpc.GeneratePath();
                                    SingletonBehaviour<NPCManager>.Instance.StartNPCPath(newNpc);
                                }
                            }

                            DialogueController.Instance.CancelDialogue();
                            SaveAndReloadHouse();
                        }
                    };
                    i++;
                }

                pageResponses[i] = new Response
                {
                    responseText = () => "Nevermind",
                    action = () => DialogueController.Instance.CancelDialogue()
                };
                tree.AddNode("ChangeMainSpouse" + page, new DialogueNode
                {
                    dialogueText = new List<string> { "Who will be your main spouse?" },
                    responses = pageResponses
                });

                tree.Talk("Bed", true, null);
                return false;
            }
            catch (Exception ex)
            {
                write_exception_to_console(ex);
                return true;
            }
        }
    }

    [HarmonyPatch(typeof(LocalizedDialogueTree), "BernardHandleDivorce")]
    class HarmonyPatch_Player_BernardHandleDivorce
    {
        private static void AddConfirmNode(LocalizedDialogueTree tree, string name, string newMain)
        {
            tree.AddNode("ConfirmDivorce", new DialogueNode
            {
                dialogueText = new List<string> { $"Are you sure you want to divorce {name}?" },
                responses = new Dictionary<int, Response>
                {
                    [0] = new Response
                    {
                        responseText = () => ScriptLocalization.Yes,
                        action = () =>
                        {
                            Utilities.UnlockAcheivement(131);
                            if (SingletonBehaviour<GameSave>.Instance.GetProgressStringCharacter("MarriedWith") == name)
                            {
                                SingletonBehaviour<GameSave>.Instance.SetProgressStringCharacter("MarriedWith", newMain);
                            }
                            SingletonBehaviour<GameSave>.Instance.SetProgressBoolCharacter("MarriedTo" + name, false);
                            SingletonBehaviour<GameSave>.Instance.SetProgressBoolWorld(name + "MarriedWalkPath", false);
                            GameSave.CurrentCharacter.Relationships[name] = 40f;

                            NPCAI realNPC = SingletonBehaviour<NPCManager>.Instance.GetRealNPC(name);
                            if (realNPC != null)
                            {
                                realNPC.GenerateCycle(false);
                                realNPC.GeneratePath();
                                SingletonBehaviour<NPCManager>.Instance.StartNPCPath(realNPC);
                            }
                            DialogueController.Instance.CancelDialogue();
                        }
                    },
                    [1] = new Response
                    {
                        responseText = () => ScriptLocalization.No,
                        action = () => DialogueController.Instance.CancelDialogue()
                    }
                }
            });
        }

        private static bool Prefix()
        {
            try
            {
                List<string> spouses = GetMarriedSpouses();
                if (spouses.Count <= 1)
                {
                    return true;
                }

                var tree = new LocalizedDialogueTree { npc = null };
                var pageResponses = new Dictionary<int, Response>();
                int i = 0;
                int page = 1;

                foreach (string spouseName in spouses)
                {
                    if (i == 3)
                    {
                        string currentPage = "Divorce" + page;
                        page++;
                        string nextPage = "Divorce" + page;
                        pageResponses[i] = new Response
                        {
                            responseText = () => "Next",
                            action = () => tree.Talk(nextPage, true, null)
                        };
                        tree.AddNode(currentPage, new DialogueNode
                        {
                            dialogueText = new List<string> { "Who do you want to divorce?" },
                            responses = pageResponses
                        });
                        i = 0;
                        pageResponses = new Dictionary<int, Response>();
                    }

                    string targetName = spouseName;
                    pageResponses[i] = new Response
                    {
                        responseText = () => targetName,
                        action = () =>
                        {
                            string newMain = spouses.FirstOrDefault(s => s != targetName) ?? "";
                            AddConfirmNode(tree, targetName, newMain);
                            tree.Talk("ConfirmDivorce", true, null);
                        }
                    };
                    i++;
                }

                pageResponses[i] = new Response
                {
                    responseText = () => "Nevermind",
                    action = () => DialogueController.Instance.CancelDialogue()
                };
                tree.AddNode("Divorce" + page, new DialogueNode
                {
                    dialogueText = new List<string> { "Who do you want to divorce?" },
                    responses = pageResponses
                });

                tree.Talk("Divorce1", true, null);
                return false;
            }
            catch (Exception ex)
            {
                write_exception_to_console(ex);
                return true;
            }
        }
    }
}
