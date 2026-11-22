namespace SDRSharp.Common
{
	/// <summary>
	/// 可选的前端手动增益控制接口。只有实际支持统一档位调节的设备才实现。
	/// </summary>
	public interface IFrontendGainControl
	{
		/// <summary>
		/// 按设备档位调整增益。成功时返回当前实际增益（0.1 dB 为单位）；
		/// 不可调时返回 false，并给出可直接播报的原因。
		/// </summary>
		bool TryAdjustGain(int stepDelta, out int gainTenthsDb, out string failureReason);
	}
}
