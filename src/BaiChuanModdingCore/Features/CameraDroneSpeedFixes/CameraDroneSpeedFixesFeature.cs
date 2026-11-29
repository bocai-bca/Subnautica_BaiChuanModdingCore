using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Collections;
using HarmonyLib;
using BepInEx.Logging;
using UnityEngine;

namespace BaiChuanModdingCore.Features.CameraDroneSpeedFixes
{

    internal static class CameraDroneSpeedFixesFeature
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
                log?.LogWarning("[CameraDroneSpeedFixes] host unavailable");
                return;
            }

            host.StartCoroutine(Install(harmony, log));
        }

        private static IEnumerator Install(Harmony harmony, ManualLogSource log)
        {
            for (int attempt = 0; attempt < 120; attempt++)
            {
                if (AccessTools.TypeByName(
                        "CameraDroneSpeedUpgrade.SpeedFunctionality") != null &&
                    AccessTools.TypeByName(
                        "CameraDroneUpgrades.API.CameraDroneUpgrade") != null)
                {
                    SpeedFix.Install(harmony);
                    log?.LogInfo("[CameraDroneSpeedFixes] installed");
                    yield break;
                }

                yield return new WaitForSecondsRealtime(0.5f);
            }

            log?.LogWarning("[CameraDroneSpeedFixes] types not found");
        }
    }

    internal static class SpeedFix
    {
        private static Type _speedType;
        private static Type _upgradeType;
        private static FieldInfo _speedUpgradeField;
        private static PropertyInfo _cameraProperty;
        private static FieldInfo _equippedUpdateField;
        private static FieldInfo _activateField;
        private static FieldInfo _deactivateField;
        private static FieldInfo _keyField;
        private static FieldInfo _activeField;

        private sealed class FixInstance
        {
            public object Functionality;
            public object Upgrade;
            public bool CallbacksSet;

            public void SetUpCallbacks()
            {
                if (CallbacksSet || Upgrade == null)
                {
                    return;
                }

                _equippedUpdateField?.SetValue(Upgrade,
                    new Action(EquippedUpdate));
                _activateField?.SetValue(Upgrade, new Action(Activate));
                _deactivateField?.SetValue(Upgrade, new Action(Deactivate));
                _keyField?.SetValue(Upgrade, ReadKey());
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

            public SpeedBoostBehaviour EnsureBehaviour()
            {
                MapRoomCamera camera = GetCamera();
                return camera == null ? null : EnsureBehaviour(camera);
            }

            public SpeedBoostBehaviour EnsureBehaviour(MapRoomCamera camera)
            {
                if (camera == null)
                {
                    return null;
                }

                SpeedBoostBehaviour behaviour =
                    camera.GetComponent<SpeedBoostBehaviour>();
                if (behaviour == null)
                {
                    behaviour = camera.gameObject.AddComponent<SpeedBoostBehaviour>();
                }
                behaviour.Initialize(camera);
                return behaviour;
            }

            public void EquippedUpdate()
            {
                SpeedBoostBehaviour behaviour = EnsureBehaviour();
                if (behaviour != null)
                {
                    behaviour.MarkEquipped();
                }
            }

            public void Activate()
            {
                SpeedBoostBehaviour behaviour = EnsureBehaviour();
                if (behaviour != null)
                {
                    behaviour.Activate();
                }
            }

            public void Deactivate()
            {
                MapRoomCamera camera = GetCamera();
                if (camera == null)
                {
                    return;
                }

                SpeedBoostBehaviour behaviour =
                    camera.GetComponent<SpeedBoostBehaviour>();
                if (behaviour != null)
                {
                    behaviour.Deactivate();
                }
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

            Type speedType = AccessTools.TypeByName(
                "CameraDroneSpeedUpgrade.SpeedFunctionality");
            Type upgradeType = AccessTools.TypeByName(
                "CameraDroneUpgrades.API.CameraDroneUpgrade");
            if (speedType == null || upgradeType == null)
            {
                return;
            }

            MethodInfo setUp = AccessTools.Method(speedType, "SetUp");
            if (setUp == null)
            {
                return;
            }

            Initialize(speedType, upgradeType);
            harmony.Patch(setUp, prefix: new HarmonyMethod(
                typeof(SpeedFix).GetMethod(nameof(SetUpPrefix),
                    BindingFlags.Static | BindingFlags.NonPublic)));
            _installed = true;
        }

        internal static void Initialize(Type speedType, Type upgradeType)
        {
            _speedType = speedType;
            _upgradeType = upgradeType;
            _speedUpgradeField = AccessTools.Field(speedType, "upgrade");
            _cameraProperty = AccessTools.Property(upgradeType, "camera");
            _equippedUpdateField = AccessTools.Field(upgradeType, "equippedUpdate");
            _activateField = AccessTools.Field(upgradeType, "activate");
            _deactivateField = AccessTools.Field(upgradeType, "deactivate");
            _keyField = AccessTools.Field(upgradeType, "key");
            _activeField = AccessTools.Field(upgradeType, "active");
        }

        internal static bool SetUpPrefix(object __instance)
        {
            if (__instance == null)
            {
                return false;
            }

            FixInstance instance;
            if (!Instances.TryGetValue(__instance, out instance))
            {
                instance = new FixInstance { Functionality = __instance };
                Instances.Add(__instance, instance);
            }

            if (_speedUpgradeField != null)
            {
                instance.Upgrade = _speedUpgradeField.GetValue(__instance);
            }
            if (instance.Upgrade == null)
            {
                return false;
            }

            instance.SetUpCallbacks();
            instance.EnsureBehaviour();
            return false;
        }

        private static KeyCode ReadKey()
        {
            try
            {
                Type qmod = AccessTools.TypeByName("CameraDroneSpeedUpgrade.QMod");
                PropertyInfo configProperty = qmod?.GetProperty("config",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                object config = configProperty?.GetValue(null);
                if (config == null)
                {
                    return KeyCode.F;
                }

                FieldInfo keyField = config.GetType().GetField("speedKey",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                return keyField?.GetValue(config) is KeyCode key ? key : KeyCode.F;
            }
            catch
            {
                return KeyCode.F;
            }
        }
    }

    internal sealed class SpeedBoostBehaviour : MonoBehaviour
    {
        private const float Speed = 50f;
        private const float EnergyDrain = 0.5f;
        private const float EquippedTimeout = 0.5f;

        private static readonly FieldInfo WishDirField =
            AccessTools.Field(typeof(MapRoomCamera), "wishDir");
        private static readonly MethodInfo IsControlledMethod =
            AccessTools.Method(typeof(MapRoomCamera), "IsControlled");

        private static readonly FMODAsset SpeedStart =
            MakeAsset("event:/sub/cyclops/install_mod");
        private static readonly FMODAsset SpeedEnd =
            MakeAsset("event:/tools/battery_die");
        private static readonly FMODAsset LoopAsset =
            MakeAsset("event:/sub/cyclops/cyclops_loop_fast");

        private MapRoomCamera _camera;
        private bool _active;
        private float _lastEquipped;
        private FMOD_CustomLoopingEmitter _loop;

        internal void Initialize(MapRoomCamera camera)
        {
            _camera = camera;
        }

        internal void MarkEquipped()
        {
            _lastEquipped = Time.time;
        }

        internal void Activate()
        {
            if (_camera == null)
            {
                return;
            }

            _active = true;
            _lastEquipped = Time.time;
            EnsureLoop();
            _loop?.Play();
            Utils.PlayFMODAsset(SpeedStart, _camera.transform);
        }

        internal void Deactivate()
        {
            if (!_active && _loop == null)
            {
                return;
            }

            _active = false;
            _loop?.Stop();
            if (_camera != null)
            {
                Utils.PlayFMODAsset(SpeedEnd, _camera.transform);
            }
        }

        private void EnsureLoop()
        {
            if (_loop != null || _camera == null)
            {
                return;
            }

            _loop = _camera.gameObject.AddComponent<FMOD_CustomLoopingEmitter>();
            _loop.SetAsset(LoopAsset);
            _loop.followParent = true;
            _loop.restartOnPlay = false;
        }

        private void FixedUpdate()
        {
            if (!_active)
            {
                return;
            }

            if (_camera == null || !IsControlled(_camera) ||
                Time.time - _lastEquipped > EquippedTimeout)
            {
                Deactivate();
                return;
            }

            if (_camera.worldForces == null ||
                _camera.transform.position.y >= _camera.worldForces.waterDepth)
            {
                return;
            }

            if (_camera.energyMixin != null && GameModeUtils.RequiresPower())
            {
                if (!_camera.energyMixin.ConsumeEnergy(
                    EnergyDrain * Time.fixedDeltaTime))
                {
                    Deactivate();
                    return;
                }
            }

            if (_camera.rigidBody == null)
            {
                Deactivate();
                return;
            }

            Vector3 wish = WishDirField != null
                ? (Vector3)WishDirField.GetValue(_camera)
                : Vector3.zero;
            _camera.rigidBody.AddForce(
                _camera.transform.rotation * (Speed * wish),
                ForceMode.Acceleration);
        }

        private static bool IsControlled(MapRoomCamera camera)
        {
            if (IsControlledMethod == null)
            {
                return false;
            }

            try
            {
                return (bool)IsControlledMethod.Invoke(camera, null);
            }
            catch
            {
                return false;
            }
        }

        private void OnDestroy()
        {
            _loop?.Stop();
        }

        private static FMODAsset MakeAsset(string path)
        {
            FMODAsset asset = ScriptableObject.CreateInstance<FMODAsset>();
            asset.path = path;
            return asset;
        }
    }
}


