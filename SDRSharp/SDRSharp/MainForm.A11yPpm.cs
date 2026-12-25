using System;

namespace SDRSharp
{
	public partial class MainForm
	{
		// PPM 频率校正：整套逻辑都在应用层，SDRSharp.RTLSDR 与 rtlsdr.dll 一行未动。
		//
		// 原理：晶振有相对误差 e 时，硬件实际收到的中心频率是指令值乘 (1 + e)。
		// 想让实际落点等于真频率，就得把指令值除以 (1 + e)，也就是往下压。
		// 这么做的关键好处是软件侧的 _centerFrequency 仍是真频率：频谱刻度、VFO 偏移、
		// 抄收频率全部保持正确，只有"发给硬件的那个数"变了。
		// 残余误差只剩二阶项 e 的平方：30 ppm 在 100 兆赫上是 0.09 赫兹，可以忽略。
		//
		// 与驱动层方案 rtlsdr_set_freq_correction 的差别：
		//   本方案不读硬件回执，不知道自己有没有设成功；但也不需要重开设备，
		//   改值即时生效，出错也不会把设备弄成打不开的状态。
		private const int PpmCoarseStep = 5;

		private const int PpmFineStep = 1;

		// 晶振误差实测很少超过一百 ppm；上限留三百，够覆盖极端板子，
		// 又不至于误按几下就把接收频率挪到听不见的地方。
		private const int PpmLimit = 300;

		private const string PpmSettingKey = "A11y.PpmCorrection";

		// 两个线程共用：界面线程写，调谐线程每秒读很多次。
		// int 赋值本身是原子的，volatile 只是防止读被提到循环外面。
		private volatile int _ppmCorrection = MainForm.NormalizePpm(SDRSharp.Radio.Utils.GetIntSetting(MainForm.PpmSettingKey, 0));

		// 撞墙播报防抖，与自动增益、滤波器阶数同一套：按住键时系统每 30 毫秒补一次，
		// 不压一下就是每秒十几次「已达最大」，把别的声音全盖住。
		private const int PpmWallRepeatMs = 800;
		private string _ppmWallKey;
		private DateTime _ppmWallAt;

		private static int NormalizePpm(int value)
		{
			if (value > MainForm.PpmLimit)
			{
				return MainForm.PpmLimit;
			}
			if (value < -MainForm.PpmLimit)
			{
				return -MainForm.PpmLimit;
			}
			return value;
		}

		/// <summary>
		/// 真频率换算成发给硬件的频率。调谐线程每轮调用一次。
		/// 校正值为 0 时原样返回，连一次浮点运算都不做，
		/// 保证"没开校正"时的行为与改动前逐位一致。
		/// </summary>
		private long ApplyPpmCorrection(long hardwareFrequency)
		{
			int ppm = this._ppmCorrection;
			if (ppm == 0 || hardwareFrequency == 0L)
			{
				return hardwareFrequency;
			}
			return (long)Math.Round((double)hardwareFrequency * 1000000.0 / (1000000.0 + (double)ppm));
		}

		/// <summary>
		/// Ctrl 加 Shift 组粗调一次五 ppm，Shift 组精调一次一 ppm。
		/// 每按一次都念出新的校正值，以及它在当前频点上的等效位移：
		/// 这个值的对错只能靠"调完听感变好还是变差"来判断，
		/// 不给具体数字就没法判断方向。
		/// </summary>
		private void AdjustPpmCorrectionForKeyboard(int direction, bool fine)
		{
			int step = fine ? MainForm.PpmFineStep : MainForm.PpmCoarseStep;
			int current = this._ppmCorrection;
			int next = MainForm.NormalizePpm(current + direction * step);
			bool atWall = (next == current);
			this.SetPpmCorrection(next, atWall);
		}

		private void ResetPpmCorrectionForKeyboard()
		{
			this.SetPpmCorrection(0, false);
		}

		/// <summary>
		/// 波段切换、模式切换、收藏跳转时，把这一格自己的频偏装回去。
		/// 只改字段：不播报、不写全局键、不写格子。
		/// 调谐线程每毫秒比一次"已下发的频率"，字段一变下一轮就按新值重发，不用额外叫醒它；
		/// 写全局键会把"种子"污染成这个波段的私有值，别的波段再继承就串了。
		/// </summary>
		private void RestorePpmCorrection(int value)
		{
			value = MainForm.NormalizePpm(value);
			if (value == this._ppmCorrection)
			{
				return;
			}
			this._ppmCorrection = value;
			if (this._accessibilityAnnouncer != null && this._accessibilityAnnouncer.DiagEnabled)
			{
				// 两个波段号都打：切换半途时 _activeBandIndex 还是旧值，真正被恢复的那一格
				// 由 _bandStateApplicationIndex 指定。只看 band 会把 24 的值误读成 23 的。
				this._accessibilityAnnouncer.Diag("PPM RESTORE value=" + value
					+ " band=" + this._activeBandIndex
					+ " applyBand=" + this._bandStateApplicationIndex
					+ " mode=" + ((this._vfo == null) ? "null" : this._vfo.DetectorType.ToString())
					+ " freq=" + this.Frequency);
			}
		}

		/// <summary>
		/// 切波段或跳收藏后，如果频偏跟着这一格变了，补一句说明。
		/// 不补的话，用户只会听到声音突然变好或变差，却不知道为什么——
		/// 而这恰恰是全套参数里对听感影响最直接的一个。
		/// </summary>
		private string AppendPpmChangeText(string text, int before)
		{
			int now = this._ppmCorrection;
			if (now == before)
			{
				return text;
			}
			return text + ((now == 0) ? "，频率校正归零" : ("，频率校正 " + MainForm.FormatPpmNumber(now) + " ppm"));
		}

		/// <summary>
		/// 只念不改。换设备或者隔天回来，忘了上次设了多少时用。
		/// </summary>
		private void AnnouncePpmCorrection()
		{
			string text = this.BuildPpmText(this._ppmCorrection);
			// 设备对话框里还有一份 ppm，走的是驱动层 rtlsdr_set_freq_correction，
			// 两份同时非零会叠加。只在这一处提醒，不改它的值，也不在启动时啰嗦。
			int driverPpm = SDRSharp.Radio.Utils.GetIntSetting("rtl.frequencyCorrection", 0);
			if (driverPpm != 0)
			{
				text += "。注意设备对话框里还设着 " + MainForm.FormatPpmNumber(driverPpm) + " ppm，两边会叠加，只该用一个";
			}
			string hint = this.OnceHint("ppm-help", "。方向靠试：调完声音更差就按 Ctrl 加 Shift 加 V 往反方向走");
			if (hint != null)
			{
				text += hint;
			}
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SHORTCUT PPM read value=" + this._ppmCorrection);
			}
			this._accessibilityAnnouncer.Announce(text, false);
		}

		private void SetPpmCorrection(int value, bool atWall)
		{
			value = MainForm.NormalizePpm(value);
			int before = this._ppmCorrection;
			// 两个 catch 都不能静默吞掉：写盘失败时用户重启会发现 PPM 回到旧值，
			// 却没有半点解释。失败只在末尾补一句，正常路径一个字都不变。
			bool persistFailed = false;
			if (value != before)
			{
				this._ppmCorrection = value;
				try
				{
					// 全局键仍然写，但身份变了：从"唯一的一份值"变成"新格子的种子"。
					// 哪个波段哪个模式头一回用，就从这里起步，不用凭听感从零再找。
					SDRSharp.Radio.Utils.SaveSetting(MainForm.PpmSettingKey, value);
				}
				catch (Exception ex)
				{
					persistFailed = true;
					this._accessibilityAnnouncer.Diag("PPM save global failed " + ex.GetType().Name + ": " + ex.Message);
				}
				try
				{
					// 同时写进"本波段本模式"自己的格子，和带宽、静噪、AGC 走同一条路。
					// 没有活动波段时这个调用会自己返回，那就只有全局种子记下了这次调整。
					this.SaveCurrentBandState();
				}
				catch (Exception ex)
				{
					persistFailed = true;
					this._accessibilityAnnouncer.Diag("PPM save band state failed " + ex.GetType().Name + ": " + ex.Message);
				}
			}
			string text = this.BuildPpmText(value);
			if (persistFailed)
			{
				text += "，这个设置没能存下来，重启会还原";
			}
			if (atWall)
			{
				text += (value >= MainForm.PpmLimit) ? "，已达最大" : "，已达最小";
			}
			else if (value != 0)
			{
				string hint = this.OnceHint("ppm-help", "。方向靠试：调完声音更差就按 Ctrl 加 Shift 加 V 往反方向走");
				if (hint != null)
				{
					text += hint;
				}
			}
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				long frequency = this.Frequency;
				long shift = (long)Math.Round((double)frequency * (double)Math.Abs(value) / 1000000.0);
				this._accessibilityAnnouncer.Diag("SHORTCUT PPM value=" + value + " from=" + before + " band=" + this._activeBandIndex + " mode=" + (this._vfo == null ? "null" : this._vfo.DetectorType.ToString()) + " freq=" + frequency + " shift=" + shift + " hw=" + this.ApplyPpmCorrection(frequency));
			}
			if (atWall)
			{
				string wallKey = "ppm:" + value;
				bool repeated = (this._ppmWallKey == wallKey)
					&& ((DateTime.Now - this._ppmWallAt).TotalMilliseconds < (double)MainForm.PpmWallRepeatMs);
				this._ppmWallKey = wallKey;
				this._ppmWallAt = DateTime.Now;
				if (repeated)
				{
					return;
				}
			}
			else
			{
				this._ppmWallKey = null;
			}
			// 走防抖通道，和自动增益、滤波器阶数一致：首按立刻出声，连按只念最终值。
			this._accessibilityAnnouncer.Announce(text, true);
		}

		/// <summary>
		/// 启动时念一次当前频偏。它没有任何界面指示，不念的话，用户只能
		/// 靠"声音好像有点偏"去猜，或者按 Ctrl 加 Shift 加 F 才知道。
		/// 措辞故意不带位移量：启动频率还不是用户要听的那个，算了也是误导。
		/// 值为 0 时返回 null，调用方据此跳过——多数人不设校正，
		/// 每次启动都念一句"未启用"只是噪声。
		/// </summary>
		private string BuildStartupPpmText()
		{
			int value = this._ppmCorrection;
			if (this._accessibilityAnnouncer != null && this._accessibilityAnnouncer.DiagEnabled)
			{
				// 不打 freq：启动这一秒 vfoFrequencyEdit 可能还没建好，
				// 而且这时的频率是默认值，对排查没有参考价值。
				this._accessibilityAnnouncer.Diag("STARTUP PPM value=" + value
					+ " band=" + this._activeBandIndex
					+ " mode=" + ((this._vfo == null) ? "null" : this._vfo.DetectorType.ToString()));
			}
			return (value == 0) ? null : ("频率校正 " + MainForm.FormatPpmNumber(value) + " ppm");
		}

		/// <summary>
		/// 不开流的时候没有"已开始接收"那一句，频偏就在这里单独念。
		/// </summary>
		private void AnnounceStartupPpmCorrection()
		{
			if (this._accessibilityAnnouncer == null)
			{
				return;
			}
			string ppmText = this.BuildStartupPpmText();
			if (ppmText == null)
			{
				return;
			}
			this._accessibilityAnnouncer.Announce(ppmText, false);
		}

		private string BuildPpmText(int ppm)
		{
			if (ppm == 0)
			{
				return "频率校正 0 ppm，未启用，硬件按原频率下发";
			}
			long frequency = this.Frequency;
			long shift = (long)Math.Round((double)frequency * (double)Math.Abs(ppm) / 1000000.0);
			string direction = (ppm > 0) ? "下压 " : "上抬 ";
			return "频率校正 " + MainForm.FormatPpmNumber(ppm) + " ppm，硬件指令" + direction + MainForm.FormatPpmShift(shift);
		}

		/// <summary>
		/// PPM 读数的念法：负号念成「负」，与 FormatDecibels、FormatFrequencyWith 同一口径。
		/// 直接拼整数时 TTS 会把「-5」念成「杠五」或「减五」，听不清是正还是负。
		/// </summary>
		private static string FormatPpmNumber(int ppm)
		{
			if (ppm < 0)
			{
				return "负" + (-ppm);
			}
			return ppm.ToString();
		}

		private static string FormatPpmShift(long offsetHz)
		{
			// 十千赫以内保留一位小数。五 ppm 一档时位移量相差三四百赫兹，
			// 取整到千赫会把相邻两档念成同一个数，听不出来自己按了几下。
			long abs = Math.Abs(offsetHz);
			if (abs >= 10000L)
			{
				return ((abs + 500L) / 1000L) + " 千赫";
			}
			if (abs >= 1000L)
			{
				long tenth = (abs + 50L) / 100L;
				if (tenth % 10L == 0L)
				{
					return (tenth / 10L) + " 千赫";
				}
				return (tenth / 10L) + "点" + (tenth % 10L) + " 千赫";
			}
			return abs + " 赫";
		}
	}
}
