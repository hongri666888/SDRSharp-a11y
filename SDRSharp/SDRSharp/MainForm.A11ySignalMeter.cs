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
		private int _signalMeterFlushTicks;
		private float _signalMeterLastDb = float.NaN;

		/// <summary>
		/// 上一次的判级（底噪 / 信号 / 强信号）。留着它才能识别「进出信号」这个转折点——
		/// 那是听众唯一真正关心的时刻，比任何音量抖动都重要。
		/// </summary>
		private string _signalMeterLastVerdict;

		/// <summary>20 毫秒一拍，50 拍为一秒：取整秒是为了念出来的节奏稳定。</summary>
		private const int SignalMeterIntervalTicks = 50;

		/// <summary>小于这个变化不播，避免读数微抖就刷屏。</summary>
		private const float SignalMeterChangeDb = 2f;

		/// <summary>
		/// 每五拍（约一百毫秒）检查一次积压的后台播报。
		/// 比整秒快得多，是因为补发的意义就在于「帮助一念完马上补当前值」。
		/// </summary>
		private const int SignalMeterFlushTicks = 5;

		/// <summary>DescribeLevel 在「没有信号」时返回的那一个词，判定与 F2 同源。</summary>
		private const string SignalMeterQuietVerdict = "底噪";

		/// <summary>
		/// DescribeLevel 在「有信号但不算强」时返回的那一个词。
		/// 它和紧跟其后的分贝说的是同一件事，念出来只是多占一秒；
		/// 与巡听那边（MainForm.A11yTour.cs:838 的 verdict != "信号"）同一个口径。
		/// </summary>
		private const string SignalMeterPlainVerdict = "信号";

		/// <summary>分级判语里「信号够强」的那一个词，与 DescribeLevel / DescribeDeltaLevel 同源。</summary>
		private const string SignalMeterStrongVerdict = "强信号";

		private void ToggleSignalMeterForKeyboard()
		{
			// 守听是信号监视的超集：同一套判语，外加自动录音。
			// 两个同时开只会在同一秒念两遍同一句话，所以这里直接拒绝并告诉他去哪儿切。
			// 反过来按守听键时会静默停掉监视：子集让位给超集，不会丢任何东西。
			if (this._watchMode != 0)
			{
				this._accessibilityAnnouncer.Announce("守听已开启，已包含信号监视" + this.OnceHint("watch-covers-meter", "。按 Ctrl 加 Shift 加 X 切换守听"), false);
				return;
			}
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
			string verdict = this.DescribeLevel(level);
			if (verdict == null)
			{
				this._accessibilityAnnouncer.Announce("读数无效，无法监视信号强度", false);
				return;
			}
			this._signalMeterActive = true;
			this._signalMeterTicks = 0;
			this._signalMeterLastDb = level;
			this._signalMeterLastVerdict = verdict;
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SIGNAL METER on level=" + MainForm.FormatDbForDiag(level) + " verdict=" + verdict);
			}
			// 开场就把「有没有台」讲清楚：停在空频率上还要听一串强度数字是最没用的信息。
			if (verdict == MainForm.SignalMeterQuietVerdict)
			{
				this._accessibilityAnnouncer.Announce("当前是底噪，没有信号。开始监视，出现信号时播报", false);
				return;
			}
			this._accessibilityAnnouncer.Announce(this.BuildSignalMeterText(level, verdict, false) + "。开始监视，强度变化时播报", false);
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
			// 长播报（F1 帮助、F2 状态）念的同时，读数只在槽位里滚动覆盖。
			// 这里负责在朗读一空下来时把最新那条补上，而不是等用户再按一次键。
			this._signalMeterFlushTicks++;
			if (this._signalMeterFlushTicks >= MainForm.SignalMeterFlushTicks)
			{
				this._signalMeterFlushTicks = 0;
				this._accessibilityAnnouncer.TryFlushBackground();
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
			string verdict = this.DescribeLevel(level);
			if (verdict == null)
			{
				this.StopSignalMeter("读数无效，已停止监视信号强度");
				return;
			}
			bool quiet = (verdict == MainForm.SignalMeterQuietVerdict);
			bool wasQuiet = (this._signalMeterLastVerdict == null || this._signalMeterLastVerdict == MainForm.SignalMeterQuietVerdict);
			if (quiet && wasQuiet)
			{
				// 一直待在底噪上：18 跳到 22 再跳到 17，这种抖动没有任何信息量，
				// 而它每秒都会发生，念出来只会盖住真正想听的东西。
				// 只把基准值滑到当前值，免得真出现信号时拿一个几分钟前的旧值来比。
				this._signalMeterLastDb = level;
				return;
			}
			bool turned = (quiet != wasQuiet);
			if (!turned && Math.Abs(level - this._signalMeterLastDb) < MainForm.SignalMeterChangeDb)
			{
				return;
			}
			this._signalMeterLastDb = level;
			this._signalMeterLastVerdict = verdict;
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SIGNAL METER level=" + MainForm.FormatDbForDiag(level) + " verdict=" + verdict + (turned ? " turned=1" : string.Empty));
			}
			// 周期提示走后台通道：开着监视再按 F1 或 F2，长句不会被"出现信号"截断。
			// 开监视、停监视这两句仍走 Announce，那是用户刚按过键、正等着听结果。
			this._accessibilityAnnouncer.AnnounceBackground(this.BuildSignalMeterText(level, verdict, turned));
		}

		private void StopSignalMeter(string text)
		{
			if (!this._signalMeterActive)
			{
				return;
			}
			this._signalMeterActive = false;
			this._signalMeterTicks = 0;
			this._signalMeterFlushTicks = 0;
			this._accessibilityAnnouncer.ClearBackgroundPending();
			this._signalMeterLastDb = float.NaN;
			this._signalMeterLastVerdict = null;
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SIGNAL METER off");
			}
			if (!string.IsNullOrEmpty(text))
			{
				this._accessibilityAnnouncer.Announce(text, false);
			}
		}

		/// <summary>
		/// 判级词与 F2 / F6 同源（DescribeLevel），所以同一时刻从哪个入口问都是同一个说法。
		/// 自动播报只报判语与转折，不念分贝数值：精确数值交给 F2 现查。
		/// </summary>
		private string BuildSignalMeterText(float level, string verdict, bool turned)
		{
			if (verdict == MainForm.SignalMeterQuietVerdict)
			{
				// 自动播报不念分贝数值：数值交给 F2 现查，这里只报转折与判语。
				return turned ? "信号消失，底噪" : "底噪";
			}
			// 与信号列表、F2 状态共用同一条拼法，但自动播报关掉分贝（includeDecibels=false）。
			// 转折句（turned）要保留「信号」二字——那是谓语，省了句子就不完整。
			float noise = (this.spectrumAnalyzer == null) ? float.NaN : this.spectrumAnalyzer.GetNoiseFloorInDb();
			return (turned ? "出现" : string.Empty)
				+ MainForm.DescribeLevelReading(verdict, level, noise, turned, false);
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

		// ---- 守听警戒（M34）--------------------------------------------------
		// 与信号监视（I 键）的分工：信号监视是"我在转天线，给我即时反馈"，
		// 守听是"我就钉在这个频率上，有台出现就告诉我，并且录下来"。
		// 判据完全同源（DescribeLevel 的底噪判语），所以 F2、I 键、守听三方说法永远一致。

		/// <summary>0 = 关，1 = 只看，2 = 看并录。一个键循环三态，不另设开关。</summary>
		private int _watchMode;

		/// <summary>二十毫秒一拍，五十拍采一次样，与信号监视同一节拍。</summary>
		private int _watchTicks;

		/// <summary>连续有信号、连续无信号的采样次数。短波衰落时单次采样定不住性，要连续两次。</summary>
		private int _watchSignalSamples;
		private int _watchQuietSamples;

		/// <summary>已确认的信号状态。播报只在它翻转时发生，所以稳态下一条都不念。</summary>
		private bool _watchSignalPresent;

		/// <summary>上一次出现或消失播报的时刻。衰落期反复进出靠它压住刷屏。</summary>
		private int _watchLastAnnounceTick;

		/// <summary>当前这次录音是不是守听自己开的。手动接管与外部停录都要清掉它。</summary>
		private bool _watchRecordByWatch;

		private const int WatchSampleTicks = 50;
		private const int WatchConfirmSamples = 2;
		private const int WatchAnnounceGapMs = 30000;
		private const int WatchMinRecordSeconds = 10;

		/// <summary>
		/// Ctrl 加 Shift 加 X：关，只看，看并录，关。
		/// X 是 Ctrl 加 Shift 组里最后一个空字母（2026-11-28 全仓核过）。
		/// </summary>
		private void CycleWatchMode()
		{
			if (this._watchMode == 0 && this._signalMeterActive)
			{
				// 子集让位给超集。静默停，不再念一句"监视已停止"，因为紧接着就要念守听开启，
				// 两句挤在一起只会让人以为自己按错了键。
				this.StopSignalMeter(null);
			}
			this._watchMode = (this._watchMode + 1) % 3;
			this._watchTicks = 0;
			this._watchSignalSamples = 0;
			this._watchQuietSamples = 0;
			this._watchSignalPresent = false;
			this._watchLastAnnounceTick = 0;
			if (this._watchMode == 0)
			{
				bool recording = this._watchRecordByWatch && this._audioRecorder != null;
				this._watchRecordByWatch = false;
				this.WatchDiag("WATCH off recording=" + (recording ? "1" : "0"));
				if (recording)
				{
					// 停录这句自带时长和文件位置，不再补一句"守听已关闭"：原因里已经写明了。
					this.StopRecordingAndAnnounce("守听已关闭");
					return;
				}
				this._accessibilityAnnouncer.Announce("守听已关闭", false);
				return;
			}
			float level;
			string reason;
			if (!this.TryReadTunedSignalLevel(out level, out reason))
			{
				// 读不到就不关。频谱关着、接收停着都是随时能恢复的状态，
				// 自动关掉会让人以为还在守，其实早就不看了。
				this.WatchDiag("WATCH mode=" + this._watchMode + " blind reason=" + reason);
				this._accessibilityAnnouncer.Announce(this.BuildWatchModeText() + "。" + reason + "，现在听不到信号，恢复后自动播报", false);
				return;
			}
			string verdict = this.DescribeLevel(level);
			if (verdict == null)
			{
				this.WatchDiag("WATCH mode=" + this._watchMode + " blind verdict=null");
				this._accessibilityAnnouncer.Announce(this.BuildWatchModeText() + "。读数无效，现在听不到信号，恢复后自动播报", false);
				return;
			}
			bool quiet = (verdict == MainForm.SignalMeterQuietVerdict);
			// 用户刚按完键，正等答案：这一次直接当起点，不走"连续两次确认"。
			this._watchSignalPresent = !quiet;
			if (quiet)
			{
				this._watchQuietSamples = MainForm.WatchConfirmSamples;
			}
			else
			{
				this._watchSignalSamples = MainForm.WatchConfirmSamples;
			}
			this.WatchDiag("WATCH mode=" + this._watchMode + " level=" + MainForm.FormatDbForDiag(level) + " verdict=" + verdict);
			// 切换时念一次当前判语：门限合不合理，听这一句就能判断。
			this._accessibilityAnnouncer.Announce(this.BuildWatchModeText() + "。" + this.BuildSignalMeterText(level, verdict, false), false);
			if (this._watchMode == 2 && !quiet)
			{
				// 切到看并录时信号已经在了：立刻开录，不然得等它消失再出现。
				this.StartWatchRecording();
			}
		}

		private string BuildWatchModeText()
		{
			return (this._watchMode == 2) ? "守听已开启，出现信号自动录音" : "守听已开启，只看不录";
		}

		/// <summary>
		/// 与 SignalMeterTick 挂在同一个二十毫秒频谱定时器上，不新开 Timer。
		/// </summary>
		private void WatchTick()
		{
			if (this._watchMode == 0)
			{
				return;
			}
			// 守听开的录音被外部停掉了：采样率变化、到时长上限、磁盘快满、接收停止，
			// 这四种都由 RecorderTimerTick 或关闭流程处理，原因已经念过。
			// 这里只负责把守听退回只看：录音没了还报"看并录"，就是在骗人。
			if (this._watchRecordByWatch && this._audioRecorder == null)
			{
				this._watchRecordByWatch = false;
				this._watchMode = 1;
				this.WatchDiag("WATCH record ended externally mode=1");
				this._accessibilityAnnouncer.Announce("守听录音已结束，守听退回只看", false);
			}
			this._watchTicks++;
			if (this._watchTicks < MainForm.WatchSampleTicks)
			{
				return;
			}
			this._watchTicks = 0;
			float level;
			string reason;
			if (!this.TryReadTunedSignalLevel(out level, out reason))
			{
				// 保持开启、不播报。只清连续计数：恢复后不能拿几分钟前的旧计数直接定性。
				this._watchSignalSamples = 0;
				this._watchQuietSamples = 0;
				return;
			}
			string verdict = this.DescribeLevel(level);
			if (verdict == null)
			{
				this._watchSignalSamples = 0;
				this._watchQuietSamples = 0;
				return;
			}
			bool quiet = (verdict == MainForm.SignalMeterQuietVerdict);
			if (quiet)
			{
				this._watchSignalSamples = 0;
				this._watchQuietSamples++;
			}
			else
			{
				this._watchQuietSamples = 0;
				this._watchSignalSamples++;
			}
			// 录音的停止判断独立于播报：播报有三十秒节流，录音不能跟着节流走，
			// 否则一个已经空了的频率会被录上半小时底噪。
			// 最小十秒是为了不让一闪而过的衰落留下一串碎片文件。
			if (this._watchMode == 2 && this._watchRecordByWatch && this._audioRecorder != null
				&& this._watchQuietSamples >= MainForm.WatchConfirmSamples
				&& this._audioRecorder.ElapsedSeconds >= (double)MainForm.WatchMinRecordSeconds)
			{
				this._watchRecordByWatch = false;
				this._watchSignalPresent = false;
				this.NoteListenLogWatchEvent(false);
				this.WatchDiag("WATCH fall stop record level=" + MainForm.FormatDbForDiag(level));
				// 停录这句本身就带"信号消失"，还要报时长和文件位置。
				// 拆成两句念会变成两条互不相干的短句，听的人还得自己拼。
				this.StopRecordingAndAnnounce("信号消失，底噪");
				return;
			}
			if (!this._watchSignalPresent && this._watchSignalSamples >= MainForm.WatchConfirmSamples)
			{
				this._watchSignalPresent = true;
				this.NoteListenLogWatchEvent(true);
				bool allowed = this.CanAnnounceWatchEvent();
				this.WatchDiag("WATCH rise level=" + MainForm.FormatDbForDiag(level) + " verdict=" + verdict + " announce=" + (allowed ? "1" : "0"));
				if (allowed)
				{
					// 后台通道：用户可能正在听 F1 或 F2，长句不该被这半句截断。
					this._accessibilityAnnouncer.AnnounceBackground(this.BuildSignalMeterText(level, verdict, true));
				}
				if (this._watchMode == 2)
				{
					this.StartWatchRecording();
				}
				return;
			}
			if (this._watchSignalPresent && this._watchQuietSamples >= MainForm.WatchConfirmSamples)
			{
				this._watchSignalPresent = false;
				this.NoteListenLogWatchEvent(false);
				bool allowed = this.CanAnnounceWatchEvent();
				this.WatchDiag("WATCH fall level=" + MainForm.FormatDbForDiag(level) + " verdict=" + verdict + " announce=" + (allowed ? "1" : "0"));
				if (allowed)
				{
					this._accessibilityAnnouncer.AnnounceBackground(this.BuildSignalMeterText(level, verdict, true));
				}
			}
		}

		/// <summary>
		/// 开一次守听录音。启动失败（磁盘不足、目录写不进、接收已停）时原因已经念过，
		/// 这里只负责把状态退回只看：停在"看并录"却什么都没录，比不录更糟。
		/// </summary>
		private void StartWatchRecording()
		{
			if (this._watchMode != 2 || this._audioRecorder != null)
			{
				return;
			}
			this.StartRecordingCore(true);
			if (this._audioRecorder == null)
			{
				this._watchMode = 1;
				this.WatchDiag("WATCH record start failed mode=1");
				this._accessibilityAnnouncer.Announce("守听退回只看", false);
			}
		}

		/// <summary>
		/// 出现与消失在三十秒内只念一次。衰落期一分钟能进出十次，
		/// 每次都念只会把真正想听的内容盖掉。状态本身照常翻转，只是不出声。
		/// </summary>
		private bool CanAnnounceWatchEvent()
		{
			int now = Environment.TickCount;
			if (this._watchLastAnnounceTick != 0 && unchecked(now - this._watchLastAnnounceTick) < MainForm.WatchAnnounceGapMs)
			{
				return false;
			}
			this._watchLastAnnounceTick = now;
			return true;
		}

		private void WatchDiag(string text)
		{
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag(text);
			}
		}

		/// <summary>日志里统一一位小数，方便脚本按数值排序比对。</summary>
		private static string FormatDbForDiag(float level)
		{
			return level.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
		}
	}
}
