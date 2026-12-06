using System;
using System.Collections;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BaiChuanModdingCore.Features.DADTankSubPackOptimizations
{
    /// <summary>
    /// DAD Tank Sub Pack optimization:
    /// cache CameraManager.PlayerViewGameObject instead of calling
    /// Player.main.transform.Find("body/player_view") every frame.
    /// </summary>
    internal static class DADTankSubPackOptimizationsFeature
    {
        private static bool _started;
        private static ManualLogSource? _log;

        internal static void Initialize(Harmony harmony, ManualLogSource log, MonoBehaviour host)
        {
            if (_started)
                return;

            _started = true;
            _log = log;
            if (host == null)
            {
                log?.LogWarning("[DADTankOpt] host unavailable");
                return;
            }

            host.StartCoroutine(InstallWhenReady(harmony));
        }

        private static IEnumerator InstallWhenReady(Harmony harmony)
        {
            Type? cameraManager = null;
            for (int attempt = 0; attempt < 120; attempt++)
            {
                cameraManager = FindType("Socksfor1Subs.Mono.CameraManager");
                if (cameraManager != null)
                    break;

                yield return new WaitForSecondsRealtime(0.5f);
            }

            if (cameraManager == null)
            {
                _log?.LogWarning("[DADTankOpt] Socksfor1Subs CameraManager not found after 60s; skip.");
                yield break;
            }

            MethodInfo? getter = AccessTools.PropertyGetter(cameraManager, "PlayerViewGameObject");
            if (getter == null)
            {
                _log?.LogWarning("[DADTankOpt] CameraManager.PlayerViewGameObject not found; skip.");
                yield break;
            }

            try
            {
                MethodInfo prefix = typeof(DADTankCameraCache).GetMethod(
                    "Prefix", BindingFlags.Static | BindingFlags.Public)!;
                harmony.Patch(getter, prefix: new HarmonyMethod(prefix));
                _log?.LogInfo("[DADTankOpt] installed: CameraManager.PlayerViewGameObject cached.");
            }
            catch (Exception exception)
            {
                _log?.LogError("[DADTankOpt] patch failed: " + exception);
            }
        }

        private static Type? FindType(string fullName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    Type? type = assembly.GetType(fullName, false);
                    if (type != null)
                        return type;
                }
                catch
                {
                    // Ignore broken/dynamic assemblies and keep searching.
                }
            }

            return null;
        }
    }

    internal static class DADTankCameraCache
    {
        private static Player? _player;
        private static GameObject? _viewObject;

        public static bool Prefix(ref GameObject __result)
        {
            Player? player = Player.main;
            if (player == null)
                return true;

            if (!ReferenceEquals(player, _player) || _viewObject == null)
            {
                Transform? view = player.transform.Find("body/player_view");
                if (view == null)
                {
                    _player = null;
                    _viewObject = null;
                    return true;
                }

                _player = player;
                _viewObject = view.gameObject;
            }

            __result = _viewObject!;
            return false;
        }
    }
}
