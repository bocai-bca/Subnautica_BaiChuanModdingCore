using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Collections;
using HarmonyLib;
using BepInEx.Logging;
using UnityEngine;

namespace BaiChuanModdingCore.Features.CameraDroneRepairFixes
{

    internal static class CameraDroneRepairFixesFeature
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
                log?.LogWarning("[CameraDroneRepairFixes] host unavailable");
                return;
            }

            host.StartCoroutine(Install(harmony, log));
        }

        private static IEnumerator Install(Harmony harmony, ManualLogSource log)
        {
            for (int attempt = 0; attempt < 120; attempt++)
            {
                if (AccessTools.TypeByName(
                        "CameraDroneRepairUpgrade.RepairFunctionality") != null &&
                    AccessTools.TypeByName(
                        "CameraDroneRepairUpgrade.uGUI_RepairUpgradeIcon") != null &&
                    AccessTools.TypeByName(
                        "CameraDroneUpgrades.API.CameraDroneUpgrade") != null)
                {
                    Patches.Install(harmony);
                    log?.LogInfo("[CameraDroneRepairFixes] installed");
                    yield break;
                }

                yield return new WaitForSecondsRealtime(0.5f);
            }

            log?.LogWarning("[CameraDroneRepairFixes] types not found");
        }
    }
    internal static class Patches
    {
        private static readonly bool Verbose = false;
        private static Type _repairType;
        private static Type _iconType;

        private static FieldInfo _upgradeField;
        private static PropertyInfo _cameraProperty;
        private static FieldInfo _timeLastRepairField;
        private static MethodInfo _startRepairSound;

        private static FieldInfo _mainField;
        private static MethodInfo _showMethod;

        private static object _currentIcon;
        private static Action _showAction;
        private static object _cachedIcon;
        private static float _cachedAlpha = float.NaN;
        private static Color _cachedColor;

        private const float ScanInterval = 0.2f;

        private sealed class EquippedState
        {
            public float NextScan;
            public bool HasTarget;
        }

        private static readonly ConditionalWeakTable<object, EquippedState> EquippedStates =
            new ConditionalWeakTable<object, EquippedState>();
        private static readonly ConditionalWeakTable<object, object> SetupDone =
            new ConditionalWeakTable<object, object>();

        internal static void Install(Harmony harmony)
        {
            _repairType = AccessTools.TypeByName(
                "CameraDroneRepairUpgrade.RepairFunctionality");
            _iconType = AccessTools.TypeByName(
                "CameraDroneRepairUpgrade.uGUI_RepairUpgradeIcon");

            if (_repairType == null || _iconType == null)
            {
                Debug.LogError("[CDRFix] types not found");
                return;
            }

            Type upgradeType = AccessTools.TypeByName(
                "CameraDroneUpgrades.API.CameraDroneUpgrade");
            _upgradeField = AccessTools.Field(_repairType, "upgrade");
            _cameraProperty = upgradeType != null
                ? AccessTools.Property(upgradeType, "camera")
                : null;
            _timeLastRepairField = AccessTools.Field(_repairType, "timeLastRepair");
            _startRepairSound = AccessTools.Method(_repairType, "StartRepairSound");
            _mainField = AccessTools.Field(_iconType, "main");
            _showMethod = AccessTools.Method(_iconType, "Show");

            Patch(harmony, _repairType, "SetUp", nameof(SetUpPrefix), null);
            Patch(harmony, _repairType, "EquippedUpdate",
                nameof(EquippedUpdatePrefix), null);
            Patch(harmony, _repairType, "Activate", nameof(ActivatePrefix), null);
            Patch(harmony, _repairType, "RepairIconFunction",
                nameof(RepairIconPrefix), null);
            Patch(harmony, _iconType, "Awake", null, nameof(IconAwakePostfix));
        }

        private static void Patch(Harmony harmony, Type type, string method,
            string prefix, string postfix)
        {
            MethodInfo original = AccessTools.Method(type, method);
            if (original == null)
            {
                Debug.LogWarning("[CDRFix] missing " + type.Name + "." + method);
                return;
            }

            HarmonyMethod pre = prefix == null ? null : new HarmonyMethod(
                typeof(Patches).GetMethod(prefix,
                    BindingFlags.Static | BindingFlags.NonPublic));
            HarmonyMethod post = postfix == null ? null : new HarmonyMethod(
                typeof(Patches).GetMethod(postfix,
                    BindingFlags.Static | BindingFlags.NonPublic));

            harmony.Patch(original, pre, post);
        }

        private static bool SetUpPrefix(object __instance)
        {
            if (__instance == null)
            {
                return false;
            }

            if (SetupDone.TryGetValue(__instance, out _))
            {
                return false;
            }

            SetupDone.Add(__instance, null);
            return true;
        }

        private static bool EquippedUpdatePrefix(object __instance)
        {
            if (__instance == null)
            {
                return false;
            }

            EquippedState state;
            if (!EquippedStates.TryGetValue(__instance, out state))
            {
                state = new EquippedState();
                EquippedStates.Add(__instance, state);
            }

            if (Time.time < state.NextScan)
            {
                if (state.HasTarget)
                {
                    ShowCachedIcon();
                }
                return false;
            }

            state.NextScan = Time.time + ScanInterval;
            state.HasTarget = false;
            return true;
        }

        private static void ShowCachedIcon()
        {
            if (_showAction == null && _currentIcon == null && _mainField != null)
            {
                object main = _mainField.GetValue(null);
                if (main != null)
                {
                    SetCurrentIcon(main);
                }
            }

            if (_showAction != null)
            {
                _showAction();
            }
        }

        private static bool ActivatePrefix(object __instance)
        {
            if (__instance == null ||
                _upgradeField == null ||
                _cameraProperty == null ||
                _timeLastRepairField == null ||
                _startRepairSound == null)
                return true;

            object upgrade = _upgradeField.GetValue(__instance);
            if (upgrade == null)
            {
                if (Verbose) Debug.Log("[CDRFix] activate: upgrade field null");
                return false;
            }

            object cameraObject = _cameraProperty.GetValue(upgrade, null);
            MapRoomCamera camera = cameraObject as MapRoomCamera;
            if (camera == null || camera.energyMixin == null)
            {
                if (Verbose) Debug.Log("[CDRFix] activate: camera/energyMixin null");
                return false;
            }

            bool requiresPower = GameModeUtils.RequiresPower();
            float charge = camera.energyMixin.charge;
            if (Verbose)
            {
                Debug.Log("[CDRFix] activate camera=" + camera.name +
                          " charge=" + charge +
                          " requiresPower=" + requiresPower);
            }

            if (requiresPower && charge <= 0f)
            {
                if (Verbose) Debug.Log("[CDRFix] activate: no power");
                return false;
            }

            float lastRepair = (float)_timeLastRepairField.GetValue(__instance);
            if (Time.time < lastRepair + 0.5f)
            {
                if (Verbose) Debug.Log("[CDRFix] activate: cooldown");
                return false;
            }

            if (!Targeting.GetTarget(camera.gameObject, 5f,
                    out GameObject target, out _, null))
            {
                if (Verbose) Debug.Log("[CDRFix] activate: no target");
                return false;
            }

            if (target == null)
            {
                if (Verbose) Debug.Log("[CDRFix] activate: target null");
                return false;
            }

            LiveMixin live = target.GetComponentInParent<LiveMixin>();
            if (live == null)
            {
                if (Verbose) Debug.Log("[CDRFix] activate: no LiveMixin on " + target.name);
                return false;
            }

            bool weldable = live.IsWeldable();
            if (!weldable)
            {
                WeldablePoint point = target.GetComponentInChildren<WeldablePoint>();
                if (point == null)
                {
                    if (Verbose) Debug.Log("[CDRFix] activate: not weldable " + target.name);
                    return false;
                }
            }

            float missing = live.maxHealth - live.health;
            if (missing <= 0f)
            {
                if (Verbose) Debug.Log("[CDRFix] activate: already full health");
                return false;
            }

            float healAmount = Mathf.Min(10f, missing);
            float cost = healAmount / 10f;
            if (requiresPower && charge < cost)
            {
                if (Verbose) Debug.Log("[CDRFix] activate: insufficient energy " + charge + " < " + cost);
                return false;
            }

            float healed = live.AddHealth(healAmount);
            if (healed <= 0f)
            {
                if (Verbose) Debug.Log("[CDRFix] activate: AddHealth returned 0");
                return false;
            }

            if (requiresPower)
                camera.energyMixin.ModifyCharge(-healed / 10f);

            if (!live.IsFullHealth())
                _timeLastRepairField.SetValue(__instance, Time.time);

            // Sound only after a valid target was found and healing succeeded.
            _startRepairSound.Invoke(__instance, null);
            if (Verbose) Debug.Log("[CDRFix] activated: healed=" + healed + " cost=" + (healed / 10f));
            return false;
        }

        private static bool RepairIconPrefix(object __instance, float alpha, Color color)
        {
            object icon = _currentIcon;
            if (icon == null && _mainField != null)
            {
                object main = _mainField.GetValue(null);
                if (main != null)
                    SetCurrentIcon(main);
                icon = _currentIcon;
            }

            // 图标尚未创建时不要退回原方法：
            // 原方法会直接访问 uGUI_RepairUpgradeIcon.main.Show()，
            // 在 SetUp 的 waitForIcon 完成前会空引用。
            if (icon == null)
                return false;

            SetTargetState(__instance, true);

            if (_showAction == null)
                return true;

            if (ReferenceEquals(icon, _cachedIcon) &&
                Mathf.Approximately(alpha, _cachedAlpha) &&
                color == _cachedColor)
            {
                // Keep the icon visible without rewriting alpha/colors.
                _showAction();
                return false;
            }

            _cachedIcon = icon;
            _cachedAlpha = alpha;
            _cachedColor = color;
            return true;
        }

        private static void SetTargetState(object instance, bool hasTarget)
        {
            if (instance == null)
                return;

            EquippedState state;
            if (!EquippedStates.TryGetValue(instance, out state))
            {
                state = new EquippedState();
                EquippedStates.Add(instance, state);
            }
            state.HasTarget = hasTarget;
        }

        private static void SetCurrentIcon(object icon)
        {
            _currentIcon = icon;
            _showAction = null;
            if (icon == null || _showMethod == null)
                return;

            try
            {
                _showAction = (Action)Delegate.CreateDelegate(
                    typeof(Action), icon, _showMethod);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[CDRFix] show delegate failed: " + ex.Message);
            }
        }

        private static void IconAwakePostfix(object __instance)
        {
            if (__instance == null || _mainField == null)
                return;

            object main = _mainField.GetValue(null);
            if (!ReferenceEquals(main, __instance))
                return;

            Component component = __instance as Component;
            if (component == null || component.GetComponent<RepairIconCleanup>() != null)
                return;

            SetCurrentIcon(__instance);
            RepairIconCleanup cleanup = component.gameObject.AddComponent<RepairIconCleanup>();
            cleanup.Icon = __instance;
        }

        internal static void ClearMainIf(object icon)
        {
            if (_mainField == null)
                return;

            object main = _mainField.GetValue(null);
            if (ReferenceEquals(main, icon))
                _mainField.SetValue(null, null);
            if (ReferenceEquals(_currentIcon, icon))
                SetCurrentIcon(null);
        }
    }

    public sealed class RepairIconCleanup : MonoBehaviour
    {
        internal object Icon;

        private void OnDestroy()
        {
            Patches.ClearMainIf(Icon);
        }
    }
}







