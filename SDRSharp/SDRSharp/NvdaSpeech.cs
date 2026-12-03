using System;
using System.Runtime.InteropServices;

namespace SDRSharp
{
	/// <summary>
	/// NVDA 读屏语音通道：走 NVDA 官方控制器接口 nvdaControllerClient32.dll。
	///
	/// 为什么是 32 位：本程序固定 x86（见 csproj 的 PlatformTarget），
	/// NVDA 控制器 DLL 分 32/64 两位，位数不对会在加载时直接失败。
	///
	/// 调用约定：nvdaControllerClient 导出的是 __stdcall，参数为 wchar_t*，
	/// 返回 0 表示成功，非 0 表示失败（常见 1717 = 当前没有可用的 RPC 接口，
	/// 也就是 NVDA 没在运行）。
	///
	/// 三条纪律，和 ZdsrSpeech 保持一致：
	///   一 DLL 不在、导出函数对不上、NVDA 没开，一律返回 false，绝不抛到调用方；
	///   二 一旦确认 DLL 本身不可用（找不到文件或找不到符号），本次运行不再尝试，
	///       免得每条播报都白跑一次异常；
	///   三 NVDA 没开是可恢复的，所以只记状态、不做永久否定——用户开起来就能用。
	/// </summary>
	internal static class NvdaSpeech
	{
		// 显式带 32，避免和系统里可能存在的 64 位同名文件混淆。
		private const string DllName = "nvdaControllerClient32.dll";

		[DllImport(DllName, CharSet = CharSet.Unicode)]
		private static extern int nvdaController_testIfRunning();

		[DllImport(DllName, CharSet = CharSet.Unicode)]
		private static extern int nvdaController_speakText(string text);

		[DllImport(DllName)]
		private static extern int nvdaController_cancelSpeech();

		// DllNotFound / EntryPointNotFound 各试一次就够：这两类失败不会自己变好。
		private static bool _dllMissing;
		private static bool _dllSignedOff;

		/// <summary>NVDA 当前是否可用（DLL 在位且 NVDA 正在运行）。只查询，不播报。</summary>
		internal static bool IsAvailable
		{
			get
			{
				if (_dllMissing)
				{
					return false;
				}
				try
				{
					return nvdaController_testIfRunning() == 0;
				}
				catch (Exception ex)
				{
					MarkDllState(ex);
					return false;
				}
			}
		}

		/// <summary>
		/// 送出一句。interrupt 为 true 时先取消 NVDA 正在念的内容，
		/// 与争渡通道的 bInterrupt 语义对齐；false 时交给 NVDA 排队。
		/// </summary>
		internal static bool Speak(string text, bool interrupt)
		{
			if (string.IsNullOrEmpty(text) || _dllMissing)
			{
				return false;
			}
			try
			{
				if (nvdaController_testIfRunning() != 0)
				{
					return false;
				}
				if (interrupt)
				{
					nvdaController_cancelSpeech();
				}
				return nvdaController_speakText(text) == 0;
			}
			catch (Exception ex)
			{
				MarkDllState(ex);
				return false;
			}
		}

		/// <summary>
		/// 只有"文件找不到 / 符号找不到"才永久放弃；其他异常（例如 RPC 断了）
		/// 属于 NVDA 侧临时状态，下次还试。
		/// </summary>
		private static void MarkDllState(Exception ex)
		{
			if (ex is DllNotFoundException || ex is EntryPointNotFoundException || ex is BadImageFormatException)
			{
				_dllMissing = true;
				_dllSignedOff = true;
			}
		}

		/// <summary>给诊断日志用：true 表示"这次是因为 DLL 本身有问题才不支持"。</summary>
		internal static bool DllBroken
		{
			get { return _dllSignedOff; }
		}
	}
}
