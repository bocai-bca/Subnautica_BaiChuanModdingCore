using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BaiChuanModdingCore.Features.CustomBatteriesFixes
{
    /// <summary>
    /// CustomBatteries 性能补丁（并入核心，独立版保留在备份目录）。
    ///
    /// 原 EnergyMixinPatcher.AwakePrefix 会为每个 EnergyMixin 预克隆 47 个
    /// 自定义 Battery 和 47 个自定义 PowerCell 模型。这里跳过预克隆，
    /// 只在 NotifyHasBattery 实际装备自定义电池时懒创建一个模型。
    ///
    /// 不新增 Update/LateUpdate/FixedUpdate，不引用原 Mod 程序集。
    /// </summary>
    internal static class CustomBatteriesFixesFeature
    {
        private static bool _started;

        internal static void Initialize(Harmony harmony, ManualLogSource log,
            MonoBehaviour host)
        {
            if (_started)
                return;

            _started = true;
            if (host == null)
            {
                log?.LogWarning("[CBFix] host unavailable");
                return;
            }

            host.StartCoroutine(InstallWhenReady(harmony, log));
        }

        private static IEnumerator InstallWhenReady(Harmony harmony,
            ManualLogSource log)
        {
            Type patcher = null;
            for (int attempt = 0; attempt < 120 && patcher == null; attempt++)
            {
                patcher = FindEnergyMixinPatcher();
                if (patcher == null)
                    yield return new WaitForSecondsRealtime(0.5f);
            }

            if (patcher == null)
            {
                log?.LogWarning("[CBFix] CustomBatteries EnergyMixinPatcher not found after 60s; skip.");
                yield break;
            }

            CustomBatteriesFix.Install(harmony, log);
        }

        // The release DLL uses MidGameBatteries.Patchers even though the assembly
        // and public API are CustomBatteries. Avoid AccessTools.TypeByName:
        // it enumerates every type in every loaded assembly and makes broken
        // assemblies (for example NAudio) log loader exceptions.
        internal static Type FindEnergyMixinPatcher()
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    Type type = assembly.GetType(
                        "MidGameBatteries.Patchers.EnergyMixinPatcher", false);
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

    internal static class CustomBatteriesFix
    {
        private static ManualLogSource _log;
        private static bool _installed;

        private static Type _cbDatabaseType;
        private static PropertyInfo _batteryModelsProperty;
        private static PropertyInfo _powerCellModelsProperty;
        private static readonly Dictionary<string, PropertyInfo> ModelDataProperties = new Dictionary<string, PropertyInfo>();

        // The original CustomBatteries AwakePrefix creates every custom battery/power-cell
        // model for every EnergyMixin.  Keep the compatibility work, skip the clone storm.
        public static bool AddCustomModelsPrefix()
        {
            return false;
        }

        // Before vanilla EnergyMixin.NotifyHasBattery runs, make sure the one model that
        // is actually needed exists.  Vanilla then activates the matching BatteryModels entry.
        public static void NotifyHasBatteryPrefix(EnergyMixin __instance, InventoryItem item)
        {
            try
            {
                if (__instance == null || item == null || item.item == null)
                    return;
                if (!__instance.allowBatteryReplacement)
                    return;

                TechType techType = item.item.GetTechType();
                if (techType == TechType.None)
                    return;

                if (HasModel(__instance, techType))
                    return;

                object modelData;
                bool powerCell;
                if (!TryGetModelData(techType, out modelData, out powerCell))
                    return;

                CreateModel(__instance, techType, modelData, powerCell);
            }
            catch (Exception ex)
            {
                if (_log != null)
                    _log.LogWarning("[CBFix] lazy model failed: " + ex.Message);
            }
        }

        internal static void Install(Harmony harmony, ManualLogSource log)
        {
            if (_installed)
                return;

            _log = log;
            Type patcher = CustomBatteriesFixesFeature.FindEnergyMixinPatcher();
            if (patcher == null)
            {
                log?.LogWarning("[CBFix] CustomBatteries EnergyMixinPatcher not found; skip.");
                return;
            }

            MethodInfo addCustomModels = AccessTools.Method(patcher, "AddCustomModels");
            if (addCustomModels == null)
            {
                log?.LogWarning("[CBFix] AddCustomModels not found; skip.");
                return;
            }

            MethodInfo notifyHasBattery = AccessTools.Method(typeof(EnergyMixin), "NotifyHasBattery");
            if (notifyHasBattery == null)
            {
                log?.LogWarning("[CBFix] EnergyMixin.NotifyHasBattery not found; skip.");
                return;
            }

            if (!CanPatch())
            {
                log?.LogWarning("[CBFix] CustomBatteries model database not found; skip to preserve original behavior.");
                return;
            }

            try
            {
                // Patch Notify first. If this fails, AddCustomModels is still untouched and
                // the original preclone behavior remains intact.
                harmony.Patch(notifyHasBattery,
                    prefix: new HarmonyMethod(typeof(CustomBatteriesFix).GetMethod("NotifyHasBatteryPrefix")));
                harmony.Patch(addCustomModels,
                    prefix: new HarmonyMethod(typeof(CustomBatteriesFix).GetMethod("AddCustomModelsPrefix")));
                _installed = true;
                log?.LogInfo("[CBFix] installed: preclone skipped; custom battery models are created on first equip.");
            }
            catch (Exception ex)
            {
                log?.LogError("[CBFix] patch failed: " + ex);
            }
        }

        public static bool CanPatch()
        {
            EnsureDatabaseReflection();
            if (_cbDatabaseType == null)
                return false;

            object batteryDict = _batteryModelsProperty == null ? null : _batteryModelsProperty.GetValue(null, null);
            object powerCellDict = _powerCellModelsProperty == null ? null : _powerCellModelsProperty.GetValue(null, null);

            return batteryDict is IDictionary || powerCellDict is IDictionary;
        }

        private static bool TryGetModelData(TechType techType, out object data, out bool powerCell)
        {
            data = null;
            powerCell = false;

            EnsureDatabaseReflection();
            if (_cbDatabaseType == null)
                return false;

            object batteryDict = _batteryModelsProperty == null ? null : _batteryModelsProperty.GetValue(null, null);
            if (batteryDict != null)
            {
                var dict = batteryDict as IDictionary;
                if (dict != null && dict.Contains(techType))
                {
                    data = dict[techType];
                    powerCell = false;
                    return true;
                }
            }

            object powerCellDict = _powerCellModelsProperty == null ? null : _powerCellModelsProperty.GetValue(null, null);
            if (powerCellDict != null)
            {
                var dict = powerCellDict as IDictionary;
                if (dict != null && dict.Contains(techType))
                {
                    data = dict[techType];
                    powerCell = true;
                    return true;
                }
            }

            return false;
        }

        private static void EnsureDatabaseReflection()
        {
            if (_cbDatabaseType != null)
                return;

            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    Type type = assembly.GetType("CustomBatteries.Items.CbDatabase", false);
                    if (type != null)
                    {
                        _cbDatabaseType = type;
                        break;
                    }
                }
                catch
                {
                    // Ignore broken/unrelated assemblies without enumerating their types.
                }
            }

            if (_cbDatabaseType == null)
                return;

            _batteryModelsProperty = _cbDatabaseType.GetProperty("BatteryModels", BindingFlags.Public | BindingFlags.Static);
            _powerCellModelsProperty = _cbDatabaseType.GetProperty("PowerCellModels", BindingFlags.Public | BindingFlags.Static);
        }

        private static bool HasModel(EnergyMixin mixin, TechType techType)
        {
            EnergyMixin.BatteryModels[] models = mixin.batteryModels;
            if (models == null)
                return false;

            for (int i = 0; i < models.Length; i++)
            {
                if (models[i].techType == techType && models[i].model != null)
                    return true;
            }
            return false;
        }

        private static bool CreateModel(EnergyMixin mixin, TechType techType, object data, bool powerCell)
        {
            TechType normalType = powerCell ? TechType.PowerCell : TechType.Battery;
            TechType ionType = powerCell ? TechType.PrecursorIonPowerCell : TechType.PrecursorIonBattery;

            List<TechType> compatible = mixin.compatibleBatteries;
            if (compatible == null || (!compatible.Contains(normalType) && !compatible.Contains(ionType)))
            {
                return false;
            }

            GameObject normalModel = FindModel(mixin, normalType);
            GameObject ionModel = FindModel(mixin, ionType);
            if (normalModel == null || ionModel == null)
            {
                return false;
            }

            // CustomBatteries stores a null CBModelData for every pack that did not
            // provide a custom skin. Treat that exactly like the original code:
            // use the normal model and keep its textures.
            bool useIon = data != null && GetBool(data, "UseIonModelsAsBase");
            GameObject source = useIon ? ionModel : normalModel;
            Renderer baseRenderer = normalModel.GetComponentInChildren<Renderer>();

            SkyApplier skyApplier = null;
            List<Renderer> renderers = null;
            if (baseRenderer != null)
            {
                foreach (SkyApplier sa in normalModel.GetComponentsInParent<SkyApplier>())
                {
                    if (sa.renderers == null)
                        continue;
                    foreach (Renderer renderer in sa.renderers)
                    {
                        if (renderer == baseRenderer)
                        {
                            skyApplier = sa;
                            renderers = new List<Renderer>(sa.renderers);
                            break;
                        }
                    }
                    if (skyApplier != null)
                        break;
                }
            }

            GameObject model = UnityEngine.Object.Instantiate(source, source.transform.parent);
            model.name = techType + "_model";
            model.SetActive(false);

            Renderer modelRenderer = model.GetComponentInChildren<Renderer>();
            if (modelRenderer != null && data != null)
            {
                Texture2D texture = GetTexture(data, "CustomTexture");
                Texture2D normalMap = GetTexture(data, "CustomNormalMap");
                Texture2D specMap = GetTexture(data, "CustomSpecMap");
                Texture2D illumMap = GetTexture(data, "CustomIllumMap");

                if (texture != null)
                    modelRenderer.material.SetTexture("_MainTex", texture);
                if (normalMap != null)
                    modelRenderer.material.SetTexture("_BumpMap", normalMap);
                if (specMap != null)
                    modelRenderer.material.SetTexture("_SpecTex", specMap);
                if (illumMap != null)
                {
                    float strength = GetFloat(data, "CustomIllumStrength");
                    modelRenderer.material.SetTexture("_Illum", illumMap);
                    modelRenderer.material.SetFloat("_GlowStrength", strength);
                    modelRenderer.material.SetFloat("_GlowStrengthNight", strength);
                }
            }

            EnergyMixin.BatteryModels[] current = mixin.batteryModels ?? new EnergyMixin.BatteryModels[0];
            EnergyMixin.BatteryModels[] updated = new EnergyMixin.BatteryModels[current.Length + 1];
            Array.Copy(current, updated, current.Length);
            updated[current.Length] = new EnergyMixin.BatteryModels { model = model, techType = techType };
            mixin.batteryModels = updated;

            if (skyApplier != null && modelRenderer != null)
            {
                if (renderers == null)
                    renderers = new List<Renderer>();
                renderers.Add(modelRenderer);
                skyApplier.renderers = renderers.ToArray();
            }

            return true;
        }

        private static GameObject FindModel(EnergyMixin mixin, TechType techType)
        {
            EnergyMixin.BatteryModels[] models = mixin.batteryModels;
            if (models == null)
                return null;

            for (int i = 0; i < models.Length; i++)
            {
                if (models[i].techType == techType && models[i].model != null)
                    return models[i].model;
            }
            return null;
        }

        private static PropertyInfo GetDataProperty(object data, string name)
        {
            if (data == null)
                return null;

            PropertyInfo property;
            if (ModelDataProperties.TryGetValue(name, out property) && property != null)
                return property;

            property = data.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            ModelDataProperties[name] = property;
            return property;
        }

        private static Texture2D GetTexture(object data, string name)
        {
            PropertyInfo property = GetDataProperty(data, name);
            return property == null ? null : property.GetValue(data, null) as Texture2D;
        }

        private static bool GetBool(object data, string name)
        {
            PropertyInfo property = GetDataProperty(data, name);
            return property != null && (bool)property.GetValue(data, null);
        }

        private static float GetFloat(object data, string name)
        {
            PropertyInfo property = GetDataProperty(data, name);
            return property == null ? 1f : (float)property.GetValue(data, null);
        }
    }
}
