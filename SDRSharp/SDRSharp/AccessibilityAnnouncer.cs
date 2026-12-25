﻿using System;
using System.Collections.Concurrent;
using System.Configuration;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using SDRSharp.FrequencyEdit;

namespace SDRSharp
{
	/// <summary>
	/// 播报调度层。职责：
	///   一，按配置生成频率的可读文本（格式 A / B / C）
	///   二，区分"即时播报"与"防抖播报"两种模式
	///   三，先走争渡通道（ZDSRAPI.Speak），失败则回退标准无障碍事件
	/// 只接收"要念什么"，不计算频率、不碰 DSP。
	///
	/// 参数全部来自 App.config，代码内不留可调魔数（见方案 V2 核对项四）。
	/// </summary>
	internal sealed class AccessibilityAnnouncer : IFrequencyAnnouncer
	{
		private readonly Control _target;
		private readonly Timer _debounceTimer = new Timer();
		private readonly int _debounceMs;
		private readonly string _format;
		private readonly bool _fallbackEnabled;
		// P1.5 对照实验：播报时是否打断正在进行的语音。默认 true，与旧行为一致。
		private readonly bool _speakInterrupt;
		// P1.5 对照实验：争渡通道播报时是否在文本末尾追加填充字。默认关闭。
		// 仅作用于 ZdsrAPI 送出的文本，不进入 AccessibleName，也不影响后备通道。
		private readonly bool _tailPadEnabled;
		private readonly string _tailPadText;
		// P1.5 后备通道事件型：ValueChange / Focus / Both。实测争渡只对 Focus 出声。
		private readonly string _fallbackEvent;
		// 事件型后备通道：短名称恢复延时。读屏软件异步读取名称，恢复必须晚于它取完。
		private readonly int _fallbackRestoreMs;
		private readonly Timer _fallbackRestoreTimer = new Timer();
		// P1.5 定位实验：可访问角色与切位播报延迟。两者都只影响争渡如何对待方向键。
		private readonly AccessibleRole _roleOverride;
		// 短播报期间临时使用的角色（A11y.FallbackRole）。null 表示不替换、沿用 A11y.AccessibleRole。
		private readonly AccessibleRole? _shortAnnounceRole;
		// 焦点进入时是否同样丢弃角色名（A11y.FocusDropRole，默认 true）。
		private readonly bool _focusDropRole;
		// 焦点进入时是否朗读操作说明（A11y.FocusReadDescription，默认 false）。
		private readonly bool _focusReadDescription;
		// 本次运行中首次进入频率控件时附加的简短提示（A11y.FirstFocusHint）。空串表示不提示。
		private readonly string _firstFocusHint;
		private readonly int _positionDelayMs;
		// 播报频率的取整粒度（赫兹）。默认 1000（念到千赫），宿主按当前调谐步进调粗到 10 万赫兹。
		// 只有 coarse 档会采用它；auto 档按频率量级另算。
		private long _frequencyResolutionHz = 1000L;
		// 播报精度模式（A11y.FrequencyPrecision）：auto 按量级自适应；fine 念到十赫；coarse 保持 0.1 兆赫。
		private readonly string _precisionMode;
		// fine 档在 30 兆赫以下使用的粒度（A11y.FineResolutionHz，默认 10 赫）。
		private readonly long _fineResolutionHz;
		// 诊断日志（A11y.DiagLog，默认关闭）：记录实际送出的文本、Speak 返回码与朗读状态时间轴。
		// 只写文件，不改变任何播报行为；发布前应保持关闭。
		private readonly bool _diagEnabled;
		private readonly string _diagPath;
		private readonly Timer _diagTimer = new Timer();
		private readonly Stopwatch _diagWatch = new Stopwatch();
		private int _diagLastState = -1;
		private bool _diagRunning;

		// ---- 诊断日志异步写入 ----
		// 原实现每写一行就 File.AppendAllText 一次，等于一次 open → write → close，
		// 外加每次重新解析目录并 Directory.Exists。实测单行 0.575 毫秒，
		// 日志峰值 54 行每秒时 UI 线程每秒被吃掉约 31 毫秒，表现为长按快捷键偶发失灵。
		// 改成 UI 线程只入队，后台线程批量落盘：UI 侧成本是常数级，磁盘再慢也堵不住界面。
		private readonly ConcurrentQueue<string> _diagQueue = new ConcurrentQueue<string>();

		private readonly System.Threading.AutoResetEvent _diagSignal = new System.Threading.AutoResetEvent(false);

		private readonly object _diagWriterLock = new object();

		private System.Threading.Thread _diagWriterThread;

		private StreamWriter _diagWriter;

		private long _diagBytesWritten;

		private long _diagDropped;

		private volatile bool _diagWriterStop;

		/// <summary>单个日志文件的体积上限。超过就轮转为 .1，磁盘上最多留两份。</summary>
		private const int DiagMaxFileBytes = 4 * 1024 * 1024;

		/// <summary>后台批量落盘的间隔。进程异常终止时最多丢失这个窗口内的日志。</summary>
		private const int DiagFlushIntervalMs = 200;

		/// <summary>队列积压上限。磁盘极端卡顿时丢弃最旧条目，避免内存无限增长。</summary>
		private const int DiagQueueHighWater = 8192;

		private string _pendingText;
		private DateTime _lastSpoken = DateTime.MinValue;

		// ---- 播报历史（M32）----
		// 只存真的送出去过的文本，不存动作。20 条 × 平均 40 字约 800 字，内存可忽略。
		// 重听本身不写历史，否则连按 F11 会把自己挤满。
		private const int SpeechHistoryCapacity = 20;
		private readonly string[] _speechHistory = new string[AccessibilityAnnouncer.SpeechHistoryCapacity];
		private int _speechHistoryStart;
		private int _speechHistoryCount;
		// 重听游标：-1 表示没在重听（跟随最新），0 表示最新一条，依次往旧。
		private int _speechHistoryCursor = -1;

		/// <summary>后台播报待发槽位。只保留最新一条，绝不排队。</summary>
		private string _backgroundPending;

		/// <summary>待发内容的产生时刻，用来判定它是否已经过时。</summary>
		private DateTime _backgroundPendingAt = DateTime.MinValue;

		/// <summary>
		/// 待发内容的最长存活时间。超过就丢掉——用户要的是「现在多强」，
		/// 念一条半分钟前的读数比不念更糟。
		/// </summary>
		private const int BackgroundPendingMaxAgeMs = 8000;

		internal AccessibilityAnnouncer(Control target)
		{
			this._target = target;
			this._format = ReadFormat();
			this._debounceMs = ReadInt("A11y.DebounceMs", 250, 0, 2000);
			this._fallbackEnabled = ReadBool("A11y.FallbackEnabled", true);
			this._speakInterrupt = ReadBool("A11y.SpeakInterrupt", true);
			this._tailPadEnabled = ReadBool("A11y.TailPadEnabled", false);
			this._tailPadText = ReadString("A11y.TailPadText", "，完");
			this._fallbackEvent = ReadFallbackEvent();
			this._fallbackRestoreMs = ReadInt("A11y.FallbackRestoreMs", 800, 100, 5000);
			this._fallbackRestoreTimer.Interval = this._fallbackRestoreMs;
			this._fallbackRestoreTimer.Tick += this.FallbackRestoreTimer_Tick;
			this._roleOverride = ReadRole();
			this._shortAnnounceRole = ReadFallbackRole();
			this._focusDropRole = ReadBool("A11y.FocusDropRole", true);
			this._focusReadDescription = ReadBool("A11y.FocusReadDescription", false);
			this._firstFocusHint = ReadString("A11y.FirstFocusHint", "可编辑，上下光标调值，左右光标切位");
			this._positionDelayMs = ReadInt("A11y.PositionDelayMs", 0, 0, 5000);
			this._precisionMode = AccessibilityAnnouncer.ReadPrecisionMode();
			this._fineResolutionHz = AccessibilityAnnouncer.ReadInt("A11y.FineResolutionHz", 10, 1, 10000);
			this._diagEnabled = ReadBool("A11y.DiagLog", false);
			this._diagPath = AccessibilityAnnouncer.ResolveDiagPath(ReadString("A11y.DiagLogPath", string.Empty));
			if (this._diagEnabled)
			{
				this._diagTimer.Interval = 20;
				this._diagTimer.Tick += this.DiagTimer_Tick;
				// 写线程起不来只影响日志，绝不能让主程序因此启动失败。
				try
				{
					this.StartDiagWriter();
					AppDomain.CurrentDomain.ProcessExit += this.DiagProcessExit;
				}
				catch (Exception)
				{
				}
			}
			this._debounceTimer.Interval = (this._debounceMs > 0) ? this._debounceMs : 1;
			this._debounceTimer.Tick += this.DebounceTimer_Tick;
		}

		/// <summary>
		/// 当前是否使用争渡通道。供宿主判断是否需要重试初始化。
		/// </summary>
		internal bool IsZdsrActive
		{
			get { return ZdsrSpeech.IsAvailable; }
		}

		/// <summary>
		/// A11y.AccessibleRole 解析结果，由宿主注入频率控件的可访问角色。
		/// </summary>
		internal AccessibleRole RoleOverride
		{
			get { return this._roleOverride; }
		}

		/// <summary>
		/// A11y.FallbackRole 解析结果：短播报期间临时使用的角色。null 表示不替换。
		/// </summary>
		internal AccessibleRole? ShortAnnounceRole
		{
			get { return this._shortAnnounceRole; }
		}

		/// <summary>
		/// A11y.FocusDropRole：焦点进入时是否同样丢弃角色名。
		/// </summary>
		internal bool DropRoleOnFocus
		{
			get { return this._focusDropRole; }
		}

		/// <summary>
		/// A11y.FocusReadDescription：焦点进入时是否朗读操作说明。
		/// </summary>
		internal bool FocusReadDescription
		{
			get { return this._focusReadDescription; }
		}

		/// <summary>
		/// A11y.FirstFocusHint：本次运行中首次进入频率控件时附加的简短操作提示。
		/// 空字符串表示不提示。
		/// </summary>
		internal string FirstFocusHint
		{
			get { return this._firstFocusHint; }
		}

		/// <summary>
		/// A11y.PositionDelayMs，切位播报的强制延迟（毫秒）。0 表示不延迟。
		/// </summary>
		internal int PositionDelayMs
		{
			get { return this._positionDelayMs; }
		}

		/// <summary>
		/// 播报频率的取整粒度（赫兹）。1000 = 念到千赫；100000 = 念到 0.1 兆赫。
		/// 只影响朗读，不改动 VFO 实际频率。
		/// </summary>
		public long FrequencyResolutionHz
		{
			get { return this._frequencyResolutionHz; }
			set { this._frequencyResolutionHz = (value > 0L) ? value : 1000L; }
		}

		/// <summary>四舍五入到指定粒度；粒度为 1 时原样返回。</summary>
		private static long RoundFrequency(long frequency, long resolution)
		{
			if (resolution <= 1L)
			{
				return frequency;
			}
			return (frequency + resolution / 2L) / resolution * resolution;
		}

		public string FormatFrequency(long frequency)
		{
			return this.FormatFrequencyWith(frequency, null, 0L);
		}

		/// <summary>
		/// F2 与直达确认专用：不看频率量级，一律按精细档念。
		/// 盲人调台时要知道"到底偏了多少"，粗粒度会把这个信息抹掉。
		/// </summary>
		public string FormatFrequencyFine(long frequency)
		{
			return this.FormatFrequencyWith(frequency, "fine", 0L);
		}

		/// <summary>
		/// 列表与去重专用：按调用方指定的固定粒度念。
		/// 去重宽度是机器判据，不能跟着播报精度漂移，否则列表条目数会随精度设置抖动。
		/// </summary>
		public string FormatFrequencyAt(long frequency, long resolutionHz)
		{
			return this.FormatFrequencyWith(frequency, null, resolutionHz);
		}

		private string FormatFrequencyWith(long frequency, string modeOverride, long fixedResolutionHz)
		{
			bool flag = frequency < 0L;
			long num = flag ? (-frequency) : frequency;
			long num2 = (fixedResolutionHz > 0L) ? fixedResolutionHz : this.ResolveFrequencyResolution(num, modeOverride);
			num = AccessibilityAnnouncer.RoundFrequency(num, num2);
			string text;
			if (this._format == "B")
			{
				text = AccessibilityAnnouncer.FormatSegmented(num);
			}
			else if (this._format == "C")
			{
				text = AccessibilityAnnouncer.FormatDigitByDigit(num);
			}
			else
			{
				text = AccessibilityAnnouncer.FormatScaled(num);
			}
			if (flag)
			{
				return "负" + text;
			}
			return text;
		}

		/// <summary>
		/// 播报取整粒度按频率量级自适应，让任何波段念出来都是四五位有效数字：
		/// 中波不会糊成 100 千赫一格，调频也不会念出无意义尾数。
		/// coarse 档回到旧行为（0.1 兆赫），留一条不改代码就能退回去的路。
		/// </summary>
		private long ResolveFrequencyResolution(long frequency, string modeOverride)
		{
			string text = (modeOverride != null) ? modeOverride : this._precisionMode;
			if (text == "coarse")
			{
				return this._frequencyResolutionHz;
			}
			if (text == "fine")
			{
				return (frequency < 30000000L) ? this._fineResolutionHz : 100L;
			}
			if (frequency < 1000000L)
			{
				return 100L;
			}
			if (frequency < 30000000L)
			{
				return 1000L;
			}
			if (frequency < 300000000L)
			{
				return 10000L;
			}
			return 25000L;
		}

		private static string ReadPrecisionMode()
		{
			string text = AccessibilityAnnouncer.ReadString("A11y.FrequencyPrecision", "auto");
			text = text.Trim().ToLowerInvariant();
			if (text == "fine" || text == "coarse")
			{
				return text;
			}
			return "auto";
		}

		public void Announce(string text, bool debounce)
		{
			if (string.IsNullOrEmpty(text))
			{
				return;
			}
			if (!debounce || this._debounceMs <= 0)
			{
				this.CancelPending();
				this.SpeakNow(text);
				return;
			}
			// 首按立即出声，连按只保留最终值（先导 + 拖尾混合策略）
			TimeSpan timeSpan = DateTime.Now - this._lastSpoken;
			if (timeSpan.TotalMilliseconds >= (double)this._debounceMs)
			{
				this.CancelPending();
				this.SpeakNow(text);
				return;
			}
			this._pendingText = text;
			this._debounceTimer.Stop();
			this._debounceTimer.Start();
		}

		/// <summary>
		/// 取消尚未播出的防抖内容。即时播报前调用，避免旧值在新值之后念出来。
		/// </summary>
		internal void CancelPending()
		{
			this._debounceTimer.Stop();
			this._pendingText = null;
			// AnnounceDelayed 会把 Interval 临时改成延迟值（300 毫秒）。
			// 这里不还原的话，被取消的那次延迟播报会把这个值留下，
			// 之后每一次防抖播报都按延迟值等待，而不是配置里的防抖窗口。
			this._debounceTimer.Interval = (this._debounceMs > 0) ? this._debounceMs : 1;
		}

		/// <summary>
		/// 用户主动要求停止朗读（M32）：清掉还没播出去的内容，再让读屏闭嘴。
		/// 不播报"已停止"——那等于又出声。Esc 在没有其他上下文时走到这里。
		/// </summary>
		internal void StopSpeaking()
		{
			this.CancelPending();
			this.ClearBackgroundPending();
			this._speechHistoryCursor = -1;
			ZdsrSpeech.Stop();
			this.Diag("STOP by keyboard");
		}

		/// <summary>把一条真的送出去的文本记进历史。与最新一条完全相同的合并，不重复记。</summary>
		private void RecordSpeech(string text)
		{
			if (string.IsNullOrEmpty(text) || text.Trim().Length == 0)
			{
				return;
			}
			int newest = this.GetHistoryIndex(0);
			if (newest >= 0 && string.Equals(this._speechHistory[newest], text, StringComparison.Ordinal))
			{
				this._speechHistoryCursor = -1;
				return;
			}
			int slot;
			if (this._speechHistoryCount < AccessibilityAnnouncer.SpeechHistoryCapacity)
			{
				slot = (this._speechHistoryStart + this._speechHistoryCount) % AccessibilityAnnouncer.SpeechHistoryCapacity;
				this._speechHistoryCount++;
			}
			else
			{
				slot = this._speechHistoryStart;
				this._speechHistoryStart = (this._speechHistoryStart + 1) % AccessibilityAnnouncer.SpeechHistoryCapacity;
			}
			this._speechHistory[slot] = text;
			this._speechHistoryCursor = -1;
		}

		/// <summary>按"从新到旧"的偏移取历史下标，越界返回 -1。</summary>
		private int GetHistoryIndex(int offsetFromNewest)
		{
			if (offsetFromNewest < 0 || offsetFromNewest >= this._speechHistoryCount)
			{
				return -1;
			}
			return (this._speechHistoryStart + this._speechHistoryCount - 1 - offsetFromNewest) % AccessibilityAnnouncer.SpeechHistoryCapacity;
		}

		/// <summary>
		/// 重听与历史翻页（M32）。direction 为负往旧走，为正往新走。
		/// 只念文本，不重放动作；翻页与边界提示都不写历史。
		/// </summary>
		internal void ReplaySpeechHistory(int direction)
		{
			if (this._speechHistoryCount <= 0)
			{
				this.SpeakReplay("还没有播报记录");
				return;
			}
			if (direction < 0)
			{
				if (this._speechHistoryCursor < 0)
				{
					this._speechHistoryCursor = 0;
				}
				else if (this._speechHistoryCursor < this._speechHistoryCount - 1)
				{
					this._speechHistoryCursor++;
				}
				else
				{
					this.SpeakReplay("已到最早一条");
					return;
				}
			}
			else
			{
				if (this._speechHistoryCursor < 0)
				{
					this.SpeakReplay("已是最新一条");
					return;
				}
				if (this._speechHistoryCursor == 0)
				{
					this._speechHistoryCursor = -1;
					this.SpeakReplay("已是最新一条");
					return;
				}
				this._speechHistoryCursor--;
			}
			int index = this.GetHistoryIndex(this._speechHistoryCursor);
			if (index >= 0)
			{
				this.SpeakReplay(this._speechHistory[index]);
			}
		}

		/// <summary>
		/// 只念一句、不进历史、不走防抖与后备通道。
		/// 后备通道靠临时改控件可访问名称，重听时改名称会把读屏缓存弄脏，所以这里不用它。
		/// </summary>
		private void SpeakReplay(string text)
		{
			if (string.IsNullOrEmpty(text))
			{
				return;
			}
			this._lastSpoken = DateTime.Now;
			bool flag = ZdsrSpeech.Speak(text, true);
			if (!flag)
			{
				flag = NvdaSpeech.Speak(text, true);
			}
			this.Diag("REPLAY len=" + text.Length + " rc=" + (flag ? "ok" : "fail"));
			if (!flag && !this._replayUnavailableAnnounced)
			{
				// 重听只走争渡通道（后备通道靠临时改控件名，会弄脏读屏缓存，故意不用），
				// 通道不可用时按 F11／F12 一点声音都没有。至少说一次「不可用」，
				// 只念一遍，别让连按刷出十几条。
				this._replayUnavailableAnnounced = true;
				this.Announce("重听需要争渡或 NVDA 读屏，当前都不可用", false);
			}
		}

		// 「重听不可用」每次运行只念一遍。
		private bool _replayUnavailableAnnounced;
		private void DebounceTimer_Tick(object sender, EventArgs e)
		{
			this._debounceTimer.Stop();
			// 强制延迟会临时改 Interval，每次触发后恢复成防抖窗口，避免影响连按合并。
			this._debounceTimer.Interval = (this._debounceMs > 0) ? this._debounceMs : 1;
			string text = this._pendingText;
			this._pendingText = null;
			if (!string.IsNullOrEmpty(text))
			{
				this.SpeakNow(text);
			}
		}

		/// <summary>
		/// 后台播报：不打断正在朗读的内容，供信号监视这类周期性提示使用。
		/// 监视器每秒都可能出声，若与 F1 帮助、F2 状态共用打断通道，长句会被从中间切掉。
		/// 它也不参与防抖计时：先把上次播报时刻存下、播完再放回，
		/// 免得用户紧接着按下的快捷键被误判成"刚播过"而推迟。
		/// </summary>
		public void AnnounceBackground(string text)
		{
			if (string.IsNullOrEmpty(text))
			{
				return;
			}
			if (ZdsrSpeech.GetState() == 3)
			{
				// 朗读中：只覆盖槽位，绝不排队。
				// 若照旧直接交出去，念一分钟的 F1 帮助会把这一分钟内攒下的
				// 几十条信号播报全排在后面，念完帮助再一条条念已经过时的读数。
				this._backgroundPending = text;
				this._backgroundPendingAt = DateTime.Now;
				return;
			}
			this._backgroundPending = null;
			DateTime lastSpoken = this._lastSpoken;
			this.SpeakNow(text, false);
			this._lastSpoken = lastSpoken;
		}

		/// <summary>
		/// 朗读空闲时补发积压的后台播报，只发最新一条。由监视节拍周期调用。
		/// 返回 true 表示确实补发了一条。
		/// </summary>
		public bool TryFlushBackground()
		{
			string text = this._backgroundPending;
			if (string.IsNullOrEmpty(text))
			{
				return false;
			}
			if (ZdsrSpeech.GetState() == 3)
			{
				return false;
			}
			this._backgroundPending = null;
			if ((DateTime.Now - this._backgroundPendingAt).TotalMilliseconds > (double)AccessibilityAnnouncer.BackgroundPendingMaxAgeMs)
			{
				// 攒得太久了。念出来会被当成当前状态，比不念更糟。
				this.Diag("BG drop stale len=" + text.Length);
				return false;
			}
			this.Diag("BG flush len=" + text.Length + " age=" + (int)(DateTime.Now - this._backgroundPendingAt).TotalMilliseconds);
			DateTime lastSpoken = this._lastSpoken;
			this.SpeakNow(text, false);
			this._lastSpoken = lastSpoken;
			return true;
		}

		/// <summary>
		/// 丢弃尚未补发的后台播报。停止监视时调用，
		/// 免得关掉监视之后又从队列里冒出一条旧信号。
		/// </summary>
		public void ClearBackgroundPending()
		{
			this._backgroundPending = null;
			this._backgroundPendingAt = DateTime.MinValue;
		}

		/// <summary>
		/// 强制延迟播报：无视防抖窗口，delayMs 毫秒后送出。
		/// 用于切位播报——读屏软件对方向键的即时处理会在播报开始约 250ms 处掐断语音，
		/// 把播报整体后移即可避开。
		/// </summary>
		public void AnnounceDelayed(string text, int delayMs)
		{
			if (string.IsNullOrEmpty(text))
			{
				return;
			}
			if (delayMs <= 0)
			{
				this.Announce(text, false);
				return;
			}
			this._pendingText = text;
			this._debounceTimer.Stop();
			this._debounceTimer.Interval = delayMs;
			this._debounceTimer.Start();
		}

		private void SpeakNow(string text)
		{
			this.SpeakNow(text, this._speakInterrupt);
		}

		/// <summary>
		/// 送出一次播报。interrupt 为 false 时交给读屏排队，不掐断正在朗读的内容。
		/// 只有用户没有主动索取的周期提示才传 false。
		/// </summary>
		private void SpeakNow(string text, bool interrupt)
		{
			this._lastSpoken = DateTime.Now;
			// 后台通道（interrupt = false）是信号监视那种每秒可能来一条的读数。
			// 它不进历史：监视开着的时候，这些读数会把用户刚按出来的播报全挤掉。
			if (interrupt)
			{
				this.RecordSpeech(text);
			}
			// P1.5 对照实验：可选尾部填充。只改送给争渡的文本，
			// AccessibleName 与后备通道一律保持原文，因此填充字不会进入读屏缓存、
			// 不会出现在剪贴板，也不会污染任何对外可见的文本。
			string text2 = this._tailPadEnabled ? (text + this._tailPadText) : text;
			int state = ZdsrSpeech.GetState();
			// 优先级：争渡 → NVDA → 后备通道（讲述人与其他读屏走标准无障碍事件）。
			// 只有前一个明确失败才轮到下一个，避免两个读屏同时在说话。
			string channel = "zdsr";
			bool flag = ZdsrSpeech.Speak(text2, interrupt);
			if (!flag)
			{
				flag = NvdaSpeech.Speak(text2, interrupt);
				channel = flag ? "nvda" : "uia";
			}
			this.Diag(string.Concat(new string[]
			{
				"SPEAK len=",
				text2.Length.ToString(),
				" pad=",
				this._tailPadEnabled ? "1" : "0",
				" interrupt=",
				interrupt ? "1" : "0",
				" rc=",
				flag ? "ok" : "fail",
				" ch=",
				channel,
				" st0=",
				state.ToString(),
				" text=[",
				text2,
				"]"
			}));
			if (flag)
			{
				this.StartDiag();
				return;
			}
			if (!this._fallbackEnabled || this._target == null)
			{
				return;
			}
			// 后备通道：靠控件的可访问名称承载文本（控件在播报前已同步名称）
			try
			{
				if (this._target.InvokeRequired)
				{
					this._target.BeginInvoke((MethodInvoker)delegate
					{
						this.FallbackSpeak(text);
					});
					return;
				}
				this.FallbackSpeak(text);
			}
			catch (Exception)
			{
			}
		}

		/// <summary>
		/// 事件型后备通道播报：先把控件名称临时换成要念的短句（值、说明同时置空），
		/// 再发出无障碍事件让读屏软件念这一句，随后延时恢复常规名称。
		/// 不这样做的话，每次切位都会念"频率 xxx，赫兹十位 + 角色 + 值 + 整段操作说明"。
		/// 另注：原来只发 NameChange，MSAA 语义是"名称属性已变更"，读屏只更新缓存、不开口；
		/// 实测争渡对 ValueChange 同样不出声，只有 Focus 会念，故事件型定为 Focus。
		/// </summary>
		private void FallbackSpeak(string text)
		{
			try
			{
				IAccessibleEventSource accessibleEventSource = this._target as IAccessibleEventSource;
				if (accessibleEventSource != null)
				{
					accessibleEventSource.BeginShortAnnouncement(text);
				}
				this._fallbackRestoreTimer.Stop();
				this._fallbackRestoreTimer.Start();
				this.NotifyFallbackEvent();
			}
			catch (Exception)
			{
			}
		}

		private void FallbackRestoreTimer_Tick(object sender, EventArgs e)
		{
			this._fallbackRestoreTimer.Stop();
			try
			{
				IAccessibleEventSource accessibleEventSource = this._target as IAccessibleEventSource;
				if (accessibleEventSource != null)
				{
					accessibleEventSource.EndShortAnnouncement();
				}
			}
			catch (Exception)
			{
			}
		}

		private void NotifyFallbackEvent()
		{
			try
			{
				// Control.AccessibilityNotifyClients 是 protected，外部类不能直接调用（CS0122）。
				// AccessibleObject.NotifyClients 在本框架版本中不是 public（CS1061），同样不可用。
				// 因此改由控件自身（Control 派生类）在内部调用，经 IAccessibleEventSource 暴露出来。
				IAccessibleEventSource accessibleEventSource = this._target as IAccessibleEventSource;
				if (accessibleEventSource == null)
				{
					return;
				}
				bool flag = this._fallbackEvent == "Focus" || this._fallbackEvent == "Both";
				bool flag2 = this._fallbackEvent != "Focus";
				if (flag2)
				{
					accessibleEventSource.NotifyAccessibilityEvent(AccessibleEvents.ValueChange, -1);
				}
				if (flag)
				{
					accessibleEventSource.NotifyAccessibilityEvent(AccessibleEvents.Focus, -1);
				}
			}
			catch (Exception)
			{
			}
		}

		/// <summary>诊断日志是否开启。关闭时调用方应跳过文本拼接，避免无谓开销。</summary>
		internal bool DiagEnabled
		{
			get { return this._diagEnabled; }
		}

		/// <summary>
		/// 诊断日志的完整路径。一键清空那边要按真实路径去删，
		/// 不能自己拼一个"TestLogs\a11y_diag.log"，配置里改过路径就删错地方了。
		/// </summary>
		internal string DiagFilePath
		{
			get { return this._diagPath; }
		}

		/// <summary>
		/// 写一行诊断日志。仅在 A11y.DiagLog=true 时动作：只把整行放进队列，
		/// 由后台线程批量落盘，本方法不碰磁盘，任何异常都吞掉，绝不影响播报。
		/// </summary>
		internal void Diag(string message)
		{
			if (!this._diagEnabled)
			{
				return;
			}
			try
			{
				// 时间戳带日期：这份日志跨天追加，只有时分秒无法分辨是哪一次运行。
				string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + "  " + message + "\r\n";
				// 磁盘卡死导致队列积压时丢最旧的，保住最新的现场；丢弃条数会在退出时汇总成一行。
				if (this._diagQueue.Count >= AccessibilityAnnouncer.DiagQueueHighWater)
				{
					string dropped;
					if (this._diagQueue.TryDequeue(out dropped))
					{
						System.Threading.Interlocked.Increment(ref this._diagDropped);
					}
				}
				this._diagQueue.Enqueue(line);
				this._diagSignal.Set();
			}
			catch (Exception)
			{
			}
		}

		/// <summary>启动后台写日志线程。只有 A11y.DiagLog=true 时才调用。</summary>
		private void StartDiagWriter()
		{
			lock (this._diagWriterLock)
			{
				if (this._diagWriterThread != null)
				{
					return;
				}
				this._diagWriterStop = false;
				System.Threading.Thread thread = new System.Threading.Thread(this.DiagWriterLoop);
				thread.IsBackground = true;
				thread.Name = "A11yDiagWriter";
				this._diagWriterThread = thread;
				thread.Start();
			}
		}

		/// <summary>
		/// 后台写线程主体：有信号或超时就醒来，把队列里已有的条目一次写成一批，
		/// 但最多每 DiagFlushIntervalMs 毫秒才真正 Flush 一次，
		/// 否则等于把"逐行开关文件"换成了"逐行刷盘"，开销只是换了个位置。
		/// </summary>
		private void DiagWriterLoop()
		{
			StringBuilder batch = new StringBuilder(8192);
			DateTime lastFlush = DateTime.UtcNow;
			while (!this._diagWriterStop)
			{
				this._diagSignal.WaitOne(AccessibilityAnnouncer.DiagFlushIntervalMs);
				this.DrainDiagQueue(batch);
				if (batch.Length > 0)
				{
					this.WriteDiagBatch(batch);
					batch.Length = 0;
				}
				if ((DateTime.UtcNow - lastFlush).TotalMilliseconds >= (double)AccessibilityAnnouncer.DiagFlushIntervalMs)
				{
					this.FlushDiagWriter();
					lastFlush = DateTime.UtcNow;
				}
			}
			// 收尾：残留条目写完再关文件，保证退出前的日志不丢。
			this.DrainDiagQueue(batch);
			if (batch.Length > 0)
			{
				this.WriteDiagBatch(batch);
				batch.Length = 0;
			}
			long dropped = System.Threading.Interlocked.Exchange(ref this._diagDropped, 0L);
			if (dropped > 0L)
			{
				this.WriteDiagBatch(new StringBuilder("DIAG DROPPED count=" + dropped.ToString(CultureInfo.InvariantCulture) + "\r\n"));
			}
			this.FlushDiagWriter();
			this.CloseDiagWriter();
		}

		/// <summary>把队列里当前已有的条目全部取到 batch。</summary>
		private void DrainDiagQueue(StringBuilder batch)
		{
			string item;
			while (this._diagQueue.TryDequeue(out item))
			{
				batch.Append(item);
			}
		}

		private void WriteDiagBatch(StringBuilder batch)
		{
			try
			{
				if (!this.EnsureDiagWriter())
				{
					return;
				}
				string text = batch.ToString();
				this._diagWriter.Write(text);
				this._diagBytesWritten += (long)Encoding.UTF8.GetByteCount(text);
				if (this._diagBytesWritten >= (long)AccessibilityAnnouncer.DiagMaxFileBytes)
				{
					this.RotateDiagFile();
				}
			}
			catch (Exception)
			{
				// 写失败就丢弃当前句柄，下次写入时重建，不让异常冒到后台线程外。
				this.CloseDiagWriter();
			}
		}

		private bool EnsureDiagWriter()
		{
			if (this._diagWriter != null)
			{
				return true;
			}
			try
			{
				string directory = Path.GetDirectoryName(this._diagPath);
				if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
				{
					Directory.CreateDirectory(directory);
				}
				// FileShare.Read：写的时候外部判读脚本仍可读取，不必等程序退出。
				FileStream stream = new FileStream(this._diagPath, FileMode.Append, FileAccess.Write, FileShare.Read);
				this._diagBytesWritten = stream.Length;
				// UTF8Encoding(false)：不写 BOM，轮转出来的新文件从头就是可解析的纯 UTF-8。
				this._diagWriter = new StreamWriter(stream, new UTF8Encoding(false));
				return true;
			}
			catch (Exception)
			{
				this._diagWriter = null;
				return false;
			}
		}

		/// <summary>超过体积上限时改名为 .1（旧 .1 直接删除，只留一份历史），再重开空文件。</summary>
		private void RotateDiagFile()
		{
			this.FlushDiagWriter();
			this.CloseDiagWriter();
			try
			{
				string rolled = this._diagPath + ".1";
				if (File.Exists(rolled))
				{
					File.Delete(rolled);
				}
				if (File.Exists(this._diagPath))
				{
					File.Move(this._diagPath, rolled);
				}
			}
			catch (Exception)
			{
			}
			this._diagBytesWritten = 0L;
			this.EnsureDiagWriter();
		}

		private void FlushDiagWriter()
		{
			try
			{
				if (this._diagWriter != null)
				{
					this._diagWriter.Flush();
				}
			}
			catch (Exception)
			{
			}
		}

		private void CloseDiagWriter()
		{
			try
			{
				if (this._diagWriter != null)
				{
					this._diagWriter.Flush();
					this._diagWriter.Dispose();
				}
			}
			catch (Exception)
			{
			}
			this._diagWriter = null;
		}

		/// <summary>
		/// 停止后台写线程并落盘。窗体关闭与进程退出都会调用，可重复调用。
		/// </summary>
		/// <returns>写线程确实退出了才返回 true；超时未退返回 false。</returns>
		internal bool ShutdownDiag()
		{
			if (!this._diagEnabled)
			{
				return true;
			}
			System.Threading.Thread thread;
			lock (this._diagWriterLock)
			{
				thread = this._diagWriterThread;
				this._diagWriterThread = null;
			}
			if (thread == null)
			{
				return true;
			}
			this._diagWriterStop = true;
			this._diagSignal.Set();
			try
			{
				return thread.Join(1500);
			}
			catch (Exception)
			{
				return false;
			}
		}

		/// <summary>
		/// 重新拉起诊断写线程。只给"清空诊断日志"用：那边必须先停线程才能删文件，
		/// 删完不重启的话，本次会话后半程就没有日志了，而且不会有任何提示，
		/// 事后查问题时只会看到日志断在半路。
		/// 线程退出时自己会关文件，所以这里直接重启即可，不需要再碰 _diagWriter。
		/// </summary>
		/// <returns>新线程起来了返回 true；旧线程没能停住返回 false，此时不写盘。</returns>
		internal bool RestartDiagWriter()
		{
			if (!this._diagEnabled)
			{
				// 诊断本来就没开：没有线程要重启，也不算失败。
				return true;
			}
			if (this._diagWriterThread != null)
			{
				// 线程还在就别再起一个，两个线程抢同一个文件只会互相截断。
				// 但「叫停」不等于「已经停」：Join 超时说明旧线程还卡在写盘上，
				// 这时候起新线程就是两个写手抢同一个句柄，旧线程退出时还会把
				// 新线程正在用的文件句柄 Dispose 掉。宁可不重启，让调用方如实报出去。
				if (!this.ShutdownDiag())
				{
					return false;
				}
			}
			this.StartDiagWriter();
			// 这一行落在新文件里，是"线程真的回来了"的唯一证据。
			this.Diag("RESTART DIAG ok");
			return true;
		}

		private void DiagProcessExit(object sender, EventArgs e)
		{
			this.ShutdownDiag();
		}

		/// <summary>
		/// 播报发出后开始采样朗读状态。状态跳变即记录，3 秒后自动停止。
		/// 只读状态，不打断、不改变任何朗读行为。
		/// </summary>
		private void StartDiag()
		{
			if (!this._diagEnabled)
			{
				return;
			}
			this._diagLastState = ZdsrSpeech.GetState();
			this._diagWatch.Reset();
			this._diagWatch.Start();
			this._diagRunning = true;
			this.Diag("  STATE t=0 st=" + this._diagLastState.ToString());
			this._diagTimer.Stop();
			this._diagTimer.Start();
		}

		private void DiagTimer_Tick(object sender, EventArgs e)
		{
			if (!this._diagRunning)
			{
				this._diagTimer.Stop();
				return;
			}
			int state = ZdsrSpeech.GetState();
			long elapsedMilliseconds = this._diagWatch.ElapsedMilliseconds;
			if (state != this._diagLastState)
			{
				this.Diag("  STATE t=" + elapsedMilliseconds.ToString() + " st=" + state.ToString());
				this._diagLastState = state;
			}
			if (elapsedMilliseconds > 3000L)
			{
				this._diagRunning = false;
				this._diagTimer.Stop();
				this.Diag("  STATE end t=" + elapsedMilliseconds.ToString() + " st=" + ZdsrSpeech.GetState().ToString());
			}
		}

		/// <summary>
		/// 读取 A11y.AccessibleRole（Text / SpinButton / Pane / Indicator / Slider ...）。
		/// 缺省或名字非法时回退 SpinButton，避免 Text 角色导致播报截断。
		/// </summary>
		private static AccessibleRole ReadRole()
		{
			string text = ConfigurationManager.AppSettings["A11y.AccessibleRole"];
			if (string.IsNullOrEmpty(text))
			{
				return AccessibleRole.SpinButton;
			}
			try
			{
				return (AccessibleRole)Enum.Parse(typeof(AccessibleRole), text.Trim(), true);
			}
			catch (Exception)
			{
				return AccessibleRole.SpinButton;
			}
		}

		/// <summary>
		/// A11y.FallbackRole：短播报期间临时使用的角色。
		/// 事件型后备通道靠焦点事件出声，读屏软件必定会念角色名，因此用更安静的角色压缩冗余。
		/// 取值 "Same" 表示不替换（沿用 A11y.AccessibleRole）。
		/// </summary>
		private static AccessibleRole? ReadFallbackRole()
		{
			string text = ConfigurationManager.AppSettings["A11y.FallbackRole"];
			if (string.IsNullOrEmpty(text))
			{
				return new AccessibleRole?(AccessibleRole.None);
			}
			text = text.Trim();
			if (string.Equals(text, "Same", StringComparison.OrdinalIgnoreCase))
			{
				return null;
			}
			try
			{
				return new AccessibleRole?((AccessibleRole)Enum.Parse(typeof(AccessibleRole), text, true));
			}
			catch (Exception)
			{
				return new AccessibleRole?(AccessibleRole.None);
			}
		}

		private static string ReadFallbackEvent()
		{
			string text = ConfigurationManager.AppSettings["A11y.FallbackEvent"];
			if (string.IsNullOrEmpty(text))
			{
				return "Focus";
			}
			text = text.Trim();
			if (string.Equals(text, "Focus", StringComparison.OrdinalIgnoreCase))
			{
				return "Focus";
			}
			if (string.Equals(text, "Both", StringComparison.OrdinalIgnoreCase))
			{
				return "Both";
			}
			return "Focus";
		}

		private static string ReadFormat()
		{
			string text = ConfigurationManager.AppSettings["A11y.AnnounceFormat"];
			if (string.IsNullOrEmpty(text))
			{
				return "A";
			}
			text = text.Trim().ToUpperInvariant();
			if (text == "B" || text == "C" || text == "A")
			{
				return text;
			}
			return "A";
		}

		private static int ReadInt(string key, int defaultValue, int min, int max)
		{
			string text = ConfigurationManager.AppSettings[key];
			int num;
			if (string.IsNullOrEmpty(text) || !int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out num))
			{
				return defaultValue;
			}
			if (num < min)
			{
				return min;
			}
			if (num > max)
			{
				return max;
			}
			return num;
		}

		private static bool ReadBool(string key, bool defaultValue)
		{
			string text = ConfigurationManager.AppSettings[key];
			if (string.IsNullOrEmpty(text))
			{
				return defaultValue;
			}
			return !string.Equals(text.Trim(), "false", StringComparison.OrdinalIgnoreCase);
		}

		/// <summary>
		/// 读取字符串配置。空值视为未配置，回落默认值；不做 Trim，以便允许"空格"作为填充字。
		/// </summary>
		private static string ReadString(string key, string defaultValue)
		{
			string text = ConfigurationManager.AppSettings[key];
			if (string.IsNullOrEmpty(text))
			{
				return defaultValue;
			}
			return text;
		}

		/// <summary>
		/// 诊断日志跟着程序目录走。配置里写相对路径（例如 TestLogs\a11y_diag.log），
		/// 一律按程序目录解析，整个目录搬到别的盘日志也跟过去；
		/// 真要指到别处就写绝对路径，照用不误。
		/// </summary>
		private static string ResolveDiagPath(string configured)
		{
			if (string.IsNullOrEmpty(configured))
			{
				configured = Path.Combine("TestLogs", "a11y_diag.log");
			}
			if (Path.IsPathRooted(configured))
			{
				return configured;
			}
			return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, configured);
		}

		/// <summary>
		/// 格式 A：按量级换算，只用一个单位，小数用"点"字面量，
		/// 让 TTS 稳定读成小数（避免半角句点被读成停顿或点号的歧义）。
		/// </summary>
		private static string FormatScaled(long frequency)
		{
			if (frequency < 1000L)
			{
				return frequency.ToString(CultureInfo.InvariantCulture) + " 赫";
			}
			if (frequency < 1000000L)
			{
				return AccessibilityAnnouncer.BuildDecimal(frequency, 1000L, 3, "千赫");
			}
			if (frequency < 1000000000L)
			{
				return AccessibilityAnnouncer.BuildDecimal(frequency, 1000000L, 6, "兆赫");
			}
			return AccessibilityAnnouncer.BuildDecimal(frequency, 1000000000L, 9, "吉赫");
		}

		private static string BuildDecimal(long frequency, long unit, int fractionDigits, string unitName)
		{
			long num = frequency / unit;
			long num2 = frequency % unit;
			if (num2 == 0L)
			{
				return num.ToString(CultureInfo.InvariantCulture) + " " + unitName;
			}
			string text = num2.ToString(CultureInfo.InvariantCulture).PadLeft(fractionDigits, '0').TrimEnd(new char[]
			{
				'0'
			});
			return num.ToString(CultureInfo.InvariantCulture) + "点" + AccessibilityAnnouncer.ReadFractionDigits(text) + " " + unitName;
		}

		/// <summary>
		/// 小数部分换成汉字数字逐位念：避免「点76071」被 TTS 读成「七万六千零七十一」。
		/// 1.8.58 曾用空格隔开「7 6 0 7 1」，逐位是读对了，但每个数字之间多一次停顿，
		/// 一句状态里挂两三个小数就拖得很长；换成「七六零七一」后 TTS 逐字直读、连贯无歧义，
		/// 一位小数也照样换成汉字（读出来与原来的「点五」一致）。只处理 0 到 9，
		/// 遇到别的字符原样保留，绝不丢字。
		/// </summary>
		public static string ReadFractionDigits(string digits)
		{
			if (string.IsNullOrEmpty(digits))
			{
				return digits;
			}
			StringBuilder builder = new StringBuilder(digits.Length);
			for (int i = 0; i < digits.Length; i++)
			{
				char c = digits[i];
				if (c >= '0' && c <= '9')
				{
					builder.Append("零一二三四五六七八九"[c - '0']);
				}
				else
				{
					builder.Append(c);
				}
			}
			return builder.ToString();
		}

		/// <summary>
		/// 格式 B：兆赫 / 千赫 / 赫 三段全展开，无小数，绝对精确。
		/// </summary>
		private static string FormatSegmented(long frequency)
		{
			long num = frequency / 1000000000L;
			long num2 = frequency / 1000000L % 1000L;
			long num3 = frequency / 1000L % 1000L;
			long num4 = frequency % 1000L;
			StringBuilder stringBuilder = new StringBuilder();
			AccessibilityAnnouncer.AppendSegment(stringBuilder, num, "吉赫");
			AccessibilityAnnouncer.AppendSegment(stringBuilder, num2, "兆赫");
			AccessibilityAnnouncer.AppendSegment(stringBuilder, num3, "千赫");
			AccessibilityAnnouncer.AppendSegment(stringBuilder, num4, "赫");
			if (stringBuilder.Length == 0)
			{
				stringBuilder.Append("零 赫");
			}
			return stringBuilder.ToString();
		}

		private static void AppendSegment(StringBuilder builder, long value, string unitName)
		{
			if (value == 0L)
			{
				return;
			}
			if (builder.Length > 0)
			{
				builder.Append(' ');
			}
			builder.Append(value.ToString(CultureInfo.InvariantCulture));
			builder.Append(' ').Append(unitName);
		}

		/// <summary>
		/// 格式 C：逐位念，用于输入后核对每一位。
		/// </summary>
		private static string FormatDigitByDigit(long frequency)
		{
			string text = frequency.ToString(CultureInfo.InvariantCulture);
			StringBuilder stringBuilder = new StringBuilder();
			for (int i = 0; i < text.Length; i++)
			{
				if (i > 0)
				{
					stringBuilder.Append(' ');
				}
				stringBuilder.Append(text[i]);
			}
			stringBuilder.Append(" 赫");
			return stringBuilder.ToString();
		}
	}
}
