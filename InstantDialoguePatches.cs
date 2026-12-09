using System;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace JianghuChroniclesUiFontScaler
{
    /// <summary>
    /// Replaces character-by-character dialogue typewriter animations in NPC interaction UIs
    /// with immediate full-page text rendering while deferring section completion by one frame
    /// so same-frame UISubmit listeners do not immediately skip the newly displayed page.
    /// </summary>
    internal static class InstantDialoguePatches
    {
        private sealed class PendingFinish
        {
            public Coroutine Coroutine;
        }

        private sealed class DialogMembers
        {
            public FieldInfo SectionList;
            public FieldInfo CurrentSection;
            public FieldInfo Sentence;
            public FieldInfo SmallType;
            public FieldInfo ContentText;
            public FieldInfo SmallContentText;
            public FieldInfo IsShow;
            public MethodInfo NextSection;
        }

        private static readonly ConditionalWeakTable<MonoBehaviour, PendingFinish> PendingFinishes = new();

        private static FieldInfo _textSectionStrField;

        private static DialogMembers _taskMembers;
        private static FieldInfo _taskBigGroupField;
        private static FieldInfo _taskSmallGroupField;

        private static DialogMembers _oaMembers;
        private static FieldInfo _oaLocalGroupRectField;
        private static FieldInfo _oaLocalXFactorField;
        private static FieldInfo _oaDialogHeightField;

        private static DialogMembers _talkTextMembers;
        private static FieldInfo _talkTextLocalGroupRectField;
        private static FieldInfo _talkTextArrowRectField;

        /// <summary>
        /// Resolves reflection handles for SGame dialogue UIs and applies Harmony prefixes.
        /// </summary>
        internal static void Apply(Harmony harmony)
        {
            if (harmony == null)
                return;

            Type textSectionType = AccessTools.TypeByName("SGame.TextSection");
            _textSectionStrField = textSectionType != null ? AccessTools.Field(textSectionType, "str") : null;
            if (_textSectionStrField == null)
            {
                Plugin.Log?.LogDebug("SGame.TextSection.str not found; skipping instant dialogue patches.");
                return;
            }

            _taskMembers = TryBind(harmony, "SGame.TaskDialogUI", nameof(TaskDialogTextTypewritePrefix), out Type taskType);
            if (_taskMembers != null)
            {
                _taskBigGroupField = AccessTools.Field(taskType, "bigGroup");
                _taskSmallGroupField = AccessTools.Field(taskType, "smallGroup");
            }

            _oaMembers = TryBind(harmony, "SGame.OADialogUI", nameof(OADialogTextTypewritePrefix), out Type oaType);
            if (_oaMembers != null)
            {
                _oaLocalGroupRectField = AccessTools.Field(oaType, "localGroupRect");
                _oaLocalXFactorField = AccessTools.Field(oaType, "localXFactor");
                _oaDialogHeightField = AccessTools.Field(oaType, "dialogHeight");
            }

            _talkTextMembers = TryBind(harmony, "SGame.TalkTextDialogUI", nameof(TalkTextDialogTextTypewritePrefix), out Type talkTextType);
            if (_talkTextMembers != null)
            {
                _talkTextLocalGroupRectField = AccessTools.Field(talkTextType, "localGroupRect");
                _talkTextArrowRectField = AccessTools.Field(talkTextType, "arrowRect");
            }
        }

        private static DialogMembers TryBind(Harmony harmony, string typeName, string prefixMethodName, out Type resolvedType)
        {
            resolvedType = AccessTools.TypeByName(typeName);
            if (resolvedType == null)
            {
                Plugin.Log?.LogDebug($"{typeName} not found; skipping patch.");
                return null;
            }

            var members = new DialogMembers
            {
                SectionList = AccessTools.Field(resolvedType, "sectionList"),
                CurrentSection = AccessTools.Field(resolvedType, "currentSection"),
                Sentence = AccessTools.Field(resolvedType, "sentence"),
                SmallType = AccessTools.Field(resolvedType, "smallType"),
                ContentText = AccessTools.Field(resolvedType, "contentText"),
                SmallContentText = AccessTools.Field(resolvedType, "smallContentText"),
                IsShow = AccessTools.Field(resolvedType, "isShow"),
                NextSection = AccessTools.Method(resolvedType, "NextSection", Type.EmptyTypes)
            };

            MethodInfo target = AccessTools.Method(resolvedType, "TextTypewrite", Type.EmptyTypes);
            if (target == null || members.SectionList == null || members.CurrentSection == null ||
                members.SmallType == null || members.ContentText == null || members.NextSection == null)
            {
                Plugin.Log?.LogWarning($"{typeName} members missing; skipping instant dialogue patch.");
                return null;
            }

            try
            {
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(InstantDialoguePatches), prefixMethodName));
                return members;
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"Failed to patch {typeName}.TextTypewrite: {ex.Message}");
                return null;
            }
        }

        private static bool TaskDialogTextTypewritePrefix(MonoBehaviour __instance)
        {
            if (!TryPreparePage(__instance, _taskMembers, out string raw, out bool smallType))
                return true;

            if (_taskBigGroupField?.GetValue(__instance) is GameObject bigGroup && bigGroup != null)
                bigGroup.SetActive(!smallType);
            if (_taskSmallGroupField?.GetValue(__instance) is GameObject smallGroup && smallGroup != null)
                smallGroup.SetActive(smallType);

            SetTextAndFinish(__instance, _taskMembers, FormatHighlightTags(raw), useSmallTextField: smallType);
            return false;
        }

        private static bool OADialogTextTypewritePrefix(MonoBehaviour __instance)
        {
            if (!TryPreparePage(__instance, _oaMembers, out string raw, out bool smallType))
                return true;

            if (_oaLocalGroupRectField?.GetValue(__instance) is RectTransform localGroupRect && localGroupRect != null)
            {
                float localXFactor = _oaLocalXFactorField != null ? (float)_oaLocalXFactorField.GetValue(__instance) : 0.22f;
                float dialogHeight = _oaDialogHeightField != null ? (float)_oaDialogHeightField.GetValue(__instance) : 85f;
                localGroupRect.anchoredPosition = smallType
                    ? new Vector2(150f, 10f)
                    : new Vector2(localGroupRect.sizeDelta.x * localXFactor, dialogHeight);
            }

            SetTextAndFinish(__instance, _oaMembers, FormatHighlightTags(raw), useSmallTextField: smallType);
            return false;
        }

        private static bool TalkTextDialogTextTypewritePrefix(MonoBehaviour __instance)
        {
            if (!TryPreparePage(__instance, _talkTextMembers, out string raw, out bool smallType))
                return true;

            if (_talkTextLocalGroupRectField?.GetValue(__instance) is RectTransform localGroupRect && localGroupRect != null)
            {
                localGroupRect.anchoredPosition = smallType
                    ? new Vector2(150f, 10f)
                    : new Vector2(localGroupRect.sizeDelta.x * 0.22f, 38f);
            }

            if (_talkTextArrowRectField?.GetValue(__instance) is RectTransform arrowRect && arrowRect != null)
                arrowRect.gameObject.SetActive(false);

            __instance.StopAllCoroutines();
            if (PendingFinishes.TryGetValue(__instance, out PendingFinish existing))
                existing.Coroutine = null;

            SetTextAndFinish(__instance, _talkTextMembers, raw, useSmallTextField: false);
            return false;
        }

        private static bool TryPreparePage(MonoBehaviour instance, DialogMembers members, out string raw, out bool smallType)
        {
            raw = null;
            smallType = false;

            if (!Plugin.ShouldUseInstantDialogueText() || instance == null || members == null)
                return false;

            if (members.SectionList.GetValue(instance) is not IList sectionList)
                return false;

            int currentSection = (int)members.CurrentSection.GetValue(instance);
            if (currentSection < 0 || currentSection >= sectionList.Count)
                return false;

            object section = sectionList[currentSection];
            if (section == null)
                return false;

            raw = (_textSectionStrField.GetValue(section) as string) ?? string.Empty;
            members.Sentence?.SetValue(instance, raw);
            smallType = (bool)members.SmallType.GetValue(instance);
            return true;
        }

        private static void SetTextAndFinish(MonoBehaviour dialog, DialogMembers members, string displayText, bool useSmallTextField)
        {
            FieldInfo textField = useSmallTextField && members.SmallContentText != null
                ? members.SmallContentText
                : members.ContentText;

            if (textField.GetValue(dialog) is Text targetText && targetText != null)
                targetText.text = displayText;

            ScheduleNextSection(dialog, members.IsShow, members.NextSection);
        }

        private static string FormatHighlightTags(string raw)
        {
            return raw.Replace("[", "<color=#ffee6f>").Replace("]", "</color>");
        }

        private static void ScheduleNextSection(MonoBehaviour dialog, FieldInfo isShowField, MethodInfo nextSectionMethod)
        {
            if (dialog == null || nextSectionMethod == null)
                return;

            if (!dialog.isActiveAndEnabled)
            {
                nextSectionMethod.Invoke(dialog, null);
                return;
            }

            PendingFinish state = PendingFinishes.GetValue(dialog, static _ => new PendingFinish());
            if (state.Coroutine != null)
            {
                dialog.StopCoroutine(state.Coroutine);
                state.Coroutine = null;
            }

            state.Coroutine = dialog.StartCoroutine(CompleteNextFrame(dialog, state, isShowField, nextSectionMethod));
        }

        private static IEnumerator CompleteNextFrame(
            MonoBehaviour dialog,
            PendingFinish state,
            FieldInfo isShowField,
            MethodInfo nextSectionMethod)
        {
            yield return null;
            state.Coroutine = null;

            if (dialog == null || !dialog.isActiveAndEnabled)
                yield break;

            if (isShowField != null && !(bool)isShowField.GetValue(dialog))
                yield break;

            nextSectionMethod.Invoke(dialog, null);
        }
    }
}
