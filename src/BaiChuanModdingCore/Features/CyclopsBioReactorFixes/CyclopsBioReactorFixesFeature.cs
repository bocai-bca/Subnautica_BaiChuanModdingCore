using System;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BaiChuanModdingCore.Features.CyclopsBioReactorFixes
{
    /// <summary>
    /// CyclopsBioReactor 显示缓存（并入核心，独立版保留在备份目录）。
    ///
    /// 原 CyBioReactorMono.Update 每个反应堆每帧调用
    /// CyBioReactorDisplayHandler.SetActive/SetInActivating/SetInactive，
    /// 即使显示内容完全相同也会执行 Language.Get / string.Format / Text / Color 写入。
    ///
    /// 这里只给三个显示方法加缓存，状态、电量、容量、draining、语言完全相同时跳过；
    /// 不修改 Update、MCU 充电、发电、存档，也不新增帧方法。
    /// </summary>
    internal static class CyclopsBioReactorFixesFeature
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
                log?.LogWarning("[CBRFix] host unavailable");
                return;
            }

            host.StartCoroutine(InstallWhenReady(harmony));
        }

        private static IEnumerator InstallWhenReady(Harmony harmony)
        {
            Type handlerType = null;

            for (int attempt = 0; attempt < 120; attempt++)
            {
                handlerType = FindType("CyclopsBioReactor.Management.CyBioReactorDisplayHandler");
                if (handlerType != null)
                    break;

                yield return new WaitForSecondsRealtime(0.5f);
            }

            if (handlerType == null)
            {
                _log?.LogWarning("[CBRFix] CyclopsBioReactor display handler not found after 60s; skip.");
                yield break;
            }

            CyclopsBioReactorDisplayFix.Install(harmony, handlerType, _log);
        }

        // Avoid AccessTools.TypeByName: it can enumerate all types and make
        // unrelated assemblies log loader exceptions.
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
                    // A broken assembly must not prevent checking the next one.
                }
            }

            return null;
        }
    }

    internal static class CyclopsBioReactorDisplayFix
    {
        private static bool _installed;

        internal static void Install(Harmony harmony, Type handlerType,
            ManualLogSource log)
        {
            if (_installed)
                return;

            MethodInfo setActive = AccessTools.Method(handlerType, "SetActive",
                new[] { typeof(int), typeof(int), typeof(bool) });
            MethodInfo setInActivating = AccessTools.Method(handlerType, "SetInActivating",
                new[] { typeof(int), typeof(int), typeof(bool) });
            MethodInfo setInactive = AccessTools.Method(handlerType, "SetInactive",
                Type.EmptyTypes);

            if (setActive == null || setInActivating == null || setInactive == null)
            {
                log?.LogWarning("[CBRFix] display method missing; skip.");
                return;
            }

            try
            {
                harmony.Patch(setActive,
                    prefix: new HarmonyMethod(AccessTools.Method(
                        typeof(CyclopsBioReactorDisplayPatches), "SetActivePrefix")),
                    postfix: new HarmonyMethod(AccessTools.Method(
                        typeof(CyclopsBioReactorDisplayPatches), "SetActivePostfix")));

                harmony.Patch(setInActivating,
                    prefix: new HarmonyMethod(AccessTools.Method(
                        typeof(CyclopsBioReactorDisplayPatches), "SetInActivatingPrefix")),
                    postfix: new HarmonyMethod(AccessTools.Method(
                        typeof(CyclopsBioReactorDisplayPatches), "SetInActivatingPostfix")));

                harmony.Patch(setInactive,
                    prefix: new HarmonyMethod(AccessTools.Method(
                        typeof(CyclopsBioReactorDisplayPatches), "SetInactivePrefix")),
                    postfix: new HarmonyMethod(AccessTools.Method(
                        typeof(CyclopsBioReactorDisplayPatches), "SetInactivePostfix")));

                _installed = true;
                log?.LogInfo("[CBRFix] installed: display update cache active.");
            }
            catch (Exception ex)
            {
                log?.LogError("[CBRFix] patch failed: " + ex);
            }
        }
    }

    internal static class CyclopsBioReactorDisplayPatches
    {
        private sealed class Cache
        {
            internal string Language;
            internal int Mode; // 0 inactive, 1 active, 2 activating
            internal int Charge;
            internal int Capacity;
            internal bool Draining;
        }

        private static readonly ConditionalWeakTable<object, Cache> Caches =
            new ConditionalWeakTable<object, Cache>();

        private static string CurrentLanguage()
        {
            return Language.main != null ? Language.main.GetCurrentLanguage() : string.Empty;
        }

        private static Cache GetCache(object instance)
        {
            Cache cache;
            if (!Caches.TryGetValue(instance, out cache))
            {
                cache = new Cache();
                Caches.Add(instance, cache);
            }
            return cache;
        }

        private static bool Matches(Cache cache, int mode, int charge,
            int capacity, bool draining)
        {
            return cache != null
                && cache.Mode == mode
                && cache.Charge == charge
                && cache.Capacity == capacity
                && cache.Draining == draining
                && cache.Language == CurrentLanguage();
        }

        private static bool MatchesInactive(Cache cache)
        {
            return cache != null
                && cache.Mode == 0
                && cache.Language == CurrentLanguage();
        }

        public static bool SetActivePrefix(object __instance, int charge,
            int capacity, bool draining)
        {
            Cache cache = GetCache(__instance);
            if (Matches(cache, 1, charge, capacity, draining))
                return false;
            return true;
        }

        public static void SetActivePostfix(object __instance, int charge,
            int capacity, bool draining)
        {
            Cache cache = GetCache(__instance);
            cache.Mode = 1;
            cache.Charge = charge;
            cache.Capacity = capacity;
            cache.Draining = draining;
            cache.Language = CurrentLanguage();
        }

        public static bool SetInActivatingPrefix(object __instance, int charge,
            int capacity, bool draining)
        {
            Cache cache = GetCache(__instance);
            if (Matches(cache, 2, charge, capacity, draining))
                return false;
            return true;
        }

        public static void SetInActivatingPostfix(object __instance, int charge,
            int capacity, bool draining)
        {
            Cache cache = GetCache(__instance);
            cache.Mode = 2;
            cache.Charge = charge;
            cache.Capacity = capacity;
            cache.Draining = draining;
            cache.Language = CurrentLanguage();
        }

        public static bool SetInactivePrefix(object __instance)
        {
            Cache cache = GetCache(__instance);
            if (MatchesInactive(cache))
                return false;
            return true;
        }

        public static void SetInactivePostfix(object __instance)
        {
            Cache cache = GetCache(__instance);
            cache.Mode = 0;
            cache.Charge = 0;
            cache.Capacity = 0;
            cache.Draining = false;
            cache.Language = CurrentLanguage();
        }
    }
}
