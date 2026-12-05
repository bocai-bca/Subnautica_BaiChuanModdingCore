using System;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace BaiChuanModdingCore.Features.CyclopsLaserCannonOptimizations
{
    /// <summary>
    /// CyclopsLaserCannonModule runtime fixes:
    /// - cache CannonControl.powerRelay instead of GetComponent every frame;
    /// - skip HUD text writes when source/target text is unchanged;
    /// - replace the per-frame damage loop with one fixed 56250 hit per shot,
    ///   while leaving the original beam, target selection and AddForce intact.
    /// </summary>
    internal static class CyclopsLaserCannonOptimizationsFeature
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
                log?.LogWarning("[CLCOpt] host unavailable");
                return;
            }

            host.StartCoroutine(InstallWhenReady(harmony));
        }

        private static IEnumerator InstallWhenReady(Harmony harmony)
        {
            Type controlType = null;
            Type cameraType = null;

            for (int attempt = 0; attempt < 120; attempt++)
            {
                controlType = FindType("CyclopsLaserCannonModule.CannonControl");
                cameraType = FindType("CyclopsLaserCannonModule.CannonCamera");
                if (controlType != null && cameraType != null)
                    break;

                yield return new WaitForSecondsRealtime(0.5f);
            }

            if (controlType == null || cameraType == null)
            {
                _log?.LogWarning("[CLCOpt] CyclopsLaserCannonModule not found after 60s; skip.");
                yield break;
            }

            CyclopsLaserCannonOptimizationPatches.Install(harmony, controlType, cameraType, _log);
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
                    // Ignore broken assemblies and keep searching.
                }
            }

            return null;
        }
    }

    internal static class CyclopsLaserCannonOptimizationPatches
    {
        private const float FixedShotDamage = 56250f;

        private static readonly ConditionalWeakTable<object, RelayCache> RelayCaches =
            new ConditionalWeakTable<object, RelayCache>();
        private static readonly ConditionalWeakTable<object, HudCache> HudCaches =
            new ConditionalWeakTable<object, HudCache>();
        private static readonly ConditionalWeakTable<object, ShotState> DamageStates =
            new ConditionalWeakTable<object, ShotState>();

        private static FieldInfo _rootField;
        private static FieldInfo _controlField;
        private static FieldInfo _sourcePowerField;
        private static FieldInfo _sourceDepthField;
        private static FieldInfo _targetPowerField;
        private static FieldInfo _targetDepthField;
        private static FieldInfo _isShootField;
        private static FieldInfo _fireRateField;
        private static bool _installed;

        internal static void Install(Harmony harmony, Type controlType, Type cameraType,
            ManualLogSource log)
        {
            if (_installed)
                return;

            _rootField = AccessTools.Field(controlType, "This_Cyclops_Root");
            _controlField = AccessTools.Field(cameraType, "control_instance");
            _sourcePowerField = AccessTools.Field(controlType, "PowerText");
            _sourceDepthField = AccessTools.Field(controlType, "DepthText");
            _targetPowerField = AccessTools.Field(cameraType, "PowerText");
            _targetDepthField = AccessTools.Field(cameraType, "DepthText");
            _isShootField = AccessTools.Field(controlType, "isShoot");
            _fireRateField = AccessTools.Field(controlType, "fireRate");

            MethodInfo relayGetter = AccessTools.Method(controlType, "get_powerRelay");
            MethodInfo setPower = AccessTools.Method(cameraType, "SetPowerText", Type.EmptyTypes);
            MethodInfo setDepth = AccessTools.Method(cameraType, "SetDepthText", Type.EmptyTypes);
            MethodInfo addDamage = AccessTools.Method(controlType, "AddDamageToTarget",
                new[] { typeof(GameObject) });

            if (relayGetter == null || setPower == null || setDepth == null || addDamage == null
                || _rootField == null || _controlField == null
                || _sourcePowerField == null || _sourceDepthField == null
                || _targetPowerField == null || _targetDepthField == null
                || _isShootField == null || _fireRateField == null)
            {
                log?.LogError("[CLCOpt] reflection targets incomplete; skip.");
                return;
            }

            try
            {
                harmony.Patch(relayGetter,
                    prefix: new HarmonyMethod(AccessTools.Method(
                        typeof(CyclopsLaserCannonOptimizationPatches), "PowerRelayPrefix")));

                harmony.Patch(setPower,
                    prefix: new HarmonyMethod(AccessTools.Method(
                        typeof(CyclopsLaserCannonOptimizationPatches), "SetPowerTextPrefix")),
                    postfix: new HarmonyMethod(AccessTools.Method(
                        typeof(CyclopsLaserCannonOptimizationPatches), "SetPowerTextPostfix")));

                harmony.Patch(setDepth,
                    prefix: new HarmonyMethod(AccessTools.Method(
                        typeof(CyclopsLaserCannonOptimizationPatches), "SetDepthTextPrefix")),
                    postfix: new HarmonyMethod(AccessTools.Method(
                        typeof(CyclopsLaserCannonOptimizationPatches), "SetDepthTextPostfix")));

                harmony.Patch(addDamage,
                    prefix: new HarmonyMethod(AccessTools.Method(
                        typeof(CyclopsLaserCannonOptimizationPatches), "AddDamagePrefix")));

                _installed = true;
                log?.LogInfo("[CLCOpt] installed: PowerRelay cached; HUD text cached; fixed 56250 damage per shot.");
            }
            catch (Exception ex)
            {
                log?.LogError("[CLCOpt] patch failed: " + ex);
            }
        }

        private static bool AddDamagePrefix(object __instance, GameObject gameObject)
        {
            try
            {
                if (gameObject == null)
                    return false;

                if (!(bool)_isShootField.GetValue(__instance))
                    return true;

                ShotState state = DamageStates.GetOrCreateValue(__instance);
                float fireRate = (float)_fireRateField.GetValue(__instance);
                if (fireRate < 0.1f)
                    fireRate = 0.1f;

                if (Time.time < state.NextDamageTime)
                    return false;

                Vector3 position = gameObject.transform.position;
                bool applied = false;
                LiveMixin live = gameObject.GetComponent<LiveMixin>();
                if (live == null)
                    live = Utils.FindEnabledAncestorWithComponent<LiveMixin>(gameObject);

                if (live != null && live.IsAlive())
                {
                    live.TakeDamage(FixedShotDamage, position, DamageType.Normal, null);
                    applied = true;
                }
                else if (gameObject.GetComponent<BreakableResource>() != null)
                {
                    gameObject.SendMessage("BreakIntoResources", null, SendMessageOptions.DontRequireReceiver);
                    applied = true;
                }

                if (applied)
                    state.NextDamageTime = Time.time + fireRate;

                return false;
            }
            catch
            {
                // On unexpected state let the original damage path run.
                return true;
            }
        }

        private static bool PowerRelayPrefix(object __instance, ref PowerRelay __result)
        {
            try
            {
                if (!GameModeUtils.RequiresPower())
                {
                    __result = null;
                    return false;
                }

                GameObject root = _rootField.GetValue(__instance) as GameObject;
                if (root == null)
                {
                    __result = null;
                    return false;
                }

                RelayCache cache = RelayCaches.GetOrCreateValue(__instance);
                if (cache.Root != root || cache.Relay == null)
                {
                    cache.Root = root;
                    cache.Relay = root.GetComponent<PowerRelay>();
                }

                __result = cache.Relay;
                return false;
            }
            catch
            {
                return true;
            }
        }

        private static bool SetPowerTextPrefix(object __instance)
        {
            return SetTextPrefix(__instance, true);
        }

        private static void SetPowerTextPostfix(object __instance)
        {
            SetTextPostfix(__instance, true);
        }

        private static bool SetDepthTextPrefix(object __instance)
        {
            return SetTextPrefix(__instance, false);
        }

        private static void SetDepthTextPostfix(object __instance)
        {
            SetTextPostfix(__instance, false);
        }

        private static bool SetTextPrefix(object camera, bool power)
        {
            try
            {
                object control = _controlField.GetValue(camera);
                Text target = (power ? _targetPowerField : _targetDepthField).GetValue(camera) as Text;
                if (control == null || target == null)
                    return true;

                HudCache cache = HudCaches.GetOrCreateValue(camera);
                Text source = power ? cache.PowerSource : cache.DepthSource;
                if (source == null)
                {
                    GameObject sourceObject = (power ? _sourcePowerField : _sourceDepthField)
                        .GetValue(control) as GameObject;
                    if (sourceObject == null)
                        return true;

                    source = sourceObject.GetComponent<Text>();
                    if (source == null)
                        return true;

                    if (power)
                        cache.PowerSource = source;
                    else
                        cache.DepthSource = source;
                }

                string text = source.text;
                string last = power ? cache.LastPower : cache.LastDepth;
                if (text == last && target.text == text)
                    return false;
            }
            catch
            {
                // Fall through to the original HUD update.
            }

            return true;
        }

        private static void SetTextPostfix(object camera, bool power)
        {
            try
            {
                HudCache cache = HudCaches.GetOrCreateValue(camera);
                if (power)
                    cache.LastPower = cache.PowerSource != null ? cache.PowerSource.text : null;
                else
                    cache.LastDepth = cache.DepthSource != null ? cache.DepthSource.text : null;
            }
            catch
            {
            }
        }

        private sealed class RelayCache
        {
            public GameObject Root;
            public PowerRelay Relay;
        }

        private sealed class HudCache
        {
            public Text PowerSource;
            public Text DepthSource;
            public string LastPower;
            public string LastDepth;
        }

        private sealed class ShotState
        {
            public float NextDamageTime;
        }
    }
}
