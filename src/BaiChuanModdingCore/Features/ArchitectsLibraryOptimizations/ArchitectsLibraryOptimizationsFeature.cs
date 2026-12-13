#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BaiChuanModdingCore.Features.ArchitectsLibraryOptimizations
{
    /// <summary>
    /// ArchitectsLibrary 的局部优化：
    /// - BuilderPatches.Txt 缓存；
    /// - UpdateAllowedPostfix 的障碍 List 复用；
    /// - OxygenFieldVolume.GenerateLights 限灯；
    /// - GenerateOxygenField.OnDisable 生命周期保护。
    /// 原 Mod 不修改；Architects 延迟加载，所以用协程等待类型。
    /// </summary>
    internal static class ArchitectsLibraryOptimizationsFeature
    {
        internal static ManualLogSource Log;
        internal static readonly List<GameObject> ReusableObstacles = new List<GameObject>();

        private static Harmony _harmony;

        internal static void Initialize(Harmony harmony, ManualLogSource log, MonoBehaviour host)
        {
            Log = log;
            _harmony = harmony;
            host.StartCoroutine(WaitAndPatch());
        }

        private static IEnumerator WaitAndPatch()
        {
            for (int i = 0; i < 120; i++)
            {
                if (TryPatch())
                    yield break;

                yield return new WaitForSecondsRealtime(0.5f);
            }

            Log?.LogWarning("[ALOpt] ArchitectsLibrary.BuilderPatches not found; skip.");
        }

        private static bool TryPatch()
        {
            Type patches = FindType("ArchitectsLibrary.Patches.BuilderPatches");
            if (patches == null)
                return false;

            MethodInfo getTxt = AccessTools.PropertyGetter(patches, "Txt");
            MethodInfo updateAllowed = AccessTools.Method(patches, "UpdateAllowedPostfix", (Type[])null, (Type[])null);
            if (getTxt == null || updateAllowed == null)
            {
                Log?.LogWarning("[ALOpt] BuilderPatches.Txt or UpdateAllowedPostfix not found; skip.");
                return true;
            }

            _harmony.Patch(getTxt,
                prefix: new HarmonyMethod(typeof(TxtCache).GetMethod("Prefix", BindingFlags.Static | BindingFlags.Public)),
                postfix: new HarmonyMethod(typeof(TxtCache).GetMethod("Postfix", BindingFlags.Static | BindingFlags.Public)));
            _harmony.Patch(updateAllowed, transpiler: new HarmonyMethod(
                typeof(UpdateAllowedListPatch).GetMethod("Transpiler", BindingFlags.Static | BindingFlags.Public)));

            Type builderType = FindType("Builder");
            MethodInfo builderEnd = builderType != null ? AccessTools.Method(builderType, "End", (Type[])null, (Type[])null) : null;
            MethodInfo builderTryPlace = builderType != null ? AccessTools.Method(builderType, "TryPlace", (Type[])null, (Type[])null) : null;
            HarmonyMethod reset = new HarmonyMethod(typeof(TxtCache).GetMethod("Reset", BindingFlags.Static | BindingFlags.Public));
            if (builderEnd != null)
                _harmony.Patch(builderEnd, postfix: reset);
            if (builderTryPlace != null)
                _harmony.Patch(builderTryPlace, postfix: reset);

            Type oxygenField = FindType("ArchitectsLibrary.MonoBehaviours.OxygenFieldVolume");
            MethodInfo generateLights = oxygenField != null
                ? AccessTools.Method(oxygenField, "GenerateLights", (Type[])null, (Type[])null)
                : null;
            if (generateLights != null && OxygenLightPatch.Configure(oxygenField))
            {
                _harmony.Patch(generateLights,
                    prefix: new HarmonyMethod(typeof(OxygenLightPatch).GetMethod("Prefix", BindingFlags.Static | BindingFlags.Public)));
                Log?.LogInfo("[ALOpt] oxygen field light cap installed.");
            }
            else
            {
                Log?.LogWarning("[ALOpt] OxygenFieldVolume.GenerateLights not found; light cap skipped.");
            }

            Type oxygenGenerator = FindType("ArchitectsLibrary.MonoBehaviours.GenerateOxygenField");
            MethodInfo oxygenDisable = oxygenGenerator != null
                ? AccessTools.Method(oxygenGenerator, "OnDisable", (Type[])null, (Type[])null)
                : null;
            if (oxygenDisable != null)
            {
                _harmony.Patch(oxygenDisable,
                    prefix: new HarmonyMethod(typeof(OxygenFieldLifecyclePatch).GetMethod("Prefix", BindingFlags.Static | BindingFlags.Public)));
                Log?.LogInfo("[ALOpt] oxygen field lifecycle guard installed.");
            }
            else
            {
                Log?.LogWarning("[ALOpt] GenerateOxygenField.OnDisable not found; lifecycle guard skipped.");
            }

            Log?.LogInfo("[ALOpt] installed: BuilderPatches.Txt cached; obstacle list reused.");
            return true;
        }

        internal static Type FindType(string fullName)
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
                }
            }

            return null;
        }
    }

    internal static class TxtCache
    {
        internal static string Cached;

        public static bool Prefix(ref string __result)
        {
            if (Cached == null)
                return true;

            __result = Cached;
            return false;
        }

        public static void Postfix(ref string __result)
        {
            if (Cached == null && __result != null)
                Cached = __result;
        }

        public static void Reset()
        {
            Cached = null;
        }
    }

    internal static class UpdateAllowedListPatch
    {
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            FieldInfo reusable = AccessTools.Field(typeof(ArchitectsLibraryOptimizationsFeature), "ReusableObstacles");
            foreach (CodeInstruction instruction in instructions)
            {
                ConstructorInfo ctor = instruction.operand as ConstructorInfo;
                if (instruction.opcode == OpCodes.Newobj &&
                    ctor != null &&
                    ctor.DeclaringType == typeof(List<GameObject>))
                {
                    CodeInstruction replacement = new CodeInstruction(OpCodes.Ldsfld, reusable);
                    replacement.labels.AddRange(instruction.labels);
                    yield return replacement;
                    continue;
                }

                yield return instruction;
            }
        }
    }

    internal static class OxygenFieldLifecyclePatch
    {
        private static bool _logged;

        public static void Prefix(MonoBehaviour __instance)
        {
            if (__instance == null)
                return;

            // GenerateOxygenField.OnDisable destroys its volume but leaves
            // InvokeRepeating("UpdateState") alive; cancel before the original runs.
            __instance.CancelInvoke("UpdateState");
            if (!_logged)
            {
                _logged = true;
                ArchitectsLibraryOptimizationsFeature.Log?.LogInfo(
                    "[ALOpt] oxygen field lifecycle guard fired: " + __instance.GetInstanceID());
            }
        }
    }

    internal static class OxygenLightPatch
    {
        private const int MaxLights = 32;

        private static FieldInfo _boundsField;
        private static FieldInfo _lightsField;
        private static FieldInfo _intensityField;
        private static FieldInfo _rangeField;
        private static FieldInfo _colorField;
        private static FieldInfo _intervalField;
        private static int _lastLoggedCount = -1;
        private static int _lastLoggedStep = -1;

        public static bool Configure(Type type)
        {
            if (type == null)
                return false;

            _boundsField = AccessTools.Field(type, "_bounds");
            _lightsField = AccessTools.Field(type, "_lights");
            _intensityField = AccessTools.Field(type, "_lightIntensity");
            _rangeField = AccessTools.Field(type, "_lightRange");
            _colorField = AccessTools.Field(type, "_lightColor");
            _intervalField = AccessTools.Field(type, "_lightInterval");

            return _boundsField != null && _lightsField != null && _intensityField != null &&
                   _rangeField != null && _colorField != null && _intervalField != null;
        }

        public static bool Prefix(object __instance)
        {
            if (__instance == null)
                return true;

            try
            {
                Bounds bounds = (Bounds)_boundsField.GetValue(__instance);
                List<Light> lights = _lightsField.GetValue(__instance) as List<Light>;
                if (lights == null)
                {
                    lights = new List<Light>();
                    _lightsField.SetValue(__instance, lights);
                }

                if (lights.Count > 0)
                {
                    foreach (Light oldLight in lights)
                    {
                        if (oldLight != null)
                            UnityEngine.Object.Destroy(oldLight.gameObject);
                    }
                    lights.Clear();
                }

                int sizeX = Mathf.Max(0, Mathf.RoundToInt(bounds.max.x) - Mathf.RoundToInt(bounds.min.x));
                int sizeY = Mathf.Max(0, Mathf.RoundToInt(bounds.max.y) - Mathf.RoundToInt(bounds.min.y));
                int sizeZ = Mathf.Max(0, Mathf.RoundToInt(bounds.max.z) - Mathf.RoundToInt(bounds.min.z));
                int step = Mathf.Max(1, (int)_intervalField.GetValue(__instance));
                int count = CountLights(sizeX, sizeY, sizeZ, step);
                while (count > MaxLights && step < 4096)
                {
                    step++;
                    count = CountLights(sizeX, sizeY, sizeZ, step);
                }

                float intensity = (float)_intensityField.GetValue(__instance);
                float range = Mathf.Max((float)_rangeField.GetValue(__instance), step * 0.75f);
                Color color = (Color)_colorField.GetValue(__instance);

                for (int i = 0; i < sizeX; i += step)
                {
                    for (int j = 0; j < sizeY; j += step)
                    {
                        for (int k = 0; k < sizeZ; k += step)
                        {
                            GameObject lightObject = new GameObject("OxygenLight " + i + " " + j + " " + k);
                            lightObject.transform.parent = ((MonoBehaviour)__instance).transform;
                            lightObject.transform.position = new Vector3(
                                Mathf.RoundToInt(bounds.min.x) + i,
                                Mathf.RoundToInt(bounds.min.y) + j,
                                Mathf.RoundToInt(bounds.min.z) + k);

                            Light light = lightObject.AddComponent<Light>();
                            light.type = LightType.Point;
                            light.intensity = intensity;
                            light.range = range;
                            light.color = color;
                            light.shadows = LightShadows.None;
                            light.renderMode = LightRenderMode.ForceVertex;
                            lights.Add(light);
                        }
                    }
                }

                if (lights.Count != _lastLoggedCount || step != _lastLoggedStep)
                {
                    _lastLoggedCount = lights.Count;
                    _lastLoggedStep = step;
                    ArchitectsLibraryOptimizationsFeature.Log?.LogInfo(
                        "[ALOpt] oxygen lights capped: " + lights.Count +
                        " (requested=" + count + ", step=" + step +
                        ", range=" + range.ToString("0.0") +
                        ", size=" + sizeX + "x" + sizeY + "x" + sizeZ +
                        ", instance=" + ((UnityEngine.Object)__instance).GetInstanceID() + ")");
                }

                return false;
            }
            catch (Exception ex)
            {
                ArchitectsLibraryOptimizationsFeature.Log?.LogWarning(
                    "[ALOpt] OxygenLightPatch failed, original runs: " + ex);
                return true;
            }
        }

        private static int CountLights(int sizeX, int sizeY, int sizeZ, int step)
        {
            int x = sizeX <= 0 ? 0 : (sizeX + step - 1) / step;
            int y = sizeY <= 0 ? 0 : (sizeY + step - 1) / step;
            int z = sizeZ <= 0 ? 0 : (sizeZ + step - 1) / step;
            return x * y * z;
        }
    }
}
