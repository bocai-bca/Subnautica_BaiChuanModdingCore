using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BaiChuanModdingCore.Features.CustomBeaconsFixes
{
    /// <summary>
    /// CustomBeacons 性能补丁（并入核心，独立版保留在备份目录）。
    ///
    /// 原 CustomBeacons.Patches.uGUI_Pings_OnWillRenderCanvases_Patch.Postfix
    /// 每帧对全部信标执行 SetColor/SetIcon/Enum.GetName/SpriteManager.Get。
    /// 这里在同一个 Postfix 前加 Prefix，按 id 缓存颜色/图标，只写变化项。
    ///
    /// 不新增 Update/LateUpdate/FixedUpdate，不引用原 Mod 程序集。
    /// </summary>
    internal static class CustomBeaconsFixesFeature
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
                log?.LogWarning("[CBFix] host unavailable");
                return;
            }

            host.StartCoroutine(InstallWhenReady(harmony));
        }

        private static IEnumerator InstallWhenReady(Harmony harmony)
        {
            Type patchType = null;
            Type customPingsType = null;

            for (int attempt = 0; attempt < 120; attempt++)
            {
                patchType = FindType("CustomBeacons.Patches.uGUI_Pings_OnWillRenderCanvases_Patch");
                customPingsType = FindType("CustomBeacons.CustomPings");
                if (patchType != null && customPingsType != null)
                    break;

                yield return new WaitForSecondsRealtime(0.5f);
            }

            if (patchType == null || customPingsType == null)
            {
                _log?.LogWarning("[CBFix] CustomBeacons ping patch/type not found after 60s; skip.");
                yield break;
            }

            CustomBeaconsFix.Install(harmony, patchType, customPingsType, _log);
        }

        // Avoid AccessTools.TypeByName: it enumerates every type in every loaded
        // assembly and can make unrelated broken assemblies log loader exceptions.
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

    internal static class CustomBeaconsFix
    {
        private static bool _installed;

        internal static void Install(Harmony harmony, Type patchType,
            Type customPingsType, ManualLogSource log)
        {
            if (_installed)
                return;

            if (!CustomBeaconsPatches.Initialize(customPingsType, log))
                return;

            MethodInfo postfix = AccessTools.Method(patchType, "Postfix",
                new[] { typeof(uGUI_Pings) });
            if (postfix == null)
            {
                log?.LogWarning("[CBFix] uGUI_Pings Postfix not found; skip.");
                return;
            }

            try
            {
                harmony.Patch(postfix,
                    prefix: new HarmonyMethod(AccessTools.Method(
                        typeof(CustomBeaconsPatches), "Prefix")));
                _installed = true;
                log?.LogInfo("[CBFix] installed: cached ping color/icon updates; original per-frame Postfix skipped.");
            }
            catch (Exception ex)
            {
                log?.LogError("[CBFix] patch failed: " + ex);
            }
        }
    }

    internal static class CustomBeaconsPatches
    {
        private static Func<int, Color> _getColor;
        private static AccessTools.FieldRef<uGUI_Pings, Dictionary<int, uGUI_Ping>> _pingsRef;
        private static ManualLogSource _log;

        private static readonly Dictionary<int, int> LastColor =
            new Dictionary<int, int>();
        private static readonly Dictionary<int, PingType> LastType =
            new Dictionary<int, PingType>();
        private static readonly Dictionary<PingType, string> IconNameCache =
            new Dictionary<PingType, string>();
        private static readonly Dictionary<PingType, Atlas.Sprite> IconCache =
            new Dictionary<PingType, Atlas.Sprite>();

        private static int _lastCount = -1;
        private static bool _lastVisible;
        private static bool _errorLogged;
        private static uGUI_Pings _lastInstance;

        internal static bool Initialize(Type customPingsType, ManualLogSource log)
        {
            _log = log;
            if (_getColor != null && _pingsRef != null)
                return true;

            MethodInfo getColor = AccessTools.Method(customPingsType, "GetColor",
                new[] { typeof(int) });
            if (getColor == null)
            {
                log?.LogWarning("[CBFix] CustomPings.GetColor not found; skip.");
                return false;
            }

            try
            {
                _getColor = (Func<int, Color>)Delegate.CreateDelegate(
                    typeof(Func<int, Color>), getColor);
                _pingsRef = AccessTools.FieldRefAccess<uGUI_Pings,
                    Dictionary<int, uGUI_Ping>>("pings");
            }
            catch (Exception ex)
            {
                log?.LogError("[CBFix] initialize failed: " + ex);
                return false;
            }

            return _getColor != null && _pingsRef != null;
        }

        internal static bool Prefix(uGUI_Pings __0)
        {
            // The patched method is CustomBeacons' static Postfix(uGUI_Pings).
            // Its argument is a normal method argument, not Harmony's target
            // instance; __instance would be null here. Read the first argument.
            uGUI_Pings instance = __0;
            if (instance == null)
                return false;

            try
            {
                // Do not gate on uGUI_Pings.visible / canvas alpha here. Both can
                // legitimately be false while the game is still driving ping UI,
                // and skipping on them left the HUD unrefreshed in live saves.
                // The optimization is the change cache below, not a visibility skip.
                if (!object.ReferenceEquals(_lastInstance, instance))
                {
                    _lastInstance = instance;
                    LastColor.Clear();
                    LastType.Clear();
                    _lastCount = -1;
                    _lastVisible = false;
                }

                Dictionary<int, uGUI_Ping> pings = _pingsRef(instance);
                if (pings == null || pings.Count == 0)
                {
                    _lastCount = 0;
                    _lastVisible = true;
                    return false;
                }

                if (!_lastVisible)
                {
                    LastColor.Clear();
                    LastType.Clear();
                    _lastVisible = true;
                }

                if (pings.Count != _lastCount)
                {
                    LastColor.Clear();
                    LastType.Clear();
                    _lastCount = pings.Count;
                }

                foreach (KeyValuePair<int, uGUI_Ping> pair in pings)
                {
                    PingInstance ping = PingManager.Get(pair.Key);
                    if (ping == null)
                        continue;

                    int colorIndex = ping.colorIndex;
                    int oldColor;
                    if (!LastColor.TryGetValue(pair.Key, out oldColor) ||
                        oldColor != colorIndex)
                    {
                        pair.Value.SetColor(_getColor(colorIndex));
                        LastColor[pair.Key] = colorIndex;
                    }

                    PingType pingType = ping.pingType;
                    PingType oldType;
                    if (!LastType.TryGetValue(pair.Key, out oldType) ||
                        oldType != pingType)
                    {
                        Atlas.Sprite icon = GetIcon(pingType);
                        if (icon != null)
                        {
                            pair.Value.SetIcon(icon);
                            LastType[pair.Key] = pingType;
                        }
                    }
                }

                return false;
            }
            catch (Exception ex)
            {
                if (!_errorLogged)
                {
                    _errorLogged = true;
                    _log?.LogError("[CBFix] update failed; falling back to original Postfix: " + ex);
                }

                // Let the original CustomBeacons Postfix run rather than silently
                // dropping color/icon updates if our cache assumptions break.
                return true;
            }
        }

        private static Atlas.Sprite GetIcon(PingType pingType)
        {
            Atlas.Sprite sprite;
            if (IconCache.TryGetValue(pingType, out sprite) && sprite != null)
                return sprite;

            string name;
            if (!IconNameCache.TryGetValue(pingType, out name))
            {
                name = Enum.GetName(typeof(PingType), pingType);
                // Keep the original behavior for custom PingTypes: Enum.GetName
                // returns null and SpriteManager falls back to its default sprite.
                IconNameCache[pingType] = name;
            }

            sprite = SpriteManager.Get((SpriteManager.Group)6, name);
            if (sprite != null)
                IconCache[pingType] = sprite;

            return sprite;
        }
    }
}
