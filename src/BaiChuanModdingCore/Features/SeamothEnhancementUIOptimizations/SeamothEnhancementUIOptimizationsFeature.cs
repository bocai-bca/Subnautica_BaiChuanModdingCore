using System;
using System.Collections;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace BaiChuanModdingCore.Features.SeamothEnhancementUIOptimizations
{
    /// <summary>
    /// Seamoth Enhancement System caches the GameObject.Find("HUD") result in a
    /// static field, then repeats SetParent/AssetBundle.LoadAsset/font/layout work
    /// for every icon and text on every frame. Keep the original first-time setup,
    /// then skip only the already-initialised per-frame work.
    /// </summary>
    internal static class SeamothEnhancementUIOptimizationsFeature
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
                log?.LogWarning("[SEUIOpt] host unavailable");
                return;
            }

            host.StartCoroutine(InstallWhenReady(harmony));
        }

        private static IEnumerator InstallWhenReady(Harmony harmony)
        {
            for (int attempt = 0; attempt < 1200; attempt++)
            {
                Assembly? assembly = FindModAssembly();
                if (assembly != null && TryPatch(harmony, assembly))
                    yield break;

                yield return new WaitForSecondsRealtime(0.1f);
            }

            _log?.LogWarning("[SEUIOpt] SeamothEnhancementSystem not found after 120s; skip.");
        }

        private static bool TryPatch(Harmony harmony, Assembly assembly)
        {
            Type? spriteType = assembly.GetType("SeamothEnhancementSystem.ManageGUI.PrepareGUISprite", false);
            Type? textType = assembly.GetType("SeamothEnhancementSystem.ManageGUI.PrepareGUITxt", false);
            Type? configType = assembly.GetType("SeamothEnhancementSystem.Configuration.Config", false);
            Type? infoType = assembly.GetType("SeamothEnhancementSystem.InfoObjects.SeamothInfo", false);
            Type? allGuiType = assembly.GetType("SeamothEnhancementSystem.ManageGUI.ManageAllGUIElements", false);

            if (spriteType == null || textType == null || configType == null || infoType == null)
                return false;

            MethodInfo? spriteMethod = AccessTools.Method(spriteType, "PrepareGuiElement");
            MethodInfo? textMethod = AccessTools.Method(textType, "PrepareTxtElement");
            if (spriteMethod == null || textMethod == null)
            {
                _log?.LogWarning("[SEUIOpt] target methods not found.");
                return false;
            }

            MethodInfo? manageAllMethod = allGuiType == null
                ? null
                : AccessTools.Method(allGuiType, "ManageAllGuiElements");
            FieldInfo? allGuiHudField = allGuiType?.GetField(
                "gameObject",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);

            _configFontSize = configType.GetField("VehicleFontSizeSliderValue", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            _configGearValue = configType.GetField("SeamothGearValue", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            _seamothLink = infoType.GetField("seamothLinkModuleIn", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            _electronic = infoType.GetField("electronicModuleIn", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            _mechanical = infoType.GetField("mechanicalModuleIn", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);

            if (_configFontSize == null || _configGearValue == null || _seamothLink == null
                || _electronic == null || _mechanical == null)
            {
                _log?.LogWarning("[SEUIOpt] expected fields not found; no patches applied.");
                return false;
            }

            try
            {
                MethodInfo? spritePrefix = typeof(SeamothUiPatch).GetMethod("PrepareGuiElementPrefix", BindingFlags.Static | BindingFlags.NonPublic);
                MethodInfo? textPrefix = typeof(SeamothUiPatch).GetMethod("PrepareTxtElementPrefix", BindingFlags.Static | BindingFlags.NonPublic);
                if (spritePrefix == null || textPrefix == null)
                {
                    _log?.LogWarning("[SEUIOpt] prefix methods not found.");
                    return false;
                }

                harmony.Patch(spriteMethod, prefix: new HarmonyMethod(spritePrefix));
                harmony.Patch(textMethod, prefix: new HarmonyMethod(textPrefix));

                if (manageAllMethod != null && allGuiHudField != null)
                {
                    _allGuiHudField = allGuiHudField;
                    MethodInfo? manageAllPrefix = typeof(SeamothUiPatch).GetMethod("ManageAllGuiPrefix", BindingFlags.Static | BindingFlags.NonPublic);
                    if (manageAllPrefix != null)
                    {
                        harmony.Patch(manageAllMethod, prefix: new HarmonyMethod(manageAllPrefix));
                        _log?.LogInfo("[SEUIOpt] HUD null guard installed on ManageAllGuiElements.");
                    }
                }
                else
                {
                    _log?.LogWarning("[SEUIOpt] ManageAllGUIElements HUD field/method not found; NRE guard not installed.");
                }

                _log?.LogInfo("[SEUIOpt] patched PrepareGuiElement/PrepareTxtElement; per-frame layout/asset reload disabled.");
                return true;
            }
            catch (Exception exception)
            {
                _log?.LogError("[SEUIOpt] patch failed: " + exception);
                return false;
            }
        }

        private static Assembly? FindModAssembly()
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    if (assembly != null && assembly.GetName().Name == "SeamothEnhancementSystem")
                        return assembly;
                }
                catch
                {
                    // Ignore dynamic/broken assemblies.
                }
            }

            return null;
        }

        private static FieldInfo? _allGuiHudField;
        private static FieldInfo? _configFontSize;
        private static FieldInfo? _configGearValue;
        private static FieldInfo? _seamothLink;
        private static FieldInfo? _electronic;
        private static FieldInfo? _mechanical;

        private static class SeamothUiPatch
        {
            // The original caches GameObject.Find("HUD") permanently. If it is
            // initialised before the HUD exists, every later PrepareGUIObject call
            // dereferences a null transform. Refresh it lazily and skip this frame.
            internal static bool ManageAllGuiPrefix()
            {
                if (_allGuiHudField == null)
                    return true;

                GameObject? hud = _allGuiHudField.GetValue(null) as GameObject;
                if (hud == null)
                {
                    hud = GameObject.Find("HUD");
                    _allGuiHudField.SetValue(null, hud);
                }

                return hud != null;
            }

            // PrepareGuiElement always starts with GetComponent<Sprite>() (always
            // null for a Sprite), then AssetBundle.LoadAsset, then repeats GetComponent<Image>()
            // and RectTransform layout. Once image.sprite exists the object is initialised.
            internal static bool PrepareGuiElementPrefix(GameObject thisGameObject, ref GameObject __result)
            {
                if (thisGameObject == null)
                    return true;

                Image? image = thisGameObject.GetComponent<Image>();
                if (image != null && image.sprite != null)
                {
                    // A skipped Harmony prefix must still provide the original return value.
                    __result = thisGameObject;
                    return false;
                }

                return true;
            }

            // PrepareTxtElement repeats SetParent, font lookup, alignment,
            // GameObject.Find("GearTextUI") and RectTransform writes every frame.
            // Keep updating the font size/colour because they are state-dependent.
            internal static bool PrepareTxtElementPrefix(
                GameObject thisGameObject,
                float fontModifier,
                bool setTxtColor,
                bool moduleIn,
                Color thisTxtColor,
                ref GameObject __result)
            {
                if (thisGameObject == null)
                    return true;

                Text? text = thisGameObject.GetComponent<Text>();
                if (text == null || text.font == null || text.fontSize == 0)
                    return true;

                float slider = (float)_configFontSize!.GetValue(null)!;
                int expectedSize = Mathf.RoundToInt(slider / Mathf.Max(0.01f, fontModifier));
                if (text.fontSize != expectedSize)
                    text.fontSize = expectedSize;

                Color expectedColor = thisTxtColor;
                if (!setTxtColor)
                {
                    expectedColor = Color.white;
                }
                else if (!moduleIn && (bool)_seamothLink!.GetValue(null)!)
                {
                    expectedColor = Color.grey;
                }
                else if (thisGameObject.name == "GearTextUI")
                {
                    float gear = (float)_configGearValue!.GetValue(null)!;
                    if (gear == 6f)
                        expectedColor = Color.red;
                    else if (gear == 5f)
                        expectedColor = Color.yellow;
                    else
                        expectedColor = Color.white;
                }

                if (text.color != expectedColor)
                    text.color = expectedColor;

                // Same contract as PrepareGuiElement: return the GameObject.
                __result = thisGameObject;
                return false;
            }
        }
    }
}
