using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Collections;
using HarmonyLib;
using BepInEx.Logging;
using UnityEngine;

namespace BaiChuanModdingCore.Features.CameraDroneStasisFixes
{

    internal static class CameraDroneStasisFixesFeature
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
                log?.LogWarning("[CameraDroneStasisFixes] host unavailable");
                return;
            }

            host.StartCoroutine(Install(harmony, log));
        }

        private static IEnumerator Install(Harmony harmony, ManualLogSource log)
        {
            for (int attempt = 0; attempt < 120; attempt++)
            {
                if (AccessTools.TypeByName(
                        "CameraDroneStasisUpgrade.StasisFunctionality") != null &&
                    AccessTools.TypeByName(
                        "CameraDroneUpgrades.API.CameraDroneUpgrade") != null)
                {
                    StasisFix.Install(harmony);
                    log?.LogInfo("[CameraDroneStasisFixes] installed");
                    yield break;
                }

                yield return new WaitForSecondsRealtime(0.5f);
            }

            log?.LogWarning("[CameraDroneStasisFixes] types not found");
        }
    }

    internal static class StasisFix
    {
        private static FieldInfo _upgradeField;
        private static PropertyInfo _cameraProperty;
        private static FieldInfo _activateField;
        private static FieldInfo _deactivateField;
        private static FieldInfo _keyField;
        private static FieldInfo _nameField;
        private static FieldInfo _sphereField;
        private static MethodInfo _enableField;

        private sealed class FixInstance
        {
            public object Upgrade;
            public bool CallbacksSet;
            public float NextShot;

            public void SetUpCallbacks()
            {
                if (CallbacksSet || Upgrade == null)
                {
                    return;
                }

                _activateField?.SetValue(Upgrade, new Action(Activate));
                _deactivateField?.SetValue(Upgrade, new Action(Deactivate));
                _keyField?.SetValue(Upgrade, ReadKey());
                _nameField?.SetValue(Upgrade, "DroneStasisUpgrade");
                CallbacksSet = true;
            }

            public MapRoomCamera GetCamera()
            {
                if (Upgrade == null || _cameraProperty == null)
                {
                    return null;
                }
                return _cameraProperty.GetValue(Upgrade, null) as MapRoomCamera;
            }

            public void Activate()
            {
                if (Time.time < NextShot)
                {
                    return;
                }

                MapRoomCamera camera = GetCamera();
                if (camera == null)
                {
                    return;
                }

                StasisSphere sphere = GetSphere();
                if (sphere == null)
                {
                    Debug.LogWarning("[CDStasisFix] stasis sphere unavailable");
                    return;
                }

                if (GameModeUtils.RequiresPower())
                {
                    if (camera.energyMixin == null ||
                        camera.energyMixin.charge < 3f)
                    {
                        return;
                    }
                    camera.energyMixin.ConsumeEnergy(3f);
                }

                sphere.Shoot(camera.transform.position,
                    camera.transform.rotation, 0.5f, 0.5f, 1f);
                _enableField?.Invoke(sphere, null);
                NextShot = Time.time + 0.5f;
            }

            public void Deactivate()
            {
                // Deactivation must not fire another sphere.
            }
        }

        private static readonly ConditionalWeakTable<object, FixInstance> Instances =
            new ConditionalWeakTable<object, FixInstance>();

        private static bool _installed;

        internal static void Install(Harmony harmony)
        {
            if (_installed)
            {
                return;
            }

            Type stasisType = AccessTools.TypeByName(
                "CameraDroneStasisUpgrade.StasisFunctionality");
            Type upgradeType = AccessTools.TypeByName(
                "CameraDroneUpgrades.API.CameraDroneUpgrade");
            if (stasisType == null || upgradeType == null)
            {
                return;
            }

            MethodInfo setUp = AccessTools.Method(stasisType, "SetUp");
            if (setUp == null)
            {
                return;
            }

            Initialize(stasisType, upgradeType);
            harmony.Patch(setUp, prefix: new HarmonyMethod(
                typeof(StasisFix).GetMethod(nameof(SetUpPrefix),
                    BindingFlags.Static | BindingFlags.NonPublic)));
            _installed = true;
        }

        internal static void Initialize(Type stasisType, Type upgradeType)
        {
            _upgradeField = AccessTools.Field(stasisType, "upgrade");
            _cameraProperty = AccessTools.Property(upgradeType, "camera");
            _activateField = AccessTools.Field(upgradeType, "activate");
            _deactivateField = AccessTools.Field(upgradeType, "deactivate");
            _keyField = AccessTools.Field(upgradeType, "key");
            _nameField = AccessTools.Field(upgradeType, "name");
            _sphereField = AccessTools.Field(typeof(StasisRifle), "sphere");
            _enableField = AccessTools.Method(typeof(StasisSphere), "EnableField");
        }

        internal static bool SetUpPrefix(object __instance)
        {
            if (__instance == null || _upgradeField == null)
            {
                return false;
            }

            FixInstance instance;
            if (!Instances.TryGetValue(__instance, out instance))
            {
                instance = new FixInstance();
                Instances.Add(__instance, instance);
            }

            instance.Upgrade = _upgradeField.GetValue(__instance);
            instance.SetUpCallbacks();
            return false;
        }

        private static StasisSphere GetSphere()
        {
            StasisSphere sphere = _sphereField?.GetValue(null) as StasisSphere;
            if (sphere != null)
            {
                return sphere;
            }

            GameObject prefab = CraftData.GetPrefabForTechType(TechType.StasisRifle);
            if (prefab == null)
            {
                return null;
            }

            StasisRifle rifle = prefab.GetComponent<StasisRifle>();
            if (rifle != null)
            {
                rifle.Awake();
            }

            return _sphereField?.GetValue(null) as StasisSphere;
        }

        private static KeyCode ReadKey()
        {
            try
            {
                Type qmod = AccessTools.TypeByName(
                    "CameraDroneStasisUpgrade.QMod");
                PropertyInfo configProperty = qmod?.GetProperty("config",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                object config = configProperty?.GetValue(null);
                if (config == null)
                {
                    return KeyCode.F;
                }

                FieldInfo keyField = config.GetType().GetField("stasisKey",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                return keyField?.GetValue(config) is KeyCode key ? key : KeyCode.F;
            }
            catch
            {
                return KeyCode.F;
            }
        }
    }
}


