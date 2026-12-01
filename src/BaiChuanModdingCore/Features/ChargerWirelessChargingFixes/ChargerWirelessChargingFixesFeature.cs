using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BaiChuanModdingCore.Features.ChargerWirelessChargingFixes
{
    internal static class ChargerWirelessChargingFixesFeature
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
                log?.LogWarning("[CWCFix] host unavailable");
                return;
            }

            host.StartCoroutine(InstallWhenReady(harmony, log));
        }

        private static IEnumerator InstallWhenReady(Harmony harmony,
            ManualLogSource log)
        {
            // QModManager 的 QMod 可能比 BepInEx 核心插件晚加载，最多等 60 秒。
            for (int attempt = 0; attempt < 120; attempt++)
            {
                if (AccessTools.TypeByName(
                        "ChargerWirelessCharging.Patches.Player_FixedUpdate_Patch") != null &&
                    AccessTools.TypeByName(
                        "ChargerWirelessCharging.Mono.WirelessChargerMonoObject") != null)
                {
                    ChargerWirelessChargingFix.Install(harmony, log);
                    yield break;
                }

                yield return new WaitForSecondsRealtime(0.5f);
            }

            log?.LogError("[CWCFix] ChargerWirelessCharging not found after 60s; no patches applied.");
        }
    }

    internal static class ChargerWirelessChargingFix
    {
        /// <summary>
        /// 原版每物理帧（约 50Hz）全背包扫描；这里限制为 10Hz。
        /// 100ms 的列表刷新延迟对无线充电无感，但把扫描次数降到原来的 1/5。
        /// </summary>
        internal const float ScanInterval = 0.1f;

        private static ManualLogSource _log;
        private static bool _installed;
        private static float _nextScan;
        private static bool _allowedTechReplaced;

        private static readonly PropertyInfo AllowedTechProperty =
            typeof(Charger).GetProperty("allowedTech",
                BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly Dictionary<Type, HashSet<TechType>> AllowedTechCache =
            new Dictionary<Type, HashSet<TechType>>();

        private static readonly HashSet<Type> AllowedTechFailureLogged =
            new HashSet<Type>();

        private static readonly HashSet<TechType> EmptyAllowedTech =
            new HashSet<TechType>();

        internal static void Install(Harmony harmony, ManualLogSource log)
        {
            if (_installed)
            {
                return;
            }

            _log = log;

            Type patchType = AccessTools.TypeByName(
                "ChargerWirelessCharging.Patches.Player_FixedUpdate_Patch");
            Type chargerType = AccessTools.TypeByName(
                "ChargerWirelessCharging.Mono.WirelessChargerMonoObject");
            if (patchType == null || chargerType == null)
            {
                return;
            }

            MethodInfo postFix = AccessTools.Method(patchType, "PostFix");
            MethodInfo update = AccessTools.Method(chargerType, "Update");
            if (postFix == null || update == null)
            {
                _log?.LogError("[CWCFix] Types found but PostFix/Update missing; no patches applied.");
                _installed = true;
                return;
            }

            bool throttlePatched = false;
            bool allowedTechPatched = false;

            try
            {
                MethodInfo prefix = typeof(ChargerWirelessChargingFix).GetMethod(
                    nameof(ThrottlePrefix),
                    BindingFlags.Static | BindingFlags.NonPublic);

                harmony.Patch(postFix, prefix: new HarmonyMethod(prefix));
                throttlePatched = true;
            }
            catch (Exception ex)
            {
                _log?.LogError("[CWCFix] Throttle patch failed: " + ex);
            }

            try
            {
                MethodInfo transpiler = typeof(ChargerWirelessChargingFix).GetMethod(
                    nameof(AllowedTechTranspiler),
                    BindingFlags.Static | BindingFlags.NonPublic);

                harmony.Patch(update,
                    transpiler: new HarmonyMethod(transpiler));
                allowedTechPatched = true;
            }
            catch (Exception ex)
            {
                _log?.LogError("[CWCFix] allowedTech transpiler patch failed: " + ex);
            }

            _installed = true;
            bool allowedTechFixed = allowedTechPatched && _allowedTechReplaced;
            _log?.LogInfo("[CWCFix] ChargerWirelessCharging found. throttle=" +
                          throttlePatched + " allowedTech=" + allowedTechFixed +
                          " scanInterval=" + ScanInterval + "s");

            if (!allowedTechFixed)
            {
                _log?.LogError("[CWCFix] P0 allowedTech transpiler did not replace the call; check the log above.");
            }
        }

        /// <summary>
        /// 挂在原 Mod 的 Player_FixedUpdate_Patch.PostFix 前面。
        /// 返回 false 时跳过原 PostFix，达到节流目的；返回 true 时按原逻辑完整重建列表。
        /// </summary>
        internal static bool ThrottlePrefix()
        {
            float now = Time.time;
            if (now < _nextScan)
            {
                return false;
            }

            _nextScan = now + ScanInterval;
            return true;
        }

        /// <summary>
        /// 替代原先对 protected Charger.allowedTech 的直接 callvirt。
        /// 按 Charger 实际类型缓存一次 HashSet，之后只做字典查找。
        /// </summary>
        internal static HashSet<TechType> GetAllowedTech(Charger charger)
        {
            if (charger == null)
            {
                return EmptyAllowedTech;
            }

            Type type = charger.GetType();
            HashSet<TechType> allowed;
            if (AllowedTechCache.TryGetValue(type, out allowed))
            {
                return allowed;
            }

            try
            {
                if (AllowedTechProperty == null)
                {
                    throw new MissingMemberException(
                        typeof(Charger).FullName, "allowedTech");
                }

                allowed = (HashSet<TechType>)AllowedTechProperty.GetValue(charger, null);
            }
            catch (Exception ex)
            {
                // 不缓存失败结果，避免一次瞬时失败永久关闭无线充电。
                if (AllowedTechFailureLogged.Add(type))
                {
                    _log?.LogError("[CWCFix] allowedTech reflection failed for " +
                                   type.FullName + ": " + ex);
                }
                return EmptyAllowedTech;
            }

            if (allowed == null)
            {
                allowed = EmptyAllowedTech;
            }

            AllowedTechCache[type] = allowed;
            return allowed;
        }

        /// <summary>
        /// 把 WirelessChargerMonoObject.Update 里的
        /// callvirt Charger::get_allowedTech() 替换成静态辅助方法。
        /// protected getter 的访问检查在 JIT 时发生，必须在 IL 层绕开。
        /// </summary>
        internal static IEnumerable<CodeInstruction> AllowedTechTranspiler(
            IEnumerable<CodeInstruction> instructions)
        {
            _allowedTechReplaced = false;
            MethodInfo getter = AccessTools.PropertyGetter(
                typeof(Charger), "allowedTech");
            MethodInfo helper = typeof(ChargerWirelessChargingFix).GetMethod(
                nameof(GetAllowedTech),
                BindingFlags.Static | BindingFlags.NonPublic);

            if (getter == null || helper == null)
            {
                _log?.LogError("[CWCFix] allowedTech getter/helper not found; P0 left unpatched.");
                foreach (CodeInstruction original in instructions)
                {
                    yield return original;
                }
                yield break;
            }

            int replaced = 0;
            foreach (CodeInstruction instruction in instructions)
            {
                MethodInfo operand = instruction.operand as MethodInfo;
                bool isAllowedTechCall =
                    (instruction.opcode == OpCodes.Call ||
                     instruction.opcode == OpCodes.Callvirt) &&
                    operand != null && operand.Equals(getter);

                if (isAllowedTechCall)
                {
                    CodeInstruction replacement =
                        new CodeInstruction(OpCodes.Call, helper);
                    // 保留原指令的标签/异常块，避免未来方法带分支时 IL 失效。
                    replacement.labels.AddRange(instruction.labels);
                    replacement.blocks.AddRange(instruction.blocks);
                    yield return replacement;
                    replaced++;
                }
                else
                {
                    yield return instruction;
                }
            }

            _allowedTechReplaced = replaced > 0;

            if (replaced == 0)
            {
                _log?.LogError("[CWCFix] allowedTech call not found in Update; P0 left unpatched.");
            }
            else
            {
                _log?.LogInfo("[CWCFix] allowedTech call replaced: " + replaced);
            }
        }
    }
}
