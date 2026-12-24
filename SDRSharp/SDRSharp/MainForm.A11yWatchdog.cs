using SDRSharp.Radio;
using System;
using System.Threading;

namespace SDRSharp
{
	public partial class MainForm
	{
		/// <summary>
		/// 接收链路看门狗。目的只有一个：设备掉了、音频断了、整条链路停了，
		/// 也要让读屏用户听到一句人话，而不是对着静音猜发生了什么。
		/// 两个计数各计各的，才能分清到底是"信号没了"还是"声音没了"。
		/// </summary>
		private const int WatchdogIdleMs = 3000;

		/// <summary>
		/// 「有数据但没声音」的门限。缓冲块数照常在涨，可样本峰值低于这个值就按静音算。
		/// 正常话音频带峰值在 0.01 以上；静噪把样本乘成 1E-15、音量压到零、AGC 衰到底都在它之下。
		/// </summary>
		private const float WatchdogAudiblePeak = 1e-4f;

		/// <summary>静音持续多久才报。太短会和「换台瞬间静噪关一下」混在一起。</summary>
		private const int WatchdogSilentMs = 2500;

		/// <summary>「已恢复」需要持续有声这么久才报，防底噪偶尔越过门限被误判成恢复。</summary>
		private const int WatchdogRecoverMs = 1000;

		private IqLivenessTap _iqLivenessTap;
		private long _watchdogIqBlocks;
		private long _watchdogAudioBuffers;
		private long _watchdogPrevIqBlocks;
		private long _watchdogPrevAudioBuffers;
		private int _watchdogIqIdleSince;
		private int _watchdogAudioIdleSince;
		private int _watchdogState;
		private bool _watchdogPlaying;
		private int _watchdogAudioAudible;
		private int _watchdogAudibleSince;
		private int _watchdogSilentSince;
		private bool _watchdogSilentState;
		private bool _watchdogEverAudible;
		private int _watchdogLastPeakMicro;
		private double _watchdogSampleRate;

		/// <summary>
		/// 快捷键切静音时已经即时念过「已静音」/「已取消静音，音量 N」，
		/// 看门狗对同一次切换再补一句「已静音」/「已恢复」，同一件事就念了两遍。
		/// 这里记下快捷键刚播过的方向，只压紧跟其后的那一条看门狗播报（且只用一次）。
		/// </summary>
		private const int WatchdogMuteShortcutCoverMs = 6000;
		private bool _watchdogSkipMutedSpeech;
		private int _watchdogSkipMutedTick;
		private bool _watchdogSkipRecoveredSpeech;
		private int _watchdogSkipRecoveredTick;

		/// <summary>快捷键切静音/取消静音后调用，告诉看门狗这一句已经即时念过。</summary>
		private void NoteMuteShortcutAnnounced(bool muted)
		{
			int now = Environment.TickCount;
			if (muted)
			{
				// 反向作废：上一轮没等到转移的取消静音标记不能拿来压这一轮。
				this._watchdogSkipRecoveredSpeech = false;
				this._watchdogSkipMutedSpeech = true;
				this._watchdogSkipMutedTick = now;
			}
			else
			{
				this._watchdogSkipMutedSpeech = false;
				this._watchdogSkipRecoveredSpeech = true;
				this._watchdogSkipRecoveredTick = now;
			}
		}

		/// <summary>
		/// 计数走这个方法，不从嵌套类里对字段取 ref：
		/// MainForm 的继承链上有 MarshalByRefObject（Control 的祖先），
		/// 外部对实例字段取 ref 会报 CS0197。单域进程本无实际风险，
		/// 但没必要在构建日志里留这条噪音。
		/// </summary>
		private void NoteIqBlock()
		{
			Interlocked.Increment(ref this._watchdogIqBlocks);
		}

		/// <summary>
		/// 只做一次自增的裸钩子，挂在 RawIQ 上：每来一块 IQ 就自增一次。
		/// 不参与运算、不分配内存、不加锁，热路径代价可以忽略。
		/// </summary>
		private sealed class IqLivenessTap : IIQProcessor
		{
			private readonly MainForm _owner;
			private bool _enabled = true;

			public IqLivenessTap(MainForm owner)
			{
				this._owner = owner;
			}

			public bool Enabled
			{
				get { return this._enabled; }
				set { this._enabled = value; }
			}

			public double SampleRate
			{
				set { }
			}

			public unsafe void Process(Complex* buffer, int length)
			{
				this._owner.NoteIqBlock();
			}
		}

		/// <summary>在构造函数里挂一次，之后永不注销；Enabled 恒为真即可。</summary>
		private void InstallWatchdog()
		{
			this._iqLivenessTap = new IqLivenessTap(this);
			this._hookManager.RegisterStreamHook(this._iqLivenessTap, ProcessorType.RawIQ);
		}

		/// <summary>
		/// 由既有的 20 毫秒定时器驱动，不新增定时器：
		/// 每拍只做几次整数比较，停流时立刻返回，运行越久也不会越慢。
		/// 判据是"连续 WatchdogIdleMs 没有新数据"，一闪而过的抖动不算。
		/// </summary>
		private void WatchdogTick()
		{
			if (this._streamControl == null)
			{
				return;
			}
			if (!this._streamControl.IsPlaying)
			{
				this._watchdogPlaying = false;
				this._watchdogState = 0;
				this._watchdogSilentState = false;
				this._watchdogEverAudible = false;
				return;
			}

			int now = Environment.TickCount;
			long iqBlocks = Interlocked.Read(ref this._watchdogIqBlocks);
			long audioBuffers = Interlocked.Read(ref this._watchdogAudioBuffers);

			if (!this._watchdogPlaying)
			{
				// 刚起流：以此刻的累计值为基准，不拿上一轮的数做差。
				this._watchdogPlaying = true;
				this._watchdogPrevIqBlocks = iqBlocks;
				this._watchdogPrevAudioBuffers = audioBuffers;
				this._watchdogIqIdleSince = now;
				this._watchdogAudioIdleSince = now;
				this._watchdogAudibleSince = now;
				this._watchdogSilentSince = now;
				this._watchdogSilentState = false;
				this._watchdogEverAudible = false;
				this._watchdogState = 0;
			}

			if (iqBlocks != this._watchdogPrevIqBlocks)
			{
				this._watchdogPrevIqBlocks = iqBlocks;
				this._watchdogIqIdleSince = now;
			}
			if (audioBuffers != this._watchdogPrevAudioBuffers)
			{
				this._watchdogPrevAudioBuffers = audioBuffers;
				this._watchdogAudioIdleSince = now;
			}

			// 缓冲块数只证明「音频链路在跑」。静噪把样本乘成 1E-15、音量归零、AGC 衰减到底这些
			// 情况块数照样在涨，读屏用户却突然听不见，界面上还在接收——所以再判一层峰值。
			int audible = System.Threading.Volatile.Read(ref this._watchdogAudioAudible);
			if (audible != 0)
			{
				this._watchdogAudibleSince = now;
				this._watchdogEverAudible = true;
			}
			else
			{
				this._watchdogSilentSince = now;
			}
			// 扫描和巡听期间声音本来就被静音，那是设计如此，不能当故障报。
			bool scanning = this._scanActive || this._tourListening;
			if (scanning)
			{
				this._watchdogAudibleSince = now;
				this._watchdogSilentSince = now;
				this._watchdogSilentState = false;
			}
			int previousState = this._watchdogState;
			int state;
			bool iqIdle = unchecked(now - this._watchdogIqIdleSince) >= MainForm.WatchdogIdleMs;
			bool audioIdle = unchecked(now - this._watchdogAudioIdleSince) >= MainForm.WatchdogIdleMs;
			// 进出都做迟滞：进「声音没了」要连续静音 SilentMs，出要连续有声 RecoverMs。
			// 起流后从没出过声（设备暖机中）且没开静音就不报；用户主动开静音照常报。
			bool muted = this._vfo != null && this._vfo.Muted;
			if (!scanning && (this._watchdogEverAudible || muted) && !this._watchdogSilentState
				&& unchecked(now - this._watchdogAudibleSince) >= MainForm.WatchdogSilentMs)
			{
				this._watchdogSilentState = true;
			}
			else if (!scanning && this._watchdogSilentState
				&& unchecked(now - this._watchdogSilentSince) >= MainForm.WatchdogRecoverMs)
			{
				this._watchdogSilentState = false;
			}
			bool audioSilent = !scanning && this._watchdogSilentState;
			if (iqIdle && audioIdle)
			{
				state = 1;
			}
			else if (iqIdle)
			{
				state = 2;
			}
			else if (audioIdle)
			{
				state = 3;
			}
			else if (audioSilent)
			{
				state = 4;
			}
			else
			{
				state = 0;
			}

			if (state != previousState)
			{
				this._watchdogState = state;
				// 扫描/巡听接管会静默清掉「声音没了」态，这个 4→0 是接管造成的假恢复，
				// 不是声音真的回来——否则每次按 F9 / Ctrl+F9 开巡听都会冒一句「已恢复」。
				if (!(scanning && previousState == 4))
				{
					this.ReportWatchdogState(state, previousState, iqBlocks, audioBuffers);
				}
			}

			this.WatchdogCheckSampleRate();
		}

		/// <summary>状态只在"变化"时播一次，恢复时也报一句，避免反复打断。</summary>
		private void ReportWatchdogState(int state, int previousState, long iqBlocks, long audioBuffers)
		{
			if (this._accessibilityAnnouncer == null)
			{
				return;
			}
			this._accessibilityAnnouncer.Diag("WATCHDOG state=" + state
				+ " from=" + previousState
				+ " iq=" + iqBlocks
				+ " audio=" + audioBuffers);
			if (state == 4 && this._accessibilityAnnouncer.DiagEnabled)
			{
				SDRSharp.Radio.DetectorType silentDetector = (this._vfo == null)
					? SDRSharp.Radio.DetectorType.AM
					: this._vfo.DetectorType;
				bool squelchOn = this.useSquelchCheckBox != null && this.useSquelchCheckBox.Checked;
				this._accessibilityAnnouncer.Diag("SILENCE det=" + silentDetector
					+ " muted=" + ((this._vfo != null && this._vfo.Muted) ? "1" : "0")
					+ " squelch=" + (squelchOn ? "1" : "0")
					+ " open=" + ((this._vfo != null && this._vfo.IsSquelchOpen) ? "1" : "0")
					+ " thr=" + this.SquelchThreshold
					+ " vol=" + this.AudioGain
					+ " peak=" + (System.Threading.Volatile.Read(ref this._watchdogLastPeakMicro) / 1000000.0).ToString("0.000000")
					+ " freq=" + this.Frequency);
			}
			switch (state)
			{
				case 1:
					if (this.DeviceChangeHappenedAgo(MainForm.DeviceChangeWindowMs))
					{
						this._accessibilityAnnouncer.Announce("接收已停止，可能接收设备被拔出，检查 USB 后按开始重新启动", false);
					}
					else
					{
						this._accessibilityAnnouncer.Announce("接收已停滞，按开始重新启动", false);
					}
					break;
				case 2:
					if (this.DeviceChangeHappenedAgo(MainForm.DeviceChangeWindowMs))
					{
						this._accessibilityAnnouncer.Announce("信号中断，可能接收设备被拔出，检查 USB 连接", false);
					}
					else
					{
						this._accessibilityAnnouncer.Announce("信号中断，请检查设备连接", false);
					}
					break;
				case 3:
					if (this.DeviceChangeHappenedAgo(MainForm.DeviceChangeWindowMs))
					{
						this._accessibilityAnnouncer.Announce("音频输出中断，可能输出设备被拔出，检查输出设备", false);
					}
					else
					{
						this._accessibilityAnnouncer.Announce("音频输出中断，请检查输出设备", false);
					}
					break;
				case 4:
					if (this.SilentAudioNeedsSpeech())
					{
						// 静音是用户自己按出来的状态，长句「声音没了，接收还在；静音开着，按…取消静音」
						// 复述的是谁都知道的事，只留一句「已静音」。其余情况（音量被压到零等）
						// 用户看不出原因，才把音量与静噪状态报出来。
						if (this._vfo != null && this._vfo.Muted)
						{
							// 快捷键刚念过「已静音」：同一次静音不再补第二遍；不是快捷键切的一律照旧念。
							bool coveredMuted = this._watchdogSkipMutedSpeech
								&& unchecked(Environment.TickCount - this._watchdogSkipMutedTick) <= MainForm.WatchdogMuteShortcutCoverMs;
							this._watchdogSkipMutedSpeech = false;
							if (coveredMuted)
							{
								this._accessibilityAnnouncer.Diag("WATCHDOG speech skipped muted-by-shortcut");
							}
							else
							{
								this._accessibilityAnnouncer.Announce("已静音", false);
							}
						}
						else
						{
							this._accessibilityAnnouncer.Announce("没有声音，" + this.DescribeSilentAudioReason(), false);
						}
					}
					break;
				default:
					if (previousState == 4)
					{
						// 快捷键刚念过「已取消静音，音量 N」：紧随其后的恢复不再补一句「已恢复」，
						// 免得同一件事念两遍；不是快捷键恢复的照旧念。
						bool coveredRecovered = this._watchdogSkipRecoveredSpeech
							&& unchecked(Environment.TickCount - this._watchdogSkipRecoveredTick) <= MainForm.WatchdogMuteShortcutCoverMs;
						this._watchdogSkipRecoveredSpeech = false;
						if (coveredRecovered)
						{
							this._accessibilityAnnouncer.Diag("WATCHDOG speech skipped recovered-by-shortcut");
							break;
						}
						this._accessibilityAnnouncer.Announce("已恢复", false);
					}
					else
					{
						// 从断流里缓过来和从静音/静噪里缓过来不是一回事，别混成一句。
						this._accessibilityAnnouncer.Announce("接收已恢复", false);
					}
					break;
			}
		}

		/// <summary>
		/// 这一句要不要念。静噪把弱信号压掉属于正常听感——换到空频点就会这样，
		/// 每切一个空频点念一句是废话；静音开关被打开、或静噪开着却整块缓冲全是零，这两种才算异常。
		/// </summary>
		private bool SilentAudioNeedsSpeech()
		{
			if (this._vfo == null)
			{
				return false;
			}
			if (this._vfo.Muted)
			{
				return true;
			}
			if (this.useSquelchCheckBox != null && this.useSquelchCheckBox.Checked && !this._vfo.IsSquelchOpen)
			{
				return false;
			}
			return true;
		}

		/// <summary>把当时能压住声音的开关拼成一句，让用户不用猜。静音这一种在 state 4 单独念「已静音」。</summary>
		private string DescribeSilentAudioReason()
		{
			string text = "音量 " + this.AudioGain;
			if (this.useSquelchCheckBox != null && this.useSquelchCheckBox.Checked)
			{
				text += "，静噪开着，阈值 " + this.SquelchThreshold;
			}
			else
			{
				text += "，静噪关着";
			}
			return text;
		}

		/// <summary>
		/// 采样率变化播报。不依赖前端的 SampleRateChanged 事件：
		/// 外置前端是否实现那个接口无法从源码确认，这里直接比对实际生效的输入采样率，
		/// 谁改的、怎么改的都能覆盖到。
		/// </summary>
		private void WatchdogCheckSampleRate()
		{
			double rate = this.GetInputSampleRateForStatus();
			if (rate <= 0.0)
			{
				return;
			}
			double previous = this._watchdogSampleRate;
			this._watchdogSampleRate = rate;
			if (previous <= 0.0 || Math.Abs(rate - previous) < 1.0)
			{
				return;
			}
			if (this._accessibilityAnnouncer != null)
			{
				this._accessibilityAnnouncer.Diag("SAMPLE RATE " + previous + " -> " + rate);
				// 后台通道：切换前端或开关短波直采时，这一句总在「已切换到……带宽……」之后二十毫秒到。
				// 立即播报会把那句从中间切掉；后台通道只在读屏正念的时候进槽位，念完由二十毫秒节拍补发。
				this._accessibilityAnnouncer.AnnounceBackground("采样率已切换，" + MainForm.FormatSampleRate(rate));
			}
		}

		/// <summary>
		/// 启动失败要出声。原路径把异常一路抛到 AppDomain，只写一个 crash.txt，
		/// 读屏用户听到的是"程序无声消失"，连重试都不知道该按哪儿。
		/// </summary>
		private void ReportStartFailure(Exception exception)
		{
			if (this._accessibilityAnnouncer != null)
			{
				this._accessibilityAnnouncer.Diag("START FAIL " + exception.GetType().Name + ": " + exception.Message);
				this._accessibilityAnnouncer.Announce("启动失败，" + MainForm.DescribeStartFailure(exception), false);
			}
			try
			{
				this.StopRadio();
			}
			catch (Exception)
			{
				// 回退到停止态本身也可能失败，失败就算了，别再抛一次。
			}
		}

		/// <summary>把 PortAudio 的英文枚举名换成人话；认不出来就说"详见诊断日志"。</summary>
		private static string DescribeStartFailure(Exception exception)
		{
			string message = (exception == null || exception.Message == null) ? string.Empty : exception.Message.Trim();
			switch (message)
			{
				case "paDeviceUnavailable":
					return "音频设备不可用，请检查输出设备";
				case "paInvalidDevice":
					return "音频设备无效";
				case "paInvalidSampleRate":
					return "当前采样率不被设备支持";
				case "paInvalidChannelCount":
					return "声道数不被设备支持";
				case "paSampleFormatNotSupported":
					return "采样格式不被设备支持";
				case "paUnanticipatedHostError":
					return "音频驱动异常";
				case "paInsufficientMemory":
					return "内存不足";
				case "paTimedOut":
					return "音频设备超时";
				case "paHostApiNotFound":
					return "找不到音频驱动";
				case "paNotInitialized":
					return "音频系统未初始化";
				case "No audio recording device found.":
					return "找不到音频输入设备";
			}
			return "原因见诊断日志";
		}
	}
}