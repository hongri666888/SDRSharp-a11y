namespace SDRSharp.Radio
{
	public sealed class SideBandDetector
	{
		/// <summary>
		/// 输出直流分量的跟踪值。单边带与双边带解调取的都是 IQ 的实部，
		/// 若零中频处残留载波，这部分会变成纯直流，随音频增益一起被放大，
		/// 增益越大越先顶满量程，音频摆幅被压，听感就是音量越大声音反而越小。
		/// </summary>
		private float _dcAverage;

		/// <summary>直流跟踪收敛系数，48 千样本每秒下约 7 赫兹转折，低于话音基频，不影响可懂度。</summary>
		private const float DcTrackingAlpha = 0.001f;

		/// <summary>首次进入时用当前样本初始化跟踪值，避免上电瞬间的直流冲击被放大成爆音。</summary>
		private bool _dcInitialized;

		public unsafe void Demodulate(Complex* iq, float* audio, int length)
		{
			for (int i = 0; i < length; i++)
			{
				float num = iq[i].Real;
				if (!this._dcInitialized)
				{
					this._dcAverage = num;
					this._dcInitialized = true;
				}
				// 只做跟踪，不做载波突变钳制：单边带的直流本来就接近零，
				// 若照搬 AM 那套按直流大小判断的钳制，判据会恒成立，把输出整段清零。
				float ac = num - this._dcAverage;
				this._dcAverage += SideBandDetector.DcTrackingAlpha * (num - this._dcAverage);
				audio[i] = ac;
			}
		}
	}
}
