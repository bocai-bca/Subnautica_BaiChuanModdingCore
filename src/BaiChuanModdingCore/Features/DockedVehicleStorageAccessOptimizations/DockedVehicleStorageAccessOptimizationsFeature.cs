#nullable disable
using System;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BaiChuanModdingCore.Features.DockedVehicleStorageAccessOptimizations
{
    /// <summary>
    /// DockedVehicleStorageAccessSML 的局部优化：
    /// VehicleStorageAccess.UpdateText 按终端做 0.2 秒节流。
    /// 原 Mod 不修改，只加 Harmony Prefix；目标 Mod 延迟加载，因此协程等待类型。
    /// </summary>
    internal static class DockedVehicleStorageAccessOptimizationsFeature
    {
        internal static ManualLogSource Log;
        internal static bool Patched;

        private static Harmony _harmony;
        private const float UpdateTextInterval = 0.2f;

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

            Log?.LogWarning("[DVSAOpt] DockedVehicleStorageAccessSML not found; patch not applied.");
        }

        private static bool TryPatch()
        {
            Type accessType = AccessTools.TypeByName("DockedVehicleStorageAccess.VehicleStorageAccess");
            if (accessType == null)
                return false;

            MethodInfo updateText = AccessTools.Method(accessType, "UpdateText", (Type[])null, (Type[])null);
            if (updateText == null)
                return false;

            _harmony.Patch(updateText,
                prefix: new HarmonyMethod(typeof(UpdateTextPatch).GetMethod("Prefix", BindingFlags.Static | BindingFlags.Public)));

            Patched = true;
            Log?.LogInfo("[DVSAOpt] installed: VehicleStorageAccess.UpdateText throttled to " +
                         UpdateTextInterval.ToString("0.00") + "s. CheckboxButton.Update not patched.");
            return true;
        }
    }

    internal static class UpdateTextPatch
    {
        private static readonly ConditionalWeakTable<object, TextState> Cache =
            new ConditionalWeakTable<object, TextState>();

        public static bool Prefix(object __instance)
        {
            if (__instance == null)
                return true;

            TextState state = null;
            if (!Cache.TryGetValue(__instance, out state))
            {
                state = new TextState();
                Cache.Add(__instance, state);
            }

            float now = Time.unscaledTime;
            if (now < state.NextUpdate)
                return false;

            state.NextUpdate = now + 0.2f;
            return true;
        }

        private sealed class TextState
        {
            public float NextUpdate;
        }
    }
}
