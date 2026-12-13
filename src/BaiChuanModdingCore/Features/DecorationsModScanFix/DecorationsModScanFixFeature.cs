#nullable disable
using System;
using System.Collections;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BaiChuanModdingCore.Features.DecorationsModScanFix
{
    /// <summary>
    /// DecorationsMod：HideDeepGrandReefDegasiBase=false 时跳过 PlayerFixer.CalculateBiome_Postfix。
    /// 该 Postfix 在 Deep Grand Reef 中每 20 秒调用 PrefabsHelper.HideDegasiBase()，
    /// 后者执行 GameObject.FindObjectsOfType<GameObject>() 全场景扫描。
    /// 原 Mod 不修改；DecorationsMod 延迟加载，因此用协程等待类型。
    /// </summary>
    internal static class DecorationsModScanFixFeature
    {
        private static ManualLogSource _log;
        private static Harmony _harmony;
        private static FieldInfo _configField;

        internal static void Initialize(Harmony harmony, ManualLogSource log, MonoBehaviour host)
        {
            _log = log;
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

            _log?.LogWarning("[DMSkip] DecorationsMod types not found after 60s; no patch applied.");
        }

        private static bool TryPatch()
        {
            Type playerFixer = AccessTools.TypeByName("DecorationsMod.Fixers.PlayerFixer");
            Type configSwitcher = AccessTools.TypeByName("DecorationsMod.ConfigSwitcher");
            if (playerFixer == null || configSwitcher == null)
                return false;

            MethodInfo target = AccessTools.Method(playerFixer, "CalculateBiome_Postfix", (Type[])null, (Type[])null);
            _configField = AccessTools.Field(configSwitcher, "HideDeepGrandReefDegasiBase");
            if (target == null || _configField == null)
            {
                _log?.LogWarning("[DMSkip] CalculateBiome_Postfix or HideDeepGrandReefDegasiBase not found; skip.");
                return true;
            }

            _harmony.Patch(target,
                prefix: new HarmonyMethod(typeof(DecorationsModScanFixFeature).GetMethod(
                    "Prefix", BindingFlags.Static | BindingFlags.NonPublic)));

            _log?.LogInfo("[DMSkip] installed; when HideDeepGrandReefDegasiBase=false the PlayerFixer scan is skipped.");
            return true;
        }

        private static bool Prefix()
        {
            if (_configField == null)
                return true;

            try
            {
                object value = _configField.GetValue(null);
                bool enabled = value is bool && (bool)value;
                return enabled;
            }
            catch (Exception ex)
            {
                _log?.LogWarning("[DMSkip] failed to read HideDeepGrandReefDegasiBase: " + ex.Message);
                return true;
            }
        }
    }
}
