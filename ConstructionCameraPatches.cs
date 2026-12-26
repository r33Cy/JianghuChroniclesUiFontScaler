using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace JianghuChroniclesUiFontScaler
{
    /// <summary>
    /// Prevents construction mode from shrinking vertical camera FOV below 10 degrees on
    /// ultrawide (&gt;16:9) monitors when <see cref="Plugin.FixUltrawideConstructionCamera"/> is enabled.
    /// </summary>
    internal static class ConstructionCameraPatches
    {
        private static MethodInfo _isInFacilityPlacingMethod;
        private static PropertyInfo _gameManagerInstanceProp;
        private static FieldInfo _gameManagerInstanceField;
        private static FieldInfo _cameraManagerField;
        private static FieldInfo _renderOnTopCameraField;

        /// <summary>
        /// Resolves SGame camera types and patches <c>SGame.FacilityMap.SwitchBuildingMode</c>.
        /// </summary>
        internal static void Apply(Harmony harmony)
        {
            if (harmony == null)
                return;

            Type facilityMapType = AccessTools.TypeByName("SGame.FacilityMap");
            MethodInfo switchBuildingMode = facilityMapType != null
                ? AccessTools.Method(facilityMapType, "SwitchBuildingMode", Type.EmptyTypes)
                : null;

            if (switchBuildingMode == null)
            {
                Plugin.Log?.LogDebug("SGame.FacilityMap.SwitchBuildingMode not found; skipping construction camera patch.");
                return;
            }

            Type dataManagerType = AccessTools.TypeByName("SGame.DataManager");
            _isInFacilityPlacingMethod = dataManagerType != null
                ? AccessTools.Method(dataManagerType, "IsInFacilityPlacing", Type.EmptyTypes)
                : null;

            Type gameManagerType = AccessTools.TypeByName("SGame.SGameCore.GameManager");
            if (gameManagerType != null)
            {
                _gameManagerInstanceProp = AccessTools.Property(gameManagerType, "Instance");
                _gameManagerInstanceField = AccessTools.Field(gameManagerType, "Instance");
                _cameraManagerField = AccessTools.Field(gameManagerType, "cameraManager");
            }

            Type cameraManagerType = AccessTools.TypeByName("SGame.SGameCore.CameraManager");
            _renderOnTopCameraField = cameraManagerType != null
                ? AccessTools.Field(cameraManagerType, "renderOnTopCamera")
                : null;

            try
            {
                harmony.Patch(
                    switchBuildingMode,
                    postfix: new HarmonyMethod(typeof(ConstructionCameraPatches), nameof(SwitchBuildingModePostfix)));
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"Failed to patch SGame.FacilityMap.SwitchBuildingMode; skipping ultrawide camera fix: {ex.Message}");
            }
        }

        /// <summary>
        /// Reapplies or restores construction camera FOV so toggling the config via F8 takes effect immediately.
        /// </summary>
        internal static void Reapply()
        {
            ApplyConstructionCameraFov(onlyWhenEntering: false);
        }

        private static void SwitchBuildingModePostfix()
        {
            ApplyConstructionCameraFov(onlyWhenEntering: true);
        }

        private static void ApplyConstructionCameraFov(bool onlyWhenEntering)
        {
            if (onlyWhenEntering && !Plugin.ShouldFixUltrawideConstructionCamera())
                return;

            float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 1.7777778f;
            if (aspect <= 16f / 9f + 0.001f)
                return;

            if (!onlyWhenEntering)
            {
                if (_isInFacilityPlacingMethod == null)
                    return;

                try
                {
                    if (!(bool)_isInFacilityPlacingMethod.Invoke(null, null))
                        return;
                }
                catch
                {
                    return;
                }
            }

            Camera mainCam = Camera.main;
            if (mainCam == null)
                return;

            if (onlyWhenEntering && mainCam.fieldOfView >= 10f)
                return;

            float targetFov = Plugin.ShouldFixUltrawideConstructionCamera()
                ? 10f
                : 2f * Mathf.Atan(Mathf.Tan(10f * Mathf.Deg2Rad / 2f) * ((16f / 9f) / aspect)) * Mathf.Rad2Deg;

            mainCam.fieldOfView = targetFov;

            Camera renderOnTopCam = GetRenderOnTopCamera();
            if (renderOnTopCam != null)
                renderOnTopCam.fieldOfView = targetFov;
        }

        private static Camera GetRenderOnTopCamera()
        {
            if (_cameraManagerField == null || _renderOnTopCameraField == null)
                return null;

            try
            {
                object gm = _gameManagerInstanceProp != null
                    ? _gameManagerInstanceProp.GetValue(null)
                    : _gameManagerInstanceField?.GetValue(null);

                if (gm == null)
                    return null;

                object cm = _cameraManagerField.GetValue(gm);
                if (cm == null)
                    return null;

                return _renderOnTopCameraField.GetValue(cm) as Camera;
            }
            catch
            {
                return null;
            }
        }
    }
}
