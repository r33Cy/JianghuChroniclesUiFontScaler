using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace JianghuChroniclesUiFontScaler
{
    /// <summary>
    /// Suppresses the game's overlapping English RectTransform overrides on Disciple Cards
    /// (<c>SGame.StudentDetailCellItemUI</c>) and Disciple Details (<c>SGame.StudentBaseInfoUI</c>)
    /// when <see cref="Plugin.FixVanillaEnglishLayout"/> is enabled, and applies idempotent
    /// left-edge-preserving label/value spacing while supporting live F8 toggle.
    /// </summary>
    internal static class VanillaLayoutPatches
    {
        private sealed class SavedRect
        {
            public readonly Vector2 AnchoredPosition;
            public readonly Vector2 SizeDelta;
            public readonly TextAnchor? LabelAlignment;
            public readonly TextAnchor ValueAlignment;
            public bool IsPolished;

            public SavedRect(RectTransform rt, Text labelText, Text valueText)
            {
                AnchoredPosition = rt.anchoredPosition;
                SizeDelta = rt.sizeDelta;
                LabelAlignment = labelText != null ? labelText.alignment : null;
                ValueAlignment = valueText != null ? valueText.alignment : TextAnchor.MiddleLeft;
            }
        }

        private static readonly ConditionalWeakTable<RectTransform, SavedRect> SavedRects = new();

        private static readonly MethodInfo ShouldUseVanillaEnglishLayoutMethod =
            AccessTools.Method(typeof(VanillaLayoutPatches), nameof(ShouldUseVanillaEnglishLayout));

        private static MethodInfo _isTranslatingGetter;
        private static Func<bool> _getIsTranslating;

        private static Type _studentDetailCellItemType;
        private static MethodInfo _applyFieldLayoutMethod;
        private static FieldInfo _cellAppliedLanguageField;
        private static FieldInfo _cellSexTextField;
        private static FieldInfo _cellAgeTextField;
        private static FieldInfo _cellGoodEvilTextField;
        private static FieldInfo _cellDiweiTextField;
        private static FieldInfo _cellSchoolTextField;

        private static Type _studentBaseInfoType;
        private static MethodInfo _applyEnglishLayoutMethod;
        private static FieldInfo _baseAppliedLanguageField;
        private static FieldInfo _baseSexTextField;
        private static FieldInfo _baseAgeTextField;
        private static FieldInfo _baseEvilNumTextField;
        private static FieldInfo _baseLoyTextField;
        private static FieldInfo _baseSchoolNameTextField;
        private static FieldInfo _baseLevelNameTextField;

        /// <summary>
        /// Resolves SGame layout types and applies Harmony transpilers and postfixes.
        /// </summary>
        internal static void Apply(Harmony harmony)
        {
            if (harmony == null)
                return;

            Type gameLocalizationType = AccessTools.TypeByName("SGame.GameLocalization");
            _isTranslatingGetter = gameLocalizationType != null
                ? AccessTools.PropertyGetter(gameLocalizationType, "IsTranslating")
                : null;

            if (_isTranslatingGetter == null)
            {
                Plugin.Log?.LogDebug("SGame.GameLocalization.IsTranslating not found; skipping vanilla layout patches.");
                return;
            }

            try
            {
                _getIsTranslating = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), _isTranslatingGetter);
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"Failed to bind SGame.GameLocalization.IsTranslating delegate: {ex.Message}");
                return;
            }

            _studentDetailCellItemType = AccessTools.TypeByName("SGame.StudentDetailCellItemUI");
            if (_studentDetailCellItemType != null)
            {
                _applyFieldLayoutMethod = AccessTools.Method(_studentDetailCellItemType, "ApplyFieldLayout", Type.EmptyTypes);
                _cellAppliedLanguageField = AccessTools.Field(_studentDetailCellItemType, "_appliedLanguage");
                _cellSexTextField = AccessTools.Field(_studentDetailCellItemType, "sexText");
                _cellAgeTextField = AccessTools.Field(_studentDetailCellItemType, "ageText");
                _cellGoodEvilTextField = AccessTools.Field(_studentDetailCellItemType, "goodEvilText");
                _cellDiweiTextField = AccessTools.Field(_studentDetailCellItemType, "diweiText");
                _cellSchoolTextField = AccessTools.Field(_studentDetailCellItemType, "schoolText");
            }

            _studentBaseInfoType = AccessTools.TypeByName("SGame.StudentBaseInfoUI");
            if (_studentBaseInfoType != null)
            {
                _applyEnglishLayoutMethod = AccessTools.Method(_studentBaseInfoType, "ApplyEnglishLayout", Type.EmptyTypes);
                _baseAppliedLanguageField = AccessTools.Field(_studentBaseInfoType, "_appliedLanguage");
                _baseSexTextField = AccessTools.Field(_studentBaseInfoType, "sexText");
                _baseAgeTextField = AccessTools.Field(_studentBaseInfoType, "ageText");
                _baseEvilNumTextField = AccessTools.Field(_studentBaseInfoType, "evilNumText");
                _baseLoyTextField = AccessTools.Field(_studentBaseInfoType, "loyText");
                _baseSchoolNameTextField = AccessTools.Field(_studentBaseInfoType, "schoolNameText");
                _baseLevelNameTextField = AccessTools.Field(_studentBaseInfoType, "levelNameText");
            }

            TryPatch(
                harmony,
                _applyFieldLayoutMethod,
                nameof(StudentDetailCellItemPrefix),
                nameof(StudentDetailCellItemPostfix),
                "SGame.StudentDetailCellItemUI.ApplyFieldLayout");

            TryPatch(
                harmony,
                _applyEnglishLayoutMethod,
                nameof(StudentBaseInfoPrefix),
                nameof(StudentBaseInfoPostfix),
                "SGame.StudentBaseInfoUI.ApplyEnglishLayout");
        }

        private static void TryPatch(Harmony harmony, MethodInfo target, string prefixMethodName, string postfixMethodName, string label)
        {
            if (target == null)
            {
                Plugin.Log?.LogDebug($"{label} not found; skipping patch.");
                return;
            }

            try
            {
                harmony.Patch(
                    target,
                    prefix: new HarmonyMethod(typeof(VanillaLayoutPatches), prefixMethodName),
                    postfix: new HarmonyMethod(typeof(VanillaLayoutPatches), postfixMethodName),
                    transpiler: new HarmonyMethod(typeof(VanillaLayoutPatches), nameof(TranspileIsTranslating)));
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"Failed to patch {label}; skipping vanilla layout fix: {ex.Message}");
            }
        }

        public static bool ShouldUseVanillaEnglishLayout()
        {
            return _getIsTranslating != null && _getIsTranslating() && !Plugin.ShouldFixVanillaEnglishLayout();
        }

        private static IEnumerable<CodeInstruction> TranspileIsTranslating(IEnumerable<CodeInstruction> instructions)
        {
            int replaced = 0;
            foreach (var instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Call && instruction.operand is MethodInfo mi && mi == _isTranslatingGetter)
                {
                    // Mutate in place to preserve any branch labels attached to the instruction.
                    instruction.operand = ShouldUseVanillaEnglishLayoutMethod;
                    replaced++;
                }

                yield return instruction;
            }

            if (replaced == 0)
            {
                Plugin.Log?.LogWarning("VanillaLayoutPatches transpiler found 0 GameLocalization.IsTranslating calls.");
            }
        }

        private static bool ShouldApplyPolish()
        {
            return _getIsTranslating != null && _getIsTranslating() && Plugin.ShouldFixVanillaEnglishLayout();
        }

        private static void StudentDetailCellItemPrefix(object __instance)
        {
            if (__instance == null)
                return;

            bool applyPolish = ShouldApplyPolish();
            CaptureAndRestoreBeforeLayout(_cellSexTextField?.GetValue(__instance) as Text, applyPolish);
            CaptureAndRestoreBeforeLayout(_cellAgeTextField?.GetValue(__instance) as Text, applyPolish);
            CaptureAndRestoreBeforeLayout(_cellGoodEvilTextField?.GetValue(__instance) as Text, applyPolish);
            CaptureAndRestoreBeforeLayout(_cellDiweiTextField?.GetValue(__instance) as Text, applyPolish);
            CaptureAndRestoreBeforeLayout(_cellSchoolTextField?.GetValue(__instance) as Text, applyPolish);
        }

        private static void StudentDetailCellItemPostfix(object __instance)
        {
            if (__instance == null || !ShouldApplyPolish())
                return;

            Text sexText = _cellSexTextField?.GetValue(__instance) as Text;
            Text ageText = _cellAgeTextField?.GetValue(__instance) as Text;
            Text goodEvilText = _cellGoodEvilTextField?.GetValue(__instance) as Text;
            Text diweiText = _cellDiweiTextField?.GetValue(__instance) as Text;
            Text schoolText = _cellSchoolTextField?.GetValue(__instance) as Text;

            PositionValueBesideLabel(sexText, labelShiftX: 0f, gap: 3f, maxTotalWidth: 82f, minValueWidth: 42f, scaleNumericValue: false, minBestFitSize: 0);
            PositionValueBesideLabel(goodEvilText, labelShiftX: 0f, gap: 3f, maxTotalWidth: 82f, minValueWidth: 24f, scaleNumericValue: true, minBestFitSize: 0);
            PositionValueBesideLabel(diweiText, labelShiftX: 8f, gap: 3f, maxTotalWidth: 96f, minValueWidth: 56f, scaleNumericValue: false, minBestFitSize: 7);
            PositionValueBesideLabel(ageText, labelShiftX: 8f, gap: 3f, maxTotalWidth: 108f, minValueWidth: 64f, scaleNumericValue: false, minBestFitSize: 0);
            PositionValueBesideLabel(schoolText, labelShiftX: 0f, gap: 4f, maxTotalWidth: 180f, minValueWidth: 120f, scaleNumericValue: false, minBestFitSize: 0);
        }

        private static void StudentBaseInfoPrefix(object __instance)
        {
            if (__instance == null)
                return;

            bool applyPolish = ShouldApplyPolish();
            CaptureAndRestoreBeforeLayout(_baseSexTextField?.GetValue(__instance) as Text, applyPolish);
            CaptureAndRestoreBeforeLayout(_baseAgeTextField?.GetValue(__instance) as Text, applyPolish);
            CaptureAndRestoreBeforeLayout(_baseEvilNumTextField?.GetValue(__instance) as Text, applyPolish);
            CaptureAndRestoreBeforeLayout(_baseLoyTextField?.GetValue(__instance) as Text, applyPolish);
            CaptureAndRestoreBeforeLayout(_baseSchoolNameTextField?.GetValue(__instance) as Text, applyPolish);
            CaptureAndRestoreBeforeLayout(_baseLevelNameTextField?.GetValue(__instance) as Text, applyPolish);
        }

        private static void StudentBaseInfoPostfix(object __instance)
        {
            if (__instance == null || !ShouldApplyPolish())
                return;

            Text sexText = _baseSexTextField?.GetValue(__instance) as Text;
            Text ageText = _baseAgeTextField?.GetValue(__instance) as Text;
            Text evilNumText = _baseEvilNumTextField?.GetValue(__instance) as Text;
            Text loyText = _baseLoyTextField?.GetValue(__instance) as Text;
            Text schoolNameText = _baseSchoolNameTextField?.GetValue(__instance) as Text;
            Text levelNameText = _baseLevelNameTextField?.GetValue(__instance) as Text;

            PositionValueBesideLabel(sexText, labelShiftX: 0f, gap: 4f, maxTotalWidth: 118f, minValueWidth: 48f, scaleNumericValue: false, minBestFitSize: 0);
            PositionValueBesideLabel(ageText, labelShiftX: 0f, gap: 4f, maxTotalWidth: 118f, minValueWidth: 72f, scaleNumericValue: false, minBestFitSize: 0);
            PositionValueBesideLabel(evilNumText, labelShiftX: 0f, gap: 4f, maxTotalWidth: 118f, minValueWidth: 32f, scaleNumericValue: true, minBestFitSize: 0);
            PositionValueBesideLabel(loyText, labelShiftX: 0f, gap: 4f, maxTotalWidth: 118f, minValueWidth: 36f, scaleNumericValue: true, minBestFitSize: 0);
            PositionValueBesideLabel(schoolNameText, labelShiftX: 0f, gap: 4f, maxTotalWidth: 118f, minValueWidth: 80f, scaleNumericValue: false, minBestFitSize: 8);
            PositionValueBesideLabel(levelNameText, labelShiftX: 0f, gap: 4f, maxTotalWidth: 118f, minValueWidth: 80f, scaleNumericValue: false, minBestFitSize: 8);
        }

        private static void CaptureAndRestoreBeforeLayout(Text valueText, bool applyPolish)
        {
            if (valueText == null)
                return;

            SavedRect origVal = GetOrSaveRect(valueText.rectTransform, null, valueText);
            if (valueText.rectTransform.parent is RectTransform labelRect)
                GetOrSaveRect(labelRect, labelRect.GetComponent<Text>(), null);

            if (!applyPolish && origVal.IsPolished)
                RestoreField(valueText);
        }

        private static void PositionValueBesideLabel(
            Text valueText,
            float labelShiftX,
            float gap,
            float maxTotalWidth,
            float minValueWidth,
            bool scaleNumericValue,
            int minBestFitSize)
        {
            if (valueText == null)
                return;

            RectTransform valRect = valueText.rectTransform;
            RectTransform labelRect = valRect.parent as RectTransform;
            SavedRect origVal = GetOrSaveRect(valRect, null, valueText);

            if (labelRect != null)
            {
                Text labelText = labelRect.GetComponent<Text>();
                SavedRect origLabel = GetOrSaveRect(labelRect, labelText, null);

                float labelWidth = 0f;
                if (labelText != null)
                {
                    Plugin.ApplyScaling(labelText);
                    labelText.alignment = TextAnchor.MiddleLeft;
                    labelWidth = Mathf.Ceil(labelText.preferredWidth);
                }

                float targetLabelWidth = Mathf.Max(origLabel.SizeDelta.x, labelWidth + 2f);
                float origLabelLeft = origLabel.AnchoredPosition.x - origLabel.SizeDelta.x * labelRect.pivot.x;
                float targetLabelLeft = origLabelLeft + labelShiftX;

                labelRect.sizeDelta = new Vector2(targetLabelWidth, origLabel.SizeDelta.y);
                labelRect.anchoredPosition = new Vector2(targetLabelLeft + targetLabelWidth * labelRect.pivot.x, origLabel.AnchoredPosition.y);

                float targetValWidth = maxTotalWidth > 0f
                    ? Mathf.Max(minValueWidth, maxTotalWidth - labelWidth - gap)
                    : Mathf.Max(origVal.SizeDelta.x, minValueWidth);

                float labelLeftInLabel = -targetLabelWidth * labelRect.pivot.x;
                float desiredValLeftInLabel = labelLeftInLabel + labelWidth + gap;
                float anchorX = (valRect.anchorMin.x - labelRect.pivot.x) * targetLabelWidth;
                float newValAnchoredX = desiredValLeftInLabel - anchorX + targetValWidth * valRect.pivot.x;

                valRect.sizeDelta = new Vector2(targetValWidth, origVal.SizeDelta.y);
                valRect.anchoredPosition = new Vector2(newValAnchoredX, origVal.AnchoredPosition.y);
            }

            valueText.alignment = TextAnchor.MiddleLeft;
            origVal.IsPolished = true;
            Plugin.SetMinFontSizeOverride(valueText, minBestFitSize);
            Plugin.SetForceScale(valueText, scaleNumericValue);
            Plugin.ApplyScaling(valueText);
        }

        private static SavedRect GetOrSaveRect(RectTransform rt, Text labelText, Text valueText)
        {
            return SavedRects.GetValue(rt, _ => new SavedRect(rt, labelText, valueText));
        }

        private static void RestoreField(Text valueText)
        {
            if (valueText == null)
                return;

            Plugin.SetMinFontSizeOverride(valueText, 0);
            Plugin.SetForceScale(valueText, false);

            if (SavedRects.TryGetValue(valueText.rectTransform, out SavedRect origVal))
            {
                valueText.rectTransform.anchoredPosition = origVal.AnchoredPosition;
                valueText.rectTransform.sizeDelta = origVal.SizeDelta;
                valueText.alignment = origVal.ValueAlignment;
                origVal.IsPolished = false;
            }

            if (valueText.rectTransform.parent is RectTransform labelRect &&
                SavedRects.TryGetValue(labelRect, out SavedRect origLabel))
            {
                labelRect.anchoredPosition = origLabel.AnchoredPosition;
                labelRect.sizeDelta = origLabel.SizeDelta;
                if (origLabel.LabelAlignment.HasValue)
                {
                    Text labelText = labelRect.GetComponent<Text>();
                    if (labelText != null)
                        labelText.alignment = origLabel.LabelAlignment.Value;
                }
            }
        }

        /// <summary>
        /// Re-invokes layout methods on active instances so toggling FixVanillaEnglishLayout via F8 takes effect immediately.
        /// </summary>
        internal static void ReapplyAll()
        {
            ReapplyForType(_studentDetailCellItemType, _applyFieldLayoutMethod, _cellAppliedLanguageField);
            ReapplyForType(_studentBaseInfoType, _applyEnglishLayoutMethod, _baseAppliedLanguageField);
        }

        private static void ReapplyForType(Type componentType, MethodInfo method, FieldInfo appliedLanguageField)
        {
            if (componentType == null || method == null)
                return;

            foreach (UnityEngine.Object obj in Resources.FindObjectsOfTypeAll(componentType))
            {
                if (obj is not Component c || c == null || !c.gameObject.scene.IsValid())
                    continue;

                try
                {
                    appliedLanguageField?.SetValue(c, -1);
                    method.Invoke(c, null);
                }
                catch (Exception ex)
                {
                    Plugin.Log?.LogDebug($"Failed to reapply {componentType.Name}.{method.Name} on {c.name}: {ex.Message}");
                }
            }
        }
    }
}
