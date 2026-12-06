using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BaiChuanModdingCore.Features.DeExtinctionOptimizations
{
    /// <summary>
    /// DeExtinction optimization:
    /// skip redundant empty StopNibbling calls, restore the food Rigidbody's
    /// original kinematic state, and cache the two Animator bool writes in
    /// GulperBehaviour.Update.
    /// </summary>
    internal static class DeExtinctionOptimizationsFeature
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
                log?.LogWarning("[DeExtOpt] host unavailable");
                return;
            }

            host.StartCoroutine(InstallWhenReady(harmony));
        }

        private static IEnumerator InstallWhenReady(Harmony harmony)
        {
            Type? nibbleType = null;
            Type? gulperType = null;
            Type? safeAnimatorType = null;
            for (int attempt = 0; attempt < 120; attempt++)
            {
                nibbleType = FindType("DeExtinctionMod.Mono.ClownPincherNibble");
                gulperType = FindType("DeExtinctionMod.Mono.GulperBehaviour");
                safeAnimatorType = FindType("SafeAnimator");
                if (nibbleType != null && gulperType != null && safeAnimatorType != null)
                    break;

                nibbleType = null;
                gulperType = null;
                safeAnimatorType = null;
                yield return new WaitForSecondsRealtime(0.5f);
            }

            if (nibbleType == null || gulperType == null || safeAnimatorType == null)
            {
                _log?.LogWarning("[DeExtOpt] targets not found after 60s; skip.");
                yield break;
            }

            MethodInfo? startNibbling = AccessTools.Method(nibbleType, "StartNibbling");
            MethodInfo? stopNibbling = AccessTools.Method(nibbleType, "StopNibbling");
            MethodInfo? gulperUpdate = AccessTools.Method(gulperType, "Update");
            MethodInfo? safeSetBool = AccessTools.Method(safeAnimatorType, "SetBool",
                new[] { typeof(Animator), typeof(string), typeof(bool) });
            FieldInfo? eatingField = AccessTools.Field(nibbleType, "objectEating");
            FieldInfo? nibblingField = AccessTools.Field(nibbleType, "nibbling");
            if (startNibbling == null || stopNibbling == null || gulperUpdate == null
                || safeSetBool == null || eatingField == null || nibblingField == null)
            {
                _log?.LogWarning("[DeExtOpt] one or more methods/fields missing; skip.");
                yield break;
            }

            NibblePatch.ObjectEatingField = eatingField;
            NibblePatch.NibblingField = nibblingField;
            GulperPatch.SafeSetBool = safeSetBool;

            try
            {
                harmony.Patch(startNibbling,
                    prefix: new HarmonyMethod(typeof(NibblePatch), nameof(NibblePatch.StartPrefix)));
                harmony.Patch(stopNibbling,
                    prefix: new HarmonyMethod(typeof(NibblePatch), nameof(NibblePatch.StopPrefix)),
                    postfix: new HarmonyMethod(typeof(NibblePatch), nameof(NibblePatch.StopPostfix)));
                harmony.Patch(gulperUpdate,
                    transpiler: new HarmonyMethod(typeof(GulperPatch), nameof(GulperPatch.Transpiler)));

                _log?.LogInfo("[DeExtOpt] installed: nibble stop guard + kinematic restore + Gulper animator cache.");
            }
            catch (Exception exception)
            {
                _log?.LogError("[DeExtOpt] patch failed: " + exception);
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
                    // Ignore dynamic/broken assemblies and keep searching.
                }
            }

            return null;
        }
    }

    internal static class NibblePatch
    {
        internal static FieldInfo? ObjectEatingField;
        internal static FieldInfo? NibblingField;

        internal static bool StartPrefix(object __instance)
        {
            try
            {
                MonoBehaviour? nibble = __instance as MonoBehaviour;
                if (nibble == null || ObjectEatingField == null || NibblingField == null)
                    return true;

                GameObject? food = ObjectEatingField.GetValue(nibble) as GameObject;
                if (food == null)
                    return true;

                if ((bool)NibblingField.GetValue(nibble) && NibbleState.HasFood(nibble, food))
                    return false;

                // Capture before the original method runs: it flips isKinematic to true.
                NibbleState.Capture(nibble, food);
            }
            catch
            {
                // Never block the original method because of the optimization.
            }

            return true;
        }

        internal static bool StopPrefix(object __instance)
        {
            try
            {
                MonoBehaviour? nibble = __instance as MonoBehaviour;
                if (nibble == null || ObjectEatingField == null || NibblingField == null)
                    return true;

                bool nibbling = (bool)NibblingField.GetValue(nibble);
                GameObject? food = ObjectEatingField.GetValue(nibble) as GameObject;
                if (!nibbling && food == null && !NibbleState.Has(nibble))
                    return false;
            }
            catch
            {
                // Never block the original method because of the optimization.
            }

            return true;
        }

        internal static void StopPostfix(object __instance)
        {
            try
            {
                MonoBehaviour? nibble = __instance as MonoBehaviour;
                if (nibble != null)
                    NibbleState.Release(nibble);
            }
            catch
            {
                // Release is best-effort; the original method has already run.
            }
        }
    }

    internal static class NibbleState
    {
        private sealed class NibbleRecord
        {
            public Rigidbody? Body;
            public GameObject? Food;
            public NibbleCleanup? Cleanup;
        }

        private sealed class BodyRecord
        {
            public int RefCount;
            public bool OriginalKinematic;
        }

        private static readonly ConditionalWeakTable<MonoBehaviour, NibbleRecord> Records =
            new ConditionalWeakTable<MonoBehaviour, NibbleRecord>();

        private static readonly ConditionalWeakTable<Rigidbody, BodyRecord> Bodies =
            new ConditionalWeakTable<Rigidbody, BodyRecord>();

        internal static bool Has(MonoBehaviour nibble)
        {
            return Records.TryGetValue(nibble, out NibbleRecord? record) && record.Body != null;
        }

        internal static bool HasFood(MonoBehaviour nibble, GameObject food)
        {
            return Records.TryGetValue(nibble, out NibbleRecord? record)
                && record.Food == food
                && record.Body != null;
        }

        internal static void Capture(MonoBehaviour nibble, GameObject food)
        {
            Records.TryGetValue(nibble, out NibbleRecord? record);
            if (record != null && record.Food == food && record.Body != null)
            {
                EnsureCleanup(nibble, record);
                return;
            }

            Rigidbody? body = food.GetComponentInParent<Rigidbody>();
            if (body == null)
                return;

            if (record == null)
            {
                record = new NibbleRecord();
                Records.Add(nibble, record);
            }
            else if (record.Body == body)
            {
                record.Food = food;
                EnsureCleanup(nibble, record);
                return;
            }

            ReleaseBody(record);

            record.Body = body;
            record.Food = food;
            if (!Bodies.TryGetValue(body, out BodyRecord? bodyRecord))
            {
                bodyRecord = new BodyRecord
                {
                    OriginalKinematic = body.isKinematic
                };
                Bodies.Add(body, bodyRecord);
            }

            bodyRecord.RefCount++;
            body.isKinematic = true;
            EnsureCleanup(nibble, record);
        }

        internal static void Release(MonoBehaviour nibble)
        {
            if (!Records.TryGetValue(nibble, out NibbleRecord? record))
                return;

            Records.Remove(nibble);
            ReleaseBody(record);
        }

        private static void ReleaseBody(NibbleRecord record)
        {
            Rigidbody? body = record.Body;
            record.Body = null;
            record.Food = null;
            if (body == null)
                return;

            if (!Bodies.TryGetValue(body, out BodyRecord? bodyRecord))
                return;

            bodyRecord.RefCount--;
            if (bodyRecord.RefCount > 0)
                return;

            body.isKinematic = bodyRecord.OriginalKinematic;
            Bodies.Remove(body);
        }

        private static void EnsureCleanup(MonoBehaviour nibble, NibbleRecord record)
        {
            if (record.Cleanup != null)
                return;

            NibbleCleanup? cleanup = nibble.GetComponent<NibbleCleanup>();
            if (cleanup == null)
            {
                cleanup = nibble.gameObject.AddComponent<NibbleCleanup>();
                cleanup.Nibble = nibble;
            }

            record.Cleanup = cleanup;
        }
    }

    public sealed class NibbleCleanup : MonoBehaviour
    {
        public MonoBehaviour? Nibble;

        private void OnDisable()
        {
            if (Nibble != null)
                NibbleState.Release(Nibble);
        }

        private void OnDestroy()
        {
            if (Nibble != null)
                NibbleState.Release(Nibble);
        }
    }

    internal static class GulperPatch
    {
        internal static MethodInfo? SafeSetBool;

        private sealed class AnimatorState
        {
            public int LastSub = -1;
            public int LastExo = -1;
        }

        private static readonly ConditionalWeakTable<Animator, AnimatorState> States =
            new ConditionalWeakTable<Animator, AnimatorState>();

        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo? cached = AccessTools.Method(typeof(GulperPatch), nameof(SetBoolCached),
                new[] { typeof(Animator), typeof(string), typeof(bool) });
            if (cached == null)
            {
                foreach (CodeInstruction instruction in instructions)
                    yield return instruction;
                yield break;
            }

            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.operand is MethodInfo operand
                    && operand == SafeSetBool
                    && (instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt))
                {
                    instruction.operand = cached;
                }

                // Keep the iterator semantics: return one instruction at a time.
                yield return instruction;
            }
        }

        public static void SetBoolCached(Animator animator, string parameter, bool value)
        {
            if (animator == null)
                return;

            if (parameter != "sub_attack" && parameter != "exo_attack")
            {
                animator.SetBool(parameter, value);
                return;
            }

            if (!States.TryGetValue(animator, out AnimatorState? state))
            {
                state = new AnimatorState();
                States.Add(animator, state);
            }

            int desired = value ? 1 : 0;
            int previous = parameter == "sub_attack" ? state.LastSub : state.LastExo;
            if (previous == desired)
                return;

            if (parameter == "sub_attack")
                state.LastSub = desired;
            else
                state.LastExo = desired;

            animator.SetBool(parameter, value);
        }
    }
}
