using System;

namespace SDRSharp.Radio
{
	public sealed class AmDetector
	{
		private float _avg;

		private float _powerThreshold;

		private int _squelchThreshold;

		private bool _isSquelchOpen;

		/// <summary>
		/// 包络直流分量的跟踪值。AM 解调输出的是 IQ 模值，恒为正，其中绝大部分能量
		/// 是载波本身形成的直流，音频只是叠加在其上的小幅波动。
		/// </summary>
		private float _dcAverage;

		/// <summary>
		/// 直流跟踪的收敛系数。48 千样本每秒下约对应 7 赫兹的转折频率，低于话音基频，
		/// 因此只吃掉直流与缓慢的载波漂移，不损伤可懂度。
		/// </summary>
		private const float DcTrackingAlpha = 0.001f;

		/// <summary>首次进入时用当前样本初始化跟踪值，避免上电瞬间的直流冲击被放大成爆音。</summary>
		private bool _dcInitialized;

		public int SquelchThreshold
		{
			get
			{
				return this._squelchThreshold;
			}
			set
			{
				if (this._squelchThreshold != value)
				{
					this._squelchThreshold = value;
					this._powerThreshold = ((float)this._squelchThreshold / 100f - 1f) * 100f - 50f;
				}
			}
		}

		public bool IsSquelchOpen
		{
			get
			{
				return this._isSquelchOpen;
			}
		}

		public unsafe void Demodulate(Complex* iq, float* audio, int length)
		{
			for (int i = 0; i < length; i++)
			{
				float num = iq[i].Modulus();
				if (!this._dcInitialized)
				{
					this._dcAverage = num;
					this._dcInitialized = true;
				}
				// 先取交流分量再更新跟踪值，避免当前样本把自己的一部分算进直流。
				// 不扣直流的话，下游 StreamControl 会把整个包络（直流加音频）一起乘上音频增益，
				// 增益越大直流越先顶满量程，正半周被削掉，剩下的音频摆幅反而更小，
				// 听感就是音量数值越大、声音反而越小。
				float ac = num - this._dcAverage;
				if (ac > this._dcAverage || ac < -this._dcAverage)
				{
					// 载波电平突变（切模式回来、换频段、重新开流）时，跟踪值还是上一次的，
					// 这个偏差会被音频增益放大成一声爆响。偏差超过直流本身就直接把跟踪值
					// 拉到当前电平，本次输出静音一帧。正常调幅的交流不会超过直流，不会误触。
					this._dcAverage = num;
					ac = 0f;
				}
				this._dcAverage += AmDetector.DcTrackingAlpha * (num - this._dcAverage);
				if (this._squelchThreshold == 0)
				{
					audio[i] = ac;
				}
				else
				{
					float num2 = (float)(20.0 * Math.Log10(1E-60 + (double)num));
					this._avg = 0.99f * this._avg + 0.01f * num2;
					this._isSquelchOpen = (this._avg > this._powerThreshold);
					audio[i] = ac;
					if (!this._isSquelchOpen)
					{
						audio[i] *= 1E-15f;
					}
				}
			}
		}
	}
}
