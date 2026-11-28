using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BaiChuanModdingCore.Features.AlterraGenMultiFuel
{
	/// <summary>
	/// 让 FCS AlterraGen 的多个燃料并行消耗。
	/// 分配公式参考 BetterBioReactor：
	///   requested / maxSlots * 2f
	/// 再乘以每个燃料的尺寸倍率。
	///
	/// 通过反射接入可选的 FCS_EnergySolutions，避免核心工程硬引用 QMod。
	/// </summary>
	internal static class AlterraGenMultiFuelFeature
	{
		private sealed class State
		{
			public readonly List<object> Techs = new List<object>();
			public readonly List<float> Remaining = new List<float>();
			public readonly List<int> Remove = new List<int>();
			public IList? Container;
			public int MaxSlots;
			public Action<int, int>? ContainerUpdate;
		}

		private static readonly ConditionalWeakTable<object, State> States =
			new ConditionalWeakTable<object, State>();
		private static readonly Dictionary<TechType, float> MultiplierCache =
			new Dictionary<TechType, float>();

		private static ManualLogSource? _log;
		private static Harmony? _harmony;
		private static MonoBehaviour? _host;
		private static ConfigEntry<bool>? _enabled;

		private static Type? _managerType;
		private static FieldInfo? _containerField;
		private static PropertyInfo? _maxSlotsProperty;
		private static PropertyInfo? _containerUpdateProperty;
		private static MethodInfo? _multiplierMethod;
		private static MethodInfo? _getChargesMethod;
		private static IDictionary? _charges;
		private static bool _patched;
		private static bool _running;

		internal static void Initialize(ConfigFile config, Harmony harmony,
			ManualLogSource log, MonoBehaviour host)
		{
			_log = log;
			_harmony = harmony;
			_host = host;
			_enabled = config.Bind(
				"AlterraGenMultiFuel.General",
				"Enable",
				true,
				"是否让 FCS AlterraGen 的多个燃料并行消耗。");

			if (!_enabled.Value)
			{
				return;
			}

			if (_host == null)
			{
				_log?.LogWarning("[AlterraGenMultiFuel] host unavailable");
				return;
			}

			_host.StartCoroutine(Install());
		}

		private static IEnumerator Install()
		{
			if (_running)
			{
				yield break;
			}
			_running = true;

			for (int attempt = 0; attempt < 120; attempt++)
			{
				if (TryInstall())
				{
					_running = false;
					yield break;
				}
				yield return new WaitForSecondsRealtime(0.5f);
			}

			_running = false;
			_log?.LogWarning("[AlterraGenMultiFuel] FCS target not found");
		}

		private static bool TryInstall()
		{
			if (_patched || _harmony == null)
			{
				return _patched;
			}

			try
			{
				Type? manager = FindType(
					"FCS_EnergySolutions.Mods.AlterraGen.Mono.AlterraGenPowerManager");
				if (manager == null)
				{
					return false;
				}

				FieldInfo? container = manager.GetField("_container",
					BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
				PropertyInfo? maxSlots = manager.GetProperty("MaxSlots",
					BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				PropertyInfo? containerUpdate = manager.GetProperty("OnContainerUpdate",
					BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				MethodInfo? multiplier = manager.GetMethod("GetMultiplier",
					BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				MethodInfo? produce = manager.GetMethod("ProducePower",
					BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

				Type? config = FindType("FCS_EnergySolutions.Configuration.Mod");
				MethodInfo? charges = config?.GetMethod("GetBioChargeValues",
					BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

				if (produce == null || container == null || maxSlots == null ||
					multiplier == null || charges == null)
				{
					return false;
				}

				_managerType = manager;
				_containerField = container;
				_maxSlotsProperty = maxSlots;
				_containerUpdateProperty = containerUpdate;
				_multiplierMethod = multiplier;
				_getChargesMethod = charges;

				_harmony.Patch(produce, prefix: new HarmonyMethod(
					typeof(AlterraGenMultiFuelFeature).GetMethod(
						nameof(ProducePowerPrefix),
						BindingFlags.Static | BindingFlags.NonPublic)));
				_patched = true;
				_log?.LogInfo("[AlterraGenMultiFuel] installed");
				return true;
			}
			catch (Exception ex)
			{
				_log?.LogWarning("[AlterraGenMultiFuel] install failed: " + ex.Message);
				return false;
			}
		}

		private static bool ProducePowerPrefix(object __instance, float requested,
			ref float __result)
		{
			State state;
			if (!States.TryGetValue(__instance, out state))
			{
				state = new State();
				States.Add(__instance, state);
			}

			IList? container = state.Container;
			if (container == null)
			{
				container = _containerField?.GetValue(__instance) as IList;
				state.Container = container;
			}

			if (container == null || container.Count == 0 || requested <= 0f)
			{
				__result = 0f;
				return false;
			}

			if (_charges == null)
			{
				_charges = _getChargesMethod?.Invoke(null, null) as IDictionary;
			}
			if (_charges == null)
			{
				return true;
			}

			if (state.MaxSlots <= 0)
			{
				state.MaxSlots = (int)(_maxSlotsProperty?.GetValue(__instance, null) ?? 9);
				if (state.MaxSlots <= 0)
				{
					state.MaxSlots = 9;
				}
			}

			SyncState(state, container, _charges, __instance);

			float perItem = requested / (float)state.MaxSlots * 2f;
			float produced = 0f;
			state.Remove.Clear();

			for (int i = 0; i < container.Count; i++)
			{
				object tech = container[i]!;
				float cap = GetMultiplier(__instance, (TechType)tech) * perItem;
				float remaining = state.Remaining[i];
				float take = Mathf.Min(remaining, cap);

				if (take <= 0f)
				{
					continue;
				}

				state.Remaining[i] = remaining - take;
				produced += take;

				if (state.Remaining[i] <= 0.0001f)
				{
					state.Remove.Add(i);
				}
			}

			for (int i = state.Remove.Count - 1; i >= 0; i--)
			{
				int index = state.Remove[i];
				container.RemoveAt(index);
				state.Techs.RemoveAt(index);
				state.Remaining.RemoveAt(index);
			}

			if (state.Remove.Count > 0)
			{
				if (state.ContainerUpdate == null && _containerUpdateProperty != null)
				{
					state.ContainerUpdate =
						_containerUpdateProperty.GetValue(__instance, null) as Action<int, int>;
				}
				state.ContainerUpdate?.Invoke(container.Count, state.MaxSlots);
			}

			__result = produced;
			return false;
		}

		private static void SyncState(State state, IList container,
			IDictionary charges, object instance)
		{
			bool mismatch = state.Techs.Count != container.Count;
			if (!mismatch)
			{
				for (int i = 0; i < container.Count; i++)
				{
					if (!Equals(state.Techs[i], container[i]))
					{
						mismatch = true;
						break;
					}
				}
			}

			if (!mismatch)
			{
				return;
			}

			List<object> oldTechs = new List<object>(state.Techs);
			List<float> oldRemaining = new List<float>(state.Remaining);
			state.Techs.Clear();
			state.Remaining.Clear();

			for (int i = 0; i < container.Count; i++)
			{
				object tech = container[i]!;
				float full = FullEnergy(instance, tech, charges);
				float remaining = full;

				if (i < oldTechs.Count && Equals(oldTechs[i], tech))
				{
					remaining = Mathf.Min(full, oldRemaining[i]);
				}

				state.Techs.Add(tech);
				state.Remaining.Add(remaining);
			}
		}

		private static float FullEnergy(object instance, object tech, IDictionary charges)
		{
			if (!charges.Contains(tech))
			{
				return 0f;
			}

			float charge = Convert.ToSingle(charges[tech]);
			return charge * GetMultiplier(instance, (TechType)tech);
		}

		private static float GetMultiplier(object instance, TechType tech)
		{
			float cached;
			if (MultiplierCache.TryGetValue(tech, out cached))
			{
				return cached;
			}

			object value = _multiplierMethod!.Invoke(instance, new object[] { tech });
			float multiplier = value == null ? 1f : Convert.ToSingle(value);
			MultiplierCache[tech] = multiplier;
			return multiplier;
		}

		private static Type? FindType(string fullName)
		{
			try
			{
				Type? type = Type.GetType(fullName + ", FCS_EnergySolutions", false);
				if (type != null)
				{
					return type;
				}
			}
			catch
			{
			}

			return AccessTools.TypeByName(fullName);
		}
	}
}
