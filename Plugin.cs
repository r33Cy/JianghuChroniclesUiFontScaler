using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.UI.Extensions;

namespace JianghuChroniclesUiFontScaler
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.r33cy.jianghuchronicles.uifontscaler";
        public const string PluginName = "Jianghu Chronicles UI Font Scaler";
        public const string PluginVersion = "1.4.0";

        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<float> ScaleFactor;
        internal static ConfigEntry<int> MinFontSize;
        internal static ConfigEntry<bool> EnableBoundedBestFit;
        internal static ConfigEntry<bool> ScaleTextPicIcons;
        internal static ConfigEntry<bool> CompensateTabIndent;
        internal static ConfigEntry<float> TabIndentVerticalShift;
        internal static ConfigEntry<bool> FixSplitSkillBanner;
        internal static ConfigEntry<bool> InstantDialogueText;
        internal static ConfigEntry<KeyboardShortcut> ReloadHotkey;

        private static readonly ConditionalWeakTable<Text, FontState> States = new();
        private static ConfigFile _config;
        private static HotkeyRunner _runner;
        private Harmony _harmony;

        private void Awake()
        {
            Log = Logger;
            _config = Config;

            Enabled = Config.Bind(
                "General",
                "Enabled",
                true,
                "Enable proportional UI font scaling for English/Latin text.");

            ScaleFactor = Config.Bind(
                "General",
                "ScaleFactor",
                0.61f,
                "Multiplier applied to the original font size (e.g. 0.61 = 61%).");

            MinFontSize = Config.Bind(
                "General",
                "MinFontSize",
                10,
                "Minimum scaled font size in pixels.");

            EnableBoundedBestFit = Config.Bind(
                "General",
                "EnableBoundedBestFit",
                true,
                "Enable Unity BestFit capped strictly at the scaled font size (prevents blowing up text while letting cramped boxes shrink further).");

            ScaleTextPicIcons = Config.Bind(
                "General",
                "ScaleTextPicIcons",
                true,
                "Scale fixed TextPic inline icon dimensions (imageSize/imageOffset) proportionally with fontSize.");

            CompensateTabIndent = Config.Bind(
                "General",
                "CompensateTabIndent",
                true,
                "Expand leading full-width space indents (\\u3000) during mesh generation so scaled text still clears sibling bullet/star icons.");

            TabIndentVerticalShift = Config.Bind(
                "General",
                "TabIndentVerticalShift",
                0.95f,
                "Downward shift as a fraction of font-size reduction (0.0 = off, 0.95 = centred) for top-aligned indented rows so Line 1 stays centred on sibling bullet/star icons.");

            FixSplitSkillBanner = Config.Bind(
                "General",
                "FixSplitSkillBanner",
                true,
                "Route the player character's combat skill callout through the single-box companion banner (AIDZTextEffectUI) so English skill names translate as a full phrase instead of splitting and overlapping per character.");

            InstantDialogueText = Config.Bind(
                "General",
                "InstantDialogueText",
                true,
                "Display NPC interaction dialogue lines all at once instead of revealing them character by character, so XUnity.AutoTranslator translates immediately without holding Submit.");

            ReloadHotkey = Config.Bind(
                "General",
                "ReloadHotkey",
                new KeyboardShortcut(KeyCode.F8),
                "Reload config from disk and re-apply font scaling to all active UI text.");

            _harmony = new Harmony(PluginGuid);
            _harmony.PatchAll(typeof(TextPatches));
            PatchSkillCalloutBanner();
            InstantDialoguePatches.Apply(_harmony);

            if (_runner == null)
            {
                var host = new GameObject("JianghuChroniclesUiFontScaler_HotkeyHost");
                host.hideFlags = HideFlags.HideAndDontSave;
                DontDestroyOnLoad(host);
                _runner = host.AddComponent<HotkeyRunner>();
            }

            int patchedCount = 0;
            foreach (var _ in _harmony.GetPatchedMethods())
                patchedCount++;

            Log.LogInfo($"{PluginName} {PluginVersion} loaded (ScaleFactor={ScaleFactor.Value:F2}, PatchedMethods={patchedCount}).");
        }

        private void OnDestroy()
        {
            Log?.LogDebug($"{PluginName} MonoBehaviour was destroyed; keeping Harmony patches active.");
        }

        private static readonly MethodInfo ResolvePlayerSkillBannerPrefabMethod =
            AccessTools.Method(typeof(Plugin), nameof(ResolvePlayerSkillBannerPrefab));

        private void PatchSkillCalloutBanner()
        {
            Type uiFactoryType = AccessTools.TypeByName("SGame.UIFactory");
            Type stateObjectType = AccessTools.TypeByName("SGame.SGameCore.StateObject");
            Type dzSkillType = AccessTools.TypeByName("SGame.DZSkill");

            if (uiFactoryType == null || stateObjectType == null || dzSkillType == null)
            {
                Log.LogDebug("SGame skill banner types not found; skipping ShowDZTextEffect patch.");
                return;
            }

            MethodInfo showDzMethod = AccessTools.Method(uiFactoryType, "ShowDZTextEffect", new[] { stateObjectType, dzSkillType });
            if (showDzMethod == null)
            {
                Log.LogDebug("SGame.UIFactory.ShowDZTextEffect not found; skipping patch.");
                return;
            }

            try
            {
                _harmony.Patch(showDzMethod, transpiler: new HarmonyMethod(typeof(Plugin), nameof(TranspileShowDZTextEffect)));
            }
            catch (Exception ex)
            {
                Log.LogWarning($"Failed to patch SGame.UIFactory.ShowDZTextEffect; skipping skill banner fix: {ex.Message}");
            }
        }

        public static string ResolvePlayerSkillBannerPrefab()
        {
            return (Enabled != null && Enabled.Value && FixSplitSkillBanner != null && FixSplitSkillBanner.Value)
                ? "AIDZTextEffectUI"
                : "DZTextEffectUI";
        }

        internal static bool ShouldUseInstantDialogueText()
        {
            return Enabled != null && Enabled.Value && InstantDialogueText != null && InstantDialogueText.Value;
        }

        private static IEnumerable<CodeInstruction> TranspileShowDZTextEffect(IEnumerable<CodeInstruction> instructions)
        {
            bool replaced = false;
            foreach (var instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Ldstr && instruction.operand is string s && s == "DZTextEffectUI")
                {
                    // Mutate in place to preserve branch labels attached by the ternary expression.
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = ResolvePlayerSkillBannerPrefabMethod;
                    replaced = true;
                }

                yield return instruction;
            }

            if (!replaced)
            {
                Log?.LogWarning("ShowDZTextEffect transpiler found 0 \"DZTextEffectUI\" occurrences; player skill callout banner fix was not applied.");
            }
        }

        internal static void ReloadAndReapply()
        {
            _config?.Reload();
            int count = ReapplyAllActiveTexts();
            Log?.LogInfo($"Reloaded config (Enabled={Enabled.Value}, Scale={ScaleFactor.Value:F2}, BestFit={EnableBoundedBestFit.Value}, InstantDialogue={InstantDialogueText.Value}); updated {count} Text components.");
        }

        internal static void ApplyScaling(Text t)
        {
            if (t == null)
                return;

            var state = States.GetValue(t, static txt => new FontState(txt));

            // If game code (e.g. TalkTextDialogUI or StudentHeadInfoUI) explicitly updated fontSize,
            // capture the new unscaled baseline instead of double-scaling or fighting it.
            if (t.fontSize != state.LastAppliedFontSize)
            {
                state.OriginalFontSize = t.fontSize;
            }

            if (Enabled.Value && HasVisibleLatinLetter(t.text))
            {
                int scaled = Mathf.Max(MinFontSize.Value, Mathf.RoundToInt(state.OriginalFontSize * ScaleFactor.Value));
                t.fontSize = scaled;

                if (EnableBoundedBestFit.Value || state.OriginalBestFit)
                {
                    t.resizeTextForBestFit = true;
                    t.resizeTextMinSize = Mathf.Min(MinFontSize.Value, scaled);
                    t.resizeTextMaxSize = scaled;
                }
                else
                {
                    t.resizeTextForBestFit = state.OriginalBestFit;
                    t.resizeTextMinSize = state.OriginalMinSize;
                    t.resizeTextMaxSize = state.OriginalMaxSize;
                }

                state.LastAppliedFontSize = t.fontSize;

                if (state.IsTextPic && t is TextPic tp)
                {
                    if (ScaleTextPicIcons.Value && state.OriginalFontSize > 0)
                    {
                        float ratio = (float)scaled / state.OriginalFontSize;
                        if (state.OriginalImageSize != Vector2.zero)
                            tp.imageSize = state.OriginalImageSize * ratio;
                        tp.imageOffset = state.OriginalImageOffset * ratio;
                    }
                    else
                    {
                        tp.imageSize = state.OriginalImageSize;
                        tp.imageOffset = state.OriginalImageOffset;
                    }

                    tp.SetVerticesDirty();
                }
            }
            else
            {
                t.fontSize = state.OriginalFontSize;
                t.resizeTextForBestFit = state.OriginalBestFit;
                t.resizeTextMinSize = state.OriginalMinSize;
                t.resizeTextMaxSize = state.OriginalMaxSize;
                state.LastAppliedFontSize = t.fontSize;

                if (state.IsTextPic && t is TextPic tp)
                {
                    tp.imageSize = state.OriginalImageSize;
                    tp.imageOffset = state.OriginalImageOffset;
                    tp.SetVerticesDirty();
                }
            }
        }

        internal static string GetCompensatedIndentText(Text t, string text)
        {
            if (t == null || !States.TryGetValue(t, out var state))
                return null;

            int currentSize = t.fontSize;
            if (currentSize <= 0 || state.OriginalFontSize <= currentSize)
                return null;

            // Cache per-component indent expansion to avoid allocating on every OnPopulateMesh redraw.
            if (state.CachedIndentFontSize == currentSize && ReferenceEquals(state.CachedIndentSource, text))
                return state.CachedIndentResult;

            int leadCount = 0;
            while (leadCount < text.Length && text[leadCount] == '\u3000')
                leadCount++;

            if (leadCount == 0)
                return null;

            float exactTarget = leadCount * ((float)state.OriginalFontSize / currentSize);
            int targetFull = Mathf.FloorToInt(exactTarget);
            float frac = exactTarget - targetFull;
            bool addHalfSpace = false;

            if (frac >= 0.75f)
                targetFull++;
            else if (frac >= 0.25f)
                addHalfSpace = true;

            string result = null;
            if (targetFull > leadCount || addHalfSpace)
            {
                string prefix = new string('\u3000', targetFull) + (addHalfSpace ? " " : string.Empty);
                result = prefix + text.Substring(leadCount);
            }

            state.CachedIndentFontSize = currentSize;
            state.CachedIndentSource = text;
            state.CachedIndentResult = result;
            return result;
        }

        internal static void ApplyVerticalCenterShift(Text t, VertexHelper toFill)
        {
            float shiftFactor = TabIndentVerticalShift.Value;
            if (shiftFactor <= 0f || t == null || toFill == null)
                return;

            // Only offset top-aligned text; Middle* rows are already vertically centred by Unity.
            TextAnchor anchor = t.alignment;
            if (anchor != TextAnchor.UpperLeft && anchor != TextAnchor.UpperCenter && anchor != TextAnchor.UpperRight)
                return;

            if (!States.TryGetValue(t, out var state))
                return;

            int effectiveSize = (t.resizeTextForBestFit && t.cachedTextGenerator != null && t.cachedTextGenerator.fontSizeUsedForBestFit > 0)
                ? t.cachedTextGenerator.fontSizeUsedForBestFit
                : t.fontSize;

            int deltaPx = state.OriginalFontSize - effectiveSize;
            if (deltaPx <= 0)
                return;

            // VertexHelper coordinates are already in local RectTransform units (matching fontSize).
            float yShift = deltaPx * shiftFactor;
            int vertCount = toFill.currentVertCount;
            UIVertex v = default;

            for (int i = 0; i < vertCount; i++)
            {
                toFill.PopulateUIVertex(ref v, i);
                v.position.y -= yShift;
                toFill.SetUIVertex(v, i);
            }
        }

        private static int ReapplyAllActiveTexts()
        {
            int updated = 0;
            int latinMatched = 0;
            string sample = null;
            string textPicSample = null;
            foreach (var t in Resources.FindObjectsOfTypeAll<Text>())
            {
                if (t == null || !t.gameObject.scene.IsValid())
                    continue;

                ApplyScaling(t);
                t.SetVerticesDirty();
                updated++;

                if (HasVisibleLatinLetter(t.text))
                {
                    latinMatched++;
                    if (sample == null && t.isActiveAndEnabled)
                    {
                        var st = States.GetValue(t, static txt => new FontState(txt));
                        string snippet = t.text.Length > 24 ? t.text.Substring(0, 24) : t.text;
                        sample = $"{t.name} ({t.GetType().Name}) {st.OriginalFontSize}->{t.fontSize} bestFit={t.resizeTextForBestFit} max={t.resizeTextMaxSize} '{snippet}'";
                    }

                    if (textPicSample == null && t.isActiveAndEnabled && t is TextPic tp)
                    {
                        var st = States.GetValue(t, static txt => new FontState(txt));
                        textPicSample = $"{tp.name} font={st.OriginalFontSize}->{tp.fontSize} imgSize={st.OriginalImageSize}->{tp.imageSize} imgOff={st.OriginalImageOffset}->{tp.imageOffset} imgScale={tp.ImageScalingFactor:F2}";
                    }
                }
            }

            Log.LogInfo($"Active scan: total={updated}, latin={latinMatched}, sample=[{sample ?? "none"}], textPic=[{textPicSample ?? "none"}]");
            return updated;
        }

        // Zero-allocation check that ignores Unity rich-text tags such as <color=#ffee6f>4</color>.
        private static bool HasVisibleLatinLetter(string s)
        {
            if (string.IsNullOrEmpty(s))
                return false;

            bool inTag = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '<')
                {
                    inTag = true;
                    continue;
                }

                if (c == '>')
                {
                    inTag = false;
                    continue;
                }

                if (!inTag && ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z')))
                    return true;
            }

            return false;
        }

        private sealed class FontState
        {
            public int OriginalFontSize;
            public int LastAppliedFontSize;
            public readonly bool OriginalBestFit;
            public readonly int OriginalMinSize;
            public readonly int OriginalMaxSize;
            public readonly bool IsTextPic;
            public readonly Vector2 OriginalImageSize;
            public readonly Vector2 OriginalImageOffset;
            public int CachedIndentFontSize;
            public string CachedIndentSource;
            public string CachedIndentResult;

            public FontState(Text t)
            {
                OriginalFontSize = t.fontSize;
                LastAppliedFontSize = t.fontSize;
                OriginalBestFit = t.resizeTextForBestFit;
                OriginalMinSize = t.resizeTextMinSize;
                OriginalMaxSize = t.resizeTextMaxSize;

                if (t is TextPic tp)
                {
                    IsTextPic = true;
                    OriginalImageSize = tp.imageSize;
                    OriginalImageOffset = tp.imageOffset;
                }
            }
        }
    }

    internal sealed class HotkeyRunner : MonoBehaviour
    {
        private void Update()
        {
            if (Plugin.ReloadHotkey.Value.IsDown())
            {
                Plugin.ReloadAndReapply();
            }
        }
    }

    [HarmonyPatch]
    internal static class TextPatches
    {
        [HarmonyPatch(typeof(Text), nameof(Text.text), MethodType.Setter)]
        [HarmonyPostfix]
        private static void OnSetText(Text __instance)
        {
            Plugin.ApplyScaling(__instance);
        }

        [HarmonyPatch(typeof(Text), "OnEnable")]
        [HarmonyPostfix]
        private static void OnEnable(Text __instance)
        {
            Plugin.ApplyScaling(__instance);
        }

        [HarmonyPatch(typeof(Text), "OnPopulateMesh", typeof(VertexHelper))]
        [HarmonyPrefix]
        private static void OnPopulateMeshPrefix(Text __instance, ref string ___m_Text, out string __state)
        {
            __state = null;

            if (!Plugin.Enabled.Value || !Plugin.CompensateTabIndent.Value || string.IsNullOrEmpty(___m_Text) || ___m_Text[0] != '\u3000')
                return;

            // Never alter character offsets before TextPic's inline <quad> vertex indices.
            if (___m_Text.IndexOf("<quad ", StringComparison.Ordinal) >= 0)
                return;

            string padded = Plugin.GetCompensatedIndentText(__instance, ___m_Text);
            if (padded != null)
            {
                __state = ___m_Text;
                ___m_Text = padded;
            }
        }

        [HarmonyPatch(typeof(Text), "OnPopulateMesh", typeof(VertexHelper))]
        [HarmonyPostfix]
        private static void OnPopulateMeshPostfix(Text __instance, VertexHelper __0, ref string ___m_Text, string __state)
        {
            if (__state != null)
            {
                ___m_Text = __state;
                Plugin.ApplyVerticalCenterShift(__instance, __0);
            }
        }
    }
}
