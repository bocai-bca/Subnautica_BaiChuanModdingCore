#nullable disable
using System;
using System.Collections;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BaiChuanModdingCore.Features.ExplosiveTorpedoFixes
{
	/// <summary>
	/// ExplosiveTorpedo 的空 explosionPrefab、非命中爆炸不触发自定义伤害、以及每个
	/// LiveMixin 重复施加爆炸力三个事件路径问题。不修改原模组，也不对伤害做去重。
	/// </summary>
	internal static class ExplosiveTorpedoFixesFeature
	{
		private static ManualLogSource _log;
		private static Harmony _harmony;
		private static Type _torpedoExplodeType;
		private static MethodInfo _onHitMethod;
		private static MethodInfo _explosionMethod;
		private static MethodInfo _getRadiusMethod;
		private static MethodInfo _getDamageMethod;
		private static FieldInfo _sTransformField;
		private static FieldInfo _trailGoField;

		internal static void Initialize(Harmony harmony, ManualLogSource log, MonoBehaviour host)
		{
			_harmony = harmony;
			_log = log;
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

			_log?.LogWarning("[ETFix] ExplosiveTorpedo.TorpedoExplode was not found within 60 seconds; no patches applied.");
		}

		private static Type FindType(string fullName)
		{
			Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
			for (int i = 0; i < assemblies.Length; i++)
			{
				try
				{
					Type type = assemblies[i].GetType(fullName, false);
					if (type != null)
						return type;
				}
				catch
				{
					// 某些动态生成的程序集会在 GetType 时抛异常。
				}
			}

			return null;
		}

		private static bool IsInstanceVoidMethod(MethodInfo method)
		{
			return method != null
				&& !method.IsStatic
				&& method.ReturnType == typeof(void)
				&& method.GetParameters().Length == 0;
		}

		private static bool IsInstanceFloatMethod(MethodInfo method)
		{
			return method != null
				&& !method.IsStatic
				&& method.ReturnType == typeof(float)
				&& method.GetParameters().Length == 0;
		}

		private static bool TryPatch()
		{
			Type type = FindType("ExplosiveTorpedo.TorpedoExplode");
			if (type == null)
				return false;

			try
			{
				_torpedoExplodeType = type;
				_onHitMethod = type.GetMethod("OnHit", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				_explosionMethod = type.GetMethod("Explosion", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				_getRadiusMethod = type.GetMethod("GetRadius", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				_getDamageMethod = type.GetMethod("GetDamage", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				_sTransformField = type.GetField("sTransform", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				_trailGoField = typeof(SeamothTorpedo).GetField("trailGO", BindingFlags.Instance | BindingFlags.NonPublic);

				MethodInfo explodeMethod = typeof(SeamothTorpedo).GetMethod("Explode", BindingFlags.Instance | BindingFlags.NonPublic);
				if (!IsInstanceVoidMethod(_onHitMethod) || !IsInstanceVoidMethod(_explosionMethod) ||
					!IsInstanceVoidMethod(explodeMethod) || !IsInstanceFloatMethod(_getRadiusMethod) ||
					!IsInstanceFloatMethod(_getDamageMethod) || _sTransformField == null ||
					_sTransformField.FieldType != typeof(Transform) || _trailGoField == null ||
					_trailGoField.FieldType != typeof(GameObject))
				{
					_log?.LogWarning("[ETFix] ExplosiveTorpedo/SeamothTorpedo signature mismatch; no patches applied.");
					return true;
				}

				MethodInfo onHitPrefix = typeof(ExplosiveTorpedoFixesFeature).GetMethod(
					"OnHitMarkerPrefix", BindingFlags.Static | BindingFlags.NonPublic);
				MethodInfo explodePrefix = typeof(ExplosiveTorpedoFixesFeature).GetMethod(
					"ExplodePrefix", BindingFlags.Static | BindingFlags.NonPublic);
				MethodInfo explosionPrefix = typeof(ExplosiveTorpedoFixesFeature).GetMethod(
					"ExplosionPrefix", BindingFlags.Static | BindingFlags.NonPublic);
				if (onHitPrefix == null || explodePrefix == null || explosionPrefix == null)
				{
					_log?.LogError("[ETFix] Prefix methods are missing; no patches applied.");
					return true;
				}

				_harmony.Patch(_onHitMethod, new HarmonyMethod(onHitPrefix));
				_harmony.Patch(explodeMethod, new HarmonyMethod(explodePrefix));
				_harmony.Patch(_explosionMethod, new HarmonyMethod(explosionPrefix));
				_log?.LogInfo("[ETFix] installed for ExplosiveTorpedo.TorpedoExplode");
				return true;
			}
			catch (Exception exception)
			{
				_log?.LogWarning("[ETFix] Patch setup failed: " + exception);
				return true;
			}
		}

		private static void OnHitMarkerPrefix(object __instance)
		{
			Component component = __instance as Component;
			if (component == null)
				return;

			if (component.GetComponent<TorpedoExplosionMarker>() == null)
				component.gameObject.AddComponent<TorpedoExplosionMarker>();
		}

		private static bool ExplodePrefix(SeamothTorpedo __instance)
		{
			if (__instance == null || _torpedoExplodeType == null || _onHitMethod == null)
				return true;

			Component custom = __instance.GetComponent(_torpedoExplodeType);
			if (custom == null)
				return true;

			if (__instance.GetComponent<TorpedoExplosionMarker>() == null)
			{
				try
				{
					_onHitMethod.Invoke(custom, null);
					if (__instance.GetComponent<TorpedoExplosionMarker>() == null)
						__instance.gameObject.AddComponent<TorpedoExplosionMarker>();
				}
				catch (Exception exception)
				{
					_log?.LogWarning("[ETFix] Failed to invoke TorpedoExplode.OnHit: " + exception);
				}
			}

			// 自定义鱼雷以 TorpedoExplode.OnHit 结算；跳过原版 Explode，
			// 避免实例化原模组创建的空 explosionPrefab 并泄漏克隆对象。
			CleanupTrail(__instance);
			UnityEngine.Object.Destroy(__instance.gameObject);
			__instance.CancelInvoke();
			return false;
		}

		private static void CleanupTrail(SeamothTorpedo instance)
		{
			if (_trailGoField == null)
				return;

			GameObject trail = _trailGoField.GetValue(instance) as GameObject;
			if (trail == null)
				return;

			trail.transform.parent = null;
			ParticleSystem particles = trail.GetComponent<ParticleSystem>();
			if (particles != null)
				particles.Stop();
		}

		private static bool ExplosionPrefix(object __instance)
		{
			Component component = __instance as Component;
			if (component == null || _sTransformField == null || _getRadiusMethod == null || _getDamageMethod == null)
				return true;

			Transform sTransform = _sTransformField.GetValue(component) as Transform;
			if (sTransform == null)
				return true;

			float radius;
			float damage;
			try
			{
				radius = (float)_getRadiusMethod.Invoke(component, null);
				damage = (float)_getDamageMethod.Invoke(component, null);
			}
			catch (Exception exception)
			{
				_log?.LogWarning("[ETFix] Failed to read Explosion radius/damage; leaving original Explosion untouched: " + exception);
				return true;
			}

			Collider[] hits = Physics.OverlapSphere(sTransform.position, radius, 1);
			if (hits == null || hits.Length == 0)
				return false;

			bool hasLiveMixin = false;
			for (int i = 0; i < hits.Length; i++)
			{
				Collider hit = hits[i];
				if (hit == null)
					continue;

				LiveMixin live = hit.gameObject.GetComponent<LiveMixin>();
				if (live == null)
					continue;

				// 保留原版伤害语义：每个携带 LiveMixin 的 collider 各调用一次
				// TakeDamage，不按 LiveMixin 去重；只把 WorldForces 合并为一次。
				hasLiveMixin = true;
				if (live.IsAlive())
					live.TakeDamage(damage, default(Vector3), (DamageType)7, null);
			}

			if (hasLiveMixin)
				WorldForces.AddExplosion(sTransform.position, DayNightCycle.main.timePassed, 40f, radius * 1.5f);

			return false;
		}
	}

	public class TorpedoExplosionMarker : MonoBehaviour
	{
	}
}
