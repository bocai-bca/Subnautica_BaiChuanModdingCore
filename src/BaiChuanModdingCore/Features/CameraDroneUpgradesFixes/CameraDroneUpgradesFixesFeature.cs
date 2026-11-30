using System;
using System.Reflection;
using System.Collections;
using HarmonyLib;
using BepInEx.Logging;
using UnityEngine;

namespace BaiChuanModdingCore.Features.CameraDroneUpgradesFixes
{

    internal static class CameraDroneUpgradesFixesFeature
    {
        private static bool _started;

        internal static void Initialize(Harmony harmony, ManualLogSource log,
            MonoBehaviour host)
        {
            if (_started)
            {
                return;
            }
            _started = true;

            if (host == null)
            {
                log?.LogWarning("[CameraDroneUpgradesFixes] host unavailable");
                return;
            }

            host.StartCoroutine(Install(harmony, log));
        }

        private static IEnumerator Install(Harmony harmony, ManualLogSource log)
        {
            for (int attempt = 0; attempt < 120; attempt++)
            {
                if (AccessTools.TypeByName(
                        "CameraDroneUpgrades.DroneScanning.ScanFunctionality") != null)
                {
                    UpgradeScanFix.Install(harmony);
                    log?.LogInfo("[CameraDroneUpgradesFixes] installed");
                    yield break;
                }

                yield return new WaitForSecondsRealtime(0.5f);
            }

            log?.LogWarning("[CameraDroneUpgradesFixes] types not found");
        }
    }
    internal static class UpgradeScanFix
    {
        private const float ScanInterval = 0.1f;

        private static GameObject _lastStart;
        private static GameObject _cachedTarget;
        private static float _nextScan;
        private static bool _didScan;
        private static bool _iconVisible;
        private static Action<float, Color> _iconAction;
        private static FieldInfo _vanillaField;
        private static float _lastAlpha;
        private static Color _lastColor;

        internal static int Calls;
        internal static int Shown;
        internal static int Scans;
        internal static GameObject CachedTarget => _cachedTarget;

        private static bool _installed;

        internal static void Install(Harmony harmony)
        {
            if (_installed)
            {
                return;
            }

            Type scanType = AccessTools.TypeByName(
                "CameraDroneUpgrades.DroneScanning.ScanFunctionality");
            if (scanType == null)
            {
                return;
            }

            MethodInfo update = AccessTools.Method(scanType, "UpdateScanIcon");
            if (update == null)
            {
                return;
            }

            Initialize(scanType);
            harmony.Patch(update,
                prefix: new HarmonyMethod(
                    typeof(UpgradeScanFix).GetMethod(
                        nameof(UpdateScanIconPrefix),
                        BindingFlags.Static | BindingFlags.NonPublic)),
                postfix: new HarmonyMethod(
                    typeof(UpgradeScanFix).GetMethod(
                        nameof(UpdateScanIconPostfix),
                        BindingFlags.Static | BindingFlags.NonPublic)));
            _installed = true;
        }
        internal static void Initialize(Type scanType)
        {
            MethodInfo icon = AccessTools.Method(scanType, "ScannerIconFunction");
            if (icon != null)
            {
                try
                {
                    _iconAction = (Action<float, Color>)Delegate.CreateDelegate(
                        typeof(Action<float, Color>), icon);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[CDUFix] icon delegate: " + ex.Message);
                }
            }
            _vanillaField = AccessTools.Field(scanType, "vanillaColor");
        }

        internal static bool UpdateScanIconPrefix(GameObject startObj,
            ref GameObject __result)
        {
            Calls++;

            if (!ReferenceEquals(startObj, _lastStart))
            {
                _lastStart = startObj;
                _cachedTarget = null;
                _iconVisible = false;
                _nextScan = 0f;
            }

            if (Time.time < _nextScan)
            {
                _didScan = false;
                if (_cachedTarget == null || !_cachedTarget)
                {
                    _cachedTarget = null;
                    _iconVisible = false;
                    __result = null;
                    return false;
                }

                __result = _cachedTarget;
                if (_iconVisible)
                {
                    DrawCachedIcon();
                }
                return false;
            }

            _nextScan = Time.time + ScanInterval;
            _didScan = true;
            Scans++;
            return true;
        }

        internal static void UpdateScanIconPostfix(GameObject __result)
        {
            if (_didScan)
            {
                _cachedTarget = __result;
                _iconVisible = __result != null &&
                    PDAScanner.scanTarget.isValid &&
                    !PDAScanner.scanTarget.isPlayer &&
                    PDAScanner.CanScan() == PDAScanner.Result.Scan;
                if (_iconVisible)
                {
                    float progress = PDAScanner.scanTarget.progress;
                    _lastAlpha = 1f - progress;
                    Color vanilla = _vanillaField != null &&
                        _vanillaField.GetValue(null) is Color c
                        ? c
                        : Color.white;
                    _lastColor = Color.Lerp(vanilla,
                        new Color(1f, 0f, 0f), progress);
                }
            }
        }

        private static void DrawCachedIcon()
        {
            if (_iconAction != null)
            {
                Shown++;
                _iconAction(_lastAlpha, _lastColor);
                return;
            }

            ShowCachedIcon();
        }

        private static void ShowCachedIcon()
        {
            uGUI_ScannerIcon main = uGUI_ScannerIcon.main;
            if (main != null)
            {
                Shown++;
                main.Show();
            }
        }
    }
}










