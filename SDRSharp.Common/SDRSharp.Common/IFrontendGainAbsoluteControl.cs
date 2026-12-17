namespace SDRSharp.Common
{
	/// <summary>
	/// 可选的前端绝对增益控制接口。与 IFrontendGainControl 的按档步进不同，
	/// 这套接口按「0.1 dB 增益值」读/设，供按波段恢复固定增益。
	/// 只有能给出离散增益档位的设备才实现；其余前端不实现即为「不支持」。
	/// </summary>
	public interface IFrontendGainAbsoluteControl
	{
		/// <summary>
		/// 读当前实际增益（0.1 dB）。正交采样且调谐器 AGC 关闭时才有一把手动增益可读。
		/// </summary>
		bool TryGetGainTenthsDb(out int gainTenthsDb, out string failureReason);

		/// <summary>
		/// 按目标增益值（0.1 dB）取最近一档设置，返回实际落到的增益。
		/// </summary>
		bool TrySetGainTenthsDb(int targetTenthsDb, out int actualGainTenthsDb, out string failureReason);

		/// <summary>
		/// 读调谐器 AGC 当前开关。只要设备就绪即可读，与采样方式无关
		/// （直采时调谐器被旁路，但开关状态仍保留，按波段恢复前需要先知道它）。
		/// </summary>
		bool TryGetTunerAgc(out bool enabled, out string failureReason);

		/// <summary>
		/// 设调谐器 AGC 开关，供按波段恢复「前端策略 = AGC 开/关 + 手动增益」。
		/// 直采时调谐器被旁路，设置失败；幂等，目标状态与当前一致也算成功。
		/// </summary>
		bool TrySetTunerAgc(bool enabled, out string failureReason);
	}
}
