using System;

namespace SDRSharp
{
	public partial class MainForm
	{
		/// <summary>
		/// 信号强度监视。F2 已经会念当前强度，但它一次念一长串（频率、波段、模式、带宽、
		/// 采样率、调谐方式），调天线时每掰一下按一次太重。这里只做一件事：
		/// 按一次进入监视，之后每秒检查一次，强度变化超过 2 分贝才念一句，再按一次退出。
		/// 对盲人用户，这是唯一能「边转天线边听强度走向」的办法。
		/// </summary>
		private bool _signalMeterActive;
		private int _signalMeterTicks;
		private float _signalMeterLastDb = float.NaN;

		/// <summary>20 毫秒一拍，50 拍为一秒：取整秒是为了念出来的节奏稳定。</summary>
		private const int SignalMeterIntervalTicks = 50;

		/// <summary>小于这个变化不播，避免读数微抖就刷屏。</summary>
		private const float SignalMeterChangeDb = 2f;

		private void ToggleSignalMeterForKeyboard()
		{
			if (this._signalMeterActive)
			{
				this.StopSignalMeter("已停止监视信号强度");
				return;
			}
			// 先试读一次：读不到就直接说原因，不进入一个只会空转的监视状态。
			float level;
			string reason;
			if (!this.TryReadTunedSignalLevel(out level, out reason))
			{
				this._accessibilityAnnouncer.Announce(reason + "，无法监视信号强度", false);
				return;
			}
			this._signalMeterActive = true;
			this._signalMeterTicks = 0;
			this._signalMeterLastDb = level;
			string text = this.BuildSignalMeterText(level);
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SIGNAL METER on level=" + MainForm.FormatDbForDiag(level));
			}
			this._accessibilityAnnouncer.Announce(text + "。开始监视，强度变化时自动播报", false);
		}

		/// <summary>
		/// 由既有的 20 毫秒频谱定时器驱动，不新开 Timer——与看门狗、设备监听同一套做法。
		/// </summary>
		private void SignalMeterTick()
		{
			if (!this._signalMeterActive)
			{
				return;
			}
			this._signalMeterTicks++;
			if (this._signalMeterTicks < MainForm.SignalMeterIntervalTicks)
			{
				return;
			}
			this._signalMeterTicks = 0;
			float level;
			string reason;
			if (!this.TryReadTunedSignalLevel(out level, out reason))
			{
				// 接收停了或者频谱被关掉：自己退出，别让用户对着一个不响的开关反复按。
				this.StopSignalMeter(reason + "，已停止监视信号强度");
				return;
			}
			if (Math.Abs(level - this._signalMeterLastDb) < MainForm.SignalMeterChangeDb)
			{
				return;
			}
			this._signalMeterLastDb = level;
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SIGNAL METER level=" + MainForm.FormatDbForDiag(level));
			}
			this._accessibilityAnnouncer.Announce(this.BuildSignalMeterText(level), false);
		}

		private void StopSignalMeter(string text)
		{
			if (!this._signalMeterActive)
			{
				return;
			}
			this._signalMeterActive = false;
			this._signalMeterTicks = 0;
			this._signalMeterLastDb = float.NaN;
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SIGNAL METER off");
			}
			if (!string.IsNullOrEmpty(text))
			{
				this._accessibilityAnnouncer.Announce(text, false);
			}
		}

		private string BuildSignalMeterText(float level)
		{
			string text = "信号强度 " + MainForm.FormatDecibels(level);
			if (this.spectrumAnalyzer != null)
			{
				float noise = this.spectrumAnalyzer.GetNoiseFloorInDb();
				if (!float.IsNaN(noise))
				{
					int over = (int)Math.Round((double)(level - noise));
					text += "，比底噪高 " + over + " 分贝";
				}
			}
			return text;
		}

		/// <summary>
		/// 读当前调谐频率那一格的电平。判断条件与 DescribeCurrentSignalStatus 同源，
		/// 但故意独立成一份：那条路径服务 F2，动它风险大，这里宁可重复二十行。
		/// </summary>
		private bool TryReadTunedSignalLevel(out float level, out string reason)
		{
			level = float.NaN;
			reason = null;
			if (this._streamControl == null || !this._streamControl.IsPlaying)
			{
				reason = "接收已停止";
				return false;
			}
			if (this.spectrumAnalyzer == null || !this.spectrumAnalyzer.Visible
				|| this.spectrumPanel == null || !this.spectrumPanel.Visible)
			{
				reason = "频谱未显示";
				return false;
			}
			if ((DateTime.Now - this._lastSpectrumLevelUpdate).TotalMilliseconds > 1000.0)
			{
				reason = "数据未就绪";
				return false;
			}
			int bins = this.spectrumAnalyzer.SpectrumBinCount;
			if (bins <= 0)
			{
				reason = "数据未就绪";
				return false;
			}
			int bandwidth = this.spectrumAnalyzer.DisplayedBandwidth;
			if (bandwidth <= 0)
			{
				reason = "显示范围无效";
				return false;
			}
			long left = this.spectrumAnalyzer.GetFrequencyAtBin(0);
			long right = this.spectrumAnalyzer.GetFrequencyAtBin(bins - 1);
			long frequency = this.vfoFrequencyEdit.Frequency;
			if (frequency < left || frequency > right)
			{
				reason = "当前频率不在显示范围内";
				return false;
			}
			int bin = (int)((frequency - left) * (long)bins / (long)bandwidth);
			if (bin < 0)
			{
				bin = 0;
			}
			else if (bin >= bins)
			{
				bin = bins - 1;
			}
			float value = this.spectrumAnalyzer.GetLevelInDb(bin);
			if (float.IsNaN(value))
			{
				reason = "读数无效";
				return false;
			}
			float span = this.spectrumAnalyzer.GetSpectrumSpanInDb();
			if (!float.IsNaN(span) && span < 2f)
			{
				reason = "频谱空白";
				return false;
			}
			level = value;
			return true;
		}

		/// <summary>日志里统一一位小数，方便脚本按数值排序比对。</summary>
		private static string FormatDbForDiag(float level)
		{
			return level.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
		}
	}
}
