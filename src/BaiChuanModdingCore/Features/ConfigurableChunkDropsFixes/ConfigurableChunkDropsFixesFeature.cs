using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UWE;

namespace BaiChuanModdingCore.Features.ConfigurableChunkDropsFixes
{
    /// <summary>
    /// ConfigurableChunkDrops 性能补丁（并入核心，独立版保留在备份目录）。
    ///
    /// 原 Mod 的 Player_Awake_Patch.Postfix 会为每个配置组合启动一个协程，
    /// 33 条组合产生 33 个协程，并且在检查缓存之前就调用
    /// CraftData.GetPrefabForTechTypeAsync，导致重复加载同一个 prefab。
    ///
    /// 这里：
    /// 1. Prefix 跳过原 Postfix，不执行那 33 个协程；
    /// 2. 只启动一个协程，按 TechType 去重加载 22 个 prefab，再写回原缓存；
    /// 3. 跳过空 prefab，避免原版 ChooseRandomResource 在空列表上取 Last()。
    ///
    /// 不新增 Update/LateUpdate/FixedUpdate，不修改权重/配置语义。
    /// </summary>
    internal static class ConfigurableChunkDropsFixesFeature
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
            _log = log;
            _host = host;

            if (host == null)
            {
                log?.LogWarning("[CCDFix] host unavailable");
                return;
            }

            host.StartCoroutine(InstallWhenReady(harmony));
        }

        private static IEnumerator InstallWhenReady(Harmony harmony)
        {
            Type playerAwakePatch = null;
            Type mainType = null;
            Type cacheType = null;

            // QModManager 的 QMod 可能晚于 BepInEx 插件加载，最多等 60 秒。
            for (int attempt = 0; attempt < 120; attempt++)
            {
                playerAwakePatch = AccessTools.TypeByName(
                    "ConfigurableChunkDrops.Patches.Player_Awake_Patch");
                mainType = AccessTools.TypeByName("ConfigurableChunkDrops.Main");
                cacheType = AccessTools.TypeByName(
                    "ConfigurableChunkDrops.Patches.BreakableResource_ChooseRandomResource");

                if (playerAwakePatch != null && mainType != null && cacheType != null)
                {
                    FieldInfo configField = AccessTools.Field(mainType, "config");
                    object config = configField == null ? null : configField.GetValue(null);
                    IDictionary breakables = null;
                    if (config != null)
                    {
                        FieldInfo breakablesField = AccessTools.Field(
                            config.GetType(), "Breakables");
                        breakables = breakablesField == null
                            ? null
                            : breakablesField.GetValue(config) as IDictionary;
                    }

                    if (breakables != null && breakables.Count > 0)
                    {
                        break;
                    }
                }

                yield return new WaitForSecondsRealtime(0.5f);
            }

            if (playerAwakePatch == null || mainType == null || cacheType == null)
            {
                _log?.LogWarning(
                    "[CCDFix] ConfigurableChunkDrops types not found; no patch installed.");
                yield break;
            }

            if (_installed)
            {
                yield break;
            }

            _installed = true;

            try
            {
                MethodInfo originalPostfix = AccessTools.Method(
                    playerAwakePatch, "Postfix");
                if (originalPostfix == null)
                {
                    _log?.LogWarning(
                        "[CCDFix] Player_Awake_Patch.Postfix not found; no patch installed.");
                    yield break;
                }

                harmony.Patch(
                    originalPostfix,
                    prefix: new HarmonyMethod(
                        typeof(ConfigurableChunkDropsFixesFeature).GetMethod(
                            "SkipOriginalPostfix",
                            BindingFlags.Static | BindingFlags.NonPublic)));

                MethodInfo playerAwake = AccessTools.Method(typeof(Player), "Awake");
                if (playerAwake == null)
                {
                    _log?.LogWarning(
                        "[CCDFix] Player.Awake not found; no patch installed.");
                    yield break;
                }

                harmony.Patch(
                    playerAwake,
                    postfix: new HarmonyMethod(
                        typeof(ConfigurableChunkDropsFixesFeature).GetMethod(
                            "PlayerAwakePostfix",
                            BindingFlags.Static | BindingFlags.NonPublic)));

                _log?.LogInfo(
                    "[CCDFix] installed: original 33-coroutine postfix skipped; " +
                    "one coroutine, unique prefab loads.");
            }
            catch (Exception ex)
            {
                _log?.LogWarning("[CCDFix] install failed: " + ex);
            }
        }

        private static bool SkipOriginalPostfix()
        {
            SkippedOriginal++;
            return false;
        }

        private static void PlayerAwakePostfix(Player __instance)
        {
            AwakeCalls++;

            if (__instance == null)
            {
                return;
            }

            try
            {
                Type mainType = AccessTools.TypeByName("ConfigurableChunkDrops.Main");
                if (mainType == null)
                {
                    return;
                }

                FieldInfo configField = AccessTools.Field(mainType, "config");
                object config = configField == null ? null : configField.GetValue(null);
                if (config == null)
                {
                    return;
                }

                FieldInfo breakablesField = AccessTools.Field(
                    config.GetType(), "Breakables");
                IDictionary breakables = breakablesField == null
                    ? null
                    : breakablesField.GetValue(config) as IDictionary;
                if (breakables == null || breakables.Count == 0)
                {
                    return;
                }

                PlayerEntropy entropy = __instance.gameObject.GetComponent<PlayerEntropy>();
                if (entropy == null)
                {
                    _log?.LogWarning(
                        "[CCDFix] PlayerEntropy missing; skipping optimization.");
                    return;
                }

                List<Entry> entries = new List<Entry>();
                List<TechType> unique = new List<TechType>();
                HashSet<TechType> seen = new HashSet<TechType>();

                foreach (DictionaryEntry breakableEntry in breakables)
                {
                    TechType breakable = (TechType)breakableEntry.Key;
                    IDictionary resources = breakableEntry.Value as IDictionary;
                    if (resources == null)
                    {
                        continue;
                    }

                    foreach (DictionaryEntry resourceEntry in resources)
                    {
                        TechType resource = (TechType)resourceEntry.Key;
                        float chance = Convert.ToSingle(resourceEntry.Value);
                        entries.Add(new Entry
                        {
                            Breakable = breakable,
                            Resource = resource,
                            Chance = chance
                        });
                        ConfigPairs++;

                        if (seen.Add(resource))
                        {
                            unique.Add(resource);
                        }

                        if (entropy.randomizers.Find(x => x.techType == resource) == null)
                        {
                            entropy.randomizers.Add(new PlayerEntropy.TechEntropy
                            {
                                entropy = __instance.gameObject.AddComponent<FairRandomizer>(),
                                techType = resource
                            });
                        }
                    }
                }

                UniqueTechTypes += unique.Count;

                if (entries.Count > 0 && _host != null)
                {
                    _host.StartCoroutine(LoadPrefabs(entries, unique));
                }
            }
            catch (Exception ex)
            {
                _log?.LogWarning("[CCDFix] PlayerAwakePostfix failed: " + ex);
            }
        }

        private static IEnumerator LoadPrefabs(List<Entry> entries,
            List<TechType> unique)
        {
            Dictionary<TechType, GameObject> prefabs =
                new Dictionary<TechType, GameObject>();

            for (int i = 0; i < unique.Count; i++)
            {
                TechType type = unique[i];
                CoroutineTask<GameObject> task = null;
                try
                {
                    task = CraftData.GetPrefabForTechTypeAsync(type, false);
                }
                catch (Exception ex)
                {
                    _log?.LogWarning(
                        "[CCDFix] prefab request failed for " + type + ": " +
                        ex.Message);
                }

                if (task == null)
                {
                    NullPrefabs++;
                    continue;
                }

                PrefabLoads++;
                yield return task;

                GameObject prefab = null;
                try
                {
                    prefab = task.GetResult();
                }
                catch (Exception ex)
                {
                    _log?.LogWarning(
                        "[CCDFix] prefab result failed for " + type + ": " +
                        ex.Message);
                }

                if (prefab == null)
                {
                    NullPrefabs++;
                    continue;
                }

                prefabs[type] = prefab;
            }

            Type cacheType = AccessTools.TypeByName(
                "ConfigurableChunkDrops.Patches.BreakableResource_ChooseRandomResource");
            FieldInfo cacheField = cacheType == null
                ? null
                : AccessTools.Field(cacheType, "prefabs");
            IDictionary cache = cacheField == null
                ? null
                : cacheField.GetValue(null) as IDictionary;
            if (cache == null)
            {
                _log?.LogWarning(
                    "[CCDFix] prefab cache not available; no entries added.");
                yield break;
            }

            List<object> emptyKeys = new List<object>();
            foreach (DictionaryEntry cacheEntry in cache)
            {
                IList cacheList = cacheEntry.Value as IList;
                if (cacheList == null || cacheList.Count == 0)
                {
                    emptyKeys.Add(cacheEntry.Key);
                }
            }

            for (int k = 0; k < emptyKeys.Count; k++)
            {
                cache.Remove(emptyKeys[k]);
            }

            for (int i = 0; i < entries.Count; i++)
            {
                Entry entry = entries[i];
                GameObject prefab;
                if (!prefabs.TryGetValue(entry.Resource, out prefab) || prefab == null)
                {
                    continue;
                }

                IList list = cache[entry.Breakable] as IList;
                if (list == null)
                {
                    list = new List<BreakableResource.RandomPrefab>();
                    cache[entry.Breakable] = list;
                }

                BreakableResource.RandomPrefab found = null;
                for (int j = 0; j < list.Count; j++)
                {
                    BreakableResource.RandomPrefab item =
                        list[j] as BreakableResource.RandomPrefab;
                    if (item != null && item.prefab != null &&
                        CraftData.GetTechType(item.prefab) == entry.Resource)
                    {
                        found = item;
                        break;
                    }
                }

                if (found != null)
                {
                    found.chance = entry.Chance;
                }
                else
                {
                    list.Add(new BreakableResource.RandomPrefab
                    {
                        prefab = prefab,
                        chance = entry.Chance
                    });
                    Added++;
                }
            }

            _log?.LogInfo(
                "[CCDFix] load complete: pairs=" + ConfigPairs +
                " unique=" + UniqueTechTypes + " loads=" + PrefabLoads +
                " added=" + Added + " null=" + NullPrefabs);
        }

        private sealed class Entry
        {
            public TechType Breakable;
            public TechType Resource;
            public float Chance;
        }

        private static ManualLogSource _log;
        private static MonoBehaviour _host;
        private static bool _installed;
        private static int AwakeCalls;
        private static int ConfigPairs;
        private static int UniqueTechTypes;
        private static int PrefabLoads;
        private static int Added;
        private static int NullPrefabs;
        private static int SkippedOriginal;
    }
}
