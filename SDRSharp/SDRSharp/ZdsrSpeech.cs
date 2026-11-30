using System;
using System.Configuration;
using System.IO;
using System.Runtime.InteropServices;

namespace SDRSharp
{
	/// <summary>
	/// 争渡读屏语音通道（ZDSRAPI）的最小封装。
	/// 只负责：定位 DLL、动态加载、绑定导出函数、调用、按返回码判定可用性。
	/// 不负责文案、不负责格式、不负责回退策略（那是 AccessibilityAnnouncer 的事）。
	///
	/// 设计依据见方案 V2 核对项一：
	///   ZDSRAPI.dll      PE32   x86   （Machine 0x014C）
	///   ZDSRAPI_x64.dll  PE32+  x64   （Machine 0x8664）
	///   两者导出符号一致：InitTTS / Speak / GetSpeakState / StopSpeak / Braille
	///   调用约定 WINAPI == __stdcall，对应 CallingConvention.StdCall
	/// </summary>
	internal static class ZdsrSpeech
	{
		private enum ChannelState
		{
			NotTried,
			Available,
			Unavailable
		}

		// 官方签名：int WINAPI InitTTS(int type, const WCHAR* channelName, BOOL bKeyDownInterrupt)
		[UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
		private delegate int InitTTSDelegate(int type, string channelName, bool keyDownInterrupt);

		// 官方签名：int WINAPI Speak(const WCHAR* text, BOOL bInterrupt)
		[UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
		private delegate int SpeakDelegate(string text, bool interrupt);

		// 官方签名：void WINAPI StopSpeak()
		[UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
		private delegate void StopSpeakDelegate();

		// 官方签名：int WINAPI GetSpeakState()
		// 实测语义（x64 接口，零参数 stdcall）：3 = 正在朗读，4 = 空闲，2 = 未初始化。
		[UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
		private delegate int GetSpeakStateDelegate();

		[DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
		private static extern IntPtr LoadLibrary(string lpFileName);

		[DllImport("kernel32", CharSet = CharSet.Ansi, SetLastError = true)]
		private static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

		[DllImport("kernel32", SetLastError = true)]
		private static extern bool FreeLibrary(IntPtr hModule);

		private static ChannelState _state = ChannelState.NotTried;
		private static IntPtr _hModule = IntPtr.Zero;
		private static InitTTSDelegate _initTts;
		private static SpeakDelegate _speak;
		private static StopSpeakDelegate _stopSpeak;
		private static GetSpeakStateDelegate _getSpeakState;
		// P1.5 对照实验：按键打断开关。默认 true，与旧行为一致。
		private static bool _keyDownInterrupt = true;

		/// <summary>
		/// 通道当前是否可用（已成功初始化且未失效）。
		/// </summary>
		internal static bool IsAvailable
		{
			get { return _state == ChannelState.Available; }
		}

		/// <summary>
		/// 尝试初始化通道。失败不抛异常、不弹框，只把状态标记为不可用。
		/// 成功后使用读屏通道（type=0），沿用用户已调好的语速与语音库。
		/// </summary>
		internal static bool TryInitialize()
		{
			if (_state == ChannelState.Available)
			{
				return true;
			}
			if (_state == ChannelState.Unavailable)
			{
				return false;
			}
			if (!IsEnabledInConfig())
			{
				_state = ChannelState.Unavailable;
				return false;
			}
			string text = FindApiPath();
			if (text == null)
			{
				_state = ChannelState.Unavailable;
				return false;
			}
			try
			{
				_hModule = LoadLibrary(text);
				if (_hModule == IntPtr.Zero)
				{
					_state = ChannelState.Unavailable;
					return false;
				}
				IntPtr procAddress = GetProcAddress(_hModule, "InitTTS");
				IntPtr procAddress2 = GetProcAddress(_hModule, "Speak");
				if (procAddress == IntPtr.Zero || procAddress2 == IntPtr.Zero)
				{
					ReleaseModule();
					_state = ChannelState.Unavailable;
					return false;
				}
				_initTts = (InitTTSDelegate)Marshal.GetDelegateForFunctionPointer(procAddress, typeof(InitTTSDelegate));
				_speak = (SpeakDelegate)Marshal.GetDelegateForFunctionPointer(procAddress2, typeof(SpeakDelegate));
				IntPtr procAddress3 = GetProcAddress(_hModule, "StopSpeak");
				if (procAddress3 != IntPtr.Zero)
				{
					_stopSpeak = (StopSpeakDelegate)Marshal.GetDelegateForFunctionPointer(procAddress3, typeof(StopSpeakDelegate));
				}
				IntPtr procAddress4 = GetProcAddress(_hModule, "GetSpeakState");
				if (procAddress4 != IntPtr.Zero)
				{
					_getSpeakState = (GetSpeakStateDelegate)Marshal.GetDelegateForFunctionPointer(procAddress4, typeof(GetSpeakStateDelegate));
				}
				// type = 0 读屏通道；channelName 为 null（type=0 时被忽略）
				// 按键打断改由 A11y.KeyDownInterrupt 控制（P1.5 对照实验用，默认 true）
				_keyDownInterrupt = ReadBool("A11y.KeyDownInterrupt", true);
				int num = _initTts(0, null, _keyDownInterrupt);
				if (num != 0)
				{
					// 1 版本不匹配；2 争渡未运行或未授权
					ReleaseModule();
					_state = ChannelState.Unavailable;
					return false;
				}
				_state = ChannelState.Available;
				return true;
			}
			catch (Exception)
			{
				ReleaseModule();
				_state = ChannelState.Unavailable;
				return false;
			}
		}

		/// <summary>
		/// 调用 Speak。返回 true 表示已成功交给争渡朗读。
		/// 返回 false 时调用方应回退到标准无障碍事件。
		/// </summary>
		internal static bool Speak(string text, bool interrupt)
		{
			if (_state != ChannelState.Available || _speak == null || string.IsNullOrEmpty(text))
			{
				return false;
			}
			try
			{
				int num = _speak(text, interrupt);
				if (num == 0)
				{
					return true;
				}
				if (num == 1 || num == 2)
				{
					// 版本不匹配 / 争渡未运行或未授权：本次及后续都不可用，等重新探测
					_state = ChannelState.Unavailable;
					return false;
				}
				// 8 命令未成功送达；9 独立通道尚未就绪：属于瞬时问题，保留可用状态
				return false;
			}
			catch (Exception)
			{
				_state = ChannelState.Unavailable;
				return false;
			}
		}

		/// <summary>
		/// 读取朗读状态。3 = 正在朗读，4 = 空闲，2 = 未初始化。
		/// 通道不可用或接口缺失时返回 -1（诊断用，不影响播报逻辑）。
		/// </summary>
		internal static int GetState()
		{
			if (_state != ChannelState.Available || _getSpeakState == null)
			{
				return -1;
			}
			try
			{
				return _getSpeakState();
			}
			catch (Exception)
			{
				return -1;
			}
		}

		/// <summary>
		/// 停止朗读。通道不可用时静默返回。
		/// </summary>
		internal static void Stop()
		{
			if (_state != ChannelState.Available || _stopSpeak == null)
			{
				return;
			}
			try
			{
				_stopSpeak();
			}
			catch (Exception)
			{
			}
		}

		/// <summary>
		/// 复位状态并重新探测。用于"先开程序后开争渡"或争渡崩溃重启后自动恢复。
		/// </summary>
		internal static void ResetAndRetry()
		{
			if (_state == ChannelState.Available)
			{
				return;
			}
			ReleaseModule();
			_state = ChannelState.NotTried;
		}

		private static void ReleaseModule()
		{
			if (_hModule != IntPtr.Zero)
			{
				try
				{
					FreeLibrary(_hModule);
				}
				catch (Exception)
				{
				}
				_hModule = IntPtr.Zero;
			}
			_initTts = null;
			_speak = null;
			_stopSpeak = null;
			// 探测状态的那一个也是函数指针。漏清就是指向已经 FreeLibrary 的代码，
			// 之后 GetState 一调就是访问冲突——try/catch 抓不住 AV，程序直接没。
			_getSpeakState = null;
		}

		private static bool IsEnabledInConfig()
		{
			string text = ConfigurationManager.AppSettings["A11y.ZdsrEnabled"];
			if (string.IsNullOrEmpty(text))
			{
				return true;
			}
			return !string.Equals(text.Trim(), "false", StringComparison.OrdinalIgnoreCase);
		}

		/// <summary>
		/// 读取布尔型配置。缺省或任何非 "false" 的值一律视为 true，
		/// 与 IsEnabledInConfig 的容错口径保持一致。
		/// </summary>
		private static bool ReadBool(string key, bool defaultValue)
		{
			string text = ConfigurationManager.AppSettings[key];
			if (string.IsNullOrEmpty(text))
			{
				return defaultValue;
			}
			return !string.Equals(text.Trim(), "false", StringComparison.OrdinalIgnoreCase);
		}

		/// <summary>
		/// 定位 DLL 全路径。顺序依据方案 V2 核对项一.5：
		/// 配置项 → 环境变量 → Program Files (x86) → Program Files → 裸名兜底。
		/// 注册表探测未纳入（本机安全策略禁止 reg.exe，未验证键值稳定性）。
		/// </summary>
		private static string FindApiPath()
		{
			string configured = ConfigurationManager.AppSettings["A11y.ZdsrApiPath"];
			if (!string.IsNullOrEmpty(configured) && File.Exists(configured))
			{
				return configured;
			}
			// SDRSharp 为 x86 进程，恒加载 32 位接口。保留位数判断以防将来改为 x64。
			string fileName = Environment.Is64BitProcess ? "ZDSRAPI_x64.dll" : "ZDSRAPI.dll";
			string home = Environment.GetEnvironmentVariable("ZDSR_HOME");
			if (!string.IsNullOrEmpty(home))
			{
				string text = Path.Combine(home, fileName);
				if (File.Exists(text))
				{
					return text;
				}
			}
			string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
			if (!string.IsNullOrEmpty(folderPath))
			{
				string text2 = Path.Combine(Path.Combine(Path.Combine(folderPath, "zdsr"), "zdsr"), fileName);
				if (File.Exists(text2))
				{
					return text2;
				}
			}
			string folderPath2 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
			if (!string.IsNullOrEmpty(folderPath2))
			{
				string text3 = Path.Combine(Path.Combine(Path.Combine(folderPath2, "zdsr"), "zdsr"), fileName);
				if (File.Exists(text3))
				{
					return text3;
				}
			}
			// 兜底：交给系统搜索路径解析
			return fileName;
		}
	}
}
