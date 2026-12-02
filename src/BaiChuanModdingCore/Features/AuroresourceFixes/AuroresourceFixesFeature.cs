using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BaiChuanModdingCore.Features.AuroresourceFixes
{
    /// <summary>
    /// Auroresource 性能补丁（并入核心，独立版保留在备份目录）。
    ///
    /// 只打两个现有方法：
    /// 1. GeyserMaterialSpawner.Update：把每帧 PrivateAccess.GetField 反射查找
    ///    替换成 Harmony FieldRef 直接字段访问；
    /// 2. FallingMaterialSystem.tick：把 countdown 为空时的每帧
    ///    Object.FindObjectOfType[uGUI_SunbeamCountdown] 替换成带缓存的查找。
    ///
    /// 不新增 Update/LateUpdate/FixedUpdate，不引用原 Mod 程序集。
    /// </summary>
    internal static class AuroresourceFixesFeature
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
                log?.LogWarning("[ARFix] host unavailable");
                return;
            }

            host.StartCoroutine(InstallWhenReady(harmony, log));
        }

        private static IEnumerator InstallWhenReady(Harmony harmony,
            ManualLogSource log)
        {
            // QModManager 的 QMod 可能晚于 BepInEx 插件加载，最多等 60 秒。
            for (int attempt = 0; attempt < 120; attempt++)
            {
                if (AccessTools.TypeByName(
                        "ReikaKalseki.Auroresource.GeyserMaterialSpawner") != null &&
                    AccessTools.TypeByName(
                        "ReikaKalseki.Auroresource.FallingMaterialSystem") != null)
                {
                    AuroresourceFix.Install(harmony, log);
                    yield break;
                }

                yield return new WaitForSecondsRealtime(0.5f);
            }

            log?.LogError("[ARFix] Auroresource not found after 60s; no patches applied.");
        }
    }

    internal static class AuroresourceFix
    {
        private static bool _installed;

        internal static void Install(Harmony harmony, ManualLogSource log)
        {
            if (_installed)
            {
                return;
            }

            Type geyserType = AccessTools.TypeByName(
                "ReikaKalseki.Auroresource.GeyserMaterialSpawner");
            Type fallingType = AccessTools.TypeByName(
                "ReikaKalseki.Auroresource.FallingMaterialSystem");

            if (geyserType == null || fallingType == null)
            {
                return;
            }

            MethodInfo update = AccessTools.Method(geyserType, "Update");
            MethodInfo tick = AccessTools.Method(fallingType, "tick",
                new[] { typeof(float), typeof(float) });

            if (update == null || tick == null)
            {
                log?.LogError("[ARFix] Auroresource types found, but Update/tick is missing; no patches applied.");
                _installed = true;
                return;
            }

            bool geyserPatched = false;
            bool tickPatched = false;

            try
            {
                MethodInfo transpiler = AccessTools.Method(
                    typeof(AuroresourcePatches), "GeyserTranspiler");
                harmony.Patch(update,
                    transpiler: new HarmonyMethod(transpiler));
                geyserPatched = AuroresourcePatches.GeyserReplaced;
            }
            catch (Exception ex)
            {
                log?.LogError("[ARFix] Geyser transpiler failed: " + ex);
            }

            try
            {
                MethodInfo transpiler = AccessTools.Method(
                    typeof(AuroresourcePatches), "TickTranspiler");
                harmony.Patch(tick,
                    transpiler: new HarmonyMethod(transpiler));
                tickPatched = AuroresourcePatches.TickReplaced;
            }
            catch (Exception ex)
            {
                log?.LogError("[ARFix] tick transpiler failed: " + ex);
            }

            _installed = true;
            log?.LogInfo("[ARFix] Auroresource found. geyser=" + geyserPatched +
                          " tick=" + tickPatched +
                          " geyserRef=" + (geyserPatched ? "FieldRef" : "none") +
                          " uiRetry=" + SunbeamUiCache.RetrySeconds + "s");

            if (!geyserPatched || !tickPatched)
            {
                log?.LogError("[ARFix] One or more transpilers did not replace the expected IL; check the log above.");
            }
        }
    }

    internal static class AuroresourcePatches
    {
        internal static bool GeyserReplaced;
        internal static bool TickReplaced;

        internal static IEnumerable<CodeInstruction> GeyserTranspiler(
            IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> codes = instructions.ToList();
            GeyserReplaced = false;

            for (int i = 0; i < codes.Count; i++)
            {
                if (codes[i].opcode != OpCodes.Call &&
                    codes[i].opcode != OpCodes.Callvirt)
                {
                    continue;
                }

                MethodInfo method = codes[i].operand as MethodInfo;
                if (method == null ||
                    method.DeclaringType == null ||
                    method.DeclaringType.FullName !=
                    "ReikaKalseki.Auroresource.PrivateAccess" ||
                    method.Name != "GetField")
                {
                    continue;
                }

                if (i < 1 || i + 1 >= codes.Count)
                {
                    continue;
                }

                CodeInstruction nameLoad = codes[i - 1];
                CodeInstruction unbox = codes[i + 1];
                if (nameLoad.opcode != OpCodes.Ldstr ||
                    (string)nameLoad.operand != "erupting" ||
                    unbox.opcode != OpCodes.Unbox_Any)
                {
                    continue;
                }

                Type unboxType = unbox.operand as Type;
                if (unboxType == null || unboxType != typeof(bool))
                {
                    continue;
                }

                // 这三个位置原始 IL 没有分支标签；有标签就放弃，避免破坏控制流。
                if (nameLoad.labels.Count > 0 || nameLoad.blocks.Count > 0 ||
                    unbox.labels.Count > 0 || unbox.blocks.Count > 0)
                {
                    continue;
                }

                MethodInfo helper = AccessTools.Method(
                    typeof(GeyserFastPath),
                    nameof(GeyserFastPath.GetErupting));
                if (helper == null)
                {
                    throw new MissingMethodException(
                        "GeyserFastPath.GetErupting(Geyser)");
                }

                CodeInstruction call = codes[i];
                CodeInstruction replacement = new CodeInstruction(
                    OpCodes.Call, helper);
                replacement.labels.AddRange(call.labels);
                replacement.blocks.AddRange(call.blocks);

                codes.RemoveAt(i - 1); // ldstr "erupting"
                i--;                   // call 现在位于 i
                codes[i] = replacement; // GetField -> GetErupting(Geyser)
                codes.RemoveAt(i + 1);  // unbox.any bool
                GeyserReplaced = true;
            }

            if (!GeyserReplaced)
            {
                throw new InvalidOperationException(
                    "GeyserMaterialSpawner.Update: expected PrivateAccess.GetField(geyser, \"erupting\") pattern was not found.");
            }

            return codes;
        }

        internal static IEnumerable<CodeInstruction> TickTranspiler(
            IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> codes = instructions.ToList();
            TickReplaced = false;

            MethodInfo helper = AccessTools.Method(
                typeof(SunbeamUiCache),
                nameof(SunbeamUiCache.Find));

            for (int i = 0; i < codes.Count; i++)
            {
                if (codes[i].opcode != OpCodes.Call &&
                    codes[i].opcode != OpCodes.Callvirt)
                {
                    continue;
                }

                MethodInfo method = codes[i].operand as MethodInfo;
                if (method == null ||
                    method.DeclaringType == null ||
                    method.DeclaringType.FullName != "UnityEngine.Object" ||
                    method.Name != "FindObjectOfType")
                {
                    continue;
                }

                CodeInstruction call = codes[i];
                CodeInstruction replacement = new CodeInstruction(
                    OpCodes.Call, helper);
                replacement.labels.AddRange(call.labels);
                replacement.blocks.AddRange(call.blocks);
                codes[i] = replacement;
                TickReplaced = true;
            }

            if (!TickReplaced)
            {
                throw new InvalidOperationException(
                    "FallingMaterialSystem.tick: expected Object.FindObjectOfType<uGUI_SunbeamCountdown>() call was not found.");
            }

            return codes;
        }
    }

    internal static class GeyserFastPath
    {
        private static readonly AccessTools.FieldRef<Geyser, bool> Erupting =
            AccessTools.FieldRefAccess<Geyser, bool>("erupting");

        public static bool GetErupting(Geyser geyser)
        {
            return Erupting(geyser);
        }
    }

    internal static class SunbeamUiCache
    {
        internal const float RetrySeconds = 0.5f;

        private static uGUI_SunbeamCountdown cached;
        private static float nextSearch;

        public static uGUI_SunbeamCountdown Find()
        {
            if (cached)
            {
                return cached;
            }

            uGUI_SunbeamCountdown main = uGUI_SunbeamCountdown.main;
            if (main)
            {
                cached = main;
                return main;
            }

            float now = Time.realtimeSinceStartup;
            if (now < nextSearch)
            {
                return null;
            }

            nextSearch = now + RetrySeconds;
            cached = UnityEngine.Object.FindObjectOfType<uGUI_SunbeamCountdown>();
            return cached;
        }
    }
}
