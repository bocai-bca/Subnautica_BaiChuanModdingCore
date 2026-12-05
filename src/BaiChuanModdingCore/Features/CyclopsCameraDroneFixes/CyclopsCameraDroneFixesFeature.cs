using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BaiChuanModdingCore.Features.CyclopsCameraDroneFixes
{
    /// <summary>
    /// CyclopsCameraDroneMod 性能补丁（并入核心，独立版保留在备份目录）。
    ///
    /// 只处理三个真实热点：
    /// 1. Mining 无人机的 CheckTarget 5m 查询完全无用，直接跳过；
    /// 2. CheckTarget/ScanFunctionality/RepairFunctionality 的 Targeting.GetTarget
    ///    按相机做 0.15 秒缓存，同帧/相邻帧复用；
    /// 3. TractorBeam/Beacon/ItemsToCyclops 的 CyclopsLocker 数组和
    ///    StorageContainer 查找按对象缓存 0.5 秒。
    ///
    /// 同时修两个原 Mod 的空引用：
    /// B1: RepairFunctionality 在 GetTarget 返回 null 时直接 FindAncestor；
    /// B2: TractorBeamFunctionality 的 SupplyCrate 分支错误读取 StarshipDoor 的局部变量。
    ///
    /// 不新增 Update/LateUpdate/FixedUpdate，不 Patch 游戏全局 Targeting。
    /// </summary>
    internal static class CyclopsCameraDroneFixesFeature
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
                log?.LogWarning("[CCDFix] host unavailable");
                return;
            }

            host.StartCoroutine(InstallWhenReady(harmony));
        }

        private static IEnumerator InstallWhenReady(Harmony harmony)
        {
            Type patchesType = null;
            Type droneType = null;

            for (int attempt = 0; attempt < 120; attempt++)
            {
                patchesType = FindType("CyclopsCameraDroneMod.Main.Main");
                droneType = FindType("CyclopsCameraDroneMod.droneInstance.CyclopsDroneInstance");
                if (patchesType != null && droneType != null)
                    break;

                yield return new WaitForSecondsRealtime(0.5f);
            }

            if (patchesType == null || droneType == null)
            {
                _log?.LogWarning("[CCDFix] CyclopsCameraDroneMod not found after 60s; skip.");
                yield break;
            }

            CyclopsCameraDroneFix.Install(harmony, _log, patchesType, droneType);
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

    internal static class CyclopsCameraDroneFix
    {
        private static bool _installed;
        private static Harmony _harmony;
        private static ManualLogSource _log;

        internal static void Install(Harmony harmony, ManualLogSource log,
            Type patchesType, Type droneType)
        {
            if (_installed)
                return;

            _installed = true;
            _harmony = harmony;
            _log = log;

            FieldInfo droneTypeField = AccessTools.Field(droneType, "droneType");
            if (droneTypeField == null)
            {
                log?.LogWarning("[CCDFix] droneType field not found; skip.");
                return;
            }

            MethodInfo checkTarget = AccessTools.Method(patchesType, "CheckTarget",
                new[] { typeof(MapRoomCamera) });
            MethodInfo scan = AccessTools.Method(patchesType, "ScanFunctionality",
                new[] { typeof(MapRoomCamera) });
            MethodInfo repair = AccessTools.Method(patchesType, "RepairFunctionality",
                new[] { typeof(MapRoomCamera) });
            MethodInfo tractor = AccessTools.Method(patchesType, "TractorBeamFunctionality",
                new[] { typeof(MapRoomCamera), typeof(bool) });
            MethodInfo beacon = AccessTools.Method(patchesType, "BeaconFunctionality",
                new[] { typeof(MapRoomCamera) });
            MethodInfo items = AccessTools.Method(patchesType, "ItemsToCyclops",
                new[] { typeof(Drillable) });

            if (checkTarget == null)
            {
                log?.LogWarning("[CCDFix] CheckTarget not found; skip.");
                return;
            }

            DroneState.DroneType = droneType;
            DroneState.DroneTypeField = droneTypeField;
            try
            {
                DroneState.MiningValue = Convert.ToInt32(
                    Enum.Parse(droneTypeField.FieldType, "Mining"));
            }
            catch (Exception ex)
            {
                log?.LogWarning("[CCDFix] Mining enum not found; mining skip disabled. "
                    + ex.Message);
                DroneState.MiningValue = -1;
            }

            try
            {
                harmony.Patch(checkTarget,
                    prefix: new HarmonyMethod(typeof(Patches),
                        nameof(Patches.CheckTargetPrefix)));

                var targetTranspiler = new HarmonyMethod(typeof(Patches),
                    nameof(Patches.TargetTranspiler));

                PatchIfPresent(checkTarget, transpiler: targetTranspiler);
                PatchIfPresent(scan, transpiler: targetTranspiler);
                PatchIfPresent(repair,
                    prefix: new HarmonyMethod(typeof(Patches),
                        nameof(Patches.RepairPrefix)),
                    transpiler: targetTranspiler);

                var lockerTranspiler = new HarmonyMethod(typeof(Patches),
                    nameof(Patches.LockerTranspiler));
                PatchIfPresent(tractor, transpiler: new HarmonyMethod(typeof(Patches),
                    nameof(Patches.SupplyCrateTranspiler)));
                PatchIfPresent(tractor, transpiler: lockerTranspiler);
                PatchIfPresent(beacon, transpiler: lockerTranspiler);
                PatchIfPresent(items, transpiler: lockerTranspiler);

                log?.LogInfo("[CCDFix] installed: mining skip, target TTL 0.15s, "
                    + "locker/container cache, B1/B2 fixes.");
            }
            catch (Exception ex)
            {
                log?.LogError("[CCDFix] install failed: " + ex);
            }
        }

        private static void PatchIfPresent(MethodInfo target, HarmonyMethod prefix = null,
            HarmonyMethod transpiler = null)
        {
            if (target == null)
            {
                _log?.LogWarning("[CCDFix] target method missing; skip one patch.");
                return;
            }

            _harmony.Patch(target, prefix: prefix, transpiler: transpiler);
        }
    }

    internal static class DroneState
    {
        internal static Type DroneType;
        internal static FieldInfo DroneTypeField;
        internal static int MiningValue = -1;

        internal static bool IsMining(MapRoomCamera camera)
        {
            if (camera == null || DroneType == null || DroneTypeField == null
                || MiningValue < 0)
                return false;

            Component drone = camera.GetComponent(DroneType);
            if (drone == null)
                return false;

            object value = DroneTypeField.GetValue(drone);
            return value != null && Convert.ToInt32(value) == MiningValue;
        }
    }

    internal static class TargetCache
    {
        private const float Ttl = 0.15f;

        private struct Entry
        {
            public float Expires;
            public bool Found;
            public GameObject Target;
            public float Distance;
        }

        private static readonly Dictionary<long, Entry> Cache =
            new Dictionary<long, Entry>();

        // Same signature as Targeting.GetTarget(GameObject,float,out GameObject,
        // out float, FilterRaycast). All current call sites pass a null filter.
        internal static bool GetTarget(GameObject ignoreObj, float maxDistance,
            out GameObject result, out float distance, Targeting.FilterRaycast filter)
        {
            result = null;
            distance = 0f;
            if (ignoreObj == null)
                return Targeting.GetTarget(ignoreObj, maxDistance, out result,
                    out distance, filter);

            long key = ((long)ignoreObj.GetInstanceID() << 32)
                ^ (uint)Mathf.RoundToInt(maxDistance * 1000f);

            Entry cached;
            if (Cache.TryGetValue(key, out cached) && Time.time < cached.Expires)
            {
                if (!cached.Found)
                    return false;

                if (cached.Target != null)
                {
                    result = cached.Target;
                    distance = cached.Distance;
                    return true;
                }
            }

            bool found = Targeting.GetTarget(ignoreObj, maxDistance, out result,
                out distance, filter);
            Cache[key] = new Entry
            {
                Expires = Time.time + Ttl,
                Found = found,
                Target = result,
                Distance = distance
            };
            return found;
        }
    }

    internal static class LockerCache
    {
        private const float Ttl = 0.5f;

        private sealed class LockerEntry
        {
            public float Expires;
            public CyclopsLocker[] Lockers;
        }

        private sealed class StorageEntry
        {
            public float Expires;
            public StorageContainer Container;
        }

        private static readonly Dictionary<int, LockerEntry> Lockers =
            new Dictionary<int, LockerEntry>();
        // Direct and child lookups are deliberately separate: a locker can
        // expose different StorageContainer components for the two calls.
        private static readonly Dictionary<long, StorageEntry> Storages =
            new Dictionary<long, StorageEntry>();
        private static readonly CyclopsLocker[] EmptyLockers = new CyclopsLocker[0];

        internal static CyclopsLocker[] GetLockers(GameObject root)
        {
            if (root == null)
                return EmptyLockers;

            int id = root.GetInstanceID();
            LockerEntry entry;
            if (!Lockers.TryGetValue(id, out entry) || Time.time >= entry.Expires)
            {
                entry = new LockerEntry
                {
                    Expires = Time.time + Ttl,
                    Lockers = root.GetComponentsInChildren<CyclopsLocker>()
                };
                Lockers[id] = entry;
            }

            return entry.Lockers;
        }

        internal static StorageContainer GetStorage(GameObject locker)
        {
            if (locker == null)
                return null;

            return GetStorage(locker, false);
        }

        internal static StorageContainer GetStorageChild(GameObject locker)
        {
            if (locker == null)
                return null;

            return GetStorage(locker, true);
        }

        private static StorageContainer GetStorage(GameObject locker, bool children)
        {
            int instanceId = locker.GetInstanceID();
            long id = ((long)instanceId << 1) | (children ? 1L : 0L);

            StorageEntry entry;
            if (!Storages.TryGetValue(id, out entry) || Time.time >= entry.Expires)
            {
                entry = new StorageEntry
                {
                    Expires = Time.time + Ttl,
                    Container = children
                        ? locker.GetComponentInChildren<StorageContainer>()
                        : locker.GetComponent<StorageContainer>()
                };
                Storages[id] = entry;
            }

            return entry.Container;
        }
    }

    internal static class Patches
    {
        // CheckTarget is static; use __0, not __instance.
        internal static bool CheckTargetPrefix(MapRoomCamera __0)
        {
            return !DroneState.IsMining(__0);
        }

        // B1: RepairFunctionality dereferences GetTarget's null result without a check.
        internal static bool RepairPrefix(MapRoomCamera __0)
        {
            if (__0 == null)
                return false;

            GameObject result;
            float distance;
            return TargetCache.GetTarget(__0.gameObject, 5f, out result, out distance, null);
        }

        // Reuse the 5m scan/repair/CheckTarget query for 0.15s on the same camera.
        internal static IEnumerable<CodeInstruction> TargetTranspiler(
            IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo helper = AccessTools.Method(typeof(TargetCache),
                nameof(TargetCache.GetTarget));

            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Call
                    && IsTargetingGetTarget(instruction.operand as MethodInfo))
                {
                    var replacement = new CodeInstruction(OpCodes.Call, helper);
                    replacement.labels.AddRange(instruction.labels);
                    replacement.blocks.AddRange(instruction.blocks);
                    yield return replacement;
                }
                else
                {
                    yield return instruction;
                }
            }
        }

        // B2: the SupplyCrate branch reads StarshipDoor's local by mistake.
        internal static IEnumerable<CodeInstruction> SupplyCrateTranspiler(
            IEnumerable<CodeInstruction> instructions)
        {
            var list = new List<CodeInstruction>(instructions);
            for (int i = 0; i + 2 < list.Count; i++)
            {
                MethodInfo method = list[i].operand as MethodInfo;
                if (method == null || method.Name != "GetComponentInParent"
                    || method.ReturnType == null
                    || method.ReturnType.Name != "SupplyCrate")
                    continue;

                CodeInstruction store = list[i + 1];
                CodeInstruction load = list[i + 2];
                if ((store.opcode == OpCodes.Stloc || store.opcode == OpCodes.Stloc_S)
                    && (load.opcode == OpCodes.Ldloc || load.opcode == OpCodes.Ldloc_S))
                {
                    load.operand = store.operand;
                    break;
                }
            }

            return list;
        }

        // Cache the CyclopsLocker array and StorageContainer lookup per object for 0.5s.
        internal static IEnumerable<CodeInstruction> LockerTranspiler(
            IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo getLockers = AccessTools.Method(typeof(LockerCache),
                nameof(LockerCache.GetLockers));
            MethodInfo getStorage = AccessTools.Method(typeof(LockerCache),
                nameof(LockerCache.GetStorage), new[] { typeof(GameObject) });
            MethodInfo getStorageChild = AccessTools.Method(typeof(LockerCache),
                nameof(LockerCache.GetStorageChild), new[] { typeof(GameObject) });

            foreach (CodeInstruction instruction in instructions)
            {
                MethodInfo method = instruction.operand as MethodInfo;
                if (instruction.opcode == OpCodes.Callvirt && method != null)
                {
                    if (method.Name == "GetComponentsInChildren"
                        && IsCyclopsLockerArray(method.ReturnType))
                    {
                        var replacement = new CodeInstruction(OpCodes.Call, getLockers);
                        replacement.labels.AddRange(instruction.labels);
                        replacement.blocks.AddRange(instruction.blocks);
                        yield return replacement;
                        continue;
                    }

                    if ((method.Name == "GetComponent"
                        || method.Name == "GetComponentInChildren")
                        && method.ReturnType != null
                        && method.ReturnType.Name == "StorageContainer")
                    {
                        MethodInfo helper = method.Name == "GetComponentInChildren"
                            ? getStorageChild
                            : getStorage;
                        var replacement = new CodeInstruction(OpCodes.Call, helper);
                        replacement.labels.AddRange(instruction.labels);
                        replacement.blocks.AddRange(instruction.blocks);
                        yield return replacement;
                        continue;
                    }
                }

                yield return instruction;
            }
        }

        private static bool IsTargetingGetTarget(MethodInfo method)
        {
            return method != null && method.Name == "GetTarget"
                && method.DeclaringType != null
                && method.DeclaringType.Name == "Targeting"
                && method.ReturnType == typeof(bool)
                && method.GetParameters().Length == 5;
        }

        private static bool IsCyclopsLockerArray(Type type)
        {
            return type != null && type.IsArray && type.GetElementType() != null
                && type.GetElementType().Name == "CyclopsLocker";
        }
    }
}
