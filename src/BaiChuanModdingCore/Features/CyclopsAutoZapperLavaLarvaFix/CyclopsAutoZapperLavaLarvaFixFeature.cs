using System;
using System.Collections;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BaiChuanModdingCore.Features.CyclopsAutoZapperLavaLarvaFix
{
    internal static class CyclopsAutoZapperLavaLarvaFixFeature
    {
        private static ManualLogSource? _log;
        private static MonoBehaviour? _host;
        private static Harmony? _harmony;
        private static bool _started;
        private static bool _installed;
        private static bool _distanceInstalled;
        private static Type? _pulserType;

        private static object? _mcuSearch;
        private static MethodInfo? _findAutoDefenser;
        private static MethodInfo? _findAutoDefenserMk2;
        private static MethodInfo? _zapAutoDefenser;
        private static MethodInfo? _zapAutoDefenserMk2;
        private static FieldInfo? _entitysOnSonarField;
        private static FieldInfo? _currentColorField;
        private static FieldInfo? _aggressiveColorField;

        internal static void Initialize(Harmony harmony, ManualLogSource log, MonoBehaviour host)
        {
            if (_started)
                return;

            _started = true;
            _harmony = harmony;
            _log = log;
            _host = host;
            _host.StartCoroutine(InstallWhenReady());
        }

        private static IEnumerator InstallWhenReady()
        {
            for (int i = 0; i < 120 && _pulserType == null; i++)
            {
                _pulserType = FindPulserType();
                if (_pulserType == null)
                    yield return new WaitForSecondsRealtime(0.5f);
            }

            if (_pulserType == null)
            {
                _log?.LogWarning("[LLFix] CyclopsAutoZapper ShieldPulser not found; skip.");
                yield break;
            }

            try
            {
                MethodInfo? pulse = _pulserType.GetMethod("PulseShield",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (pulse == null)
                {
                    _log?.LogWarning("[LLFix] PulseShield not found; skip.");
                    yield break;
                }

                MethodInfo? prefix = typeof(CyclopsAutoZapperLavaLarvaFixFeature).GetMethod(
                    "PulseShieldPrefix", BindingFlags.Static | BindingFlags.NonPublic);
                if (prefix == null)
                {
                    _log?.LogWarning("[LLFix] PulseShield prefix not found; skip.");
                    yield break;
                }

                _harmony!.Patch(pulse, prefix: new HarmonyMethod(prefix));
                _installed = true;
                _log?.LogInfo("[LLFix] installed: shield pulse detaches larvae after attach completes.");

                TryInstallDistanceCheck();
            }
            catch (Exception ex)
            {
                _log?.LogError("[LLFix] install failed: " + ex);
            }
        }

        private static void TryInstallDistanceCheck()
        {
            try
            {
                Type? distanceType = _pulserType!.Assembly.GetType(
                    "CyclopsAutoZapper.CyclopsSonarDisplay_DistanceCheck_Patcher", false);
                if (distanceType == null)
                {
                    _log?.LogWarning("[LLFix] DistanceCheck patch type not found; skip optimization.");
                    return;
                }

                MethodInfo? postfix = distanceType.GetMethod("Postfix",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (postfix == null)
                {
                    _log?.LogWarning("[LLFix] DistanceCheck.Postfix not found; skip optimization.");
                    return;
                }

                Type? mcuType = FindTypeByName("MoreCyclopsUpgrades.API.MCUServices");
                Type? searchType = FindTypeByName("MoreCyclopsUpgrades.API.IMCUSearch");
                Type? autoType = _pulserType.Assembly.GetType(
                    "CyclopsAutoZapper.Managers.AutoDefenser", false);
                Type? autoMk2Type = _pulserType.Assembly.GetType(
                    "CyclopsAutoZapper.Managers.AutoDefenserMk2", false);

                if (mcuType == null || searchType == null || autoType == null || autoMk2Type == null)
                {
                    _log?.LogWarning("[LLFix] DistanceCheck dependency types not found; skip optimization.");
                    return;
                }

                PropertyInfo? findProperty = mcuType.GetProperty("Find",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (findProperty == null)
                {
                    _log?.LogWarning("[LLFix] MCUServices.Find not found; skip optimization.");
                    return;
                }

                _mcuSearch = findProperty.GetValue(null, null);
                if (_mcuSearch == null)
                {
                    _log?.LogWarning("[LLFix] MCUServices.Find returned null; skip optimization.");
                    return;
                }

                MethodInfo? genericFind = null;
                foreach (MethodInfo m in _mcuSearch.GetType().GetMethods(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (m.Name == "AuxCyclopsManager" && m.IsGenericMethodDefinition &&
                        m.GetParameters().Length == 1 &&
                        m.ReturnType != typeof(void) &&
                        m.ReturnType.IsGenericParameter)
                    {
                        genericFind = m;
                        break;
                    }
                }

                if (genericFind == null)
                {
                    _log?.LogWarning("[LLFix] AuxCyclopsManager method not found; skip optimization.");
                    return;
                }

                _findAutoDefenser = genericFind.MakeGenericMethod(autoType);
                _findAutoDefenserMk2 = genericFind.MakeGenericMethod(autoMk2Type);
                _zapAutoDefenser = autoType.GetMethod("Zap",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                _zapAutoDefenserMk2 = autoMk2Type.GetMethod("Zap",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                _entitysOnSonarField = typeof(CyclopsSonarDisplay).GetField("entitysOnSonar",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                _currentColorField = typeof(CyclopsHUDSonarPing).GetField("currentColor",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                _aggressiveColorField = typeof(CyclopsHUDSonarPing).GetField("aggressiveColor",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

                if (_findAutoDefenser == null || _findAutoDefenserMk2 == null ||
                    _zapAutoDefenser == null || _zapAutoDefenserMk2 == null ||
                    _entitysOnSonarField == null || _currentColorField == null || _aggressiveColorField == null)
                {
                    _log?.LogWarning("[LLFix] DistanceCheck reflection members missing; skip optimization.");
                    return;
                }

                MethodInfo? prefix = typeof(CyclopsAutoZapperLavaLarvaFixFeature).GetMethod(
                    "DistanceCheckPrefix", BindingFlags.Static | BindingFlags.NonPublic);
                if (prefix == null)
                {
                    _log?.LogWarning("[LLFix] DistanceCheck prefix not found; skip optimization.");
                    return;
                }

                _harmony!.Patch(postfix, prefix: new HarmonyMethod(prefix));
                _distanceInstalled = true;
                _log?.LogInfo("[LLFix] DistanceCheck optimized: managers cached, aggressive pings continued, one zap per cycle.");
            }
            catch (Exception ex)
            {
                _log?.LogWarning("[LLFix] DistanceCheck optimization install failed: " + ex.Message);
            }
        }

        private static Type? FindPulserType()
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Assembly asm = assemblies[i];
                if (asm == null || asm.GetName().Name != "CyclopsAutoZapper")
                    continue;
                return asm.GetType("CyclopsAutoZapper.Managers.ShieldPulser", false);
            }
            return null;
        }

        private static Type? FindTypeByName(string fullName)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Assembly asm = assemblies[i];
                if (asm == null)
                    continue;
                Type? t = asm.GetType(fullName, false);
                if (t != null)
                    return t;
            }
            return null;
        }

        private static bool PulseShieldPrefix(object __instance)
        {
            if (!_installed || __instance == null)
                return true;

            try
            {
                Type type = __instance.GetType();
                PropertyInfo? hasUpgrade = type.GetProperty("HasUpgrade",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                PropertyInfo? hasShield = type.GetProperty("HasShieldModule",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                PropertyInfo? cooldown = type.GetProperty("IsOnCooldown",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                FieldInfo? cyclopsField = type.GetField("Cyclops",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

                if (hasUpgrade == null || hasShield == null || cooldown == null || cyclopsField == null)
                    return true;

                if (!(bool)hasUpgrade.GetValue(__instance, null))
                    return true;
                if (!(bool)hasShield.GetValue(__instance, null))
                    return true;
                if ((bool)cooldown.GetValue(__instance, null))
                    return true;

                SubRoot? cyclops = cyclopsField.GetValue(__instance) as SubRoot;
                if (cyclops == null)
                    return true;

                _host!.StartCoroutine(DetachAfterAttach(cyclops));
            }
            catch (Exception ex)
            {
                _log?.LogWarning("[LLFix] prefix error: " + ex.Message);
            }

            return true;
        }

        private static bool DistanceCheckPrefix(CyclopsSonarDisplay __instance)
        {
            if (!_distanceInstalled || __instance == null)
                return true;

            try
            {
                SubRoot? subRoot = __instance.noiseManager == null ? null : __instance.noiseManager.subRoot;
                if (subRoot == null)
                    return false;

                object? zapper = _findAutoDefenser!.Invoke(_mcuSearch, new object[] { subRoot });
                object? zapperMk2 = _findAutoDefenserMk2!.Invoke(_mcuSearch, new object[] { subRoot });

                if (zapper == null && zapperMk2 == null)
                    return false;

                IEnumerable? pings = _entitysOnSonarField!.GetValue(__instance) as IEnumerable;
                if (pings == null)
                    return true;

                foreach (object raw in pings)
                {
                    CyclopsSonarDisplay.EntityPing? entityPing = raw as CyclopsSonarDisplay.EntityPing;
                    if (entityPing == null || entityPing.ping == null)
                        continue;

                    CyclopsHUDSonarPing? hudPing = entityPing.ping.GetComponent<CyclopsHUDSonarPing>();
                    if (hudPing == null)
                        continue;

                    object? current = _currentColorField!.GetValue(hudPing);
                    object? aggressive = _aggressiveColorField!.GetValue(hudPing);
                    if (!Equals(current, aggressive))
                        continue;

                    bool attempted = false;
                    if (zapper != null)
                    {
                        _zapAutoDefenser!.Invoke(zapper, new object?[] { null });
                        attempted = true;
                    }
                    if (zapperMk2 != null)
                    {
                        _zapAutoDefenserMk2!.Invoke(zapperMk2, new object?[] { null });
                        attempted = true;
                    }

                    if (attempted)
                        break;
                }
            }
            catch (Exception ex)
            {
                _log?.LogWarning("[LLFix] DistanceCheck prefix error: " + ex.Message);
                return true;
            }

            return false;
        }

        private static IEnumerator DetachAfterAttach(SubRoot cyclops)
        {
            yield return null;

            if (cyclops == null)
                yield break;

            AttachToVehicle[] larvae = cyclops
                .GetComponentsInChildren<AttachToVehicle>(true);

            int detached = 0;
            for (int i = 0; i < larvae.Length; i++)
            {
                AttachToVehicle? larva = larvae[i];
                if (larva == null)
                    continue;

                larva.SetDetached();
                larva.transform.SetParent(null, true);
                detached++;
            }

            if (detached > 0)
                _log?.LogInfo("[LLFix] detached " + detached + " lava larva after shield pulse.");
        }
    }
}
