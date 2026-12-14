#nullable disable
using System;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BaiChuanModdingCore.Features.EquippableItemIconsOptimizations
{
    /// <summary>
    /// EquippableItemIcons 的局部优化：满电且填充状态未变化时跳过 UpdateFill 的重复材质写入。
    /// 仅加 Harmony Prefix；不改原 Mod DLL、配置或资源。
    /// </summary>
    internal static class EquippableItemIconsOptimizationsFeature
    {
        internal static ManualLogSource Log;
        internal static bool Patched;

        private static Harmony _harmony;
        private static readonly ConditionalWeakTable<object, FillState> States =
            new ConditionalWeakTable<object, FillState>();

        private static FieldInfo _chargeField;
        private static FieldInfo _maxChargeField;
        private static FieldInfo _minIconFillField;
        private static FieldInfo _maxIconFillField;
        private static FieldInfo _itemIconField;
        private static FieldInfo _fadeBackgroundField;

        internal static void Initialize(Harmony harmony, ManualLogSource log, MonoBehaviour host)
        {
            Log = log;
            _harmony = harmony;
            host.StartCoroutine(WaitAndPatch());
        }

        private static IEnumerator WaitAndPatch()
        {
            for (int i = 0; i < 120; i++)
            {
                if (TryPatch())
                    yield break;

                yield return new WaitForSecondsRealtime(0.5f);
            }

            Log?.LogWarning("[EIIOpt] EquippableItemIcons not found; patch not applied.");
        }

        private static FieldInfo FindInstanceField(Type type, string name)
        {
            return type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        }

        private static bool TryPatch()
        {
            Type activated = AccessTools.TypeByName("EquippableItemIcons.API.ActivatedEquippableItem");
            Type chargable = AccessTools.TypeByName("EquippableItemIcons.API.ChargableEquippableItem");
            if (activated == null || chargable == null)
                return false;

            _chargeField = FindInstanceField(activated, "charge");
            _maxChargeField = FindInstanceField(activated, "MaxCharge");
            _minIconFillField = FindInstanceField(activated, "MinIconFill");
            _maxIconFillField = FindInstanceField(activated, "MaxIconFill");
            _itemIconField = FindInstanceField(activated, "itemIcon");
            _fadeBackgroundField = FindInstanceField(activated, "fadeBackground");

            if (_chargeField == null || _maxChargeField == null || _minIconFillField == null ||
                _maxIconFillField == null || _itemIconField == null || _fadeBackgroundField == null ||
                FindInstanceField(chargable, "charge") == null ||
                FindInstanceField(chargable, "MaxCharge") == null)
            {
                Log?.LogWarning("[EIIOpt] expected UpdateFill fields not found; patch not applied.");
                return false;
            }

            MethodInfo activatedUpdateFill = AccessTools.Method(activated, "UpdateFill");
            MethodInfo chargableUpdateFill = AccessTools.Method(chargable, "UpdateFill");
            if (activatedUpdateFill == null || chargableUpdateFill == null)
            {
                Log?.LogWarning("[EIIOpt] UpdateFill methods not found; patch not applied.");
                return false;
            }

            try
            {
                MethodInfo prefix = typeof(EquippableItemIconsOptimizationsFeature).GetMethod(
                    "UpdateFillPrefix", BindingFlags.Static | BindingFlags.NonPublic);
                _harmony.Patch(activatedUpdateFill, prefix: new HarmonyMethod(prefix));
                _harmony.Patch(chargableUpdateFill, prefix: new HarmonyMethod(prefix));
                Patched = true;
                Log?.LogInfo("[EIIOpt] installed: full-charge UpdateFill material writes are cached; no other methods patched.");
                return true;
            }
            catch (Exception ex)
            {
                Log?.LogError("[EIIOpt] patch failed: " + ex);
                return false;
            }
        }

        // UpdateFill 在每个已装备的 AutoIconFade 图标上每帧调用。
        // 满电时填充值恒定；首次写入后跳过重复 SetProgress/SetFloat。
        private static bool UpdateFillPrefix(object __instance)
        {
            if (__instance == null)
                return true;

            FillState state = States.GetValue(__instance, CreateState);
            float charge = (float)_chargeField.GetValue(__instance);
            float maxCharge = (float)_maxChargeField.GetValue(__instance);
            if (!(maxCharge > 0f) || charge < maxCharge)
            {
                state.Valid = false;
                return true;
            }

            object icon = _itemIconField.GetValue(__instance);
            if (icon == null)
            {
                state.Valid = false;
                return true;
            }

            bool fadeBackground = (bool)_fadeBackgroundField.GetValue(__instance);
            float minFill = (float)_minIconFillField.GetValue(__instance);
            float maxFill = (float)_maxIconFillField.GetValue(__instance);

            if (state.Valid &&
                ReferenceEquals(state.Icon, icon) &&
                state.FadeBackground == fadeBackground &&
                state.MinFill == minFill &&
                state.MaxFill == maxFill &&
                state.MaxCharge == maxCharge)
            {
                return false;
            }

            state.Valid = true;
            state.Icon = icon;
            state.FadeBackground = fadeBackground;
            state.MinFill = minFill;
            state.MaxFill = maxFill;
            state.MaxCharge = maxCharge;
            return true;
        }

        private static FillState CreateState(object key)
        {
            return new FillState();
        }

        private sealed class FillState
        {
            public bool Valid;
            public object Icon;
            public bool FadeBackground;
            public float MinFill;
            public float MaxFill;
            public float MaxCharge;
        }
    }
}
