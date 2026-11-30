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

		private IqLivenessTap _iqLivenessTap;
		private long _watchdogIqBlocks;
		private long _watchdogAudioBuffers;
		private long _watchdogPrevIqBlocks;
		private long _watchdogPrevAudioBuffers;
		private int _watchdogIqIdleSince;
		private int _watchdogAudioIdleSince;
		private int _watchdogState;
		private bool _watchdogPlaying;
		private double _watchdogSampleRate;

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

			int previousState = this._watchdogState;
			int state;
			bool iqIdle = unchecked(now - this._watchdogIqIdleSince) >= MainForm.WatchdogIdleMs;
			bool audioIdle = unchecked(now - this._watchdogAudioIdleSince) >= MainForm.WatchdogIdleMs;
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
			else
			{
				state = 0;
			}

			if (state != previousState)
			{
				this._watchdogState = state;
				this.ReportWatchdogState(state, previousState, iqBlocks, audioBuffers);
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
			switch (state)
			{
				case 1:
					if (this.DeviceChangeHappenedAgo(MainForm.DeviceChangeWindowMs))
					{
						this._accessibilityAnnouncer.Announce("接收已停止，刚检测到设备变动，可能是接收设备被拔出，请检查 USB 连接后按开始重新启动", false);
					}
					else
					{
						this._accessibilityAnnouncer.Announce("接收已停滞，信号和音频都没有数据，请按开始重新启动", false);
					}
					break;
				case 2:
					if (this.DeviceChangeHappenedAgo(MainForm.DeviceChangeWindowMs))
					{
						this._accessibilityAnnouncer.Announce("信号中断，刚检测到设备变动，可能是接收设备被拔出，请检查 USB 连接", false);
					}
					else
					{
						this._accessibilityAnnouncer.Announce("信号中断，请检查设备连接", false);
					}
					break;
				case 3:
					if (this.DeviceChangeHappenedAgo(MainForm.DeviceChangeWindowMs))
					{
						this._accessibilityAnnouncer.Announce("音频输出中断，刚检测到设备变动，可能是输出设备被拔出，请检查输出设备", false);
					}
					else
					{
						this._accessibilityAnnouncer.Announce("音频输出中断，请检查输出设备", false);
					}
					break;
				default:
					this._accessibilityAnnouncer.Announce("接收已恢复", false);
					break;
			}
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