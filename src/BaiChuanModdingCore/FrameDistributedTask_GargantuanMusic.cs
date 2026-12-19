using System;
using System.IO;
using System.Reflection;
using FMOD;
using FMOD.Studio;
using FMODUnity;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BaiChuanModdingCore;

public class FrameDistributedTask_GargantuanMusic: IFrameDistributedTask
{
	/// <summary>
	/// 状态
	/// </summary>
	public enum State
	{
		/// <summary>
		/// 未开始
		/// </summary>
		NOT_STARTED,
		/// <summary>
		/// 正在播放入场
		/// </summary>
		ENTERING,
		/// <summary>
		/// 正在播放中间循环
		/// </summary>
		LOOPING,
		/// <summary>
		/// 正在播放出场
		/// </summary>
		EXITING,
	}
	
	public bool Run()
	{
		switch (state)
		{
			case State.NOT_STARTED:
				if (FindGargantuan() && gargantuanGameObject != null && gargantuanGameObject.activeSelf)
				{
					BaiChuanModdingCore.logger?.LogInfo("GargantuanMusic state to ENTERING");
					state = State.ENTERING;
					needGoingToLooping = false;
					PlaySoundEntering();
				}
				break;
			case State.ENTERING:
				if (needGoingToLooping)
				{
					BaiChuanModdingCore.logger?.LogInfo("GargantuanMusic state to LOOPING");
					state = State.LOOPING;
					PlaySoundLooping();
				}
				break;
			case State.LOOPING:
				if (gargantuanGameObject != null && gargantuanGameObject.activeSelf)
				{
					break;
				}
				BaiChuanModdingCore.logger?.LogInfo("GargantuanMusic state to EXITING");
				state = State.EXITING;
				PlaySoundExiting();
				break;
			case State.EXITING:
				if (FindGargantuan() && gargantuanGameObject != null && gargantuanGameObject.activeSelf)
				{
					BaiChuanModdingCore.logger?.LogInfo("GargantuanMusic state to LOOPING");
					state = State.LOOPING;
					PlaySoundLooping();
					break;
				}
				channelExiting.isPlaying(out bool isplaying);
				if (!isplaying)
				{
					BaiChuanModdingCore.logger?.LogInfo("GargantuanMusic state to NOT_STARTED");
					state = State.NOT_STARTED;
				}
				break;
			default:
				BaiChuanModdingCore.logger?.LogError("FrameDistributedTask_GargantuanMusic state out of range.");
				break;
		}
		return true;
	}

	private static readonly string[] KnownGargantuanPaths =
	{
		// 原版/旧版模组使用的层级
		"Global Root/GargantuanVoid(Clone)",
		// ReturnOfTheAncients 运行时实际观察到的层级
		"SerializerEmptyGameObject/GargantuanVoid(Clone)",
		// 直接挂在 Landscape 下的情况
		"GargantuanVoid(Clone)",
		// 实体被 CellRoot 接管后的可能层级
		"Cells/CellRoot(Clone)/GargantuanVoid(Clone)",
	};

	private static readonly System.Collections.Generic.List<GameObject> Roots = new();

	private static Func<GameObject?>? _getVoidGarg;
	private static bool _resolvedVoidGarg;

	private static void BindVoidGarg()
	{
		// Called only after Main loads. A missing instance is an ordinary result.
		_resolvedVoidGarg = true;
		try
		{
			var type = Type.GetType("RotA.Mono.Singletons.VoidGargSingleton, ReturnOfTheAncients", false);
			var getter = type?.GetMethod("GetVoidGargGameObject", BindingFlags.Static | BindingFlags.Public,
				null, Type.EmptyTypes, null);
			if (getter != null && getter.ReturnType == typeof(GameObject))
			{
				_getVoidGarg = (Func<GameObject?>)Delegate.CreateDelegate(typeof(Func<GameObject>), getter);
				return;
			}
		}
		catch (Exception e)
		{
			BaiChuanModdingCore.logger?.LogWarning("VoidGarg binding failed: " + e.Message);
		}
		BaiChuanModdingCore.logger?.LogWarning("VoidGarg getter unavailable, using Main root search.");
	}

	public static bool FindGargantuan()
	{
		if (gargantuanGameObject != null && gargantuanGameObject.activeSelf) return true;
		Scene sceneMain = SceneManager.GetSceneByName("Main");
		if (!sceneMain.IsValid() || !sceneMain.isLoaded) return false;
		if (!_resolvedVoidGarg) BindVoidGarg();
		gargantuanGameObject = Lookup(sceneMain);
		return gargantuanGameObject != null;
	}

	private static GameObject? Lookup(Scene sceneMain)
	{
		if (_getVoidGarg == null) return SearchRoots(sceneMain);
		GameObject? candidate = _getVoidGarg();
		return candidate != null && candidate.scene == sceneMain && candidate.name == "GargantuanVoid(Clone)"
			? candidate : null;
	}

	private static GameObject? SearchRoots(Scene sceneMain)
	{
		// Main-thread task. Keep capacity, release scene references even on early success.
		try
		{
			sceneMain.GetRootGameObjects(Roots);
			foreach (GameObject root in Roots)
			{
				string name = root.name;
				if (name == "GargantuanVoid(Clone)")
				{
					return root;
				}
				if (name != "Landscape") continue;
				Transform landscape = root.transform;
				foreach (string path in KnownGargantuanPaths)
				{
					if (landscape.Find(path) is not { } match) continue;
					return match.gameObject;
				}
			}
			return null;
		}
		finally
		{
			Roots.Clear();
		}
	}

	public static void PlaySoundEntering()
	{
		try
		{
			FrameDistributedTask_PlayerIntoVoid.channel.stop();
		}
		catch (Exception e)
		{
			BaiChuanModdingCore.logger?.LogError("Exception on trying to stop sound channel of PlayerIntoVoid. E: " + e.Message);
		}
		Bus bus = RuntimeManager.GetBus("bus:/master/nofilter/music");
		RESULT result = bus.getChannelGroup(out ChannelGroup channelGroup);
		if (result != RESULT.OK) return;
		RuntimeManager.LowlevelSystem.playSound(soundEntering, channelGroup, false, out channelEntering);
		channelEntering.setCallback(OnSoundEnd);
	}

	public static void PlaySoundLooping()
	{
		try
		{
			channelLooping.stop();
			channelEntering.stop();
			channelExiting.stop();
		}
		catch (Exception e)
		{
			BaiChuanModdingCore.logger?.LogError("Exception on trying to stop sound channel which is GargantuanMusic.channelEntering. E: " + e.Message);
		}
		Bus bus = RuntimeManager.GetBus("bus:/master/nofilter/music");
		RESULT result = bus.getChannelGroup(out ChannelGroup channelGroup);
		if (result != RESULT.OK) return;
		RuntimeManager.LowlevelSystem.playSound(soundLooping, channelGroup, false, out channelLooping);
		BaiChuanModdingCore.logger?.LogInfo("channelLooping.handle is " + channelLooping.handle);
	}

	public static void PlaySoundExiting()
	{
		try
		{
			channelLooping.stop();
		}
		catch (Exception e)
		{
			BaiChuanModdingCore.logger?.LogError("Exception on trying to stop sound channel which is GargantuanMusic.channelLooping. E: " + e.Message);
		}
		state = State.EXITING;
		Bus bus = RuntimeManager.GetBus("bus:/master/nofilter/music");
		RESULT result = bus.getChannelGroup(out ChannelGroup channelGroup);
		if (result != RESULT.OK) return;
		RuntimeManager.LowlevelSystem.playSound(soundExiting, channelGroup, false, out channelExiting);
	}
	
	public static bool LoadSound()
	{
		string? dirPath = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
		if (dirPath == null)
		{
			BaiChuanModdingCore.logger?.LogWarning("Could not get assembly directory.");
			return false;
		}
		string filePath = Path.Combine(dirPath, "SoundGargantuanEntering");
		if (!File.Exists(filePath))
		{
			BaiChuanModdingCore.logger?.LogWarning("File SoundGargantuanEntering doesn't exist: " + filePath);
			return false;
		}
		RESULT result = RuntimeManager.LowlevelSystem.createSound(filePath, MODE._2D | MODE.LOOP_OFF, out Sound newSound);
		if (result != RESULT.OK)
		{
			BaiChuanModdingCore.logger?.LogWarning("Failed to create sound: " + filePath);
			return false;
		}
		soundEntering = newSound;
		filePath = Path.Combine(dirPath, "SoundGargantuanLooping");
		if (!File.Exists(filePath))
		{
			BaiChuanModdingCore.logger?.LogWarning("File SoundGargantuanLooping doesn't exist: " + filePath);
			return false;
		}
		result = RuntimeManager.LowlevelSystem.createSound(filePath, MODE._2D | MODE.LOOP_NORMAL, out newSound);
		if (result != RESULT.OK)
		{
			BaiChuanModdingCore.logger?.LogWarning("Failed to create sound: " + filePath);
			return false;
		}
		soundLooping = newSound;
		filePath = Path.Combine(dirPath, "SoundGargantuanExiting");
		if (!File.Exists(filePath))
		{
			BaiChuanModdingCore.logger?.LogWarning("File SoundGargantuanExiting doesn't exist: " + filePath);
			return false;
		}
		result = RuntimeManager.LowlevelSystem.createSound(filePath, MODE._2D | MODE.LOOP_OFF, out newSound);
		if (result != RESULT.OK)
		{
			BaiChuanModdingCore.logger?.LogWarning("Failed to create sound: " + filePath);
			return false;
		}
		soundExiting = newSound;
		BaiChuanModdingCore.logger?.LogDebug("Loaded mod music: " + filePath);
		return true;
	}
	
	public static Sound soundEntering;
	public static Sound soundLooping;
	public static Sound soundExiting;
	
	public static Channel channelEntering;
	public static Channel channelLooping;
	public static Channel channelExiting;
	
	public static State state = State.NOT_STARTED;

	public static bool needGoingToLooping = false;

	public static GameObject? gargantuanGameObject;
	
	// 本方法由Deepseek LLM提供
	[AOT.MonoPInvokeCallback(typeof(CHANNEL_CALLBACK))]
	private static RESULT OnSoundEnd(nint channelraw, CHANNELCONTROL_TYPE controltype, CHANNELCONTROL_CALLBACK_TYPE type, nint commanddata1, nint commanddata2)
	{
		if (type == CHANNELCONTROL_CALLBACK_TYPE.END)
		{
			// 声音自然播放结束
			// 注意：可能不在主线程，只设标志位，回主线程再处理 Unity 逻辑
			needGoingToLooping = true;
		}
		return RESULT.OK;
	}
}