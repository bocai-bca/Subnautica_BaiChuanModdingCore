using System;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BaiChuanModdingCore.Features.CyclopsThermalUpgradesOptimizations
{
    /// <summary>
    /// CyclopsThermalUpgrades runtime optimization:
    /// sample the ambient water temperature at most every 0.5 seconds instead of
    /// running the EcoRegion spatial lookup from every MCU recharge callback.
    /// The original mod is not modified.
    /// </summary>
    internal static class CyclopsThermalUpgradesOptimizationsFeature
    {
        private static bool _started;
        private static ManualLogSource _log;

        internal static void Initialize(Harmony harmony, ManualLogSource log,
            MonoBehaviour host)
        {
            if (_started)
                return;

            _started = true;
            _log = log;
            if (host == null)
            {
                log?.LogWarning("[CTUOpt] host unavailable");
                return;
            }

            host.StartCoroutine(InstallWhenReady(harmony));
        }

        private static IEnumerator InstallWhenReady(Harmony harmony)
        {
            Type chargerType = null;

            for (int attempt = 0; attempt < 120; attempt++)
            {
                chargerType = FindType("CyclopsThermalUpgrades.Management.ThermalCharger");
                if (chargerType != null)
                    break;

                yield return new WaitForSecondsRealtime(0.5f);
            }

            if (chargerType == null)
            {
                _log?.LogWarning("[CTUOpt] CyclopsThermalUpgrades ThermalCharger not found; skip.");
                yield break;
            }

            CyclopsThermalUpgradesOptimizationPatches.Install(harmony, chargerType, _log);
        }

        private static Type FindType(string fullName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    Type type = assembly.GetType(fullName, false);
                    if (type != null)
                        return type;
                }
                catch
                {
                    // Ignore dynamic/unloadable assemblies and keep searching.
                }
            }

            return null;
        }
    }

    internal static class CyclopsThermalUpgradesOptimizationPatches
    {
        internal const float SampleInterval = 0.5f;

        private static readonly ConditionalWeakTable<object, CacheState> States =
            new ConditionalWeakTable<object, CacheState>();

        private static FieldInfo _temperatureField;
        private static bool _installed;

        internal static void Install(Harmony harmony, Type chargerType,
            ManualLogSource log)
        {
            if (_installed)
                return;

            MethodInfo method = AccessTools.Method(chargerType, "HasAmbientEnergy");
            FieldInfo temperatureField = AccessTools.Field(chargerType, "temperature");

            if (method == null || temperatureField == null)
            {
                log?.LogWarning("[CTUOpt] ThermalCharger.HasAmbientEnergy or temperature field not found; skip.");
                return;
            }

            _temperatureField = temperatureField;

            HarmonyMethod prefix = new HarmonyMethod(typeof(CyclopsThermalUpgradesOptimizationPatches)
                .GetMethod("Prefix", BindingFlags.Static | BindingFlags.Public));
            HarmonyMethod postfix = new HarmonyMethod(typeof(CyclopsThermalUpgradesOptimizationPatches)
                .GetMethod("Postfix", BindingFlags.Static | BindingFlags.Public));

            harmony.Patch(method, prefix: prefix, postfix: postfix);
            _installed = true;

            log?.LogInfo("[CTUOpt] installed: thermal temperature sampled at most every 0.5s.");
        }

        public static bool Prefix(object __instance, ref float ambientEnergyStatus,
            ref bool __result)
        {
            if (__instance == null || _temperatureField == null)
                return true;

            CacheState state = States.GetOrCreateValue(__instance);
            float now = Time.time;

            if (!state.HasSample || now >= state.NextSample)
                return true;

            try
            {
                _temperatureField.SetValue(__instance, state.Temperature);
            }
            catch
            {
                return true;
            }

            ambientEnergyStatus = state.Temperature;
            __result = state.Temperature > 35f;
            return false;
        }

        public static void Postfix(object __instance, ref float ambientEnergyStatus,
            bool __runOriginal)
        {
            // Harmony still runs Postfix when Prefix returns false; only a real
            // original call may refresh the cache, otherwise the sample would
            // never expire.
            if (!__runOriginal || __instance == null)
                return;

            CacheState state = States.GetOrCreateValue(__instance);

            if (ambientEnergyStatus > 0f)
            {
                state.HasSample = true;
                state.Temperature = ambientEnergyStatus;
                state.NextSample = Time.time + SampleInterval;
            }
            else
            {
                state.HasSample = false;
            }
        }

        private sealed class CacheState
        {
            internal bool HasSample;
            internal float Temperature;
            internal float NextSample;
        }
    }
}
