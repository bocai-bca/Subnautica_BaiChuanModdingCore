using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Collections;
using HarmonyLib;
using BepInEx.Logging;
using UnityEngine;

namespace BaiChuanModdingCore.Features.CameraDroneShieldFixes
{

    internal static class CameraDroneShieldFixesFeature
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
                log?.LogWarning("[CameraDroneShieldFixes] host unavailable");
                return;
            }

            host.StartCoroutine(Install(harmony, log));
        }

        private static IEnumerator Install(Harmony harmony, ManualLogSource log)
        {
            for (int attempt = 0; attempt < 120; attempt++)
            {
                if (AccessTools.TypeByName(
                        "CameraDroneShieldUpgrade.ShieldFunctionality") != null &&
                    AccessTools.TypeByName(
                        "CameraDroneUpgrades.API.CameraDroneUpgrade") != null)
                {
                    Patches.Install(harmony);
                    log?.LogInfo("[CameraDroneShieldFixes] installed");
                    yield break;
                }

                yield return new WaitForSecondsRealtime(0.5f);
            }

            log?.LogWarning("[CameraDroneShieldFixes] types not found");
        }
    }
    internal static class Patches
    {
        private static Type _shieldType;
        private static FieldInfo _shieldFXField;
        private static FieldInfo _sfxField;
        private static FieldInfo _goToIntensityField;
        private static FieldInfo _upgradeField;
        private static PropertyInfo _cameraProperty;

        private static AccessTools.FieldRef<object, MeshRenderer> _shieldFXRef;
        private static readonly ConditionalWeakTable<object, object> SetupDone =
            new ConditionalWeakTable<object, object>();


        internal static void Install(Harmony harmony)
        {
            _shieldType = AccessTools.TypeByName(
                "CameraDroneShieldUpgrade.ShieldFunctionality");
            Type upgradeType = AccessTools.TypeByName(
                "CameraDroneUpgrades.API.CameraDroneUpgrade");

            if (_shieldType == null || upgradeType == null)
            {
                Debug.LogError("[CDSFix] types not found");
                return;
            }

            _shieldFXField = AccessTools.Field(_shieldType, "shieldFX");
            _sfxField = AccessTools.Field(_shieldType, "sfx");
            _goToIntensityField = AccessTools.Field(_shieldType, "shieldGoToIntensity");
            _upgradeField = AccessTools.Field(_shieldType, "upgrade");
            _cameraProperty = AccessTools.Property(upgradeType, "camera");

            if (_shieldFXField != null)
            {
                try
                {
                    _shieldFXRef = AccessTools.FieldRefAccess<object, MeshRenderer>(
                        _shieldFXField);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[CDSFix] field ref failed: " + ex.Message);
                }
            }

            Patch(harmony, "SetUp", nameof(SetUpPrefix), nameof(SetUpPostfix));
            Patch(harmony, "OnSubPrefabLoaded", nameof(OnSubPrefabLoadedPrefix), null);
            Patch(harmony, "Update", nameof(UpdatePrefix), null);
            Patch(harmony, "Activate", nameof(ActivatePrefix), null);
            Patch(harmony, "Deactivate", nameof(DeactivatePrefix), null);
            Patch(harmony, "UnEquip", nameof(UnEquipPrefix), null);
        }

        private static void Patch(Harmony harmony, string method,
            string prefix, string postfix)
        {
            MethodInfo original = AccessTools.Method(_shieldType, method);
            if (original == null)
            {
                Debug.LogWarning("[CDSFix] missing " + method);
                return;
            }

            harmony.Patch(original,
                prefix == null ? null : new HarmonyMethod(
                    typeof(Patches).GetMethod(prefix,
                        BindingFlags.Static | BindingFlags.NonPublic)),
                postfix == null ? null : new HarmonyMethod(
                    typeof(Patches).GetMethod(postfix,
                        BindingFlags.Static | BindingFlags.NonPublic)));
        }

        private static bool SetUpPrefix(object __instance)
        {
            if (__instance == null)
                return false;

            if (SetupDone.TryGetValue(__instance, out _))
            {
                return false;
            }

            return true;
        }

        private static void SetUpPostfix(object __instance)
        {
            // Harmony still runs postfixes when a prefix returns false.
            // Do not add the same key twice, or the table throws
            // ArgumentException: Key already in the list.
            if (__instance != null && !SetupDone.TryGetValue(__instance, out _))
                SetupDone.Add(__instance, null);
        }

        private static bool OnSubPrefabLoadedPrefix(object __instance, GameObject prefab)
        {
            if (__instance == null || prefab == null)
                return false;

            MapRoomCamera camera = GetCamera(__instance);
            if (camera == null)
                return false;

            SubRoot sub = prefab.GetComponent<SubRoot>();
            return sub != null && sub.shieldFX != null;
        }

        private static bool UpdatePrefix(object __instance)
        {
            if (__instance == null || _shieldFXRef == null)
                return true;

            MeshRenderer fx;
            try
            {
                fx = _shieldFXRef(__instance);
            }
            catch
            {
                return true;
            }

            if (fx == null || fx.gameObject == null)
            {
                return false;
            }

            // Once the shield has faded out and been deactivated, skip
            // all material writes until Activate() enables it again.
            if (!fx.gameObject.activeSelf)
            {
                return false;
            }

            return true;
        }

        private static bool ActivatePrefix(object __instance)
        {
            if (__instance == null)
                return false;

            MeshRenderer fx = _shieldFXField != null
                ? _shieldFXField.GetValue(__instance) as MeshRenderer
                : null;
            if (fx == null || fx.gameObject == null)
            {
                return false;
            }

            FMOD_CustomEmitter sfx = _sfxField != null
                ? _sfxField.GetValue(__instance) as FMOD_CustomEmitter
                : null;
            if (sfx != null)
                sfx.Play();

            MapRoomCamera camera = GetCamera(__instance);
            if (camera == null)
            {
                return false;
            }

            // ShieldFunctionality is shared by every map-room camera.
            // SetUp only runs for the first camera, so the visual must be
            // re-parented to whichever camera is currently controlled.
            if (fx.transform.parent != camera.transform)
            {
                fx.transform.SetParent(camera.transform, false);
                fx.transform.localPosition = Vector3.zero;
                fx.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                fx.transform.localScale = new Vector3(0.5f, 0.5f, 0.5f);
            }

            fx.gameObject.SetActive(true);

            if (camera.liveMixin != null)
                camera.liveMixin.shielded = true;

            if (_goToIntensityField != null)
                _goToIntensityField.SetValue(__instance, 1f);

            return false;
        }

        private static bool DeactivatePrefix(object __instance)
        {
            if (__instance == null)
                return false;

            FMOD_CustomEmitter deactivateSfx = _sfxField != null
                ? _sfxField.GetValue(__instance) as FMOD_CustomEmitter
                : null;
            MapRoomCamera deactivateCamera = GetCamera(__instance);

            if (deactivateSfx != null)
                deactivateSfx.Stop();

            if (_goToIntensityField != null)
                _goToIntensityField.SetValue(__instance, 0f);

            if (deactivateCamera != null && deactivateCamera.liveMixin != null)
                deactivateCamera.liveMixin.shielded = false;

            return false;
        }

        private static bool UnEquipPrefix(object __instance)
        {
            if (__instance == null)
                return false;

            FMOD_CustomEmitter unequipSfx = _sfxField != null
                ? _sfxField.GetValue(__instance) as FMOD_CustomEmitter
                : null;
            MapRoomCamera unequipCamera = GetCamera(__instance);
            MeshRenderer unequipFx = _shieldFXField != null
                ? _shieldFXField.GetValue(__instance) as MeshRenderer
                : null;

            if (unequipSfx != null)
                unequipSfx.Stop();

            // Keep shieldFX alive for the next ControlCamera on the same
            // manager. Destroying it here makes the second camera session
            // permanently lose the shield because SetUp is not called again.
            if (unequipFx != null)
            {
                unequipFx.gameObject.SetActive(false);
            }

            if (_goToIntensityField != null)
                _goToIntensityField.SetValue(__instance, 0f);

            if (unequipCamera != null && unequipCamera.liveMixin != null)
                unequipCamera.liveMixin.shielded = false;

            return false;
        }

        private static MapRoomCamera GetCamera(object instance)
        {
            if (_upgradeField == null || _cameraProperty == null)
                return null;

            object upgrade = _upgradeField.GetValue(instance);
            if (upgrade == null)
                return null;

            return _cameraProperty.GetValue(upgrade, null) as MapRoomCamera;
        }
    }
}








