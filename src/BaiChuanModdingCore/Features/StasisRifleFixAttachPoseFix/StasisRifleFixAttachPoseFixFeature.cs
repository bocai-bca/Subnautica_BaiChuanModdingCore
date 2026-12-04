using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BaiChuanModdingCore.Features.StasisRifleFixAttachPoseFix
{
    internal static class StasisRifleFixAttachPoseFixFeature
    {
        private static ManualLogSource? _log;
        private static MonoBehaviour? _host;
        private static Harmony? _harmony;
        private static FieldInfo? _sphereField;
        private static FieldInfo? _targetsField;
        private static MethodInfo? _isAttachedMethod;
        private static bool _started;
        private static bool _installed;
        private static bool _loggedFirstFix;
        private static bool _loggedRealStasis;
        private static int _fixedFrames;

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
            Type? patchType = null;
            for (int i = 0; i < 120 && patchType == null; i++)
            {
                patchType = FindHostPatchType();
                if (patchType == null)
                    yield return new WaitForSecondsRealtime(0.5f);
            }

            if (patchType == null)
            {
                _log?.LogWarning("[StasisPoseFix] StasisRifleFix creature patch not found; skip.");
                yield break;
            }

            try
            {
                MethodInfo? postfix = patchType.GetMethod("ScheduledUpdate_Postfix",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (postfix == null)
                {
                    _log?.LogWarning("[StasisPoseFix] ScheduledUpdate_Postfix not found; skip.");
                    yield break;
                }

                _sphereField = typeof(StasisRifle).GetField("sphere",
                    BindingFlags.Static | BindingFlags.NonPublic);
                _targetsField = typeof(StasisSphere).GetField("targets",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                _isAttachedMethod = typeof(AttachToVehicle).GetMethod("IsAttached",
                    BindingFlags.Instance | BindingFlags.NonPublic);

                if (_sphereField == null || _targetsField == null || _isAttachedMethod == null)
                {
                    _log?.LogWarning("[StasisPoseFix] Stasis fields not found; skip.");
                    yield break;
                }

                MethodInfo? prefix = typeof(StasisRifleFixAttachPoseFixFeature).GetMethod(
                    "ScheduledUpdatePrefix", BindingFlags.Static | BindingFlags.NonPublic);
                if (prefix == null)
                {
                    _log?.LogWarning("[StasisPoseFix] prefix method not found; skip.");
                    yield break;
                }

                _harmony!.Patch(postfix, prefix: new HarmonyMethod(prefix));
                _installed = true;
                _log?.LogInfo("[StasisPoseFix] installed: attached creatures are not treated as stasis-frozen.");
            }
            catch (Exception ex)
            {
                _log?.LogError("[StasisPoseFix] install failed: " + ex);
            }
        }

        private static Type? FindHostPatchType()
        {
            Type? type = Type.GetType(
                "StasisRifleFix.StasisFreezeFixMod+Creature_Patch, StasisRifleFix", false);
            if (type != null)
                return type;

            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Assembly asm = assemblies[i];
                if (asm == null || asm.GetName().Name != "StasisRifleFix")
                    continue;

                type = asm.GetType("StasisRifleFix.StasisFreezeFixMod+Creature_Patch", false);
                if (type != null)
                    return type;
            }

            return null;
        }

        private static bool ScheduledUpdatePrefix(Creature __0)
        {
            if (!_installed)
                return true;

            try
            {
                if (__0 == null)
                    return true;

                AttachToVehicle? attach = __0.GetComponent<AttachToVehicle>();
                if (attach == null)
                    return true;

                Rigidbody? rb = __0.GetComponentInChildren<Rigidbody>();
                if (rb == null || !rb.isKinematic)
                    return true;

                if (IsInRealStasis(rb))
                {
                    if (!_loggedRealStasis)
                    {
                        _loggedRealStasis = true;
                        _log?.LogInfo("[StasisPoseFix] real stasis target detected; host logic preserved.");
                    }
                    return true;
                }

                if (!IsAttached(attach))
                    return true;

                Animator? animator = __0.GetAnimator();
                if (animator != null && !animator.enabled)
                    animator.enabled = true;

                _fixedFrames++;
                if (!_loggedFirstFix)
                {
                    _loggedFirstFix = true;
                    _log?.LogInfo("[StasisPoseFix] skipped false freeze for attached " + __0.name + ".");
                }

                return false;
            }
            catch (Exception ex)
            {
                _log?.LogWarning("[StasisPoseFix] prefix failed safely: " + ex.Message);
                return true;
            }
        }

        private static bool IsInRealStasis(Rigidbody rb)
        {
            try
            {
                if (_sphereField == null || _targetsField == null)
                    return false;

                StasisSphere? sphere = _sphereField.GetValue(null) as StasisSphere;
                if (sphere == null)
                    return false;

                List<Rigidbody>? targets = _targetsField.GetValue(sphere) as List<Rigidbody>;
                return targets != null && targets.Contains(rb);
            }
            catch
            {
                return false;
            }
        }

        private static bool IsAttached(AttachToVehicle attach)
        {
            try
            {
                if (_isAttachedMethod == null)
                    return false;

                return (bool)_isAttachedMethod.Invoke(attach, null);
            }
            catch
            {
                return false;
            }
        }
    }
}
