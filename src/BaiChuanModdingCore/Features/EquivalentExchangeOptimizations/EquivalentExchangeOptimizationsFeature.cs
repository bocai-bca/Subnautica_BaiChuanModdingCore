#nullable disable
using System;
using System.Collections;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace BaiChuanModdingCore.Features.EquivalentExchangeOptimizations
{
    /// <summary>
    /// EquivalentExchange 的两处局部优化：
    /// 1. EasyConversionAntenna.Update 仅在 ECM/电源状态变化时写 Text 与颜色；
    /// 2. ExchangeMenu.UpdateToolbarNotificationNumbers 在 6 个标签数量未变化时跳过原方法。
    /// 原 Mod DLL、配置和资源均不修改。
    /// </summary>
    internal static class EquivalentExchangeOptimizationsFeature
    {
        internal static ManualLogSource Log;
        internal static bool Patched;

        private static Harmony _harmony;
        private static readonly ConditionalWeakTable<object, AntennaState> AntennaStates =
            new ConditionalWeakTable<object, AntennaState>();
        private static readonly ConditionalWeakTable<object, NotificationState> NotificationStates =
            new ConditionalWeakTable<object, NotificationState>();

        private static FieldInfo _textField;
        private static FieldInfo _powerRelayField;
        private static PropertyInfo _activeProperty;
        private static FieldInfo _notificationCountsField;
        private static Array _tabKeys;
        private static Func<float> _getECMAvailable;

        private sealed class AntennaState
        {
            public bool Captured;
            public Text Text;
            public PowerRelay PowerRelay;
            public bool Valid;
            public int Mode;
            public float LastECM;
            public bool NoPowerText;
            public bool Red;
            public bool Green;
            public bool ActiveKnown;
            public bool ActiveValue;
        }

        private sealed class NotificationState
        {
            public int[] Current;
            public int[] Last;
        }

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

            Log?.LogWarning("[EEOpt] EquivalentExchange target methods not found; no patches applied.");
        }

        private static Assembly FindModAssembly()
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Assembly asm = assemblies[i];
                if (asm != null && asm.GetName().Name == "EquivalentExchange")
                    return asm;
            }
            return null;
        }

        private static FieldInfo FindInstanceField(Type type, string name)
        {
            for (Type current = type; current != null; current = current.BaseType)
            {
                FieldInfo field = current.GetField(
                    name,
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                if (field != null)
                    return field;
            }
            return null;
        }

        private static Func<float> BuildECMAvailableReader(PropertyInfo saveDataProperty, FieldInfo ecmaField)
        {
            MethodInfo getter = saveDataProperty.GetGetMethod(true);
            if (getter == null)
                return null;

            DynamicMethod method = new DynamicMethod(
                "EEOptGetECMAvailable",
                typeof(float),
                Type.EmptyTypes,
                typeof(EquivalentExchangeOptimizationsFeature).Module,
                true);
            ILGenerator il = method.GetILGenerator();
            il.Emit(OpCodes.Call, getter);
            il.Emit(OpCodes.Ldfld, ecmaField);
            il.Emit(OpCodes.Ret);
            return (Func<float>)method.CreateDelegate(typeof(Func<float>));
        }

        private static bool TryPatch()
        {
            if (Patched)
                return true;

            Assembly asm = FindModAssembly();
            if (asm == null)
                return false;

            Type antenna = asm.GetType("EquivalentExchange.Monobehaviours.EasyConversionAntenna", false);
            Type menu = asm.GetType("EquivalentExchange.Monobehaviours.ExchangeMenu", false);
            Type qmod = asm.GetType("EquivalentExchange.QMod", false);
            if (antenna == null || menu == null || qmod == null)
                return false;

            _textField = FindInstanceField(antenna, "text");
            _powerRelayField = FindInstanceField(antenna, "powerRelay");
            _activeProperty = antenna.GetProperty("Active", BindingFlags.Public | BindingFlags.Instance);
            _notificationCountsField = FindInstanceField(menu, "tabNotificationCounts");

            PropertyInfo saveDataProperty = qmod.GetProperty(
                "SaveData",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            FieldInfo ecmaField = null;
            if (saveDataProperty != null)
            {
                ecmaField = saveDataProperty.PropertyType.GetField(
                    "ECMAvailable",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            }

            if (_textField == null || _powerRelayField == null || _activeProperty == null ||
                _notificationCountsField == null || saveDataProperty == null || ecmaField == null)
            {
                Log?.LogWarning("[EEOpt] expected fields not found; no patches applied.");
                return false;
            }

            if (_tabKeys == null)
            {
                Type keyType = _notificationCountsField.FieldType.GetGenericArguments()[0];
                _tabKeys = Enum.GetValues(keyType);
            }

            _getECMAvailable = BuildECMAvailableReader(saveDataProperty, ecmaField);
            if (_getECMAvailable == null)
            {
                Log?.LogWarning("[EEOpt] ECMAvailable reader could not be created; no patches applied.");
                return false;
            }

            try
            {
                MethodInfo antennaUpdate = antenna.GetMethod(
                    "Update",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                MethodInfo notificationUpdate = menu.GetMethod(
                    "UpdateToolbarNotificationNumbers",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (antennaUpdate == null || notificationUpdate == null)
                {
                    if (antennaUpdate == null)
                        Log?.LogWarning("[EEOpt] EasyConversionAntenna.Update not found; no patches applied.");
                    if (notificationUpdate == null)
                        Log?.LogWarning("[EEOpt] ExchangeMenu.UpdateToolbarNotificationNumbers not found; no patches applied.");
                    return false;
                }

                MethodInfo antennaPrefix = typeof(EquivalentExchangeOptimizationsFeature).GetMethod(
                    "AntennaUpdatePrefix",
                    BindingFlags.Static | BindingFlags.NonPublic);
                MethodInfo notificationPrefix = typeof(EquivalentExchangeOptimizationsFeature).GetMethod(
                    "NotificationPrefix",
                    BindingFlags.Static | BindingFlags.NonPublic);
                if (antennaPrefix == null || notificationPrefix == null)
                {
                    Log?.LogError("[EEOpt] prefix methods missing.");
                    return false;
                }

                _harmony.Patch(antennaUpdate, new HarmonyMethod(antennaPrefix));
                _harmony.Patch(notificationUpdate, new HarmonyMethod(notificationPrefix));
                Patched = true;
                Log?.LogInfo("[EEOpt] installed: antenna UI writes cached and notification updates deduplicated. Original DLL not modified.");
                return true;
            }
            catch (Exception ex)
            {
                Log?.LogError("[EEOpt] patch failed: " + ex);
                return false;
            }
        }

        private static bool AntennaUpdatePrefix(object __instance)
        {
            if (__instance == null)
                return true;

            if (_textField == null || _powerRelayField == null || _activeProperty == null ||
                _getECMAvailable == null)
            {
                return true;
            }

            AntennaState state = AntennaStates.GetValue(__instance, CreateAntennaState);
            if (!state.Captured)
            {
                state.Text = _textField.GetValue(__instance) as Text;
                state.PowerRelay = _powerRelayField.GetValue(__instance) as PowerRelay;
                state.Captured = true;
            }

            Text text = state.Text;
            if (text == null)
            {
                state.Captured = false;
                return true;
            }

            PowerRelay powerRelay = state.PowerRelay;
            bool flag = GameModeUtils.RequiresPower();
            float delta = Time.deltaTime;

            if (flag && (powerRelay == null || powerRelay.GetPower() <= 0.5f * delta))
            {
                if (!state.NoPowerText)
                {
                    text.text = "No power";
                    state.NoPowerText = true;
                }
                if (!state.Red)
                {
                    text.color = Color.red;
                    state.Red = true;
                    state.Green = false;
                }
                SetActive(__instance, state, false);
                state.Valid = true;
                state.Mode = 2;
                return false;
            }

            float ecma = _getECMAvailable();
            if (!state.Valid || state.Mode != 1 || state.LastECM != ecma)
            {
                text.text = string.Format("{0} ECM", ecma);
                state.LastECM = ecma;
                state.NoPowerText = false;
            }
            if (!state.Green)
            {
                text.color = Color.green;
                state.Green = true;
                state.Red = false;
            }
            state.Valid = true;
            state.Mode = 1;
            SetActive(__instance, state, true);

            if (flag)
            {
                float num = 0f;
                PowerSystem.ConsumeEnergy(powerRelay, 0.5f * delta, out num);
            }
            return false;
        }

        private static void SetActive(object instance, AntennaState state, bool active)
        {
            if (!state.ActiveKnown || state.ActiveValue != active)
            {
                _activeProperty.SetValue(instance, active, null);
                state.ActiveValue = active;
                state.ActiveKnown = true;
            }
        }

        private static AntennaState CreateAntennaState(object key)
        {
            return new AntennaState();
        }

        private static bool NotificationPrefix(object __instance)
        {
            if (__instance == null)
                return true;

            if (_notificationCountsField == null || _tabKeys == null)
                return true;

            IDictionary counts = _notificationCountsField.GetValue(__instance) as IDictionary;
            if (counts == null)
                return true;

            NotificationState state = NotificationStates.GetValue(__instance, CreateNotificationState);
            int length = _tabKeys.Length;
            if (state.Current == null || state.Current.Length != length)
            {
                state.Current = new int[length];
                state.Last = new int[length];
                for (int i = 0; i < length; i++)
                {
                    IList list = counts[_tabKeys.GetValue(i)] as IList;
                    if (list == null)
                        return true;
                    int count = list.Count;
                    state.Current[i] = count;
                    state.Last[i] = count;
                }
                return true;
            }

            bool same = true;
            for (int i = 0; i < length; i++)
            {
                IList list = counts[_tabKeys.GetValue(i)] as IList;
                if (list == null)
                    return true;
                int count = list.Count;
                state.Current[i] = count;
                if (count != state.Last[i])
                    same = false;
            }

            if (same)
                return false;

            for (int i = 0; i < length; i++)
                state.Last[i] = state.Current[i];
            return true;
        }

        private static NotificationState CreateNotificationState(object key)
        {
            return new NotificationState();
        }
    }
}
